using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// Target the Windows 11 framework explicitly so HTTPS uses the OS protocol defaults.
[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

// The embedded plan is produced by scripts/setup.py. No file names or hashes
// are accepted from the network. A download never supplies a destination path.
internal sealed class Package {
 public sealed class FileItem {
  public string path{get;set;} public string hash{get;set;} public long size{get;set;}
  public string source{get;set;} public string member{get;set;}
 }
 public sealed class Download {
  public string name{get;set;} public string url{get;set;}
  public string hash{get;set;} public long size{get;set;}
 }
 public sealed class Plan {
  public FileItem[] files{get;set;} public Download[] downloads{get;set;}
 }
 readonly CancellationToken cancel;
 readonly Action<string,int> progress;
 long completed,total;
 public Package(CancellationToken token,Action<string,int> report){cancel=token;progress=report;}
 static string SafePath(string folder,string path){
  string full=Path.GetFullPath(Path.Combine(folder,path.Replace('/','\\')));
  if(!full.StartsWith(folder+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) || path.Contains(":"))
   throw new InvalidDataException();
  return full;
 }
 static void Plain(string path){
  if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException(Lang.T("Lien de dossier inattendu.","Unexpected file system link."));
 }
 static string DirectoryFor(string path){
  Directory.CreateDirectory(path);Plain(path);return path;
 }
 static void Check(Stream file,long size,string hash){
  if(file.Length!=size)throw new InvalidDataException();
  file.Position=0;
  using(var sha=SHA256.Create()){
   string actual=BitConverter.ToString(sha.ComputeHash(file)).Replace("-","");
   if(!string.Equals(hash,actual,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
  }
  file.Position=0;
 }
 static void Verify(string folder,Plan plan,CancellationToken cancel){
  var expected=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  foreach(var item in plan.files)expected.Add(SafePath(folder,item.path));
  // An existing version can be registered again only if it is still intact.
  var dirs=new Stack<string>();dirs.Push(folder);
  while(dirs.Count!=0){
   string dir=dirs.Pop();Plain(dir);
   foreach(string entry in Directory.EnumerateFileSystemEntries(dir)){
    Plain(entry);
    if(Directory.Exists(entry))dirs.Push(entry);
    else if(!expected.Remove(entry))throw new InvalidDataException();
   }
  }
  if(expected.Count!=0)throw new InvalidDataException();
  foreach(var item in plan.files){
   cancel.ThrowIfCancellationRequested();
   using(var stream=File.OpenRead(SafePath(folder,item.path)))Check(stream,item.size,item.hash);
  }
 }
 void Expand(ZipArchive zip,Plan plan,string source,string stage){
  foreach(var item in plan.files){
   if(item.source!=source)continue;
   cancel.ThrowIfCancellationRequested();
   var entry=zip.GetEntry(source==""?item.path:item.member);
   if(entry==null||entry.Length!=item.size)throw new InvalidDataException();
   string path=SafePath(stage,item.path);
   DirectoryFor(Path.GetDirectoryName(path));
   using(var input=entry.Open())
   using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
    input.CopyTo(output);
  }
 }
 void Report(string name,long bytes){
  long done=completed+bytes;
  progress(name+"    "+(done/1000000)+" / "+(total/1000000)+" MB",(int)(done*1000/total));
 }
 void Transfer(Download item,FileStream file){
  Uri uri=new Uri(item.url);
  for(int redirects=0;redirects<10;redirects++){
   cancel.ThrowIfCancellationRequested();
   if(uri.Scheme!=Uri.UriSchemeHttps||!uri.IsDefaultPort||uri.UserInfo.Length!=0||uri.IsLoopback)throw new InvalidDataException();
   var request=(HttpWebRequest)WebRequest.Create(uri);
   request.UserAgent="SpokenMark-Setup/"+Application.ProductVersion;
   request.AllowAutoRedirect=false;
   request.Timeout=45000;request.ReadWriteTimeout=60000;
   long start=file.Length;
   if(start>0)request.AddRange(start);
   using(cancel.Register(request.Abort))
   using(var response=(HttpWebResponse)request.GetResponse()){
    int status=(int)response.StatusCode;
    if(status==301||status==302||status==303||status==307||status==308){
     uri=new Uri(uri,response.Headers["Location"]);continue;
    }
    if(status==200){file.SetLength(0);start=0;}
    else if(status!=206||start==0||response.Headers["Content-Range"]!="bytes "+start+"-"+(item.size-1)+"/"+item.size)
     throw new InvalidDataException();
    if(response.ContentLength>=0&&response.ContentLength!=item.size-start)throw new InvalidDataException();
    file.Position=start;
    byte[] buffer=new byte[131072];
    long next=start;
    using(var input=response.GetResponseStream()){
     for(;;){
      cancel.ThrowIfCancellationRequested();
      int n=input.Read(buffer,0,buffer.Length);
      if(n==0)break;
      if(file.Position+n>item.size)throw new InvalidDataException();
      file.Write(buffer,0,n);
      if(file.Position>=next){Report(item.name,file.Position);next=file.Position+1000000;}
     }
    }
    if(file.Position!=item.size)throw new EndOfStreamException();
    return;
   }
  }
  throw new InvalidDataException();
 }
 void Fetch(Download item,FileStream file){
  for(int i=0;;i++){
   try{
    if(file.Length<item.size)Transfer(item,file);
    Check(file,item.size,item.hash);
    return;
   }catch(Exception error){
    var network=error as WebException;
    if(network!=null&&network.Response!=null)network.Response.Close();
    cancel.ThrowIfCancellationRequested();
    if(i>=2||(!(error is IOException)&&!(error is WebException)))throw;
    if(error is InvalidDataException||file.Length>=item.size)file.SetLength(0);
    progress(Lang.T("Nouvelle tentative… ","Retrying… ")+item.name,(int)(completed*1000/total));
    if(cancel.WaitHandle.WaitOne(1500*(i+1)))cancel.ThrowIfCancellationRequested();
   }
  }
 }
 // Only remove files we created, never traverse arbitrary subtrees.
 static void Discard(string stage,Plan plan){
  try{
   Plain(stage);
   var dirs=new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(var item in plan.files){
    string file=SafePath(stage,item.path);
    for(string dir=Path.GetDirectoryName(file);dir!=stage;dir=Path.GetDirectoryName(dir)){
     if(Directory.Exists(dir))Plain(dir);
     dirs.Add(dir);
    }
    // Early cancellation can precede creation of the entire Whisper subtree.
    // File.Delete would then throw DirectoryNotFoundException and stop cleanup.
    if(File.Exists(file))File.Delete(file);
   }
   File.Delete(Path.Combine(stage,"download.tmp"));
   foreach(var dir in dirs.Reverse())if(Directory.Exists(dir))Directory.Delete(dir);
   Directory.Delete(stage);
  }catch(IOException){}catch(UnauthorizedAccessException){}
 }
 public string Prepare(string root,string version){
  ServicePointManager.SecurityProtocol=SecurityProtocolType.SystemDefault;
  DirectoryFor(root);
  string target=SafePath(root,version);
  using(var resource=typeof(Package).Assembly.GetManifestResourceStream("setup.zip"))
  using(var zip=new ZipArchive(resource,ZipArchiveMode.Read)){
   Plan plan;
   using(var reader=new StreamReader(zip.GetEntry("manifest.json").Open()))
    plan=new JavaScriptSerializer().Deserialize<Plan>(reader.ReadToEnd());
   if(Directory.Exists(target)){
    progress(Lang.T("Vérification de la version installée…","Checking the existing version…"),0);
    Verify(target,plan,cancel);return target;
   }
   foreach(var d in plan.downloads)total+=d.size;
   if(new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace<total+150000000)
    throw new IOException(Lang.T("Libère au moins 2,1 Go sur le disque.","Free at least 2.1 GB of disk space."));
   string stage=DirectoryFor(SafePath(root,".install-"+Guid.NewGuid().ToString("N")));
   try{
    Expand(zip,plan,"",stage);
    foreach(var item in plan.downloads){
     cancel.ThrowIfCancellationRequested();
     Report(item.name,0);
     FileItem direct=Array.Find(plan.files,f=>f.source==item.name&&f.member=="");
     string path=SafePath(stage,direct==null?"download.tmp":direct.path);
     DirectoryFor(Path.GetDirectoryName(path));
     using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
      Fetch(item,file);
      if(direct==null)using(var archive=new ZipArchive(file,ZipArchiveMode.Read,true))Expand(archive,plan,item.name,stage);
     }
     if(direct==null)File.Delete(path);
     completed+=item.size;
    }
    progress(Lang.T("Vérification des fichiers…","Verifying files…"),1000);
    Verify(stage,plan,cancel);
    cancel.ThrowIfCancellationRequested();
    Directory.Move(stage,target);
    return target;
   }finally{if(Directory.Exists(stage))Discard(stage,plan);}
  }
 }
}

internal sealed class SetupWindow:SpokenForm {
 readonly Label status;
 readonly ProgressBar bar;
 readonly FlatButton start,stop;
 CancellationTokenSource job;
 readonly string version=typeof(SetupWindow).Assembly.GetName().Version.ToString(3);
 [STAThread] public static void Main(){
  Application.EnableVisualStyles();
  Application.SetCompatibleTextRenderingDefault(false);
  using(var setup=new SetupWindow())Application.Run(setup);
 }
 SetupWindow(){
  Text=Lang.T("Installation de SpokenMark","Install SpokenMark");
  AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new System.Drawing.SizeF(96,96);
  FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;
  ClientSize=new System.Drawing.Size(560,342);StartPosition=FormStartPosition.CenterScreen;
  BackColor=Ui.Paper;Font=Ui.Face();
  Ui.Mark(this,26,24,44);
  Ui.Text(this,"SpokenMark",82,15,350,37,18,true);
  Ui.Text(this,"Windows x64   /   "+version,84,49,360,21,9);
  Ui.Text(this,Lang.T(
   "L’installation télécharge les modèles et les outils nécessaires (1,9 Go). Ensuite, la transcription fonctionne sur ce PC, même hors connexion.",
   "Setup downloads the speech and search models and tools (1.9 GB). Transcription then runs on your PC, even when you’re offline."),26,84,510,52);
  Ui.Text(this,Lang.T(
   "SpokenMark s’ouvrira au démarrage de Windows. Au premier lancement, choisis le mode manuel ou automatique avec micro.",
   "SpokenMark will start when you sign in to Windows. On first launch, choose manual mode or automatic recording with your microphone."),26,137,510,55);
  status=Ui.Text(this,Lang.T("Prévois 2,1 Go d’espace libre.","Allow 2.1 GB of free space."),26,199,510,31,9,true);
  bar=Ui.Put(this,new ProgressBar{Maximum=1000},26,238,506,10);
  start=Ui.Action(this,Lang.T("Installer","Install"),322,276,210,42,null,true);
  stop=Ui.Action(this,Lang.T("Annuler","Cancel"),174,276,136,42);
  start.Click+=async delegate{await BeginSetup();};
  stop.Click+=delegate{Close();};
  FormClosing+=delegate(object sender,FormClosingEventArgs e){
   if(job==null)return;
   e.Cancel=true;stop.Enabled=false;job.Cancel();
   status.Text=Lang.T("Annulation…","Canceling…");
  };
 }
 static bool Busy(){
  int session;
  using(var current=System.Diagnostics.Process.GetCurrentProcess())session=current.SessionId;
  foreach(string name in new[]{"SpokenMark","SpokenMark-Search","SpokenMark-MCP"}){
   foreach(var process in System.Diagnostics.Process.GetProcessesByName(name))
    using(process){if(process.SessionId==session)return true;}
  }
  return false;
 }
 static bool Prerequisites(){
  foreach(string dll in new[]{"msvcp140.dll","vcruntime140.dll","vcruntime140_1.dll","vcomp140.dll"}){
   if(!File.Exists(Path.Combine(Environment.SystemDirectory,dll)))return false;
  }
  return true;
 }
 static string QuitMessage(){
  return Lang.T("Après la réunion et la transcription, quitte SpokenMark depuis son icône près de l’horloge et ferme les clients MCP, puis réessaie.",
                "After the call and transcription finish, quit SpokenMark from the system tray and close MCP clients. Then try again.");
 }
 void Report(string message,int value){
  BeginInvoke(new Action(delegate{if(job!=null&&!job.IsCancellationRequested){status.Text=message;bar.Value=value;}}));
 }
 async System.Threading.Tasks.Task BeginSetup(){
  if(job!=null)return;
  bool exit=false;
  try{
   if(Busy())throw new IOException(QuitMessage());
   if(!Prerequisites()){
    if(Ui.Confirm(this,Lang.T("Composant Microsoft requis","Microsoft runtime required"),
     Lang.T("Installe Microsoft Visual C++ Redistributable x64 puis clique à nouveau sur Installer. Ouvrir le téléchargement Microsoft ?",
            "Install the Microsoft Visual C++ x64 Redistributable, then click Install again. Open the Microsoft download?"),Lang.T("Télécharger","Download")))
      System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://aka.ms/vc14/vc_redist.x64.exe"){UseShellExecute=true});
    return;
   }
   string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
   if(string.IsNullOrEmpty(local))throw new DirectoryNotFoundException();
   string root=Path.Combine(local,"Programs","SpokenMark");
   job=new CancellationTokenSource();start.Enabled=false;bar.Value=0;
   var package=new Package(job.Token,Report);
   string folder=await System.Threading.Tasks.Task.Run(()=>package.Prepare(root,version));
   job.Token.ThrowIfCancellationRequested();
   if(Busy())throw new IOException(QuitMessage());
   Install.Finish(folder);
   exit=true;
  }catch(Exception e){
   if(job!=null&&job.IsCancellationRequested){exit=true;}
   else{
    string reason=e is InvalidDataException?
     Lang.T("Un fichier est incomplet ou modifié. Vérifie le téléchargement et le dossier d’installation.",
            "A file is incomplete or modified. Check the download and installation folder."):
     e is WebException?Lang.T("Téléchargement interrompu. Vérifie ta connexion puis réessaie.","Download interrupted. Check your connection and try again."):e.Message;
    Ui.Alert(this,reason,Lang.T("Installation interrompue","Installation interrupted"));
    status.Text=Lang.T("Installation interrompue","Installation interrupted");
    start.Text=Lang.T("Réessayer","Retry");
   }
  }finally{
   if(job!=null)job.Dispose();
   job=null;start.Enabled=true;stop.Enabled=true;
   if(exit)Close();
  }
 }
}

using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Diagnostics;
using System.Windows.Forms;
using System.Drawing;

// A channel is installed with a trusted distribution. Never infer one from
// the user's profile, a repository name, the partner site or the MCP endpoint.
internal sealed class UpdateChannel {
 internal static Version Current{get{return typeof(UpdateChannel).Assembly.GetName().Version;}}
 internal static readonly string Settings=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"SpokenMark.channel");
 static readonly string Stamp=Path.Combine(Lang.Folder,"updates-checked.txt");
 internal readonly Uri Root;
 readonly string pin;
 internal sealed class Release {
  internal Version Version;
  internal long Size;
  internal string Hash;
  internal string FileName{get{return "SpokenMark-"+Version+"-x64.msix";}}
 }
 internal UpdateChannel(string url,string signer){
  Uri baseUri;
  if(!Uri.TryCreate(url,UriKind.Absolute,out baseUri)||baseUri.Scheme!="https"||baseUri.IsLoopback||
     baseUri.HostNameType!=UriHostNameType.Dns||baseUri.UserInfo!=""||baseUri.Query!=""||baseUri.Fragment!=""||
     !baseUri.IsDefaultPort||!url.EndsWith("/")||url!=baseUri.AbsoluteUri||
     !Regex.IsMatch(signer,@"\A[A-F0-9]{64}\z"))throw new InvalidDataException();
  Root=baseUri;pin=signer;
 }
 internal static UpdateChannel Load(){
  if(!File.Exists(Settings))return null;
  if((File.GetAttributes(Settings)&FileAttributes.ReparsePoint)!=0||new FileInfo(Settings).Length>2048)throw new InvalidDataException();
  var lines=File.ReadAllLines(Settings);
  if(lines.Length!=2)throw new InvalidDataException();
  return new UpdateChannel(lines[0],lines[1]);
 }
 internal static string Hash(Stream stream){
  using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
 }
 internal static SignedCms OpenSigned(byte[] data,string expectedPin){
  if(data.Length==0||data.Length>65536)throw new InvalidDataException();
  var envelope=new SignedCms();
  envelope.Decode(data);
  if(envelope.Detached||envelope.SignerInfos.Count!=1)throw new InvalidDataException();
  var signer=envelope.SignerInfos[0];
  var cert=signer.Certificate;
  if(cert==null||signer.DigestAlgorithm.Value!="2.16.840.1.101.3.4.2.1"||
     Hash(new MemoryStream(cert.RawData))!=expectedPin)throw new InvalidDataException();
  envelope.CheckSignature(true);
  return envelope;
 }
 internal Release Verify(byte[] data){
  var envelope=OpenSigned(data,pin);
  var cert=envelope.SignerInfos[0].Certificate;
  using(var chain=new X509Chain()){
   chain.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.3"));
   chain.ChainPolicy.RevocationMode=X509RevocationMode.Online;
   chain.ChainPolicy.UrlRetrievalTimeout=TimeSpan.FromSeconds(10);
   if(!chain.Build(cert))throw new InvalidDataException();
  }
  return Parse(Encoding.UTF8.GetString(envelope.ContentInfo.Content));
 }
 internal Release Parse(string text){
  string[] parts=text.Split('\n');
  Version version;long size;
  if(parts.Length!=5||parts[0]!="SpokenMark.Desktop/x64"||parts[1]!=Root.AbsoluteUri||
     !Version.TryParse(parts[2],out version)||version.Revision<0||version.ToString()!=parts[2]||
     version.Major>65535||version.Minor>65535||version.Build>65535||version.Revision>65535||
     !long.TryParse(parts[3],out size)||size<=0||size>4L*1024*1024*1024||
     !Regex.IsMatch(parts[4],@"\A[A-F0-9]{64}\z"))throw new InvalidDataException();
  return version>Current?new Release{Version=version,Size=size,Hash=parts[4]}:null;
 }
 void Get(string file,Stream target,long limit){
  var req=(HttpWebRequest)WebRequest.Create(new Uri(Root,file));
  req.AllowAutoRedirect=false;req.UseDefaultCredentials=false;req.Timeout=15000;req.ReadWriteTimeout=30000;
  ServicePointManager.CheckCertificateRevocationList=true;
  using(var res=(HttpWebResponse)req.GetResponse()){
   if(res.StatusCode!=HttpStatusCode.OK||res.ContentLength>limit)throw new InvalidDataException();
   using(var input=res.GetResponseStream()){
    byte[] buffer=new byte[65536];int n;long size=0;
    while((n=input.Read(buffer,0,buffer.Length))>0){
     if((size+=n)>limit)throw new InvalidDataException();
     target.Write(buffer,0,n);
    }
   }
  }
 }
 internal Release Check(){
  using(var data=new MemoryStream()){
   Get("SpokenMark.release",data,65536);
   return Verify(data.ToArray());
  }
 }
 internal string Download(Release r){
  if(r.Version<=Current)throw new InvalidDataException();
  string dir=Directory.CreateDirectory(Path.Combine(Lang.Folder,"Updates")).FullName;
  if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
  string dest=Path.Combine(dir,r.FileName);
  string stage=dest+"."+Guid.NewGuid().ToString("N")+".partial";
  try{
   using(var f=new FileStream(stage,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
    Get(r.FileName,f,r.Size);f.Flush(true);f.Position=0;
    if(f.Length!=r.Size||Hash(f)!=r.Hash)throw new InvalidDataException();
   }
   if(File.Exists(dest)){
    if((File.GetAttributes(dest)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
    using(var existing=File.OpenRead(dest))if(Hash(existing)!=r.Hash)throw new InvalidDataException();
   }else File.Move(stage,dest);
   return dest;
  }finally{if(File.Exists(stage))File.Delete(stage);}
 }
 internal static bool Idle(){
  try{
   foreach(string d in Directory.EnumerateDirectories(Speech.Root))
    if(File.Exists(Path.Combine(d,"pending"))||File.Exists(Path.Combine(d,"capture.lock"))||Speech.Live(d))return false;
   return true;
  }catch{return false;}
 }
 internal static async void Automatic(NotifyIcon tray){
  try{
   if(!File.Exists(Settings)||File.Exists(Path.Combine(Lang.Folder,"updates-off"))||!Idle())return;
   var age=DateTime.UtcNow-File.GetLastWriteTimeUtc(Stamp);
   if(age.TotalHours>=0&&age.TotalHours<24)return;
   var feed=Load();
   if(feed==null)return;
   File.WriteAllText(Stamp,"");
   var r=await Task.Run(()=>feed.Check());
   if(r!=null&&tray.Visible)tray.ShowBalloonTip(7000,"SpokenMark "+r.Version,
    Lang.T("Mise à jour disponible dans Réglages.","Update available in Settings."),ToolTipIcon.Info);
  }catch{/* Offline starts must never block capture. */}
 }
}
internal sealed class LanguageUpdatesWindow:SpokenForm {
 readonly Label status;
 readonly Button check,install;
 UpdateChannel channel;
 UpdateChannel.Release release;
 bool downloading;
 internal LanguageUpdatesWindow(){
  Text=Lang.T("SpokenMark   ·   Langue et mises à jour","SpokenMark   ·   Language and updates");
  ClientSize=new Size(600,430);StartPosition=FormStartPosition.CenterParent;
  FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;
  BackColor=Ui.Paper;Font=Ui.Face();AutoScaleMode=AutoScaleMode.None;
  Ui.Mark(this,24,20,36);
  Ui.Text(this,"SpokenMark   "+UpdateChannel.Current.ToString(3),76,12,487,50,16,true);
  var top=Ui.Put(this,new Sheet(),22,73,556,115);
  Ui.Text(top,"Langue   /   Language",18,11,245,34,11,true);
  var list=Ui.Put(top,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},287,15,249,35);
  list.Items.AddRange(new[]{"Windows","Français","English"});
  list.SelectedIndex=Array.IndexOf(new[]{"auto","fr","en"},Lang.Preference);
  var restart=Ui.Text(top,Lang.T("La langue de l’interface ne change pas celle des réunions.","Interface language does not change transcription language."),18,52,515,50);
  list.SelectionChangeCommitted+=delegate{
   try{
    File.WriteAllText(Path.Combine(Lang.Folder,"language.txt"),new[]{"auto","fr","en"}[list.SelectedIndex]);
    restart.Text="Relance SpokenMark pour appliquer la langue.\nRestart SpokenMark to apply the language.";
   }catch{list.SelectedIndex=Array.IndexOf(new[]{"auto","fr","en"},Lang.Preference);restart.Text=Lang.T("Enregistrement impossible.","Cannot save changes.");}
  };
  var card=Ui.Put(this,new Sheet(),22,202,556,206);
  Ui.Text(card,Lang.T("Mises à jour","Updates"),18,8,495,33,12,true);
  string flag=Path.Combine(Lang.Folder,"updates-off");
  var auto=Ui.Put(card,new Switch{Text=Lang.T("Vérifier au lancement, une fois par jour","Check at launch, once a day"),Checked=!File.Exists(flag)},18,43,518,33);
  auto.Click+=delegate{
   try{if(auto.Checked){if(File.Exists(flag))File.Delete(flag);}else File.WriteAllText(flag,"");}
   catch{auto.Checked=!File.Exists(flag);Ui.Alert(this,Lang.T("Enregistrement impossible.","Cannot save changes."),"SpokenMark");}
  };
  status=Ui.Text(card,"",18,76,518,72,9.5f);
  check=Ui.Action(card,Lang.T("Vérifier maintenant","Check now"),18,150,242,40,Check,true);
  install=Ui.Action(card,Lang.T("Ouvrir l’installation","Open installer"),267,150,269,40,Install);
  install.Enabled=false;
  try{
   channel=UpdateChannel.Load();
   status.Text=channel==null?Lang.T("Aucun canal de diffusion configuré. Cette version ne contacte aucun serveur de mise à jour.","No release channel configured. This build makes no update requests."):
    Lang.T("Source vérifiée à chaque contrôle • ","Source verified at each check • ")+channel.Root.Host;
  }catch{status.Text=Lang.T("Canal de mise à jour invalide.","Invalid update channel.");}
  auto.Enabled=check.Enabled=channel!=null;
  if(channel==null)auto.Checked=false;
  FormClosing+=delegate(object sender,FormClosingEventArgs e){if(downloading&&e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
 }
 async void Check(){
  check.Enabled=install.Enabled=false;
  status.Text=Lang.T("Vérification de la signature…","Checking signature…");
  try{
   release=await Task.Run(()=>channel.Check());
   if(IsDisposed)return;
   install.Enabled=release!=null;
   status.Text=release==null?Lang.T("Ta version est à jour.","Up to date."):Lang.T("Version disponible • ","Available version • ")+release.Version;
  }catch{if(!IsDisposed)status.Text=Lang.T("Vérification impossible. Vérifie le réseau et la signature du canal.","Check failed. Verify the network and channel signature.");}
  finally{if(!IsDisposed)check.Enabled=true;}
 }
 async void Install(){
  if(release==null||!UpdateChannel.Idle()){status.Text=Lang.T("Attends la fin des enregistrements et transcriptions.","Wait for recordings and transcriptions to finish.");return;}
  if(!Ui.Confirm(this,Lang.T("Installer avec Windows ?","Install with Windows?"),
    Lang.T("Le paquet signé sera téléchargé et vérifié avant l’ouverture de l’installateur Windows. Si tu utilises la version portable, conserve ton dossier et désactive son raccourci de démarrage avant de changer de version.","The signed package will be downloaded and checked before Windows Installer opens. If switching from portable, keep your folder and disable its startup shortcut first."),Lang.T("Télécharger","Download")))return;
  downloading=true;install.Enabled=check.Enabled=false;
  status.Text=Lang.T("Téléchargement et contrôle du paquet…","Downloading and checking the package…");
  try{
   var path=await Task.Run(()=>channel.Download(release));
   if(IsDisposed)return;
   if(!UpdateChannel.Idle()){status.Text=Lang.T("Installation différée pendant le traitement.","Installation deferred during processing.");return;}
   Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
   status.Text=Lang.T("Confirme la mise à jour dans Windows.","Confirm the update in Windows.");
  }catch{if(!IsDisposed)status.Text=Lang.T("Installation interrompue. La version actuelle est conservée.","Installation stopped. Your current version was kept.");}
  finally{downloading=false;if(!IsDisposed)install.Enabled=check.Enabled=true;}
 }
}

internal sealed class AboutWindow:SpokenForm {
 internal const string SponsorUrl="https://manifst.net/";
 internal static void Open(Form owner){
  using(var dialog=new AboutWindow()){
   if(owner!=null&&owner.Visible)dialog.ShowDialog(owner);
   else{dialog.StartPosition=FormStartPosition.CenterScreen;dialog.ShowDialog();}
  }
 }
 internal AboutWindow(){
  Text=Lang.T("À propos de SpokenMark","About SpokenMark");
  ClientSize=new Size(572,390);StartPosition=FormStartPosition.CenterParent;
  FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;
  BackColor=Ui.Paper;Font=Ui.Face();AutoScaleMode=AutoScaleMode.None;
  Ui.Mark(this,28,25,48);
  Ui.Text(this,"SpokenMark",92,15,450,42,18,true);
  Ui.Text(this,"Version "+UpdateChannel.Current.ToString(3)+"    ·    Windows",94,53,446,26,10);
  Ui.Text(this,Lang.T("Enregistre, transcris et retrouve les passages de tes réunions sur ce PC.",
    "Record, transcribe and search your meetings on this PC."),30,88,512,50,11);
  var card=Ui.Put(this,new Sheet(),26,150,520,152);
  Ui.Text(card,Lang.T("Sponsor du projet","Project sponsor"),20,12,470,27,10,true).ForeColor=Ui.Muted;
  var link=Ui.Put(card,new LinkLabel{
   Name="SponsorLink",Text="Manifst.net",Font=Ui.Face(16,true),LinkColor=Ui.Teal,ActiveLinkColor=Ui.Ink,
   VisitedLinkColor=Ui.Teal,LinkBehavior=LinkBehavior.HoverUnderline,TextAlign=ContentAlignment.MiddleLeft,
   AccessibleName=Lang.T("Ouvrir Manifst.net dans le navigateur","Open Manifst.net in the browser"),
   AccessibleDescription=SponsorUrl,TabStop=true
  },18,39,185,42);
  link.LinkClicked+=delegate{
   try{Process.Start(new ProcessStartInfo(SponsorUrl){UseShellExecute=true});}
   catch{Ui.Alert(this,Lang.T("Impossible d’ouvrir le navigateur. Adresse du site","Could not open your browser. Website")+"\n"+SponsorUrl,"SpokenMark");}
  };
  Ui.Text(card,Lang.T("Manifst.net soutient SpokenMark et apporte son expertise en gestion de projet.",
    "Manifst.net supports SpokenMark with its project management expertise."),20,83,474,56,10.5f);
  Ui.Text(this,Lang.T("Code original sous licence MIT","Original code licensed under MIT"),30,325,363,39,10);
  var report=Ui.Action(this,Lang.T("Signaler une erreur","Report a problem"),26,322,237,42,delegate{
   if(!Ui.Confirm(this,Lang.T("Ouvrir GitHub ?","Open GitHub?"),
    Lang.T("Les signalements sont publics. Décris le problème avec un exemple inventé. Aucun nom, extrait réel, journal, lien privé ou enregistrement. Pour un échange confidentiel, demande un canal privé.",
     "Reports are public. Use a fictional example. Never include personal details, real excerpts, logs, private links or recordings. Request a private channel for sensitive issues."),Lang.T("Ouvrir","Open")))return;
   const string url="https://github.com/Savellia/SpokenMark/issues/new";
   try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}
   catch{Ui.Alert(this,url,"SpokenMark");}
  });
  report.Name="ReportProblem";report.AccessibleDescription=Lang.T("Ouvre GitHub après confirmation","Opens GitHub after confirmation");
  var close=Ui.Action(this,Lang.T("Fermer","Close"),416,322,130,42,null,true);
  close.DialogResult=DialogResult.OK;AcceptButton=CancelButton=close;ActiveControl=close;
 }
}

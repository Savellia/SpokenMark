using System;
using System.IO;
using System.Threading;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Globalization;

internal sealed class StoragePolicy {
 internal static readonly int[] Delays={0,30,90,180,365};
 internal readonly bool Encrypt;
 internal readonly int Days;
 readonly string cohort;
 const string Tag=".spokenmark-retention";
 static string Config {get{return Path.Combine(Path.GetDirectoryName(Speech.Root),"storage-v1.txt");}}
 internal StoragePolicy(bool protect=true,int days=0,string id="-"){
  if(Array.IndexOf(Delays,days)<0||(days==0?id!="-":!Regex.IsMatch(id,@"\A[a-f0-9]{32}\z")))throw new InvalidDataException();
  Encrypt=protect;Days=days;cohort=id;
 }
 internal StoragePolicy Change(bool protect,int days){
  return new StoragePolicy(protect,days,days==0?"-":Days==0?Guid.NewGuid().ToString("N"):cohort);
 }
 internal static StoragePolicy Read(){
  string raw;
  try{raw=File.ReadAllText(Config).Trim();}
  catch(FileNotFoundException){return new StoragePolicy();}
  catch(DirectoryNotFoundException){return new StoragePolicy();}
  string[] parts=raw.Split('|');int days;
  if(parts.Length!=4||parts[0]!="1"||(parts[1]!="on"&&parts[1]!="off")||
     !Int32.TryParse(parts[2],NumberStyles.None,CultureInfo.InvariantCulture,out days))throw new IOException("Réglages de confidentialité illisibles.");
  return new StoragePolicy(parts[1]=="on",days,parts[3]);
 }
 internal void Save(){
  Directory.CreateDirectory(Path.GetDirectoryName(Config));
  Speech.Save(Config,"1|"+(Encrypt?"on":"off")+"|"+Days.ToString(CultureInfo.InvariantCulture)+"|"+cohort);
 }
 internal void InitializeSession(string d){
  if(Encrypt)File.WriteAllText(Path.Combine(d,MeetingVault.Marker),"v1");
  if(Days!=0)File.WriteAllText(Path.Combine(d,Tag),cohort+"|"+Path.GetFileName(d));
 }
 static readonly Regex SessionName=new Regex(@"\A(?:Teams|Meet|Manuel)_\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d-\d{3}\z");
 static bool Known(string n){
  return n==Tag||n==MeetingVault.Marker||n=="etat.txt"||n=="apres"||n=="moteur.log"||n=="attempt"||
    n=="offset.txt"||n==".mcp-ignore"||MeetingVault.Content(n);
 }
 internal bool Due(string folder,DateTime utc){
  if(Days==0)return false;
  try{
   var d=new DirectoryInfo(folder);
   if(d.Parent==null||!String.Equals(Path.GetFullPath(Speech.Root),d.Parent.FullName,StringComparison.OrdinalIgnoreCase)||
      !SessionName.IsMatch(d.Name)||!MeetingVault.PlainItem(d.FullName)||!MeetingVault.PlainItem(Speech.Root)||
      !MeetingVault.PlainItem(d.Parent.Parent.FullName))return false;
   string marker=Path.Combine(folder,Tag);
   if(!File.Exists(marker)||!MeetingVault.PlainItem(marker)||new FileInfo(marker).Length>180||
      File.ReadAllText(marker)!=cohort+"|"+d.Name)return false;
   DateTime cutoff=utc.AddDays(-Days);
   if(d.CreationTimeUtc>cutoff||d.LastWriteTimeUtc>cutoff)return false;
   bool audio=false;
   foreach(var f in d.EnumerateFileSystemInfos()){
    if((f.Attributes&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0||
       f.LastWriteTimeUtc>cutoff||f.CreationTimeUtc>cutoff||!Known(f.Name)||
       f.Name.EndsWith(".saving")||f.Name.Contains(".writing."))return false;
    if(f.Name=="mix.wav"||f.Name=="mix.flac")audio=true;
    using(File.Open(f.FullName,FileMode.Open,FileAccess.Read,FileShare.None)){}
   }
   return audio&&File.Exists(Path.Combine(folder,"transcript.txt"))&&
      File.ReadAllText(Path.Combine(folder,"etat.txt")).Trim()=="Transcription terminée";
  }catch{return false;}
 }
 static int sweeping;
 static DateTime next;
 internal static void Schedule(){
  if(DateTime.UtcNow<next||Interlocked.CompareExchange(ref sweeping,1,0)!=0)return;
  next=DateTime.UtcNow.AddHours(6);
  try{
   if(Read().Days==0){Interlocked.Exchange(ref sweeping,0);return;}
   var thread=new Thread(delegate(){
    try{
     foreach(string d in Directory.EnumerateDirectories(Speech.Root)){
      try{
       StoragePolicy policy=Read();
       if(policy.Days==0)break;
       if(policy.Due(d,DateTime.UtcNow)&&Recycle.Move(d))Modules.DropIndex(Path.GetFileName(d));
      }catch{ /* Keep the folder and retry on the next maintenance pass. */ }
     }
    }catch{}finally{Interlocked.Exchange(ref sweeping,0);}
   });
   thread.IsBackground=true;thread.SetApartmentState(ApartmentState.STA);thread.Start();
  }catch{Interlocked.Exchange(ref sweeping,0);}
 }
}
// Portable, user-requested backup. Export only a closed meeting, never settings,
// authorization, notes, indexes, diagnostics or incomplete transcript segments.
internal static class MeetingExport {
 static readonly string[] Names={"mix.wav","mix.flac","mix-reconstitue.wav","participants.wav","participants.flac",
  "micro.wav","micro.flac","secours.wav","offset.txt","transcript.txt","transcript.srt","transcript.words"};
 static void Validate(string d){
  if(!String.Equals(Path.GetDirectoryName(Path.GetFullPath(d)),Path.GetFullPath(Speech.Root),StringComparison.OrdinalIgnoreCase)||
    !MeetingVault.PlainItem(Speech.Root)||!MeetingVault.PlainItem(d)||Speech.Live(d)||AudioFiles.Mix(d)==null||
    File.Exists(Path.Combine(d,"pending"))||File.Exists(Path.Combine(d,"capture.lock")))throw new IOException();
 }
 internal static void Save(string d,string file){
  Validate(d);
  file=Path.GetFullPath(file);
  if(!file.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)||
    file.StartsWith(Path.GetFullPath(Speech.Root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException();
  string tmp=Path.Combine(Path.GetDirectoryName(file),"."+Guid.NewGuid().ToString("N")+".partial");
  if(File.Exists(file))throw new IOException();
  bool created=false;
  try{
   using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
    created=true;
    using(var zip=new System.IO.Compression.ZipArchive(output,System.IO.Compression.ZipArchiveMode.Create,true)){
     foreach(string name in Names){
      string path=Path.Combine(d,name);
      if(!File.Exists(path))continue;
      using(var input=MeetingVault.Open(path))
      using(var entry=zip.CreateEntry(name,System.IO.Compression.CompressionLevel.NoCompression).Open())input.CopyTo(entry);
     }
    }
    output.Flush(true);
   }
   Validate(d);
   File.Move(tmp,file);created=false;
  }finally{if(created)File.Delete(tmp);}
 }
}
// An explicit user action on a completed transcript. Only transcript files
// leave the meeting directory. Never recycle the meeting or its audio.
internal static class TranscriptTrash {
 static readonly Regex Session=new Regex(@"\A(?:Teams|Meet|Manuel|Manual|GoogleMeet)_\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d(?:-\d{3})?\z",RegexOptions.CultureInvariant);
 static readonly Regex Output=new Regex(@"\A(?:transcript\.(?:txt|srt|words)|brouillon\.txt|(?:participants|micro|secours)(?:\.[0-9a-f]{32})?\.auto2?\.srt\.\d+(?:\.writing)?\.srt)(?:(?:\.[0-9a-f]{32})?\.saving)?\z",RegexOptions.CultureInvariant);
 static IOException Unavailable(){
  return new IOException(Lang.T("La transcription a changé ou est en cours d’utilisation. Réessaie après actualisation.","The transcript changed or is in use. Refresh and try again."));
 }
 // Serialize deletion and manual re-transcription across the dashboard and the reader.
 internal static void Change(Action action){
  using(var guard=new Mutex(false,@"Local\SpokenMark.TranscriptChanges")){
   try{if(!guard.WaitOne(0))throw Unavailable();}catch(AbandonedMutexException){}
   try{action();}finally{guard.ReleaseMutex();}
  }
 }
 internal static bool Available(string path){
  try{
   var dir=new DirectoryInfo(path);
   if(!Session.IsMatch(dir.Name)||dir.Parent==null||dir.Parent.Parent==null||
      !String.Equals(dir.Parent.FullName,Path.GetFullPath(Speech.Root),StringComparison.OrdinalIgnoreCase)||
      !MeetingVault.PlainItem(dir.Parent.Parent.FullName)||!MeetingVault.PlainItem(dir.Parent.FullName)||!MeetingVault.PlainItem(dir.FullName))return false;
   foreach(string flag in new[]{"capture.lock","capture.flac.tmp","pending","pause"})
    if(File.Exists(Path.Combine(path,flag)))return false;
   if(Speech.Live(path))return false;
   foreach(string name in new[]{"transcript.txt","transcript.srt","brouillon.txt"}){
    string file=Path.Combine(path,name);
    if(File.Exists(file)&&MeetingVault.PlainItem(file))return true;
   }
  }catch(IOException){}catch(UnauthorizedAccessException){}
  return false;
 }
 internal static string Revision(string path){
  var value=new System.Text.StringBuilder();
  foreach(string name in new[]{"transcript.txt","transcript.srt","brouillon.txt","attempt"}){
   var f=new FileInfo(Path.Combine(path,name));
   if(f.Exists)value.Append(f.Length).Append('/').Append(f.LastWriteTimeUtc.Ticks);
   value.Append('|');
  }
  return value.ToString();
 }
 internal static void Remove(string path,string revision,Func<string,bool> recycle,Func<string,bool> dropIndex){
  Change(delegate{
   if(!Available(path)||Revision(path)!=revision)throw Unavailable();
   var folder=new DirectoryInfo(path);
   var files=new System.Collections.Generic.List<string>();
   foreach(var f in folder.EnumerateFileSystemInfos()){
    if(!Output.IsMatch(f.Name)&&f.Name!="attempt"&&f.Name!="etat.txt")continue;
    if((f.Attributes&(FileAttributes.Directory|FileAttributes.ReparsePoint|FileAttributes.ReadOnly))!=0)throw Unavailable();
    using(File.Open(f.FullName,FileMode.Open,FileAccess.Read,FileShare.None)){}
    files.Add(f.Name);
   }
   if(!Available(path)||files.Count==0)throw Unavailable();
   // A retry can already be close to MAX_PATH. Use a sibling of Audio,
   // never a nested folder that lengthens the generated fragment names.
   string stage=Path.Combine(folder.Parent.Parent.FullName,"Transcript-"+Guid.NewGuid().ToString("N").Substring(0,18));
   if(Directory.Exists(stage)||File.Exists(stage))throw Unavailable();
   Directory.CreateDirectory(stage);
   if(!MeetingVault.PlainItem(stage))throw Unavailable();
   int moved=0;
   try{
    foreach(string name in files){
     File.Move(Path.Combine(path,name),Path.Combine(stage,name));moved++;
    }
    // With no transcript on disk, a concurrent semantic search can no longer
    // commit a new index. A failure must leave the transcript available.
    if(!dropIndex(folder.Name))throw Unavailable();
    if(!recycle(stage)||Directory.Exists(stage))throw new IOException(Lang.T("Corbeille Windows indisponible.","Windows Recycle Bin unavailable."));
   }catch{
    bool restored=true;
    for(int i=moved-1;i>=0;i--){
     try{File.Move(Path.Combine(stage,files[i]),Path.Combine(path,files[i]));}
     catch{restored=false;}
    }
    if(!restored)throw new IOException(Lang.T("Restauration incomplète. Vérifie la Corbeille et le dossier de la réunion.","Incomplete recovery. Check the Recycle Bin and meeting folder."));
    try{Directory.Delete(stage,false);}catch(IOException){}catch(UnauthorizedAccessException){}
    throw;
   }
  });
 }
}

// The Shell must recycle the item. There is deliberately no permanent-delete fallback.
static class Recycle {
 [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IFileOperation {
  void Advise(IntPtr sink,out uint cookie);
  void Unadvise(uint cookie);
  void SetOperationFlags(uint flags);
  void SetProgressMessage(IntPtr msg);
  void SetProgressDialog(IntPtr dialog);
  void SetProperties(IntPtr properties);
  void SetOwnerWindow(IntPtr hwnd);
  void ApplyPropertiesToItem(IntPtr item);
  void ApplyPropertiesToItems(IntPtr items);
  void RenameItem(IntPtr item,IntPtr name,IntPtr sink);
  void RenameItems(IntPtr items,IntPtr name);
  void MoveItem(IntPtr item,IntPtr dest,IntPtr name,IntPtr sink);
  void MoveItems(IntPtr items,IntPtr dest);
  void CopyItem(IntPtr item,IntPtr dest,IntPtr name,IntPtr sink);
  void CopyItems(IntPtr items,IntPtr dest);
  void DeleteItem(IntPtr item,IntPtr sink);
  void DeleteItems(IntPtr items);
  void NewItem(IntPtr dest,uint attributes,IntPtr name,IntPtr template,IntPtr sink);
  void PerformOperations();
  void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
 }
 [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
 static extern void SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,out IntPtr item);
 internal static bool Move(string path){
  if(new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed)return false;
  var shell=(IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09")));
  var iid=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
  IntPtr item=IntPtr.Zero;
  try{
   SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out item);
   const uint recycle=0x80000,quiet=4|16|1024,earlyFailure=0x100000;
   shell.SetOperationFlags(recycle|quiet|earlyFailure);shell.DeleteItem(item,IntPtr.Zero);
   shell.PerformOperations();bool aborted;shell.GetAnyOperationsAborted(out aborted);
   return !aborted&&!Directory.Exists(path);
  }finally{if(item!=IntPtr.Zero)Marshal.Release(item);Marshal.FinalReleaseComObject(shell);}
 }
}

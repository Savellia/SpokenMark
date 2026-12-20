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
 internal StoragePolicy(bool protect=false,int days=0,string id="-"){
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

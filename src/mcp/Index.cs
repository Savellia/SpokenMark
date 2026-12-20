using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Threading;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Text.RegularExpressions;

// Only opaque names and DPAPI ciphertext live outside the archive. No persistent
// process, manifest, plaintext journal or user supplied filenames.
static class IndexFiles {
 static readonly string Parent=Path.GetDirectoryName(Meeting.Root);
 static readonly string Root=Path.Combine(Parent,"SemanticIndex");
 public static string SearchLock {get{return @"Local\SpokenMark.Semantic.Query."+Name(Root);}}
 static readonly Regex OwnFile=new Regex(@"\A[a-f0-9]{64}\.elv(?:\.[a-f0-9]{32}\.tmp)?\z",RegexOptions.CultureInvariant);
 static string Name(string id){
  using(var sha=SHA256.Create())
   return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes("EchoLocal/semantic/"+id))).Replace("-","").ToLowerInvariant()+".elv";
 }
 static bool Exists(string path){
  try{
   var flags=File.GetAttributes(path);
   if((flags&FileAttributes.ReparsePoint)!=0)throw new IOException();
   return true;
  }catch(FileNotFoundException){return false;}catch(DirectoryNotFoundException){return false;}
 }
 static bool Folder(bool create){
  if(!Path.IsPathRooted(Parent)||!Meeting.Normal(Parent))throw new IOException();
  if(!Exists(Root)){
   if(!create)return false;
   Directory.CreateDirectory(Root);
  }
  if(!Meeting.Normal(Root)||!Directory.Exists(Root))throw new IOException();
  return true;
 }
 // Only serialize the short commit/cleanup phase. Never block the UI during inference.
 static void Locked(Action body){
  using(var mutex=new Mutex(false,@"Local\SpokenMark.Semantic."+Name(Root))){
   try{if(!mutex.WaitOne(2500))throw new IOException();}
   catch(AbandonedMutexException){}
   try{body();}finally{mutex.ReleaseMutex();}
  }
 }
 public static byte[] Read(string id,int max){
  string file=Path.Combine(Root,Name(id));
  if(!Folder(false)||!Exists(file))return null;
  using(var s=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
  using(var r=new BinaryReader(s)){
   if(s.Length<1||s.Length>max)throw new InvalidDataException();
   int length=(int)s.Length;
   byte[] b=r.ReadBytes(length);
   if(b.Length!=length)throw new EndOfStreamException();
   return b;
  }
 }
 public static void Commit(string id,byte[] encrypted,CancellationToken cancel){
  Locked(delegate{
   cancel.ThrowIfCancellationRequested();
   var m=Meeting.Require(id);
   if(!m.ready)throw new Problem("La transcription a changé. Relance la recherche.");
   Folder(true);
   string target=Path.Combine(Root,Name(id));
   string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
   bool created=false;
   try{
    using(var s=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.WriteThrough)){
     created=true;s.Write(encrypted,0,encrypted.Length);s.Flush(true);
    }
    cancel.ThrowIfCancellationRequested();
    m.Allowed();
    if(Exists(target))File.Replace(temp,target,null);else File.Move(temp,target);
    created=false;
    if(m.Blocked()){File.Delete(target);m.Allowed();}
   }finally{if(created&&Meeting.Normal(temp))File.Delete(temp);}
  });
 }
 // A filtered search must never evict a different meeting. Only sweep names
 // owned by this store, including interrupted writes from a previous process.
 static bool Sweep(string only,bool all){
  bool ok=true;
  try{
   Locked(delegate{
    if(!Folder(false))return;
    HashSet<string> keep=null;
    if(!all&&only==null){
     if(!Meeting.Normal(Meeting.Root))return;
     keep=new HashSet<string>(Meeting.List().Where(m=>m.ready).Select(m=>Name(m.id)));
    }
    string prefix=only==null?null:Name(only);
    foreach(var file in Directory.EnumerateFiles(Root)){
     var n=Path.GetFileName(file);
     if(!OwnFile.IsMatch(n)||prefix!=null&&!n.StartsWith(prefix,StringComparison.Ordinal)||keep!=null&&keep.Contains(n))continue;
     try{if(Meeting.Normal(file))File.Delete(file);else ok=false;}
     catch(Exception e){if(!Meeting.CanSkip(e))throw;ok=false;}
    }
   });
  }catch(Exception e){if(!Meeting.CanSkip(e)&&!(e is System.Security.SecurityException))throw;ok=false;}
  return ok;
 }
 public static bool Drop(string id){return Sweep(id,false);}
 public static bool Clear(){return Sweep(null,true);}
 public static bool Prune(){return Sweep(null,false);}
}

sealed class IndexStats {
 public int reused,encoded,duplicates,written,rebuilt,errors;
}

// Per-meeting file format. Digests only identify exact text in the current
// transcript. Times, speakers, excerpts and permissions always come from disk.
sealed class SegmentIndex {
 public const int Dimensions=384;
 const int Magic=0x31564C45,Stride=32+Dimensions*4,Max=16384;
 readonly Dictionary<string,float[]> stored=new Dictionary<string,float[]>();
 readonly HashSet<string> seen=new HashSet<string>();
 readonly HashSet<string> added=new HashSet<string>();
 readonly string id;
 readonly byte[] binding;
 readonly IndexStats stats;
 bool dirty,readOnly;
 static bool Recoverable(Exception e){
  return e is IOException||e is InvalidDataException||e is CryptographicException||
   e is UnauthorizedAccessException||e is System.Security.SecurityException||e is NotSupportedException;
 }
 public SegmentIndex(string meeting,string model,IndexStats counts){
  id=meeting;stats=counts;
  using(var sha=SHA256.Create())
   binding=sha.ComputeHash(Encoding.UTF8.GetBytes("EchoLocal/MiniLM/1\n"+id+"\n"+model));
  byte[] clear=null;
  try{
   var encrypted=IndexFiles.Read(id,8+Max*Stride+65536);
   if(encrypted==null)return;
   clear=ProtectedData.Unprotect(encrypted,binding,DataProtectionScope.CurrentUser);
   if(clear.Length<8||BitConverter.ToInt32(clear,0)!=Magic)throw new InvalidDataException();
   int count=BitConverter.ToInt32(clear,4);
   if(count<0||count>Max||clear.Length!=8+count*Stride)throw new InvalidDataException();
   for(int pos=8;pos<clear.Length;pos+=Stride){
    string key=Convert.ToBase64String(clear,pos,32);
    var v=new float[Dimensions];
    Buffer.BlockCopy(clear,pos+32,v,0,Dimensions*4);
    double norm=0;foreach(float x in v)norm+=x*x;
    if(!(norm>0.999&&norm<1.001)||stored.ContainsKey(key))throw new InvalidDataException();
    stored.Add(key,v);
   }
  }catch(Exception e){
   if(!Recoverable(e))throw;
   stored.Clear();
   if(e is InvalidDataException||e is CryptographicException){stats.rebuilt++;dirty=true;}
   else{stats.errors++;readOnly=true;}
  }finally{if(clear!=null)Array.Clear(clear,0,clear.Length);}
 }
 public float[] Vector(string key,bool selected,Func<float[]> encode){
  seen.Add(key);
  if(!selected)return null;
  float[] v;
  if(stored.TryGetValue(key,out v)){
   if(added.Contains(key))stats.duplicates++;else stats.reused++;
   return v;
  }
  v=encode();stats.encoded++;
  if(stored.Count<Max){stored.Add(key,v);added.Add(key);dirty=true;}
  else if(!readOnly){stats.errors++;readOnly=true;}
  return v;
 }
 public void Finish(CancellationToken cancel){
  if(readOnly)return;
  foreach(string key in stored.Keys.Where(k=>!seen.Contains(k)).ToArray()){stored.Remove(key);dirty=true;}
  if(!dirty)return;
  cancel.ThrowIfCancellationRequested();
  byte[] clear=new byte[8+stored.Count*Stride];
  try{
   using(var w=new BinaryWriter(new MemoryStream(clear))){
    w.Write(Magic);w.Write(stored.Count);
    foreach(var item in stored){
     w.Write(Convert.FromBase64String(item.Key));
     Buffer.BlockCopy(item.Value,0,clear,(int)w.BaseStream.Position,Dimensions*4);
     w.BaseStream.Position+=Dimensions*4;
    }
   }
   var encrypted=ProtectedData.Protect(clear,binding,DataProtectionScope.CurrentUser);
   IndexFiles.Commit(id,encrypted,cancel);
   stats.written++;
  }catch(Exception e){if(!Recoverable(e))throw;stats.errors++;}
  finally{Array.Clear(clear,0,clear.Length);}
 }
}

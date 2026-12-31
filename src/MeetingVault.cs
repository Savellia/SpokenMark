using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

// Native Windows user protection. Each block is independently authenticated by
// DPAPI with the file identity, expected length and block position as entropy.
// The seekable reader keeps a single clear block for playback, even for long calls.
internal static class MeetingVault {
 const int Block=1024*1024;
 const long Max=8L*1024*1024*1024;
 static readonly byte[] Magic=Encoding.ASCII.GetBytes("SM-DPAPI-01\n");
 internal const string Marker=".spokenmark-private";
 internal static bool Protected(string folder){
  try{
   var attr=File.GetAttributes(Path.Combine(folder,Marker));
   if((attr&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)throw Invalid();
   return true;
  }catch(FileNotFoundException){return false;}catch(DirectoryNotFoundException){return false;}
 }
 internal static bool PlainItem(string p){return (File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;}
 static byte[] Binding(string path,Guid file,long size,int i){
  return Encoding.UTF8.GetBytes("SpokenMark/1/"+Path.GetFileName(Path.GetDirectoryName(path))+"/"+Path.GetFileName(path)+"/"+file.ToString("N")+"/"+size.ToString(System.Globalization.CultureInfo.InvariantCulture)+"/"+i.ToString(System.Globalization.CultureInfo.InvariantCulture));
 }
 static bool Header(Stream stream){
  if(stream.Length<Magic.Length)return false;
  foreach(byte b in Magic)if(stream.ReadByte()!=b){stream.Position=0;return false;}
  return true;
 }
 internal static bool Encrypted(string path){
  using(var f=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))return Header(f);
 }
 static IOException Invalid(){return new IOException("Contenu protégé illisible. Vérifie le compte Windows et l’intégrité du fichier.");}
 static void Seal(Stream input,Stream output,string path){
  long size=input.Length;
  if(size>Max)throw new IOException("Fichier trop volumineux.");
  var id=Guid.NewGuid();
  using(var w=new BinaryWriter(output,Encoding.UTF8,true))
  using(var r=new BinaryReader(input,Encoding.UTF8,true)){
   w.Write(Magic);w.Write(size);w.Write(id.ToByteArray());
   int i=0;
   do{
    int n=(int)Math.Min(Block,size-input.Position);
    var b=r.ReadBytes(n);if(b.Length!=n)throw new EndOfStreamException();
    var encoded=ProtectedData.Protect(b,Binding(path,id,size,i++),DataProtectionScope.CurrentUser);
    Array.Clear(b,0,n);w.Write(encoded.Length);w.Write(encoded);
   }while(input.Position<size);
  }
 }
 sealed class ClearStream:Stream {
  readonly FileStream file;
  readonly long[] offsets;
  readonly Guid id;
  readonly long size;
  readonly string name;
  long position;
  int loaded=-1;
  byte[] block;
  public ClearStream(FileStream source,string path){
   file=source;name=path;
   using(var r=new BinaryReader(file,Encoding.UTF8,true)){
    size=r.ReadInt64();
    if(size<0||size>Max)throw Invalid();
    var guid=r.ReadBytes(16);if(guid.Length!=16)throw Invalid();
    id=new Guid(guid);
    offsets=new long[Math.Max(1,(size+Block-1)/Block)];
    for(int i=0;i<offsets.Length;i++){
     offsets[i]=file.Position;
     int n=r.ReadInt32();
     if(n<1||n>Block+65536||file.Length-file.Position<n)throw Invalid();
     file.Position+=n;
    }
    if(file.Position!=file.Length)throw Invalid();
   }
   Load(0);
  }
  void Load(int i){
   if(i==loaded)return;
   file.Position=offsets[i];
   using(var reader=new BinaryReader(file,Encoding.UTF8,true)){
    int length=reader.ReadInt32();if(length<1||length>Block+65536)throw Invalid();
    byte[] b;
    try{b=ProtectedData.Unprotect(reader.ReadBytes(length),Binding(name,id,size,i),DataProtectionScope.CurrentUser);}
    catch(CryptographicException){throw Invalid();}
    if(b.Length!=Math.Min(Block,size-(long)i*Block))throw Invalid();
    if(block!=null)Array.Clear(block,0,block.Length);block=b;loaded=i;
   }
  }
  public override int Read(byte[] buffer,int start,int count){
   if(buffer==null||start<0||count<0||start>buffer.Length-count)throw new ArgumentException();
   int got=0;
   while(got<count&&position<size){
    Load((int)(position/Block));
    int offset=(int)(position%Block),n=Math.Min(count-got,block.Length-offset);
    Buffer.BlockCopy(block,offset,buffer,start+got,n);
    got+=n;position+=n;
   }return got;
  }
  public override long Seek(long n,SeekOrigin origin){
   long next=checked(n+(origin==SeekOrigin.Begin?0:origin==SeekOrigin.End?size:position));
   if(next<0)throw new IOException();return position=next;
  }
  public override long Length{get{return size;}}
  public override long Position{get{return position;}set{Seek(value,SeekOrigin.Begin);}}
  public override bool CanRead{get{return true;}}
  public override bool CanSeek{get{return true;}}
  public override bool CanWrite{get{return false;}}
  public override void Flush(){}
  public override void SetLength(long n){throw new NotSupportedException();}
  public override void Write(byte[] buffer,int offset,int count){throw new NotSupportedException();}
  protected override void Dispose(bool disposing){
   if(disposing){file.Dispose();if(block!=null)Array.Clear(block,0,block.Length);}
   base.Dispose(disposing);
  }
 }
 static Stream Decode(string path,string actual,FileShare access){
  if(!PlainItem(path))throw Invalid();
  var f=File.Open(path,FileMode.Open,FileAccess.Read,access);
  try{
   if(Header(f))return new ClearStream(f,actual);
   return f;
  }catch{f.Dispose();throw;}
 }
 internal static Stream Open(string p){
  return Decode(p,p,FileShare.ReadWrite|FileShare.Delete);
 }
 internal static string ReadText(string p,int max=16777216){
  using(var input=Open(p)){
   if(input.Length>max)throw new IOException("Fichier local trop volumineux.");
   using(var r=new StreamReader(input,Encoding.UTF8,true))return r.ReadToEnd();
  }
 }
 internal static bool Content(string n){
  return Regex.IsMatch(n,@"\A(?:(?:transcript\.(?:srt|txt|words)|brouillon\.txt)(?:\.saving)?|mcp-note-[a-f0-9]{32}\.json|(?:mix|participants|micro|secours|mix-reconstitue)\.(?:wav|flac)|(?:participants|micro|secours)(?:\.[a-f0-9]{32})?\.auto2?\.srt\.\d+(?:\.writing)?\.(?:wav|srt)|sortie\.txt)\z");
 }
 // The final path can fit within MAX_PATH while an appended temporary name does not.
 // Keep replacement atomic and preserve the final path used for data protection.
 static string StagingPath(string path,string suffix){
  string tmp="."+Guid.NewGuid().ToString("N")+suffix;
  string full=Path.GetFullPath(path);
  return full.Length+tmp.Length<260?full+tmp:Path.Combine(Path.GetDirectoryName(full),tmp);
 }
 internal static void WriteText(string path,string text,bool replace){
  bool protect=Protected(Path.GetDirectoryName(path))&&Content(Path.GetFileName(path));
  byte[] bytes=Encoding.UTF8.GetBytes(text);
  string staging=StagingPath(path,".saving");
  try{
   using(var output=new FileStream(staging,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
    if(protect){using(var input=new MemoryStream(bytes,false))Seal(input,output,path);}
    else output.Write(bytes,0,bytes.Length);
    output.Flush(true);
   }
   if(replace&&File.Exists(path))File.Replace(staging,path,null);else File.Move(staging,path);
  }finally{if(File.Exists(staging))File.Delete(staging);}
 }
 static string Hash(Stream f){
  using(var hash=SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(f));
 }
 internal static void ProtectFile(string path){
  if(!PlainItem(path))throw Invalid();
  string staging=StagingPath(path,".protected");
  try{
   using(var input=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
    if(Header(input)){
     // Reopening an interrupted job must never treat an unreadable archive as a success.
     using(var existing=Decode(path,path,FileShare.Read|FileShare.Delete))existing.CopyTo(Stream.Null);
     return;
    }
    using(var output=new FileStream(staging,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
     Seal(input,output,path);output.Flush(true);
    }
    input.Position=0;
    using(var check=Decode(staging,path,FileShare.Read)){
     if(!(check is ClearStream)||Hash(input)!=Hash(check))throw Invalid();
    }
    File.Replace(staging,path,null);
   }
  }finally{if(File.Exists(staging))File.Delete(staging);}
 }
 internal static void Finish(string folder){
  if(!Protected(folder))return;
  if(!PlainItem(folder)||!PlainItem(Path.GetDirectoryName(folder)))throw Invalid();
  foreach(string p in Directory.EnumerateFiles(folder))if(Content(Path.GetFileName(p)))ProtectFile(p);
 }
}

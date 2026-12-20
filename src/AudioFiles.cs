using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Security.Cryptography;
using NAudio.Wave;
static class AudioFiles {
 static string Flac=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Whisper","Flac","flac.exe");
 public static readonly string[] Names={"participants","micro","mix"};
 public static bool Busy(string file){
  if(!File.Exists(file))return false;
  try{using(File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read)){}return false;}catch(IOException){return true;}
 }
 public static void CheckHeader(string path,bool repair){
  if(!File.Exists(path))return;
  using(var f=File.Open(path,FileMode.Open,repair?FileAccess.ReadWrite:FileAccess.Read,FileShare.Read)){
   var h=new byte[46];if(f.Read(h,0,h.Length)!=46||!Encoding.ASCII.GetString(h,0,4).Equals("RIFF")||Encoding.ASCII.GetString(h,38,4)!="data"||BitConverter.ToInt32(h,24)!=16000||BitConverter.ToInt16(h,34)!=16||BitConverter.ToInt16(h,22)!=1||(f.Length&1)!=0)throw new IOException("Format WAV inattendu • "+Path.GetFileName(path));
   if(BitConverter.ToInt32(h,4)+8!=f.Length||BitConverter.ToInt32(h,42)+46!=f.Length){
    if(!repair)throw new IOException("WAV incomplet • "+Path.GetFileName(path));
    f.Position=4;f.Write(BitConverter.GetBytes(checked((int)f.Length-8)),0,4);
    f.Position=42;f.Write(BitConverter.GetBytes(checked((int)f.Length-46)),0,4);f.Flush(true);
   }
  }
 }
 static string Q(string s){return "\""+s+"\"";}
 static void Execute(string args,string input=null){
  using(var p=Process.Start(new ProcessStartInfo(Flac,"-s "+args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=input!=null})){
   try{p.PriorityClass=ProcessPriorityClass.BelowNormal;}catch{}
   if(input!=null){
    try{using(var source=MeetingVault.Open(input))using(var sink=p.StandardInput.BaseStream)source.CopyTo(sink);}
    catch{try{p.Kill();}catch{}throw;}
   }
   if(!p.WaitForExit(600000)){p.Kill();throw new TimeoutException("FLAC");}
   if(p.ExitCode!=0)throw new Exception("FLAC • code "+p.ExitCode);
  }
 }
 public static string Unpack(string path){
  string dest=Path.Combine(Path.GetDirectoryName(path),".lecture-"+Guid.NewGuid().ToString("N")+".wav");
  try{
   if(MeetingVault.Encrypted(path))Execute("-d -o "+Q(dest)+" -",path);
   else Execute("-d -o "+Q(dest)+" "+Q(path));
   return dest;
  }
  catch{if(File.Exists(dest))File.Delete(dest);throw;}
 }
 public static WaveStream Play(string path,out string temp,out Stream backing){
  temp=null;backing=null;
  bool flac=path.EndsWith(".flac",StringComparison.OrdinalIgnoreCase);
  if(!MeetingVault.Encrypted(path)){
   if(!flac)return new WaveFileReader(path);
   try{return new MediaFoundationReader(path);}catch{}
  }else{
   backing=MeetingVault.Open(path);
   try{
    if(!flac)return new WaveFileReader(backing);
    return new StreamMediaFoundationReader(backing,new MediaFoundationReader.MediaFoundationReaderSettings());
   }catch{backing.Dispose();backing=null;if(!flac)throw;}
  }
  temp=Unpack(path);
  try{
   backing=new FileStream(temp,FileMode.Open,FileAccess.Read,FileShare.None,65536,FileOptions.DeleteOnClose);
   return new WaveFileReader(backing);
  }catch{if(backing!=null)backing.Dispose();if(File.Exists(temp))File.Delete(temp);throw;}
 }
 static string HashPcm(string f){
  using(var r=new WaveFileReader(f))using(var sha=SHA256.Create()){
   if(r.WaveFormat.SampleRate!=16000||r.WaveFormat.Channels!=1||r.WaveFormat.BitsPerSample!=16)throw new Exception("Format PCM");
   return Convert.ToBase64String(sha.ComputeHash(r));
  }
 }
 public static void Archive(string d){
  // Only transient files created in a new, marked session may be retired.
  string tag=Path.Combine(d,"capture.flac.tmp");
  if(!File.Exists(tag))return;
  var marker=File.ReadAllText(tag);
  if(marker!="SpokenMark-3:"+Path.GetFileName(d)&&marker!="EchoLocal-3:"+Path.GetFileName(d))return;
  foreach(string name in Names){
   string wav=Path.Combine(d,name+".wav"),dest=Path.ChangeExtension(wav,"flac");
   if(!File.Exists(wav))continue;
   if(MeetingVault.Encrypted(wav))throw new IOException("Piste déjà protégée");
   if((File.GetAttributes(wav)&FileAttributes.ReparsePoint)!=0)throw new IOException("Lien ignoré");
   string tmp=dest+".tmp-"+Guid.NewGuid().ToString("N");
   try{
    if(!File.Exists(dest))Execute("-5 -V -o "+Q(tmp)+" "+Q(wav));
    string test=Unpack(File.Exists(dest)?dest:tmp);
    try{if(HashPcm(wav)!=HashPcm(test))throw new IOException("Vérification FLAC échouée");}
    finally{File.Delete(test);}
    if(!File.Exists(dest))File.Move(tmp,dest);
    File.Delete(wav);
   }finally{if(File.Exists(tmp))File.Delete(tmp);}
  }
  File.Delete(tag);
 }
 public static string Mix(string d){
  foreach(string file in new[]{"mix-reconstitue.wav","mix.flac","mix.wav"}){
   string path=Path.Combine(d,file);if(File.Exists(path))return path;
  }return null;
 }
}

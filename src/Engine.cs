using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
sealed class LocalEngine: IDisposable {
 Process proc;
 string device;
 int threads;
 public string Info="";
 public LocalEngine(string dev,int jobs){device=dev;threads=jobs;}
 static string Q(string s){return "\""+s+"\"";}
 public void Decode(string wav,string output){
  string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Whisper");
  string bin=Path.Combine(dir,"Fast","spokenmark-engine.exe");
  string srt=output+".srt";
  if(File.Exists(srt))File.Delete(srt);
  if(proc==null||proc.HasExited){
   Dispose();
   var psi=new ProcessStartInfo(bin,"-m "+Q(Path.Combine(dir,"ggml-large-v3-turbo.bin"))+" -oved "+device+" -t "+threads+" -l auto --vad -vm "+Q(Path.Combine(dir,"vad.bin"))+" -ml 1 -sow -osrt -of "+Q(output)+" -f "+Q(wav)){
    WorkingDirectory=Path.GetDirectoryName(bin),UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardError=true,RedirectStandardOutput=true
   };
   psi.EnvironmentVariables["ECHO_STREAM"]="1";
   // An installed MSIX is read-only. Never put device caches next to bundled weights.
   if(device=="GPU"){
    var cache=Path.Combine(Path.GetDirectoryName(Speech.Root),"OpenVINO",typeof(LocalEngine).Assembly.GetName().Version.ToString());
    if(!Speech.DiskRoom(new DriveInfo(Path.GetPathRoot(cache)).AvailableFreeSpace))throw new IOException("Cache GPU");
    Directory.CreateDirectory(cache);
    psi.EnvironmentVariables["SPOKENMARK_OV_CACHE"]=cache;
   }
   psi.EnvironmentVariables["OPENVINO_TELEMETRY_OPTOUT"]="1";
   proc=Process.Start(psi);
   try{proc.PriorityClass=ProcessPriorityClass.BelowNormal;}catch{}
   proc.OutputDataReceived+=delegate{};proc.BeginOutputReadLine();
  }else{
   var b=Encoding.UTF8.GetBytes(wav+"\n"+output+"\n");
   proc.StandardInput.BaseStream.Write(b,0,b.Length);proc.StandardInput.BaseStream.Flush();
  }
  var p=proc;Info="";
  var watch=Task.Factory.StartNew(delegate(){
   string l;
   while((l=p.StandardError.ReadLine())!=null){
    if(l.Contains("auto-detected language")||l.Contains("OpenVINO model loaded")||l.Contains("failed to"))Info+=l+"\n";
    if(l=="ECHO_DONE")return true;
   }
   return false;
  });
  if(!watch.Wait(600000)||!watch.Result||!File.Exists(srt))throw new Exception("Échec du moteur local "+device+". "+Info);
 }
 public long Peak{get{return proc.PeakWorkingSet64;}}
 public void Dispose(){
  if(proc==null)return;
  try{if(!proc.HasExited){proc.StandardInput.Close();if(!proc.WaitForExit(3000))proc.Kill();}}catch{}finally{proc.Dispose();proc=null;}
 }
}

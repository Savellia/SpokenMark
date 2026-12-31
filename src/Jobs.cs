using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Runtime.InteropServices;
using NAudio.Wave;
static class Speech {
 public static string Root=Path.Combine(UserData.Root,"Audio");
 static string engine=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Whisper");
 public static string pref=Path.Combine(Path.GetDirectoryName(Root),"moteur.txt");
 public static string Config { get{try{return File.ReadAllText(pref).Trim();}catch{return "Auto";}}}
 public static string PathIn(string d,string name){return Path.Combine(d,name);}
 static LocalEngine local;
 static string device="";static int jobs=5;
 static bool failedGpu,failedNative;
 static bool pauseRequested;
 static readonly Stopwatch lastDecode=new Stopwatch();
 static byte[] windowBuffer;
 [StructLayout(LayoutKind.Sequential)]
 struct MemoryInfo {
  public uint size,load;
  public ulong physical,free,commit,available,address,unused,extended;
 }
 [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemoryInfo m);
 [DllImport("kernel32.dll")] static extern bool QueryUnbiasedInterruptTime(out ulong ticks);
 internal static double AwakeSeconds(){
  ulong ticks;return QueryUnbiasedInterruptTime(out ticks)?ticks/10000000.0:Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;
 }
 internal enum Budget { Wait,Normal,Economy }
 static bool economy;
 static bool gpuRoom;
 // Reserve additional headroom before starting an encoder. Once loaded, its
 // memory is already reflected in the warm-worker budget.
 internal static bool GpuRoom(ulong free,ulong commit){return free>=6144&&commit>=7168;}
 internal static bool DiskRoom(long available){return available>=4096L*1024*1024;}
 static void YieldForPressure(){
  if(local!=null&&device=="GPU")failedGpu=true;
  Release();
 }
 internal static string SelectDevice(string mode,bool available,bool reduced,bool gpuReady,bool gpuFailed,bool nativeFailed){
  if(!available||nativeFailed||mode=="Référence")return "Référence";
  return reduced||!gpuReady||gpuFailed||mode=="CPU"?"native":"GPU";
 }
 static readonly HashSet<string> deferred=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 internal static Budget Plan(ulong physical,ulong free,ulong commit,bool warm,bool reduced,bool recording){
  if(warm){
   if(free<512||commit<768||reduced&&recording)return Budget.Wait;
   return reduced?Budget.Economy:Budget.Normal;
  }
  if(free>=2200&&commit>=3072)return Budget.Normal;
  // Only for completed calls. Keep the same weights and decoding options.
  // Allow some paging only on systems with substantial commit headroom.
  if(!recording&&physical>=8192&&free>=1024&&commit>=5120)return Budget.Economy;
  return Budget.Wait;
 }
 static bool Recording(){
  try{
   foreach(string d in Directory.GetDirectories(Root))
    if((File.GetAttributes(d)&FileAttributes.ReparsePoint)==0&&File.Exists(PathIn(d,"capture.lock"))&&Live(d))return true;
   return false;
  }catch{return true;}
 }
 static Budget Room(bool warm,bool live){
  var m=new MemoryInfo{size=(uint)Marshal.SizeOf(typeof(MemoryInfo))};
  if(!GlobalMemoryStatusEx(ref m))return Budget.Wait;
  if(!warm)gpuRoom=GpuRoom(m.free>>20,m.available>>20);
  var plan=Plan(m.physical>>20,m.free>>20,m.available>>20,warm,economy,live);
  return plan==Budget.Economy&&Recording()?Budget.Wait:plan;
 }
 static bool Ready(string dir,bool live){
  var plan=Room(local!=null,live);
  if(plan!=Budget.Wait){
   economy=plan==Budget.Economy;
   deferred.Remove(dir);
   Mode(live);
   return true;
  }
  // Yield the reader, audio handle and decoder. Never hold the entire queue
  // behind an in-place wait in the middle of a WAV file.
  YieldForPressure();
  deferred.Add(dir);pauseRequested=true;
  SetState(PathIn(dir,"etat.txt"),"Mémoire faible • reprise automatique");
  return false;
 }
 static void SetState(string path,string value){
  if(!File.Exists(path)||MeetingVault.ReadText(path)!=value)Save(path,value);
 }
 public static void Save(string p,string content){
  if(MeetingVault.Content(Path.GetFileName(p))&&MeetingVault.Protected(Path.GetDirectoryName(p))){
   MeetingVault.WriteText(p,content,true);return;
  }
  string tmp=p+".saving";
  for(int n=0;;n++){
   try{File.WriteAllText(tmp,content,Encoding.UTF8);if(File.Exists(p))File.Replace(tmp,p,null);else File.Move(tmp,p);return;}
   catch(IOException){if(n==6)throw;Thread.Sleep(40);}
  }
 }
 public static void Retry(string d){
  TranscriptTrash.Change(delegate{
   if(Live(d)||File.Exists(PathIn(d,"pending")))return;
   Save(PathIn(d,"attempt"),Guid.NewGuid().ToString("N"));
   Queue(d);
  });
 }
 public static void Queue(string folder){
  Save(PathIn(folder,"etat.txt"),"En attente");Save(PathIn(folder,"pending"),"");
  if(!File.Exists(PathIn(folder,"apres"))||!Live(folder))Start();
 }
 public static void Start(){
  Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--queue"){UseShellExecute=false,CreateNoWindow=true}).Dispose();
 }
 public static void Resume(){
  Directory.CreateDirectory(Root);
  foreach(var d in Directory.GetDirectories(Root))if(File.Exists(PathIn(d,"pending"))&&(!Paused(d)||MeetingVault.Protected(d))){Start();break;}
 }
 public static bool Live(string d){return AudioFiles.Busy(PathIn(d,"capture.lock"))||AudioFiles.Busy(PathIn(d,"mix.wav"))||AudioFiles.Busy(PathIn(d,"secours.wav"));}
 static bool Paused(string d){return File.Exists(PathIn(d,"pause"));}
 static void Release(){lastDecode.Reset();if(local!=null){local.Dispose();local=null;}}
 // Called exclusively by the queue owner after capture has released its lock.
 // Pausing speech recognition must not postpone protection of a closed recording.
 internal static void PrepareClosed(string d){
  if(Live(d)||!MeetingVault.Protected(d)||!MeetingVault.PlainItem(d)||!MeetingVault.PlainItem(Root))return;
  foreach(string p in Directory.EnumerateFiles(d)){
   string name=Path.GetFileName(p);
   if(!MeetingVault.PlainItem(p))throw new IOException();
   // Only recomputable decoder/encoder scratch files. A recording is never scratch.
   if(Regex.IsMatch(name,@"\A(?:(?:participants|micro|secours)(?:\.[0-9a-f]{32})?\.auto2?\.srt\.\d+(?:\.wav|\.writing\.srt)|\.lecture-[0-9a-f]{32}\.wav|(?:micro|mix|participants)\.flac\.tmp-[0-9a-f]{32})\z"))
    File.Delete(p);
  }
  if(File.Exists(PathIn(d,"capture.flac.tmp"))){
   SetState(PathIn(d,"etat.txt"),"Vérification FLAC");
   try{AudioFiles.Archive(d);}catch{ /* Keep and protect WAV if compression failed. */ }
  }
  SetState(PathIn(d,"etat.txt"),"Chiffrement local");
  foreach(string p in Directory.EnumerateFiles(d))
   if(MeetingVault.Content(Path.GetFileName(p))&&!MeetingVault.Encrypted(p))MeetingVault.ProtectFile(p);
 }
 public static void Worker(){
  var protectedFolders=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  using(var mutex=new Mutex(false,"Local\\SpokenMarkWhisper")){
   try{if(!mutex.WaitOne(5000))return;}catch(AbandonedMutexException){}
   try{
    while(true){
     bool more=false,waitForAudio=false,waitForMemory=false;
     foreach(var d in Directory.GetDirectories(Root)){
      string flag=PathIn(d,"pending"),state=PathIn(d,"etat.txt");
      if(!File.Exists(flag))continue;
      if((File.GetAttributes(d)&FileAttributes.ReparsePoint)!=0)continue;
      try{
       bool live=Live(d);
     if(Paused(d)&&(live||protectedFolders.Contains(d)||!MeetingVault.Protected(d)))continue;
       if(live&&!File.Exists(PathIn(d,"capture.lock"))){more=waitForAudio=true;continue;}
       if(live&&File.Exists(PathIn(d,"apres")))continue;
       waitForAudio|=live;
       more=true;
       if(!live&&File.Exists(PathIn(d,"capture.lock"))){
        foreach(var stem in AudioFiles.Names)AudioFiles.CheckHeader(PathIn(d,stem+".wav"),true);
        File.Delete(PathIn(d,"capture.lock"));
       }
       if(!live&&AudioFiles.Mix(d)==null)throw new IOException("Fichier audio manquant");
       if(!live&&protectedFolders.Add(d))PrepareClosed(d);
     if(Paused(d))continue;
     if(deferred.Contains(d)&&!Ready(d,live)){waitForMemory=true;continue;}
       ProcessAudio(d,live);
       waitForMemory|=deferred.Contains(d);
       if(pauseRequested||Paused(d)){Release();continue;}
       if(live)continue;
       Release();
       string result="Transcription terminée";
       if(File.Exists(PathIn(d,"capture.flac.tmp"))){
        Save(state,"Vérification FLAC");
        if(MeetingVault.Protected(d))result+=" • WAV conservé";
      else try{AudioFiles.Archive(d);}catch(Exception ex){result+=" • WAV conservé • "+ex.Message;}
       }
       if(MeetingVault.Protected(d)){Save(state,"Chiffrement local");MeetingVault.Finish(d);}
       Save(state,result);File.Delete(flag);
      }catch(Exception e){
       Release();
       if(Live(d)){SetState(state,"Enregistrement • transcription différée");continue;}
       string failure="Échec • "+e.Message;
       try{MeetingVault.Finish(d);}catch{failure="Échec du chiffrement • fichiers possiblement en clair. Vérifie l’espace libre et relance la transcription.";}
       Save(state,failure);File.Delete(flag);
      }
     }
     if(!more)return;
     if(local!=null&&Room(true,waitForAudio)==Budget.Wait)YieldForPressure();
    else if(local!=null&&lastDecode.Elapsed.TotalSeconds>=35)Release();
     if(waitForAudio||waitForMemory)Thread.Sleep(waitForAudio?3200:5000);
    }
   }finally{Release();mutex.ReleaseMutex();}
  }
 }
 class Line {public TimeSpan start,end;public string text;public readonly List<TimeSpan> words=new List<TimeSpan>();}
 class Preview {
  public string key;
  public readonly Dictionary<string,long> cursor=new Dictionary<string,long>();
  public readonly List<Line> lines=new List<Line>();
  public int published=-1;
 }
 static Preview liveState;
 static string Stamp(TimeSpan t){return t.ToString(@"hh\:mm\:ss\,fff");}
 static string Q(string path){return "\""+path+"\"";}
 // The optional native helper is compiled for AVX2. Older PCs use the
 // original multi-architecture CPU build without launching that helper.
 [DllImport("kernel32.dll")] static extern bool IsProcessorFeaturePresent(uint feature);
 internal static bool Accelerated(){
  return Environment.Is64BitProcess&&IsProcessorFeaturePresent(40)&&
    File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Whisper","Fast","spokenmark-engine.exe"));
 }
 static void Mode(bool live){
  string mode=Config;
  bool available=Speech.Accelerated();
#if TEST
  available=true;
#endif
  string newDev=SelectDevice(mode,available,economy,gpuRoom&&!live&&!Recording(),failedGpu,failedNative);
  int newJobs=economy?2:live?3:5;
  if(device!=newDev||jobs!=newJobs){Release();device=newDev;jobs=newJobs;}
 }
 static void Decode(string wav,string output,bool live){
  for(int attempt=0;attempt<3;attempt++){
   Mode(live);
   if(device=="Référence"){
    var psi=new ProcessStartInfo(PathIn(engine,"whisper-cli.exe"),"-m ggml-large-v3-turbo.bin -t "+jobs+" -l auto --vad -vm vad.bin -ml 1 -sow -osrt -of "+Q(output)+" -f "+Q(wav)){WorkingDirectory=engine,UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true};
    using(var p=Process.Start(psi)){
     try{p.PriorityClass=ProcessPriorityClass.BelowNormal;}catch{}
     p.OutputDataReceived+=delegate{};p.BeginOutputReadLine();p.ErrorDataReceived+=delegate{};p.BeginErrorReadLine();
     if(!p.WaitForExit(600000)){p.Kill();throw new TimeoutException("Whisper");}
     if(p.ExitCode!=0||!File.Exists(output+".srt"))throw new Exception("Whisper • code "+p.ExitCode);
    }return;
   }
   try{
    if(local==null)local=new LocalEngine(device,jobs);
    local.Decode(wav,output);lastDecode.Restart();return;
   }catch(Exception ex){
    Release();if(device=="GPU")failedGpu=true;else failedNative=true;
    File.AppendAllText(PathIn(Path.GetDirectoryName(wav),"moteur.log"),DateTime.Now+" • repli après "+device+" • "+ex.GetType().Name+Environment.NewLine);
   }
  }throw new Exception("Aucun moteur disponible");
 }
 static void AddLines(List<Line> lines,string text,string who,long at,int offset,bool rescue,string track){
  var shift=TimeSpan.FromMilliseconds(at/32.0+(track=="secours"?offset:0));
  Line current=null;
  foreach(string block in Regex.Split(text.Trim(),@"\r?\n[ \t]*\r?\n")){
   if(String.IsNullOrWhiteSpace(block))continue;
   var m=Regex.Match(block,@"(\d\d:\d\d:\d\d,\d{3}) --> (\d\d:\d\d:\d\d,\d{3})[ \t]*(?:\r?\n([\s\S]*))?$");
   if(!m.Success)throw new InvalidDataException("Sous-titre illisible");
   string word=m.Groups[3].Value.Trim();
   if(word.Length==0)continue; // Whisper sometimes emits an empty time marker.
   var a=TimeSpan.Parse(m.Groups[1].Value.Replace(',','.'),System.Globalization.CultureInfo.InvariantCulture)+shift;
   var b=TimeSpan.Parse(m.Groups[2].Value.Replace(',','.'),System.Globalization.CultureInfo.InvariantCulture)+shift;
   if(track=="participants"&&rescue&&a.TotalMilliseconds>=offset)continue;
   if(b<a)throw new InvalidDataException("Horodatage inversé");
   bool single=!Regex.IsMatch(word,@"\s");
   if(current==null||!single||current.words.Count==0||a<current.words[current.words.Count-1]||
      (a-current.end).TotalMilliseconds>650||current.text.Length>142||
      Regex.IsMatch(current.text,@"[.!?…][»”""']?$")){
    current=new Line{start=a,end=b,text=who+"   "+word};
    lines.Add(current);
   }else{
    current.text+=" "+word;
    if(b>current.end)current.end=b;
   }
   if(single)current.words.Add(a);
  }
 }
 static string WordIndex(List<Line> lines,string subtitles){
  var timing=new StringBuilder(PlaybackCue.Tag(subtitles)).AppendLine();
  foreach(var l in lines){
   foreach(var time in l.words)timing.Append((time.Ticks/TimeSpan.TicksPerMillisecond).ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(' ');
   timing.AppendLine();
  }
  return timing.ToString();
 }
 static string Subs(List<Line> lines){
  var subs=new StringBuilder();int i=0;
  foreach(var l in lines)subs.AppendLine((++i).ToString()).AppendLine(Stamp(l.start)+" --> "+Stamp(l.end)).AppendLine(l.text).AppendLine();
  return subs.ToString();
 }
 static void Publish(string d,string note,List<Line> lines,bool final){
  lines.Sort(delegate(Line a,Line b){return a.start.CompareTo(b.start);});
  var txt=new StringBuilder(note);
  foreach(var l in lines)txt.AppendLine(Stamp(l.start).Replace(',','.')+"   "+l.text).AppendLine();
  if(lines.Count==0)txt.AppendLine(final?"Aucune parole détectée.":"En attente des premières paroles…");
  if(final){
   string subs=Subs(lines);
   Save(PathIn(d,"transcript.words"),WordIndex(lines,subs));
   Save(PathIn(d,"transcript.srt"),subs);
  }
  string output=PathIn(d,final?"transcript.txt":"brouillon.txt");string value=txt.ToString();
  if(final)Save(output,value);else SetState(output,value);
 }
 static int Window(byte[] data,int n,bool full,out bool voicePresent){
  int quiet=0,best=0,cut=0,voice=0,firstVoice=n;
  for(int j=0;j+640<=n;j+=640){
   double power=0;
   for(int k=j;k<j+640;k+=2){double x=BitConverter.ToInt16(data,k);power+=x*x;}
   if(power<320*65*65){
    quiet++;
    if(j>=32000*16&&quiet>best){best=quiet;cut=j+640-quiet*320;}
    // Give language auto-detection a new context after a substantial pause.
    // Keep half the silence on each side so we never drop edge consonants.
    if(voice>=45&&quiet>=50){cut=j+640-quiet*320;best=quiet;break;}
   }else{quiet=0;if(voice++==0)firstVoice=j;}
  }
  // Speech seen only in the look-ahead belongs to the next window.
  int used=best>=50||(full&&best>=6)?cut:n;
  voicePresent=firstVoice<used;
  return used;
 }
 public static void Run(string d){try{ProcessAudio(d,false);}finally{Release();}}
 static void ProcessAudio(string d,bool live){
  if(local==null)economy=false;
  Mode(live);pauseRequested=false;
  bool rescue=File.Exists(PathIn(d,"secours.wav"));
  int offset=rescue?int.Parse(File.ReadAllText(PathIn(d,"offset.txt"))):0;
  string note=rescue?"Secours audio à partir de "+Stamp(TimeSpan.FromMilliseconds(offset))+". Avant ce point, les participants peuvent être absents.\r\n\r\n":"";
  string state=PathIn(d,"etat.txt");
  string attempt=PathIn(d,"attempt");
  string suffix=File.Exists(attempt)?File.ReadAllText(attempt).Trim():"";
  if(!Regex.IsMatch(suffix,"^([0-9a-f]{32})?$"))throw new IOException("Identifiant de traitement incorrect");
  if(suffix!="")suffix="."+suffix;
  // Only fully decided live windows advance the cursors. The final pass verifies
  // the complete timeline and reuses the already validated SRT files on disk.
  if(!live)liveState=null;
  else if(liveState==null||liveState.key!=d+suffix)liveState=new Preview{key=d+suffix};
  var lines=live?liveState.lines:new List<Line>();int tracks=0;
  foreach(string track in new[]{"participants","secours","micro"}){
   string prefix=PathIn(d,track),wav=prefix+".wav",who=track=="micro"?"Moi":"Participants";
   if(!File.Exists(wav)&&File.Exists(prefix+".flac"))wav=prefix+".flac";
   if(!File.Exists(wav))continue;
   tracks++;int decoded=0;
   using(var stream=MeetingVault.Open(wav))
   using(WaveStream r=wav.EndsWith(".flac")?(WaveStream)new FlacWaveStream(stream):new WaveFileReader(stream)){
    if(r.WaveFormat.SampleRate!=16000||r.WaveFormat.Channels!=1||r.WaveFormat.BitsPerSample!=16)throw new Exception("Format de piste non pris en charge.");
     var data=windowBuffer??(windowBuffer=new byte[32000*27]);long length=r.Length;
     long cursor;
     if(live&&liveState.cursor.TryGetValue(track,out cursor)){
      if(cursor>length){liveState=null;throw new IOException("Piste raccourcie");}
      r.Position=cursor;
     }
     if(!live)Save(state,"Analyse • "+who);
     double spent=0,coverage=0;bool sound=false;
     while(r.Position<length){
      if(Paused(d)){pauseRequested=true;Release();return;}
      long at=r.Position;
      if(live&&length-at<=data.Length)break;
      int n=r.Read(data,0,data.Length);if(n==0)break;
      bool voice;
      n=Window(data,n,at+n<length,out voice);
      r.Position=at+n;
      if(!voice){if(live)liveState.cursor[track]=r.Position;continue;}
      sound=true;
      string part=prefix+suffix+".auto2.srt."+at,cache=part+".srt";
      if(!File.Exists(cache)){
       if(live&&decoded>=1)break;
       if(!Ready(d,live))return;
       var eta=coverage>0?(" • ≈ "+Math.Max(1,(int)Math.Ceiling(spent*(length-at)/coverage/60))+" min"):"";
       Save(state,(live?"Direct":"Transcription")+" • "+who+" • "+(at*100/length)+" % • "+(economy?"CPU éco":device)+eta);
       string audio=part+".wav",draft=part+".writing";
       double started=AwakeSeconds();
       try{
        using(var writer=new WaveFileWriter(audio,r.WaveFormat))writer.Write(data,0,n);
        Decode(audio,draft,live);Save(state,(live?"Direct":"Transcription")+" • "+who+" • "+(r.Position*100/length)+" % • "+(economy?"CPU éco":device)+eta);
        var text=File.ReadAllText(draft+".srt");
        AddLines(new List<Line>(),text,who,at,offset,rescue,track);
        if(MeetingVault.Protected(d)){MeetingVault.WriteText(cache,text,false);File.Delete(draft+".srt");}
        else File.Move(draft+".srt",cache);
       }finally{
       try{if(File.Exists(audio))File.Delete(audio);}
       finally{if(File.Exists(draft+".srt"))File.Delete(draft+".srt");}
      }
       decoded++;spent+=AwakeSeconds()-started;coverage+=n;
       AddLines(lines,MeetingVault.ReadText(cache),who,at,offset,rescue,track);
       if(!live)Publish(d,note,new List<Line>(lines),false);
      }else AddLines(lines,MeetingVault.ReadText(cache),who,at,offset,rescue,track);
      if(live)liveState.cursor[track]=r.Position;
     }
     if(!sound&&!live&&!(rescue&&track=="participants"))note+=who+" • piste sans signal significatif.\r\n";
    }
  }
  if(tracks==0&&!live)throw new IOException("Aucune piste exploitable");
  if(live&&lines.Count==liveState.published)return;
  if(live&&lines.Count==0)SetState(state,"En direct • attente de parole");
  Publish(d,note,lines,!live);
  if(live)liveState.published=lines.Count;
 }
}

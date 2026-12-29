using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Windows.Forms;
using System.Drawing;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

class Entry {
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
 [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,int message,IntPtr wp,IntPtr lp);
 public static readonly int ActivatePanel=RegisterWindowMessage("SpokenMark.Show.318e32b6-06e2-46c2-80f0-e658c1ff7f9a");

 [STAThread] static int Main(string[] args){
  AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender,ResolveEventArgs e){
   using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(new AssemblyName(e.Name).Name)){
    if(s==null)return null;
    using(var m=new MemoryStream()){s.CopyTo(m);return Assembly.Load(m.ToArray());}
   }
  };
  try{return Run(args);}catch(Exception e){
   try{File.WriteAllText(Path.Combine(UserData.Root,"diagnostic.log"),DateTime.Now+" "+e.ToString());}catch{}
   if(args.Length==0)Ui.Alert(null,e.Message,Lang.T("Démarrage impossible","Cannot start"));
   return 1;
  }
 }
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 static int Run(string[] args){
#if TEST
  if(args.Length>0 && args[0]=="--test"){
   try{Tests.Run();return 0;}catch(Exception ex){File.WriteAllText("test.txt",ex.ToString());return 1;}
  }
  if(args.Length>0&&args[0]=="--speech-test"){try{Speech.Run(Environment.CurrentDirectory);return 0;}catch(Exception ex){File.WriteAllText("speech-error.txt",ex.ToString());return 1;}}
  if(args.Length>0&&args[0]=="--check-output"){
   return Detect.Check();}
#endif
  if(args.Length==3&&args[0]=="--meeting-mic"){
   int status=1;
   var worker=new System.Threading.Thread(new System.Threading.ThreadStart(delegate{
    try{status=MeetingControls.Serve(args[1],args[2]);}catch{}
   })){IsBackground=true};
   worker.SetApartmentState(System.Threading.ApartmentState.MTA);worker.Start();worker.Join();return status;
  }
  if(args.Length>0&&args[0]=="--queue"){Speech.Worker();return 0;}
  if(args.Length>0&&args[0]=="--reader"){Application.EnableVisualStyles();Application.Run(new ReaderForm());return 0;}
  // An existing object can belong to a secondary reader after the original owner exits.
  // Never create a monitor unless this thread actually holds the mutex.
  using(var mutex=new System.Threading.Mutex(false,"Local\\SpokenMarkRecorder")){
   bool acquired=false;
   try{acquired=mutex.WaitOne(0);}catch(System.Threading.AbandonedMutexException){acquired=true;}
   if(acquired){
    try{
     Application.EnableVisualStyles();
     bool setupChrome=false;
     try{CaptureChoice.Ensure(delegate{setupChrome=CaptureChoice.Ask();return setupChrome;});}
     catch{Ui.Alert(null,Lang.T("Impossible de mémoriser le choix de capture. Aucun enregistrement ne démarrera.","The recording choice could not be saved. No recording will start."),Lang.T("Stockage indisponible","Storage unavailable"));return 1;}
     var app=new Dashboard(Array.IndexOf(args,"--tray")>=0);
     if(setupChrome&&CaptureChoice.Follow)app.ConfigureMeetOnce();
     Modules.ResumeShare();
     Application.Run(app);
    }
    finally{mutex.ReleaseMutex();}
    return 0;
   }
  }
  if(args.Length==0&&ActivatePanel!=0)PostMessage(new IntPtr(0xffff),ActivatePanel,IntPtr.Zero,IntPtr.Zero);
  return 0;
 }
}

class Detect { public static int Check(){   for(int i=0;i<30;i++){
    using(var d=Detect.PlayingTeams())if(d!=null){File.WriteAllText("route.txt",d.FriendlyName);return 0;}
    System.Threading.Thread.Sleep(100);
   }return 1;
  }

 delegate bool Callback(IntPtr h,IntPtr l);
 [DllImport("user32.dll")] static extern bool EnumWindows(Callback cb, IntPtr l);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder s,int n);
 [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access,bool inherit,int id);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process,int flags,StringBuilder name,ref int length);
 [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
 internal static string Name(int pid){
  if(pid<=0)return "";
  IntPtr handle=OpenProcess(0x1000,false,pid);
  if(handle!=IntPtr.Zero){
   try{
    int len=1024;var path=new StringBuilder(len);
    if(QueryFullProcessImageName(handle,0,path,ref len))return Path.GetFileNameWithoutExtension(path.ToString()).ToLowerInvariant();
   }finally{CloseHandle(handle);}
  }
  try{using(var p=Process.GetProcessById(pid))return p.ProcessName.ToLowerInvariant();}catch{return "";}
 }
 static readonly Regex browser=new Regex("^(chrome|msedge|firefox|brave|opera|vivaldi|arc|msedgewebview2|chrome_proxy|msedge_proxy)$",RegexOptions.CultureInvariant);
 public static string Match(string name,string title){
  if(name=="teams"||name=="ms-teams")return "Teams";
  if(!browser.IsMatch(name))return "";
  if(Regex.IsMatch(title,@"\b(Google Meet|Meet\s*[-–—:|]|meet\.google\.com|[a-z]{3}-[a-z]{4}-[a-z]{3}\b)",RegexOptions.IgnoreCase))return "Meet";
  if(Regex.IsMatch(title,@"\bMicrosoft Teams\b|\bteams\.(?:(?:live|microsoft)\.com|cloud\.microsoft|microsoft\.us)|\| Teams\b",RegexOptions.IgnoreCase))return "Teams";
  return "";
 }
 public static MMDevice PlayingTeams(){
  string endpoint=SessionProbe.Find(DataFlow.Render,delegate(int id){
   string n=Name(id);
   return (n=="ms-teams"||n=="teams"||n=="msedgewebview2")&&AppAudio.Root(id)==pid;
  });
  if(endpoint==null)return null;
  using(var e=new MMDeviceEnumerator())return e.GetDevice(endpoint);
 }
 public static int pid;
 public static string input,owner="",hold="";
 static readonly Regex candidate=new Regex("meet|teams|[a-z]{3}-[a-z]{4}-[a-z]{3}",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
 // Scope title hints to the actual audio owner. A Meet tab in another
 // Chrome process (including a dedicated profile) is not evidence here.
 internal sealed class Calls {
  readonly Dictionary<int,int> hints=new Dictionary<int,int>();
  internal void Add(int root,string service){
   if(root<=0||service=="")return;
   hints[root]=Get(root)|(service=="Teams"?1:2);
  }
  internal int Get(int root){int mask;return hints.TryGetValue(root,out mask)?mask:0;}
  internal bool Any{get{return hints.Count>0;}}
 }
 static Calls Windows(){
  var calls=new Calls();
  var t=new StringBuilder(512);
  EnumWindows(delegate(IntPtr h,IntPtr l){
   if(IsWindowVisible(h)&&GetWindowText(h,t,512)>0){
    string title=t.ToString();
    if(candidate.IsMatch(title)){
     int id;GetWindowThreadProcessId(h,out id);
     string app=Match(Name(id),title);
     if(app!="")calls.Add(AppAudio.Root(id),app);
    }
   }
   return true;
  },IntPtr.Zero);
  return calls;
 }
 internal static string Select(int hints,bool playing,string verified){
  if(verified=="Teams"&&(hints&1)!=0)return "Teams";
  if(verified=="Meet"&&(hints&2)!=0)return "Meet";
  if(playing||hints==3)return "";
  return hints==1?"Teams":hints==2?"Meet":"";
 }
 public static string Scan(bool allowPlayback=true){
  Calls calls=hold==""?Windows():null;
  string appName="",processName="";int root=0;
  bool MatchSession(int id,bool playing){
   string n=Name(id);if(n=="")return false;
   bool teams=n=="ms-teams"||n=="teams";
   if(!teams&&!browser.IsMatch(n))return false;
   int actual=AppAudio.Root(id);
   if(hold!=""){
    if(actual!=pid)return false;
    root=pid;processName=owner;appName=hold;return true;
   }
   string found="";
   var web=n=="chrome"?CallBrowser.For(actual):null;
   if(web!=null){
    // A dedicated connection is authoritative only for its own browser.
    found=web.Active();
   }else{
    if(n=="msedgewebview2"){
     string parent=Name(actual);teams=parent=="ms-teams"||parent=="teams";
    }
    int hints=teams?1:calls.Get(actual);
    if(hints==0)return false;
    // Playback alone might just be a notification. Require live call
    // controls for listen-only starts and for competing service titles.
    string verified=playing||hints==3?CallProbe.Confirm(actual,hints):"";
    found=Select(hints,playing,verified);
   }
   if(found=="")return false;
   appName=found;root=actual;processName=n;return true;
  }
  string endpoint=SessionProbe.Find(DataFlow.Capture,id=>MatchSession(id,false));
  if(endpoint==null){
   if(!allowPlayback||hold!=""||!calls.Any||SessionProbe.Find(DataFlow.Render,id=>MatchSession(id,true))==null)return "";
  }
  input=endpoint;owner=processName;pid=root;return appName;
 }
}

// Mono PCM timeline. Loopback can stop delivering buffers during silence.
class Track {
 public long end;
 public Dictionary<long,short[]> blocks=new Dictionary<long,short[]>();
 public void Push(byte[] data,int size,WaveFormat fmt,long now,long written,int offset=0,long earliest=0){
  int frames=size/fmt.BlockAlign, count=(int)Math.Round(frames*16000.0/fmt.SampleRate);
  if(count==0)return;
  long start=now-count;
  if(end>=earliest&&Math.Abs(start-end)<1600)start=end;
  start=Math.Max(earliest,start);
  for(int i=0;i<count;i++){
   long pos=start+i;if(pos<written)continue;
   short[] block;
   if(!blocks.TryGetValue(pos/16000,out block))blocks[pos/16000]=block=new short[16000];
   int from=i*frames/count,to=Math.Max(from+1,(i+1)*frames/count);
   double sum=0;
   for(int f=from;f<to;f++)for(int c=0;c<fmt.Channels;c++){
    int j=offset+f*fmt.BlockAlign+c*fmt.BitsPerSample/8;
    sum+=fmt.BitsPerSample==32?BitConverter.ToSingle(data,j)*32767:BitConverter.ToInt16(data,j);
   }
   block[pos%16000]=(short)Math.Max(-32768,Math.Min(32767,sum/((to-from)*fmt.Channels)));
  }
  end=start+count;
 }
}
// The UI clock, peak levels and directory entry sizes are not proof that
// a microphone stem (or either of the other files) is still being written.
sealed class CaptureOutput:IDisposable {
 readonly FileStream stream;
 readonly WaveFileWriter writer;
 readonly long header;
 internal CaptureOutput(string path){
  stream=new FileStream(path,FileMode.Create,FileAccess.ReadWrite,FileShare.Read);
  try{
   writer=new WaveFileWriter(stream,new WaveFormat(16000,16,1));
   header=stream.Position;
  }catch{stream.Dispose();throw;}
 }
 internal void Write(byte[] data,int count){writer.Write(data,0,count);}
 internal void Verify(long samples){
  writer.Flush();
  if(stream.Length!=header+2*samples)throw new IOException(Lang.T("Piste audio incomplète.","Incomplete audio track."));
 }
 public void Dispose(){writer.Dispose();}
}
sealed class WriteHealth {
 long last;
 int alarm;
 internal WriteHealth(long now){last=now;}
 internal void Commit(long now){System.Threading.Interlocked.Exchange(ref last,now);System.Threading.Interlocked.Exchange(ref alarm,0);}
 internal bool Check(long now){
  return now-System.Threading.Interlocked.Read(ref last)>=8000&&System.Threading.Interlocked.Exchange(ref alarm,1)==0;
 }
 internal bool Stalled{get{return System.Threading.Volatile.Read(ref alarm)!=0;}}
}
class Capture : IDisposable {
 CaptureOutput file;
 Dictionary<Track,CaptureOutput> stems=new Dictionary<Track,CaptureOutput>();
 AppAudio loop;
 string directory;
 public volatile string warning="";
 long verified;
 public long Bytes{get{return System.Threading.Interlocked.Read(ref verified);}}
 public string micName=Lang.T("Non inclus","Not included");
 static int Scale(int value,int peak){return (int)(value*32767L/peak);}
 public int[] ReadPeaks(long start){
  int[] peaks=new int[3];
  lock(gate){
   short[] a=null,b=null;
   if(tracks.Count>0)tracks[0].blocks.TryGetValue(start/16000,out a);
   if(tracks.Count>1)tracks[1].blocks.TryGetValue(start/16000,out b);
   if(b!=null&&timeline!=null&&(!timeline.Confirmed(start)||!timeline.Confirmed(start+799)))b=null;
   for(int j=(int)(start%16000),end=j+800;j<end;j++){
    int x=a==null?0:a[j],y=b==null?0:b[j];
    peaks[0]=Math.Max(peaks[0],Math.Abs(x));peaks[1]=Math.Max(peaks[1],Math.Abs(y));
    peaks[2]=Math.Max(peaks[2],Math.Abs(x+y));
   }
   peaks[2]=Math.Min(32767,peaks[2]);
  }
  return peaks;
 }
 public int level;
 bool localOff;
 MicTimeline timeline;
 MicWatcher observer;
 long epoch;
 public bool muted {
  get{lock(gate)return localOff;}
  set{lock(gate){localOff=value;ResetMic();}}
 }
 void ResetMic(){
  epoch=clock.ElapsedMilliseconds*16;
  if(timeline!=null)timeline.Reset();
  quietMic=0;micLevel=0;
 }
 public void FollowMeeting(string app,int pid){
  lock(gate){timeline=new MicTimeline();ResetMic();}
  if(pid<=0||(app!="Teams"&&app!="Meet"))return;
  try{
   observer=new MicWatcher(pid,app,()=>clock.ElapsedMilliseconds*16,Observe);
  }catch{} // A missing provider must never open the microphone.
 }
 void Observe(MicState value,long start,long finish){
  lock(gate){
   if(file==null||timeline==null||start<epoch)return;
   timeline.Observe(value,start,finish);
   if(value!=MicState.Open){quietMic=0;micLevel=0;}
  }
 }
 public bool Unconfirmed {
  get{lock(gate){
   long now=clock.ElapsedMilliseconds*16;
   return timeline!=null&&tracks.Count>1&&!localOff&&warning==""&&timeline.At(now)!=MicState.Muted&&!timeline.Ready(now);
  }}
 }
 public bool CallPresent {
  get{lock(gate)return timeline!=null&&timeline.At(clock.ElapsedMilliseconds*16)!=MicState.Unknown;}
 }
 public string MicStatus {
  get{
   lock(gate){
    if(warning!="")return Lang.T("Indisponible","Unavailable");
    if(localOff||tracks.Count<2)return Lang.T("Micro exclu","Mic off");
    if(timeline==null)return "";
    long now=clock.ElapsedMilliseconds*16;
    if(timeline.At(now)==MicState.Muted)return Lang.T("Muet en réunion","Muted in call");
    if(waitingInput)return Lang.T("Micro en attente","Waiting for mic");
    if(!timeline.Ready(now))return Lang.T("État inconnu","Unknown");
    return "";
   }
  }
 }
 void MicPacket(Track t,byte[] buffer,int bytes,WaveFormat fmt,long now){
  if(localOff||warning!="")return;
  if(timeline==null){t.Push(buffer,bytes,fmt,now,written);return;}
  long earliest;
  int frames=bytes/fmt.BlockAlign;
  int keep=timeline.EligibleFrames(now,frames,fmt.SampleRate,out earliest);
  if(keep==0)return;
  t.Push(buffer,keep*fmt.BlockAlign,fmt,now,written,(frames-keep)*fmt.BlockAlign,earliest);
 }
#if TEST
 internal void TestState(MicState value,long first,long last){Observe(value,first,last);}
 internal void TestPacket(byte[] data,long now){lock(gate)MicPacket(tracks[1],data,data.Length,new WaveFormat(16000,16,1),now);}
#endif
 public void ApplicationAudio(int pid){
  var t=Add(null);
  loop=new AppAudio(pid,delegate(byte[] b,int n,WaveFormat format){
   lock(gate)if(file!=null)t.Push(b,n,format,clock.ElapsedMilliseconds*16,written);
  },delegate(string msg){isolationError=msg;});
 }
 public volatile bool fallback;
 public string outputId="",inputId="",outputName="";
 public volatile bool outputLost;
 public volatile string isolationError="";
 WasapiCapture microphone,backup;
 public int micLevel;
 public int quietSeconds,quietMic;
 public string SwitchOutput(){
  using(var d=Detect.PlayingTeams()){
   if(d==null)return null;
   if(d.ID==outputId&&!outputLost)return null;
   var capture=new WasapiLoopbackCapture(d);
   var fmt=capture.WaveFormat;
   Track t=tracks[0];
   capture.DataAvailable+=delegate(object sender,WaveInEventArgs e){
    lock(gate)if(file!=null&&backup==capture)t.Push(e.Buffer,e.BytesRecorded,fmt,clock.ElapsedMilliseconds*16,written);
   };
   capture.RecordingStopped+=delegate{if(backup==capture)outputLost=true;};
   try{capture.StartRecording();}catch{capture.Dispose();throw;}
   if(loop!=null){loop.Dispose();loop=null;}
   var old=backup;
   lock(gate){backup=capture;fallback=true;outputLost=false;outputId=d.ID;outputName=d.FriendlyName;quietSeconds=0;}
   devices.Add(capture);
   if(old!=null){devices.Remove(old);old.Dispose();}
   return outputName;
  }
 }
 // Do not open the Windows default microphone when a muted call has
 // only a playback session. Keep its track silent until the app uses an input.
 bool waitingInput;
 public void AwaitMicrophone(){
  Add(null);
  lock(gate){waitingInput=true;micName=Lang.T("En attente du micro de l’appel","Waiting for call microphone");}
 }
 public void Microphone(string id){
  WasapiCapture next=null;
  try{
   using(var en=new MMDeviceEnumerator())using(var d=String.IsNullOrEmpty(id)?en.GetDefaultAudioEndpoint(DataFlow.Capture,Role.Communications):en.GetDevice(id)){
    var t=tracks.Count>1?tracks[1]:Add(null);
    next=new WasapiCapture(d);
    var fmt=next.WaveFormat;
    if(fmt.Encoding!=WaveFormatEncoding.IeeeFloat&&!(fmt.Encoding==WaveFormatEncoding.Pcm&&fmt.BitsPerSample==16))throw new Exception();
    next.DataAvailable+=delegate(object sender,WaveInEventArgs a){
     long received=clock.ElapsedMilliseconds*16;
     lock(gate)if(file!=null&&microphone==next)MicPacket(t,a.Buffer,a.BytesRecorded,fmt,received);
    };
    next.RecordingStopped+=delegate{lock(gate)if(microphone==next){ResetMic();warning=Lang.T("Micro interrompu","Microphone disconnected");}};
    next.StartRecording();
    var old=microphone;
    lock(gate){ResetMic();microphone=next;waitingInput=false;inputId=d.ID;micName=d.FriendlyName;warning="";quietMic=0;}
    devices.Add(next);
    if(old!=null){devices.Remove(old);old.Dispose();}
   }
  }catch{if(next!=null&&next!=microphone)next.Dispose();warning=Lang.T("Micro indisponible","Microphone unavailable");}
 } List<WasapiCapture> devices=new List<WasapiCapture>();
 List<Track> tracks=new List<Track>();
 Stopwatch clock=new Stopwatch();
 long written;
 object gate=new object();
 public volatile string error;
 public TimeSpan Time{get{return clock.Elapsed;}}
 public Capture(string path){
  directory=Path.GetDirectoryName(Path.GetFullPath(path));file=new CaptureOutput(path);clock.Start();
 }
 public Track Add(WasapiCapture d){
    Track t=new Track();
  string stem=tracks.Count==0?"participants.wav":"micro.wav";
  stems.Add(t,new CaptureOutput(Path.Combine(directory,stem)));
  tracks.Add(t);
  if(d==null)return t;
  devices.Add(d);
  var fmt=d.WaveFormat;
  if(fmt.Encoding!=WaveFormatEncoding.IeeeFloat && !(fmt.Encoding==WaveFormatEncoding.Pcm && fmt.BitsPerSample==16))throw new Exception(Lang.T("Format audio incompatible. Choisis une sortie PCM standard.","Unsupported audio format. Select a standard PCM output."));
  d.DataAvailable+=delegate(object sender,WaveInEventArgs e){
   lock(gate)if(file!=null){long now=clock.ElapsedMilliseconds*16;if(t==tracks[0])t.Push(e.Buffer,e.BytesRecorded,fmt,now,written);else MicPacket(t,e.Buffer,e.BytesRecorded,fmt,now);}
  };
  d.RecordingStopped+=delegate(object sender,StoppedEventArgs e){if(tracks.IndexOf(t)>0){warning=Lang.T("Micro interrompu. Son distant seul.","Microphone disconnected. Only incoming audio is being recorded.");return;}error=e.Exception==null?Lang.T("Périphérique déconnecté","Device disconnected"):e.Exception.Message;};
  d.StartRecording();return t;
 }
 readonly int[] mix=new int[16000];
 readonly short[] pcm=new short[16000],silence=new short[16000];
 readonly byte[] encoded=new byte[32000];
 void WriteBlock(CaptureOutput writer,short[] from,int n){
  Buffer.BlockCopy(from,0,encoded,0,n*2);
  writer.Write(encoded,n*2);
 }
 public void Flush(long limit){
  lock(gate){
   if(file==null||limit<=written||writeFailed)return;
   while(written<limit){
    int n=(int)Math.Min(16000,limit-written);
    Array.Clear(mix,0,n);
    foreach(var t in tracks){
     short[] b;if(!t.blocks.TryGetValue(written/16000,out b))b=silence;
     if(t!=tracks[0]&&timeline!=null)timeline.Filter(b,written,n);
     WriteBlock(stems[t],b,n);if(t==tracks[0]){level=0;for(int j=0;j<n;j++)level=Math.Max(level,Math.Abs((int)b[j]));}
     if(t!=tracks[0]){micLevel=0;for(int z=0;z<n;z++)micLevel=Math.Max(micLevel,Math.Abs((int)b[z]));quietMic=micLevel<12&&MicStatus==""?quietMic+1:0;}else quietSeconds=level<12?quietSeconds+1:0;for(int i=0;i<n;i++)mix[i]+=b[i];
     t.blocks.Remove(written/16000);
    }
    for(int j=0;j<n;j+=800){int end=Math.Min(n,j+800);int peak=32767;for(int i=j;i<end;i++)peak=Math.Max(peak,Math.Abs(mix[i]));for(int i=j;i<end;i++)pcm[i]=(short)Scale(mix[i],peak);}
    WriteBlock(file,pcm,n);written+=n;
   }
   file.Verify(written);foreach(var stem in stems.Values)stem.Verify(written);
   System.Threading.Interlocked.Exchange(ref verified,written*2*(1+stems.Count));
   if(health!=null)health.Commit(AwakeMs());
  }
 }
 static long AwakeMs(){return (long)(Speech.AwakeSeconds()*1000);}
 System.Threading.Timer writerTimer;
 WriteHealth health;
 volatile bool stopping,writeFailed;
 int writing;
 public bool Stalled{get{return health!=null&&health.Stalled;}}
 // A second callback can still signal a stalled write while the first is in
 // the filesystem. Only one callback may advance the PCM timeline at a time.
 public void StartWriting(Action warn){
  health=new WriteHealth(AwakeMs());
  writerTimer=new System.Threading.Timer(delegate{
   if(stopping||writeFailed)return;
   if(health.Check(AwakeMs())&&!stopping){try{warn();}catch{}}
   if(System.Threading.Interlocked.Exchange(ref writing,1)!=0)return;
   try{
    if(!stopping)Flush((clock.ElapsedMilliseconds/1000-1)*16000);
   }catch(Exception e){
    writeFailed=true;error=Lang.T("Écriture audio impossible. ","Audio write failed. ")+e.Message;
   }finally{System.Threading.Interlocked.Exchange(ref writing,0);}
  },null,1000,500);
 }
 public void Dispose(){
  stopping=true;
  if(writerTimer!=null)writerTimer.Dispose();
  clock.Stop();
  if(observer!=null)observer.Dispose();
  try{if(loop!=null)loop.Dispose();foreach(var d in devices)d.Dispose();}
  finally{lock(gate){try{Flush(clock.ElapsedMilliseconds*16);}finally{var f=file;file=null;try{f.Dispose();}finally{foreach(var w in stems.Values)w.Dispose();}}}}
 }
}
class Pages:Panel {
 public int SelectedIndex{get{return focus;}set{if(focus==value)return;focus=value;ShowPage();}}
 int focus=0;
 public Panel[] pages=new Panel[4];
 public Action Changed;
 public Pages(){
  Dock=DockStyle.Fill;
  for(int n=0;n<4;n++){var p=new Panel{Dock=DockStyle.Fill,BackColor=Ui.Paper,Visible=n==0};pages[n]=p;Controls.Add(p);}
 }
 void ShowPage(){
  SuspendLayout();
  for(int n=0;n<4;n++)pages[n].Visible=n==focus;
  pages[focus].BringToFront();ResumeLayout(true);
  if(Changed!=null)Changed();
 }
}
class Header:Panel{
 public FlatButton[] nav=new FlatButton[4];public FlatButton live;
 public Header(Action<int> go){
  BackColor=Color.White;DoubleBuffered=ResizeRedraw=true;Size=new Size(1032,68);Dock=DockStyle.Top;
  var names=new[]{Lang.T("Capture","Record"),Lang.T("Transcriptions","Transcripts"),Lang.T("Recherche","Search"),Lang.T("Réglages","Settings")};
  int[] widths={97,162,122,107};int x=211;
  for(int n=0;n<4;n++){
   int i=n;var btn=Ui.Action(this,names[n],x,14,widths[n],39,()=>go(i));nav[n]=btn;btn.Quiet=true;x+=btn.Width+6;
  }
  live=Ui.Action(this,"",842,15,164,37,()=>go(0),false,Ui.RT);live.Quiet=true;
  SelectPage(0);
 }
 public void SelectPage(int n){
  for(int i=0;i<4;i++){nav[i].BackColor=i==n?Ui.Mint:Color.White;nav[i].ForeColor=i==n?Ui.Teal:Ui.Muted;}
 }
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;Ui.DrawMark(g,new Rectangle(27,16,36,36),Ui.Teal);
  using(var f=Ui.Face(14,true))Ui.LabelAt(g,"SpokenMark",f,Ui.Ink,72,0,133,67);
  using(var p=new Pen(Ui.Edge))g.DrawLine(p,0,Height-1,Width,Height-1);
 }
}
class Dashboard:SpokenForm {
 Color ink=Color.FromArgb(21,39,62);
 Label state,detail,stats; ScopeView scope; Timer animate=new Timer();
 Button start,folder;
 CheckBox mic,auto,syncMic;
 string lastMicStatus="";
 ComboBox output;
 List<MMDevice> devices=new List<MMDevice>();
 Timer timer=new Timer();
 Capture rec;
 string dir=Path.Combine(UserData.Root,"Audio");
 string source="",last="",message="";
 int misses,cycles;
 bool blocked,busy;
 protected override void WndProc(ref Message m){
  if(Entry.ActivatePanel!=0&&m.Msg==Entry.ActivatePanel&&tray!=null){OpenPanel();return;}
  base.WndProc(ref m);
 }
 NotifyIcon tray;
 bool exiting,hiddenStart;
 Icon liveIcon,pausedIcon;
 string previousWarning="";
 [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
 static Icon RecordingIcon(bool paused){
  using(var b=new Bitmap(32,32))using(var g=Graphics.FromImage(b)){
   if(paused){
    g.FillEllipse(Brushes.Orange,1,1,30,30);
    g.FillRectangle(Brushes.Black,10,9,4,14);g.FillRectangle(Brushes.Black,18,9,4,14);
   }else Ui.DrawMark(g,new Rectangle(0,0,32,32),Color.Firebrick);
   IntPtr h=b.GetHicon();try{return (Icon)Icon.FromHandle(h).Clone();}finally{DestroyIcon(h);}
  }
 }
 protected override void SetVisibleCore(bool visible){
  if(visible&&hiddenStart){hiddenStart=false;if(!IsHandleCreated)CreateHandle();visible=false;}
  base.SetVisibleCore(visible);
 }
 void OpenPanel(){Show();WindowState=FormWindowState.Normal;UpdateScopeTimer();Activate();}
 string MicDescription(){
  string status=rec.MicStatus;
  if(status=="")return Lang.T("Micro actif","Mic on");
  if(rec.Unconfirmed)return Lang.T("Micro coupé · état inconnu","Mic off · unknown state");
  return status;
 }
 void RefreshTray(){
  UpdateLive();bool live=rec!=null;
  tray.Icon=live?(warnedUnknown?pausedIcon:liveIcon):Icon;
  tray.Text=live?"SpokenMark • REC • "+MicDescription():"SpokenMark • "+(auto.Checked?Lang.T("Détection automatique","Automatic detection"):Lang.T("Mode manuel","Manual mode"));
 }
 Pages tabs;
 string sessionPath;
 FileStream guard;
 bool desktopTeams,alertRemote,alertLocal;
 int unsureTicks,stableTicks;
 void SetLoss(bool lost){
  if(warnedUnknown==lost)return;
  warnedUnknown=lost;RefreshTray();
  if(lost)tray.ShowBalloonTip(5000,Lang.T("Micro suspendu","Mic paused"),source=="Meet"?
   Lang.T("Reviens dans l’onglet Meet. Le micro reprend dès confirmation. Les participants restent enregistrés.","Return to the Meet tab. The microphone resumes once confirmed. Incoming audio continues."):
   Lang.T("Reprise automatique dès que l’état du micro est confirmé. Les participants restent enregistrés.","Mic audio resumes automatically once confirmed. Incoming audio continues."),ToolTipIcon.Warning);
 }
 bool warnedUnknown;
 int lastRebind=-20;
 string originalRemote="";
 string RemoteName(){return rec.fallback?Lang.T("Sortie complète • ","All output • ")+rec.outputName:originalRemote;}
 void SignalCheck(){
   if(rec.isolationError!=""&&!desktopTeams){rec.error=rec.isolationError;return;}
   int elapsed=(int)rec.Time.TotalSeconds;
   if(desktopTeams&&(rec.outputLost||rec.quietSeconds>=1||(!rec.fallback&&rec.isolationError!=""))){
    try{
     var now=rec.ReadPeaks(Math.Max(0,elapsed*16000L-3200));
     if(now[0]<12||rec.outputLost){
      string device=rec.SwitchOutput();
      if(device!=null){
       scope.SetSource(RemoteName(),rec.micName);
       tray.ShowBalloonTip(6000,Lang.T("Teams • secours audio","Teams • audio fallback"),Lang.T("Sortie complète, notifications comprises • ","All output, including notifications • ")+device,ToolTipIcon.Warning);
       File.AppendAllText(Path.Combine(sessionPath,"sortie.txt"),rec.Time.ToString()+" • "+device+Environment.NewLine);
      }
     }
    }catch{rec.outputLost=true;}
   }
   if((rec.outputLost||rec.quietSeconds>=30)&&!alertRemote){
    alertRemote=true;tray.ShowBalloonTip(5000,Lang.T("Vérifie la piste des participants","Check the participants track"),Lang.T("Silence prolongé ou sortie interrompue. Vérifie la source dans SpokenMark.","Extended silence or disconnected output. Check the source in SpokenMark."),ToolTipIcon.Warning);
   }
   if(rec.level>=12)alertRemote=false;
   if(mic.Checked&&rec.MicStatus==""&&rec.quietMic>=60&&!alertLocal){alertLocal=true;tray.ShowBalloonTip(5000,Lang.T("Micro sans signal depuis une minute","No microphone signal for one minute"),Lang.T("Si tu parles, vérifie le périphérique et le mode muet.","If you are speaking, check your device and mute settings."),ToolTipIcon.Warning);}
   if(rec.micLevel>=12)alertLocal=false;
   bool needsSync=source!=""&&mic.Checked&&syncMic.Checked;
   if(needsSync&&rec.Unconfirmed){
    stableTicks=0;
    if(++unsureTicks>=2)SetLoss(true);
   }else{
    unsureTicks=0;
    if(!needsSync||++stableTicks>=2)SetLoss(false);
   }
 }
 void OpenReader(){OpenPanel();tabs.SelectedIndex=1;}
 void OpenSearch(){OpenPanel();tabs.SelectedIndex=2;}
 Header head;
 Library library;
 Form search;
 Preferences prefs;
 void BadgeCount(int n){
  string title=n==0?Lang.T("Transcriptions","Transcripts"):Lang.T("Transcriptions  (","Transcripts  (")+n+")";
  if(head.nav[1].Text!=title)head.nav[1].Text=title;
 }
 void UpdateLive(){
  if(head==null)return;
  bool active=rec!=null;
  if(active&&rec.Stalled){
   head.live.BackColor=Ui.Red;head.live.ForeColor=Color.White;
   head.live.Text=Lang.T("⚠  Écriture","⚠  Write stalled");return;
  }
  if(active&&warnedUnknown){
   head.live.BackColor=Color.FromArgb(255,235,195);
   head.live.ForeColor=Color.FromArgb(122,63,0);
   head.live.Text=Lang.T("⚠  Suivi micro","⚠  Mic tracking");
   return;
  }
  head.live.BackColor=active?Color.FromArgb(255,230,232):Ui.Paper;
  head.live.ForeColor=active?Ui.Red:Ui.Muted;
  head.live.Text=active?(tabs.SelectedIndex==0?Lang.T("●    En cours","●    Recording"):"●    "+rec.Time.ToString(@"hh\:mm\:ss")):auto.Checked?Lang.T("●    En veille","●    Standby"):Lang.T("Mode manuel","Manual mode");
 }
 internal static bool AnimateCapture(bool visible,FormWindowState state,int page,bool recording){
  return visible&&state!=FormWindowState.Minimized&&page==0&&recording;
 }
 void UpdateScopeTimer(){
  if(exiting||IsDisposed||tabs==null)return;
  bool run=AnimateCapture(Visible,WindowState,tabs.SelectedIndex,rec!=null);
  if(run&&!animate.Enabled)scope.UpdateScope(rec,mic.Checked);
  animate.Enabled=run;
 }
 void ViewChanged(){
  if(exiting||IsDisposed||tabs==null||head==null)return;
  bool visible=Visible&&WindowState!=FormWindowState.Minimized;
  int i=tabs.SelectedIndex;
  head.SelectPage(i);UpdateLive();
  UpdateScopeTimer();
  if((i!=2||!visible)&&search!=null){
   var old=search;search=null;old.Dispose();
  }
  if(!visible)return;
  if(i==1&&library==null){
   library=new Library();library.CountChanged=BadgeCount;
   tabs.pages[1].Controls.Add(library);
  }else if(i==2&&search==null){
   try{
    search=Modules.Search();
    tabs.pages[2].Controls.Add(search);search.Show();
   }catch{
    if(search!=null)search.Dispose();search=null;tabs.SelectedIndex=0;
    Ui.Alert(this,Lang.T("Vérifie la présence du module SpokenMark-Search.exe et du connecteur dans le dossier SpokenMark.","Check that SpokenMark-Search.exe and the connector are in the SpokenMark folder."),Lang.T("Recherche indisponible","Search unavailable"));
   }
  }else if(i==3&&prefs==null){prefs=new Preferences(output,OpenAdvanced);tabs.pages[3].Controls.Add(prefs);}
  if(i!=1)RefreshCount();
 }
 void RefreshCount(){
  if(!Visible||tabs.SelectedIndex==1)return;
  try{
   int n=0;
   foreach(string d in Directory.EnumerateDirectories(dir))
    if(File.Exists(Path.Combine(d,"pending"))&&(!File.Exists(Path.Combine(d,"apres"))||!Speech.Live(d)))n++;
   BadgeCount(n);
  }catch(IOException){}catch(UnauthorizedAccessException){}
 }
 protected override bool ProcessCmdKey(ref Message msg,Keys key){
  int ix=(int)key-(int)(Keys.Control|Keys.D1);
  if(ix>=0&&ix<=3){tabs.SelectedIndex=ix;return true;}
  if(key==(Keys.Control|Keys.K)){OpenSearch();return true;}
  return base.ProcessCmdKey(ref msg,key);
 }
 void InstallLibrary(){
  tabs=new Pages();head=new Header(delegate(int n){tabs.SelectedIndex=n;});
  Controls.Add(tabs);Controls.Add(head);PerformLayout();
  var p=tabs.pages[0];int w=p.ClientSize.Width,h=p.ClientSize.Height;
  state=Ui.Text(p,Lang.T("Prêt à enregistrer","Ready to record"),26,15,w-310,43,19,true,Ui.LR);
  detail=Ui.Text(p,Lang.T("Détection automatique de Teams et Google Meet","Detect Teams and Google Meet automatically"),28,59,w-308,44,10,false,Ui.LR);
  start=Ui.Action(p,Lang.T("Enregistrer","Record"),w-239,28,211,46,null,true,Ui.RT);
  start.Font=Ui.Face(11,true);
  scope=Ui.Put(p,new ScopeView(),28,112,w-56,h-304,Ui.All);
  stats=Ui.Text(p,Lang.T("10 dernières secondes    ·    Mono 16 kHz","Last 10 seconds    ·    Mono 16 kHz"),29,h-188,w-64,28,9.3f,false,Ui.LRB);
  var switches=Ui.Put(p,new Sheet(),28,h-151,w-56,92,Ui.LRB);
  auto=Ui.Put(switches,new Switch{Text=Lang.T("Enregistrement automatique","Automatic recording"),Checked=CaptureChoice.Automatic},18,10,270,34);
  mic=Ui.Put(switches,new Switch{Text=Lang.T("Mon microphone","My microphone"),Checked=CaptureChoice.Microphone},305,10,216,34);
  syncMic=Ui.Put(switches,new Switch{Name="SyncMic",Text=Lang.T("Suivre le mode muet","Follow meeting mute"),Checked=CaptureChoice.Follow},542,10,w-624,34,Ui.LR);
  Ui.Text(switches,Lang.T("Dès la détection d’un appel","When a call is detected"),69,44,220,40,9.4f);
  Ui.Text(switches,Lang.T("Inclure ma voix","Include my voice"),356,44,165,40,9.4f);
  var hint=Ui.Text(switches,"",593,43,w-716,44,9.4f,false,Ui.LR);
  Action explain=delegate{
   hint.Text=syncMic.Checked?Lang.T("Micro coupé si muet ou état inconnu","Mic off when muted or unsure"):Lang.T("Micro actif même en mode muet","Mic stays on when muted");
   syncMic.AccessibleDescription=hint.Text;
  };explain();
  syncMic.CheckedChanged+=delegate{
   if(syncMic.Checked==CaptureChoice.Follow){explain();return;}
   try{CaptureChoice.SetFollow(syncMic.Checked);explain();detail.Text=IdleHint();}
   catch{syncMic.Checked=CaptureChoice.Follow;Ui.Alert(this,Lang.T("Choix non enregistré.","Setting not saved."),"SpokenMark");}
  };
  Ui.Text(p,Lang.T("Demande l’accord des participants. Une capture de la sortie complète peut inclure d’autres sons.","Get permission before recording. Capturing all output may include other sounds."),28,h-56,w-224,48,9.3f,false,Ui.LRB);
  folder=Ui.Action(p,Lang.T("Mes fichiers","My files"),w-174,h-49,146,36,()=>Ui.Folder(dir),false,Ui.RB);
  tabs.Changed=ViewChanged;VisibleChanged+=delegate{ViewChanged();};
 }
 void OpenAdvanced(){
  using(var window=new AdvancedSettings(rec==null)){
   if(window.ShowDialog(this)!=DialogResult.OK)return;
   if(rec!=null){Ui.Alert(this,Lang.T("Un enregistrement est en cours.","A recording is in progress."),"SpokenMark");return;}
   try{CallBrowser.Open(window.Service,window.Standalone);}
   catch{Ui.Alert(this,Lang.T("Vérifie Chrome et ferme le profil de réunion déjà ouvert.","Check Chrome and close any existing meeting profile."),"SpokenMark");}
  }
 }
 void SetupTray(){
  liveIcon=RecordingIcon(false);pausedIcon=RecordingIcon(true);
  tray=new NotifyIcon();var menu=new ContextMenuStrip();
  menu.Items.Add(Lang.T("Ouvrir SpokenMark","Open SpokenMark"),null,delegate{OpenPanel();});
  menu.Items.Add(Lang.T("Transcriptions","Transcripts"),null,delegate{OpenReader();});
  menu.Items.Add(Lang.T("Recherche","Search"),null,delegate{OpenSearch();});
  menu.Items.Add(Lang.T("Partage distant…","Remote sharing…"),null,delegate{Modules.Share();});
  menu.Items.Add(Lang.T("Réglages","Settings"),null,delegate{OpenPanel();tabs.SelectedIndex=3;});
  menu.Items.Add(new ToolStripSeparator());
  var toggle=menu.Items.Add(Lang.T("Micro","Microphone"),null,delegate{if(mic.Enabled)mic.Checked=!mic.Checked;});
  var stop=menu.Items.Add(Lang.T("Arrêter et sauvegarder","Stop and save"),null,delegate{if(rec!=null){blocked=true;End();}});
  menu.Items.Add(Lang.T("Mes fichiers","My files"),null,delegate{Process.Start("explorer.exe","\""+Directory.CreateDirectory(dir).FullName+"\"");});
  menu.Items.Add(new ToolStripSeparator());
  menu.Items.Add(Lang.T("À propos de SpokenMark","About SpokenMark"),null,delegate{AboutWindow.Open(this);});
  menu.Items.Add(Lang.T("Quitter SpokenMark","Quit SpokenMark"),null,delegate{exiting=true;Close();});
  menu.Opening+=delegate{toggle.Text=mic.Checked?Lang.T("Couper la piste micro","Mute microphone track"):Lang.T("Inclure le micro","Include microphone");toggle.Enabled=mic.Enabled;stop.Enabled=rec!=null;};
  tray.ContextMenuStrip=menu;tray.MouseClick+=delegate(object o,MouseEventArgs e){if(e.Button==MouseButtons.Left)OpenPanel();};
  RefreshTray();tray.Visible=true;
  Resize+=delegate{if(WindowState==FormWindowState.Minimized)Hide();UpdateScopeTimer();};
  FormClosing+=delegate(object o,FormClosingEventArgs e){
   if(!exiting&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();return;}
   exiting=true;if(!output.IsDisposed&&output.Parent==null)output.Dispose();animate.Dispose();timer.Dispose();if(rec!=null)End();foreach(var d in devices)d.Dispose();
   tray.Visible=false;tray.Dispose();menu.Dispose();liveIcon.Dispose();pausedIcon.Dispose();
  };
 }
 public Dashboard(bool background=false){
  hiddenStart=background;
  Text="SpokenMark";Font=Ui.Face();BackColor=Ui.Paper;ForeColor=Ui.Ink;
  AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;Ui.SizeWindow(this,1032,690,934,585);
  output=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Font=Ui.Face(),AccessibleName=Lang.T("Source de la capture manuelle","Manual recording source")};
  output.Items.Add(Lang.T("Sortie Windows par défaut","Default Windows output"));output.SelectedIndex=0;
  try{using(var e=new MMDeviceEnumerator())foreach(var d in e.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active)){devices.Add(d);output.Items.Add(d.FriendlyName);}}catch{}
  InstallLibrary();
  animate.Interval=50;animate.Tick+=delegate{if(rec!=null)scope.UpdateScope(rec,mic.Checked);};
  start.Click+=delegate{if(rec!=null){blocked=true;End();}else{
   string target=blocked||misses>0?"":last;
   if(target==""&&!blocked&&syncMic.Checked&&mic.Checked)try{target=Detect.Scan();}catch{}
   Begin(target);
  }};
  mic.CheckedChanged+=delegate{SaveChoice();if(rec!=null){rec.muted=!mic.Checked;if(!mic.Checked)SetLoss(false);}else detail.Text=IdleHint();RefreshTray();};
  auto.CheckedChanged+=delegate{SaveChoice();message="";RefreshTray();detail.Text=IdleHint();};
  timer.Interval=1000;timer.Tick+=delegate{Poll();};timer.Start();
  detail.Text=IdleHint();SetupTray();
#if !TEST
  if(File.Exists(UpdateChannel.Settings)){
   EventHandler once=null;
   once=delegate{HandleCreated-=once;BeginInvoke(new Action(()=>UpdateChannel.Automatic(tray)));};
   if(IsHandleCreated)once(this,EventArgs.Empty);else HandleCreated+=once;
  }
#endif
  try{Speech.Resume();}catch(Exception ex){detail.Text=ex.Message;}
 }
 internal void ConfigureMeetOnce(){
  if(ChromeMeetSetup.Chrome()==null)return;
  EventHandler first=null;
  first=delegate{
   HandleCreated-=first;
   BeginInvoke(new Action(delegate{
    if(exiting||rec!=null||!auto.Checked||!mic.Checked||!syncMic.Checked)return;
    ChromeMeetSetup.Start(this,delegate(ChromeMeetSetup.Result result){
     if(!exiting)tray.ShowBalloonTip(6000,Lang.T("Mini-fenêtre Meet","Meet Picture-in-Picture"),
      MeetPipSettings.Outcome(result),ToolTipIcon.Info);
    });
   }));
  };
  if(IsHandleCreated)first(this,EventArgs.Empty);else HandleCreated+=first;
 }
 void SaveChoice(){
  try{CaptureChoice.Save(auto.Checked,mic.Checked);}
  catch{Ui.Alert(this,Lang.T("Ce choix est actif pour cette session seulement. Vérifie le dossier du profil avant de quitter.","This setting applies to this session only. Check your profile folder before quitting."),Lang.T("Préférence non enregistrée","Preference not saved"));}
 }
 string IdleHint(){
  if(!auto.Checked&&mic.Checked&&syncMic.Checked)return Lang.T("Micro coupé sans appel identifié. Pour enregistrer hors réunion, désactive « Suivre le mode muet ».","Mic off without a detected call. To record outside meetings, turn off Follow meeting mute.");
  if(auto.Checked&&mic.Checked&&syncMic.Checked)return Lang.T("Rejoins Teams ou Google Meet. L’enregistrement et le suivi du micro démarrent automatiquement.","Join Teams or Google Meet. Recording and mic tracking start automatically.");
  return auto.Checked?Lang.T("Teams et Google Meet seront enregistrés dès leur détection.","Recording will start when a Teams or Google Meet call is detected."):Lang.T("Clique sur Enregistrer pour lancer une capture. Choisis la sortie dans Réglages.","Click Record to start. Choose an output in Settings.");}
 // This warning must also work if the dashboard is waiting for a stalled
 // disk write. Create a short-lived Windows notification only on failure.
 static void WriteWarning(){
  var t=new System.Threading.Thread(new System.Threading.ThreadStart(delegate{
   try{
    using(var icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath))
    using(var notice=new NotifyIcon{Icon=icon,Text="SpokenMark",Visible=true})
    using(var stop=new Timer{Interval=10000}){
     stop.Tick+=delegate{Application.ExitThread();};stop.Start();
     notice.ShowBalloonTip(9000,"SpokenMark",Lang.T("Aucune écriture audio confirmée depuis 8 secondes. Vérifie le disque et la capture.","No confirmed audio write for 8 seconds. Check storage and recording."),ToolTipIcon.Warning);
     Application.Run();
    }
   }catch{}
  })){IsBackground=true};
  t.SetApartmentState(System.Threading.ApartmentState.STA);t.Start();
 }
 void Begin(string app){
  try{
   var policy=StoragePolicy.Read();
   Directory.CreateDirectory(dir);source=app;Detect.hold=app;message="";
   string name=(app==""?"Manuel":app)+"_"+DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff")+".wav";
   string session=Path.Combine(dir,Path.GetFileNameWithoutExtension(name));
   if(Directory.Exists(session)||!MeetingVault.PlainItem(dir))throw new IOException(Lang.T("Dossier indisponible.","Folder unavailable."));
   Directory.CreateDirectory(session);sessionPath=session;
   policy.InitializeSession(session);
   guard=new FileStream(Path.Combine(session,"capture.lock"),FileMode.CreateNew,FileAccess.Write,FileShare.Read);
   alertRemote=alertLocal=warnedUnknown=false;unsureTicks=stableTicks=0;lastRebind=-20;
   desktopTeams=app=="Teams"&&(Detect.owner=="ms-teams"||Detect.owner=="teams"||Detect.owner=="msedgewebview2");
   rec=new Capture(Path.Combine(session,"mix.wav"));
   string remote=app+"  •  "+Detect.owner+".exe  •  PID "+Detect.pid; if(app!="")rec.ApplicationAudio(Detect.pid);
      else if(output.SelectedIndex==0){
    using(var en=new MMDeviceEnumerator())using(var d=en.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia)){
     remote=d.FriendlyName;rec.Add(new WasapiLoopbackCapture(d));
    }
   }else{remote=output.Text;rec.Add(new WasapiLoopbackCapture(devices[output.SelectedIndex-1]));}
   bool listening=app!=""&&Detect.input==null;
   if((mic.Checked&&syncMic.Checked)||listening)rec.FollowMeeting(app,app==""?0:Detect.pid);
   if(mic.Checked){
    if(listening)rec.AwaitMicrophone();
    else rec.Microphone(app==""?null:Detect.input);
   }
   originalRemote=remote;
   if(Preferences.Flac)File.WriteAllText(Path.Combine(session,"capture.flac.tmp"),"SpokenMark-3:"+Path.GetFileName(session));
   if(!Preferences.Progressive)File.WriteAllText(Path.Combine(session,"apres"),"");
   rec.StartWriting(WriteWarning);
   try{Speech.Queue(session);}catch{message=Lang.T("Transcription différée","Transcribe later");}
   scope.ResetScope();scope.SetSource(remote,rec.micName);output.Enabled=auto.Enabled=syncMic.Enabled=false;mic.Enabled=mic.Checked;
   state.ForeColor=start.BackColor=Ui.Red;start.Text=Lang.T("Arrêter et sauvegarder","Stop and save");
   detail.Text=(source==""?Lang.T("Sortie complète","All output"):Lang.T("Audio de la réunion","Meeting audio"))+"   ·   "+MicDescription();
   ShowTime();
      previousWarning=rec.warning;RefreshTray();ViewChanged();
   tray.ShowBalloonTip(5000,Lang.T("Enregistrement • ","Recording • ")+(app==""?Lang.T("Manuel","Manual"):app),rec.warning!=""?rec.warning:!mic.Checked?MicDescription():syncMic.Checked?(app==""?Lang.T("Réunion non identifiée. Micro coupé.","No meeting identified. Mic off."):Lang.T("Suivi automatique du micro. Son coupé si muet ou non confirmé.","Automatic mic tracking. Silent when muted or unconfirmed.")):Lang.T("Micro actif même en mode muet.","Mic stays on even when muted in the call."),ToolTipIcon.Info);
  }catch(Exception e){Fail(e.Message);}
 }
 void ShowTime(){
  stats.Text=Lang.T("10 dernières secondes    ·    Mono 16 kHz    ·    ","Last 10 seconds    ·    Mono 16 kHz    ·    ")+(rec.Bytes/1000000.0).ToString("0.0")+Lang.T(" Mo écrits"," MB written");
  Text="● REC  "+rec.Time.ToString(@"hh\:mm\:ss")+"   ·   SpokenMark";
  state.Text=(source==""?Lang.T("Capture manuelle","Manual recording"):source)+"   ·   "+rec.Time.ToString(@"hh\:mm\:ss");UpdateLive();
 }
 void End(){
  warnedUnknown=false;detail.BackColor=Color.Transparent;detail.ForeColor=Ui.Muted;
  scope.ResetScope();stats.Text=Lang.T("10 dernières secondes    ·    Mono 16 kHz","Last 10 seconds    ·    Mono 16 kHz");var r=rec;rec=null;Detect.hold="";last="";
    try{
   try{if(r!=null)r.Dispose();}finally{if(guard!=null){guard.Dispose();guard=null;}}
   if(r!=null&&!File.Exists(Path.Combine(sessionPath,"pending")))Speech.Queue(sessionPath);
   else if(r!=null)Speech.Resume();
   message=Lang.T("Audio enregistré • voir Transcriptions","Audio saved • see Transcripts");
  }catch(Exception e){message=Lang.T("Erreur de sauvegarde : ","Save error • ")+e.Message;}
  ViewChanged();Text="SpokenMark";state.Text=Lang.T("Prêt à enregistrer","Ready to record");state.ForeColor=ink;start.BackColor=Ui.Teal;start.Text=Lang.T("Enregistrer","Record");
  output.Enabled=auto.Enabled=syncMic.Enabled=mic.Enabled=true;detail.Text=message;RefreshTray();if(!exiting)tray.ShowBalloonTip(3500,"SpokenMark",message,ToolTipIcon.Info);
 }
 void Fail(string why){blocked=true;End();message=Lang.T("Capture interrompue : ","Recording interrupted • ")+why;detail.Text=message;tray.ShowBalloonTip(5000,"SpokenMark",message,ToolTipIcon.Error);}
 void Poll(){
  if(busy)return;busy=true;
  try{
   if(rec!=null){
    if(rec.error!=null){Fail(rec.error);return;}
    SignalCheck();
    string current=MicDescription();
    if(current!=lastMicStatus){lastMicStatus=current;RefreshTray();}
    ShowTime();if(previousWarning!=rec.warning){previousWarning=rec.warning;RefreshTray();tray.ShowBalloonTip(5000,"SpokenMark",previousWarning,ToolTipIcon.Warning);}detail.Text=(source==""?Lang.T("Sortie complète • arrêt manuel","All output • stop manually"):source+" • "+(rec.fallback?Lang.T("sortie complète","all output"):Detect.owner)+Lang.T(" • arrêt automatique"," • automatic stop"))+"\n"+(rec.warning!=""?rec.warning:current+" • "+(rec.level>30?Lang.T("Son reçu","Receiving audio"):Lang.T("Silence sur la piste distante","Remote track silent")));
    detail.BackColor=warnedUnknown?Color.FromArgb(255,239,210):Color.Transparent;
    detail.ForeColor=warnedUnknown?Color.FromArgb(122,63,0):Ui.Muted;
    if(warnedUnknown&&rec.warning=="")detail.Text=(source=="Meet"?
     Lang.T("Micro en pause. Reviens dans Meet. Aide dans Réglages → Mini-fenêtre Meet.","Mic paused. Return to Meet. See Settings → Meet Picture-in-Picture."):
     Lang.T("Micro en pause. Affiche les commandes de la réunion pour rétablir le suivi.","Mic paused. Show the meeting controls to restore tracking."))+Environment.NewLine+current;
    if(rec.Time.TotalHours>=12){Fail(Lang.T("Limite de 12 h atteinte.","12-hour limit reached."));return;}
   }
   if(++cycles%10==0)RefreshCount();
   if(rec==null&&cycles%60==15)StoragePolicy.Schedule();
   if(cycles%2!=0)return;
   if(rec!=null&&source=="")return;
   string app;
   try{app=Detect.Scan(!mic.Checked||syncMic.Checked);}catch{if(rec==null)detail.Text=Lang.T("Détection indisponible. Enregistrement manuel possible.","Detection unavailable. Manual recording is available.");else if(source!="")Fail(Lang.T("Détection indisponible.","Detection unavailable."));return;}
   if(app==""&&rec!=null&&source!=""&&rec.CallPresent)app=source;
   if(app==""&&desktopTeams&&rec!=null&&source!=""&&rec.level>=80){using(var checking=Detect.PlayingTeams()){if(checking!=null)app="Teams";}}
   if(app==""){misses++;if(misses>=5){blocked=false;last="";if(rec!=null&&source!=""){End();return;}}}
   else{
    misses=0;
    if(rec!=null&&source!=""&&mic.Checked&&Detect.input!=null&&(rec.inputId!=Detect.input||rec.warning!="")&&rec.Time.TotalSeconds-lastRebind>8){
      lastRebind=(int)rec.Time.TotalSeconds;
      rec.Microphone(Detect.input);scope.SetSource(RemoteName(),rec.micName);
    }
    if(rec==null&&!blocked){
     if(auto.Checked){Begin(app);return;}
     if(last==""){OpenPanel();tabs.SelectedIndex=0;}
     state.Text=app+Lang.T(" détecté"," detected");detail.Text=Lang.T("Vérifie que la réunion est en cours puis clique sur Enregistrer. Arrêt automatique si le micro se libère.","Check that the call has started and click Record. Recording stops when the microphone is released.");last=app;return;
    }
   }
   if(rec==null&&last==""){state.Text=Lang.T("Prêt à enregistrer","Ready to record");detail.Text=message==""?IdleHint():message;}
  }catch(Exception e){Fail(e.Message);}finally{busy=false;}
 }
}
#if TEST
class Tests{
 public static void Run(){
  if(Detect.Match("chrome","Meet - abc-defg-hij")!="Meet"||Detect.Match("msedge","Appel | Microsoft Teams")!="Teams"||Detect.Match("chrome","Mail")!="")throw new Exception("Detection");
  using(var c=new Capture("sample.wav")){
   for(int j=0;j<2;j++){
    var t=c.Add(null);float[] data=new float[96000];for(int i=0;i<data.Length;i++)data[i]=0.25f;
    byte[] b=new byte[data.Length*4];Buffer.BlockCopy(data,0,b,0,b.Length);
    t.Push(b,b.Length,WaveFormat.CreateIeeeFloatWaveFormat(48000,2),32000,0);
   }
   int[] p=c.ReadPeaks(16000);if(p[0]!=8191||p[1]!=8191||p[2]!=16382||c.ReadPeaks(0)[2]!=0)throw new Exception("Niveaux");c.Flush(32000);
  }
  using(var r=new WaveFileReader("sample.wav")){
   if(r.Length!=64000||r.ReadNextSampleFrame()[0]!=0)throw new Exception("Silence");
   r.Position=32000;if(Math.Abs(r.ReadNextSampleFrame()[0]-.5)>.001)throw new Exception("Mix");
  }
    foreach(string stem in new[]{"participants.wav","micro.wav"})using(var r=new WaveFileReader(stem)){
   r.Position=32000;if(r.Length!=64000||Math.Abs(r.ReadNextSampleFrame()[0]-.25)>.001)throw new Exception(stem);
  }
  string err="";
  using(var a=new AppAudio(Process.GetCurrentProcess().Id,delegate{},delegate(string msg){err=msg;})){
   System.Threading.Thread.Sleep(1800);
   if(err!=""||a.packets==0)throw new Exception("AppAudio "+err);File.WriteAllText("test.txt","Mix + 2 stems OK. packets "+a.packets+" error "+err);
  }
 }
}














#endif

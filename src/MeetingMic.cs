using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;

// Only microphone samples bracketed by fresh, positive observations are eligible
// for the stem and the mix. All positions share Capture's 16 kHz sample clock.
internal enum MicState { Unknown, Muted, Open }
internal sealed class MicTimeline {
 internal const long MaxGap=16000*3/4;
 sealed class Span { internal long first,end; }
 readonly Queue<Span> ranges=new Queue<Span>();
 Span current;
 long last=-1,previousStart=-1,from;
 MicState state;
 internal MicState At(long now){
  return last<0||now<last||now-previousStart>MaxGap?MicState.Unknown:state;
 }
 internal void Reset(){last=-1;state=MicState.Unknown;current=null;}
 internal void Observe(MicState value,long start,long finish){
  if(start<0||finish<start||start<last||finish-start>MaxGap){Reset();return;}
  bool continued=value==MicState.Open&&At(finish)==MicState.Open&&finish-last<=MaxGap;
  if(!continued){current=null;from=finish;}
  else if(start>from){
   if(current==null){current=new Span{first=from};ranges.Enqueue(current);}
   current.end=start;
  }
  state=value;last=finish;previousStart=start;
 }
 internal bool Confirmed(long sample){
  foreach(Span r in ranges){
   if(r.first>sample)break;
   if(sample<r.end)return true;
  }
  return false;
 }
 internal bool Ready(long now){return At(now)==MicState.Open&&current!=null;}
 // Only complete source frames after the first positive observation may
 // enter the pending buffer. Filter still requires a second fresh read.
 internal int EligibleFrames(long now,int frames,int rate,out long earliest){
  earliest=from;
  if(frames<=0||rate<=0||At(now)!=MicState.Open||now<=from)return 0;
  long elapsed=now-from;
  if(elapsed>=((long)frames*16000+rate-1)/rate)return frames;
  return (int)(elapsed*rate/16000);
 }
 internal void Filter(short[] audio,long first,int length){
  long stop=first+length, cursor=first;
  foreach(Span r in ranges){
   if(r.end<=cursor)continue;
   if(r.first>=stop)break;
   if(r.first>cursor)Array.Clear(audio,(int)(cursor-first),(int)(r.first-cursor));
   cursor=Math.Min(stop,r.end);
   if(cursor==stop)break;
  }
  if(cursor<stop)Array.Clear(audio,(int)(cursor-first),(int)(stop-cursor));
  while(ranges.Count>0&&ranges.Peek().end<=stop&&ranges.Peek()!=current)ranges.Dequeue();
 }
}

// Run UI Automation outside the recorder. A provider can block for seconds.
// The reader has no microphone handle, no meeting data directory and no network calls.
internal sealed class MicWatcher : IDisposable {
 readonly int pid;
 readonly string app;
 readonly Func<long> position;
 readonly Action<MicState,long,long> report;
 readonly ManualResetEvent stop=new ManualResetEvent(false);
 readonly Thread thread;
 internal MicWatcher(int root,string service,Func<long> clock,Action<MicState,long,long> publish){
  pid=root;app=service;position=clock;report=publish;
  thread=new Thread(Run){Name="Meeting mic monitor",IsBackground=true};
  thread.Start();
 }
 // A slow first call to a newly created Chrome PiP must not destroy the
 // reader that authenticated its source tab. Stop admitting audio at the
 // original deadline, drain the late reply and ask for fresh evidence.
 internal const int EvidenceMs=450;
 internal static string FreshReply(string line,bool expired){
  return expired&&line!=null?"?":line;
 }
 string Exchange(Process child,string command,bool rapid){
  child.StandardInput.WriteLine(command);
  var read=child.StandardOutput.ReadLineAsync();
  var elapsed=Stopwatch.StartNew();
  bool expired=false;
  while(elapsed.ElapsedMilliseconds<2000&&!stop.WaitOne(0)){
   bool done=read.Wait(50);
   if(rapid&&!expired&&elapsed.ElapsedMilliseconds>=EvidenceMs){
    if(command!="?")return null;
    expired=true;
    long at=position();report(MicState.Unknown,at,at);
   }
   if(done)return FreshReply(read.Result,expired);
  }
  return null;
 }
 void Run(){
  var web=CallBrowser.For(pid);
  if(web!=null){web.Watch(app,stop,position,report);return;}
  long bound=0;
  bool meet=app=="Meet";
  int retry=meet?40:180;
  while(!stop.WaitOne(0)){
   try{
    using(var child=new Process()){
     child.StartInfo=new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location,"--meeting-mic "+app+" "+pid){
      WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory,UseShellExecute=false,CreateNoWindow=true,
      RedirectStandardInput=true,RedirectStandardOutput=true
     };
     child.Start();
     try{
      bool sampled=false;
      while(!stop.WaitOne(0)){
       long start=position();
       var answer=Exchange(child,"?",meet&&sampled);
       if(answer==null)break;
       sampled=true;
       long window;
       var state=MicState.Unknown;
       if(answer.Length>2&&answer[1]==':'&&(answer[0]=='0'||answer[0]=='1')&&
          long.TryParse(answer.Substring(2),NumberStyles.Integer,CultureInfo.InvariantCulture,out window)&&window!=0&&
          (bound==0||bound==window)){
        bound=window;retry=meet?40:180;
        state=answer[0]=='1'?MicState.Open:MicState.Muted;
       }
       long finish=position();
       // The expiry notification may already have advanced the timeline.
       if(meet&&state==MicState.Unknown)start=finish;
       report(state,start,finish);
       // Keep a bounded fallback poll when the UIA provider has no events.
       var wake=Exchange(child,".",meet);
       if(wake==null)break;
       if(wake!="."){
        long changed=position();report(MicState.Unknown,changed,changed);
        if(wake!="!")break;
       }
      }
     }finally{
      try{child.StandardInput.Close();}catch{}
      try{if(!child.WaitForExit(meet?40:200)&&!child.HasExited)child.Kill();}catch{}
     }
    }
  }catch{}
   if(stop.WaitOne(0))break;
   long now=position();report(MicState.Unknown,now,now);
   // A hung accessibility provider must not bridge the gap. Recover
   // promptly once, then back off when a provider remains unavailable.
   if(stop.WaitOne(retry))break;
   retry=Math.Min(3000,retry*2);
  }
 }
 public void Dispose(){stop.Set();if(thread.Join(650))stop.Dispose();}
}

// Resolve an ambiguous title or an incoming-audio-only start without
// blocking the recorder. Only a service name crosses the process boundary.
// Recheck the audio owner on every scan and consume each result at most once.
internal static class CallProbe {
 static readonly object gate=new object();
 static int process,mask;
 static string answer="";
 static bool busy;
 static long completed=-10000;
 internal static string Confirm(int pid,int hints){
  lock(gate){
   long age=CallBrowser.Now-completed;
   if(busy)return "";
   if(pid==process&&hints==mask&&age<(answer.Length==0?8000:3200)){
    string result=answer;answer="";return result;
   }
   busy=true;process=pid;mask=hints;answer="";
   ThreadPool.QueueUserWorkItem(delegate{
    string result="";
    try{
     var info=new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location,"--meeting-mic auto "+pid){
      WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory,UseShellExecute=false,CreateNoWindow=true
     };
     using(var child=Process.Start(info)){
      if(!child.WaitForExit(2600))child.Kill();
      else result=child.ExitCode==10?"Teams":child.ExitCode==11?"Meet":"";
     }
    }catch{}
    finally{lock(gate){answer=result;completed=CallBrowser.Now;busy=false;}}
   });
   return "";
  }
 }
}

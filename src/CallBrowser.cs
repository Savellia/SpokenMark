using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading;

// One browser process per user-selected service. No general-purpose attachment.
// Single reader owns the browser channel, mic consumers only see immutable samples.
internal sealed class CallBrowser {
 internal sealed class Sample {
  internal long start,end,call,revision;
  internal MicState state;
  internal string flag="Waiting",visibility="-";
 }
 sealed class Tab {
  internal string id,session,loader,key;
  internal int context;
  internal long call;
 }
 static readonly object gate=new object();
 static readonly List<CallBrowser> launched=new List<CallBrowser>();
 static readonly Stopwatch clock=Stopwatch.StartNew();
 internal static long Now{get{return clock.ElapsedMilliseconds;}}
 internal static CallBrowser For(int root){
  lock(gate)foreach(var c in launched)if(c.Id==root&&c.Running)return c;
  return null;
 }
 internal static CallBrowser Open(string app,bool standalone){
  lock(gate){
   foreach(var c in launched)if(c.Service==app&&c.Running)throw new InvalidOperationException();
   var instance=new CallBrowser(app,standalone);
   launched.Add(instance);instance.thread.Start();return instance;
  }
 }
 readonly Dictionary<string,Tab> tabs=new Dictionary<string,Tab>();
 readonly Thread thread;
 readonly ChromePipe pipe;
 internal readonly int Id;
 internal readonly string Service;
 internal volatile Sample Latest=new Sample();
 internal volatile bool Running=true;
 internal volatile bool Failed;
 long serial;
 CallBrowser(string app,bool standalone){
  Service=app;pipe=new ChromePipe(app,standalone);
  Id=pipe.Browser.Id;
  thread=new Thread(Run){Name="Meeting controls",IsBackground=true};
 }
 internal static string Allowed(string app,string address){
#if FIXTURE
  if(address==Fixtures.Url||address==Fixtures.Second)return address;
#endif
  string key=MeetingControls.PageKey(app,address);
  if(app=="Meet")return MeetingControls.SameCall(app,key,key)?key:"";
  if(app!="Teams"||key.Length==0)return "";
  var path=new Uri(address).AbsolutePath;
  return Regex.IsMatch(path,@"^/(v2|_|meet|light-meetings|l/meetup-join|dl/launcher|go)(/|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)?key:"";
 }
 internal string Active(){
  var s=Latest;
  return Running&&s.call!=0&&s.state!=MicState.Unknown&&Now-s.start<=750?Service:"";
 }
 Tab Link(ChromePipe.Target target,string key){
  Tab t;
  if(!tabs.TryGetValue(target.targetId,out t)){
   t=new Tab{id=target.targetId,session=pipe.Attach(target.targetId)};
   tabs.Add(target.targetId,t);
  }
  var f=pipe.Document(t.session);
  if(f==null||string.IsNullOrEmpty(f.id)||string.IsNullOrEmpty(f.loaderId)||Allowed(Service,f.url)!=key)throw new ChromePipe.Unavailable();
  if(t.context==0||t.loader!=f.loaderId||t.key!=key){
   t.context=pipe.Isolate(t.session,f.id);t.key=key;t.loader=f.loaderId;t.call=++serial;
  }
  return t;
 }
 void Forget(string id){
  Tab tab;
  if(tabs.TryGetValue(id,out tab)){tabs.Remove(id);pipe.Detach(tab.session);}
 }
 Sample Scan(){
  var allowed=new Dictionary<string,ChromePipe.Target>();
  foreach(var page in pipe.Pages()){
   if(page.type=="page"&&Allowed(Service,page.url)!="")allowed.Add(page.targetId,page);
  }
  foreach(string id in new List<string>(tabs.Keys))if(!allowed.ContainsKey(id))Forget(id);
  if(allowed.Count==0)return new Sample{flag="NoCallPage"};
  if(allowed.Count>4)return new Sample{flag="Ambiguous"};
  Sample one=null;
  var idle=new Sample{flag="NoControls"};
  foreach(var p in allowed.Values){
   try{
    string key=Allowed(Service,p.url);
    var t=Link(p,key);
    string[] a=pipe.Sample(t.session,t.context,Service).Split('|');
    long revision;
    if(a.Length!=5||!long.TryParse(a[1],out revision)||revision<0||
       !(a[2]=="H"||a[2]=="B"||a[2]=="F"))return new Sample{flag="Unverified"};
    var after=pipe.Document(t.session);
    if(after.loaderId!=t.loader||Allowed(Service,after.url)!=t.key)return new Sample{flag="Navigation"};
    if(a[0]=="-"){idle.flag=a[3]=="M"?"NoLeave":"NoControls";continue;}
    if(one!=null)return new Sample{flag="Ambiguous"};
    bool usable=a[4]=="E"&&a[3]=="M";
    var s=usable&&a[0]=="1"?MicState.Open:usable&&a[0]=="0"?MicState.Muted:MicState.Unknown;
    one=new Sample{state=s,flag=usable?(s==MicState.Unknown?"Conflict":"Verified"):"NoMic",
       call=t.call,revision=revision,visibility=a[2]};
   }catch(ChromePipe.Unavailable){Forget(p.targetId);return new Sample{flag="Rebind"};}
  }
  return one??idle;
 }
 void Run(){
  try{
   while(!pipe.Browser.HasExited){
#if FIXTURE
    if(finish){pipe.Done();return;}
    if(cover){cover=false;pipe.Cover();}
#endif
    long start=Now;
    Sample s;
    try{s=Scan();}catch(ChromePipe.Unavailable){s=new Sample{flag="Changing"};}
    s.start=start;s.end=Now;
    if(s.end-start>750){s.state=MicState.Unknown;s.flag="Expired";}
    Latest=s;
    Thread.Sleep(s.call!=0?105:360);
   }
  }catch{try{Failed=!pipe.Browser.HasExited;}catch{Failed=true;}}
  finally{
   Latest=new Sample{start=Now,end=Now,flag="Closed"};
   if(Failed){try{pipe.Browser.WaitForExit();}catch{}}
   Running=false;
   lock(gate)launched.Remove(this);
   pipe.Dispose();
  }
 }
 // Revisions include mutations that happen between two polls, e.g. a short
 // mute followed by an unmute. Never bridge one with approved samples.
 internal sealed class Consumer {
  long bound,revision=-1;
  Sample last;
  readonly Action<MicState,long,long> report;
  internal Consumer(Action<MicState,long,long> publish){report=publish;}
  internal void Accept(Sample s,long currentMs,long position){
   if(last==s)return;
   last=s;
   long start=position-(currentMs-s.start)*16;
   long end=position-(currentMs-s.end)*16;
   if(start<0||s.start>s.end||s.end>currentMs||currentMs-s.start>750||s.call==0||s.state==MicState.Unknown||
      (bound!=0&&bound!=s.call)){
    report(MicState.Unknown,position,position);return;
   }
   if(revision!=s.revision)report(MicState.Unknown,start,start);
   bound=s.call;revision=s.revision;
   report(s.state,start,end);
  }
 }
 internal void Watch(string service,ManualResetEvent stop,Func<long> position,Action<MicState,long,long> report){
  if(service!=Service)return;
  var consumer=new Consumer(report);
  while(Running&&!stop.WaitOne(0)){
   var s=Latest;
   consumer.Accept(s,Now,position());
   if(stop.WaitOne(18))return;
  }
  long now=position();report(MicState.Unknown,now,now);
 }
#if FIXTURE
 internal void Cover(){cover=true;}
 internal void EndTest(){finish=true;}
 volatile bool cover,finish;
#endif
}

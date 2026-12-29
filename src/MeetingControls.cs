using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Automation;

// Read only call controls in the recorder's process tree. Never click, bring
// windows to the foreground or write accessible names, titles or URLs to disk.
internal static class MeetingControls {
 static readonly Regex space=new Regex(@"\s+",RegexOptions.CultureInvariant);
 static readonly Regex shortcut=new Regex(@"\s*[\(\[]?\s*(?:ctrl|control|contrôle)\s*\+\s*(?:(?:shift|maj|majuscule)\s*\+\s*)?[a-z]\s*[\)\]]?$");
 static string Clean(string value){
  if(String.IsNullOrEmpty(value)||value.Length>180)return "";
  return space.Replace(value.Normalize(NormalizationForm.FormKC).ToLowerInvariant().Trim()," ").Replace('’','\'');
 }
 static bool MicId(string id){
  switch(id){
   case "microphone-button":case "mic-button":case "toggle-mute":case "mute-button":
   case "call-control-microphone":case "microphone":case "call-mute-button":return true;
   default:return false;
  }
 }
 internal static MicState ReadAction(string service,string label,string id){
  string text=Clean(label), action=shortcut.Replace(text,"").Trim();
  // These names describe the action that pressing the button would perform.
  // ARIA pressed/on has opposite meanings across clients, so do not invert it.
  switch(action){
   case "unmute microphone":case "unmute mic":case "unmute my mic":case "unmute your microphone":
   case "turn on microphone":case "turn microphone on":case "turn on mic":case "unmute your mic":case "unmute my microphone":
   case "activer le microphone":case "activer le micro":case "réactiver le micro":
   case "réactiver le microphone":case "réactiver le son du micro":case "activer mon micro":case "réactiver le son du microphone":case "activer le son du micro":
   case "unmute":case "réactiver le son":case "activer le son":return MicState.Muted;
   case "mute microphone":case "mute mic":case "mute my mic":case "mute your microphone":
   case "turn off microphone":case "turn microphone off":case "turn off mic":case "mute your mic":case "mute my microphone":
   case "turn off your microphone":case "turn off your mic":case "couper mon micro":case "couper mon microphone":
   case "désactiver le microphone":case "désactiver le micro":case "désactiver mon micro":
   case "couper le micro":case "couper le microphone":case "couper le son du micro":
   case "désactiver le son du microphone":case "désactiver le son du micro":return MicState.Open;
   case "turn on your microphone":case "turn on your mic":case "activer mon microphone":case "réactiver mon micro":return MicState.Muted;
   case "mute":case "couper le son":case "désactiver le son":
    if(service=="Meet"&&Regex.IsMatch(text,@"(?:ctrl|control)\s*\+\s*d\s*[\)\]]?$"))return MicState.Open;
    if(service=="Teams"&&(MicId(Clean(id))||Regex.IsMatch(text,@"(?:shift|maj|majuscule)\s*\+\s*m\s*[\)\]]?$")))return MicState.Open;
    break;
  }
  return MicState.Unknown;
 }
 internal static bool Origin(string service,string url){
  Uri u;
  if(!Uri.TryCreate(url,UriKind.Absolute,out u)||u.Scheme!="https"||!u.IsDefaultPort||u.UserInfo.Length!=0)return false;
  string host=u.IdnHost.ToLowerInvariant();
  return service=="Meet"?host=="meet.google.com":service=="Teams"&&(host=="teams.microsoft.com"||host=="teams.live.com"||host=="teams.cloud.microsoft"||host=="teams.microsoft.us");
 }
 internal sealed class Buttons {
  readonly string service;
  bool exit,ambiguous;
  MicState mic;
  internal Buttons(string app){service=app;}
  internal int Add(string name,string id,bool enabled){
   string key=Clean(id),action=shortcut.Replace(Clean(name),"").Trim();
   if(enabled&&(key=="hangup-button"||key=="call-hangup"||key=="leave-call-button"||
    action=="leave call"||action=="leave meeting"||action=="hang up"||action=="quitter l'appel"||
    action=="raccrocher"||action=="quitter la réunion"||action=="quitter la visioconférence"||
    (service=="Teams"&&(action=="leave"||action=="quitter")))){
    exit=true;return 2;
   }
   var state=ReadAction(service,name,id);
   if(state==MicState.Unknown&&!MicId(key))return 0;
   if(!enabled||state==MicState.Unknown||mic!=MicState.Unknown)ambiguous=true;
   mic=state;return 1;
  }
  internal bool InCall{get{return exit;}}
  internal MicState Result{get{return exit&&!ambiguous?mic:MicState.Unknown;}}
 }
 static readonly Condition buttons=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button);
 static readonly Condition documents=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Document);
 static readonly Condition tabs=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.TabItem);
 delegate bool Callback(IntPtr window,IntPtr data);
 [DllImport("user32.dll")]static extern bool EnumWindows(Callback callback,IntPtr data);
 [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
 [DllImport("user32.dll")]static extern bool IsIconic(IntPtr hwnd);
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
 [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr h,uint flags);
 [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr hwnd,uint kind);
 [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int GetWindowLong(IntPtr hwnd,int index);
 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr hwnd,out Rect rectangle);
 [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr hwnd);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr hwnd,StringBuilder text,int max);
 struct Rect {internal int left,top,right,bottom;}
 static string Title(IntPtr h){var s=new StringBuilder(512);GetWindowText(h,s,512);return s.ToString();}
 static bool Owned(int pid,IntPtr h){
  int actual;return h!=IntPtr.Zero&&GetWindowThreadProcessId(h,out actual)!=0&&actual==pid;
 }
 static bool Compact(IntPtr h){
  Rect r;
  if(IsIconic(h)||(GetWindowLong(h,-20)&8)==0||!GetWindowRect(h,out r))return false;
  double scale=Math.Max(96u,GetDpiForWindow(h))/96.0;
  return r.right-r.left<=900*scale&&r.bottom-r.top<=850*scale;
 }
 internal sealed class Binding {
  IntPtr bound;
  internal long Window{get{return bound.ToInt64();}}
  internal MicState Resolve(int candidates,IntPtr handle,MicState result){
   if(candidates!=1||handle==IntPtr.Zero||(bound!=IntPtr.Zero&&bound!=handle))return MicState.Unknown;
   if(result!=MicState.Unknown)bound=handle;
   return result;
  }
 }
 // The key stays in the helper. Only the original window handle crosses the pipe.
 internal static string PageKey(string service,string url){
  if(!Origin(service,url))return "";
  var u=new Uri(url);
  return u.IdnHost.ToLowerInvariant()+u.AbsolutePath.TrimEnd('/');
 }
 internal static bool SameCall(string service,string key,string other){
  if(string.IsNullOrEmpty(key)||key!=other)return false;
  if(service=="Meet")return Regex.IsMatch(key,@"^meet\.google\.com/[a-z]{3}-[a-z]{4}-[a-z]{3}$");
  return key.IndexOf("/meet/",StringComparison.OrdinalIgnoreCase)>0||key.IndexOf("/meetup-join/",StringComparison.OrdinalIgnoreCase)>0;
 }
 internal static MicState Pair(bool linked,MicState main,MicState small){
  if(!linked||small==MicState.Unknown||(main!=MicState.Unknown&&main!=small))return MicState.Unknown;
  return small;
 }
 // Some browsers mark the entire document offscreen on minimize. Only a
 // previously visible pair of controls in that same selected Meet document
 // can be re-read in this state. A hidden tab is never proof of an open mic.
 internal static bool MinimizedPair(bool iconic,bool selected,bool pageHidden,
     bool micHidden,bool leaveHidden,bool sameControls,string original,string current){
  return iconic&&selected&&pageHidden&&micHidden&&leaveHidden&&sameControls&&SameCall("Meet",original,current);
 }
 internal static bool AcquirePair(string service,string primary,string pip,MicState a,MicState b){
  return service=="Meet"&&SameCall(service,primary,pip)&&a!=MicState.Unknown&&a==b;
 }
 static CacheRequest Properties(){
  var r=new CacheRequest{TreeScope=TreeScope.Element,AutomationElementMode=AutomationElementMode.Full};
  r.Add(AutomationElement.NativeWindowHandleProperty);
  r.Add(AutomationElement.NameProperty);r.Add(AutomationElement.AutomationIdProperty);
  r.Add(AutomationElement.IsEnabledProperty);r.Add(AutomationElement.IsOffscreenProperty);
  return r;
 }
 static string Address(AutomationElement page){
  return page.GetCurrentPropertyValue(ValuePattern.ValueProperty,true) as string;
 }
 // Only use the top-level page. Embedded documents must neither disable
 // an otherwise valid meeting nor supply its microphone/leave controls.
 static readonly TreeWalker docTree=new TreeWalker(documents);
 static AutomationElement MainPage(AutomationElement root,out bool nested){
  var docs=root.FindAll(TreeScope.Descendants,documents);
  nested=docs.Count>1;
  if(!nested)return docs.Count==1?docs[0]:null;
  AutomationElement top=null;
  foreach(AutomationElement page in docs){
   var parent=docTree.GetParent(page);
   if(parent!=null&&parent.Current.ControlType==ControlType.Document)continue;
   if(top!=null)return null;
   top=page;
  }
  return top;
 }
 static bool SeveralTabs(AutomationElement root){
  int count=0;
  var request=new CacheRequest{TreeScope=TreeScope.Element,AutomationElementMode=AutomationElementMode.None};
  request.Add(AutomationElement.NameProperty);
  using(request.Activate()){
   foreach(AutomationElement tab in root.FindAll(TreeScope.Descendants,tabs)){
    string name=tab.Cached.Name;
    if(!String.IsNullOrEmpty(name)&&Detect.Match("chrome",name)!=""&&++count>1)return true;
   }
  }
  return false;
 }
 // Cache references, never the truth value. Even a fast read must refresh the
 // action, availability, hang-up control and (for a browser) the document origin.
 sealed class View {
  internal IntPtr h;
  internal bool small,iconic,nested,continuation;
  internal string key="";
  internal AutomationElement page,microphone,leave;
  internal MicState result;
  internal bool call;
  internal bool Usable{get{return result!=MicState.Unknown&&microphone!=null&&leave!=null;}}
  internal void Read(string service,CacheRequest request,bool refresh){
   var bar=new Buttons(service);
   if(refresh){
    var mic=microphone.GetUpdatedCache(request).Cached;
    var exit=leave.GetUpdatedCache(request).Cached;
    bool minimized=continuation&&mic.IsOffscreen&&exit.IsOffscreen&&page.Current.IsOffscreen;
    if(!mic.IsOffscreen||minimized)bar.Add(mic.Name,mic.AutomationId,mic.IsEnabled);
    if(!exit.IsOffscreen||minimized)bar.Add(exit.Name,exit.AutomationId,exit.IsEnabled);
   }else using(request.Activate()){
    foreach(AutomationElement element in page.FindAll(TreeScope.Descendants,buttons)){
     var b=element.Cached;
     // Owned tool windows can also occur in their owner's UIA subtree.
     if((b.IsOffscreen&&!continuation)||(b.NativeWindowHandle!=0&&GetAncestor(new IntPtr(b.NativeWindowHandle),2)!=h))continue;
     if(nested){
      var test=new Buttons(service);
      if(test.Add(b.Name,b.AutomationId,b.IsEnabled)==0||!Automation.Compare(docTree.GetParent(element),page))continue;
     }
     int kind=bar.Add(b.Name,b.AutomationId,b.IsEnabled);
     if(kind==1)microphone=element;
     if(kind==2)leave=element;
    }
   }
   call=bar.InCall;result=bar.Result;
  }
 }
 // A notification only invalidates a decision. It never authorizes audio.
 sealed class Signals:IDisposable {
  readonly System.Threading.AutoResetEvent wake=new System.Threading.AutoResetEvent(false);
  readonly List<AutomationElement> watched=new List<AutomationElement>();
  readonly AutomationPropertyChangedEventHandler changed;
  readonly List<AutomationElement> parents=new List<AutomationElement>();
  readonly StructureChangedEventHandler structure;
  int rebuilt;
  internal bool Rebuild{get{return System.Threading.Interlocked.Exchange(ref rebuilt,0)!=0;}}
  void Structure(object sender,StructureChangedEventArgs e){
   System.Threading.Interlocked.Exchange(ref rebuilt,1);Invalidate();
  }
  void Toolbar(AutomationElement button){
   try{
    var parent=TreeWalker.ControlViewWalker.GetParent(button);
    if(parent==null)return;
    foreach(var item in parents)if(Automation.Compare(parent,item))return;
    Automation.AddStructureChangedEventHandler(parent,TreeScope.Element|TreeScope.Children,structure);parents.Add(parent);
   }catch{}
  }
  int revision;
  internal Signals(){changed=Changed;structure=Structure;}
  internal int Revision{get{return System.Threading.Volatile.Read(ref revision);}}
  void Changed(object sender,AutomationPropertyChangedEventArgs e){Invalidate();}
  void Invalidate(){
   System.Threading.Interlocked.Increment(ref revision);
   try{wake.Set();}catch(ObjectDisposedException){}
  }
  internal bool Wait(){return wake.WaitOne(120);}
  void Add(AutomationElement e,params AutomationProperty[] properties){
   if(e==null)return;
   try{Automation.AddAutomationPropertyChangedEventHandler(e,TreeScope.Element,changed,properties);watched.Add(e);}catch{}
  }
  internal void Watch(View a,View b,bool web){
   Clear();
   foreach(View v in new[]{a,b})if(v!=null&&v.Usable){
    Add(v.microphone,AutomationElement.NameProperty,AutomationElement.IsEnabledProperty,AutomationElement.IsOffscreenProperty,TogglePattern.ToggleStateProperty);
    Add(v.leave,AutomationElement.NameProperty,AutomationElement.IsEnabledProperty,AutomationElement.IsOffscreenProperty);
    if(web)Add(v.page,ValuePattern.ValueProperty);
    Toolbar(v.microphone);Toolbar(v.leave);
   }
  }
  internal void Clear(){
   foreach(var e in watched)try{Automation.RemoveAutomationPropertyChangedEventHandler(e,changed);}catch{}
   watched.Clear();
   foreach(var parent in parents)try{Automation.RemoveStructureChangedEventHandler(parent,structure);}catch{}
   parents.Clear();
  }
  public void Dispose(){Clear();wake.Dispose();}
 }
 sealed class Reader:IDisposable {
  readonly int pid;
  readonly bool native;
  readonly string service,process;
  readonly CacheRequest request=Properties();
  readonly Signals signals=new Signals();
  readonly Binding binding=new Binding();
  readonly System.Diagnostics.Stopwatch age=new System.Diagnostics.Stopwatch();
  string key="";
  View main,mini,visibleMeet;
  List<IntPtr> known;
  internal Reader(int id,string app){
   pid=id;service=app;process=Detect.Name(pid);
   native=service=="Teams"&&(process=="ms-teams"||process=="teams");
  }
  internal long Window{get{return binding.Window;}}
  IntPtr Primary{get{return new IntPtr(Window);}}
  internal bool Wait(){return signals.Wait();}
  bool Eligible(IntPtr h){return native||Detect.Match(process,Title(h))==service;}
  List<IntPtr> Windows(){
   var list=new List<IntPtr>();
   if(!EnumWindows(delegate(IntPtr h,IntPtr unused){
    if(Owned(pid,h)&&IsWindowVisible(h)&&(Eligible(h)||(Window!=0&&Compact(h))))list.Add(h);
    return true;
   },IntPtr.Zero))throw new InvalidOperationException();
   return list;
  }
  bool Valid(View v){
   if(!Owned(pid,v.h)||!IsWindowVisible(v.h)||v.iconic!=IsIconic(v.h)||v.small!=Compact(v.h))return false;
   if(native)return true;
   return (v.small||Eligible(v.h))&&v.key.Length>0&&PageKey(service,Address(v.page))==v.key;
  }
  View Discover(IntPtr h){
   var v=new View{h=h,small=Compact(h),iconic=IsIconic(h)};
   var root=AutomationElement.FromHandle(h);
   if(root==null||root.Current.ProcessId!=pid)throw new InvalidOperationException();
   v.page=root;
   if(!native){
    if(service=="Meet"){
     v.page=MainPage(root,out v.nested);
     if(v.page==null)return null;
    }else{
     var docs=root.FindAll(TreeScope.Descendants,documents);
     if(docs.Count!=1)return null;
     v.page=docs[0];
    }
    v.key=PageKey(service,Address(v.page));
    if(v.key==""||SeveralTabs(root))return null;
    v.continuation=service=="Meet"&&v.iconic&&h==Primary&&visibleMeet!=null&&
      Eligible(h)&&SameCall("Meet",key,v.key)&&Automation.Compare(visibleMeet.page,v.page)&&v.page.Current.IsOffscreen;
   }
   v.Read(service,request,false);
   if(v.continuation&&!MinimizedPair(v.iconic,Eligible(h),v.page.Current.IsOffscreen,
      v.microphone!=null&&v.microphone.Current.IsOffscreen,v.leave!=null&&v.leave.Current.IsOffscreen,
      Identical(visibleMeet,v),key,v.key)){
    v.continuation=false;v.microphone=null;v.leave=null;v.result=MicState.Unknown;v.call=false;
   }
   if(!Valid(v))throw new InvalidOperationException();
   return v;
  }
  static bool Identical(View a,View b){
   if(a==null||b==null)return a==b;
   if(a.h!=b.h||!a.Usable||!b.Usable)return false;
   try{return Automation.Compare(a.microphone,b.microphone)&&Automation.Compare(a.leave,b.leave)&&Automation.Compare(a.page,b.page);}catch{return false;}
  }
  void Forget(){known=null;main=null;mini=null;visibleMeet=null;signals.Clear();}
  internal MicState Read(){
   int before=signals.Revision;
   MicState value=MicState.Unknown;
   try{
    if(!native&&Detect.Match(process,service=="Meet"?"Google Meet":"Microsoft Teams")!=service)return value;
    if(Window!=0&&!Owned(pid,Primary)){Forget();return value;}
    if(visibleMeet!=null&&(!IsWindowVisible(Primary)||!Eligible(Primary)))visibleMeet=null;
    var list=Windows();
    bool fast=!signals.Rebuild&&known!=null&&list.Count==known.Count&&age.ElapsedMilliseconds<2500;
    if(fast)foreach(var h in list)if(!known.Contains(h)){fast=false;break;}
    if(fast)foreach(var v in new[]{main,mini})if(v!=null&&(!v.Usable||v.iconic!=IsIconic(v.h)||v.small!=Compact(v.h))){fast=false;break;}
    if(fast){
     foreach(var v in new[]{main,mini})if(v!=null){
      v.Read(service,request,true);
      if(!Valid(v)||!v.Usable||(v.continuation&&visibleMeet==null)){Forget();return MicState.Unknown;}
     }
    }else{
     View a=null,b=null;
     foreach(var h in list){
      var v=Discover(h);
      if(v==null){
       if(Eligible(h)){Forget();return MicState.Unknown;}
       continue;
      }
      if(!v.call){
       if(h==Primary&&!v.iconic&&native){Forget();return MicState.Unknown;}
       if(!native&&Eligible(h)&&!v.small&&!(h==Primary&&v.iconic)){Forget();return MicState.Unknown;}
       continue;
      }
      if(v.small&&h!=Primary){
       if(b!=null){Forget();return MicState.Unknown;}
       b=v;
      }else{
       if(a!=null||(Window!=0&&h!=Primary)){Forget();return MicState.Unknown;}
       a=v;
      }
     }
     if(a!=null&&Window!=0&&!native&&a.key!=key){Forget();return MicState.Unknown;}
     // Never acquire a new call from a floating toolbar alone.
     if(Window==0){
      if(a==null||!a.Usable||(b!=null&&!AcquirePair(service,a.key,b.key,a.result,b.result))){Forget();return MicState.Unknown;}
      key=a.key;
     }
     if(a==null&&b==null){Forget();return MicState.Unknown;}
     if(!Identical(main,a)||!Identical(mini,b))signals.Watch(a,b,!native);
     main=a;mini=b;known=list;age.Restart();
    }
    value=main==null?MicState.Unknown:main.result;
    if(mini!=null){
     // A minimized parent may still advertise Leave after its microphone
     // control disappears. Only a verified, linked mini-window can take over.
     if(main!=null&&!main.Usable&&(!main.iconic||main.microphone!=null))return MicState.Unknown;
     if(native&&main==null&&IsWindowVisible(Primary)&&!IsIconic(Primary))return MicState.Unknown;
     // A floating window is never a new primary. Require a native owner or
     // two agreeing controls in the same Teams process. Browser PiP needs
     // the exact call identity from a trusted document on both surfaces.
     bool linked=Window==0?
       main!=null&&AcquirePair(service,main.key,mini.key,main.result,mini.result):native?
       GetWindow(mini.h,4)==Primary||(main!=null&&main.Usable&&main.iconic):
       SameCall(service,key,mini.key);
     value=Pair(linked,value,mini.result);
    }
    if(signals.Revision!=before)return MicState.Unknown;
    if(value==MicState.Unknown)known=null;
    else if(service=="Meet"&&main!=null&&main.Usable&&!main.iconic&&!main.small)visibleMeet=main;
    return binding.Resolve(1,main!=null?main.h:Primary,value);
   }catch{Forget();return MicState.Unknown;}
  }
  public void Dispose(){signals.Dispose();}
 }
 internal static int Serve(string service,string value){
  int pid;
  if(!int.TryParse(value,out pid)||pid<=0)return 1;
  if(service=="auto"){
   // Only the service leaves this short-lived reader. A second, independent
   // watcher will still have to confirm each interval of microphone audio.
   string name=Detect.Name(pid);
   bool native=name=="ms-teams"||name=="teams";
   using(var teams=new Reader(pid,"Teams"))
   using(var meet=native?null:new Reader(pid,"Meet")){
    bool a=teams.Read()!=MicState.Unknown,b=meet!=null&&meet.Read()!=MicState.Unknown;
    return a==b?0:a?10:11;
   }
  }
  if(service!="Meet"&&service!="Teams")return 1;
  using(var owner=System.Diagnostics.Process.GetProcessById(pid))
  using(var reader=new Reader(pid,service)){
   string cmd;
   while((cmd=Console.ReadLine())!=null&&!owner.HasExited){
    if(cmd=="."){Console.WriteLine(reader.Wait()?"!":".");continue;}
    if(cmd!="?")break;
    var state=reader.Read();
    Console.WriteLine(state==MicState.Unknown?"?":(state==MicState.Open?"1:":"0:")+reader.Window.ToString(CultureInfo.InvariantCulture));
   }
  }
  return 0;
 }
}

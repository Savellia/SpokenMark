using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Automation;

// Read only call controls in the recorder's process tree. Never click, bring
// windows to the foreground or write accessible names, titles or URLs to disk.
internal static partial class MeetingControls {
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
 internal static bool AcquireChromePip(string primary,string pip,MicState a,MicState b,
     bool liveTab,bool currentPage,bool currentPip){
  return liveTab&&currentPage&&currentPip&&AcquirePair("Meet",primary,pip,a,b);
 }
 // Chrome creates and destroys the native window asynchronously on tab
 // switches. Accelerate discovery only during a bounded transition, never
 // extend an old microphone observation or change the browser's permission.
 internal sealed class AutoPip {
  bool initialized,selected,floating;
  long until;
  internal void Observe(bool active,bool onTab,long now,bool hasPip=false){
   if(!active){initialized=false;until=0;return;}
   if(initialized&&(selected!=onTab||floating!=hasPip))until=now+800;
   initialized=true;selected=onTab;floating=hasPip;
  }
  internal int Delay(long now){return now<until?20:80;}
 }
 // A Document PiP page really is about:blank. Do not add that URL to the
 // allowlist. Its origin must instead come from Chrome's own frame outside
 // all web documents, and its room must match an already verified HTTPS page.
 static readonly Regex roomCode=new Regex(@"(?<![a-z0-9-])[a-z]{3}-[a-z]{4}-[a-z]{3}(?![a-z0-9-])",RegexOptions.CultureInvariant);
 internal static string Room(string label){
  if(String.IsNullOrEmpty(label)||label.Length>512)return "";
  var codes=roomCode.Matches(label);
  return codes.Count==1?"meet.google.com/"+codes[0].Value:"";
 }
 internal static bool PipEvidence(string process,bool compact,string document,string trustedHost,
     string back,string title,string original,bool outside){
  string action=Clean(back);
  return process=="chrome"&&compact&&outside&&document=="about:blank"&&trustedHost=="meet.google.com"&&
   (action=="retour à l'onglet"||action=="revenir à l'onglet"||action=="back to tab"||action=="return to tab")&&
   SameCall("Meet",original,Room(title));
 }
 static bool BrowserElement(AutomationElement e){
  if(e==null)return false;
  var p=docTree.GetParent(e);
  return p==null||p.Current.ControlType!=ControlType.Document;
 }
 // Pin the original browser tab, never an arbitrary page with a matching title.
 static AutomationElement RoomTab(AutomationElement root,string room){
  AutomationElement found=null;
  if(!SameCall("Meet",room,room))return null;
  foreach(AutomationElement tab in root.FindAll(TreeScope.Descendants,tabs)){
   if(Room(tab.Current.Name)!=room||!BrowserElement(tab))continue;
   if(found!=null)return null;
   found=tab;
  }
  return found;
 }
 static readonly Condition nativeWindow=new PropertyCondition(AutomationElement.NativeWindowHandleProperty,0,PropertyConditionFlags.None);
 [ThreadStatic] static CacheRequest windowRequest;
 static CacheRequest WindowProperties{
  get{
   if(windowRequest==null){
    var r=new CacheRequest{TreeScope=TreeScope.Element,AutomationElementMode=AutomationElementMode.None};
    r.Add(AutomationElement.NativeWindowHandleProperty);
    windowRequest=r;
   }
   return windowRequest;
  }
 }
 static bool AttachedTo(AutomationElement e,IntPtr h){
  if(e==null||h==IntPtr.Zero)return false;
  var top=new TreeWalker(new NotCondition(nativeWindow)).GetParent(e,WindowProperties);
  int handle=top==null?0:top.Cached.NativeWindowHandle;
  return handle!=0&&GetAncestor(new IntPtr(handle),2)==h;
 }
 static bool LiveTab(AutomationElement tab,IntPtr h,string room){
  return tab!=null&&tab.Current.ControlType==ControlType.TabItem&&Room(tab.Current.Name)==room&&
   BrowserElement(tab)&&AttachedTo(tab,h);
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
  internal AutomationElement page,microphone,leave,host,back,tab;
  internal bool BlankPip{get{return host!=null&&back!=null;}}
  internal bool ValidatePip(string process,string room){
   if(!BlankPip||!small||!Compact(h)||!back.Current.IsEnabled||host.Current.IsOffscreen)return false;
   return PipEvidence(process,true,Address(page),host.Current.Name,back.Current.Name,Title(h),room,
    BrowserElement(host)&&BrowserElement(back)&&AttachedTo(host,h)&&AttachedTo(back,h));
  }
  internal bool LinkPip(AutomationElement root,string process,string room){
   if(!small||process!="chrome"||Address(page)!="about:blank"||!SameCall("Meet",room,Room(Title(h))))return false;
   var labels=new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text),buttons);
   foreach(AutomationElement el in root.FindAll(TreeScope.Descendants,labels)){
    string label=el.Current.Name;
    if(el.Current.ControlType==ControlType.Text&&label=="meet.google.com"&&BrowserElement(el)){
     if(host!=null)return false;host=el;
    }else if(el.Current.ControlType==ControlType.Button&&
      PipEvidence(process,true,"about:blank","meet.google.com",label,Title(h),room,true)&&BrowserElement(el)){
     if(back!=null)return false;back=el;
    }
   }
   if(!ValidatePip(process,room))return false;
   key=room;return true;
  }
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
  internal Signals(bool desktop){this.desktop=desktop;changed=Changed;structure=Structure;}
  internal int Revision{get{return System.Threading.Volatile.Read(ref revision);}}
  // Hiding the native Teams toolbar is a request to check both surfaces
  // immediately. Only a fresh, linked pair can bracket this interval.
  // Never downgrade a concurrent mute, disable or structural notification.
  readonly bool desktop;
  void Changed(object sender,AutomationPropertyChangedEventArgs e){
   if(desktop&&e.Property==AutomationElement.IsOffscreenProperty){
    try{wake.Set();}catch(ObjectDisposedException){}
   }else Invalidate();
  }
  void Invalidate(){
   System.Threading.Interlocked.Increment(ref revision);
   try{wake.Set();}catch(ObjectDisposedException){}
  }
  internal bool Wait(int ms){return wake.WaitOne(ms);}
  void Add(AutomationElement e,params AutomationProperty[] properties){
   if(e==null)return;
   try{Automation.AddAutomationPropertyChangedEventHandler(e,TreeScope.Element,changed,properties);watched.Add(e);}catch{}
  }
  // Native Teams owns a stable primary control even while creating a
  // floating one. Keep its change notifications across layout changes.
  // Removing and reinstalling WebView2 handlers synchronously during a
  // handoff stalls the reader. Both surfaces are still polled live.
  AutomationElement subscribed;
  internal void WatchPrimary(View primary){
   if(primary==null||!primary.Usable)return;
   if(subscribed!=null)try{if(Automation.Compare(subscribed,primary.microphone))return;}catch{}
   Clear();
   Add(primary.microphone,AutomationElement.NameProperty,AutomationElement.IsEnabledProperty,
    AutomationElement.IsOffscreenProperty,TogglePattern.ToggleStateProperty);
   if(watched.Count!=0)subscribed=primary.microphone;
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
   subscribed=null;
   foreach(var e in watched)try{Automation.RemoveAutomationPropertyChangedEventHandler(e,changed);}catch{}
   watched.Clear();
   foreach(var parent in parents)try{Automation.RemoveStructureChangedEventHandler(parent,structure);}catch{}
   parents.Clear();
  }
  public void Dispose(){Clear();wake.Dispose();}
 }
 // Bind once to the browser's own tab, the HTTPS document and its two
 // call controls. Cache object identities only. Switching tabs never
 // transfers trust to a second window or extends a prior observation.
 internal static MicState MainControl(bool valid,string key,string address,string tab,
     string first,string second,string leave,bool micEnabled,bool exitEnabled){
  if(!valid||!SameCall("Meet",key,PageKey("Meet",address))||
     !SameCall("Meet",key,Room(tab))||!micEnabled||!exitEnabled)return MicState.Unknown;
  var pair=new Buttons("Meet");
  if(pair.Add(first,"",true)!=1||pair.Add(leave,"",true)!=2||
     pair.Result!=ReadAction("Meet",second,""))return MicState.Unknown;
  return pair.Result;
 }
 // Each pinned poll is one bounded batch. No task survives a completed
 // poll, and no UIA result is reused across polls. MicWatcher still
 // rejects the entire reply if the original deadline expires.
 internal struct MeetControl {
  internal readonly string label;
  internal readonly bool valid;
  internal MeetControl(string text,bool ok){label=text;valid=ok;}
 }
 internal static MicState PollMeet(string room,Func<MeetControl> microphone,Func<MeetControl> leave,
     Func<MeetControl> tab,Func<string> address,Func<bool> scope,out bool intact){
  intact=false;
  if(!scope())return MicState.Unknown;
  MeetControl first=default(MeetControl),exit=default(MeetControl),anchor=default(MeetControl);
  string url=null;
  // Chrome can stall unrelated accessibility providers while creating a
  // PiP. Issue independent requests together on the MTA reader and pool.
  // Never race them for a winning answer. All must pass, followed by a
  // second live mic read and a final check for competing meetings.
  System.Threading.Tasks.Parallel.Invoke(
   ()=>{first=microphone();},()=>{exit=leave();},()=>{anchor=tab();},()=>{url=address();});
  if(!anchor.valid||!SameCall("Meet",room,Room(anchor.label))||
     !SameCall("Meet",room,PageKey("Meet",url)))return MicState.Unknown;
  var second=microphone();
  intact=scope();
  return MainControl(intact,room,url,anchor.label,first.label,second.label,exit.label,
   first.valid&&second.valid,exit.valid);
 }
 internal static bool OtherWindow(bool primary,bool compact,bool meet,string title,string key){
  // A PiP for this room can be created or destroyed during a read.
  // Never query its document. Reject a competing call instead.
  if(!meet)return false;
  return (!primary&&!compact)||!SameCall("Meet",key,Room(title));
 }
 // A changed label is a wake-up hint only. The original controls, tab,
 // HTTPS origin and competing windows still have to pass the full check.
 internal sealed class MicCadence {
  MicState previous;
  int next=-1;
  internal bool WasKnown{get{return previous!=MicState.Unknown;}}
  internal bool ProbeMuted{get{return previous==MicState.Muted;}}
  internal void Observed(MicState value){
   // The timeline uses whole milliseconds. Two positive reads sharing
   // one boundary bracket zero samples. Give the second one a new tick.
   next=value==previous?-1:value==MicState.Open?1:value==MicState.Unknown?0:-1;
   previous=value;
  }
  internal int Delay(int normal){return next<0?normal:next;}
  internal void Interrupted(){previous=MicState.Unknown;next=0;}
  internal const int MutedProbeMs=10;
  internal const int DesktopPollMs=32;
  internal static bool Invalidated(bool desktop,int before,int after){
   return !desktop||before!=after;
  }
 }
  internal static bool Restoring(bool wasMinimized,bool minimized,bool sameWindow,
      bool knownFloating,bool currentFloating,bool stable){
   return wasMinimized&&!minimized&&sameWindow&&knownFloating&&currentFloating&&stable;
  }
 // A full tree walk checks uniqueness and object identity only. It
 // cannot supply a mic state, substitute for a read or extend stale evidence.
 internal static class DesktopSurvey {
  internal const int ExpiryMs=2500;
  internal const int RefreshMs=1100;
  internal static bool Renew(ref long verified,long started,long now,bool sameView,bool identical){
   if(!sameView||started<verified)return true; // retired before completion
   if(!identical||started>now||now-verified>=ExpiryMs)return false;
   verified=started;
   return true;
  }
 }
 sealed partial class Reader:IDisposable {
  readonly int pid;
  readonly bool native;
  readonly string service,process;
  readonly CacheRequest request=Properties();
  readonly Signals signals;
  readonly Binding binding=new Binding();
  long fullScanAt;
  bool RecentScan{get{return clock.ElapsedMilliseconds-fullScanAt<DesktopSurvey.ExpiryMs;}}
  string key="";
  View main,mini,visibleMeet;
  AutomationElement anchor;
  List<IntPtr> known;
  internal Reader(int id,string app){
   pid=id;service=app;process=Detect.Name(pid);
   native=service=="Teams"&&(process=="ms-teams"||process=="teams");
   signals=new Signals(native);
  }
  internal long Window{get{return binding.Window;}}
  IntPtr Primary{get{return new IntPtr(Window);}}
  bool ChromeMeet{get{return service=="Meet"&&process=="chrome";}}
  readonly AutoPip pipSwitch=new AutoPip();
  readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
  readonly MicCadence cadence=new MicCadence();
  int readRevision;
  long lastScanMs;
  bool Wake(){
   bool invalidate=MicCadence.Invalidated(native,readRevision,signals.Revision);
   if(invalidate)cadence.Interrupted();
   return invalidate;
  }
  internal bool Wait(){
   int normal=ChromeMeet?pipSwitch.Delay(clock.ElapsedMilliseconds):native?MicCadence.DesktopPollMs:120;
   int delay=cadence.Delay(normal);
   // After a slow layout scan, make the next observation before another
   // full scan. This does not change the evidence deadline.
   if((native||ChromeMeet)&&lastScanMs>=100&&cadence.WasKnown)delay=1;
   if(delay==0)return false;
   var probe=ChromeMeet?pinned:native?(mini??main):null;
   if(probe==null||!probe.Usable||!cadence.ProbeMuted)return signals.Wait(delay)&&Wake();
   // Only a wake-up hint. Never use a single button to grant access.
   long until=clock.ElapsedMilliseconds+delay;
   for(;;){
    long remaining=until-clock.ElapsedMilliseconds;
    if(remaining<=0)return false;
    if(signals.Wait((int)Math.Min(remaining,MicCadence.MutedProbeMs)))return Wake();
    if(clock.ElapsedMilliseconds>=until)return false;
    try{if(ReadAction(service,probe.microphone.Current.Name,"")!=MicState.Muted)return false;}
    catch{return false;}
   }
  }
  bool Eligible(IntPtr h){return native||Detect.Match(process,Title(h))==service;}
  List<IntPtr> Windows(){
   var list=new List<IntPtr>();
   if(!EnumWindows(delegate(IntPtr h,IntPtr unused){
    if(Owned(pid,h)&&IsWindowVisible(h)&&(ChromeMeet?!Compact(h)&&Eligible(h):
       Eligible(h)||(Window!=0&&Compact(h))))list.Add(h);
    return true;
   },IntPtr.Zero))throw new InvalidOperationException();
   return list;
  }
  bool Valid(View v){
   if(!Owned(pid,v.h)||!IsWindowVisible(v.h)||v.iconic!=IsIconic(v.h)||v.small!=Compact(v.h))return false;
   if(native)return true;
   if(v.BlankPip)return service=="Meet"&&v.ValidatePip(process,Window==0?v.key:key);
   return (v.small||Eligible(v.h))&&v.key.Length>0&&PageKey(service,Address(v.page))==v.key;
  }
  // Walking the entire Teams tree (calendar or call) can block the
  // first unmute for hundreds of milliseconds. One bounded worker checks
  // uniqueness while the reader still reads both live controls on every
  // sample. New windows and layout changes always use the foreground path.
  sealed class BackgroundCheck {
   internal readonly List<IntPtr> windows;
   internal readonly long start;
   internal System.Threading.Tasks.Task<bool> task;
   internal readonly View primary;
   internal bool identical;
   internal BackgroundCheck(List<IntPtr> list,long time,View view){windows=list;start=time;primary=view;}
   internal bool Matches(List<IntPtr> list){return windows.Count==list.Count&&windows.TrueForAll(list.Contains);}
  }
  BackgroundCheck pending;
  long verifiedAt;
  bool Survey(BackgroundCheck check){
   try{
    using(var probe=new Reader(pid,service)){
     foreach(var h in check.windows){
      var v=probe.Discover(h,"");
      if(v==null||v.call||v.small)return false;
     }
     // Read immutable element identities only, never the main reader's
     // mutable result. A disappeared primary cannot renew a new view.
     var p=check.primary;
     if(p!=null)try{
      var v=probe.Discover(p.h,"");
      check.identical=v!=null&&v.Usable&&!v.iconic&&!v.small&&
       Automation.Compare(p.microphone,v.microphone)&&Automation.Compare(p.leave,v.leave)&&Automation.Compare(p.page,v.page);
     }catch{check.identical=false;}
     return true;
    }
   }catch{return false;}
  }
  bool AuditDesktop(List<IntPtr> list){
   long now=clock.ElapsedMilliseconds;
   var others=list.FindAll(h=>h!=Primary&&h!=floatingLayout&&known.Contains(h)&&(mini==null||mini.h!=h)&&!Compact(h));
   var stable=main!=null&&main.Usable&&!main.iconic&&mini==null&&main.h==Primary&&
    list.Contains(Primary)&&!IsIconic(Primary)&&list.Count==others.Count+1?main:null;
   if(pending!=null&&pending.task.IsCompleted){
    var check=pending;pending=null;
    if(check.Matches(others)){
     if(check.task.Status!=System.Threading.Tasks.TaskStatus.RanToCompletion||!check.task.Result)return false;
     if(others.Count>0&&!DesktopSurvey.Renew(ref verifiedAt,check.start,now,true,true))return false;
     if(!DesktopSurvey.Renew(ref fullScanAt,check.start,now,stable!=null&&stable==check.primary,check.identical))return false;
    }
   }
   if(others.Count==0)verifiedAt=now;
   if(now-verifiedAt>=DesktopSurvey.ExpiryMs)return false;
   if(pending==null&&(now-verifiedAt>=DesktopSurvey.RefreshMs||
      (stable!=null&&now-fullScanAt>=DesktopSurvey.RefreshMs&&RecentScan))){
    var check=new BackgroundCheck(others,now,stable);
    pending=check;
    check.task=System.Threading.Tasks.Task.Run(()=>Survey(check));
   }
   return true;
  }
  // Minimize/restore changes window geometry, not necessarily the
  // WebView controls. Refresh both original controls before walking
  // the entire accessibility tree. Never reuse their last state.
  View RefreshPrimary(IntPtr h){
   if(h!=Primary||main==null||main.h!=h||!main.Usable||Compact(h))return null;
   var v=new View{h=h,iconic=IsIconic(h),page=main.page,microphone=main.microphone,leave=main.leave};
   try{
    v.Read(service,request,true);
    if(v.Usable&&Valid(v))return v;
   }catch(ElementNotAvailableException){}
   return null;
  }
  View Discover(IntPtr h,string primaryRoom){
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
    if(v.key==""){
     if(service!="Meet"||!v.LinkPip(root,process,primaryRoom))return null;
    }else{
     if(SeveralTabs(root))return null;
     if(service=="Meet"&&process=="chrome"&&!v.small)v.tab=RoomTab(root,v.key);
    }
    v.continuation=service=="Meet"&&v.iconic&&h==Primary&&visibleMeet!=null&&
      Eligible(h)&&SameCall("Meet",key,v.key)&&Automation.Compare(visibleMeet.page,v.page)&&v.page.Current.IsOffscreen;
   }
   v.Read(service,request,false);
   if(v.continuation&&!MinimizedPair(v.iconic,Eligible(h),v.page.Current.IsOffscreen,
      v.microphone!=null&&v.microphone.Current.IsOffscreen,v.leave!=null&&v.leave.Current.IsOffscreen,
      Identical(visibleMeet,v),key,v.key)){
    v.continuation=false;v.microphone=null;v.leave=null;v.result=MicState.Unknown;v.call=false;
   }
   if(!Valid(v)){
    if(ChromeMeet&&v.iconic!=IsIconic(h))throw new ElementNotAvailableException();
    throw new InvalidOperationException();
   }
   return v;
  }
  static bool Identical(View a,View b){
   if(a==null||b==null)return a==b;
   if(a.h!=b.h||!a.Usable||!b.Usable)return false;
   try{return Automation.Compare(a.microphone,b.microphone)&&Automation.Compare(a.leave,b.leave)&&Automation.Compare(a.page,b.page);}catch{return false;}
  }
  void Forget(){known=null;main=null;mini=null;visibleMeet=null;floatingLayout=IntPtr.Zero;if(!native)signals.Clear();}
  View pinned;
  static CacheRequest PinnedProperties(){
   var c=new CacheRequest{TreeScope=TreeScope.Element,AutomationElementMode=AutomationElementMode.None};
   c.Add(AutomationElement.NameProperty);c.Add(AutomationElement.ControlTypeProperty);
   c.Add(AutomationElement.IsEnabledProperty);c.Add(AutomationElement.ProcessIdProperty);
   return c;
  }
  // Cache only the property list on each worker. Never share a mutable
  // CacheRequest between UIA threads or keep the returned values.
  [ThreadStatic] static CacheRequest pinRequest;
  static CacheRequest PinRequest{get{return pinRequest??(pinRequest=PinnedProperties());}}
  MeetControl ReadButton(AutomationElement button){
   var info=button.GetUpdatedCache(PinRequest).Cached;
   return new MeetControl(info.Name,info.IsEnabled&&info.ControlType==ControlType.Button&&info.ProcessId==pid);
  }
  MeetControl ReadTab(View view){
   // A removed UIA element can keep answering property and ancestor
   // queries. Require its exact runtime ID in the live child list too.
   // Request only the matching tab. Never read neighbouring tab titles.
   var parent=TreeWalker.RawViewWalker.GetParent(view.tab);
   if(parent==null)return default(MeetControl);
   var identity=new PropertyCondition(AutomationElement.RuntimeIdProperty,view.tab.GetRuntimeId());
   AutomationElement current;
   using(PinRequest.Activate())current=parent.FindFirst(TreeScope.Children,identity);
   if(current==null)return default(MeetControl);
   var info=current.Cached;
   return new MeetControl(info.Name,info.ControlType==ControlType.TabItem&&info.ProcessId==pid&&
    AttachedTo(view.tab,view.h));
  }
  bool OnlyOriginal(){
   if(pinned==null||pinned.h!=Primary||!Owned(pid,Primary)||!IsWindowVisible(Primary))return false;
   bool primarySeen=false,selected=false,floating=false;
   bool ok=EnumWindows(delegate(IntPtr h,IntPtr unused){
    if(!Owned(pid,h)||!IsWindowVisible(h))return true;
    string title=Title(h);
    bool meeting=Detect.Match(process,title)=="Meet";
    bool compact=meeting&&Compact(h);
    if(OtherWindow(h==Primary,compact,meeting,title,key))return false;
    if(h==Primary){primarySeen=true;selected=meeting;}
    else if(compact){
     if(floating)return false;
     floating=true;
    }
    return true;
   },IntPtr.Zero);
   // Geometry is only a scheduling hint. A PiP never substitutes for
   // the authenticated original page or its buttons.
   if(!ok||!primarySeen)return false;
   pipSwitch.Observe(true,selected,clock.ElapsedMilliseconds,floating);
   return true;
  }
  MicState Original(out bool intact){
   intact=false;
   var v=pinned;
   if(v==null||!SameCall("Meet",key,v.key))return MicState.Unknown;
   // The original document can be detached from the selected tab. No
   // request goes to the currently selected page or the floating window.
   return PollMeet(key,()=>ReadButton(v.microphone),()=>ReadButton(v.leave),
    ()=>ReadTab(v),()=>Address(v.page),OnlyOriginal,out intact);
  }
  internal MicState Read(){
   readRevision=signals.Revision;
   long start=clock.ElapsedMilliseconds;
   var state=ChromeMeet?ReadChrome():Sample(true);
   lastScanMs=clock.ElapsedMilliseconds-start;
   cadence.Observed(state);
   return state;
  }
  MicState ReadChrome(){
   try{
    if(pinned!=null){
     bool intact;
     var state=Original(out intact);
     // A mixed read still closes this interval. Retry the original identities
     // once immediately before paying for a full visible-page discovery.
     if(state!=MicState.Unknown||(intact&&(cadence.WasKnown||!Eligible(Primary))))return state;
     // Rebind lost controls through the visible original page only.
     pinned=null;Forget();return MicState.Unknown;
    }
    if(Window!=0&&(!Owned(pid,Primary)||!IsWindowVisible(Primary)||!Eligible(Primary)))
     return MicState.Unknown;
    var result=Sample(true);
    if(result==MicState.Unknown||main==null||!main.Usable||main.small||main.iconic||
       main.h!=Primary||!LiveTab(main.tab,Primary,key))return MicState.Unknown;
    pinned=main;
    if(!OnlyOriginal()){pinned=null;return MicState.Unknown;}
    return result;
   }catch{pinned=null;Forget();return MicState.Unknown;}
  }
  // If Windows removes a mini-window in the middle of a read, retry
  // once against the new set. A changed mic, an ambiguous pair, a lost
  // primary or a second layout change must close the interval.
  bool Moved(List<IntPtr> windows,bool minimized){
   if(windows==null||Window==0||!Owned(pid,Primary)||!IsWindowVisible(Primary))return false;
   if(minimized!=IsIconic(Primary))return true;
   var current=Windows();
   return current.Count!=windows.Count||current.Exists(h=>!windows.Contains(h));
  }
  // On restore WebView2 can expose the closing floating toolbar for a
  // few frames, then block or throw on UIA requests to that dying HWND.
  // Limit this to an already observed transition. Check the original
  // mic and leave controls throughout. A disagreement, lost observation
  // or notification aborts immediately. This never grants a sample by
  // itself: the normal window-set and control checks still run afterwards.
  // Remember geometry only, including the short interval before the
  // compact window has built its toolbar. It can drop WS_EX_TOPMOST
  // before disappearing. Its handle is never evidence of mic state.
  IntPtr floatingLayout;
  bool RestoreReader(int before){
   var h=floatingLayout;
   if(main==null||known==null||h==IntPtr.Zero||!Restoring(main.iconic,IsIconic(Primary),
      main.h==Primary,known.Contains(h),Owned(pid,h)&&IsWindowVisible(h),
      cadence.WasKnown&&main.Usable&&(mini==null||(mini.h==h&&mini.Usable&&mini.result==main.result))))return true;
   long until=clock.ElapsedMilliseconds+220;
   while(IsWindowVisible(h)&&clock.ElapsedMilliseconds<until){
    var v=RefreshPrimary(Primary);
    if(v==null||v.iconic||v.result!=main.result||signals.Revision!=before)return false;
    System.Threading.Thread.Sleep(6);
   }
   return signals.Revision==before;
  }
  bool LostMini(bool retry,int before,List<IntPtr> list,bool minimized){
   if(!native||!retry||signals.Revision!=before||floatingLayout==IntPtr.Zero||IsWindowVisible(floatingLayout)||
      main==null||!main.Usable||!cadence.WasKnown||known==null||!known.Contains(floatingLayout))return false;
   try{return Moved(list,minimized);}catch{return false;}
  }
  MicState Sample(bool retry){
   int before=signals.Revision;
   bool minimized=native&&Window!=0&&IsIconic(Primary);
   List<IntPtr> list=null;
   MicState value=MicState.Unknown;
   try{
    if(!native&&Detect.Match(process,service=="Meet"?"Google Meet":"Microsoft Teams")!=service)return value;
    if(Window!=0&&!Owned(pid,Primary)){Forget();return value;}
    if(ChromeMeet&&anchor==null)pipSwitch.Observe(false,false,clock.ElapsedMilliseconds);
    if(visibleMeet!=null&&!IsWindowVisible(Primary))visibleMeet=null;
    if(native&&!minimized&&!RestoreReader(before))return MicState.Unknown;
    list=Windows();
    if(native&&known!=null&&!AuditDesktop(list)){Forget();return MicState.Unknown;}
    bool rediscover=!RecentScan;
    bool fast=!signals.Rebuild&&known!=null&&list.Count==known.Count&&!rediscover;
    if(fast)foreach(var h in list)if(!known.Contains(h)){fast=false;break;}
    if(fast)foreach(var v in new[]{main,mini})if(v!=null&&(!v.Usable||v.iconic!=IsIconic(v.h)||v.small!=Compact(v.h))){fast=false;break;}
    if(fast){
     foreach(var v in new[]{main,mini})if(v!=null){
      var first=v.result;
      v.Read(service,request,true);
      if(!Valid(v)||!v.Usable||(v.continuation&&visibleMeet==null)){
       if(v==mini&&LostMini(retry,before,list,minimized))return Sample(false);
       if(native&&retry&&v==main&&v.Usable&&v.result==first&&signals.Revision==before&&v.iconic!=IsIconic(Primary))return Sample(false);
       Forget();return MicState.Unknown;
      }
     }
    }else{
     View a=null,b=null;
     // Z-order usually places the PiP first. After a reader restart, resolve
     // the HTTPS page first, then require both controls to agree before binding.
     if(ChromeMeet&&Window==0&&list.Count>1)
      list=MainFirst(list);
     // During a native handoff, recheck every call surface and any new
     // window immediately. Do not repeatedly traverse an unchanged calendar
     // before reading the mic. Keep the original full-scan deadline.
     bool handoff=native&&Window!=0&&known!=null;
     foreach(var h in list){
      if(handoff&&h!=Primary&&h!=floatingLayout&&known.Contains(h)&&(mini==null||mini.h!=h)&&!Compact(h))continue;
      var v=handoff&&!rediscover?RefreshPrimary(h):null;
      if(v==null)v=Discover(h,Window!=0?key:a!=null&&a.Usable?a.key:"");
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
      if(b!=null&&b.BlankPip&&!AcquireChromePip(a.key,b.key,a.result,b.result,
         LiveTab(a.tab,a.h,a.key),Valid(a),Valid(b))){Forget();return MicState.Unknown;}
      key=a.key;
     }
     // While Chrome is creating the new PiP its hidden document can still
     // return stale buttons. Discard these, preserve only the tab identity.
     if(a==null&&b==null){Forget();return MicState.Unknown;}
     // Synchronous Chromium accessibility subscription/removal may itself
     // stall during a toolbar rebuild. Sample fresh values on a short cadence
     // instead. Never lengthen the freshness deadline to cover a slow read.
     if(native)signals.WatchPrimary(a);
     else if(!ChromeMeet&&(!Identical(main,a)||!Identical(mini,b)))signals.Watch(a,b,true);
     if(native){
      // A WebView can move its call bar while UIA is enumerating the
      // calendar or installing subscriptions. Re-read the live controls
      // before publishing, and reject a different surface set.
      foreach(var v in new[]{a,b})if(v!=null&&v.Usable){
       var first=v.result;
       v.Read(service,request,true);
       if(!v.Usable||first!=v.result){Forget();return MicState.Unknown;}
       if(!Valid(v)){
        if(retry&&Window!=0&&signals.Revision==before&&a!=null&&a.Usable&&
           (b==null||b.result==a.result)&&Moved(list,minimized))return Sample(false);
        Forget();return MicState.Unknown;
       }
      }
      if(Window!=0&&Moved(list,minimized)){
       if(retry&&signals.Revision==before&&a!=null&&a.Usable&&(b==null||b.result==a.result))return Sample(false);
       Forget();return MicState.Unknown;
      }
      if(Window==0){
       var current=Windows();
       if(current.Count!=list.Count||current.Exists(h=>!list.Contains(h))){Forget();return MicState.Unknown;}
      }
     }
     if(native){
      floatingLayout=IntPtr.Zero;
      if(a!=null&&a.iconic){
       foreach(var h in list)if(h!=a.h&&Compact(h)){
        if(floatingLayout!=IntPtr.Zero){floatingLayout=IntPtr.Zero;break;}
        floatingLayout=h;
       }
      }
     }
     main=a;mini=b;known=list;
     if(!handoff)verifiedAt=clock.ElapsedMilliseconds;
     if(!handoff||rediscover)fullScanAt=clock.ElapsedMilliseconds;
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
     if(mini.BlankPip&&main==null&&(!IsWindowVisible(Primary)||!LiveTab(anchor,Primary,key)))linked=false;
     value=Pair(linked,value,mini.result);
    }
    if(signals.Revision!=before)return MicState.Unknown;
    if(value==MicState.Unknown)known=null;
    else if(service=="Meet"&&main!=null&&main.Usable&&!main.iconic&&!main.small){
     visibleMeet=main;anchor=main.tab;
    }
    return binding.Resolve(1,main!=null?main.h:Primary,value);
   }catch(ElementNotAvailableException){
    // Chrome can replace its UIA provider while switching windows. A single
    // full discovery fits inside the original sample deadline. No previous
    // decision is returned. The old pair is only used for identity on minimize.
    if(LostMini(retry,before,list,minimized))return Sample(false);
    if(retry&&ChromeMeet&&Window!=0&&Owned(pid,Primary)&&IsWindowVisible(Primary)&&Eligible(Primary)){
     main=null;mini=null;known=null;
     return Sample(false);
    }
    Forget();return MicState.Unknown;
   }catch(Exception e)when(e is COMException||e is InvalidOperationException){
    if(LostMini(retry,before,list,minimized))return Sample(false);
    Forget();return MicState.Unknown;
   }catch{Forget();return MicState.Unknown;}
  }
  static List<IntPtr> MainFirst(List<IntPtr> windows){
   var ordered=new List<IntPtr>();
   var small=new List<IntPtr>();
   foreach(var h in windows)(Compact(h)?small:ordered).Add(h);
   ordered.AddRange(small);return ordered;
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

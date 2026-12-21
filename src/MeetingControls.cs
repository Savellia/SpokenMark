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
   case "désactiver le microphone":case "désactiver le micro":case "désactiver mon micro":
   case "couper le micro":case "couper le microphone":case "couper le son du micro":
   case "désactiver le son du microphone":case "désactiver le son du micro":return MicState.Open;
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
  internal void Add(string name,string id,bool enabled){
   string key=Clean(id),action=shortcut.Replace(Clean(name),"").Trim();
   if(enabled&&(key=="hangup-button"||key=="call-hangup"||key=="leave-call-button"||
    action=="leave call"||action=="leave meeting"||action=="hang up"||action=="quitter l'appel"||
    action=="raccrocher"||action=="quitter la réunion"||action=="quitter la visioconférence"||
    (service=="Teams"&&(action=="leave"||action=="quitter")))){
    exit=true;return;
   }
   var state=ReadAction(service,name,id);
   if(state==MicState.Unknown&&!MicId(key))return;
   if(!enabled||state==MicState.Unknown||mic!=MicState.Unknown)ambiguous=true;
   mic=state;
  }
  internal bool InCall{get{return exit;}}
  internal MicState Result{get{return exit&&!ambiguous?mic:MicState.Unknown;}}
 }
 static readonly Condition buttons=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button);
 static readonly Condition documents=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Document);
 static readonly Condition tabs=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.TabItem);
 static AutomationElement WebPage(AutomationElement root,string service){
  AutomationElement page=null;
  foreach(AutomationElement d in root.FindAll(TreeScope.Descendants,documents)){
   string url=d.GetCurrentPropertyValue(ValuePattern.ValueProperty,true) as string;
   if(!Origin(service,url))return null;
   if(page!=null)return null;
   page=d;
  }
  if(page==null)return null;
  int meetings=0;
  foreach(AutomationElement tab in root.FindAll(TreeScope.Descendants,tabs)){
   string label=tab.Current.Name;
   if(!String.IsNullOrEmpty(label)&&Detect.Match("chrome",label)!=""&&++meetings>1)return null;
  }
  return page;
 }
 internal static Buttons Inspect(AutomationElement page,string service){
  var result=new Buttons(service);
  var req=new CacheRequest{TreeScope=TreeScope.Element,AutomationElementMode=AutomationElementMode.None};
  req.Add(AutomationElement.NameProperty);req.Add(AutomationElement.AutomationIdProperty);
  req.Add(AutomationElement.IsEnabledProperty);req.Add(AutomationElement.IsOffscreenProperty);
  using(req.Activate()){
   foreach(AutomationElement e in page.FindAll(TreeScope.Descendants,buttons)){
    var b=e.Cached;
    if(!b.IsOffscreen)result.Add(b.Name,b.AutomationId,b.IsEnabled);
   }
  }
  return result;
 }
 delegate bool Callback(IntPtr window,IntPtr data);
 [DllImport("user32.dll")]static extern bool EnumWindows(Callback callback,IntPtr data);
 [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr hwnd,StringBuilder text,int max);
 static string Title(IntPtr h){var s=new StringBuilder(512);GetWindowText(h,s,512);return s.ToString();}
 internal sealed class Binding {
  IntPtr bound;
  internal long Window{get{return bound.ToInt64();}}
  internal MicState Resolve(int candidates,IntPtr handle,MicState result){
   if(candidates!=1||handle==IntPtr.Zero||(bound!=IntPtr.Zero&&bound!=handle))return MicState.Unknown;
   if(result!=MicState.Unknown)bound=handle;
   return result;
  }
 }
 static MicState Scan(int pid,string service,Binding binding){
  string process=Detect.Name(pid);
  bool native=service=="Teams"&&(process=="ms-teams"||process=="teams");
  if(!native&&Detect.Match(process,service=="Meet"?"Google Meet":"Microsoft Teams")!=service)return MicState.Unknown;
  var candidates=new List<IntPtr>();
  if(!EnumWindows(delegate(IntPtr h,IntPtr unused){
   int id;GetWindowThreadProcessId(h,out id);
   if(id==pid&&IsWindowVisible(h))candidates.Add(h);
   return true;
  },IntPtr.Zero))return MicState.Unknown;
  int count=0;IntPtr window=IntPtr.Zero;
  MicState result=MicState.Unknown;
  foreach(IntPtr h in candidates){
   if(!native&&Detect.Match(process,Title(h))!=service)continue;
   var root=AutomationElement.FromHandle(h);
   if(root==null||root.Current.ProcessId!=pid)return MicState.Unknown;
   var page=native?root:WebPage(root,service);
   if(page==null)return MicState.Unknown;
   var bar=Inspect(page,service);
   if(!bar.InCall&&native)continue;
   if(!native&&(!Origin(service,page.GetCurrentPropertyValue(ValuePattern.ValueProperty,true) as string)||Detect.Match(process,Title(h))!=service))return MicState.Unknown;
   int check;GetWindowThreadProcessId(h,out check);
   if(check!=pid||!IsWindowVisible(h))return MicState.Unknown;
   count++;result=bar.Result;window=h;
  }
  return binding.Resolve(count,window,result);
 }
 internal static int Serve(string service,string value){
  int pid;
  if((service!="Meet"&&service!="Teams")||!int.TryParse(value,out pid)||pid<=0)return 1;
  var binding=new Binding();
  using(var owner=System.Diagnostics.Process.GetProcessById(pid))
  while(Console.ReadLine()=="?"&&!owner.HasExited){
   var state=MicState.Unknown;
   try{state=Scan(pid,service,binding);}catch{}
   Console.WriteLine(state==MicState.Unknown?"?":(state==MicState.Open?"1:":"0:")+binding.Window.ToString(CultureInfo.InvariantCulture));
  }
  return 0;
 }
}

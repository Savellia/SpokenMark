using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Threading;

// One-shot, native accessibility of Chrome's own site settings. Never open
// a remote debugging connection, edit profile files or send global input.
internal static class ChromeMeetSetup {
 internal const string Page="chrome://settings/content/siteDetails?site=https%3A%2F%2Fmeet.google.com";
 internal enum Result { Unavailable,AlreadyBlocked,Blocked,NotConfirmed,Ambiguous }
 static int running;
 internal static void Start(System.Windows.Forms.Control owner,Action<Result> done){
  if(Interlocked.CompareExchange(ref running,1,0)!=0){done(Result.Ambiguous);return;}
  ThreadPool.QueueUserWorkItem(delegate{
   Result result=Result.Unavailable;
   try{result=Configure();}
   catch(Exception){result=Result.NotConfirmed;}
   finally{Interlocked.Exchange(ref running,0);}
   try{owner.BeginInvoke(new Action(delegate{if(!owner.IsDisposed)done(result);}));}
   catch(InvalidOperationException){/* The window was closed. */}
  });
 }
 internal static bool Trusted(string address){
  return address==Page||address=="chrome://settings/content/siteDetails?site=https://meet.google.com";
 }
 internal static bool Permission(string name,string id){
  return id=="permission"&&(name=="Picture-in-picture automatique"||
   name=="Automatic picture-in-picture"||name=="Automatic Picture-in-Picture");
 }
 internal static bool Block(string value){return value=="Bloquer"||value=="Block";}
 internal static bool CanChange(string value){
  switch(value){
   case "Autoriser":case "Autoriser (par défaut)":case "Demander":case "Demander (par défaut)":
   case "Allow":case "Allow (default)":case "Ask":case "Ask (default)":return true;
   default:return false;
  }
 }
 static string Value(AutomationElement e){return e.GetCurrentPropertyValue(ValuePattern.ValueProperty,true) as string;}
 static readonly Condition docs=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Document);
 static readonly Condition boxes=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ComboBox);
 static readonly TreeWalker documents=new TreeWalker(docs);
 internal static string Chrome(){
  foreach(var baseDir in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.LocalApplicationData}){
   string dir=Environment.GetFolderPath(baseDir);
   if(String.IsNullOrEmpty(dir))continue;
   string exe=Path.Combine(dir,"Google","Chrome","Application","chrome.exe");
   if(File.Exists(exe))return exe;
  }
  return null;
 }
 delegate bool Callback(IntPtr window,IntPtr data);
 [DllImport("user32.dll")]static extern bool EnumWindows(Callback callback,IntPtr data);
 [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 static bool Owner(IntPtr handle,int pid){
  int current;
  return handle!=IntPtr.Zero&&IsWindowVisible(handle)&&GetWindowThreadProcessId(handle,out current)!=0&&pid==current;
 }
 static bool ChromeWindow(IntPtr handle,string exe,out int pid){
  pid=0;
  if(handle==IntPtr.Zero||!IsWindowVisible(handle)||GetWindowThreadProcessId(handle,out pid)==0)return false;
  try{
   using(var p=Process.GetProcessById(pid))
    return p.ProcessName=="chrome"&&String.Equals(p.MainModule.FileName,exe,StringComparison.OrdinalIgnoreCase);
  }catch{return false;}
 }
 static AutomationElement Find(IntPtr window,int pid,out AutomationElement page){
  page=null;
  var root=AutomationElement.FromHandle(window);
  if(root==null||root.Current.ProcessId!=pid)return null;
  var found=root.FindAll(TreeScope.Descendants,docs);
  foreach(AutomationElement doc in found){
   if(doc.Current.AutomationId!="RootWebArea"||!Trusted(Value(doc)))continue;
   if(page!=null)return null;
   page=doc;
  }
  var address=Address(root);
  if(page==null||page.Current.IsOffscreen||address==null||!Trusted(Value(address)))return null;
  if(page.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.NameProperty,"meet.google.com"))==null)return null;
  AutomationElement choice=null;
  foreach(AutomationElement box in page.FindAll(TreeScope.Descendants,boxes)){
   if(!Permission(box.Current.Name,box.Current.AutomationId))continue;
   if(choice!=null)return null;
   choice=box;
  }
  return choice;
 }
 static bool StillBound(IntPtr w,int pid,AutomationElement page,AutomationElement item){
  return Owner(w,pid)&&item.Current.ProcessId==pid&&item.Current.IsEnabled&&
   item.Current.ControlType==ControlType.ComboBox&&Permission(item.Current.Name,item.Current.AutomationId)&&
   Automation.Compare(documents.GetParent(item),page)&&!page.Current.IsOffscreen&&Trusted(Value(page));
 }
 internal static Result Apply(IntPtr w,string exe){
  int pid;
  if(!ChromeWindow(w,exe,out pid))return Result.Unavailable;
  AutomationElement page;
  var box=Find(w,pid,out page);
  if(box==null||!StillBound(w,pid,page,box))return Result.Unavailable;
  string current=Value(box);
  if(Block(current)||current=="Bloquer (par défaut)"||current=="Block (default)")return Result.AlreadyBlocked;
  if(!CanChange(current)||GetForegroundWindow()!=w)return Result.NotConfirmed;
  object expand;
  if(!box.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out expand))return Result.NotConfirmed;
  var menu=(ExpandCollapsePattern)expand;
  if(menu.Current.ExpandCollapseState!=ExpandCollapseState.Collapsed||
     !StillBound(w,pid,page,box)||Value(box)!=current)return Result.NotConfirmed;
  menu.Expand();
  try{
   for(int step=0;step<12;step++){
    Thread.Sleep(80);
    if(GetForegroundWindow()!=w||!StillBound(w,pid,page,box))return Result.NotConfirmed;
    AutomationElement option=null;
    foreach(AutomationElement node in box.FindAll(TreeScope.Descendants,Condition.TrueCondition)){
     if(!Block(node.Current.Name)||!node.Current.IsEnabled||
        (node.Current.ControlType!=ControlType.ListItem&&node.Current.ControlType!=ControlType.MenuItem))continue;
     if(option!=null)return Result.Ambiguous;
     option=node;
    }
    if(option==null)continue;
    if(!StillBound(w,pid,page,box)||Value(box)!=current||!Block(option.Current.Name)||GetForegroundWindow()!=w)return Result.NotConfirmed;
    object action;
    if(option.TryGetCurrentPattern(SelectionItemPattern.Pattern,out action))
     ((SelectionItemPattern)action).Select();
    else if(option.TryGetCurrentPattern(InvokePattern.Pattern,out action))
     ((InvokePattern)action).Invoke();
    else return Result.NotConfirmed;
    break;
   }
  }finally{
   try{if(StillBound(w,pid,page,box)&&menu.Current.ExpandCollapseState==ExpandCollapseState.Expanded)menu.Collapse();}catch{}
  }
  for(int step=0;step<10;step++){
   Thread.Sleep(100);
   if(!StillBound(w,pid,page,box))break;
   if(Block(Value(box)))return Result.Blocked;
  }
  return Result.NotConfirmed;
 }
 static AutomationElement Address(AutomationElement root){
  var fields=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"view_1012"));
  return fields.Count==1&&fields[0].Current.ControlType==ControlType.Edit?fields[0]:null;
 }
 static bool Navigate(IntPtr w,int pid,string blank){
  AutomationElement root=AutomationElement.FromHandle(w);
  if(root==null||root.Current.ProcessId!=pid)return false;
  var bar=Address(root);
  if(bar==null||!BarMatches(Value(bar),blank))return false;
  var doc=root.FindFirst(TreeScope.Descendants,new AndCondition(docs,new PropertyCondition(AutomationElement.AutomationIdProperty,"RootWebArea")));
  if(doc==null||Value(doc)!=blank||GetForegroundWindow()!=w)return false;
  object edit;
  if(!bar.TryGetCurrentPattern(ValuePattern.Pattern,out edit)||((ValuePattern)edit).Current.IsReadOnly)return false;
  bar.SetFocus();
  if(!bar.Current.HasKeyboardFocus||!BarMatches(Value(bar),blank)||GetForegroundWindow()!=w)return false;
  ((ValuePattern)edit).SetValue(Page);
  for(int step=0;step<12;step++){
   Thread.Sleep(100);
   if(!bar.Current.HasKeyboardFocus||Value(bar)!=Page||GetForegroundWindow()!=w)return false;
   var nodes=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"match-0"));
   if(nodes.Count!=1)continue;
   foreach(AutomationElement item in nodes){
    if(item.Current.ControlType!=ControlType.ListItem||item.Current.AutomationId!="match-0"||!Suggestion(item.Current.Name))continue;
    object invoke;
    if(item.TryGetCurrentPattern(InvokePattern.Pattern,out invoke)&&GetForegroundWindow()==w&&
       bar.Current.HasKeyboardFocus&&Value(bar)==Page&&Value(doc)==blank&&Suggestion(item.Current.Name)){
     ((InvokePattern)invoke).Invoke();
     return true;
    }
   }
  }
  return false;
 }
 static bool BarMatches(string text,string blank){
  return text==blank||text==Uri.UnescapeDataString(blank)||(!String.IsNullOrEmpty(text)&&text.Replace('/','\\')==new Uri(blank).LocalPath);
 }
 internal static bool Suggestion(string name){
  return name==Page||(name!=null&&System.Text.RegularExpressions.Regex.IsMatch(name,"^"+System.Text.RegularExpressions.Regex.Escape(Page)+
   @"(?:, actuellement ouvert, appuyez sur la touche tabulation, puis sur Entrée pour passer à l'onglet ouvert)?, 1 (sur|of) [1-9]\d*\z"));
 }
 internal static Result Configure(){
  string exe=Chrome();
  if(exe==null)return Result.Unavailable;
  var before=new HashSet<IntPtr>();
  EnumWindows(delegate(IntPtr h,IntPtr d){before.Add(h);return true;},IntPtr.Zero);
  string args="--new-window ";
  string file=Path.Combine(Path.GetTempPath(),"SpokenMark-"+Guid.NewGuid().ToString("N")+".html");
  using(var f=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
  using(var stream=new StreamWriter(f))
   stream.Write("<!doctype html><meta charset=utf-8><title>SpokenMark</title><p>SpokenMark &middot; Chrome &middot; Google Meet</p>");
  try{return Open(exe,args,new Uri(file).AbsoluteUri,before);}
  finally{try{File.Delete(file);}catch{}}
 }
 static Result Open(string exe,string args,string blank,HashSet<IntPtr> before){
  using(Process.Start(new ProcessStartInfo(exe,args+blank){UseShellExecute=false})){}
  var sw=Stopwatch.StartNew();
  IntPtr target=IntPtr.Zero;
  while(sw.ElapsedMilliseconds<12000){
   Thread.Sleep(200);
   IntPtr w=GetForegroundWindow();
   int pid;
   if(target!=IntPtr.Zero&&target!=w)return Result.Ambiguous;
   if(w==IntPtr.Zero||before.Contains(w)||!ChromeWindow(w,exe,out pid))continue;
   try{
    if(target==IntPtr.Zero){
     if(!Navigate(w,pid,blank))continue;
     target=w;
    }
    var result=Apply(w,exe);
    if(result!=Result.Unavailable){
     if(result==Result.Blocked||result==Result.AlreadyBlocked)CloseSetup(w,pid);
     return result;
    }
   }catch(ElementNotAvailableException){ /* Chrome can replace its initial document while loading. */ }
  }
  return Result.Unavailable;
 }
 // Only the tab created here, never a window that the user has reused.
 static void CloseSetup(IntPtr w,int pid){
  try{
   var root=AutomationElement.FromHandle(w);
   var tabs=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.TabItem));
   if(tabs.Count!=1||tabs[0].Current.AutomationId!="view_20")return;
   var close=tabs[0].FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button));
   if(close.Count!=1||(close[0].Current.Name!="Fermer"&&close[0].Current.Name!="Close"))return;
   object action;
   AutomationElement page;
   if(!close[0].TryGetCurrentPattern(InvokePattern.Pattern,out action)||Find(w,pid,out page)==null)return;
   if(Owner(w,pid)&&GetForegroundWindow()==w&&Trusted(Value(page)))((InvokePattern)action).Invoke();
  }catch{ /* If the tab changes, leave it open. */ }
 }
}

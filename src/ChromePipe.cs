using System;
using System.IO;
using System.IO.Pipes;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Web.Script.Serialization;

// Two anonymous, inherited, local-only handles. Never connect to the user's
// existing browser, open a TCP listener, or accept a user-supplied command.
internal sealed class ChromePipe:IDisposable {
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 struct Startup {
  public int cb;public IntPtr reserved,desktop,title;
  public int x,y,w,h,cols,rows,fill,flags;
  public short show,size;
  public IntPtr bytes,input,output,error,attrs;
 }
 [StructLayout(LayoutKind.Sequential)]struct Handles{public IntPtr process,thread;public int pid,tid;}
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool InitializeProcThreadAttributeList(IntPtr list,int count,int flags,ref IntPtr size);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool UpdateProcThreadAttribute(IntPtr list,uint flags,IntPtr attribute,IntPtr value,IntPtr bytes,IntPtr prev,IntPtr ret);
 [DllImport("kernel32.dll")]static extern void DeleteProcThreadAttributeList(IntPtr list);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool CreateProcessW(string path,StringBuilder cmd,IntPtr pa,IntPtr ta,bool inherit,uint flags,IntPtr env,string cwd,ref Startup si,out Handles pi);
 [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
 static Process Launch(string exe,string options,IntPtr toChrome,IntPtr fromChrome){
  var count=new IntPtr(2*IntPtr.Size);IntPtr size=IntPtr.Zero;
  InitializeProcThreadAttributeList(IntPtr.Zero,1,0,ref size);
  if(size==IntPtr.Zero)throw new IOException("Startup");
  IntPtr attrs=Marshal.AllocHGlobal(size),data=Marshal.AllocHGlobal(count);bool initialized=false;
  try{
   if(!InitializeProcThreadAttributeList(attrs,1,0,ref size))throw new IOException("Startup");
   initialized=true;Marshal.WriteIntPtr(data,toChrome);Marshal.WriteIntPtr(data,IntPtr.Size,fromChrome);
   if(!UpdateProcThreadAttribute(attrs,0,new IntPtr(0x00020002),data,count,IntPtr.Zero,IntPtr.Zero))throw new IOException("Handles");
   var info=new Startup{cb=Marshal.SizeOf(typeof(Startup)),attrs=attrs};
   Handles child;
   string cmd="\""+exe+"\" --remote-debugging-pipe --remote-debugging-io-pipes="+toChrome.ToInt64()+","+fromChrome.ToInt64()+" "+options;
   if(!CreateProcessW(exe,new StringBuilder(cmd),IntPtr.Zero,IntPtr.Zero,true,0x00080000,IntPtr.Zero,Path.GetDirectoryName(exe),ref info,out child))
    throw new IOException("Launch");
   try{return Process.GetProcessById(child.pid);}
   finally{CloseHandle(child.thread);CloseHandle(child.process);}
  }finally{if(initialized)DeleteProcThreadAttributeList(attrs);Marshal.FreeHGlobal(data);Marshal.FreeHGlobal(attrs);}
 }
 readonly AnonymousPipeServerStream send,receive;
 readonly byte[] chunk=new byte[16384];
 int offset,end,serial;
 readonly JavaScriptSerializer encode=new JavaScriptSerializer();
 readonly DataContractJsonSerializer decode=new DataContractJsonSerializer(typeof(Envelope));
 internal readonly Process Browser;
 internal ChromePipe(string service,bool standalone){
  if(service!="Teams"&&service!="Meet")throw new ArgumentException();
  string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Google","Chrome","Application","chrome.exe");
  if(!File.Exists(exe))throw new FileNotFoundException("Chrome");
  string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SpokenMark-BrowserTrial",service);
  string url=service=="Meet"?"https://meet.google.com/":"https://teams.microsoft.com/";
  string options="--no-first-run --no-default-browser-check --disable-extensions --disable-sync ";
#if FIXTURE
  folder=Fixtures.Profile;url=Fixtures.Url;
  options+="--headless=new --disable-background-networking ";
#endif
  Directory.CreateDirectory(folder);
  foreach(var dir in new[]{folder,Path.GetDirectoryName(folder)})
   if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException("Profile");
  if(folder.IndexOf('"')>=0||!Path.IsPathRooted(folder))throw new IOException("Profile");
  options+="--user-data-dir=\""+folder+"\" "+(standalone?"--app=":"--new-window ")+"\""+url+"\"";
  try{
   send=new AnonymousPipeServerStream(PipeDirection.Out,HandleInheritability.Inheritable);
   receive=new AnonymousPipeServerStream(PipeDirection.In,HandleInheritability.Inheritable);
   Browser=Launch(exe,options,send.ClientSafePipeHandle.DangerousGetHandle(),receive.ClientSafePipeHandle.DangerousGetHandle());
   send.DisposeLocalCopyOfClientHandle();receive.DisposeLocalCopyOfClientHandle();
  }catch{Dispose();throw;}
 }
 [DataContract]internal class Target {
  [DataMember]internal string targetId;
  [DataMember]internal string type;
  [DataMember]internal string url;
 }
 [DataContract]internal class Frame {
  [DataMember]internal string id;
  [DataMember]internal string loaderId;
  [DataMember]internal string url;
 }
 [DataContract]internal class Tree{[DataMember]internal Frame frame;}
 [DataContract]internal class Result {
  [DataMember]internal Target[] targetInfos;
  [DataMember]internal string sessionId;
  [DataMember]internal Tree frameTree;
  [DataMember]internal int executionContextId;
  [DataMember]internal Remote result;
 }
 [DataContract]internal class Remote{[DataMember]internal string value;}
 [DataContract]internal class Envelope {
  [DataMember]internal int id;
  [DataMember]internal Result result;
  [DataMember]internal string sessionId;
 }
 MemoryStream Read(){
  var response=new MemoryStream();
  while(true){
   if(offset==end){offset=0;end=receive.Read(chunk,0,chunk.Length);if(end==0)throw new EndOfStreamException();}
   int zero=Array.IndexOf(chunk,(byte)0,offset,end-offset);
   int length=(zero<0?end:zero)-offset;
   if(length+response.Length>1024*1024)throw new IOException("Oversized response");
   response.Write(chunk,offset,length);offset+=length;
   if(zero>=0){offset++;response.Position=0;return response;}
  }
 }
 internal sealed class Unavailable:Exception{}
 Result Request(string method,object args,string session=null){
  int id=++serial;
  var request=new Dictionary<string,object>{{"id",id},{"method",method},{"params",args}};
  if(session!=null)request.Add("sessionId",session);
  byte[] payload=Encoding.UTF8.GetBytes(encode.Serialize(request)+"\0");
  send.Write(payload,0,payload.Length);
  for(int n=0;n<128;n++)using(var stream=Read()){
   var message=(Envelope)decode.ReadObject(stream);
   if(message.id!=id)continue;
   if(message.result==null||message.sessionId!=session)throw new Unavailable();
   return message.result;
  }
  throw new IOException("Response missing");
 }
 internal Target[] Pages(){return Request("Target.getTargets",new{filter=new object[]{new{type="page"},new{exclude=true}}}).targetInfos;}
 internal string Attach(string id){return Request("Target.attachToTarget",new{targetId=id,flatten=true}).sessionId;}
 internal void Detach(string session){try{Request("Target.detachFromTarget",new{sessionId=session});}catch(Unavailable){}}
 internal Frame Document(string session){return Request("Page.getFrameTree",new{},session).frameTree.frame;}
 internal int Isolate(string session,string frame){
  return Request("Page.createIsolatedWorld",new{frameId=frame,worldName="SpokenMark.MicrophoneState"},session).executionContextId;
 }
 internal string Sample(string session,int world,string service){
  var r=Request("Runtime.evaluate",new{expression=WebButtons.Expression(service),contextId=world,returnByValue=true,silent=true,
   userGesture=false,timeout=400},session).result;
  if(r==null||r.value==null||r.value.Length>100)throw new Unavailable();
  return r.value;
 }
#if FIXTURE
 internal void Cover(){Request("Target.createTarget",new{url=Fixtures.CoverUrl,background=false});}
 internal void Done(){Request("Browser.close",new{});}
#endif
 public void Dispose(){
  if(send!=null)send.Dispose();if(receive!=null)receive.Dispose();if(Browser!=null)Browser.Dispose();
 }
}

using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wasapi.CoreAudioApi.Interfaces;
using NAudio.Wave;

[ComVisible(true),Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] public interface IAgileObject {}
[ComVisible(true),ClassInterface(ClassInterfaceType.None)]
public class AppAudio:IAgileObject,IActivateAudioInterfaceCompletionHandler, IDisposable {
 [StructLayout(LayoutKind.Sequential)] struct Blob { public long type;public int length;public IntPtr data; }
 [DllImport("Mmdevapi.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
 static extern int ActivateAudioInterfaceAsync(string path,ref Guid iid,ref Blob variant,IActivateAudioInterfaceCompletionHandler callback,out IActivateAudioInterfaceAsyncOperation op);
 [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr h,int cls,[Out] IntPtr[] info,int size,out int used);
 public static int Root(int pid){
  for(int i=0;i<16;i++){
   try{using(var child=Process.GetProcessById(pid)){
    IntPtr[] info=new IntPtr[6];int used;
    if(NtQueryInformationProcess(child.Handle,0,info,6*IntPtr.Size,out used)!=0)break;
    using(var parent=Process.GetProcessById(info[5].ToInt32())){
     string n=parent.ProcessName.ToLowerInvariant();
     if(parent.StartTime>child.StartTime||parent.Id==pid||(!n.Equals(child.ProcessName,StringComparison.OrdinalIgnoreCase)&&n!="ms-teams"&&n!="teams"))break;
     pid=parent.Id;
    }
   }}catch{break;}
  }
  return pid;
 }
 volatile bool quit,activated;
 object client;
 Exception problem;
 Thread thread;
 public volatile int packets;
 public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation op){
  try{int hr;op.GetActivateResult(out hr,out client);Marshal.ThrowExceptionForHR(hr);}
  catch(Exception e){problem=e;}finally{activated=true;}
 }
 public AppAudio(int pid,Action<byte[],int,WaveFormat> push,Action<string> fail){
  thread=new Thread(delegate(){
   try{
    Guid iid=typeof(IAudioClient).GUID;
    IActivateAudioInterfaceAsyncOperation op;
    var b=new Blob{type=65,length=12,data=Marshal.AllocCoTaskMem(12)};
    try{
     Marshal.Copy(new int[]{1,pid,0},0,b.data,3);
     Marshal.ThrowExceptionForHR(ActivateAudioInterfaceAsync(@"VAD\Process_Loopback",ref iid,ref b,this,out op));
     for(int i=0;!activated&&i<500;i++)Thread.Sleep(10);
     GC.KeepAlive(op);
     if(!activated)throw new TimeoutException("Activation audio trop longue.");
     if(problem!=null)throw problem;
    }finally{Marshal.FreeCoTaskMem(b.data);}
    using(var signal=new AutoResetEvent(false))
    using(var audio=new AudioClient((IAudioClient)client)){
     var fmt=new WaveFormat(44100,16,2);
     audio.Initialize(AudioClientShareMode.Shared,(AudioClientStreamFlags)0x60000,200000,0,fmt,Guid.Empty);
     audio.SetEventHandle(signal.SafeWaitHandle.DangerousGetHandle());
     var reader=audio.AudioCaptureClient;
     byte[] buffer=new byte[176400];
     audio.Start();
     while(!quit){
      signal.WaitOne(50);
      while(!quit&&reader.GetNextPacketSize()>0){
       int frames;AudioClientBufferFlags flags;
       var ptr=reader.GetBuffer(out frames,out flags);
       int count=frames*4;
       try{
        if(buffer.Length<count)buffer=new byte[count];
        if(((int)flags&2)!=0)Array.Clear(buffer,0,count);else Marshal.Copy(ptr,buffer,0,count);
       }finally{reader.ReleaseBuffer(frames);}
       push(buffer,count,fmt);packets++;
      }
     }
     audio.Stop();
    }
   }catch(Exception e){if(!quit)fail(e.Message);}
  });thread.IsBackground=true;thread.Start();
 }
 public void Dispose(){quit=true;thread.Join(6500);}
}

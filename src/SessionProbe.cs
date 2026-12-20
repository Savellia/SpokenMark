using System;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

// Short-lived Core Audio snapshots. No event subscriptions for polling, no references
// to sessions or endpoints survive a scan. Capture itself still uses NAudio.
static class SessionProbe {
 static readonly Type enumerator=Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
 [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Devices { void EnumAudioEndpoints(DataFlow flow, DeviceState state, out DeviceList list); }
 [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface DeviceList { void GetCount(out int n); void Item(int i,out Endpoint d); }
 [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Endpoint {
  void Activate(ref Guid iid, uint clsctx, IntPtr args, [MarshalAs(UnmanagedType.IUnknown)] out object manager);
  void OpenPropertyStore(uint flags, out IntPtr unused);
  void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
 }
 [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Sessions {
  void GetAudioSessionControl(IntPtr guid,uint flags,out IntPtr unused);
  void GetSimpleAudioVolume(IntPtr guid,uint flags,out IntPtr unused);
  void GetSessionEnumerator(out SessionList list);
 }
 [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface SessionList { void GetCount(out int count); void GetSession(int i,out IAudioSessionControl control); }
 [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Meter { void GetPeakValue(out float peak); }
 static void Release(object instance){if(instance!=null)Marshal.ReleaseComObject(instance);}
 public static string Find(DataFlow flow,Func<int,bool> match){
  Devices devices=(Devices)Activator.CreateInstance(enumerator);
  DeviceList list=null;
  try{
   devices.EnumAudioEndpoints(flow,DeviceState.Active,out list);
   int n;list.GetCount(out n);
   for(int i=0;i<n;i++){
    Endpoint d=null;object manager=null;SessionList sessions=null;
    try{
     list.Item(i,out d);
     Guid iid=typeof(Sessions).GUID;
     d.Activate(ref iid,23,IntPtr.Zero,out manager);
     ((Sessions)manager).GetSessionEnumerator(out sessions);
     int count;sessions.GetCount(out count);
     for(int k=0;k<count;k++){
      IAudioSessionControl item=null;
      try{
       sessions.GetSession(k,out item);
       AudioSessionState state;uint process;
       if(item.GetState(out state)<0||(int)state!=1)continue;
       if(((IAudioSessionControl2)item).GetProcessId(out process)<0||process==0)continue;
       if(flow==DataFlow.Render){
        float peak;((Meter)item).GetPeakValue(out peak);
        if(peak<=.003f)continue;
       }
       if(!match((int)process))continue;
       string id;d.GetId(out id);return id;
      }catch(COMException){}catch(InvalidCastException){}
      finally{Release(item);}
     }
    }catch(COMException){}finally{Release(sessions);Release(manager);Release(d);}
   }
  }finally{Release(list);Release(devices);}
  return null;
 }
}

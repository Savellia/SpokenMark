$ErrorActionPreference='Stop'
$case="mem-devices-"+[Guid]::NewGuid().ToString("N").Substring(0,8)
$base=New-Item -ItemType Directory -Path "work/audit/$case"
$s=(Get-Content work/SpokenMark.cs -Raw -Encoding UTF8).Replace('Tests.Run();return 0;','Integration.Run();return 0;')
$s+=@'
class Integration{
 public static void Run(){
  string ep=null;
  using(var a=new NAudio.Wave.WasapiOut()){
   a.Init(new NAudio.Wave.SilenceProvider(new WaveFormat(48000,16,2)));
   a.Play();
   int own=Process.GetCurrentProcess().Id;
   for(int i=0;i<30&&ep==null;i++){
    System.Threading.Thread.Sleep(120);
    ep=SessionProbe.Find(DataFlow.Render,delegate(int id){return id==own;});
   }
   if(ep==null)throw new Exception("Test playback endpoint not found");
   using(var e=new MMDeviceEnumerator())using(var d=e.GetDevice(ep)){
    if(d==null||d.ID!=ep)throw new Exception("id");
   }
   a.Stop();
  }
  SessionProbe.Find(DataFlow.Capture,delegate(int id){return false;});
  File.WriteAllText("test.txt","Windows audio session, process ID, endpoint ID, peak query, capture enumeration OK");
 }
}
'@
Set-Content "$base/SpokenMark.cs" $s -Encoding UTF8
$w=(Get-Content work/SessionProbe.cs -Raw -Encoding UTF8).Replace('if(peak<=.003f)','if(peak<0)').Replace('catch(COMException){}','catch(COMException){throw;}').Replace('catch(InvalidCastException){}','catch(InvalidCastException){throw;}')
Set-Content "$base/Probe.cs" $w -Encoding UTF8
(Get-Content work/build.ps1 -Raw).Replace('/target:winexe','/target:winexe /define:TEST').Replace('outputs\SpokenMark.exe',"work\audit\$case\DeviceTest.exe").Replace('work\SpokenMark.cs',"work\audit\$case\SpokenMark.cs").Replace('work\SessionProbe.cs',"work\audit\$case\Probe.cs")|Set-Content "$base/build.ps1"
& "$base/build.ps1"
if($LASTEXITCODE){throw 'build'}
$p=Start-Process -FilePath (Join-Path $base.FullName 'DeviceTest.exe') -WorkingDirectory $base.FullName -WindowStyle Hidden -ArgumentList '--test' -PassThru -Wait
"exit=$($p.ExitCode) dir=$case";Get-ChildItem "$base/*.txt"|Get-Content

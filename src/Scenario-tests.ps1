$ErrorActionPreference='Stop'
$case="quality-"+[Guid]::NewGuid().ToString("N").Substring(0,8)
$base=New-Item -ItemType Directory -Path "work/audit/$case"
$f=Join-Path $base.FullName 'audio/Teams_Test'
New-Item -ItemType Directory -Force $f|Out-Null
$w=(Get-Content work/Jobs.cs -Raw).Replace('Local\\SpokenMarkWhisper','Local\\SpokenCheckReadiness').Replace('Path.Combine(UserData.Root,"Audio")','Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"audio")')
Set-Content work/TestJobs.cs $w
$s=(Get-Content work/SpokenMark.cs -Raw).Replace('Tests.Run();return 0;','Integration.Run();return 0;')
$s+=@'
class Integration{
 public static void Run(){
  string d=Path.Combine(Speech.Root,"Teams_Test");
  string flag=Path.Combine(d,"capture.lock");
  File.WriteAllText(Path.Combine(d,"capture.flac.tmp"),"SpokenMark-3:Teams_Test");
  using(var guard=File.Open(flag,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
  using(var c=new Capture(Path.Combine(d,"mix.wav"))){
   var t=c.Add(null);c.Add(null);
   byte[] b=new byte[32000];b[0]=255;b[1]=100;
   t.Push(b,b.Length,new WaveFormat(16000,16,1),16000L,0);
   c.Flush(29*16000);
   if(!Speech.Live(d))throw new Exception("live detection");
   File.WriteAllText(Path.Combine(d,"participants.auto2.srt.0.srt"),"1\r\n00:00:00,000 --> 00:00:03,000\r\nLocal test\r\n");
   Speech.Queue(d);
   for(int i=0;i<80&&!File.Exists(Path.Combine(d,"brouillon.txt"));i++)System.Threading.Thread.Sleep(100);
   if(!File.Exists(Path.Combine(d,"brouillon.txt"))||!File.ReadAllText(Path.Combine(d,"brouillon.txt")).Contains("Local test"))throw new Exception("no preview");
   File.WriteAllText(Path.Combine(d,"pause"),"");
  }
  System.Threading.Thread.Sleep(4300);
  if(File.Exists(Path.Combine(d,"transcript.txt")))throw new Exception("pause");
  File.Delete(Path.Combine(d,"pause"));
  // Simulate an interrupted WAV header and check recovery of finalized PCM.
  using(var fs=File.OpenWrite(Path.Combine(d,"micro.wav"))){fs.Position=42;fs.Write(new byte[4],0,4);}
  Speech.Resume();
  for(int i=0;i<120&&File.Exists(Path.Combine(d,"pending"));i++)System.Threading.Thread.Sleep(100);
  if(!File.Exists(Path.Combine(d,"transcript.txt"))||File.Exists(Path.Combine(d,"pending")))throw new Exception("resume");
  foreach(string n in new[]{"participants","mix","micro"})if(!File.Exists(Path.Combine(d,n+".flac")))throw new Exception("FLAC: "+n);
  using(var r=new NAudio.Wave.MediaFoundationReader(Path.Combine(d,"mix.flac"))){
   var buf=new byte[48000];if(r.Read(buf,0,buf.Length)==0)throw new Exception("Playback");
  }
  File.WriteAllText("test.txt","Live preview, pause, recovery, resume, FLAC integrity and playback decode OK");
 }
}
'@
Set-Content work/Scenario.cs $s
(Get-Content work/build.ps1 -Raw).Replace('/target:winexe','/target:winexe /define:TEST').Replace('outputs\SpokenMark.exe',"work\audit\$case\Scenario.exe").Replace('work\SpokenMark.cs','work\Scenario.cs').Replace('work\Jobs.cs','work\TestJobs.cs')|Set-Content work/scenario.ps1
./work/scenario.ps1
if($LASTEXITCODE){throw 'build'}
New-Item -ItemType Directory -Force "$base/Whisper"|Out-Null
Copy-Item outputs/Whisper/Flac "$base/Whisper/Flac" -Recurse -Force
$p=Start-Process -FilePath (Join-Path $base.FullName 'Scenario.exe') -WorkingDirectory $base.FullName -WindowStyle Hidden -ArgumentList '--test' -PassThru -Wait
"exit=$($p.ExitCode) dir=$case";Get-ChildItem "$base/*.txt"|Get-Content; Get-ChildItem $f|Format-Table Name,Length; Get-Content "$f/etat.txt"

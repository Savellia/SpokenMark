$ErrorActionPreference='Stop'
$case="mem-worker-"+[Guid]::NewGuid().ToString("N").Substring(0,8)
$base=New-Item -ItemType Directory -Path "work/audit/$case"
$f=Join-Path $base.FullName 'audio/Teams_Test'
New-Item -ItemType Directory -Force $f|Out-Null
$w=(Get-Content work/Jobs.cs -Raw -Encoding UTF8).Replace('Local\\SpokenMarkWhisper','Local\\SpokenMarkBudgetTest').Replace('Path.Combine(UserData.Root,"Audio")','Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"audio")')
$w=$w.Replace('if(!GlobalMemoryStatusEx(ref m))return true;', 'if(!GlobalMemoryStatusEx(ref m))throw new Exception("system memory");m.free=File.Exists("low")?250UL<<20:8000UL<<20;m.available=8000UL<<20;')
Set-Content "$base/Jobs.cs" $w -Encoding UTF8
$s=(Get-Content work/SpokenMark.cs -Raw -Encoding UTF8).Replace('Tests.Run();return 0;','Integration.Run();return 0;')
$s+=@'
class LocalEngine:IDisposable {
 public LocalEngine(string v,int j){File.AppendAllText("starts","X");File.WriteAllText("hot","warm");}
 public void Decode(string a,string path){File.WriteAllText(path+".srt","1\r\n00:00:00,000 --> 00:00:01,000\r\nLocal sample\r\n");}
 public void Dispose(){File.Delete("hot");}
}
class Integration{
 static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);File.AppendAllText("results.txt",msg+" OK\r\n");}
 static bool Wait(Func<bool> done,int seconds){
  var sw=Stopwatch.StartNew();
  while(!done()&&sw.Elapsed.TotalSeconds<seconds)System.Threading.Thread.Sleep(125);
  return done();
 }
 public static void Run(){
  string d=Path.Combine(Speech.Root,"Teams_Test");
  string flag=Path.Combine(d,"capture.lock"),state=Path.Combine(d,"etat.txt"),draft=Path.Combine(d,"brouillon.txt");
  File.WriteAllText("low","");
  using(var guard=File.Open(flag,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
  using(var c=new Capture(Path.Combine(d,"mix.wav"))){
   var t=c.Add(null);c.Add(null);
   byte[] b=new byte[32000];b[0]=255;b[1]=100;
   t.Push(b,b.Length,new WaveFormat(16000,16,1),16000L,0);
   c.Flush(30*16000);
   Speech.Queue(d);
   Check(Wait(()=>File.ReadAllText(state).Contains("Mémoire faible"),10)&&!File.Exists("hot"),"low memory holds job");
   File.Delete("low");
   Check(Wait(()=>File.Exists(draft)&&File.ReadAllText(draft).Contains("Local sample"),24),"auto resume");
   DateTime last=File.GetLastWriteTimeUtc(draft);
   var sw=Stopwatch.StartNew();
   Check(Wait(()=>!File.Exists("hot"),45),"released during silence in "+sw.Elapsed.TotalSeconds.ToString("F1")+"s");
   Check(last==File.GetLastWriteTimeUtc(draft),"unchanged draft not rewritten");
   t.Push(b,b.Length,new WaveFormat(16000,16,1),31*16000L,30*16000L);c.Flush(63*16000);
   Check(Wait(()=>Regex.Matches(File.ReadAllText(draft),"Local sample").Count==2,12),"new speech after sleep");
  }
  Check(Wait(()=>!File.Exists(Path.Combine(d,"pending")),12),"finished");
  Check(File.ReadAllText("starts")=="XX"&&!File.Exists("hot"),"only two engine starts and stopped");
  Check(Regex.Matches(File.ReadAllText(Path.Combine(d,"transcript.txt")),"Local sample").Count==2,"no repeats or omissions");
 }
}
'@
Set-Content "$base/SpokenMark.cs" $s -Encoding UTF8
(Get-Content work/build.ps1 -Raw).Replace('/target:winexe','/target:winexe /define:TEST').Replace('outputs\SpokenMark.exe',"work\audit\$case\Budget.exe").Replace('work\SpokenMark.cs',"work\audit\$case\SpokenMark.cs").Replace('work\Jobs.cs',"work\audit\$case\Jobs.cs").Replace('work\Engine.cs','')|Set-Content "$base/build.ps1"
& "$base/build.ps1"
if($LASTEXITCODE){throw 'build'}
$p=Start-Process -FilePath (Join-Path $base.FullName 'Budget.exe') -WorkingDirectory $base.FullName -WindowStyle Hidden -ArgumentList '--test' -PassThru -Wait
"exit=$($p.ExitCode) dir=$case";Get-ChildItem "$base/*.txt"|Get-Content; Get-Content "$f/etat.txt"

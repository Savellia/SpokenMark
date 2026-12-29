param([string]$version="old",[int]$scans=500)
$ErrorActionPreference='Stop'
$case="mem-"+$version+"-"+[Guid]::NewGuid().ToString("N").Substring(0,6)
$base=New-Item -ItemType Directory -Path "work/audit/$case"
foreach($i in 1..2){$p=New-Item -Type Directory -Path "$base/audio/Teams_2026-12-19_10-21-2$i" -Force;Set-Content "$p/transcript.txt" -Value ("00:00:15   Participants   Test de mémoire de transcription.`r`n"*360);Set-Content "$p/etat.txt" -Value "Transcription terminée"}
$s=Get-Content work/SpokenMark.cs -Raw -Encoding UTF8
$s=$s.Replace('Tests.Run();return 0;', 'Application.EnableVisualStyles();Dashboard.Measure();return 0;')
$s=$s.Replace('app=Detect.Scan(!mic.Checked||syncMic.Checked);','Detect.Scan();app="";')
$s=$s.Replace(' public Dashboard(bool background=false){',@'
 static void Log(string step){
  using(var p=Process.GetCurrentProcess()){
   File.AppendAllText("sample.txt",String.Format("{0,-12} cpu_ms={1:F0} private={2:F1} WS={3:F1} handles={4} managed={5:F1} GC={6}/{7}/{8}\r\n",step,p.TotalProcessorTime.TotalMilliseconds,p.PrivateMemorySize64/1048576.0,p.WorkingSet64/1048576.0,p.HandleCount,GC.GetTotalMemory(false)/1048576.0,GC.CollectionCount(0),GC.CollectionCount(1),GC.CollectionCount(2)));
  }
 }
 public static void Measure(){
  using(var f=new Dashboard(true)){
   f.Show();Application.DoEvents();Log("init");
   var sw=Stopwatch.StartNew();
   while(sw.ElapsedMilliseconds<20000){System.Threading.Thread.Sleep(35);Application.DoEvents();}
   Log("20s");f.timer.Stop();
   for(int i=1;i<=REPS;i++){
    f.Poll();f.Poll();
    if(f.detail.Text.Contains("indisponible"))throw new Exception("Échec du détecteur Windows");
    if(i%10==0)Application.DoEvents();
    if(i%100==0||i==1)Log(i.ToString());
   }
   Log("end");f.exiting=true;f.Close();
  }
 }
 public Dashboard(bool background=false){
'@)
$s=$s.Replace('REPS',$scans.ToString())
Set-Content "$base/Dashboard.cs" $s -Encoding UTF8
$w=(Get-Content work/Jobs.cs -Raw -Encoding UTF8).Replace('Local\\SpokenMarkWhisper','Local\\SpokenMemTest').Replace('Path.Combine(UserData.Root,"Audio")','Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"audio")')
Set-Content "$base/Jobs.cs" $w -Encoding UTF8
(Get-Content work/build.ps1 -Raw).Replace('/target:winexe','/target:winexe /define:TEST').Replace('outputs\SpokenMark.exe',"work\audit\$case\Idle.exe").Replace('work\SpokenMark.cs',"work\audit\$case\Dashboard.cs").Replace('work\Jobs.cs',"work\audit\$case\Jobs.cs")|Set-Content "$base/build.ps1"
& "$base/build.ps1"
if($LASTEXITCODE){throw 'build'}
$p=Start-Process -FilePath (Join-Path $base.FullName 'Idle.exe') -WorkingDirectory $base.FullName -WindowStyle Hidden -ArgumentList '--test' -PassThru -Wait
"exit=$($p.ExitCode) dir=$case";Get-ChildItem "$base/*.txt"|Get-Content

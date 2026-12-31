$ErrorActionPreference='Stop'
$case="qa-"+[Guid]::NewGuid().ToString("N").Substring(0,8)
$base=New-Item -ItemType Directory -Path "work/audit/$case"
New-Item -ItemType Directory -Force "$base/Whisper"|Out-Null
Copy-Item work/phrase.wav "$base/sample.wav"
Copy-Item outputs/Whisper/Flac "$base/Whisper/Flac" -Recurse -Force
$s=Get-Content work/SpokenMark.cs -Raw
$s=$s.Replace('AppAudio loop;','AppAudio loop;').Replace('  Tests.Run();','  Tests.Run();')
$s=$s.Replace('Tests.Run();return 0;', 'Application.EnableVisualStyles();Dashboard.Scenario();return 0;')
$s=$s.Replace('  public Dashboard(bool background=false){',' public Dashboard(bool background=false){')
$s=$s.Replace(' public Dashboard(bool background=false){',@'
 static string fake;
 static void Assert(bool ok,string msg){if(!ok)throw new Exception("Test "+msg);File.AppendAllText("results.txt",msg+" OK\r\n");}
 public static void Scenario(){
  CaptureChoice.Save(true,true);
  new StoragePolicy(false).Save(); // Legacy profile with raw WAV checks below.
  using(var f=new Dashboard(true)){
   f.timer.Stop();f.animate.Stop();f.Show();Application.DoEvents();
   Assert(!f.Visible&&f.tray.Visible&&f.auto.Checked&&f.mic.Checked,"tray and defaults");
   Assert(!f.animate.Enabled&&f.library==null,"no hidden animation or library");
   f.OpenReader();Application.DoEvents();Assert(f.tabs.SelectedIndex==1&&f.library!=null,"history");
   f.Close();Assert(!f.IsDisposed&&!f.Visible,"hide on close");
   File.WriteAllText(Path.Combine(Environment.CurrentDirectory,"wav"),"");
   foreach(string app in new string[]{"Teams","Meet"}){
    fake=app;Detect.owner="simulated"; f.Poll();f.Poll();
    Assert(f.rec!=null&&f.source==app&&f.rec.Time.TotalSeconds<1,app+" auto start");
    Assert(!f.animate.Enabled,"no hidden scope");
    f.OpenPanel();f.tabs.SelectedIndex=0;Application.DoEvents();Assert(f.animate.Enabled,"visible scope");
    f.Hide();Application.DoEvents();Assert(!f.animate.Enabled,"stop hidden scope");
    System.Threading.Thread.Sleep(1250);
    fake="";
    for(int j=0;j<8;j++)f.Poll();
    Assert(f.rec!=null,"grace before stop");
    f.Poll();f.Poll();
    Assert(f.rec==null,"auto stop");
    string d=f.sessionPath;
    using(var a=new NAudio.Wave.WaveFileReader(Path.Combine(d,"participants.wav")))
    using(var b=new NAudio.Wave.WaveFileReader(Path.Combine(d,"micro.wav")))
    using(var c=new NAudio.Wave.WaveFileReader(Path.Combine(d,"mix.wav"))){
     Assert(a.Length==b.Length&&b.Length==c.Length&&b.Length>32000,"duration match");
     Assert(a.ReadNextSampleFrame()[0]==0&&b.ReadNextSampleFrame()[0]==0,"no input silence");
    }
    for(int i=0;i<60&&File.Exists(Path.Combine(d,"pending"));i++)System.Threading.Thread.Sleep(200);
    Assert(!File.Exists(Path.Combine(d,"pending"))&&File.ReadAllText(Path.Combine(d,"transcript.txt")).Contains("Aucune parole"),"auto queued and silent transcript");
    f.OpenReader();Application.DoEvents();
    var rt=(RichTextBox)f.library.Controls.Find("TranscriptText",true)[0];
    Assert(rt.Text.Contains("Aucune parole"),"history loaded on demand");
    f.Hide();Application.DoEvents();
   }
   string demo=Path.Combine(Environment.CurrentDirectory,"archive");
   Directory.CreateDirectory(demo);
   File.WriteAllText(Path.Combine(demo,"capture.flac.tmp"),"SpokenMark-3:archive");
   File.Copy(Path.Combine(Environment.CurrentDirectory,"sample.wav"),Path.Combine(demo,"mix.wav"));
   AudioFiles.Archive(demo);
   Assert(!File.Exists(Path.Combine(demo,"mix.wav"))&&File.Exists(Path.Combine(demo,"mix.flac")),"FLAC round trip");
   f.exiting=true;f.Close();
  }
 }
 public Dashboard(bool background=false){
'@)
$s=$s.Replace('rec.ApplicationAudio(Detect.pid);','rec.Add(null);').Replace('rec.Microphone(app==""?null:Detect.input);','rec.Add(null);').Replace('app=Detect.Scan(!mic.Checked||syncMic.Checked);','app=fake;').Replace('tray.ShowBalloonTip','if(false)tray.ShowBalloonTip').Replace('string dir=Path.Combine(UserData.Root,"Audio");','string dir=Speech.Root;')
$s=$s.Replace('Local\\SpokenMarkRecorder','Local\\SpokenMarkQACheck')
Set-Content work/QA.cs $s
$w=(Get-Content work/Jobs.cs -Raw).Replace('Local\\SpokenMarkWhisper','Local\\SpokenMarkQAWorker').Replace('Path.Combine(UserData.Root,"Audio")','Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"audio")')
Set-Content work/QASpeech.cs $w
(Get-Content work/build.ps1 -Raw).Replace('/target:winexe','/target:winexe /define:TEST').Replace('outputs\SpokenMark.exe',"work\audit\$case\QA.exe").Replace('work\SpokenMark.cs','work\QA.cs').Replace('work\Jobs.cs','work\QASpeech.cs')|Set-Content work/qa.ps1
./work/qa.ps1
if($LASTEXITCODE){throw 'build'}
$p=Start-Process -FilePath (Join-Path $base.FullName 'QA.exe') -WorkingDirectory $base.FullName -WindowStyle Hidden -ArgumentList '--test' -PassThru -Wait
"exit=$($p.ExitCode) dir=$case";Get-ChildItem "$base/*.txt"|Get-Content

using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using NAudio.Wave;

static class PolicyTests {
 static void Check(bool success,string label){
  if(!success)throw new Exception("Failed: "+label);
  File.AppendAllText("policy-results.txt",label+" OK\r\n");
 }
 static void Snapshot(Form f,string name){
  using(f){
   f.StartPosition=FormStartPosition.Manual;f.Location=new Point(-5000,-5000);f.Show();Application.DoEvents();
   using(var b=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(b,new Rectangle(Point.Empty,f.Size));b.Save(name+".png",System.Drawing.Imaging.ImageFormat.Png);}
   f.Close();
  }
 }
 static void Play(string p,byte[] audio){
  Stream storage;
  var wave=AudioFiles.Play(p,out storage);
  using(storage)using(wave){
   Check(wave.Length==audio.Length,"Length "+Path.GetExtension(p));
   var buf=new byte[12826];
   foreach(int t in new[]{6530,300,10199,11870,32767,34001,1760,0,34996,35000,250}){
    AudioFiles.SeekMs(wave,t);
    int expected=Math.Min(buf.Length,audio.Length-t*32);
    if(wave.Position!=t*32||wave.Read(buf,0,buf.Length)!=expected||wave.Position!=t*32+expected)
     throw new Exception("Seek length at "+t);
    for(int i=0;i<expected;i++)if(buf[i]!=audio[t*32+i])throw new Exception("Incorrect sample at "+t);
   }
   AudioFiles.SeekMs(wave,0);
   int pos=0,n;
   while((n=wave.Read(buf,0,buf.Length))>0){
    for(int j=0;j<n;j++)if(buf[j]!=audio[pos++])throw new Exception("Continuous playback mismatch");
   }
   Check(pos==audio.Length,"Exact PCM and 11 seeks "+Path.GetExtension(p)+(MeetingVault.Encrypted(p)?" protected":" plain"));
  }
  Check(!Directory.EnumerateFiles(Path.GetDirectoryName(p),".lecture-*").Any(),"No clear playback temp");
 }
 static bool Reject(Action operation){
  try{operation();return false;}catch(InvalidDataException){return true;}catch(System.Security.Cryptography.CryptographicException){return true;}
 }
 static void ReleaseChecks(){
  string url="https://updates.example.org/releases/";
  string pin=new string('A',64);
  var feed=new UpdateChannel(url,pin);
  string msg="SpokenMark.Desktop/x64\n"+url+"\n8.0.0.0\n512\n"+pin;
  Check(feed.Parse(msg).FileName=="SpokenMark-8.0.0.0-x64.msix"&&feed.Parse(msg.Replace("8.0.0.0","0.0.0.1"))==null,"Upgrade only");
  Check(Reject(()=>new UpdateChannel(url.Replace("https","http"),pin))&&Reject(()=>new UpdateChannel(url+"?a=1",pin))&&
        Reject(()=>feed.Parse(msg.Replace("x64","other")))&&Reject(()=>feed.Parse(msg.Replace("512","99999999999")))&&
        Reject(()=>feed.Parse(msg.Replace("example.org","example.com")))&&Reject(()=>feed.Verify(Encoding.UTF8.GetBytes(msg))),"Transport, scope, size and unsigned updates rejected");
  var sample=File.ReadAllBytes("fixture.cms");string samplePin=File.ReadAllText("fixture.sha256");
  Check(Encoding.UTF8.GetString(UpdateChannel.OpenSigned(sample,samplePin).ContentInfo.Content)=="synthetic signed metadata","Signed envelope with pinned test key");
  Check(Reject(()=>UpdateChannel.OpenSigned(sample,pin))&&Reject(()=>new UpdateChannel(url,samplePin).Verify(sample)),"Different signer and untrusted certificate rejected");
  sample[sample.Length-1]^=1;
  Check(Reject(()=>UpdateChannel.OpenSigned(sample,samplePin)),"Altered signature rejected");
  Check(UpdateChannel.Load()==null,"No built-in update endpoint");
  var table="1\n00:00:01,100 --> 00:00:03,000\nMoi   Test simple.\n\n";
  var cue=PlaybackCue.Find("00:00:01.100   Moi   Test simple.",28,table);
  string times=PlaybackCue.Tag(table)+"\n1100 2080 \n";
  Check(cue.WordStart(table,times)==2025&&cue.WordStart(table+" ",times)<0&&cue.WordStart(table,times.Replace("2080","4010"))<0,"Word cue and stale index");
 }
 static void Cues(){
  string row="00:00:06   Moi   Oui.",txt="Note\n\n"+row+"\n\n"+row+"\n";
  string srt="1\r\n00:00:06,001 --> 00:00:06,200\r\nMoi   Oui.\r\n\r\n2\r\n00:00:06,530 --> 00:00:07,111\r\nMoi   Oui.\r\n\r\n";
  int first=txt.IndexOf("Oui"),second=txt.LastIndexOf("Oui");
  Check(PlaybackCue.Find(txt,first+3,srt).Start==6001&&PlaybackCue.Find(txt,second,srt).Start==6530,"Legacy duplicate rows and last character");
  Check(PlaybackCue.Find(txt,1,srt)==null&&PlaybackCue.Find(txt,first+4,srt)==null,"No jumps from headers or blank lines");
  Check(PlaybackCue.Find(txt,first,null).Start==6000&&PlaybackCue.Find(txt,first,srt.Replace("Oui","Non")).Start==6000,"Missing and stale sidecars");
  Check(PlaybackCue.Find("00:00:06.715   Moi   Oui.",18,srt).Start==6715&&PlaybackCue.Find("[00:00:06,745] Moi\nHello",18,null).Start==6745,"Precise draft and wrapped text");
  string words="Moi   Bonjour. Good morning! Merci.";
  txt="00:00:01   "+words;
  srt="1\n00:00:01,730 --> 00:00:14,170\n"+words+"\n\n";
  var samples=new byte[15*32000];
  foreach(int begin in new[]{1760,6530,11870})for(int j=begin*32;j<(begin+1200)*32;j+=2)samples[j+1]=12;
  using(var wave=new RawSourceWaveStream(new MemoryStream(samples),new WaveFormat(16000,16,1))){
   Check(PlaybackCue.Find(txt,txt.IndexOf("Bonjour"),srt).Refine(wave)==1730&&
         PlaybackCue.Find(txt,txt.IndexOf("morning"),srt).Refine(wave)==6470&&
         PlaybackCue.Find(txt,txt.IndexOf("Merci"),srt).Refine(wave)==11810,"Grouped French and English sentences");
   string single="00:00:08   Moi   Merci.";
   var late=PlaybackCue.Find(single,18,"1\n00:00:08,190 --> 00:00:14,150\nMoi   Merci.\n");
   Check(late.Refine(wave)==11870-60,"Quiet gap before a late phrase");
   Array.Clear(samples,6530*32,1200*32);
   Check(PlaybackCue.Find(txt,txt.IndexOf("Merci"),srt).Refine(wave)==1730,"Ambiguous pauses preserve subtitle time");
  }
 }
 public static void Run(){
  Application.EnableVisualStyles();
  Cues();ReleaseChecks();
  Speech.Root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixtures");
  Directory.CreateDirectory(Speech.Root);
  int asked=0;
  CaptureChoice.Ensure(delegate{asked++;return false;});
  CaptureChoice.Ensure(delegate{throw new Exception("Reprompted");});
  Check(asked==1&&!CaptureChoice.Automatic,"First run and remembered manual mode");
  CaptureChoice.Save(true,true);CaptureChoice.Automatic=false;CaptureChoice.Microphone=false;
  CaptureChoice.Ensure(delegate{throw new Exception("Reprompted");});
  Check(CaptureChoice.Automatic&&CaptureChoice.Microphone,"Automatic with microphone survives restart");
  CaptureChoice.Save(false,false);
  CaptureChoice.Ensure(delegate{throw new Exception("Reprompted");});
  Check(!CaptureChoice.Automatic&&!CaptureChoice.Microphone,"Both switches remembered");
  File.Delete(CaptureChoice.FileName);
  CaptureChoice.Ensure(delegate{asked++;return true;});
  Check(asked==2&&CaptureChoice.Automatic&&CaptureChoice.Microphone,"Explicit first-run acceptance");
  var initial=StoragePolicy.Read();
  Check(!initial.Encrypt&&initial.Days==0,"Default keeps all archives");
  using(var about=new AboutWindow()){
   var link=about.Controls.Find("SponsorLink",true).OfType<LinkLabel>().Single();
   Check(link.Text=="Manifst.net"&&link.AccessibleDescription=="https://manifst.net/"&&link.TabStop,"Sponsor link and accessible target");
   Check(about.Text==Lang.T("À propos de SpokenMark","About SpokenMark"),"Localized About title");
   Snapshot(about,"about");
  }
  Snapshot(new LanguageUpdatesWindow(),"language-updates");
  Snapshot(new WelcomeChoice(),"welcome");
  Snapshot(new PrivacyWindow(),"privacy");
  using(var frame=new SpokenForm{ClientSize=new Size(1032,622)}){
   frame.Controls.Add(new Preferences(new ComboBox()));
   Check(frame.Controls.Find("AboutButton",true).Single().Text==Lang.T("À propos","About"),"About button");
   Snapshot(frame,"preferences");
  }
  string dir=Directory.CreateDirectory(Path.Combine(Speech.Root,"Teams_2026-12-18_09-10-11-222")).FullName;
  var policy=initial.Change(true,30);
  string wav=Path.Combine(dir,"mix.wav"),flac=Path.Combine(dir,"mix.flac");
  string text=Path.Combine(dir,"transcript.txt");
  File.WriteAllText(text,"00:00:02   Moi   Cerise de démonstration");
  File.WriteAllText(Path.Combine(dir,"etat.txt"),"Transcription terminée");
  byte[] audio=new byte[35*32000];new Random(73).NextBytes(audio);
  using(var writer=new WaveFileWriter(wav,new WaveFormat(16000,16,1))){
   writer.Write(audio,0,audio.Length);
  }
  Play(wav,audio);
  var future=DateTime.UtcNow.AddDays(40);
  Check(!policy.Due(dir,future),"Older untagged meetings preserved");
  policy.Save();policy=StoragePolicy.Read();policy.InitializeSession(dir);
  Check(!policy.Due(dir,DateTime.UtcNow.AddDays(25))&&policy.Due(dir,future),"Retention only after configured delay");
  Check(!policy.Change(false,0).Due(dir,future)&&!policy.Change(false,0).Change(false,30).Due(dir,future),"Disable cancels prior retention");
  foreach(string n in new[]{"pending","pause","capture.lock","private.pdf","extra.txt"}){
   string path=Path.Combine(dir,n);File.WriteAllText(path,"");Check(!policy.Due(dir,future),"Excluded "+n);File.Delete(path);
  }
  using(var lockFile=File.Open(text,FileMode.Open,FileAccess.Read,FileShare.Read))Check(!policy.Due(dir,future),"Locked meeting preserved");
  File.WriteAllText(Path.Combine(dir,"etat.txt"),"Échec");
  Check(!policy.Due(dir,future),"Failed jobs preserved");
  File.WriteAllText(Path.Combine(dir,"etat.txt"),"Transcription terminée");
  string large=Path.Combine(dir,"micro.wav");
  byte[] bytes=new byte[2200001];new Random(7).NextBytes(bytes);File.WriteAllBytes(large,bytes);
  var wordFile=Path.Combine(dir,"transcript.words");
  File.WriteAllText(wordFile,"fake timestamps");
  MeetingVault.Finish(dir);MeetingVault.Finish(dir);
  Check(MeetingVault.Encrypted(wordFile)&&MeetingVault.ReadText(wordFile)=="fake timestamps","Protected timing index");
  Check(MeetingVault.ReadText(text).Contains("Cerise")&&!File.ReadAllText(text).Contains("Cerise"),"Encrypted transcript, repeated protection");
  using(var f=MeetingVault.Open(large)){
   f.Position=1048572;byte[] b=new byte[26];
   Check(f.Read(b,0,26)==26&&b.SequenceEqual(bytes.Skip(1048572).Take(26)),"Cross-block seek");
  }
  var damaged=File.ReadAllBytes(large);damaged[damaged.Length-5]^=1;File.WriteAllBytes(large,damaged);
  bool rejected=false;
  try{using(var r=MeetingVault.Open(large))r.CopyTo(Stream.Null);}catch(IOException){rejected=true;}
  Check(rejected,"Corruption detected");File.Delete(large);
  Play(wav,audio);
  using(var clear=MeetingVault.Open(wav))using(var dest=File.Create("original.wav"))clear.CopyTo(dest);
  File.Copy("original.wav",wav,true);
  File.WriteAllText(Path.Combine(dir,"capture.flac.tmp"),"SpokenMark-3:"+Path.GetFileName(dir));
  AudioFiles.Archive(dir);Play(flac,audio);MeetingVault.Finish(dir);
  Check(MeetingVault.Encrypted(flac),"FLAC encrypted");
  Play(flac,audio);
  string decoded=AudioFiles.Unpack(flac);
  using(var r=new WaveFileReader(decoded))Check(r.Length==audio.Length,"Retranscription of protected FLAC");
  File.Delete(decoded);
  Speech.Save(text,"00:00:01   Moi   Cerise de démonstration");
  Check(MeetingVault.ReadText(text).Contains("Cerise")&&MeetingVault.Encrypted(text),"Protected replacement");
  initial.Save();
 }
}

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
 static void Play(string p){
  string temp;Stream storage;
  using(var wave=AudioFiles.Play(p,out temp,out storage)){
   Check(wave.TotalTime.TotalMilliseconds>=500,"Readable "+Path.GetExtension(p));
   wave.CurrentTime=TimeSpan.FromSeconds(0.1);var buf=new byte[320];
   Check(wave.Read(buf,0,buf.Length)==buf.Length,"Seek "+Path.GetExtension(p));
  }
  if(storage!=null)storage.Dispose();
  Check(temp==null||!File.Exists(temp),"Playback cleanup");
 }
 public static void Run(){
  Application.EnableVisualStyles();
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
  Snapshot(new WelcomeChoice(),"welcome");
  Snapshot(new PrivacyWindow(),"privacy");
  using(var frame=new SpokenForm{ClientSize=new Size(1032,622)}){
   frame.Controls.Add(new Preferences(new ComboBox()));Snapshot(frame,"preferences");
  }
  string dir=Directory.CreateDirectory(Path.Combine(Speech.Root,"Teams_2026-12-18_09-10-11-222")).FullName;
  var policy=initial.Change(true,30);
  string wav=Path.Combine(dir,"mix.wav"),flac=Path.Combine(dir,"mix.flac");
  string text=Path.Combine(dir,"transcript.txt");
  File.WriteAllText(text,"00:00:02   Moi   Cerise de démonstration");
  File.WriteAllText(Path.Combine(dir,"etat.txt"),"Transcription terminée");
  using(var writer=new WaveFileWriter(wav,new WaveFormat(16000,16,1))){
   byte[] audio=new byte[48000];writer.Write(audio,0,audio.Length);
  }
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
  MeetingVault.Finish(dir);MeetingVault.Finish(dir);
  Check(MeetingVault.ReadText(text).Contains("Cerise")&&!File.ReadAllText(text).Contains("Cerise"),"Encrypted transcript, repeated protection");
  using(var f=MeetingVault.Open(large)){
   f.Position=1048572;byte[] b=new byte[26];
   Check(f.Read(b,0,26)==26&&b.SequenceEqual(bytes.Skip(1048572).Take(26)),"Cross-block seek");
  }
  var damaged=File.ReadAllBytes(large);damaged[damaged.Length-5]^=1;File.WriteAllBytes(large,damaged);
  bool rejected=false;
  try{using(var r=MeetingVault.Open(large))r.CopyTo(Stream.Null);}catch(IOException){rejected=true;}
  Check(rejected,"Corruption detected");File.Delete(large);
  Play(wav);
  using(var clear=MeetingVault.Open(wav))using(var dest=File.Create("original.wav"))clear.CopyTo(dest);
  File.Copy("original.wav",wav,true);
  File.WriteAllText(Path.Combine(dir,"capture.flac.tmp"),"SpokenMark-3:"+Path.GetFileName(dir));
  AudioFiles.Archive(dir);MeetingVault.Finish(dir);
  Check(MeetingVault.Encrypted(flac),"FLAC encrypted");
  Play(flac);
  string decoded=AudioFiles.Unpack(flac);
  using(var r=new WaveFileReader(decoded))Check(r.Length==48000,"Retranscription of protected FLAC");
  File.Delete(decoded);
  Speech.Save(text,"00:00:01   Moi   Cerise de démonstration");
  Check(MeetingVault.ReadText(text).Contains("Cerise")&&MeetingVault.Encrypted(text),"Protected replacement");
  initial.Save();
 }
}

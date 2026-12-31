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
 static void OriginalTabSoak(string url,string key,string title){
  // 75 minutes on a simulated 16 kHz clock, one reading every 100 ms.
  // Each block lies between two readings. Only Open -> Open is eligible.
  var t=new MicTimeline();
  var block=new short[1600];
  int pass=0,stop=0,expired=0;
  bool previous=false;
  for(int n=0;n<=45000;n++){
   long at=(long)n*1600;
   bool hidden=(n/13)%2!=0;
   bool miniature=hidden&&(n/65)%2==0;
   bool candidate=(n/57)%3!=0;
   bool competitor=n%491==35;
   bool race=n%199==42;
   bool absent=n%239==6;
   bool late=n%661==60;
   string mode=candidate?"Turn off microphone":"Turn on microphone";
   bool safe=!MeetingControls.OtherWindow(false,miniature,miniature,title,key)&&
      !MeetingControls.OtherWindow(false,false,competitor,title,key);
   MicState value=MeetingControls.MainControl(safe,key,url,title,mode,
    race?(candidate?"Turn on microphone":"Turn off microphone"):mode,
    absent?"":"Leave call",true,true);
   if(late){value=MicState.Unknown;expired++;}
   t.Observe(value,at,at);
   bool current=candidate&&!competitor&&!race&&!absent&&!late;
   if(n!=0){
    for(int k=0;k<block.Length;k++)block[k]=567;
    t.Filter(block,at-block.Length,block.Length);
    int expected=previous&&current?567:0;
    if(expected>0)pass++;else stop++;
    for(int k=0;k<block.Length;k++)if(block[k]!=expected)
     throw new Exception("Unexpected original-tab PCM at "+n);
   }
   previous=current;
  }
  Check(pass>27000&&stop>14500&&expired>60,"75 simulated minutes, 45000 synthetic PCM blocks including conflicts, mute and expiration");
 }
 static void MeetPollTests(string url,string key,string title){
  // Exercise the real join including a changed name or a disabled
  // microphone on the final read, and a competitor arriving mid-poll.
  for(int bad=0;bad<2048;bad++)foreach(bool open in new[]{true,false}){
   string label=open?"Turn off microphone":"Activer le micro";
   int reads=0,scopes=0,done=0;
   bool intact;
   var result=MeetingControls.PollMeet(key,delegate{
    bool second=System.Threading.Interlocked.Increment(ref reads)==2;
    if(second&&System.Threading.Volatile.Read(ref done)!=3)throw new Exception("Premature mic confirmation");
    string name=(bad&1024)!=0?"Unrecognized":
     second&&(bad&512)!=0?(open?"Turn on microphone":"Désactiver le micro"):label;
    return new MeetingControls.MeetControl(name,(bad&(second?8:4))==0);
   },delegate{
    System.Threading.Interlocked.Increment(ref done);
    return new MeetingControls.MeetControl((bad&64)==0?"Leave call":"Join now",(bad&16)==0);
   },delegate{
    System.Threading.Interlocked.Increment(ref done);
    return new MeetingControls.MeetControl((bad&256)==0?title:title.Replace("bbbb","dddd"),(bad&32)==0);
   },delegate{
    System.Threading.Interlocked.Increment(ref done);
    return (bad&128)==0?url:"about:blank";
   },()=>(bad&(++scopes==1?1:2))==0,out intact);
   var wanted=bad==0?(open?MicState.Open:MicState.Muted):MicState.Unknown;
   if(result!=wanted||((bad&1)!=0&&(reads!=0||done!=0))||
      (bad==0&&(reads!=2||scopes!=2||!intact)))throw new Exception("Pinned Meet poll "+bad);
  }
  Check(true,"4096 joined Meet observations including changes during PiP creation");
  var pip=new MeetingControls.AutoPip();
  pip.Observe(true,true,0);
  pip.Observe(true,true,3,true);
  pip.Observe(true,true,602,true);
  Check(pip.Delay(802)==20&&pip.Delay(803)==80,"Manual PiP on the selected tab accelerates polling only once");
  pip.Observe(true,true,910,false);
  pip.Observe(true,false,1150,false);
  Check(pip.Delay(1710)==20&&pip.Delay(1950)==80,"PiP dismissal and a later tab switch each start a bounded interval");
 }
 static void MeetAudioTests(string tmp){
  // A 389 ms observation is still within the pre-existing deadline.
  // Samples awaiting confirmation must never survive a mute or a loss
  // of evidence. Exercise the real mic stem and mix, not just Ready().
  foreach(var outcome in new[]{MicState.Open,MicState.Muted,MicState.Unknown}){
   string dir=Directory.CreateDirectory(Path.Combine(tmp,"pip-"+outcome)).FullName;
   using(var c=new Capture(Path.Combine(dir,"mix.wav"))){
    c.Add(null);c.Add(null);c.FollowMeeting("",0);
    c.TestState(MicState.Open,95*16,100*16);
    var packet=new byte[320];
    for(int k=0;k<160;k++)packet[2*k]=(byte)(45+k%80);
    for(int ms=110;ms<=150;ms+=10)c.TestPacket(packet,ms*16);
    c.TestState(MicState.Open,150*16,155*16);
    for(int ms=160;ms<=580;ms+=10)c.TestPacket(packet,ms*16);
    c.TestState(outcome,200*16,589*16);
    c.TestPacket(packet,590*16);
    c.TestState(MicState.Open,590*16,598*16);
    for(int ms=600;ms<=620;ms+=10)c.TestPacket(packet,ms*16);
    c.TestState(MicState.Open,620*16,630*16);
    c.Flush(16000);
   }
   foreach(string stem in new[]{"micro.wav","mix.wav"})
   using(var wave=new WaveFileReader(Path.Combine(dir,stem))){
    var bytes=new byte[32000];
    if(wave.Read(bytes,0,bytes.Length)!=bytes.Length)throw new Exception("PiP playback truncated");
    for(int i=0;i<16000;i++){
     bool accept=i>=100*16&&i<620*16&&(outcome==MicState.Open||i<150*16||i>=598*16);
     if(BitConverter.ToInt16(bytes,i*2)!=(accept?45+i%80:0))
      throw new Exception("PiP "+outcome+" "+stem+" at "+i);
    }
   }
  }
  Check(true,"389 ms Meet read preserves confirmed samples and drops doubtful audio in both tracks");
 }
 static void MuteTests(){
  foreach(string app in new[]{"Teams","Meet"}){
   foreach(string s in new[]{"Turn off microphone (Ctrl + d)","Mute mic (Ctrl+Shift+M)","Désactiver le micro (Ctrl + Maj + M)","Couper le micro"})
    if(MeetingControls.ReadAction(app,s,"")!=MicState.Open)throw new Exception("Open action: "+s);
   foreach(string s in new[]{"Turn on microphone (Ctrl+D)","Unmute mic","Activer le micro","Réactiver le microphone (Ctrl+Maj+M)"})
    if(MeetingControls.ReadAction(app,s,"")!=MicState.Muted)throw new Exception("Mute action: "+s);
   foreach(string s in new[]{"Mute Alex","Mute all","Microphone","Audio settings","Turn off camera","Unmute participant","Mute",""})
    if(MeetingControls.ReadAction(app,s,"")!=MicState.Unknown)throw new Exception("Untrusted action: "+s);
   Check(true,app+" English and French mic labels, unrelated and ambiguous actions");
   var bar=new MeetingControls.Buttons(app);
   bar.Add("Turn off microphone","",true);
   Check(bar.Result==MicState.Unknown,app+" prejoin is not a call");
   bar.Add("Leave call","",true);
   Check(bar.Result==MicState.Open,app+" microphone and exit in the same window");
   bar.Add("Turn on microphone","",true);
   Check(bar.Result==MicState.Unknown,app+" duplicate controls fail closed");
   var disabled=new MeetingControls.Buttons(app);
   disabled.Add("Raccrocher","",true);disabled.Add("Désactiver le micro","",false);
   Check(disabled.Result==MicState.Unknown,app+" disabled control");
  }
  Check(MeetingControls.ReadAction("Teams","Mute (Ctrl+Shift+M)","")==MicState.Open&&
        MeetingControls.ReadAction("Teams","Mute","microphone-button")==MicState.Open,"Teams toolbar shortcuts and ids");
  Check(MeetingControls.Origin("Meet","https://meet.google.com/")&&MeetingControls.Origin("Teams","https://teams.microsoft.com/v2/")&&
   MeetingControls.Origin("Teams","https://teams.cloud.microsoft/")&&MeetingControls.Origin("Teams","https://teams.live.com/")&&
   !MeetingControls.Origin("Meet","https://meet.google.com.example.org/")&&!MeetingControls.Origin("Meet","http://meet.google.com/")&&
   !MeetingControls.Origin("Teams","https://meet.google.com/")&&!MeetingControls.Origin("Meet",null),"Verified meeting origins only");
  string exampleCall="https://meet.google.com/"+new string('a',3)+"-"+new string('b',4)+"-"+new string('c',3);
  string meetKey=MeetingControls.PageKey("Meet",exampleCall+"?source=fixture");
  string chromeTitle="Meet – "+meetKey.Substring(meetKey.IndexOf('/')+1);
  string otherTitle=chromeTitle.Replace("bbbb","dddd");
  Check(!MeetingControls.OtherWindow(false,true,true,chromeTitle,meetKey)&&
        !MeetingControls.OtherWindow(true,false,false,"Another tab",meetKey)&&
        !MeetingControls.OtherWindow(true,false,true,chromeTitle,meetKey),"Same room miniature and ordinary tab changes are neutral");
  Check(MeetingControls.OtherWindow(false,true,true,otherTitle,meetKey)&&
        MeetingControls.OtherWindow(false,false,true,chromeTitle,meetKey)&&
        MeetingControls.OtherWindow(true,false,true,otherTitle,meetKey),"Two possible meetings never authorize audio");
  for(int mask=0;mask<256;mask++){
   foreach(bool open in new[]{true,false}){
    string label=open?"Désactiver le micro":"Activer le micro";
    var status=MeetingControls.MainControl((mask&1)==0,meetKey,
      (mask&2)==0?exampleCall:"about:blank",(mask&4)==0?chromeTitle:otherTitle,
      (mask&8)==0?label:"unrecognized",(mask&16)==0?label:(open?"Activer le micro":"Désactiver le micro"),
      (mask&32)==0?"Quitter l'appel":"Join now",(mask&64)==0,(mask&128)==0);
    if(status!=(mask==0?(open?MicState.Open:MicState.Muted):MicState.Unknown))
     throw new Exception("Invalid original control state: "+mask);
   }
  }
  Check(true,"Original Chrome document and controls must agree across both reads (512 cases)");
  MeetPollTests(exampleCall,meetKey,chromeTitle);
  OriginalTabSoak(exampleCall,meetKey,chromeTitle);
  Check(MeetingControls.PipEvidence("chrome",true,"about:blank","meet.google.com","Retour à l’onglet",chromeTitle,meetKey,true)&&
        MeetingControls.PipEvidence("chrome",true,"about:blank","meet.google.com","Back to tab",chromeTitle,meetKey,true),
        "French and English Chrome PiP must match an already verified HTTPS meeting");
  foreach(string invalid in new[]{"","meet.google.com.example.org","meet-google.com","http://meet.google.com","meet.google.com:9000"})
   if(MeetingControls.PipEvidence("chrome",true,"about:blank",invalid,"Back to tab",chromeTitle,meetKey,true))throw new Exception("Wrong PiP origin");
  Check(!MeetingControls.PipEvidence("chrome",true,"about:blank","meet.google.com","Back to tab",chromeTitle,meetKey,false)&&
        !MeetingControls.PipEvidence("chrome",true,"about:blank","meet.google.com","Back to tab",chromeTitle+" "+chromeTitle,meetKey,true)&&
        !MeetingControls.PipEvidence("chrome",true,"about:blank","meet.google.com","Back to tab",chromeTitle,meetKey+"x",true)&&
        !MeetingControls.PipEvidence("chrome",true,"about:blank","meet.google.com","Close",chromeTitle,meetKey,true)&&
        !MeetingControls.PipEvidence("chrome",false,"about:blank","meet.google.com","Back to tab",chromeTitle,meetKey,true)&&
        !MeetingControls.PipEvidence("other",true,"about:blank","meet.google.com","Back to tab",chromeTitle,meetKey,true)&&
        !MeetingControls.PipEvidence("chrome",true,exampleCall,"meet.google.com","Back to tab",chromeTitle,meetKey,true)&&
        !MeetingControls.Origin("Meet","about:blank"),"Reject unverified PiP frames, duplicate rooms, mismatched calls and missing browser controls");
  Check(MeetingControls.AcquirePair("Meet",meetKey,meetKey,MicState.Open,MicState.Open)&&
    !MeetingControls.AcquirePair("Meet",meetKey,meetKey,MicState.Muted,MicState.Open)&&
    !MeetingControls.AcquirePair("Meet",meetKey,meetKey+"x",MicState.Open,MicState.Open)&&
    !MeetingControls.AcquirePair("Teams",meetKey,meetKey,MicState.Open,MicState.Open),
    "Initial Meet window and floating toolbar require an exact matching call and state");
  for(int mask=0;mask<8;mask++){
   foreach(MicState a in Enum.GetValues(typeof(MicState)))
   foreach(MicState b in Enum.GetValues(typeof(MicState))){
    bool ok=MeetingControls.AcquireChromePip(meetKey,meetKey,a,b,(mask&1)!=0,(mask&2)!=0,(mask&4)!=0);
    if(ok!=(mask==7&&a!=MicState.Unknown&&a==b))throw new Exception("Chrome PiP reacquisition");
   }
  }
  Check(!MeetingControls.AcquireChromePip(meetKey,meetKey+"x",MicState.Open,MicState.Open,true,true,true)&&
    !MeetingControls.AcquireChromePip("","",MicState.Open,MicState.Open,true,true,true),
    "Chrome PiP restart requires current tab, page, frame and matching state in the same room (74 cases)");
  var autoPip=new MeetingControls.AutoPip();
  autoPip.Observe(false,false,1);autoPip.Observe(true,true,2);
  Check(autoPip.Delay(2)==80,"No extra polling before a verified Chrome tab switch");
  autoPip.Observe(true,false,100);autoPip.Observe(true,false,850);
  Check(autoPip.Delay(100)==20&&autoPip.Delay(899)==20&&autoPip.Delay(900)==80,
    "Wait for native PiP without permanently increasing polling");
  autoPip.Observe(true,true,940);autoPip.Observe(true,false,1000);
  Check(autoPip.Delay(1750)==20&&autoPip.Delay(1800)==80,"Repeated tab switches restart a bounded discovery interval");
  autoPip.Observe(true,true,2000);autoPip.Observe(false,false,2020);
  Check(autoPip.Delay(2020)==80&&MeetingControls.Pair(true,MicState.Open,MicState.Unknown)==MicState.Unknown,
    "Lost anchor or incomplete PiP never inherits the open state");
  Check(MicWatcher.FreshReply("1:99",true)=="?"&&MicWatcher.FreshReply("0:99",true)=="?"&&
        MicWatcher.FreshReply("1:99",false)=="1:99"&&MicWatcher.FreshReply(null,true)==null,
    "Delayed PiP replies cannot reopen the mic or bind a different window");
  var transition=new MicTimeline();
  transition.Observe(MicState.Open,0,10);transition.Observe(MicState.Open,100,150);
  transition.Observe(MicState.Unknown,7350,7350);transition.Observe(MicState.Unknown,15000,15000);
  transition.Observe(MicState.Open,16000,16005);
  Check(!transition.Ready(16005)&&!transition.Confirmed(8000),"No audio through an expired automatic PiP transition");
  transition.Observe(MicState.Open,16200,16210);
  Check(transition.Ready(16210)&&!transition.Confirmed(15990)&&transition.Confirmed(16010),
    "Automatic PiP needs two fresh reads to resume after a delay");
  for(int mask=0;mask<64;mask++){
   bool ok=MeetingControls.MinimizedPair((mask&1)!=0,(mask&2)!=0,(mask&4)!=0,(mask&8)!=0,
    (mask&16)!=0,(mask&32)!=0,meetKey,meetKey);
   if(ok!=(mask==63))throw new Exception("Untrusted minimized controls "+mask);
  }
  Check(!MeetingControls.MinimizedPair(true,true,true,true,true,true,meetKey,meetKey+"x"),
   "Minimized Meet rejects hidden tabs, changed controls, missing context and wrong calls (65 combinations)");
  Check(MeetingControls.SameCall("Meet",meetKey,MeetingControls.PageKey("Meet",exampleCall+"#fixture")),"Same Meet call in a floating window");
  Check(!MeetingControls.SameCall("Meet",meetKey,meetKey.Replace("bbbb","dddd"))&&
        !MeetingControls.SameCall("Meet","meet.google.com","meet.google.com")&&
        MeetingControls.PageKey("Meet","https://meet.google.com.invalid/abc-defg-hij")=="","Reject unrelated and unverified floating windows");
  Check(MeetingControls.Pair(true,MicState.Open,MicState.Muted)==MicState.Unknown&&
        MeetingControls.Pair(true,MicState.Muted,MicState.Open)==MicState.Unknown&&
        MeetingControls.Pair(false,MicState.Unknown,MicState.Open)==MicState.Unknown,"Conflicts and missing links never open the microphone");
  Check(MeetingControls.Pair(true,MicState.Open,MicState.Open)==MicState.Open&&
        MeetingControls.Pair(true,MicState.Unknown,MicState.Muted)==MicState.Muted,"Paired controls with matching or minimized parent");
  var binding=new MeetingControls.Binding();
  var h=new IntPtr(123);
  Check(binding.Resolve(1,h,MicState.Open)==MicState.Open&&binding.Resolve(2,h,MicState.Open)==MicState.Unknown&&
        binding.Resolve(1,new IntPtr(222),MicState.Open)==MicState.Unknown&&binding.Resolve(0,IntPtr.Zero,MicState.Open)==MicState.Unknown&&
        binding.Resolve(1,h,MicState.Muted)==MicState.Muted,"Ambiguous windows, window switch, loss and recovery");
  var calls=new Detect.Calls();
  calls.Add(101,"Meet");calls.Add(202,"Teams");
  Check(Detect.Select(calls.Get(101),false,"")=="Meet"&&Detect.Select(calls.Get(202),false,"")=="Teams"&&
        Detect.Select(calls.Get(303),false,"")=="","No cross-profile title leakage");
  Check(Detect.Select(calls.Get(101),true,"")==""&&Detect.Select(calls.Get(101),true,"Teams")==""&&
        Detect.Select(calls.Get(101),true,"Meet")=="Meet","Playback requires verified matching call controls");
  calls.Add(101,"Teams");
  Check(Detect.Select(calls.Get(101),false,"")==""&&Detect.Select(calls.Get(101),false,"Teams")=="Teams"&&
        Detect.Select(calls.Get(101),true,"Meet")=="Meet","Ambiguous service titles require a live call");
  Check(Detect.Match("ms-teams","")=="Teams"&&Detect.Match("chrome","Google Meet")=="Meet"&&
        Detect.Match("msedge","Call | Microsoft Teams")=="Teams"&&Detect.Match("notepad","Google Meet")=="",
        "Automatic matching in desktop and ordinary web clients");
  var timeline=new MicTimeline();
  Check(!timeline.Ready(0)&&timeline.At(1)==MicState.Unknown,"No mic on startup");
  timeline.Observe(MicState.Open,100,200);
  long earliest;
  Check(!timeline.Ready(201)&&timeline.EligibleFrames(300,120,16000,out earliest)==100&&earliest==200,
   "Discard pre-unmute frames even when an input packet straddles the change");
  timeline.Observe(MicState.Open,400,410);
  Check(timeline.Ready(410)&&!timeline.Ready(13000),"Freshness expires without a reply");
  timeline.Observe(MicState.Open,18000,18001);
  Check(!timeline.Ready(18002),"A stalled provider cannot bridge a gap");
  timeline.Observe(MicState.Open,18100,34000);
  Check(!timeline.Ready(34001),"Reject slow scans");
  timeline.Observe(MicState.Open,35000,35000);timeline.Observe(MicState.Open,35100,35100);timeline.Reset();
  Check(!timeline.Ready(35200),"Device switch requires new observations");
  var cadence=new MeetingControls.MicCadence();
  for(int mask=0;mask<64;mask++){
   bool allowed=MeetingControls.Restoring((mask&1)==0,(mask&2)!=0,(mask&4)==0,(mask&8)==0,(mask&16)==0,(mask&32)==0);
   if(allowed!=(mask==0))throw new Exception("Unsafe Teams restore");
  }
  Check(true,"Only a stable linked floating window can enter the desktop restore check");
  long checkedAt=2000;
  Check(MeetingControls.DesktopSurvey.Renew(ref checkedAt,3100,3322,true,true)&&checkedAt==3100,
   "A 222 ms full scan can only renew identity from its start time");
  Check(MeetingControls.DesktopSurvey.Renew(ref checkedAt,4300,4500,false,true)&&checkedAt==3100&&
   MeetingControls.DesktopSurvey.Renew(ref checkedAt,2800,4700,true,true)&&checkedAt==3100,
   "Ignore completed scans of old Teams windows and previous generations");
  Check(!MeetingControls.DesktopSurvey.Renew(ref checkedAt,4300,4550,true,false)&&checkedAt==3100,
   "A duplicate, missing or replaced Teams control closes the interval");
  Check(!MeetingControls.DesktopSurvey.Renew(ref checkedAt,4300,5600,true,true)&&checkedAt==3100&&
   !MeetingControls.DesktopSurvey.Renew(ref checkedAt,5100,4900,true,true)&&checkedAt==3100,
   "A late or future-dated scan cannot restore expired identity");
  var desktop=new MeetingControls.MicCadence();
  int normal=MeetingControls.MicCadence.DesktopPollMs;
  desktop.Observed(MicState.Muted);
  Check(desktop.ProbeMuted&&MeetingControls.MicCadence.MutedProbeMs<=12,"Teams probes a verified muted control without granting samples");
  desktop.Observed(MicState.Open);
  Check(desktop.Delay(normal)==1,"Teams confirms the first open read on the next clock tick");
  desktop.Observed(MicState.Open);
  Check(desktop.Delay(normal)==normal&&normal<=60,"Desktop polling returns to a bounded steady cadence");
  desktop.Interrupted();desktop.Observed(MicState.Open);
  Check(desktop.Delay(normal)==1,"Reconfirm after a control event even when both sampled names agree");
  desktop.Observed(MicState.Unknown);
  Check(desktop.Delay(normal)==0,"Immediate retry after the Teams toolbar disappears");
  desktop.Observed(MicState.Unknown);
  Check(desktop.Delay(normal)==normal,"No busy loop on a missing Teams toolbar");
  Check(!MeetingControls.MicCadence.Invalidated(true,9,9)&&MeetingControls.MicCadence.Invalidated(true,9,10)&&
   MeetingControls.MicCadence.Invalidated(false,9,9),"Only a desktop layout wake without any control revision requests a direct reread");
  cadence.Observed(MicState.Muted);
  Check(cadence.ProbeMuted&&cadence.Delay(80)==80,"Probe muted button without a full repeated DOM scan");
  cadence.Observed(MicState.Unknown);
  Check(cadence.Delay(80)==0&&!cadence.ProbeMuted,"No sleep on a transition to unknown");
  cadence.Observed(MicState.Unknown);
  Check(cadence.Delay(80)==80,"Bound repeated unknown retries");
  cadence.Observed(MicState.Open);
  Check(cadence.Delay(80)==1&&!cadence.ProbeMuted,"Reconfirm a newly open microphone on the next clock tick");
  var atEdge=new MicTimeline();
  atEdge.Observe(MicState.Open,100*16,105*16);
  atEdge.Observe(MicState.Open,(105+cadence.Delay(80))*16,119*16);
  Check(atEdge.Ready(119*16)&&atEdge.Confirmed(105*16)&&!atEdge.Confirmed(105*16-1),
   "Positive pair starts exactly at first confirmation even when the pipe answers within one millisecond");
  cadence.Observed(MicState.Open);
  Check(cadence.Delay(80)==80,"Resume normal polling after a positive pair");
  foreach(int rate in new[]{8000,16000,22050,44100,48000,96000}){
   var cut=new MicTimeline();
   cut.Observe(MicState.Muted,10,20);cut.Observe(MicState.Unknown,50,60);cut.Observe(MicState.Open,100,150);
   for(int dt=-2;dt<=1700;dt++){
    int total=rate/10;
    int keep=cut.EligibleFrames(150+dt,total,rate,out earliest);
    if(earliest!=150||keep!=Math.Min(total,Math.Max(0,dt)*rate/16000))throw new Exception("Unsafe source frame rounding");
   }
   cut.Observe(MicState.Unknown,1900,1910);
   if(cut.EligibleFrames(2000,rate,rate,out earliest)!=0)throw new Exception("unknown packet");
  }
  Check(true,"Cut a mixed input packet at six sample rates, rounding toward silence");
  // A geometry-only wake must be bracketed by fresh observations.
  // Never extrapolate through a missing button to mask a dropout.
  foreach(var nextState in new[]{MicState.Open,MicState.Muted,MicState.Unknown}){
   var handoff=new MicTimeline();
   handoff.Observe(MicState.Open,0,16);
   handoff.Observe(MicState.Open,960,976);
   handoff.Observe(nextState,1600,1648);
   handoff.Observe(MicState.Open,5920,5952);
   handoff.Observe(MicState.Open,5968,5984);
   var sample=Enumerable.Repeat((short)79,6000).ToArray();
   handoff.Filter(sample,0,sample.Length);
   for(int i=0;i<sample.Length;i++){
    bool expected=i>=16&&i<(nextState==MicState.Open?5968:960)||i>=5952&&i<5968;
    if(sample[i]!=(expected?79:0))throw new Exception("Teams geometry and evidence at "+i);
   }
  }
  Check(true,"Continuous handoff only with fresh evidence, never fill 270 ms of missing or muted audio");
  var tmp=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"mic-tests");
  Directory.CreateDirectory(tmp);
  MeetAudioTests(tmp);
  var edge=Directory.CreateDirectory(Path.Combine(tmp,"edge")).FullName;
  var impulse=new byte[3200];
  for(int j=0;j<1600;j++)impulse[2*j]=(byte)(j<717?91:37);
  using(var c=new Capture(Path.Combine(edge,"mix.wav"))){
   c.Add(null);c.Add(null);c.FollowMeeting("",0);
   c.TestState(MicState.Muted,100,110);
   c.TestState(MicState.Unknown,460,470);
   c.TestState(MicState.Open,699,717);
   c.TestPacket(impulse,1600);
   c.TestState(MicState.Open,1700,1750);
   c.TestState(MicState.Muted,1800,1810);
   c.TestPacket(impulse,3200);
   c.TestState(MicState.Open,3280,3300);
   c.TestPacket(impulse,4800);
   c.TestState(MicState.Unknown,4810,4820);
   c.Flush(16000);
  }
  foreach(string stem in new[]{"mix.wav","micro.wav"}){
   using(var wave=new WaveFileReader(Path.Combine(edge,stem))){
    var pcm=new byte[32000];
    if(wave.Read(pcm,0,pcm.Length)!=pcm.Length)throw new Exception("Incomplete edge output");
    for(int j=0;j<16000;j++)if(BitConverter.ToInt16(pcm,2*j)!=(j>=717&&j<1600?37:0))
     throw new Exception("Unexpected edge at "+j);
   }
  }
  Check(true,"Only the confirmed tail of the first packet reaches both the microphone stem and mix");
  // The first consonant starts at the *first* confirmed sample, not the
  // second poll. Exercise every offset in a 10 ms source packet, including
  // an exact packet boundary, with a different value in the muted prefix.
  var onset=Directory.CreateDirectory(Path.Combine(tmp,"onset")).FullName;
  using(var c=new Capture(Path.Combine(onset,"mix.wav"))){
   c.Add(null);c.Add(null);c.FollowMeeting("",0);
   for(int n=0;n<160;n++){
    int origin=n*480+1600,first=origin+n;
    c.TestState(MicState.Muted,origin-25,origin-21);
    c.TestState(MicState.Open,first-16,first);
    var packet=new byte[320];
    for(int k=0;k<160;k++)packet[2*k]=(byte)(k<n?93:31+(k-n)%32);
    c.TestPacket(packet,origin+160);
    c.TestState(MicState.Open,origin+169,origin+172);
    c.TestState(MicState.Muted,origin+184,origin+187);
   }
   c.Flush(80000);
  }
  foreach(string stem in new[]{"mix.wav","micro.wav"}){
   using(var wave=new WaveFileReader(Path.Combine(onset,stem))){
    var bytes=new byte[160000];
    if(wave.Read(bytes,0,bytes.Length)!=bytes.Length)throw new Exception("Missing onset data");
    for(int i=0;i<80000;i++){
     int n=(i-1600)/480,k=(i-1600)%480;
     int want=i>=1600&&n<160&&k>=n&&k<160?31+(k-n)%32:0;
     if(BitConverter.ToInt16(bytes,i*2)!=want)throw new Exception("First consonant or muted prefix at "+i);
    }
   }
  }
  Check(true,"All 160 onset offsets preserved in mic and mix without a single pre-open sample");
  byte[] local=new byte[3200],remote=new byte[64000];
  for(int n=0;n<remote.Length;n+=2){remote[n]=45;if(n<local.Length)local[n]=72;}
  string mix=Path.Combine(tmp,"mix.wav");
  using(var c=new Capture(mix)){
   c.Add(null).Push(remote,remote.Length,new WaveFormat(16000,16,1),32000,0);
   c.Add(null);c.FollowMeeting("",0);
   for(int i=1;i<=20;i++){
    long t=i*1600;
    if(i==16)c.muted=true;
    if(i==18)c.muted=false;
    c.TestPacket(local,t);
    if(i!=20)c.TestState(i<=1||i==11?MicState.Unknown:i==6||i==7?MicState.Muted:MicState.Open,t,t);
    if(i==14)c.Flush(16000);
   }
   c.Flush(32000);
  }
  using(var a=new WaveFileReader(Path.Combine(tmp,"participants.wav")))
  using(var b=new WaveFileReader(Path.Combine(tmp,"micro.wav")))
  using(var m=new WaveFileReader(mix)){
   Check(a.Length==64000&&b.Length==a.Length&&m.Length==a.Length,"Muted tracks stay aligned to the sample");
   byte[] ra=new byte[64000],rb=new byte[64000],rm=new byte[64000];
   a.Read(ra,0,ra.Length);b.Read(rb,0,rb.Length);m.Read(rm,0,rm.Length);
   for(int j=0;j<32000;j++){
    int i=j/1600+1;
    short y=(short)((i>=3&&i<=5||i==9||i==10||i>=13&&i<=15||i==19)?72:0);
    if(BitConverter.ToInt16(ra,2*j)!=45||BitConverter.ToInt16(rb,2*j)!=y||BitConverter.ToInt16(rm,2*j)!=45+y)
     throw new Exception("Unexpected mic contribution at "+j);
   }
   Check(true,"Every sample checked: open, mute, resume, unknown, manual off and unconfirmed tail");
  }
 }
 static void DeleteTests(){
  string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"trash-test");
  string prior=Speech.Root;
  Speech.Root=Path.Combine(root,"Audio");
  try{
   string id="Teams_2026-12-19_09-09-10-011",dir=Directory.CreateDirectory(Path.Combine(Speech.Root,id)).FullName;
   var outputs=new[]{"transcript.txt","transcript.srt","transcript.words","brouillon.txt","transcript.txt.saving",
    "micro.auto.srt.0.srt","participants.auto2.srt.0.srt","secours."+new string('b',32)+".auto2.srt.864000.writing.srt","etat.txt","attempt"};
   var keep=new[]{"mix.wav","participants.flac","micro.wav","mcp-note-"+new string('a',32)+".json",".mcp-ignore","offset.txt",
    "personal.srt","transcript.txt.backup","participants.auto2.srt.0.wav","transcript."+new string('c',32)};
   File.WriteAllText(Path.Combine(dir,MeetingVault.Marker),"v1");
   foreach(string n in keep)File.WriteAllText(Path.Combine(dir,n),"untouched");
   foreach(string n in outputs){
    if(n.EndsWith(".writing.srt"))File.WriteAllText(Path.Combine(dir,n),"unfinished");
    else Speech.Save(Path.Combine(dir,n),n=="transcript.txt"?"00:00:02.000   Participants   Example only.":"fixture");
   }
   string text=Path.Combine(dir,"transcript.txt");
   Check(MeetingVault.Encrypted(text)&&TranscriptTrash.Available(dir),"Completed protected transcript can be removed");
   string other=Directory.CreateDirectory(Path.Combine(root,id)).FullName;
   File.WriteAllText(Path.Combine(other,"transcript.txt"),"outside");
   Check(!TranscriptTrash.Available(other),"Never remove files outside the library");
   foreach(string flag in new[]{"capture.lock","capture.flac.tmp","pending","pause"}){
    string p=Path.Combine(dir,flag);File.WriteAllText(p,"");
    Check(!TranscriptTrash.Available(dir),"Delete disabled with "+flag);
    File.Delete(p);
   }
   using(var frame=new SpokenForm{ClientSize=new Size(934,507),StartPosition=FormStartPosition.Manual,Location=new Point(-5000,-5000)}){
    var library=new Library(true);frame.Controls.Add(library);frame.Show();Application.DoEvents();library.Reload();
    Check(library.Controls.Find("TranscriptText",true).Single().Text.Contains("Example only."),"Reader shows the encrypted text before removal");
    var delete=library.Controls.Find("DeleteTranscript",true).Single();
    Check(delete.Visible&&delete.Enabled&&delete.Text==Lang.T("Supprimer","Delete"),"Transcript-only delete button in reader");
    using(var picture=new Bitmap(frame.Width,frame.Height)){
     frame.DrawToBitmap(picture,new Rectangle(Point.Empty,frame.Size));picture.Save("delete.png",System.Drawing.Imaging.ImageFormat.Png);
    }
    var revision=TranscriptTrash.Revision(dir);
    string bin=Path.Combine(root,"recycled");
    Func<string,bool> fake=p=>{Directory.Move(p,bin);return true;};
    bool refused=false;
    try{TranscriptTrash.Remove(dir,"stale",fake,key=>true);}catch(IOException){refused=true;}
    Check(refused&&File.Exists(text),"Refuse a transcript changed after confirmation");
    using(File.Open(text,FileMode.Open,FileAccess.Read,FileShare.Read)){
     refused=false;
     try{TranscriptTrash.Remove(dir,revision,fake,key=>true);}catch(IOException){refused=true;}
     Check(refused&&outputs.All(n=>File.Exists(Path.Combine(dir,n))),"Locked file preserves all originals");
    }
    foreach(bool indexOK in new[]{false,true}){
     refused=false;
     try{TranscriptTrash.Remove(dir,revision,p=>false,key=>indexOK);}catch(IOException){refused=true;}
     Check(refused&&outputs.All(n=>File.Exists(Path.Combine(dir,n)))&&MeetingVault.ReadText(text).Contains("Example only.")&&
      !Directory.EnumerateDirectories(root,"Transcript-*").Any(),indexOK?"Recycle failure restores original files":"Index failure restores original files");
    }
    bool dropped=false;
    TranscriptTrash.Remove(dir,revision,fake,key=>dropped=key==id&&!File.Exists(text)&&!File.Exists(Path.Combine(dir,"transcript.srt")));
    library.Reload();
    Check(dropped&&outputs.All(n=>File.Exists(Path.Combine(bin,n))&&!File.Exists(Path.Combine(dir,n))),"Recycle only transcript artifacts and invalidate the matching index");
    Check(keep.All(n=>File.ReadAllText(Path.Combine(dir,n))=="untouched")&&MeetingVault.Protected(dir),"Keep recordings, notes, exclusions, encryption and unrelated files");
    Check(!delete.Visible&&library.Controls.Find("TranscriptText",true).Single().Text==""&&!TranscriptTrash.Available(dir),"Clear removed text and retain audio-only meeting");
    Speech.Save(text,"new transcript");
    library.Reload();Check(delete.Visible&&MeetingVault.ReadText(text)=="new transcript","Fresh transcription can be created after removal");
    frame.Close();
   }
  }finally{Speech.Root=prior;}
 }
 static void Reliability(){
  Check(Dashboard.AnimateCapture(true,FormWindowState.Normal,0,true)&&
   Dashboard.AnimateCapture(true,FormWindowState.Maximized,0,true)&&
   !Dashboard.AnimateCapture(true,FormWindowState.Minimized,0,true)&&
   !Dashboard.AnimateCapture(false,FormWindowState.Normal,0,true)&&
   !Dashboard.AnimateCapture(true,FormWindowState.Normal,1,true)&&
   !Dashboard.AnimateCapture(true,FormWindowState.Normal,0,false),"Animate only the visible recording page after restore");
  var health=new WriteHealth(0);
  for(long i=1000;i<=7200000;i+=1000){
   if(health.Check(i))throw new Exception("False write stall");
   health.Commit(i);
  }
  Check(!health.Check(7207999)&&health.Check(7208000)&&!health.Check(7210000)&&health.Stalled,
    "Two hours of progress followed by one alert after 8 seconds");
  health.Commit(7212000);
  Check(!health.Stalled&&!health.Check(7212001)&&health.Check(7220000),"Recovery rearms the write alert");
  var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"write-tests");Directory.CreateDirectory(path);
  using(var output=new CaptureOutput(Path.Combine(path,"short.wav"))){
   output.Write(new byte[320],320);
   output.Verify(160);
   bool rejected=false;try{output.Verify(161);}catch(IOException){rejected=true;}
   Check(rejected,"A single short PCM track cannot count as a successful flush");
  }
  int alerts=0;long committed;
  using(var capture=new Capture(Path.Combine(path,"mix.wav"))){
   capture.Add(null);capture.Add(null);capture.StartWriting(delegate{System.Threading.Interlocked.Increment(ref alerts);});
   var timer=Stopwatch.StartNew();
   while(capture.Bytes<192000&&timer.ElapsedMilliseconds<6500)System.Threading.Thread.Sleep(60);
   Check(capture.Bytes>=192000&&!capture.Stalled&&alerts==0&&capture.error==null,"Silent PCM keeps growing without dashboard ticks");
   committed=capture.Bytes;
  }
  long size=new FileInfo(Path.Combine(path,"mix.wav")).Length;
  Check(size>committed/3&&new FileInfo(Path.Combine(path,"micro.wav")).Length==size&&
    new FileInfo(Path.Combine(path,"participants.wav")).Length==size,"Writer shutdown preserves all three lengths");
  Check(!Speech.DiskRoom(4294967295L)&&Speech.DiskRoom(4294967296L),"GPU disk boundary");
  Check(Speech.GpuRoom(6144,7168)&&!Speech.GpuRoom(6143,7168)&&!Speech.GpuRoom(6144,7167)&&!Speech.GpuRoom(5120,6144),"GPU startup headroom");
  Check(Speech.SelectDevice("Auto",true,false,true,false,false)=="GPU"&&Speech.SelectDevice("CPU",true,false,true,false,false)=="native","Automatic and CPU selection");
  Check(Speech.SelectDevice("Auto",true,false,false,false,false)=="native"&&Speech.SelectDevice("Auto",true,true,true,false,false)=="native","CPU under memory pressure");
  Check(Speech.SelectDevice("Auto",true,false,true,true,false)=="native"&&Speech.SelectDevice("Auto",true,false,true,true,true)=="Référence","GPU and native failure fallback");
  Check(Speech.SelectDevice("Auto",false,false,true,false,false)=="Référence"&&Speech.SelectDevice("Référence",true,false,true,false,false)=="Référence","Unaccelerated and explicit reference");
  Check(Speech.Plan(16384,2200,3072,false,false,true)==Speech.Budget.Normal&&
    Speech.Plan(16384,1300,6000,false,false,false)==Speech.Budget.Economy,
    "Standard start and lower-memory CPU after a call");
  Check(Speech.Plan(16384,1300,6000,false,false,true)==Speech.Budget.Wait&&
    Speech.Plan(16384,1300,6000,true,true,true)==Speech.Budget.Wait&&
    Speech.Plan(4096,1300,6000,false,false,false)==Speech.Budget.Wait,
    "Never start or keep the economy decoder during capture or on a small PC");
  Check(Speech.Plan(16384,1023,6000,false,false,false)==Speech.Budget.Wait&&
    Speech.Plan(16384,1300,5119,false,false,false)==Speech.Budget.Wait&&
    Speech.Plan(16384,3000,3071,false,false,false)==Speech.Budget.Wait,
    "Reject physical and commit pressure before loading Whisper");
  Check(Speech.Plan(16384,512,768,true,false,true)==Speech.Budget.Normal&&
    Speech.Plan(16384,511,768,true,false,false)==Speech.Budget.Wait&&
    Speech.Plan(16384,1800,767,true,true,false)==Speech.Budget.Wait,
    "Warm engine hysteresis and critical pressure release");
 }
 static void LongNotePaths(){
  string home=Path.GetFullPath(Speech.Root);
  string name="mcp-note-"+Guid.NewGuid().ToString("N")+".json";
  int padding=226-home.Length-name.Length-2;
  if(padding<1)throw new IOException("Use a shorter test workspace.");
  string dir=Directory.CreateDirectory(Path.Combine(home,new string('d',padding))).FullName;
  File.WriteAllText(Path.Combine(dir,MeetingVault.Marker),"v1");
  string path=Path.Combine(dir,name);
  Check(path.Length==226,"Long note fixture");
  MeetingVault.WriteText(path,"Cherry",false);
  Check(MeetingVault.Encrypted(path)&&MeetingVault.ReadText(path)=="Cherry","Long encrypted note");
  MeetingVault.WriteText(path,"Peach",true);
  MeetingVault.Finish(dir);
  Check(MeetingVault.Encrypted(path)&&MeetingVault.ReadText(path)=="Peach","Long note replacement");
  File.WriteAllText(path,"Plum");
  MeetingVault.Finish(dir);
  Check(MeetingVault.Encrypted(path)&&MeetingVault.ReadText(path)=="Plum","Long note protection");
  Check(Directory.GetFiles(dir).Length==2,"No residual staging file");
 }
 public static void Run(){
  Application.EnableVisualStyles();
  Cues();ReleaseChecks();
  Speech.Root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixtures");
  Directory.CreateDirectory(Speech.Root);
  MuteTests();Reliability();DeleteTests();LongNotePaths();
  Check(CaptureChoice.Follow,"Sync defaults on without changing existing consent");
  CaptureChoice.SetFollow(false);Check(!CaptureChoice.Follow,"Explicit independent microphone persists");
  CaptureChoice.SetFollow(true);Check(CaptureChoice.Follow,"Reenable sync");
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
  Check(initial.Encrypt&&initial.Days==0,"New profiles protect and keep all archives");
  initial.Change(false,0).Save();
  Check(!StoragePolicy.Read().Encrypt,"Respect existing encryption opt-out");
  initial.Save();
  using(var about=new AboutWindow()){
   var link=about.Controls.Find("SponsorLink",true).OfType<LinkLabel>().Single();
   Check(link.Text=="Manifst.net"&&link.AccessibleDescription=="https://manifst.net/"&&link.TabStop,"Sponsor link and accessible target");
   Check(about.Text==Lang.T("À propos de SpokenMark","About SpokenMark"),"Localized About title");
   Check(about.Controls.Find("ReportProblem",true).Single().TabStop,"Report button accessible without sharing content");
   Snapshot(about,"about");
  }
  Snapshot(new LanguageUpdatesWindow(),"language-updates");
  Snapshot(new WelcomeChoice(),"welcome");
  Snapshot(new PrivacyWindow(),"privacy");
  using(var frame=new SpokenForm{ClientSize=new Size(1032,622)}){
   frame.Controls.Add(new Preferences(new ComboBox(),delegate{}));
   Check(frame.Controls.Find("AdvancedButton",true).Single().Enabled,"Advanced settings entry");
   var pipButton=frame.Controls.Find("MeetPipButton",true).Single();
   Check(pipButton.Enabled&&pipButton.Right<frame.Controls.Find("AdvancedButton",true).Single().Left,
    "Meet native PiP setup has its own entry without opening a browser");
   using(var pipHelp=new MeetPipSettings()){
    Check(pipHelp.Controls.Find("MeetPipPermission",true).Single().Enabled&&
      Uri.UnescapeDataString(MeetPipSettings.MeetPermissions)=="chrome://settings/content/siteDetails?site=https://meet.google.com",
      "Explicit Chrome permission shortcut targets only Meet");
   }
   string site=ChromeMeetSetup.Page;
   Check(ChromeMeetSetup.Trusted(site)&&ChromeMeetSetup.Trusted(Uri.UnescapeDataString(site))&&
     !ChromeMeetSetup.Trusted(site+".invalid")&&!ChromeMeetSetup.Trusted(site+"&other=1")&&
     !ChromeMeetSetup.Trusted("https://meet.google.com")&&!ChromeMeetSetup.Trusted(null),"Only Chrome site settings on exact Meet origin");
   Check(ChromeMeetSetup.Permission("Picture-in-picture automatique","permission")&&
     ChromeMeetSetup.Permission("Automatic picture-in-picture","permission")&&
     !ChromeMeetSetup.Permission("Picture-in-picture automatique","other")&&
     !ChromeMeetSetup.Permission("Micro","permission")&&!ChromeMeetSetup.Permission("Camera","permission")&&
     !ChromeMeetSetup.Permission("Picture-in-picture","permission"),"Only the automatic PiP control in supported languages");
   Check(ChromeMeetSetup.Block("Bloquer")&&ChromeMeetSetup.Block("Block")&&!ChromeMeetSetup.Block("Autoriser")&&
     !ChromeMeetSetup.Block("Block (default)")&&!ChromeMeetSetup.Block(null),"Select only an explicit block");
   Check(ChromeMeetSetup.CanChange("Demander (par défaut)")&&ChromeMeetSetup.CanChange("Allow")&&
     ChromeMeetSetup.CanChange("Ask (default)")&&ChromeMeetSetup.CanChange("Autoriser")&&
     !ChromeMeetSetup.CanChange("Bloquer")&&!ChromeMeetSetup.CanChange("Block")&&
     !ChromeMeetSetup.CanChange(null)&&!ChromeMeetSetup.CanChange("Managed"),"Leave blocked or unknown permissions untouched");
   Check(ChromeMeetSetup.Suggestion(site+", 1 sur 2")&&ChromeMeetSetup.Suggestion(site+", 1 of 3")&&
     !ChromeMeetSetup.Suggestion("Search "+site)&&!ChromeMeetSetup.Suggestion(site+".invalid, 1 sur 2")&&
     !ChromeMeetSetup.Suggestion(site+", 2 sur 2")&&!ChromeMeetSetup.Suggestion(null),"Never select a search result or a different address");
   Snapshot(new MeetPipSettings(),"meet-pip");
   using(var options=new AdvancedSettings(true))
    Check(options.Service==null&&options.Controls.Find("OpenDedicated",true).Single().Enabled,"Chrome stays optional until explicit launch");
   using(var options=new AdvancedSettings(false))
    Check(!options.Controls.Find("OpenDedicated",true).Single().Enabled,"Dedicated Chrome locked during capture");
   Snapshot(new AdvancedSettings(true),"advanced");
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
  File.WriteAllText(Path.Combine(dir,"pause"),"");
  File.WriteAllText(Path.Combine(dir,"pending"),"");
  string orphan=Path.Combine(dir,"participants.auto2.srt.0.writing.srt");
  File.WriteAllText(orphan,"discard");File.WriteAllText(Path.Combine(dir,"other.wav"),"keep");
  Speech.PrepareClosed(dir);Speech.PrepareClosed(dir);
  Check(!File.Exists(orphan)&&File.Exists(Path.Combine(dir,"other.wav"))&&MeetingVault.Encrypted(flac)&&!File.Exists(wav),"Paused recovery protects FLAC and cleans only scratch files");
  bool refusedExport=false;
  string zip=Path.GetFullPath("test-export.zip");
  try{MeetingExport.Save(dir,zip);}catch(IOException){refusedExport=true;}
  Check(refusedExport&&!File.Exists(zip),"No export while pending");
  File.Delete(Path.Combine(dir,"pause"));File.Delete(Path.Combine(dir,"pending"));
  MeetingExport.Save(dir,zip);
  using(var f=File.OpenRead(zip))using(var z=new System.IO.Compression.ZipArchive(f)){
   Check(z.Entries.Count==3&&z.GetEntry("mix.flac")!=null&&z.GetEntry("transcript.words")!=null,"Export allowlist excludes metadata and unrelated files");
   using(var r=new StreamReader(z.GetEntry("transcript.txt").Open()))Check(r.ReadToEnd().Contains("Cerise"),"Export readable outside DPAPI");
  }
  refusedExport=false;try{MeetingExport.Save(dir,zip);}catch(IOException){refusedExport=true;}
  Check(refusedExport&&File.Exists(zip)&&!Directory.GetFiles(Path.GetDirectoryName(zip),"*.partial").Any(),"Existing export never overwritten");
  Play(flac,audio);MeetingVault.Finish(dir);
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

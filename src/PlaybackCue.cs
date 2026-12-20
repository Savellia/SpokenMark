using System;
using System.IO;
using System.Globalization;
using System.Text.RegularExpressions;
using NAudio.Wave;

// Resolve a click in the actual RichTextBox text, whose line endings may be
// different from the file. The sidecar is optional and may belong to a retry.
internal sealed class PlaybackCue {
 static readonly Regex Row=new Regex(@"(?m)^\[?(\d\d:\d\d:\d\d(?:[.,]\d{3})?)\]?[ \t]+");
 static readonly Regex Subtitle=new Regex(@"(?m)^(\d\d:\d\d:\d\d[.,]\d{3})[ \t]+-->[ \t]+(\d\d:\d\d:\d\d[.,]\d{3})[ \t]*\r?\n");
 static readonly Regex Breaks=new Regex(@"[.!?…]+[»”""']?\s+(?=\S)");
 internal int Start,End;
 string track;
 int sentence,count=1,rowIndex=-1,wordIndex=-1;
 internal static string Tag(string subtitles){
  using(var sha=System.Security.Cryptography.SHA256.Create())
   return Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(subtitles)));
 }
 // An index is only valid for the exact subtitle revision. Old and edited
 // transcripts keep the segment-level fallback, including during a retry.
 internal int WordStart(string srt,string table){
  if(rowIndex<0||wordIndex<0||String.IsNullOrEmpty(srt)||String.IsNullOrEmpty(table))return -1;
  using(var r=new StringReader(table)){
   if(r.ReadLine()!=Tag(srt))return -1;
   for(int i=0;i<rowIndex;i++)if(r.ReadLine()==null)return -1;
   string line=r.ReadLine();
   if(line==null)return -1;
   string[] values=line.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
   int pos;
   if(wordIndex>=values.Length||!int.TryParse(values[wordIndex],NumberStyles.None,CultureInfo.InvariantCulture,out pos)||pos<Start||pos>=End)return -1;
   return Math.Max(Start,pos-55);
  }
 }

 static int Ms(string raw){
  TimeSpan time;
  return TimeSpan.TryParseExact(raw.Replace(',','.'),new[]{@"hh\:mm\:ss\.fff",@"hh\:mm\:ss"},CultureInfo.InvariantCulture,out time)
   ?(int)(time.Ticks/TimeSpan.TicksPerMillisecond):-1;
 }
 static string Normalize(string s){return Regex.Replace(s.Trim(),@"\s+"," ");}
 static string Content(string text,Match row){
  int from=row.Index+row.Length;
  var next=row.NextMatch();
  return text.Substring(from,(next.Success?next.Index:text.Length)-from).TrimEnd();
 }
 internal static PlaybackCue Find(string text,int index,string srt){
  if(index<0||index>=text.Length)return null;
  Match selected=null;
  foreach(Match row in Row.Matches(text)){
   if(row.Index>index)break;
   selected=row;
  }
  if(selected==null)return null;
  int start=Ms(selected.Groups[1].Value);
  int from=selected.Index+selected.Length;
  string content=Content(text,selected);
  if(start<0||content.Length==0||index>=from+content.Length)return null;
  var cue=new PlaybackCue{Start=start};
  if(String.IsNullOrEmpty(srt))return cue;
  bool precise=selected.Groups[1].Length>8;
  string key=Normalize(content);
  // Identical utterances may occur more than once in the same whole second.
  int ordinal=0;
  foreach(Match row in Row.Matches(text)){
   if(row.Index>=selected.Index)break;
   if(row.Groups[1].Value==selected.Groups[1].Value&&Normalize(Content(text,row))==key)ordinal++;
  }
  int number=-1;
  foreach(Match sub in Subtitle.Matches(srt)){
   number++;
   int a=Ms(sub.Groups[1].Value),b=Ms(sub.Groups[2].Value);
   if(a<0||b<a||(precise?a!=start:a/1000!=start/1000))continue;
   int body=sub.Index+sub.Length;
   int end=srt.IndexOf("\n\n",body,StringComparison.Ordinal);
   int crlf=srt.IndexOf("\r\n\r\n",body,StringComparison.Ordinal);
   if(end<0||(crlf>=0&&crlf<end))end=crlf;
   if(Normalize(srt.Substring(body,(end<0?srt.Length:end)-body))!=key)continue;
   if(ordinal>0){ordinal--;continue;}
   cue.Start=a;cue.End=b;cue.rowIndex=number;
   int w=-1;
   foreach(Match part in Regex.Matches(content,@"\S+")){
    if(w>=0&&index>=from+part.Index&&index<from+part.Index+part.Length)cue.wordIndex=w;
    w++;
   }
   if(key.StartsWith("Moi ",StringComparison.Ordinal))cue.track="micro";
   if(key.StartsWith("Participants ",StringComparison.Ordinal))cue.track="participants";
   foreach(Match stop in Breaks.Matches(content)){
    cue.count++;
    if(index>=from+stop.Index+stop.Length)cue.sentence++;
   }
   break;
  }
  return cue;
 }
 internal int Resolve(string dir){
  if(track==null||End-Start<350||End-Start>28000)return Start;
  // A legacy rescue track has a separate time origin. Never infer pauses
  // from another speaker or from the mix.
  if(track=="participants"&&File.Exists(Path.Combine(dir,"offset.txt")))return Start;
  foreach(string ext in new[]{".flac",".wav"}){
   string path=Path.Combine(dir,track+ext);
   if(!File.Exists(path))continue;
   try{
    Stream backing;
    var stream=AudioFiles.Play(path,out backing);
    using(backing)using(stream)return Refine(stream);
   }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is InvalidDataException||e is FormatException||e is TypeInitializationException||e is ArgumentException||e is NotSupportedException){return Start;}
  }
  return Start;
 }
 // Only adjust a grouped subtitle if the number of clearly separated voice
 // intervals matches the punctuation. Ambiguous audio keeps the original cue.
 internal int Refine(WaveStream stream){
  var f=stream.WaveFormat;
  if(f.Encoding!=WaveFormatEncoding.Pcm||f.SampleRate!=16000||f.Channels!=1||f.BitsPerSample!=16||
     End-Start<350||End-Start>28000||End*32L>stream.Length)return Start;
  AudioFiles.SeekMs(stream,Start);
  byte[] frame=new byte[640]; // 20 ms of PCM
  int first=-1,last=-1,groups=0,chosen=-1,active=0;
  bool quietLead=true;
  for(int t=Start;t+20<=End;t+=20){
   if(stream.Read(frame,0,frame.Length)!=frame.Length)return Start;
   long power=0;
   for(int i=0;i<frame.Length;i+=2){int sample=BitConverter.ToInt16(frame,i);power+=sample*sample;}
   if(power<320*45*45){
    if(first<0&&power>=320*12*12)quietLead=false;
    continue;
   }
   if(first<0||t-last>=700){
    if(first>=0&&active<6)return Start;
    first=t;active=0;
    if(groups++==sentence)chosen=t;
    if(groups>count)return Start;
   }
   last=t;active++;
  }
  if(groups!=count||active<6||chosen<0)return Start;
  if(sentence==0&&(chosen-Start<250||(chosen-Start>1000&&(!quietLead||chosen-Start>5000))))return Start;
  return Math.Max(Start,chosen-60);
 }
}

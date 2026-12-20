using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using D=System.Collections.Generic.Dictionary<string,object>;

sealed class Problem:Exception {public Problem(string msg):base(msg){}}
static class Json {
 public static string Write(object data){return new JavaScriptSerializer{MaxJsonLength=4194304,RecursionLimit=48}.Serialize(data);}
 public static D Parse(string json,int max=1048576){return new JavaScriptSerializer{MaxJsonLength=max,RecursionLimit=48}.DeserializeObject(json) as D;}
 public static string Str(this D obj,string key,string def=""){return obj!=null&&obj.ContainsKey(key)?obj[key] as string??def:def;}
 public static D Obj(this D obj,string key){return obj!=null&&obj.ContainsKey(key)?obj[key] as D:null;}
 public static int Num(this D obj,string key,int def=0){return obj!=null&&obj.ContainsKey(key)?Convert.ToInt32(obj[key]):def;}
}
sealed class Segment {
 public int start_ms,end_ms,index;
 public string speaker,text;
 public string time {get{return TimeSpan.FromMilliseconds(start_ms).ToString(@"hh\:mm\:ss\.fff");}}
}
sealed class Meeting {
 // A non-null set exists only in the dedicated, reduced stdio child.
 // It is initialized once on the private input pipe, never by an MCP request.
 public static HashSet<string> Shared {get;private set;}
 public static bool Remote {get{return Shared!=null;}}
 public static bool CanShare(Meeting m){
  return m!=null&&m.status=="complete"&&m.ready&&!m.pending&&!m.live&&!m.statusWarning&&!m.excluded&&!m.Blocked();
 }
 public static void Restrict(string config){
  if(Remote||String.IsNullOrEmpty(config)||config.Length>32000)throw new InvalidDataException();
  var policy=Json.Parse(config);
  // Only the local parent writes this first line. Resolve a fresh snapshot in
  // every short-lived child. An empty archive is valid in continuous mode.
  if(policy.Count==1&&policy.ContainsKey("allCompleted")&&Object.Equals(policy["allCompleted"],true)){
   Shared=new HashSet<string>(List().Where(CanShare).Select(m=>m.id),StringComparer.Ordinal);
   return;
  }
  var ids=policy["meetings"] as object[];
  if(ids==null||ids.Length==0||ids.Length>256)throw new InvalidDataException();
  var allowed=new HashSet<string>(StringComparer.Ordinal);
  foreach(var id in ids){
   string key=id as string;
   if(key==null||!idPattern.IsMatch(key)||!allowed.Add(key))throw new InvalidDataException();
  }
  allowed.RemoveWhere(key=>!CanShare(Get(key)));
  if(allowed.Count==0)throw new InvalidDataException();
  Shared=allowed;
 }
#if TEST
 public static readonly string Root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixtures");
#else
 public static readonly string Root=Path.Combine(UserData.Root,"Audio");
#endif
 static readonly Regex idPattern=new Regex(@"\A(Teams|Meet|Manuel|Manual|GoogleMeet)_(\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d)(?:-\d{3})?\z",RegexOptions.CultureInvariant);
 static readonly Regex srt=new Regex(@"^(\d\d:\d\d:\d\d[.,]\d{3})\s+-->\s+(\d\d:\d\d:\d\d[.,]\d{3})");
 static readonly Regex plain=new Regex(@"^\[?(\d\d:\d\d:\d\d(?:[.,]\d{3})?)\]?\s+(.*)$");
 static readonly Regex who=new Regex(@"^(Moi|Participants|Me|Micro|You|Others)\s*(?::|•|\s)\s*(.*)$",RegexOptions.IgnoreCase|RegexOptions.Singleline);
 public string id,dir,app,status,day,phase;
 public bool live,pending,paused,ready,preview,audio,excluded;
 public bool statusWarning,usedFallback;
 public DateTime date;
 public int? percent;
 public static bool Normal(string path){
  try{return (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;}catch{return false;}
 }
 public bool Has(string f){var p=Path.Combine(dir,f);return File.Exists(p)&&Normal(p);}
 public bool Blocked(){
  if(!Normal(Root)||!Normal(dir))return true;
  try{File.GetAttributes(Path.Combine(dir,".mcp-ignore"));return true;}
  catch(FileNotFoundException){return false;}catch{return true;}
 }
 public void Allowed(){if(Blocked())throw new Problem("Réunion introuvable ou exclue.");}
 public static bool Busy(string file){
  if(!File.Exists(file)||!Normal(file))return false;
  try{using(File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read)){}return false;}catch(IOException){return true;}
 }
 public string Read(string f,int max=16777216){
  Allowed();
  if(!Has(f))return "";
  using(var fs=File.Open(Path.Combine(dir,f),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
   if(fs.Length>max)throw new Problem("Fichier local trop volumineux.");
   using(var reader=new StreamReader(fs,Encoding.UTF8,true))return reader.ReadToEnd();
  }
 }
 public string Mix(){
  foreach(string n in new[]{"mix-reconstitue.wav","mix.flac","mix.wav"})if(Has(n))return Path.Combine(dir,n);
  return null;
 }
 public static Meeting Get(string id,bool hidden=false){
  if(Remote&&!Shared.Contains(id))return null;
  var m=idPattern.Match(id);DateTime dt;
  if(!m.Success||!DateTime.TryParseExact(m.Groups[2].Value,"yyyy-MM-dd_HH-mm-ss",CultureInfo.InvariantCulture,DateTimeStyles.None,out dt))return null;
  var a=new Meeting{id=id,dir=Path.Combine(Root,id),date=dt,day=dt.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),app=m.Groups[1].Value};
  if(!Normal(Root)||!Normal(a.dir)||!Directory.Exists(a.dir))return null;
  if(a.app=="Manual")a.app="Manuel";if(a.app=="GoogleMeet")a.app="Meet";
  if(a.Blocked()){a.excluded=true;return hidden?a:null;}
  a.pending=a.Has("pending");a.paused=a.pending&&a.Has("pause");
  a.live=Busy(Path.Combine(a.dir,"capture.lock"))||Busy(Path.Combine(a.dir,"mix.wav"))||Busy(Path.Combine(a.dir,"secours.wav"));
  a.audio=a.Mix()!=null;a.ready=a.Has("transcript.srt")||a.Has("transcript.txt");
  // Retry creates a new attempt marker. The previous draft can still be present on disk.
  a.preview=a.Has("brouillon.txt")&&(!a.Has("attempt")||
    File.GetLastWriteTimeUtc(Path.Combine(a.dir,"brouillon.txt"))>=File.GetLastWriteTimeUtc(Path.Combine(a.dir,"attempt")));
  string state="";
  try{state=a.Read("etat.txt",32768);}
  catch(Exception e){if(!CanSkip(e))throw;a.statusWarning=true;if(a.Blocked())return null;}
  a.status=a.live?"recording":a.paused?"paused":a.pending?(state.StartsWith("Mémoire")?"waiting_memory":state.StartsWith("En attente")?"queued":"processing"):state.StartsWith("Échec")?"failed":a.ready?"complete":"unprocessed";
  if(a.pending){
   var p=Regex.Match(state,@"\b(\d{1,3})\s*%");if(p.Success)a.percent=Math.Min(100,int.Parse(p.Groups[1].Value));
   a.phase=state.Contains("Participants")?"Participants":state.Contains("Moi")?"Moi":state.Contains("FLAC")?"FLAC":a.Has("apres")&&a.live?"après réunion":"";
  }
  if(Remote&&!CanShare(a))return null;
  return a;
 }
 public static Meeting Require(string id){
  var a=Get(id);if(a==null)throw new Problem("Réunion introuvable ou exclue.");return a;
 }
 public static IEnumerable<Meeting> List(bool hidden=false){
  if(!Normal(Root))return new Meeting[0];
  if(Remote)return Shared.Select(key=>Get(key)).Where(x=>x!=null).OrderByDescending(x=>x.date).ThenByDescending(x=>x.id);
  return Directory.EnumerateDirectories(Root).Select(p=>Get(Path.GetFileName(p),hidden)).Where(x=>x!=null).OrderByDescending(x=>x.date).ThenByDescending(x=>x.id);
 }
 public object Info(){
  if(Remote)return new{meeting_id=id,started_local=date.ToString("yyyy-MM-ddTHH:mm:ss",CultureInfo.InvariantCulture),source=app};
  return new {meeting_id=id,started_local=date.ToString("yyyy-MM-ddTHH:mm:ss",CultureInfo.InvariantCulture),source=app,status,recording=live,pending,paused,track=phase,percent,transcript=ready,draft=preview&&(pending||live),playable=audio&&!live,rescue_track=Has("secours.wav"),status_warning=statusWarning};
 }
 public static bool CanSkip(Exception e){return e is Problem||e is IOException||e is UnauthorizedAccessException;}
 static int Ms(string raw){
  TimeSpan ts;
  if(!TimeSpan.TryParseExact(raw.Replace(',','.'),new[]{@"hh\:mm\:ss\.fff",@"hh\:mm\:ss"},CultureInfo.InvariantCulture,out ts))throw new Problem("Horodatage invalide.");
  return (int)ts.TotalMilliseconds;
 }
 static Segment Line(string raw,int start,int end,int i){
  string text=raw.Trim();var m=who.Match(text);
  string source=m.Success?(Regex.IsMatch(m.Groups[1].Value,"^(Participants|Others)$",RegexOptions.IgnoreCase)?"Participants":"Moi"):"Inconnu";
  return new Segment{start_ms=start,end_ms=end,index=i,speaker=source,text=m.Success?m.Groups[2].Value.Trim():text};
 }
 public List<Segment> Lines(bool draft){
  var items=new List<Segment>();
  if(draft&&!preview)return items;
  if(!draft&&Has("transcript.srt")){
   try{
   using(var r=new StringReader(Read("transcript.srt"))){
    string l;
    while((l=r.ReadLine())!=null){
     if(String.IsNullOrWhiteSpace(l)||Regex.IsMatch(l,@"^\s*\d+\s*$"))continue;
     var m=srt.Match(l);
     if(!m.Success)throw new Problem("Format de sous-titres illisible.");
     int a=Ms(m.Groups[1].Value),b=Ms(m.Groups[2].Value);var sb=new StringBuilder();
     while((l=r.ReadLine())!=null&&!String.IsNullOrWhiteSpace(l))sb.AppendLine(l);
     if(b<a||sb.Length==0)throw new Problem("Passage de sous-titres incomplet.");
     items.Add(Line(sb.ToString(),a,b,items.Count));
    }
   }
   if(items.Count!=0)return items;
   }catch(Exception e){
    if(!CanSkip(e)||!Has("transcript.txt"))throw;
    Allowed();items.Clear();usedFallback=true;
   }
  }
  string body=Read(draft?"brouillon.txt":"transcript.txt");Segment last=null;
  using(var r=new StringReader(body)){
   string l;while((l=r.ReadLine())!=null){
    var m=plain.Match(l);
    if(!m.Success){
     if(last!=null&&!String.IsNullOrWhiteSpace(l))last.text+=" "+l.Trim();
     continue;
    }
    int t=Ms(m.Groups[1].Value);
    if(last!=null)last.end_ms=Math.Max(last.start_ms,t);
    last=Line(m.Groups[2].Value,t,t,items.Count);items.Add(last);
   }
  }
  if(items.Count==0&&!String.IsNullOrWhiteSpace(body)&&!body.Contains("Aucune parole détectée")&&!body.Contains("En attente des premières paroles"))items.Add(Line(body,0,0,0));
  return items;
 }
 public object AddNote(int ms,string value){
  Allowed();
  var note=new {note_id=Guid.NewGuid().ToString("N"),created_utc=DateTime.UtcNow.ToString("o"),position_ms=ms,text=value};
  string path=Path.Combine(dir,"mcp-note-"+note.note_id+".json");
  using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
  using(var w=new StreamWriter(f,new UTF8Encoding(false)))w.Write(Json.Write(note));
  return note;
 }
 public IEnumerable<object> Notes(){
  Allowed();
  foreach(var file in Directory.EnumerateFiles(dir,"mcp-note-*.json").OrderByDescending(File.GetCreationTimeUtc)){
   var n=Path.GetFileName(file);
   if(!Regex.IsMatch(n,@"^mcp-note-[a-f0-9]{32}\.json$")||!Has(n))continue;
   D note;try{note=Json.Parse(Read(n,32768));}catch{continue;}
   if(note==null||note.Str("note_id")!=n.Substring(9,32)||String.IsNullOrWhiteSpace(note.Str("text"))||
      !note.ContainsKey("position_ms")||!(note["position_ms"] is int)||note.Num("position_ms")<0||note.Num("position_ms")>86400000)continue;
   yield return new {note_id=note.Str("note_id"),created_utc=note.Str("created_utc"),position_ms=note.Num("position_ms"),text=note.Str("text")};
  }
 }
}

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;
using D=System.Collections.Generic.Dictionary<string,object>;

static class Semantic {
 static readonly string Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"MCP");
 static readonly string[] Assets={"SpokenMark-Vectors.exe","model_quantized.onnx","vocab.bin"};
 public static bool Installed {get{return Assets.All(n=>File.Exists(Path.Combine(Home,n)));}}
 // Hash the actual encoder, weights and vocabulary while ONNX initializes.
 static string Fingerprint(CancellationToken cancel){
  var result=new StringBuilder();
  using(var sha=new SHA256Cng()){
   foreach(string asset in Assets){
    cancel.ThrowIfCancellationRequested();
    using(var file=new FileStream(Path.Combine(Home,asset),FileMode.Open,FileAccess.Read,FileShare.Read,131072,FileOptions.SequentialScan))
     result.Append(Convert.ToBase64String(sha.ComputeHash(file)));
   }
  }
  return result.ToString();
 }
 public static IList<Hit> Search(string query,List<Hit> rows,Func<Segment,bool> select,IndexStats stats,CancellationToken cancel){
  if(!rows.Any(r=>select(r.segment)))return new List<Hit>();
  if(!Installed)throw new Problem("Dossier MCP incomplet. Vérifie le modèle local.");
  var psi=new ProcessStartInfo(Path.Combine(Home,"SpokenMark-Vectors.exe")){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Home,RedirectStandardInput=true,RedirectStandardOutput=true};
  using(var p=Process.Start(psi))
  using(var sha=SHA256.Create())
  using(cancel.Register(delegate{try{if(!p.HasExited)p.Kill();}catch{}})){
   try{
    try{p.PriorityClass=ProcessPriorityClass.BelowNormal;}catch{}
    string model=Fingerprint(cancel);
    var q=Encode(p,query);
    foreach(var group in rows.GroupBy(r=>r.meeting_id)){
     cancel.ThrowIfCancellationRequested();
     if(!group.Any(r=>select(r.segment)))continue;
     var m=Meeting.Require(group.Key);
     var index=new SegmentIndex(group.Key,model,stats);
     foreach(var row in group){
      cancel.ThrowIfCancellationRequested();
      string key=Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(row.segment.text)));
      var v=index.Vector(key,select(row.segment),()=>Encode(p,row.segment.text));
      if(v==null)continue;
      double score=0;for(int i=0;i<q.Length;i++)score+=q[i]*v[i];
      row.score=Math.Round(score,6);
     }
     m.Allowed();
     if(!Meeting.Remote)index.Finish(cancel);else Meeting.Require(group.Key);
    }
    return rows.Where(r=>r.score.HasValue).OrderByDescending(r=>r.score).ToList();
   }catch(IOException){throw new Problem("Le moteur sémantique local n’a pas répondu. Vérifie ONNX Runtime et le dossier MCP.");}
   finally{try{p.StandardInput.Close();if(!p.WaitForExit(2000))p.Kill();}catch{}}
  }
 }
 static float[] Encode(Process p,string text){
  text=text.Replace('\n',' ').Replace('\r',' ').Replace('\0',' ');
  if(text.Length>4096)text=text.Substring(0,4096);
  var b=Encoding.UTF8.GetBytes(text+"\n");
  var stdin=p.StandardInput.BaseStream;stdin.Write(b,0,b.Length);stdin.Flush();
  var buffer=new byte[SegmentIndex.Dimensions*4];int k=0;
  while(k<buffer.Length){
   int read=p.StandardOutput.BaseStream.Read(buffer,k,buffer.Length-k);
   if(read==0)throw new EndOfStreamException();
   k+=read;
  }
  var values=new float[SegmentIndex.Dimensions];Buffer.BlockCopy(buffer,0,values,0,buffer.Length);return values;
 }

 // The stdio server can stay connected for hours. Keep transcript batches,
 // DPAPI buffers and all vectors in a disposable process, even on cancellation.
 public static D Request(D args,CancellationToken cancel){
  Tools.All.Find(t=>t.name=="search_semantic").Validate(args);
  // Two clients sharing this Windows session should load MiniLM only once
  // at a time and see the previous writer's committed passages.
  using(var gate=new Mutex(false,IndexFiles.SearchLock)){
   try{while(!gate.WaitOne(150))cancel.ThrowIfCancellationRequested();}
   catch(AbandonedMutexException){}
   try{cancel.ThrowIfCancellationRequested();return RunOnce(args,cancel);}
   finally{gate.ReleaseMutex();}
  }
 }
 static D RunOnce(D args,CancellationToken cancel){
  var psi=new ProcessStartInfo(typeof(Semantic).Assembly.Location,"--semantic-once"){
   UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true};
  using(var p=Process.Start(psi)){
   try{
    try{p.PriorityClass=ProcessPriorityClass.BelowNormal;}catch{}
    var data=Encoding.UTF8.GetBytes(Json.Write(args)+"\n");
    p.StandardInput.BaseStream.Write(data,0,data.Length);p.StandardInput.BaseStream.Flush();
    using(cancel.Register(delegate{try{p.StandardInput.Close();}catch{}}))
    using(var reader=new StreamReader(p.StandardOutput.BaseStream,Encoding.UTF8)){
     string reply=reader.ReadLine();
     cancel.ThrowIfCancellationRequested();
     if(String.IsNullOrEmpty(reply))throw new IOException();
     D result=Json.Parse(reply);
     if(result.ContainsKey("error"))throw new Problem(result.Str("error"));
     foreach(var id in ((object[])result["items"]).Cast<D>().Select(r=>r.Str("meeting_id")).Distinct())Meeting.Require(id);
     return result;
    }
   }finally{
    try{p.StandardInput.Close();}catch{}
    if(!p.WaitForExit(3000))p.Kill();
   }
  }
 }
 public static int Once(){
  Tools.Setup(false,false);
  var input=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8);
  var cancel=new CancellationTokenSource();
  using(var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true}){
   try{
    string line=input.ReadLine();
    if(line==null||line.Length>1048576)return 2;
    var args=Json.Parse(line);
    if(args==null)return 2;
    // The parent closes stdin when cancelled or disconnected.
    var watch=new Thread(delegate(){try{input.Read();}catch{}cancel.Cancel();}){IsBackground=true};
    watch.Start();
    var page=Tools.Run("search_semantic",args,cancel.Token);
    string text=Json.Write(page);
    if(text.Length>800000)throw new Problem("Réduis le nombre de résultats avec limit.");
    if(!cancel.IsCancellationRequested)output.WriteLine(text);
    return 0;
   }catch(Problem e){output.WriteLine(Json.Write(new{error=e.Message}));return 0;}
   catch(OperationCanceledException){return 0;}
   catch{return 1;}
  }
 }
}

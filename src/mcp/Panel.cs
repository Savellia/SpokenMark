using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Reflection;
using System.Threading.Tasks;
using System.Globalization;
using NAudio.Wave;
using D=System.Collections.Generic.Dictionary<string,object>;
static class Entry {
 [STAThread] public static int Main(string[] args){
  AppDomain.CurrentDomain.AssemblyResolve+=delegate(object from,ResolveEventArgs e){
   using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(new AssemblyName(e.Name).Name)){
    if(s==null)return null;using(var m=new MemoryStream()){s.CopyTo(m);return Assembly.Load(m.ToArray());}
   }
  };
  try{Run(args);return 0;}catch(Exception ex){
   if(args.Length==2&&args[0]=="--auto-share")return 2;
   if(args.Length==4&&args[0]=="--play")return ex is ArgumentOutOfRangeException?4:3;
   Ui.Alert(null,ex is Problem?ex.Message:"Vérifie les fichiers de l’application et de la réunion.","SpokenMark");return 1;
  }
 }
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 static void Run(string[] args){
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
#if TEST
  if(args.Length==2&&args[0]=="--restore-share-test"){
   int parent;
   if(int.TryParse(args[1],out parent))using(var signal=System.Threading.EventWaitHandle.OpenExisting(@"Local\SpokenMarkRestoreTest-"+parent))signal.Set();
   return;
  }
  if(args.Length==1&&(args[0]=="--share-test"||args[0]=="--share-online-test")){
   using(var signal=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,@"Local\SpokenMarkRestoreTest-"+Process.GetCurrentProcess().Id))
   using(var demo=new RemoteWindow(null,signal)){
    demo.StartPosition=FormStartPosition.Manual;demo.Location=new Point(-4000,-4000);
    demo.Shown+=delegate{demo.RunRemoteTest(args[0]=="--share-online-test");};
    Application.Run(demo);
   }
   return;
  }
#endif
  if(args.Length==2&&(args[0]=="--share"||args[0]=="--auto-share")){
   bool startup=args[0]=="--auto-share";
   int id;if(!int.TryParse(args[1],out id))return;
   using(var signal=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,@"Local\SpokenMarkRestoreShare"))
   using(var guard=new System.Threading.Mutex(false,@"Local\SpokenMarkRemoteWindow")){
    bool acquired;
    try{acquired=guard.WaitOne(startup?3500:0);}catch(System.Threading.AbandonedMutexException){acquired=true;}
    if(!acquired){if(!startup)signal.Set();return;}
    try{
    if(startup&&!SharePrefs.Read().Automatic)return;
    var owner=Process.GetProcessById(id);
    if(owner.ProcessName!="SpokenMark"){owner.Dispose();return;}
    using(var share=new RemoteWindow(owner,signal)){
     if(startup&&!share.ArmBackground())return;
     Application.Run(share);
    }
    }finally{guard.ReleaseMutex();}
   }
   return;
  }
  if((args.Length==3||args.Length==4)&&args[0]=="--play"){
   int ms;if(!int.TryParse(args[2],out ms)||ms<0||ms>86400000)throw new Problem("Position non valide.");
   using(var v=new Player(Meeting.Require(args[1]),ms)){
    if(args.Length==4){
     Guid request;if(!Guid.TryParseExact(args[3],"N",out request))throw new Problem("Requête de lecture non valide.");
     v.Shown+=delegate{
      try{
       Meeting.Require(args[1]).Allowed();
       using(var ack=System.Threading.EventWaitHandle.OpenExisting(@"Local\SpokenMarkPlayback-"+request.ToString("N")))ack.Set();
      }catch{v.BeginInvoke(new Action(v.Close));}
     };
    }
#if TEST
    v.StartPosition=FormStartPosition.Manual;v.Location=new Point(-4000,-4000);
    v.Shown+=delegate{File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"player-ready.txt"),v.ShownPosition.ToString());v.BeginInvoke(new Action(v.Close));};
#endif
    Application.Run(v);
   }
  }else {
   var desk=new Desk();
#if TEST
   if(args.Length==1&&args[0]=="--ui-test"){
    desk.StartPosition=FormStartPosition.Manual;desk.Location=new Point(-4000,-4000);
    desk.Shown+=delegate{desk.RunTest();};
   }
#endif
   Application.Run(desk);
  }
 }
}
class Client:IDisposable {
 Process proc;
 StreamWriter writer;
 StreamReader reader;
 int next;
 public Client(){
  var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"SpokenMark-MCP.exe");
  proc=Process.Start(new ProcessStartInfo(path,"--stdio --allow-notes --allow-open"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true});
  writer=new StreamWriter(proc.StandardInput.BaseStream,new UTF8Encoding(false)){AutoFlush=true};
  reader=new StreamReader(proc.StandardOutput.BaseStream,Encoding.UTF8);
  try{
   Rpc("initialize",new{protocolVersion="2025-11-25",capabilities=new{},clientInfo=new{name="SpokenMark Windows",version="0.2.1"}});
   writer.WriteLine(Json.Write(new{jsonrpc="2.0",method="notifications/initialized"}));
  }catch{Dispose();throw;}
 }
 D Rpc(string method,object p){
  writer.WriteLine(Json.Write(new{jsonrpc="2.0",id=++next,method,@params=p}));
  string raw=reader.ReadLine();if(raw==null)throw new Problem("Le connecteur est arrêté. Rouvre la fenêtre.");
  var reply=Json.Parse(raw,4194304);var r=reply.Obj("result");if(r==null)throw new Problem("Requête refusée par le connecteur.");
  if(r.ContainsKey("isError")&&(bool)r["isError"])throw new Problem(((D)((object[])r["content"])[0]).Str("text"));
  return r;
 }
 public D Call(string tool,object args){return Rpc("tools/call",new{name=tool,arguments=args}).Obj("structuredContent");}
 public void Dispose(){
  try{writer.Close();}catch{}
  try{if(!proc.WaitForExit(3000))proc.Kill();}catch{}
  proc.Dispose();
 }
}
class Window:SpokenForm {
 protected static readonly Color Ink=Ui.Ink,Teal=Ui.Teal,Muted=Ui.Muted,Paper=Ui.Paper;
 public Window(){
  Font=new Font("Segoe UI",10);BackColor=Paper;ForeColor=Ink;AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);
  FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
 }
 protected T Put<T>(T c,int x,int y,int w,int h,string t="") where T:Control{
  c.SetBounds(x,y,w,h);c.Text=t;Controls.Add(c);return c;
 }
 protected Label Title(string t,int x,int y,int w,int h,float size=11){
  return Put(new Label{Font=new Font("Segoe UI",size,FontStyle.Bold),AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft},x,y,w,h,t);
 }
 protected Button Btn(string t,int x,int y,int w,Action action,bool strong=false){
  return Ui.Action(this,t,x,y,w,35,action,strong);
 }
 protected static string When(string id){
  if(id.Length<22)return id;
  int i=id.IndexOf('_');string s=id.Substring(i+1);
  return id.Substring(0,i)+"   "+s.Substring(8,2)+"/"+s.Substring(5,2)+"/"+s.Substring(0,4)+"   "+s.Substring(11,5).Replace('-',':');
 }
 protected static string At(int ms){return TimeSpan.FromMilliseconds(ms).ToString(@"hh\:mm\:ss\.fff");}
}
public static class SpokenSearch {
 public static bool DropIndex(string id){return IndexFiles.Drop(id);}
 public static Form CreateView(){
  var f=new Desk(true);f.TopLevel=false;f.FormBorderStyle=FormBorderStyle.None;f.MinimumSize=Size.Empty;f.Dock=DockStyle.Fill;
  return f;
 }
 public static void Permissions(Form owner){using(var a=new Access())a.ShowDialog(owner);}
}
class Desk:Window {
 Client client;
 TextBox query;
 int mode;
 Button[] choices=new Button[3];
 DataGridView table;
 Label info,section,page;
 Button prev,next,read,context,listen,notes,attach,back;
 string tool,previousTool;
 D criteria,previousCriteria;
 int offset,total,previousOffset;
 const int SizePage=30;
 bool busy;
 public Desk(bool embedded=false){
  Text="SpokenMark   ·   Recherche";AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.Sizable;MaximizeBox=true;
  ClientSize=new Size(1032,622);BackColor=Ui.Paper;DoubleBuffered=true;
  if(!embedded)Ui.Mark(this,28,18,36);
  Ui.Text(this,"Recherche",embedded?26:76,15,350,42,19,true);
  Ui.Text(this,"Dans toutes les transcriptions accessibles",28,56,480,24);
  Ui.Action(this,"Historique",590,27,121,37,()=>{query.Clear();History();},false,Ui.RT);
  Ui.Action(this,"Actualiser",720,27,125,37,()=>{if(tool==null)History();else ShowPage(tool,criteria,offset);},false,Ui.RT);
  Ui.Action(this,"Accès MCP",854,27,150,37,Permissions,false,Ui.RT);
  var bar=Ui.Put(this,new Sheet(),28,96,976,68,Ui.LR);
  query=new TextBox{Font=Ui.Face(11.5f),MaxLength=512,BorderStyle=BorderStyle.FixedSingle};
  Ui.Hint(query,"Un mot, une expression ou une question…");
  Ui.Field(bar,query,16,15,424,37,Ui.LR);
  choices[0]=Ui.Action(bar,"Mots",454,15,76,37,()=>Choose(0),false,Ui.RT);
  choices[1]=Ui.Action(bar,"Expression",535,15,111,37,()=>Choose(1),false,Ui.RT);
  choices[2]=Ui.Action(bar,"Sens FR / EN",651,15,129,37,()=>Choose(2),false,Ui.RT);
  Choose(0);Ui.Action(bar,"Rechercher",798,15,160,37,Search,true,Ui.RT);
  query.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Search();}};
  section=Ui.Text(this,"Réunions",28,176,485,36,12,true);
  back=Ui.Action(this,"Retour aux résultats",539,177,200,34,()=>ShowPage(previousTool,previousCriteria,previousOffset),false,Ui.RT);back.Visible=false;
  page=Ui.Text(this,"",745,177,257,34,10,false,Ui.RT);page.TextAlign=ContentAlignment.MiddleRight;
  table=Ui.Put(this,new DataGridView{AllowUserToAddRows=false,AllowUserToDeleteRows=false,AllowUserToResizeRows=false,AllowUserToResizeColumns=false,
    ReadOnly=true,MultiSelect=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,BorderStyle=BorderStyle.None,
    RowHeadersVisible=false,AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCells,BackgroundColor=Color.White,
    CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,GridColor=Ui.Edge,EnableHeadersVisualStyles=false,ColumnHeadersHeight=34,
    ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None,ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing},28,223,976,266,Ui.All);
  table.AccessibleName="Résultats de la recherche";
  table.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{BackColor=Ink,ForeColor=Color.White,SelectionBackColor=Ink,Font=Ui.Face(9.5f,true),Padding=new Padding(8,0,0,0)};
  table.DefaultCellStyle=new DataGridViewCellStyle{ForeColor=Ink,BackColor=Color.White,SelectionBackColor=Ui.Mint,SelectionForeColor=Ink,WrapMode=DataGridViewTriState.True,Padding=new Padding(8,7,4,7)};
  foreach(var pair in new[]{new{title="Réunion",w=216},new{title="Repère",w=122},new{title="Piste",w=129},new{title="Détail",w=400}}){
   var col=new DataGridViewTextBoxColumn{HeaderText=pair.title,Width=pair.w,SortMode=DataGridViewColumnSortMode.NotSortable};
   table.Columns.Add(col);
  }
  table.Columns[3].AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill;
  table.SelectionChanged+=delegate{Buttons();};
  table.CellDoubleClick+=delegate(object o,DataGridViewCellEventArgs e){if(e.RowIndex>=0){if(tool=="list_meetings")Read();else Context();}};
  table.KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;if(tool=="list_meetings")Read();else Context();}};
  read=Ui.Action(this,"Transcription",28,506,135,37,Read,true,Ui.LB);
  context=Ui.Action(this,"Contexte",172,506,106,37,Context,false,Ui.LB);
  listen=Ui.Action(this,"Lecteur",287,506,96,37,Play,false,Ui.LB);
  notes=Ui.Action(this,"Notes",392,506,81,37,Notes,false,Ui.LB);
  attach=Ui.Action(this,"Annoter",482,506,92,37,Add,false,Ui.LB);
  prev=Ui.Action(this,"Précédent",781,506,111,37,()=>ShowPage(tool,criteria,offset-SizePage),false,Ui.RB);
  next=Ui.Action(this,"Suivant",901,506,103,37,()=>ShowPage(tool,criteria,offset+SizePage),false,Ui.RB);
  info=Ui.Text(this,"Connexion au serveur local…",28,552,964,58,9.5f,false,Ui.LRB);
  Shown+=delegate{History();query.Focus();};
  Disposed+=delegate{Client active;lock(sync){closed=true;active=client;client=null;}if(active!=null)Task.Run(()=>active.Dispose());};
  Buttons();Ui.SizeWindow(this,1032,622,930,510);
 }
 readonly object sync=new object();bool closed;
 D Call(string name,object args){
  Client c;lock(sync){if(closed)throw new ObjectDisposedException("Recherche");c=client;}
  if(c==null){
   c=new Client();lock(sync){if(closed){c.Dispose();throw new ObjectDisposedException("Recherche");}client=c;}
  }
  return c.Call(name,args);
 }
#if TEST
 static async Task WaitFor(Func<bool> done){
  for(int n=0;n<600;n++){if(done())return;await Task.Delay(70);}
  throw new Exception("Délai dépassé");
 }
 public async void RunTest(){
  string path=AppDomain.CurrentDomain.BaseDirectory;
  try{
   await WaitFor(()=>!busy&&table.Rows.Count==3);
   CaptureTest("home");query.Text="budget";Search();
   await WaitFor(()=>!busy&&table.Rows.Count==2);
   CaptureTest("search");query.Text="Qui va envoyer la facture ?";Choose(2);Search();
   await WaitFor(()=>!busy&&table.Rows.Count==6);
   CaptureTest("meaning");
   if(!info.Text.Contains("Index chiffré"))throw new Exception("État index absent");
   if(Row.Num("ms")!=19000)throw new Exception("Semantic rank");
   Context();await WaitFor(()=>!busy&&tool=="get_context");
   if(Row.Num("ms")!=19000)throw new Exception("Context time");
   CaptureTest("context");Read();await WaitFor(()=>!busy&&tool=="get_transcript");
   Notes();await WaitFor(()=>!busy&&tool=="list_notes");
   var m=Meeting.Require("Teams_2026-12-18_09-10-11-222");
   using(var player=new Player(m,6230)){
    player.StartPosition=FormStartPosition.Manual;player.Location=new Point(-4000,-4000);player.Show();
    await Task.Delay(150);
    using(var bitmap=new Bitmap(player.Width,player.Height)){player.DrawToBitmap(bitmap,new Rectangle(0,0,bitmap.Width,bitmap.Height));bitmap.Save(Path.Combine(path,"player.png"));}
    player.Close();
   }
   using(var access=new Access()){
    access.StartPosition=FormStartPosition.Manual;access.Location=new Point(-4000,-4000);access.Show();
    var box=access.Controls.OfType<CheckedListBox>().First();
    int item=Meeting.List(true).ToList().FindIndex(x=>x.id==m.id);
    box.SetItemChecked(item,true);
    access.Controls.OfType<Button>().First(b=>b.Text=="Appliquer").PerformClick();
    if(IndexFiles.Read(m.id,1048576)!=null)throw new Exception("Index exclu non effacé");
   }
   History();await WaitFor(()=>!busy&&table.Rows.Count==2);
   using(var access=new Access()){
    access.StartPosition=FormStartPosition.Manual;access.Location=new Point(-4000,-4000);access.Show();
    access.Controls.OfType<CheckedListBox>().First().SetItemChecked(Meeting.List(true).ToList().FindIndex(x=>x.id==m.id),false);
    access.Controls.OfType<Button>().First(b=>b.Text=="Appliquer").PerformClick();
   }
   History();await WaitFor(()=>!busy&&table.Rows.Count==3);
   File.WriteAllText(Path.Combine(path,"ui-test.txt"),"OK");
  }catch(Exception e){File.WriteAllText(Path.Combine(path,"ui-test.txt"),info.Text+" "+e.ToString());}
  finally{Close();}
 }
 void CaptureTest(string name){using(var bitmap=new Bitmap(Width,Height)){DrawToBitmap(bitmap,new Rectangle(0,0,Width,Height));bitmap.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name+".png"));}}
#endif
 void History(){ShowPage("list_meetings",new D(),0);}
 void Choose(int n){
  mode=n;
  for(int i=0;i<choices.Length;i++){
   choices[i].BackColor=i==n?Ink:Color.White;
   choices[i].ForeColor=i==n?Color.White:Ink;
   choices[i].UseVisualStyleBackColor=false;
  }
 }
 void Search(){
  if(String.IsNullOrWhiteSpace(query.Text)){info.Text="Saisis une recherche ou ouvre l’historique pour parcourir les réunions.";query.Focus();return;}
  D p=new D{{"query",query.Text.Trim()}};
  if(mode<2)p["mode"]=mode==0?"all":"phrase";
  if(busy)return;ShowPage(mode==2?"search_semantic":"search_transcripts",p,0);if(busy&&mode==2)info.Text="Recherche locale par sens en cours… Les nouveaux passages sont indexés automatiquement.";
 }
 D Row {get{return table.SelectedRows.Count>0?table.SelectedRows[0].Tag as D:null;}}
 void Buttons(){
  if(read==null||attach==null)return;
  read.Enabled=listen.Enabled=notes.Enabled=attach.Enabled=!busy&&Row!=null;
  context.Enabled=!busy&&Row!=null&&tool!="list_meetings";
  prev.Visible=next.Visible=total>SizePage;context.Visible=tool!="list_meetings";
  listen.Left=context.Visible?287:172;notes.Left=listen.Right+9;attach.Left=notes.Right+9;
  if(Row!=null&&Row.Num("locked")==1)listen.Enabled=false;
  prev.Enabled=!busy&&offset>0;next.Enabled=!busy&&offset+SizePage<total;
 }
 void Read(){
  var row=Row;if(row==null)return;
  ShowPage(row.Num("draft")==1?"get_live_transcript":"get_transcript",new D{{"meeting_id",row.Str("id")}},0);
 }
 void Context(){
  var row=Row;if(row==null)return;
  var a=new D{{"meeting_id",row.Str("id")},{"draft",row.Num("draft")==1}};
  if(row.ContainsKey("index"))a["index"]=row.Num("index");else a["position_ms"]=row.Num("ms");
  ShowPage("get_context",a,0);
 }
 void Play(){
  var row=Row;if(row!=null)Work(()=>Call("open_recording",new{meeting_id=row.Str("id"),position_ms=row.Num("ms")}),r=>info.Text="Lecteur ouvert en pause.");
 }
 void Notes(){if(Row!=null)ShowPage("list_notes",new D{{"meeting_id",Row.Str("id")}},0);}
 void Add(){
  var row=Row;if(row==null||busy)return;
  string id=row.Str("id");int ms=row.Num("ms");
  using(var popup=new NoteBox(When(id),At(ms))){
   if(popup.ShowDialog(this)!=DialogResult.OK)return;
   string text=popup.Value;
   Work(()=>Call("add_note",new{meeting_id=id,position_ms=ms,text}),r=>info.Text="Note ajoutée à "+At(ms)+". Clique sur Notes pour la consulter.");
  }
 }
 void Permissions(){
  if(busy)return;
  try{using(var popup=new Access()){popup.ShowDialog(this);}History();}
  catch{info.Text="Impossible de modifier les exclusions. Vérifie le dossier des réunions.";}
 }
 async void Work(Func<D> call,Action<D> done){
  if(busy)return;
  busy=true;Buttons();UseWaitCursor=true;info.Text="Traitement sur ce PC…";
  try{D r=await Task.Run(call);if(!IsDisposed&&!closed)done(r);}
  catch(Exception e){if(!IsDisposed)info.Text=e is Problem?e.Message:"Action impossible. Vérifie le connecteur puis actualise.";}
  finally{if(!IsDisposed){UseWaitCursor=false;busy=false;Buttons();}}
 }
 static string State(D m){
  if(m.Num("recording")==1)return "Enregistrement en cours";
  if(m.Num("status_warning")==1)return "État détaillé indisponible";
  switch(m.Str("status")){
   case "complete":return "Transcription terminée";
   case "paused":return "En pause";
   case "waiting_memory":return "En attente de mémoire";
   case "processing":return "En cours   "+m.Str("track")+(m["percent"]==null?"":"   "+m.Num("percent")+" %");
   case "failed":return "Échec de la transcription";
   case "queued":return "En attente";
   default:return "À transcrire";
  }
 }
 void ShowPage(string name,D args,int start){
  if(busy)return;
  var a=new D(args);
  if(name!="get_context"){a["limit"]=SizePage;a["offset"]=Math.Max(0,start);}
  Work(()=>Call(name,a),delegate(D result){
   if(name=="list_meetings"||name.StartsWith("search_"))previousTool=null;
   else if(tool!=null&&tool.StartsWith("search_")){previousTool=tool;previousCriteria=criteria;previousOffset=offset;}
   back.Visible=previousTool!=null;
   tool=name;criteria=args;offset=Math.Max(0,start);table.Rows.Clear();
   var rows=(object[])result["items"];total=result.Num("total",rows.Length);
   bool history=name=="list_meetings",search=name.StartsWith("search_"),draft=result.Num("provisional")==1;
   section.Text=history?"Réunions récentes":search?(name=="search_semantic"?"Passages proches en français ou anglais":"Résultats de recherche"):name=="list_notes"?"Notes de réunion":name=="get_context"?"Contexte du passage":draft?"Brouillon en cours":"Transcription";
   table.Columns[1].Visible=table.Columns[2].Visible=!history;table.Columns[3].HeaderText=history?"État":name=="list_notes"?"Note":"Extrait";
   int focus=-1;
   foreach(D item in rows){
    var s=search?item.Obj("segment"):item;
    string id=history||search?item.Str("meeting_id"):args.Str("meeting_id");
    int ms=s.Num("start_ms",s.Num("position_ms"));
    int pos=table.Rows.Add(When(id),At(ms),s.Str("speaker"),history?State(item):s.Str("text"));
    var tag=new D{{"id",id},{"ms",ms},{"locked",history&&item.Num("playable")==0||draft},{"draft",draft||history&&(item.Num("pending")==1||item.Num("recording")==1)&&item.Num("transcript")==0}};
    if(s.ContainsKey("index"))tag["index"]=s.Num("index");
    table.Rows[pos].Tag=tag;
    if(name=="get_context"&&s.Num("index")==result.Num("focus_index"))focus=pos;
   }
   if(rows.Length>0){table.CurrentCell=table.Rows[Math.Max(0,focus)].Cells[0];table.Rows[Math.Max(0,focus)].Selected=true;}
   page.Text=total==0?"Aucun résultat":(offset+1)+" – "+(offset+rows.Length)+"   sur   "+total;
   info.Text=rows.Length==0?(draft?"En attente des premiers passages. Clique sur Actualiser.":history?"Aucune réunion accessible. Vérifie Accès MCP.":"Aucun résultat pour cette sélection."):
      history?"Double-clique sur une réunion pour lire son texte. Recherche dans les transcriptions terminées.":draft?"Texte provisoire. Clique sur Actualiser pour récupérer les derniers passages.":"Sélectionne un passage pour l’écouter ou l’annoter. Le lecteur s’ouvre en pause.";
   info.Text+=name=="search_semantic"?"\r\nClassement par similarité. Vérifie le contexte des résultats, surtout en fin de liste.":"\r\nTraitement local   •   Les pistes distinguent ton micro des autres participants.";
   int skipped=result.Num("skipped_meetings"),fallback=result.Num("text_fallbacks")+result.Num("text_fallback");
   if(skipped+fallback>0)info.Text="Fichiers illisibles. "+skipped+" réunion(s) ignorée(s), "+fallback+" transcription(s) lue(s) en TXT.\r\nLes temps du TXT sont arrondis à la seconde.";
   var index=result.Obj("index_stats");
   if(index!=null&&total>0){
    string label=index.Num("errors")>0?"Index partiellement indisponible. Recherche effectuée en local.":
     "Index chiffré   •   Passages réutilisés   "+index.Num("reused")+"   •   Nouveaux calculs   "+index.Num("encoded");
    info.Text=(skipped+fallback>0?info.Text.Split('\r')[0]:"Classement par similarité. Vérifie le contexte des résultats.")+"\r\n"+label;
   }
  });
 }
}
class NoteBox:Window {
 TextBox input;
 public string Value{get{return input.Text.Trim();}}
 public NoteBox(string name,string time){
  Text="SpokenMark   •   Nouvelle note";ClientSize=new Size(550,278);
  Ui.Mark(this,20,15,32);
  Title(name+"    /    "+time,64,14,466,35);
  input=Put(new TextBox{Multiline=true,MaxLength=2000,ScrollBars=ScrollBars.Vertical},20,56,510,150);
  Btn("Annuler",280,223,112,()=>Close());
  Btn("Ajouter",404,223,126,()=>{if(Value!="")DialogResult=DialogResult.OK;},true);
 }
}
class Access:Window {
 const string marker="SpokenMark MCP • exclusion locale";
 public Access(){
  Text="SpokenMark   ·   Accès MCP";ClientSize=new Size(640,462);
  Ui.Mark(this,20,14,32);
  Title("Réunions exclues du connecteur",64,12,536,35,13);
  Put(new Label(),21,56,600,50,"Coche les réunions à masquer dans la recherche et les outils MCP. Leur index sera effacé. Elles resteront dans Transcriptions.");
  var box=Put(new CheckedListBox{CheckOnClick=true,IntegralHeight=false,BorderStyle=BorderStyle.FixedSingle},20,116,598,198);
  var meetings=Meeting.List(true).ToList();
  foreach(var m in meetings)box.Items.Add(When(m.id),m.excluded);
  Put(new Label{ForeColor=Muted},21,329,600,62,"Le serveur fonctionne en local. Un client connecté à un modèle distant peut lui transmettre des extraits. Pour les garder sur ce PC, utilise un modèle hors ligne.");
  Btn("Vider l’index",20,405,162,delegate{
   if(!Ui.Confirm(this,"Effacer l’index chiffré ?","L’index de toutes les réunions sera recréé lors des prochaines recherches par sens. Les enregistrements et les textes restent intacts.","Effacer l’index"))return;
   Ui.Alert(this,IndexFiles.Clear()?"Index effacé.":"Effacement incomplet. Vérifie les droits du dossier SemanticIndex.","SpokenMark");
  });
  Btn("Annuler",367,405,115,()=>Close());
  Btn("Appliquer",494,405,124,delegate{
   try{
    bool cleared=true;
    for(int i=0;i<meetings.Count;i++){
     var m=meetings[i];bool check=box.GetItemChecked(i);if(check==m.excluded)continue;
     string path=Path.Combine(m.dir,".mcp-ignore");
     if(!Meeting.Normal(m.dir)||!Meeting.Normal(Meeting.Root))throw new IOException();
     if(check){
      using(var stream=File.Open(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
      using(var writer=new StreamWriter(stream))writer.Write(marker);
      if(!IndexFiles.Drop(m.id))cleared=false;
     }else{
      if(!Meeting.Normal(path)||new FileInfo(path).Length>128||!new[]{marker,"EchoLocal MCP • exclusion locale"}.Contains(File.ReadAllText(path)))throw new IOException();
      File.Delete(path);
     }
    }
    if(!cleared)Ui.Alert(this,"Exclusions appliquées. Nettoyage de l’index incomplet, nouvel essai à la prochaine recherche par sens.","SpokenMark");
    DialogResult=DialogResult.OK;
   }catch{Ui.Alert(this,"Une protection externe ou une erreur empêche la modification. Les exclusions externes sont préservées.","SpokenMark");Close();}
  },true);
 }
}
class Player:Window{
#if TEST
 public int ShownPosition{get{return slider.Value;}}
#endif
 WaveStream src;WasapiOut device;Stream backing;
 TrackBar slider;Label position;Button toggle;Timer tick=new Timer();
 bool dragging;
 public Player(Meeting meeting,int ms){
  meeting.Allowed();string file=meeting.Mix();
  if(meeting.live||file==null)throw new Problem("L’enregistrement doit être terminé.");
  Text="SpokenMark   •   Lecteur";ClientSize=new Size(570,207);
  Ui.Mark(this,22,16,32);
  Title(When(meeting.id),66,14,476,36,13);
  try{
   src=AudioFiles.Play(file,out backing);
   int max=(int)src.TotalTime.TotalMilliseconds;
   if(max<=0)throw new Problem("Enregistrement vide.");
   if(ms>=max)throw new ArgumentOutOfRangeException("ms");
   slider=Put(new TrackBar{Maximum=Math.Max(1,max),LargeChange=10000,SmallChange=1000,TickStyle=TickStyle.None},16,66,536,45);
   slider.Value=Math.Min(max,ms);
   AudioFiles.SeekMs(src,slider.Value);
   position=Title("",22,132,330,38);
   toggle=Btn("Lire",386,135,156,Toggle,true);
   slider.MouseDown+=delegate{dragging=true;};
   slider.MouseUp+=delegate{dragging=false;Seek();};
   slider.Scroll+=delegate{if(!dragging)Seek();else LabelTime(slider.Value);};
   tick.Interval=200;tick.Tick+=delegate{if(!dragging)Display();};Display();
  }catch{Clean();throw;}
 }
 void LabelTime(int ms){position.Text=At(ms)+"   /   "+At(slider.Maximum);}
 void Seek(){
  try{
   // Discard the device's queued audio, including when seeking while paused.
   bool resume=device!=null&&device.PlaybackState==PlaybackState.Playing;
   if(device!=null){device.Stop();device.Dispose();device=null;}
   AudioFiles.SeekMs(src,slider.Value);
   if(resume)Toggle();else Display();
  }catch{tick.Stop();Ui.Alert(this,"Position audio indisponible.","SpokenMark");}
 }
 void Display(){
  slider.Value=Math.Max(0,Math.Min(slider.Maximum,(int)(src.Position*1000/src.WaveFormat.AverageBytesPerSecond)));
  LabelTime(slider.Value);
  bool running=device!=null&&device.PlaybackState==PlaybackState.Playing;
  toggle.Text=running?"Pause":"Lire";tick.Enabled=running;
 }
 void Toggle(){
  try{
   if(device==null){device=new WasapiOut();device.Init(src);}
   if(device.PlaybackState==PlaybackState.Playing)device.Pause();
   else{if(src.CurrentTime>=src.TotalTime)src.Position=0;device.Play();}
   Display();
  }catch{Ui.Alert(this,"Lecture impossible. Vérifie la sortie audio.","SpokenMark");}
 }
 void Clean(){
  tick.Dispose();
  if(device!=null)device.Dispose();if(src!=null)src.Dispose();
  if(backing!=null)backing.Dispose();
 }
 protected override void OnFormClosed(FormClosedEventArgs e){Clean();base.OnFormClosed(e);}
}

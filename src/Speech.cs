using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.Text.RegularExpressions;
using NAudio.Wave;
class Preferences:UserControl {
 static string Flag(string name){return Path.Combine(Path.GetDirectoryName(Speech.Root),name);}
 public static bool Flac{get{return !File.Exists(Flag("wav"));}}
 public static bool Progressive{get{return !File.Exists(Flag("apres"));}}
 static void Set(string name,bool check){if(check)File.WriteAllText(Flag(name),"");else if(File.Exists(Flag(name)))File.Delete(Flag(name));}
 public Preferences(ComboBox output){
  Directory.CreateDirectory(Speech.Root);Dock=DockStyle.Fill;Size=new Size(1032,622);BackColor=Ui.Paper;Font=Ui.Face();ForeColor=Ui.Ink;
  Ui.Text(this,"Réglages",26,15,570,42,19,true);
  Ui.Text(this,"Les modifications sont enregistrées sur ce PC.",28,56,660,23);
  var left=Ui.Put(this,new Sheet(),28,97,414,264);
  Ui.Text(left,"Capture et stockage",20,13,370,32,13,true);
  Ui.Text(left,"Sortie en mode manuel",21,53,357,25,10,true);
  Ui.Put(left,output,22,83,370,31);output.DropDownWidth=550;
  Ui.Text(left,"En secours, Teams peut aussi enregistrer les autres sons de sa sortie, notifications comprises.",20,116,373,50,9.5f);
  var flac=Ui.Put(left,new Switch{Text="Compression FLAC sans perte",Checked=Flac},21,174,372,31);
  Ui.Text(left,"Après vérification des pistes. Décoche pour garder les fichiers WAV des prochaines réunions.",21,208,373,48,9.3f);
  var right=Ui.Put(this,new Sheet(),460,97,544,264,Ui.LR);
  Ui.Text(right,"Transcription",20,13,360,32,13,true);
  Ui.Text(right,"Whisper Large V3 Turbo    ·    Français et anglais",21,53,500,25,10,true,Ui.LR);
  var mode=Ui.Put(right,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Moteur de transcription"},22,83,500,31,Ui.LR);
  mode.Items.AddRange(new[]{"Automatique   ·   GPU Intel puis processeur","Processeur   ·   Moteur optimisé","Référence   ·   Moteur initial"});
  bool optimized=File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Whisper","Fast","spokenmark-engine.exe"));
  mode.SelectedIndex=!optimized||Speech.Config=="Référence"?2:Speech.Config=="CPU"?1:0;
  mode.Enabled=optimized;
  Ui.Text(right,"La langue est détectée par passage, sans traduction. Le moteur choisi s’applique au passage suivant.",20,116,502,50,9.5f,false,Ui.LR);
  var direct=Ui.Put(right,new Switch{Text="Transcrire pendant la réunion",Checked=Progressive},21,174,504,31,Ui.LR);
  Ui.Text(right,"Décoche pour lancer le calcul à la fin de la réunion. Si la mémoire manque, le calcul attend puis reprend.",21,208,502,48,9.3f,false,Ui.LR);
  var lower=Ui.Put(this,new Sheet(),28,377,976,155,Ui.LR);
  Ui.Text(lower,"Confidentialité et accès MCP",20,12,530,32,13,true);
  var summary=Ui.Text(lower,"",20,45,664,26,10,true,Ui.LR);
  Action update=delegate{
   try{var policy=StoragePolicy.Read();
    summary.Text=(policy.Encrypt?"Chiffrement activé":"Chiffrement désactivé")+"    ·    "+(policy.Days==0?"Ne jamais supprimer":"Corbeille après "+policy.Days+" jours");
    summary.ForeColor=Ui.Teal;
   }catch{summary.Text="Réglages de stockage indisponibles";summary.ForeColor=Ui.Red;}
  };update();
  Ui.Text(lower,"Le partage automatique inclut les prochaines transcriptions sauf exclusions MCP. Les extraits consultés quittent le PC. « Arrêter le partage » coupe aussi la reprise.",20,73,664,69,9.6f,false,Ui.LR);
  Ui.Action(lower,"Confidentialité locale",726,12,228,37,delegate{
    try{using(var f=new PrivacyWindow())if(f.ShowDialog(FindForm())==DialogResult.OK)update();}
    catch{Ui.Alert(this,"Réglages de confidentialité indisponibles.","SpokenMark");}
  },true,Ui.RT);
  Ui.Action(lower,"Exclusions MCP",726,58,228,37,()=>Modules.Permissions(FindForm()),false,Ui.RT);
  Ui.Action(lower,"Partage distant",726,104,228,37,Modules.Share,false,Ui.RT);
  AutoScroll=true;AutoScrollMinSize=new Size(0,551);
  mode.SelectedIndexChanged+=delegate{try{File.WriteAllText(Speech.pref,new[]{"Auto","CPU","Référence"}[mode.SelectedIndex]);}catch{Ui.Alert(this,"Le moteur n’a pas pu être enregistré.","SpokenMark");}};
  flac.CheckedChanged+=delegate{SaveSwitch(flac,"wav",Flac);};
  direct.CheckedChanged+=delegate{SaveSwitch(direct,"apres",Progressive);};
 }
 void SaveSwitch(CheckBox b,string key,bool actual){
  if(actual==b.Checked)return;
  try{Set(key,!b.Checked);}catch{b.Checked=actual;Ui.Alert(this,"Impossible d’enregistrer ce réglage.","SpokenMark");}
 }
}
static class Modules {
 public static void Share(){LaunchShare(false);}
 public static void ResumeShare(){
  try{
   string file=Path.Combine(UserData.Root,"RemoteShare","profile.dat");
   if(File.Exists(file))LaunchShare(true);
  }catch{}
 }
 static void LaunchShare(bool startup){
  try{
   var home=AppDomain.CurrentDomain.BaseDirectory;
   var path=Path.Combine(home,"SpokenMark-Search.exe");
   using(var me=Process.GetCurrentProcess())
    Process.Start(new ProcessStartInfo(path,(startup?"--auto-share ":"--share ")+me.Id){UseShellExecute=false,WorkingDirectory=home}).Dispose();
  }catch{if(!startup)Ui.Alert(null,"Le module de partage est indisponible.","SpokenMark");}
 }

 static System.Reflection.Assembly module;
 static object Invoke(string method,params object[] args){
  if(module==null)module=System.Reflection.Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"SpokenMark-Search.exe"));
  return module.GetType("SpokenSearch",true).GetMethod(method).Invoke(null,args);
 }
 public static void DropIndex(string id){Invoke("DropIndex",id);}
 public static Form Search(){return (Form)Invoke("CreateView");}
 public static void Permissions(Form owner){try{Invoke("Permissions",owner);}catch{Ui.Alert(owner,"Vérifie le module de recherche.","SpokenMark");}}
}
class Library:UserControl {
 sealed class Entry {
  public string path,when,title,state;
  public override string ToString(){return title+" "+when+" "+state;}
 }
 ListBox rows=new ListBox();
 RichTextBox body=new RichTextBox();
 Label status,heading,total,empty,hint;
 Button retry,pause,play,copy,find;
 TextBox query=new TextBox();
 string current="",loaded="";bool rendering;
 System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
 public Action<int> CountChanged;
 WasapiOut player;WaveStream source;Stream backing;
 void StopPlayback(){
  if(player!=null){var prior=player;player=null;prior.Stop();prior.Dispose();}
  if(source!=null){source.Dispose();source=null;}
  if(backing!=null){backing.Dispose();backing=null;}
  play.Text="Écouter";
 }
 bool draftDisplayed;
 void ListenAt(int index){
  string subtitles=null;
  if(!draftDisplayed){
   string path=Path.Combine(current,"transcript.srt");
   try{if(File.Exists(path))subtitles=MeetingVault.ReadText(path);}
   catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is InvalidDataException){}
  }
  var cue=PlaybackCue.Find(body.Text,index,subtitles);
  if(cue!=null)Listen(cue.Resolve(current));
 }
 void Listen(int ms){
  try{
   if(current==""||Speech.Live(current))return;
   if(ms<0&&player!=null){if(player.PlaybackState==PlaybackState.Playing){player.Pause();play.Text="Reprendre";}else{player.Play();play.Text="Pause audio";}return;}
   StopPlayback();
   string p=AudioFiles.Mix(current);if(p==null)return;
   source=AudioFiles.Play(p,out backing);
   AudioFiles.SeekMs(source,ms);
   var active=new WasapiOut();player=active;active.Init(source);
   active.PlaybackStopped+=delegate{if(player==active&&!IsDisposed)BeginInvoke(new Action(delegate{if(player==active)StopPlayback();}));};
   active.Play();play.Text="Pause audio";
  }catch(Exception e){StopPlayback();status.Text=e.Message;}
 }
 Font rowTitle=Ui.Face(11,true),rowSmall=Ui.Face(9.4f);
 public Library(bool standalone=false){
  Size=new Size(1032,622);Dock=DockStyle.Fill;Font=Ui.Face();BackColor=Ui.Paper;ForeColor=Ui.Ink;
  if(standalone)Ui.Mark(this,28,18,36);
  Ui.Text(this,"Transcriptions",standalone?76:26,15,440,42,19,true);
  total=Ui.Text(this,"",28,56,630,24);
  Ui.Action(this,"Mes fichiers",857,28,147,37,()=>Ui.Folder(Speech.Root),false,Ui.RT);
  var rail=Ui.Put(this,new Sheet(),28,96,274,502,Ui.LT|AnchorStyles.Bottom);
  rows.DrawMode=DrawMode.OwnerDrawFixed;rows.ItemHeight=78;rows.IntegralHeight=false;rows.BorderStyle=BorderStyle.None;
  rows.AccessibleName="Réunions, les plus récentes en premier";rows.DrawItem+=PaintRow;
  Ui.Put(rail,rows,9,10,256,482,Ui.All);
  var panel=Ui.Put(this,new Sheet(),318,96,686,502,Ui.All);
  heading=Ui.Text(panel,"Choisis une réunion",18,11,410,33,12,true,Ui.LR);
  play=Ui.Action(panel,"Écouter",544,15,124,36,()=>{if(player==null&&body.SelectionLength>0)ListenAt(body.SelectionStart);else Listen(-1);},true,Ui.RT);
  status=Ui.Text(panel,"",18,47,520,44,9.5f,false,Ui.LR);
  query.Font=Ui.Face(11);query.BorderStyle=BorderStyle.FixedSingle;
  Ui.Hint(query,"Rechercher dans cette transcription");
  Ui.Field(panel,query,21,102,389,34,Ui.LR);
  find=Ui.Action(panel,"Suivant",420,102,108,34,null,false,Ui.RT);
  copy=Ui.Action(panel,"Tout copier",538,102,130,34,null,false,Ui.RT);
  Ui.Put(panel,new Panel{BackColor=Ui.Edge},20,151,648,1,Ui.LR);
  body.ReadOnly=true;body.BackColor=Color.White;body.ForeColor=Ui.Ink;body.Font=Ui.Face(11);body.DetectUrls=false;body.HideSelection=false;
  body.Name="TranscriptText";body.AccessibleName="Texte de la réunion";body.BorderStyle=BorderStyle.None;body.ScrollBars=RichTextBoxScrollBars.Vertical;
  Ui.Put(panel,body,22,171,643,260,Ui.All);
  empty=Ui.Text(panel,"",22,180,634,85,11,false,Ui.LR);empty.BringToFront();
  hint=Ui.Text(panel,"",18,439,480,49,9.2f,false,Ui.LRB);
  retry=Ui.Action(panel,"Retranscrire",525,448,143,35,null,false,Ui.RB);
  pause=Ui.Action(panel,"Suspendre",525,448,143,35,null,false,Ui.RB);
  body.MouseDoubleClick+=delegate(object sender,MouseEventArgs e){
   ListenAt(body.GetCharIndexFromPosition(e.Location));
  };
  rows.SelectedIndexChanged+=delegate{if(rendering||rows.SelectedIndex<0)return;StopPlayback();current=((Entry)rows.SelectedItem).path;loaded="";body.Clear();ShowText();};
  retry.Click+=delegate{try{
   if(File.Exists(Path.Combine(current,"transcript.txt"))&&!Ui.Confirm(this,"Retranscrire la réunion ?","Le texte actuel sera remplacé à la fin du calcul.","Retranscrire"))return;
   Speech.Retry(current);Reload();
  }catch(Exception e){status.Text=e.Message;}};
  pause.Click+=delegate{try{string p=Path.Combine(current,"pause");if(File.Exists(p)){File.Delete(p);Speech.Start();}else File.WriteAllText(p,"");Reload();}catch(Exception e){status.Text=e.Message;}};
  copy.Click+=delegate{try{if(body.TextLength>0){Clipboard.SetText(body.Text);hint.Text="Texte copié dans le presse-papiers Windows.";}}catch{hint.Text="Presse-papiers occupé."; }};
  find.Click+=delegate{if(query.Text.Length>0){
   int from=body.SelectionStart+body.SelectionLength;
   if(body.Find(query.Text,from,RichTextBoxFinds.None)<0&&body.Find(query.Text,0,RichTextBoxFinds.None)<0){hint.Text="Aucune occurrence dans ce texte.";return;}
   hint.Text="Appuie sur Entrée pour trouver l’occurrence suivante.";body.ScrollToCaret();
  }else query.Focus();};
  query.KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Enter){find.PerformClick();e.SuppressKeyPress=true;}};
  timer.Interval=2000;
  timer.Tick+=delegate{var host=FindForm();if(Visible&&host!=null&&host.WindowState!=FormWindowState.Minimized)Reload();};
  VisibleChanged+=delegate{SyncView();};HandleCreated+=delegate{SyncView();};
  Disposed+=delegate{timer.Dispose();StopPlayback();rowTitle.Dispose();rowSmall.Dispose();};
 }
 void PaintRow(object sender,DrawItemEventArgs e){
  if(e.Index<0||e.Index>=rows.Items.Count)return;
  Entry data=(Entry)rows.Items[e.Index];var r=e.Bounds;var g=e.Graphics;
  bool selected=(e.State&DrawItemState.Selected)!=0;
  g.FillRectangle(Brushes.White,r);if(selected)Ui.Box(g,new Rectangle(1,r.Top+1,r.Width-3,r.Height-3),Ui.Mint,Ui.Mint);
  Ui.LabelAt(g,data.title,rowTitle,selected?Ui.Teal:Ui.Ink,12,r.Y+6,r.Width-21,23);
  Ui.LabelAt(g,data.when,rowSmall,Ui.Muted,12,r.Y+29,r.Width-21,20);
  string s=data.state;
  Color c=s=="Terminée"?Ui.Teal:s.StartsWith("Échec")?Ui.Red:Color.FromArgb(125,84,7);
  using(var brush=new SolidBrush(c))g.FillEllipse(brush,13,r.Y+57,7,7);
  Ui.LabelAt(g,s,rowSmall,c,27,r.Y+50,r.Width-35,20);
  if((e.State&DrawItemState.Focus)!=0&&rows.Focused)e.DrawFocusRectangle();
 }
 void SyncView(){
  if(Disposing||IsDisposed)return;
  timer.Enabled=Visible&&IsHandleCreated;
  if(timer.Enabled)Reload();else if(player!=null)StopPlayback();
 }
 static string State(string dir){
  try{
   string p=Path.Combine(dir,"etat.txt");bool queued=File.Exists(Path.Combine(dir,"pending"));
   if(queued&&File.Exists(Path.Combine(dir,"pause")))return "Pause après le passage en cours";
   if(queued&&File.Exists(Path.Combine(dir,"apres"))&&Speech.Live(dir))return "Enregistrement en cours";
   if(queued&&File.Exists(p))return File.ReadAllText(p);
   if((queued||File.Exists(Path.Combine(dir,"capture.lock")))&&Speech.Live(dir))return "Enregistrement en cours";
   if(queued)return "En attente";
   if(File.Exists(p)){var result=File.ReadAllText(p);if(result.StartsWith("Échec")||result.Contains("WAV conservé"))return result;}
   return File.Exists(Path.Combine(dir,"transcript.txt"))?"Terminée":"À transcrire";
  }catch{return "Actualisation…";}
 }

 static DateTime MeetingTime(DirectoryInfo folder){
  string n=folder.Name;int i=n.IndexOf('_')+1;DateTime t;
  if(i>0&&n.Length>=i+19&&DateTime.TryParseExact(n.Substring(i,19),"yyyy-MM-dd_HH-mm-ss",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out t))return t;
  return folder.CreationTime;
 }
 public void Reload(){
  if(rendering)return;
  rendering=true;rows.BeginUpdate();
  try{
   var dirs=new DirectoryInfo(Speech.Root).GetDirectories();
   Array.Sort(dirs,delegate(DirectoryInfo a,DirectoryInfo b){return MeetingTime(b).CompareTo(MeetingTime(a));});
   if(!Array.Exists(dirs,delegate(DirectoryInfo entry){return entry.FullName==current;})){StopPlayback();current=dirs.Length==0?"":dirs[0].FullName;body.Clear();loaded="";}
   int count=0,pos=-1;
   for(int i=0;i<dirs.Length;i++){
    string d=dirs[i].FullName,s=State(d);
    if(File.Exists(Path.Combine(d,"pending"))&&s!="Enregistrement en cours")count++;
    string[] components=dirs[i].Name.Split('_');
    string title=components[0]=="Manuel"?"Capture manuelle":components[0]=="Meet"?"Google Meet":components[0];
    string when=Regex.Replace(dirs[i].Name,@"^\w+_(\d{4})-(\d\d)-(\d\d)_(\d\d)-(\d\d)-(\d\d).*","$3/$2/$1   ·   $4:$5:$6");
    var item=new Entry{path=d,when=when,title=title,state=s};
    if(i>=rows.Items.Count)rows.Items.Add(item);
    else if(((Entry)rows.Items[i]).path!=d||((Entry)rows.Items[i]).state!=s)rows.Items[i]=item;
    if(d==current)pos=i;
   }
   while(rows.Items.Count>dirs.Length)rows.Items.RemoveAt(rows.Items.Count-1);
   if(rows.SelectedIndex!=pos)rows.SelectedIndex=pos;
   total.Text=dirs.Length==0?"Tes réunions apparaîtront ici.":dirs.Length+(dirs.Length>1?" réunions":" réunion")+(count>0?"    ·    "+count+" en traitement ou en attente":"    ·    Les plus récentes en premier");
   if(CountChanged!=null)CountChanged(count);
   timer.Interval=count>0?2000:10000;ShowText();
  }catch(Exception e){status.Text=e.Message;}finally{rows.EndUpdate();rendering=false;}
 }
 void ShowText(){
  if(current==""||rows.SelectedItem==null){
   heading.Text="Aucune réunion";status.Text="";body.Clear();loaded="";
   play.Enabled=copy.Enabled=find.Enabled=query.Enabled=pause.Visible=retry.Visible=false;
   empty.Visible=true;empty.Text="Après la première capture, tu pourras lire, rechercher et écouter les passages de ta réunion.";hint.Text="";return;
  }
  try{
   var row=(Entry)rows.SelectedItem;
   heading.Text=row.title+"    ·    "+row.when;
   string file=Path.Combine(current,"transcript.txt"),s=State(current);
   bool queued=File.Exists(Path.Combine(current,"pending"));
   string draft=Path.Combine(current,"brouillon.txt"),attempt=Path.Combine(current,"attempt");
   bool fresh=queued&&File.Exists(draft)&&(!File.Exists(attempt)||File.GetLastWriteTimeUtc(draft)>=File.GetLastWriteTimeUtc(attempt));
   draftDisplayed=fresh;
   if(fresh)file=draft;
   bool live=Speech.Live(current);bool audio=!live&&AudioFiles.Mix(current)!=null;
   play.Enabled=audio;pause.Visible=queued;pause.Text=File.Exists(Path.Combine(current,"pause"))?"Reprendre":"Suspendre";
   status.Text=(queued?(fresh?"Brouillon   ·   ":File.Exists(file)?"Version précédente   ·   ":""):"")+s;
   status.ForeColor=s.StartsWith("Échec")?Ui.Red:s=="Terminée"?Ui.Teal:Ui.Muted;
   if(!queued&&s=="Terminée"&&MeetingVault.Protected(current))status.Text+="   ·   Chiffrée";
   retry.Visible=!queued&&audio;retry.Text=File.Exists(file)?"Retranscrire":"Transcrire";
   string key=file+File.GetLastWriteTimeUtc(file).Ticks;
   if(key!=loaded){
    string text=File.Exists(file)?MeetingVault.ReadText(file):"";
    if(text!=body.Text){int pos=body.SelectionStart;body.Text=text;body.SelectionStart=Math.Min(pos,text.Length);}
    loaded=key;hint.Text=audio?"Double-clique sur une phrase ou sélectionne-la puis clique sur Écouter.":live?"L’écoute sera disponible après la capture.":"";
   }
   empty.Visible=body.TextLength==0;empty.Text=queued?"La transcription s’affichera ici dès les premiers passages.":"Aucun texte disponible pour cette réunion.";
   copy.Enabled=find.Enabled=query.Enabled=body.TextLength>0;
  }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException){body.Clear();loaded="";status.Text="Transcription indisponible. Vérifie les fichiers et le compte Windows.";}
 }
}
class ReaderForm:SpokenForm{
 public ReaderForm(){
  Text="SpokenMark   ·   Transcriptions";Ui.SizeWindow(this,1032,620,934,507);Controls.Add(new Library(true));
 }
}

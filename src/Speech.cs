using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.Text.RegularExpressions;
using NAudio.Wave;
// Optional, explicitly launched browser sessions are kept out of the tray.
sealed class AdvancedSettings:SpokenForm {
 internal string Service;
 internal bool Standalone;
 public AdvancedSettings(bool available){
  Text=Lang.T("Réglages avancés","Advanced settings");
  StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;
  ShowInTaskbar=false;MaximizeBox=MinimizeBox=false;BackColor=Ui.Paper;
  AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);
  ClientSize=new Size(552,339);Font=Ui.Face();
  Ui.Text(this,Lang.T("Chrome dédié","Dedicated Chrome"),24,16,500,38,16,true);
  Ui.Text(this,Lang.T("Option expérimentale pour le suivi du micro en arrière-plan. Pour une réunion habituelle, rejoins simplement Teams ou Meet.",
   "Experimental background mic tracking. For everyday calls, just join Teams or Meet as usual."),25,58,500,53);
  Ui.Text(this,Lang.T("Ce profil séparé conserve ta connexion. La liaison locale permet d’accéder au profil entier. Réserve-le aux réunions et ferme-le avant de quitter SpokenMark.",
   "This separate profile keeps you signed in. The local connection can access the entire profile. Use it only for meetings and close it before quitting SpokenMark."),25,112,500,76);
  var options=Ui.Put(this,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName=Lang.T("Service de réunion","Meeting service")},26,202,500,31);
  options.Items.AddRange(new[]{"Google Meet","Google Meet · "+Lang.T("fenêtre","window"),"Teams web"});
  options.SelectedIndex=0;
  options.Enabled=available;
  Ui.Text(this,available?Lang.T("Une connexion à Google ou Microsoft peut être nécessaire.","You may need to sign in to Google or Microsoft."):
   Lang.T("Disponible après l’enregistrement.","Available after recording."),26,231,500,28,9);
  var cancel=Ui.Action(this,Lang.T("Fermer","Close"),150,274,124,40);
  CancelButton=cancel;cancel.DialogResult=DialogResult.Cancel;
  var launch=Ui.Action(this,Lang.T("Ouvrir Chrome dédié","Open dedicated Chrome"),286,274,240,40,delegate{
   Service=options.SelectedIndex==2?"Teams":"Meet";Standalone=options.SelectedIndex==1;
   DialogResult=DialogResult.OK;
  },true);
  launch.Name="OpenDedicated";launch.Enabled=available;
 }
}
// The site setting is per Chrome profile. The runtime monitor never opens a browser.
sealed class MeetPipSettings:SpokenForm {
 internal const string MeetPermissions=ChromeMeetSetup.Page;
 internal static string Outcome(ChromeMeetSetup.Result result){
  if(result==ChromeMeetSetup.Result.Blocked)return Lang.T("Ouverture automatique bloquée pour Meet dans ce profil Chrome.","Automatic Picture-in-Picture blocked for Meet in this Chrome profile.");
  if(result==ChromeMeetSetup.Result.AlreadyBlocked)return Lang.T("Déjà bloquée pour Meet dans ce profil Chrome.","Already blocked for Meet in this Chrome profile.");
  return Lang.T("Réglage non confirmé. Dans Chrome, ouvre les paramètres du site meet.google.com et bloque « Picture-in-picture automatique ».","Could not confirm. In Chrome, open site settings for meet.google.com and block Automatic picture-in-picture.");
 }
 internal MeetPipSettings(){
  Text=Lang.T("Mini-fenêtre Meet","Meet Picture-in-Picture");
  StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;
  ShowInTaskbar=false;MaximizeBox=MinimizeBox=false;BackColor=Ui.Paper;
  AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);
  ClientSize=new Size(572,358);Font=Ui.Face();
  Ui.Text(this,Lang.T("Éviter les coupures du micro","Prevent microphone gaps"),24,16,524,38,16,true);
  Ui.Text(this,Lang.T("SpokenMark suit le micro depuis l’onglet Meet. L’ouverture automatique de la mini-fenêtre peut interrompre ce suivi.",
   "SpokenMark follows the microphone in the Meet tab. Automatic Picture-in-Picture can interrupt tracking."),25,58,522,62);
  Ui.Text(this,Lang.T("Chrome va s’ouvrir pour bloquer la mini-fenêtre automatique de meet.google.com dans le profil qu’il choisit.",
   "Chrome will open to block automatic Picture-in-Picture for meet.google.com in the profile it selects."),25,126,522,68,10,true);
  var status=Ui.Text(this,Lang.T("Facultatif. Pour annuler, règle « Picture-in-picture automatique » dans les paramètres du site Meet dans Chrome. Si le suivi est perdu, le micro reste en pause.",
   "Optional. To undo, change Automatic Picture-in-Picture in Chrome’s site settings for Meet. The microphone pauses if tracking is lost."),25,206,522,84,10);
  var cancel=Ui.Action(this,Lang.T("Fermer","Close"),24,299,129,39);
  CancelButton=cancel;cancel.DialogResult=DialogResult.Cancel;
  var setup=Ui.Action(this,Lang.T("Configurer Chrome pour Meet","Set up Chrome for Meet"),170,299,376,39,null,true);
  setup.Name="MeetPipPermission";
  setup.Click+=delegate{
   status.Text=Lang.T("Vérification en cours… Laisse la fenêtre Chrome au premier plan.","Checking… Keep the Chrome window in front.");
   setup.Enabled=false;
   ChromeMeetSetup.Start(this,delegate(ChromeMeetSetup.Result r){status.Text=Outcome(r);setup.Enabled=true;});
  };
 }
}
class Preferences:UserControl {
 static string Flag(string name){return Path.Combine(Path.GetDirectoryName(Speech.Root),name);}
 public static bool Flac{get{return !File.Exists(Flag("wav"));}}
 public static bool Progressive{get{return !File.Exists(Flag("apres"));}}
 static void Set(string name,bool check){if(check)File.WriteAllText(Flag(name),"");else if(File.Exists(Flag(name)))File.Delete(Flag(name));}
 public Preferences(ComboBox output,Action advanced=null){
  Directory.CreateDirectory(Speech.Root);Dock=DockStyle.Fill;Size=new Size(1032,622);BackColor=Ui.Paper;Font=Ui.Face();ForeColor=Ui.Ink;
  Ui.Text(this,Lang.T("Réglages","Settings"),26,15,200,42,19,true);
  Ui.Text(this,Lang.T("Enregistrés sur ce PC.","Saved on this PC."),28,56,202,23);
  Ui.Action(this,Lang.T("Mini-fenêtre Meet","Meet Picture-in-Picture"),240,23,192,41,delegate{
   using(var window=new MeetPipSettings())window.ShowDialog(FindForm());
  },false,Ui.RT).Name="MeetPipButton";
  var more=Ui.Action(this,Lang.T("Avancé","Advanced"),444,23,133,41,advanced,false,Ui.RT);
  more.Name="AdvancedButton";more.Enabled=advanced!=null;
  Ui.Action(this,Lang.T("À propos","About"),589,23,134,41,()=>AboutWindow.Open(FindForm()),false,Ui.RT).Name="AboutButton";
  Ui.Action(this,Lang.T("Langue et mises à jour","Language and updates"),735,23,269,41,delegate{
   using(var window=new LanguageUpdatesWindow())window.ShowDialog(FindForm());
  },false,Ui.RT);
  var left=Ui.Put(this,new Sheet(),28,97,414,264);
  Ui.Text(left,Lang.T("Capture et stockage","Recording and storage"),20,13,370,32,13,true);
  Ui.Text(left,Lang.T("Sortie en mode manuel","Output for manual recordings"),21,53,357,25,10,true);
  Ui.Put(left,output,22,83,370,31);output.DropDownWidth=550;
  Ui.Text(left,Lang.T("En secours, Teams peut aussi enregistrer les autres sons de sa sortie, notifications comprises.","If Teams audio capture fails, other sounds on the same output, including notifications, may be recorded."),20,116,373,50,9.5f);
  var flac=Ui.Put(left,new Switch{Text=Lang.T("Compression FLAC sans perte","Lossless FLAC compression"),Checked=Flac},21,174,372,31);
  Ui.Text(left,Lang.T("Après vérification des pistes. Décoche pour garder les fichiers WAV des prochaines réunions.","Tracks are verified first. Turn off to keep WAV files for future meetings."),21,208,373,48,9.3f);
  var right=Ui.Put(this,new Sheet(),460,97,544,264,Ui.LR);
  Ui.Text(right,"Transcription",20,13,360,32,13,true);
  Ui.Text(right,Lang.T("Whisper Large V3 Turbo    ·    Français et anglais","Whisper Large V3 Turbo    ·    French and English"),21,53,500,25,10,true,Ui.LR);
  var mode=Ui.Put(right,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName=Lang.T("Moteur de transcription","Transcription engine")},22,83,500,31,Ui.LR);
  mode.Items.AddRange(new[]{Lang.T("Automatique   ·   GPU Intel puis processeur","Automatic   ·   Intel GPU, then CPU"),Lang.T("Processeur   ·   Moteur optimisé","CPU   ·   Optimized engine"),Lang.T("Référence   ·   Moteur initial","Reference   ·   Original engine")});
  bool optimized=Speech.Accelerated();
  mode.SelectedIndex=!optimized||Speech.Config=="Référence"?2:Speech.Config=="CPU"?1:0;
  mode.Enabled=optimized;
  Ui.Text(right,Lang.T("Détection de langue sans traduction. Cache GPU local de 2,6 Go au premier usage. Si la mémoire manque, le processeur prend le relais.","Language detection without translation. First GPU use creates a 2.6 GB local cache. Low memory switches processing to the CPU."),20,116,502,50,9.5f,false,Ui.LR);
  var direct=Ui.Put(right,new Switch{Text=Lang.T("Transcrire pendant la réunion","Transcribe during meetings"),Checked=Progressive},21,174,504,31,Ui.LR);
  Ui.Text(right,Lang.T("Décoche pour lancer le calcul à la fin de la réunion. Si la mémoire manque, le calcul attend puis reprend.","Turn off to transcribe after the call. If memory runs low, transcription pauses and resumes automatically."),21,208,502,48,9.3f,false,Ui.LR);
  var lower=Ui.Put(this,new Sheet(),28,377,976,155,Ui.LR);
  Ui.Text(lower,Lang.T("Confidentialité et accès MCP","Privacy and MCP access"),20,12,530,32,13,true);
  var summary=Ui.Text(lower,"",20,45,664,26,10,true,Ui.LR);
  Action update=delegate{
   try{var policy=StoragePolicy.Read();
    summary.Text=(policy.Encrypt?Lang.T("Chiffrement activé","Encryption on"):Lang.T("Chiffrement désactivé","Encryption off"))+"    ·    "+(policy.Days==0?Lang.T("Ne jamais supprimer","Never delete"):Lang.T("Corbeille après ","Recycle after ")+policy.Days+Lang.T(" jours"," days"));
    summary.ForeColor=Ui.Teal;
   }catch{summary.Text=Lang.T("Réglages de stockage indisponibles","Storage settings unavailable");summary.ForeColor=Ui.Red;}
  };update();
  Ui.Text(lower,Lang.T("Le partage automatique inclut les prochaines transcriptions sauf exclusions MCP. Les extraits consultés quittent le PC. « Arrêter le partage » coupe aussi la reprise.","Automatic sharing includes future transcripts except MCP exclusions. Requested excerpts leave this PC. Stop sharing also disables automatic restart."),20,73,664,69,9.6f,false,Ui.LR);
  Ui.Action(lower,Lang.T("Confidentialité locale","Local privacy"),726,12,228,37,delegate{
    try{using(var f=new PrivacyWindow())if(f.ShowDialog(FindForm())==DialogResult.OK)update();}
    catch{Ui.Alert(this,Lang.T("Réglages de confidentialité indisponibles.","Privacy settings unavailable."),"SpokenMark");}
  },true,Ui.RT);
  Ui.Action(lower,Lang.T("Exclusions MCP","MCP exclusions"),726,58,228,37,()=>Modules.Permissions(FindForm()),false,Ui.RT);
  Ui.Action(lower,Lang.T("Partage distant","Remote sharing"),726,104,228,37,Modules.Share,false,Ui.RT);
  AutoScroll=true;AutoScrollMinSize=new Size(0,551);
  mode.SelectedIndexChanged+=delegate{try{File.WriteAllText(Speech.pref,new[]{"Auto","CPU","Référence"}[mode.SelectedIndex]);}catch{Ui.Alert(this,Lang.T("Le moteur n’a pas pu être enregistré.","Could not save the selected engine."),"SpokenMark");}};
  flac.CheckedChanged+=delegate{SaveSwitch(flac,"wav",Flac);};
  direct.CheckedChanged+=delegate{SaveSwitch(direct,"apres",Progressive);};
 }
 void SaveSwitch(CheckBox b,string key,bool actual){
  if(actual==b.Checked)return;
  try{Set(key,!b.Checked);}catch{b.Checked=actual;Ui.Alert(this,Lang.T("Impossible d’enregistrer ce réglage.","Could not save this setting."),"SpokenMark");}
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
  }catch{if(!startup)Ui.Alert(null,Lang.T("Le module de partage est indisponible.","The sharing module is unavailable."),"SpokenMark");}
 }

 static System.Reflection.Assembly module;
 static object Invoke(string method,params object[] args){
  if(module==null)module=System.Reflection.Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"SpokenMark-Search.exe"));
  return module.GetType("SpokenSearch",true).GetMethod(method).Invoke(null,args);
 }
 public static bool DropIndex(string id){return (bool)Invoke("DropIndex",id);}
 public static Form Search(){return (Form)Invoke("CreateView");}
 public static void Permissions(Form owner){try{Invoke("Permissions",owner);}catch{Ui.Alert(owner,Lang.T("Vérifie le module de recherche.","Check the search module."),"SpokenMark");}}
}
class Library:UserControl {
 sealed class Entry {
  public string path,when,title,state;
  public override string ToString(){return title+" "+when+" "+state;}
 }
 ListBox rows=new ListBox();
 RichTextBox body=new RichTextBox();
 Label status,heading,total,empty,hint;
 Button retry,pause,play,copy,find,remove,export;
 bool exporting;
 async void ExportMeeting(){
  if(exporting||current=="")return;
  string folder=current;
  if(!Ui.Confirm(this,Lang.T("Exporter sans chiffrement ?","Export without encryption?"),
   Lang.T("La désinstallation peut effacer tes données. Le ZIP contient les pistes et la transcription disponible en clair. Choisis un dossier local privé, hors synchronisation. Les notes ne sont pas incluses.",
    "Uninstalling may remove your data. The ZIP contains unencrypted tracks and any transcript. Choose a private local folder that does not sync. Notes are not included."),Lang.T("Continuer","Continue")))return;
  using(var save=new SaveFileDialog{FileName=Path.GetFileName(folder)+".zip",Filter="ZIP (*.zip)|*.zip",DefaultExt="zip",RestoreDirectory=true}){
   if(save.ShowDialog(this)!=DialogResult.OK)return;
   string path=save.FileName;
   exporting=true;export.Enabled=false;
   try{
    await System.Threading.Tasks.Task.Run(()=>MeetingExport.Save(folder,path));
    if(!IsDisposed)Ui.Alert(this,Lang.T("Copie ZIP enregistrée.","ZIP backup saved."),"SpokenMark");
   }catch{if(!IsDisposed)Ui.Alert(this,Lang.T("Export interrompu. Choisis un nouveau nom hors des réunions et vérifie l’espace libre.","Export failed. Use a new name outside the meeting library and check free space."),"SpokenMark");}
   finally{exporting=false;if(!IsDisposed)ShowText();}
  }
 }
 TextBox query=new TextBox();
 string current="",loaded="";bool rendering;
 System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
 public Action<int> CountChanged;
 WasapiOut player;WaveStream source;Stream backing;
 void StopPlayback(){
  if(player!=null){var prior=player;player=null;prior.Stop();prior.Dispose();}
  if(source!=null){source.Dispose();source=null;}
  if(backing!=null){backing.Dispose();backing=null;}
  play.Text=Lang.T("Écouter","Listen");
 }
 bool draftDisplayed;
 void ListenAt(int index,bool word=false){
  string subtitles=null;
  if(!draftDisplayed){
   string path=Path.Combine(current,"transcript.srt");
   try{if(File.Exists(path))subtitles=MeetingVault.ReadText(path);}
   catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is InvalidDataException){}
  }
  var cue=PlaybackCue.Find(body.Text,index,subtitles);
  if(cue==null)return;
  if(word&&!draftDisplayed){
   string path=Path.Combine(current,"transcript.words");
   try{
    int ms=File.Exists(path)?cue.WordStart(subtitles,MeetingVault.ReadText(path)):-1;
    if(ms>=0){Listen(ms);return;}
   }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is InvalidDataException){}
  }
  Listen(cue.Resolve(current));
 }
 void Listen(int ms){
  try{
   if(current==""||Speech.Live(current))return;
   if(ms<0&&player!=null){if(player.PlaybackState==PlaybackState.Playing){player.Pause();play.Text=Lang.T("Reprendre","Resume");}else{player.Play();play.Text=Lang.T("Pause audio","Pause audio");}return;}
   StopPlayback();
   string p=AudioFiles.Mix(current);if(p==null)return;
   source=AudioFiles.Play(p,out backing);
   AudioFiles.SeekMs(source,ms);
   var active=new WasapiOut();player=active;active.Init(source);
   active.PlaybackStopped+=delegate{if(player==active&&!IsDisposed)BeginInvoke(new Action(delegate{if(player==active)StopPlayback();}));};
   active.Play();play.Text=Lang.T("Pause audio","Pause audio");
  }catch(Exception e){StopPlayback();status.Text=e.Message;}
 }
 void DeleteTranscript(){
  var row=rows.SelectedItem as Entry;
  string folder=current;
  if(row==null||row.path!=folder||!TranscriptTrash.Available(folder)){Reload();return;}
  bool refresh=timer.Enabled;timer.Stop();
  try{
   string revision=TranscriptTrash.Revision(folder);
   string description=row.title+"   ·   "+row.when+Environment.NewLine+Environment.NewLine+
    Lang.T("Le texte, les sous-titres et les brouillons iront dans la Corbeille. L’audio et les notes seront conservés. Les copies déjà transmises restent chez leurs destinataires.",
           "The transcript, subtitles and drafts will go to the Recycle Bin. Audio and notes will stay on this PC. Copies already shared will remain with their recipients.");
   if(!Ui.Confirm(this,Lang.T("Supprimer la transcription ?","Delete this transcript?"),description,Lang.T("Supprimer","Delete")))return;
   if(current!=folder||rows.SelectedItem!=row)return;
   StopPlayback();
   TranscriptTrash.Remove(folder,revision,Recycle.Move,Modules.DropIndex);
   body.Clear();query.Clear();loaded="";
   Reload();
   hint.Text=Lang.T("Transcription déplacée dans la Corbeille.","Transcript moved to the Recycle Bin.");
  }catch(Exception e){
   Reload();
   Ui.Alert(this,e is IOException?e.Message:Lang.T("Vérifie les fichiers et les droits d’accès, puis réessaie.","Check file access permissions and try again."),Lang.T("Suppression interrompue","Deletion interrupted"));
  }finally{if(!IsDisposed&&refresh&&Visible)timer.Start();}
 }
 Font rowTitle=Ui.Face(11,true),rowSmall=Ui.Face(9.4f);
 public Library(bool standalone=false){
  Size=new Size(1032,622);Dock=DockStyle.Fill;Font=Ui.Face();BackColor=Ui.Paper;ForeColor=Ui.Ink;
  if(standalone)Ui.Mark(this,28,18,36);
  Ui.Text(this,Lang.T("Transcriptions","Transcripts"),standalone?76:26,15,440,42,19,true);
  total=Ui.Text(this,"",28,56,630,24);
  export=Ui.Action(this,Lang.T("Exporter ZIP","Export ZIP"),677,28,165,37,ExportMeeting,false,Ui.RT);
  export.Name="ExportMeeting";export.Enabled=false;
  export.AccessibleDescription=Lang.T("Copie non chiffrée de la réunion sélectionnée","Unencrypted copy of the selected meeting");
  Ui.Action(this,Lang.T("Mes fichiers","My files"),857,28,147,37,()=>Ui.Folder(Speech.Root),false,Ui.RT);
  var rail=Ui.Put(this,new Sheet(),28,96,274,502,Ui.LT|AnchorStyles.Bottom);
  rows.DrawMode=DrawMode.OwnerDrawFixed;rows.ItemHeight=78;rows.IntegralHeight=false;rows.BorderStyle=BorderStyle.None;
  rows.AccessibleName=Lang.T("Réunions, les plus récentes en premier","Meetings, newest first");rows.DrawItem+=PaintRow;
  Ui.Put(rail,rows,9,10,256,482,Ui.All);
  var panel=Ui.Put(this,new Sheet(),318,96,686,502,Ui.All);
  heading=Ui.Text(panel,Lang.T("Choisis une réunion","Select a meeting"),18,11,514,33,12,true,Ui.LR);
  play=Ui.Action(panel,Lang.T("Écouter","Listen"),544,15,124,36,()=>{if(player==null&&body.SelectionLength>0)ListenAt(body.SelectionStart,true);else Listen(-1);},true,Ui.RT);
  status=Ui.Text(panel,"",18,47,520,44,9.5f,false,Ui.LR);
  query.Font=Ui.Face(11);query.BorderStyle=BorderStyle.FixedSingle;
  Ui.Hint(query,Lang.T("Rechercher dans le texte","Search this transcript"));
  Ui.Field(panel,query,21,102,389,34,Ui.LR);
  find=Ui.Action(panel,Lang.T("Suivant","Next"),420,102,108,34,null,false,Ui.RT);
  copy=Ui.Action(panel,Lang.T("Tout copier","Copy all"),538,102,130,34,null,false,Ui.RT);
  Ui.Put(panel,new Panel{BackColor=Ui.Edge},20,151,648,1,Ui.LR);
  body.ReadOnly=true;body.BackColor=Color.White;body.ForeColor=Ui.Ink;body.Font=Ui.Face(11);body.DetectUrls=false;body.HideSelection=false;
  body.Name="TranscriptText";body.AccessibleName=Lang.T("Texte de la réunion","Meeting text");body.BorderStyle=BorderStyle.None;body.ScrollBars=RichTextBoxScrollBars.Vertical;
  Ui.Put(panel,body,22,171,643,260,Ui.All);
  empty=Ui.Text(panel,"",22,180,634,85,11,false,Ui.LR);empty.BringToFront();
  hint=Ui.Text(panel,"",18,439,346,49,9.2f,false,Ui.LRB);
  remove=Ui.Action(panel,Lang.T("Supprimer","Delete"),375,448,138,35,DeleteTranscript,false,Ui.RB);
  remove.Name="DeleteTranscript";remove.ForeColor=Ui.Red;remove.Visible=false;
  remove.AccessibleName=Lang.T("Supprimer la transcription","Delete transcript");
  retry=Ui.Action(panel,Lang.T("Retranscrire","Transcribe again"),525,448,143,35,null,false,Ui.RB);
  pause=Ui.Action(panel,Lang.T("Suspendre","Pause"),525,448,143,35,null,false,Ui.RB);
  body.MouseDoubleClick+=delegate(object sender,MouseEventArgs e){
   ListenAt(body.GetCharIndexFromPosition(e.Location));
  };
  rows.SelectedIndexChanged+=delegate{if(rendering||rows.SelectedIndex<0)return;StopPlayback();current=((Entry)rows.SelectedItem).path;loaded="";body.Clear();ShowText();};
  retry.Click+=delegate{try{
   if(File.Exists(Path.Combine(current,"transcript.txt"))&&!Ui.Confirm(this,Lang.T("Retranscrire la réunion ?","Transcribe this meeting again?"),Lang.T("Le texte actuel sera remplacé à la fin du calcul.","The current text will be replaced when transcription finishes."),Lang.T("Retranscrire","Transcribe again")))return;
   Speech.Retry(current);Reload();
  }catch(Exception e){status.Text=e.Message;}};
  pause.Click+=delegate{try{string p=Path.Combine(current,"pause");if(File.Exists(p)){File.Delete(p);Speech.Start();}else File.WriteAllText(p,"");Reload();}catch(Exception e){status.Text=e.Message;}};
  copy.Click+=delegate{try{if(body.TextLength>0){Clipboard.SetText(body.Text);hint.Text=Lang.T("Texte copié dans le presse-papiers Windows.","Text copied to the Windows clipboard.");}}catch{hint.Text=Lang.T("Presse-papiers occupé.","Clipboard busy."); }};
  find.Click+=delegate{if(query.Text.Length>0){
   int from=body.SelectionStart+body.SelectionLength;
   if(body.Find(query.Text,from,RichTextBoxFinds.None)<0&&body.Find(query.Text,0,RichTextBoxFinds.None)<0){hint.Text=Lang.T("Aucune occurrence dans ce texte.","No matches in this transcript.");return;}
   hint.Text=Lang.T("Entrée pour le résultat suivant.","Press Enter for the next match.");body.ScrollToCaret();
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
  Color c=s==Lang.T("Terminée","Complete")?Ui.Teal:s.StartsWith(Lang.T("Échec","Failed"))?Ui.Red:Color.FromArgb(125,84,7);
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
   if(queued&&File.Exists(Path.Combine(dir,"pause")))return Lang.T("Pause après le passage en cours","Pausing after this passage");
   if(queued&&File.Exists(Path.Combine(dir,"apres"))&&Speech.Live(dir))return Lang.T("Enregistrement en cours","Recording");
   if(queued&&File.Exists(p))return Lang.State(File.ReadAllText(p));
   if((queued||File.Exists(Path.Combine(dir,"capture.lock")))&&Speech.Live(dir))return Lang.T("Enregistrement en cours","Recording");
   if(queued)return Lang.T("En attente","Waiting");
   if(File.Exists(p)){var result=File.ReadAllText(p);if(result.StartsWith("Échec")||result.Contains("WAV conservé"))return Lang.State(result);}
   return File.Exists(Path.Combine(dir,"transcript.txt"))?Lang.T("Terminée","Complete"):Lang.T("À transcrire","Awaiting transcription");
  }catch{return Lang.T("Actualisation…","Refreshing…");}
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
    if(File.Exists(Path.Combine(d,"pending"))&&s!=Lang.T("Enregistrement en cours","Recording"))count++;
    string[] components=dirs[i].Name.Split('_');
    string title=components[0]=="Manuel"?Lang.T("Capture manuelle","Manual recording"):components[0]=="Meet"?"Google Meet":components[0];
    string when=Regex.Replace(dirs[i].Name,@"^\w+_(\d{4})-(\d\d)-(\d\d)_(\d\d)-(\d\d)-(\d\d).*","$3/$2/$1   ·   $4:$5:$6");
    var item=new Entry{path=d,when=when,title=title,state=s};
    if(i>=rows.Items.Count)rows.Items.Add(item);
    else if(((Entry)rows.Items[i]).path!=d||((Entry)rows.Items[i]).state!=s)rows.Items[i]=item;
    if(d==current)pos=i;
   }
   while(rows.Items.Count>dirs.Length)rows.Items.RemoveAt(rows.Items.Count-1);
   if(rows.SelectedIndex!=pos)rows.SelectedIndex=pos;
   total.Text=dirs.Length==0?Lang.T("Tes réunions apparaîtront ici.","Your meetings will appear here."):dirs.Length+(dirs.Length>1?Lang.T(" réunions"," meetings"):Lang.T(" réunion"," meeting"))+(count>0?"    ·    "+count+Lang.T(" en traitement ou en attente"," processing or queued"):Lang.T("    ·    Les plus récentes en premier","    ·    Newest first"));
   if(CountChanged!=null)CountChanged(count);
   timer.Interval=count>0?2000:10000;ShowText();
  }catch(Exception e){status.Text=e.Message;}finally{rows.EndUpdate();rendering=false;}
 }
 void ShowText(){
  export.Enabled=false;
  if(current==""||rows.SelectedItem==null){
   heading.Text=Lang.T("Aucune réunion","No meetings");status.Text="";body.Clear();loaded="";
   play.Enabled=copy.Enabled=find.Enabled=query.Enabled=pause.Visible=retry.Visible=remove.Visible=false;
   empty.Visible=true;empty.Text=Lang.T("Après la première capture, tu pourras lire, rechercher et écouter les passages de ta réunion.","After your first recording, read, search and play back passages from your meeting here.");hint.Text="";return;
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
   export.Enabled=!exporting&&audio&&!queued&&!File.Exists(Path.Combine(current,"capture.lock"));
   play.Enabled=audio;pause.Visible=queued;pause.Text=File.Exists(Path.Combine(current,"pause"))?Lang.T("Reprendre","Resume"):Lang.T("Suspendre","Pause");
   status.Text=(queued?(fresh?Lang.T("Brouillon   ·   ","Draft   ·   "):File.Exists(file)?Lang.T("Version précédente   ·   ","Previous version   ·   "):""):"")+s;
   status.ForeColor=s.StartsWith(Lang.T("Échec","Failed"))?Ui.Red:s==Lang.T("Terminée","Complete")?Ui.Teal:Ui.Muted;
   if(!queued&&s==Lang.T("Terminée","Complete")&&MeetingVault.Protected(current))status.Text+=Lang.T("   ·   Chiffrée","   ·   Encrypted");
   remove.Visible=!queued&&!live&&TranscriptTrash.Available(current);
   retry.Visible=!queued&&audio;retry.Text=File.Exists(file)?Lang.T("Retranscrire","Transcribe again"):Lang.T("Transcrire","Transcribe");
   string key=file+File.GetLastWriteTimeUtc(file).Ticks;
   if(key!=loaded){
    string text=File.Exists(file)?MeetingVault.ReadText(file):"";
    if(text!=body.Text){int pos=body.SelectionStart;body.Text=text;body.SelectionStart=Math.Min(pos,text.Length);}
    loaded=key;hint.Text=audio?Lang.T("Double-clique sur une phrase ou sélectionne un mot puis Écouter.","Double-click a sentence or select a word and click Listen."):live?Lang.T("L’écoute sera disponible après la capture.","Playback will be available after recording."):"";
   }
   empty.Visible=body.TextLength==0;empty.Text=queued?Lang.T("La transcription s’affichera ici dès les premiers passages.","The first passages will appear here as soon as they are ready."):Lang.T("Aucun texte disponible pour cette réunion.","No text available for this meeting.");
   copy.Enabled=find.Enabled=query.Enabled=body.TextLength>0;
  }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException){body.Clear();loaded="";copy.Enabled=find.Enabled=query.Enabled=remove.Visible=false;status.Text=Lang.T("Transcription indisponible. Vérifie les fichiers et le compte Windows.","Transcript unavailable. Check your files and Windows account.");}
 }
}
class ReaderForm:SpokenForm{
 public ReaderForm(){
  Text=Lang.T("SpokenMark   ·   Transcriptions","SpokenMark   ·   Transcripts");Ui.SizeWindow(this,1032,620,934,507);Controls.Add(new Library(true));
 }
}

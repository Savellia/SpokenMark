using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Linq;
using System.Drawing;
using System.Text;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Closing this handle also closes the gateway and tunnel on unexpected GUI exit.
sealed class SharingJob:IDisposable {
 [StructLayout(LayoutKind.Sequential)]struct Basic {
  public long processTime,jobTime; public uint flags; public UIntPtr min,max; public uint active;
  public UIntPtr affinity;public uint priority,scheduling;
 }
 [StructLayout(LayoutKind.Sequential)]struct Limits {
  public Basic basic; public ulong read,write,other,reads,writes,others;
  public UIntPtr processMemory,jobMemory,peakProcess,peakJob;
 }
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateJobObject(IntPtr s,string name);
 [DllImport("kernel32.dll")]static extern bool SetInformationJobObject(IntPtr h,int id,ref Limits v,int size);
 [DllImport("kernel32.dll")]static extern bool AssignProcessToJobObject(IntPtr h,IntPtr p);
 [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
 IntPtr h;
 public SharingJob(){
  h=CreateJobObject(IntPtr.Zero,null);
  var v=new Limits();v.basic.flags=0x2000;
  if(h==IntPtr.Zero||!SetInformationJobObject(h,9,ref v,Marshal.SizeOf(typeof(Limits)))){Dispose();throw new IOException();}
 }
 public void Attach(Process p){if(!AssignProcessToJobObject(h,p.Handle))throw new IOException();}
 public void Dispose(){if(h!=IntPtr.Zero){CloseHandle(h);h=IntPtr.Zero;}}
}

// The encrypted profile holds the explicit automatic policy, never a meeting list.
sealed class SharePrefs {
#if TEST
 public static readonly string TestRoot=Path.Combine(Path.GetDirectoryName(Meeting.Root),"RemoteTest-"+System.Diagnostics.Process.GetCurrentProcess().Id);
 public static readonly string Folder=Path.Combine(TestRoot,"SpokenMark","RemoteShare");
#else
 public static readonly string Folder=Path.Combine(Path.GetDirectoryName(Meeting.Root),"RemoteShare");
#endif
 static string Profile {get{return Path.Combine(Folder,"profile.dat");}}
 public static string Receipt {get{return Path.Combine(Folder,"endpoint.txt");}}
 static byte[] entropy=Encoding.UTF8.GetBytes("SpokenMark.Remote.1");
 public string key="",origin="",saved="",labels="";
 public bool Fixed {get{return origin!="";}}
 public bool autoAll;
 public bool Automatic {get{return Fixed&&autoAll;}}
 public string Hash {
  get{using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(Encoding.ASCII.GetBytes(key))).Replace("-","").ToLowerInvariant();}
 }
 public void EnsureKey(){
  if(key!="")return;
  var bytes=new byte[32];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);
  key=Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');Save();
 }
 bool Valid(string address){
  return Regex.IsMatch(key,@"\A[\w-]{43}\z")&&Regex.IsMatch(address,@"\Ahttps://(?:spokenmark|echolocal)-"+Hash.Substring(0,16)+@"\.[a-z0-9-]{1,63}\.workers\.dev\z");
 }
 public bool Import(){
  if(Fixed||key==""||!File.Exists(Receipt))return false;
  if(!Meeting.Normal(Receipt)||new FileInfo(Receipt).Length>256)throw new IOException();
  var address=File.ReadAllText(Receipt).Trim();
  if(!Valid(address))throw new IOException();
  origin=address;saved=labels="";autoAll=false;Save();return true;
 }
 public static SharePrefs Read(){
  var p=new SharePrefs();
  if(!Directory.Exists(Folder))return p;
  if(!Meeting.Normal(Folder))throw new IOException();
  if(!File.Exists(Profile))return p;
  if(!Meeting.Normal(Profile)||new FileInfo(Profile).Length>262144)throw new IOException();
  byte[] ciphertext=File.ReadAllBytes(Profile),bytes;
  try{bytes=ProtectedData.Unprotect(ciphertext,entropy,DataProtectionScope.CurrentUser);}
  catch(CryptographicException){
   // Import the pre-rename DPAPI format without changing the user or issuer.
   bytes=ProtectedData.Unprotect(ciphertext,Encoding.UTF8.GetBytes("EchoLocal.Remote.1"),DataProtectionScope.CurrentUser);
  }
  var d=Json.Parse(Encoding.UTF8.GetString(bytes));p.key=d.Str("key");p.origin=d.Str("origin");
  if(p.Fixed&&!p.Valid(p.origin))throw new IOException();
  p.labels=d.Str("labels");p.saved=d.Str("saved");
  p.autoAll=p.Fixed&&d.ContainsKey("autoAll")&&Object.Equals(d["autoAll"],true);
  p.Import();return p;
 }
 public void Save(){
  Directory.CreateDirectory(Folder);
  if(!Meeting.Normal(Folder)||File.Exists(Profile)&&!Meeting.Normal(Profile))throw new IOException();
  var data=Json.Write(new{key,origin,saved,labels,autoAll=Automatic});
  byte[] bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(data),entropy,DataProtectionScope.CurrentUser);
  if(bytes.Length>262144)throw new IOException();
  var tmp=Path.Combine(Folder,Guid.NewGuid().ToString("N")+".tmp");
  try{
   using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(bytes,0,bytes.Length);f.Flush(true);}
   if(File.Exists(Profile))File.Replace(tmp,Profile,null);else File.Move(tmp,Profile);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
}

class RemoteWindow:Window {
 const string SetupIntro="SpokenMark ouvrira Cloudflare et publiera un relais vide sur ton compte. Choisis Workers Free. Sans configuration, l’adresse change à chaque partage.";
 const string SetupTitle="Garder la même adresse MCP";
 const string SetupButton="Configurer l’URL fixe";
 CheckedListBox selection;
 Label codeTitle,status,summary,expiry,hint,pairing,mode,intro,setupTitle,closed;
 ComboBox accounts;
 string setupStep="",setupResult="",providerUrl="";
 bool cancelling,closeAfterSetup,cleanupWarning;
 DateTime cancelUntil;
 TextBox url,pin;
 Button start,copyUrl,copyCode,clear,refresh,configure,forget,hideShare;
 readonly System.Threading.EventWaitHandle restoreSignal;
 NotifyIcon shareTray;
 Icon shareIcon;
 ContextMenuStrip shareMenu;
 ToolStripItem menuStatus,menuStop;
 bool ending,background,notified,hiddenLaunch;
 Switch automatic;
 Label subtitle,privacy;
 bool Continuous {get{return prefs!=null&&prefs.Automatic;}}
 DateTime retryAt=DateTime.MaxValue,nextList=DateTime.MinValue,launched;
 int retrySeconds=5;
 Sheet setup,details;
 List<Meeting> choices=new List<Meeting>();
 readonly HashSet<string> uncheckedHere=new HashSet<string>(StringComparer.Ordinal);
 Process node,owner,installer;
 SharingJob job,setupJob;
 SharePrefs prefs;
 Timer clock=new Timer();
 DateTime end;
 bool ready,loading,discoveryFailed;
#if TEST
 bool testing;
 int testPages;
#endif
 static string home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"MCP","Remote");
 public RemoteWindow(Process parent,System.Threading.EventWaitHandle restore=null){
  owner=parent;restoreSignal=restore;
  Text="SpokenMark   ·   Partage distant";ClientSize=new Size(762,594);MinimizeBox=true;
  Ui.Mark(this,25,13,36);
  Ui.Text(this,"Partager avec Claude ou ChatGPT",73,10,664,42,18,true);
  subtitle=Ui.Text(this,"",25,52,704,26,10);
  automatic=Ui.Put(this,new Switch{Text="Partage automatique",AutoCheck=false,AccessibleName="Partage automatique"},485,44,253,38);
  automatic.Click+=delegate{if(Continuous)UserStop();else EnableAutomatic();};
  var card=Ui.Put(this,new Sheet(),24,92,714,187);
  summary=Ui.Text(card,"",15,10,398,30,11,true);
  clear=Ui.Action(card,"Tout décocher",419,9,147,34,delegate{if(Continuous){using(var a=new Access())a.ShowDialog(this);LoadMeetings();}else ToggleAll();});
  refresh=Ui.Action(card,"Actualiser",576,9,120,34,LoadMeetings);
  selection=Ui.Put(card,new CheckedListBox{CheckOnClick=true,IntegralHeight=false,BorderStyle=BorderStyle.None,AccessibleName="Réunions à partager",Font=Ui.Face(11)},19,53,673,122);
  selection.ItemCheck+=delegate(object o,ItemCheckEventArgs e){
   if(!loading&&(node!=null||Continuous)){e.NewValue=e.CurrentValue;return;}
   if(loading)return;
   string id=choices[e.Index].id;
   if(e.NewValue==CheckState.Checked)uncheckedHere.Remove(id);else uncheckedHere.Add(id);
   if(IsHandleCreated)BeginInvoke(new Action(UpdateSelection));
  };
  setup=Ui.Put(this,new Sheet(),24,292,714,133);
  setupTitle=Ui.Text(setup,SetupTitle,16,8,675,35,11,true);
  intro=Ui.Text(setup,SetupIntro,16,42,437,80,9.7f);
  accounts=Ui.Put(setup,new ComboBox{Visible=false,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Compte Cloudflare",Font=Ui.Face(10)},16,57,434,34);
  accounts.SelectedIndexChanged+=delegate{if(installer!=null&&setupStep=="choose"&&!cancelling)configure.Enabled=accounts.SelectedIndex>=0;};
  configure=Ui.Action(setup,SetupButton,474,49,222,44,Setup);
  details=Ui.Put(this,new Sheet(),24,292,714,133);
  closed=Ui.Text(details,"Adresse fixe enregistrée   ·   Partage arrêté",16,8,675,35,11,true);
  mode=Ui.Text(details,"Adresse MCP",16,10,137,35,10,true);
  url=new TextBox{ReadOnly=true,BackColor=Color.White,Font=Ui.Face(9.4f),AccessibleName="Adresse MCP"};
  Ui.Hint(url,"Vérification en cours…");Ui.Field(details,url,155,10,418,35,Ui.LT);
  copyUrl=Ui.Action(details,"Copier",583,10,114,35,()=>Copy(url));
  codeTitle=Ui.Text(details,"Code unique",16,52,137,35,10,true);
  pin=new TextBox{ReadOnly=true,BackColor=Color.White,UseSystemPasswordChar=true,Font=Ui.Face(),AccessibleName="Code de validation OAuth"};
  Ui.Field(details,pin,155,52,418,35,Ui.LT);
  copyCode=Ui.Action(details,"Copier",583,52,114,35,()=>Copy(pin));
  hint=Ui.Text(details,"Choisis OAuth et l’inscription automatique (DCR). Colle le code uniquement sur la page SpokenMark.",16,91,680,33,9.4f);
  pairing=Ui.Text(details,"",16,51,432,65,10);
  forget=Ui.Action(details,"Révoquer les accès",474,63,222,40,Forget);
  privacy=Ui.Text(this,"",25,434,710,52,9.8f);
  status=Ui.Text(this,"",24,489,466,49,10,true);
  expiry=Ui.Text(this,"",24,539,470,34,9.4f);
  hideShare=Ui.Action(this,"Masquer",410,503,117,50,HideShare);
  start=Ui.Action(this,"Partager",497,503,241,50,Toggle,true);
  try{prefs=SharePrefs.Read();LoadMeetings();}
  catch{prefs=new SharePrefs();LoadMeetings();status.Text="Profil de partage illisible. Aucune connexion restaurée.";configure.Enabled=start.Enabled=clear.Enabled=refresh.Enabled=selection.Enabled=false;}
  Shown+=delegate{if(Continuous&&node==null&&retryAt==DateTime.MaxValue)Start();};
  clock.Interval=1000;clock.Tick+=delegate{Tick();};clock.Start();
  FormClosing+=delegate(object sender,FormClosingEventArgs e){
   if(installer!=null&&e.CloseReason==CloseReason.UserClosing){
    e.Cancel=true;closeAfterSetup=true;CancelSetup();return;
   }
   // WinForms labels a direct WM_CLOSE (including CloseMainWindow) as
   // TaskManagerClosing. Only a visible window can be sent to the tray.
   bool windowClose=e.CloseReason==CloseReason.UserClosing||e.CloseReason==CloseReason.TaskManagerClosing;
   if(windowClose&&Visible&&!ending&&(Continuous||node!=null&&DateTime.UtcNow<end&&!node.HasExited)){
    e.Cancel=true;HideShare();return;
   }
   ending=true;
   Stop("Partage arrêté.");
  };
  Disposed+=delegate{clock.Dispose();Stop("");ReleaseInstaller();if(owner!=null)owner.Dispose();};
 }
 [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr h);
 static Icon LinkIcon(){
  using(var b=new Bitmap(32,32))
  using(var g=Graphics.FromImage(b))
  using(var brush=new SolidBrush(Color.FromArgb(32,91,188)))
  using(var pen=new Pen(Color.White,3)){
   g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   g.FillEllipse(brush,0,0,32,32);
   g.DrawLines(pen,new[]{new Point(22,8),new Point(9,16),new Point(22,24)});
   foreach(var p in new[]{new Point(22,8),new Point(9,16),new Point(22,24)})g.FillEllipse(Brushes.White,p.X-4,p.Y-4,8,8);
   var handle=b.GetHicon();
   try{return (Icon)Icon.FromHandle(handle).Clone();}finally{DestroyIcon(handle);}
  }
 }
 void ShowShareTray(){
  if(shareTray!=null)return;
  shareIcon=LinkIcon();shareMenu=new ContextMenuStrip();
  menuStatus=shareMenu.Items.Add("");menuStatus.Enabled=false;
  shareMenu.Items.Add("Afficher le partage",null,delegate{RestoreShare();});
  shareMenu.Items.Add(new ToolStripSeparator());
  menuStop=shareMenu.Items.Add("Arrêter le partage",null,delegate{UserStop();});
  shareTray=new NotifyIcon{Icon=shareIcon,ContextMenuStrip=shareMenu};
  shareTray.MouseClick+=delegate(object s,MouseEventArgs e){if(e.Button==MouseButtons.Left)RestoreShare();};
  shareTray.BalloonTipClicked+=delegate{RestoreShare();};
  RefreshShareTray();
#if !TEST
  shareTray.Visible=true;
#endif
 }
 void RefreshShareTray(){
  if(shareTray==null)return;
  if(Continuous){
   menuStatus.Text=ready?"Partage automatique   ·   Lecture seule":node!=null?"Connexion en cours…":"Reconnexion automatique…";
   menuStop.Text="Arrêter le partage";
   shareTray.Text=ready?"SpokenMark   ·   Partage automatique actif":"SpokenMark   ·   Reconnexion automatique";
   return;
  }
  var n=selection.CheckedItems.Count;
  var when=end.ToLocalTime().ToString("HH:mm");
  menuStatus.Text=ready?n+(n==1?" réunion":" réunions")+"   ·   Fin à "+when:"Connexion en cours…";
  menuStop.Text=ready?"Arrêter le partage":"Annuler le partage";
  shareTray.Text=ready?"SpokenMark   ·   Partage actif jusqu’à "+when:"SpokenMark   ·   Connexion en cours";
 }
 void ReleaseShareTray(){
  if(shareTray!=null){shareTray.Visible=false;shareTray.Dispose();shareTray=null;}
  if(shareMenu!=null){shareMenu.Dispose();shareMenu=null;menuStatus=menuStop=null;}
  if(shareIcon!=null){shareIcon.Dispose();shareIcon=null;}
 }
 void HideShare(){
  if(ending||(!Continuous&&node==null)||shareTray==null)return;
  background=true;
  Hide();
  if(!notified&&!Continuous){
   notified=true;
#if !TEST
   try{shareTray.ShowBalloonTip(4000,"SpokenMark   ·   Partage en arrière-plan",
    "Fin à "+end.ToLocalTime().ToString("HH:mm")+". Clic droit sur l’icône bleue pour arrêter.",ToolTipIcon.Info);}catch{}
#endif
  }
 }
 void RestoreShare(){
  if(ending||IsDisposed||Disposing)return;
  if(!Continuous&&node!=null&&(node.HasExited||DateTime.UtcNow>=end)){EndShare();return;}
  if(Continuous)LoadMeetings();
  background=false;
  if(!Visible)Show();
  if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
  BringToFront();Activate();
 }
 public bool ArmBackground(){
  if(!Continuous)return false;
  hiddenLaunch=background=true;
  return true;
 }
 protected override void SetVisibleCore(bool visible){
  if(visible&&hiddenLaunch){
   hiddenLaunch=false;
   if(!IsHandleCreated)CreateHandle();
   base.SetVisibleCore(false);
   BeginInvoke(new Action(delegate{if(!ending&&Continuous&&node==null)Start();}));
   return;
  }
  base.SetVisibleCore(visible);
 }
 void EnableAutomatic(){
  if(!prefs.Fixed||installer!=null||node!=null||Continuous||ending)return;
  if(selection.CheckedItems.Count!=choices.Count&&!Ui.Confirm(this,"Partager toutes les transcriptions ?","Les cases décochées ici seront incluses. Seules les exclusions enregistrées dans Accès MCP resteront privées.","Activer"))return;
  prefs.autoAll=true;
  try{prefs.Save();}catch{prefs.autoAll=false;status.Text="Activation impossible. Vérifie ton profil Windows.";return;}
  uncheckedHere.Clear();LoadMeetings();Start();
 }
 void UserStop(){
  if(Continuous){
   prefs.autoAll=false;
   try{prefs.Save();}
   catch{
    retryAt=DateTime.MaxValue;background=false;
    Stop("Arrêt local uniquement. Réessaie de désactiver la reprise.");
    Ui.Alert(this,"La connexion est coupée, mais la préférence n’a pas pu être enregistrée. Le partage peut reprendre au prochain démarrage. Vérifie les droits du profil Windows.","Arrêt automatique non enregistré");
    EndShare();
    return;
   }
  }
  EndShare();
 }
 void EndShare(){
  if(ending||IsDisposed)return;
  ending=true;Close();
 }
 void Copy(TextBox box){
  if(box.Text.Length==0||!ready||node==null||node.HasExited||DateTime.UtcNow>=end)return;
  try{Clipboard.SetText(box.Text);status.Text=box==url?"URL copiée. Laisse le partage actif pendant la connexion.":"Code copié. Utilise-le uniquement sur l’adresse ci-dessus.";}
  catch{status.Text="Presse-papiers occupé. Réessaie.";}
 }
 string[] Selected(){return selection.CheckedIndices.Cast<int>().Select(i=>choices[i].id).ToArray();}
 void ToggleAll(){
  if(node!=null||installer!=null)return;
  bool check=selection.CheckedItems.Count==0;
  loading=true;
  selection.BeginUpdate();
  try{
   for(int i=0;i<choices.Count;i++){
    if(check)uncheckedHere.Remove(choices[i].id);else uncheckedHere.Add(choices[i].id);
    selection.SetItemChecked(i,check);
   }
  }finally{selection.EndUpdate();loading=false;UpdateSelection();}
 }
 void LoadMeetings(){
  if(node!=null&&!Continuous)return;
  nextList=DateTime.UtcNow.AddSeconds(20);
  loading=true;selection.BeginUpdate();
  try{
   choices=Meeting.List().Where(Meeting.CanShare).ToList();
   int first=selection.IsHandleCreated?selection.TopIndex:0;
   selection.Items.Clear();
   foreach(var m in choices)selection.Items.Add(m.app+"     ·     "+m.date.ToString("dddd dd MMMM yyyy     ·     HH:mm:ss",System.Globalization.CultureInfo.GetCultureInfo("fr-FR")),!uncheckedHere.Contains(m.id));
   if(first>=0&&first<choices.Count)selection.TopIndex=first;
   if(!Continuous)status.Text=choices.Count==0?"Aucune transcription terminée et accessible.":"Vérifie la sélection avant de la partager.";
  }catch{selection.Items.Clear();choices.Clear();status.Text="Impossible de charger les réunions.";}
  finally{selection.EndUpdate();loading=false;UpdateSelection();}
 }
 void UpdateSelection(){
  if(IsDisposed)return;
  int n=selection.CheckedItems.Count;
  bool active=node!=null||Continuous,editing=!active&&installer==null;
  automatic.Visible=prefs.Fixed;
  automatic.Checked=Continuous;automatic.Enabled=prefs.Fixed&&(editing||Continuous);
  subtitle.Width=automatic.Left-subtitle.Left-4;
  subtitle.Text=Continuous?"Lecture seule   ·   Toutes les transcriptions terminées":"Lecture seule   ·   Session manuelle d’une heure";
  privacy.Text=Continuous?"Les services autorisés peuvent lire les transcriptions actuelles et futures via Cloudflare, sauf exclusions MCP. Arrêter le partage désactive la reprise automatique.":prefs.Fixed?"Le mode automatique inclut les transcriptions actuelles et futures, sauf exclusions MCP. Les textes consultés quittent le PC. Audio et notes restent privés.":"Les services autorisés pourront lire les textes cochés via Cloudflare. Audio et notes restent sur ce PC. La croix masque la fenêtre et laisse le partage actif.";
  hideShare.Visible=active;
  double scale=ClientSize.Width/762.0;
  start.SetBounds((int)Math.Round((active?538:497)*scale),hideShare.Top,(int)Math.Round((active?200:241)*scale),hideShare.Height);
  status.Width=(int)Math.Round((active?376:466)*scale);expiry.Width=(int)Math.Round((active?380:470)*scale);
  summary.Text=Continuous?n+(n==1?" transcription accessible":" transcriptions accessibles"):n==0?"Choisir les réunions":n+(n>1?" réunions sélectionnées":" réunion sélectionnée");
  start.Enabled=active||editing&&n>0&&n<=256;
  selection.Enabled=editing;refresh.Enabled=editing||Continuous;
  if(installer==null)configure.Enabled=editing;
  clear.Enabled=Continuous||editing&&choices.Count>0;
  clear.Text=Continuous?"Accès MCP":n==0?"Tout cocher":"Tout décocher";
  setup.Visible=!prefs.Fixed&&!active;details.Visible=prefs.Fixed||active;
  copyCode.Enabled=ready&&pin.Text!="";
  mode.Text=prefs.Fixed?"URL fixe":"URL temporaire";
  closed.Visible=prefs.Fixed&&!active;
  mode.Visible=url.Parent.Visible=copyUrl.Visible=active;
  if(!ready)url.Clear();
  copyUrl.Enabled=active&&ready&&url.Text!="";
  url.Enabled=pin.Parent.Enabled=active&&ready;
  hint.Visible=codeTitle.Visible=pin.Parent.Visible=copyCode.Visible=active;
  pairing.Visible=!active&&prefs.Fixed;
  pairing.Width=prefs.labels==""?673:432;
  pairing.Text=prefs.labels==""?"Clique sur Partager pour activer OAuth et afficher l’URL à copier dans ChatGPT ou Claude. La session peut rester en arrière-plan.":"Clique sur Partager pour activer OAuth. Accès autorisé pour "+prefs.labels+".";
  forget.Visible=!active&&prefs.Fixed&&prefs.labels!="";
  forget.Enabled=editing&&prefs.saved!="";
  start.Text=active?(ready||Continuous?"Arrêter le partage":"Annuler"):n==0?"Partager":"Partager "+n+(n>1?" réunions":" réunion");
  start.BackColor=active?Ui.Red:Ui.Teal;
  if(installer!=null){
   start.Text=cancelling?"Annulation…":"Annuler la configuration";
   start.Enabled=!cancelling&&setupStep!="cleanup"&&setupStep!="end";
   start.BackColor=Color.White;start.ForeColor=Ui.Ink;
  }else start.ForeColor=Color.White;
  if(!active){
   expiry.Text=installer!=null?"Aucun partage pendant la configuration.":prefs.Fixed?"Adresse fixe   ·   Accès fermé":"Adresse temporaire   ·   Accès fermé";
   if(n>256)status.Text="Sélectionne 256 réunions au maximum.";
   else if(status.Text=="Sélectionne 256 réunions au maximum.")status.Text="Vérifie la sélection avant de la partager.";
  }
 }
 void Forget(){
  if(node!=null||installer!=null)return;
  if(!Ui.Confirm(this,"Déconnecter Claude et ChatGPT ?","L’adresse fixe et ta sélection seront conservées. Un nouveau code sera nécessaire pour autoriser à nouveau ces services.","Déconnecter"))return;
  Revoke();
 }
 void Revoke(){
  var saved=prefs.saved;var labels=prefs.labels;
  try{prefs.saved=prefs.labels="";prefs.Save();status.Text="Accès révoqués. Un nouveau code sera nécessaire.";}
  catch{prefs.saved=saved;prefs.labels=labels;status.Text="Échec de la révocation. Ne relance pas le partage.";}
  UpdateSelection();
 }
 static ProcessStartInfo Node(string args){
  var psi=new ProcessStartInfo(Path.Combine(home,"node.exe"),args){WorkingDirectory=home,UseShellExecute=false};
  foreach(var key in new[]{"NODE_OPTIONS","NODE_PATH","NODE_EXTRA_CA_CERTS","NODE_DEBUG","NODE_REDIRECT_WARNINGS","NODE_COMPILE_CACHE"})psi.EnvironmentVariables.Remove(key);
  return psi;
 }
 void Setup(){
  if(node!=null||prefs.Fixed)return;
  if(installer!=null){
   if(cancelling)return;
   if(setupStep=="browser"){OpenProvider();return;}
   int choice=setupStep=="domain"?0:setupStep=="choose"?accounts.SelectedIndex:-1;
   if(choice<0)return;
   configure.Enabled=accounts.Enabled=false;
   try{installer.StandardInput.WriteLine(choice);installer.StandardInput.Flush();}
   catch{CancelSetup();}
   return;
  }
  try{
   prefs.EnsureKey();
   cancelling=closeAfterSetup=cleanupWarning=setupOutputEnded=false;
   setupResult=providerUrl="";
   var psi=Node("setup.cjs "+prefs.Hash);
   psi.EnvironmentVariables["SPOKENMARK_PROFILE"]=SharePrefs.Folder;
   psi.CreateNoWindow=psi.RedirectStandardInput=psi.RedirectStandardOutput=psi.RedirectStandardError=true;
   psi.StandardOutputEncoding=Encoding.UTF8;
#if TEST
   if(testing){
    psi.Arguments="setup-tests.cjs --ui "+prefs.Hash;
    psi.EnvironmentVariables["LOCALAPPDATA"]=SharePrefs.TestRoot;
   }
#endif
   setupJob=new SharingJob();
   var child=Process.Start(psi);installer=child;
   setupJob.Attach(child);
   child.OutputDataReceived+=delegate(object o,DataReceivedEventArgs e){
    try{BeginInvoke(new Action(delegate{
     if(installer!=child||IsDisposed)return;
     if(e.Data==null){setupOutputEnded=true;return;}
     try{if(e.Data.Length>131072)throw new IOException();SetupMessage(e.Data);}
     catch{CancelSetup();}
    }));}catch(InvalidOperationException){}
   };
   child.BeginOutputReadLine();child.BeginErrorReadLine();
   SetupMessage("{\"kind\":\"prepare\"}");
   child.StandardInput.WriteLine("start");child.StandardInput.Flush();
  }catch{
   ReleaseInstaller();ResetSetup();UpdateSelection();
   status.Text="Configuration impossible. Vérifie le dossier MCP\\Remote.";
  }
 }
 bool setupOutputEnded;
 void SetupMessage(string line){
  var e=Json.Parse(line);string kind=e.Str("kind");
  if(kind=="warning"){cleanupWarning=true;return;}
  if(kind=="end"){setupResult=e.Str("result");setupStep=kind;return;}
  if(cancelling)return;
  setupStep=kind;
  providerUrl="";
  accounts.Visible=false;intro.Visible=true;
  configure.Enabled=false;configure.Text="En cours…";
  status.Text="Configuration de l’adresse fixe";
  switch(kind){
   case "prepare":
    setupTitle.Text="1 sur 3   ·   Préparation";
    intro.Text="Installation temporaire de l’outil Cloudflare. La première préparation peut prendre quelques minutes.";
    break;
   case "login":
    setupTitle.Text="2 sur 3   ·   Connexion à Cloudflare";
    intro.Text="Ouverture de la page de connexion dans ton navigateur…";break;
   case "browser":
    setupTitle.Text="2 sur 3   ·   Connexion à Cloudflare";
    intro.Text="Autorise Wrangler dans ton navigateur. SpokenMark reprendra automatiquement après ta connexion.";
    providerUrl=e.Str("url");
    if(!Regex.IsMatch(providerUrl,@"\Ahttps://dash\.cloudflare\.com/oauth2/auth\?[A-Za-z0-9._~%+=&-]+\z")||providerUrl.Length>4096)throw new IOException();
    configure.Text="Rouvrir Cloudflare";configure.Enabled=true;OpenProvider();break;
   case "accounts":
    setupTitle.Text="2 sur 3   ·   Connexion à Cloudflare";
    intro.Text="Recherche des comptes Cloudflare disponibles…";break;
   case "choose":
    setupTitle.Text="2 sur 3   ·   Choisis ton compte Workers Free";
    intro.Visible=false;accounts.Items.Clear();
    var items=e["items"] as object[];
    if(items==null||items.Length<2)throw new IOException();
    foreach(var item in items)accounts.Items.Add((string)item);
    accounts.SelectedIndex=-1;accounts.Visible=accounts.Enabled=true;
    configure.Text="Utiliser ce compte";accounts.Focus();break;
   case "domain":
    setupTitle.Text="3 sur 3   ·   Réserve ton sous-domaine gratuit";
    intro.Text="Choisis un nom disponible sur la page Cloudflare. Une fois le nom réservé, clique sur Continuer.";
    providerUrl=e.Str("url");
    if(!Regex.IsMatch(providerUrl,@"\Ahttps://dash\.cloudflare\.com/[a-fA-F0-9]{32}/workers/onboarding\z"))throw new IOException();
    configure.Text="Continuer";configure.Enabled=true;OpenProvider();break;
   case "deploy":
    setupTitle.Text="3 sur 3   ·   Création de l’adresse";
    intro.Text="Cloudflare prépare ton relais. Les réunions restent sur ce PC.";break;
   case "cleanup":
    setupTitle.Text="Fin de la configuration";
    intro.Text="Déconnexion de Wrangler et suppression des fichiers temporaires…";break;
   default:throw new IOException();
  }
  UpdateSelection();
 }
 void OpenProvider(){
#if TEST
  if(testing){testPages++;return;}
#endif
  try{using(var browser=Process.Start(new ProcessStartInfo(providerUrl){UseShellExecute=true})){}}
  catch{status.Text="Ouverture impossible. Vérifie ton navigateur par défaut.";}
 }
 void CancelSetup(){
  if(installer==null||cancelling)return;
  cancelling=true;cancelUntil=DateTime.UtcNow.AddSeconds(35);
  accounts.Visible=configure.Enabled=false;
  intro.Visible=true;intro.Text="Fermeture de la connexion et nettoyage des fichiers temporaires…";
  setupTitle.Text="Fermeture de l’assistant";status.Text="Aucune réunion partagée.";
  UpdateSelection();
  try{installer.StandardInput.WriteLine("cancel");installer.StandardInput.Flush();}catch{}
 }
 void ReleaseInstaller(){
  var old=installer;installer=null;
  if(setupJob!=null){setupJob.Dispose();setupJob=null;}
  if(old!=null){
   try{old.StandardInput.Close();if(!old.WaitForExit(400))old.Kill();}catch{}old.Dispose();
  }
 }
 void ResetSetup(){
  setupStep=providerUrl="";accounts.Items.Clear();accounts.Visible=false;
  intro.Visible=true;intro.Text=SetupIntro;setupTitle.Text=SetupTitle;
  configure.Text=SetupButton;
 }
 void FinishSetup(){
  bool interrupted=!installer.HasExited;
  ReleaseInstaller();ResetSetup();
  try{
   if(prefs.Import())status.Text="Adresse enregistrée. Lance ton premier partage.";
   else if(cancelling||setupResult=="cancel")status.Text="Configuration annulée. Aucune réunion partagée.";
   else{
    setupTitle.Text="Configuration à reprendre";
    configure.Text="Réessayer";
    status.Text="L’adresse fixe n’est pas encore activée.";
    switch(setupResult){
     case "npm":intro.Text="Installe Node.js avec npm dans son emplacement Windows standard, puis réessaie.";break;
     case "prepare":intro.Text="Téléchargement de Wrangler impossible. Vérifie la connexion Internet et l’espace disponible.";break;
     case "login":intro.Text="Cloudflare n’a pas confirmé la connexion. Réessaie et autorise Wrangler dans le navigateur.";break;
     case "accounts":intro.Text="Aucun compte disponible. Vérifie tes droits Cloudflare et ton accès à Workers.";break;
     case "deploy":intro.Text="Publication impossible. Vérifie les droits Workers et l’activation du sous-domaine workers.dev dans Cloudflare.";break;
     case "address":intro.Text="Adresse non reconnue. Vérifie le sous-domaine workers.dev du compte.";break;
     default:intro.Text="Vérifie le dossier MCP\\Remote et les droits de ton profil Windows, puis réessaie.";break;
    }
   }
  }catch{status.Text="Adresse non reconnue. Relance la configuration.";}
  if(interrupted||cleanupWarning)status.Text="Vérifie la déconnexion de Wrangler dans Cloudflare.";
  UpdateSelection();
  if(closeAfterSetup)Close();
 }


 void Toggle(){if(installer!=null)CancelSetup();else if(node!=null||Continuous)UserStop();else Start();}
 void Start(){
  if(ending||installer!=null||node!=null||!Continuous&&(selection.CheckedItems.Count==0||selection.CheckedItems.Count>256))return;
  retryAt=DateTime.MaxValue;launched=DateTime.UtcNow;
  try{
   var ids=Continuous?null:Selected();
   if(ids!=null&&ids.Any(id=>!Meeting.CanShare(Meeting.Get(id)))){LoadMeetings();status.Text="Une réunion a changé. Vérifie la liste.";return;}
   discoveryFailed=false;
   var psi=Node("gateway.cjs");
   psi.CreateNoWindow=psi.RedirectStandardInput=psi.RedirectStandardOutput=psi.RedirectStandardError=true;
#if TEST
   if(testing)psi.Arguments="test-entry.cjs";
#endif
   job=new SharingJob();var child=Process.Start(psi);node=child;
   job.Attach(child);
   child.OutputDataReceived+=delegate(object o,DataReceivedEventArgs e){
    if(e.Data==null||e.Data.Length>131072)return;
    try{BeginInvoke(new Action(delegate{if(node==child&&!IsDisposed)Receive(e.Data);}));}catch(InvalidOperationException){}
   };
   child.BeginOutputReadLine();child.BeginErrorReadLine();
   var config=prefs.Fixed?new{origin=prefs.origin,key=prefs.key,saved=prefs.saved}:null;
   child.StandardInput.WriteLine(Json.Write(new{meetings=ids,@fixed=config,automatic=Continuous}));child.StandardInput.Flush();
   end=Continuous?DateTime.MaxValue:DateTime.UtcNow.AddHours(1);
   ShowShareTray();RefreshShareTray();
   status.Text=prefs.Fixed?"Connexion à ton adresse fixe…":"Ouverture du tunnel HTTPS…";expiry.Text="En attente de Cloudflare";
   UpdateSelection();
  }catch{Stop("Démarrage impossible. Vérifie le dossier MCP\\Remote.");}
 }
 void Receive(string line){
  try{
   var data=Json.Parse(line);
   switch(data.Str("kind")){
    case "checking":
     status.Text="Vérification des paramètres OAuth…";expiry.Text="Attends la validation avant de connecter ChatGPT.";break;
    case "offline":
     discoveryFailed=true;break;
    case "ready":
     var address=data.Str("url");
     if(prefs.Fixed?address!=prefs.origin+"/mcp":!Regex.IsMatch(address,@"\Ahttps://[a-z0-9-]+\.trycloudflare\.com/mcp\z"))throw new IOException();
     if(Continuous!=Object.Equals(data.ContainsKey("automatic")?data["automatic"]:null,true))throw new IOException();
     ready=true;retrySeconds=5;url.Text=address;url.SelectionStart=0;
     RefreshShareTray();UpdateSelection();
     if(Continuous)expiry.Text="En continu   ·   Reprise au démarrage";
     status.Text=prefs.labels==""?"Partage actif   ·   OAuth vérifié":"Partage actif   ·   OAuth vérifié   ·   "+prefs.labels;break;
    case "pin":
     pin.Text=data.Str("pin");copyCode.Enabled=ready&&pin.Text!="";break;
    case "save":
     if(!prefs.Fixed)throw new IOException();
     prefs.saved=data.Str("state");prefs.labels=data.Str("labels");
     prefs.Save();break;
    case "connected":
     string label=data.Str("label");if(label!="Claude"&&label!="ChatGPT")return;
     status.Text=(prefs.Fixed?prefs.labels:label)+"   ·   Lecture autorisée";break;
   }
  }catch{Stop("Réponse invalide ou enregistrement du profil impossible.");}
 }
 void Tick(){
  if(owner!=null&&owner.HasExited&&!closeAfterSetup){EndShare();return;}
  if(installer!=null&&(installer.HasExited&&setupOutputEnded||cancelling&&DateTime.UtcNow>=cancelUntil)){FinishSetup();return;}
  if(restoreSignal!=null&&restoreSignal.WaitOne(0)){RestoreShare();if(ending)return;}
  if(ending)return;
  if(Continuous){
   if(Visible&&DateTime.UtcNow>=nextList)LoadMeetings();
   if(node==null){
    if(DateTime.UtcNow>=retryAt)Start();
    else if(Visible&&retryAt!=DateTime.MaxValue)expiry.Text="Nouvel essai dans "+Math.Max(1,(int)Math.Ceiling((retryAt-DateTime.UtcNow).TotalSeconds))+" s";
    return;
   }
   if(!ready&&DateTime.UtcNow>=launched.AddMinutes(3)){Stop("Connexion trop longue.");return;}
  }
  if(node==null)return;
  if(!Continuous&&DateTime.UtcNow>=end){EndShare();return;}
  if(node.HasExited){Stop(discoveryFailed?"Paramètres OAuth indisponibles. Relance le partage.":"Connexion interrompue. Vérifie le réseau et relance.");return;}
  if(ready&&Visible&&!Continuous)expiry.Text="Fin à "+end.ToLocalTime().ToString("HH:mm")+"   ·   Actif même en arrière-plan.";
 }
 void Stop(string message){
  var old=node;node=null;ready=false;
  if(job!=null){job.Dispose();job=null;}
  if(old!=null){
   try{old.StandardInput.Close();if(!old.WaitForExit(350))old.Kill();}catch{}old.Dispose();
  }
  if(Continuous&&!ending&&!IsDisposed&&!Disposing){
   retryAt=DateTime.UtcNow.AddSeconds(retrySeconds);retrySeconds=Math.Min(120,retrySeconds*2);
   pin.Clear();status.Text="Connexion interrompue   ·   Reprise automatique";
   expiry.Text="Nouvel essai à "+retryAt.ToLocalTime().ToString("HH:mm:ss");
   ShowShareTray();RefreshShareTray();UpdateSelection();return;
  }
  ReleaseShareTray();notified=false;
  if(IsDisposed||Disposing)return;
  if(background&&!ending){EndShare();return;}
  pin.Clear();status.Text=message;UpdateSelection();
 }
#if TEST
 [DllImport("user32.dll",EntryPoint="SendMessageW")]static extern IntPtr TestSend(IntPtr h,int id,IntPtr wparam,IntPtr lparam);
 async System.Threading.Tasks.Task TestNativeClose(bool systemMenu){
  using(var w=new RemoteWindow(null)){
   w.StartPosition=FormStartPosition.Manual;w.Location=new Point(-4000,-4000);w.testing=true;w.Show();
   CloseReason reason=CloseReason.None;
   w.FormClosing+=delegate(object sender,FormClosingEventArgs e){reason=e.CloseReason;};
   w.start.PerformClick();
   for(int i=0;i<120&&!w.ready;i++)await System.Threading.Tasks.Task.Delay(100);
   if(!w.ready)throw new Exception("Test native start");
   int original=w.node.Id;
   if(systemMenu)TestSend(w.Handle,0x112,(IntPtr)0xF060,IntPtr.Zero);
   else TestSend(w.Handle,0x10,IntPtr.Zero,IntPtr.Zero);
   await System.Threading.Tasks.Task.Delay(250);
   if(w.IsDisposed||w.Visible||w.node==null||w.node.HasExited||w.node.Id!=original||!w.background)throw new Exception((systemMenu?"SC_CLOSE":"WM_CLOSE")+" interrupted session "+reason);
   w.RestoreShare();
   if(!w.Visible||w.node.Id!=original)throw new Exception("Native restore");
   w.start.PerformClick();
   if(!w.IsDisposed||w.node!=null)throw new Exception("Native stop");
  }
 }
 async System.Threading.Tasks.Task TestBackground(){
  int original=node.Id;
  var ids=Selected();var until=end;string address=url.Text,code=pin.Text;
  if(shareTray==null||!hideShare.Visible||menuStop.Text!="Arrêter le partage")throw new Exception("Tray missing");
  Close();
  await System.Threading.Tasks.Task.Delay(250);
  if(IsDisposed||Visible||!background||!ready||node.Id!=original||node.HasExited)throw new Exception("Close interrupted sharing");
  var psi=new ProcessStartInfo(Application.ExecutablePath,"--restore-share-test "+Process.GetCurrentProcess().Id){UseShellExecute=false,CreateNoWindow=true};
  using(var signal=Process.Start(psi)){
   for(int i=0;i<100&&!Visible;i++)await System.Threading.Tasks.Task.Delay(100);
   if(!signal.WaitForExit(3000)||signal.ExitCode!=0)throw new Exception("Restore signal");
  }
  if(!Visible||background||!ready||node.Id!=original||node.HasExited||end!=until||url.Text!=address||pin.Text!=code||!Selected().SequenceEqual(ids))throw new Exception("Restore changed session");
  hideShare.PerformClick();
  if(Visible||!background)throw new Exception("Hide");
  shareMenu.Items[1].PerformClick();
  if(!Visible||node.Id!=original||end!=until)throw new Exception("Tray restore");
 }
 async System.Threading.Tasks.Task TestStop(string reason){
  using(var w=new RemoteWindow(null)){
   w.StartPosition=FormStartPosition.Manual;w.Location=new Point(-4000,-4000);w.testing=true;w.Show();
   w.start.PerformClick();
   if(reason=="duringStart")w.Close();
   for(int i=0;i<120&&!w.ready&&!w.IsDisposed;i++)await System.Threading.Tasks.Task.Delay(100);
   if(!w.ready||w.node==null)throw new Exception("Start "+reason);
   int original=w.node.Id;
   if(reason!="button"&&reason!="duringStart")w.Close();
   if(reason!="button"&&(w.Visible||!w.background))throw new Exception("Still visible "+reason);
   if(reason=="expire"){w.end=DateTime.UtcNow.AddSeconds(-1);w.Tick();}
   else if(reason=="disconnect"){w.node.StandardInput.Close();if(!w.node.WaitForExit(2500))throw new Exception("Shutdown");w.Tick();}
   else if(reason=="button")w.start.PerformClick();
   else w.menuStop.PerformClick();
   await System.Threading.Tasks.Task.Delay(350);
   if(!w.IsDisposed||w.node!=null||w.shareTray!=null||w.job!=null)throw new Exception("Leaked session "+reason);
   try{using(var child=Process.GetProcessById(original)){if(!child.HasExited)throw new Exception("Leaked gateway "+reason);}}catch(ArgumentException){}
  }
 }
 async System.Threading.Tasks.Task WaitForAuto(){
  for(int n=0;n<150&&!ready;n++)await System.Threading.Tasks.Task.Delay(100);
  if(!ready||node==null||node.HasExited||!Continuous||end!=DateTime.MaxValue||!automatic.Checked||shareTray==null)
   throw new Exception("Auto activation "+status.Text);
 }
 async System.Threading.Tasks.Task TestAutomatic(){
  using(var a=new RemoteWindow(null)){
   if(a.Continuous||a.ArmBackground())throw new Exception("Unexpected automatic default");
   a.testing=true;a.StartPosition=FormStartPosition.Manual;a.Location=new Point(-4000,-4000);a.Show();
   a.EnableAutomatic();await a.WaitForAuto();
   if(!SharePrefs.Read().Automatic||a.selection.Enabled||a.clear.Text!="Accès MCP")throw new Exception("Auto policy");
   using(var b=new Bitmap(a.Width,a.Height)){a.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));b.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"continuous.png"));}
   int original=a.node.Id;a.Close();
   a.launched=DateTime.UtcNow.AddHours(-2);a.Tick();
   if(a.Visible||a.node.Id!=original||a.notified)throw new Exception("Auto hide");
   a.EndShare();
  }
  using(var b=new RemoteWindow(null)){
   b.testing=true;b.StartPosition=FormStartPosition.Manual;b.Location=new Point(-4000,-4000);
   if(!b.ArmBackground())throw new Exception("Auto launch missing");
   int flashes=0;b.VisibleChanged+=delegate{if(b.Visible)flashes++;};
   b.Show();await b.WaitForAuto();
   int id=b.node.Id;b.node.StandardInput.Close();
   if(!b.node.WaitForExit(3000))throw new Exception("Auto simulated loss");
   b.Tick();
   if(b.node!=null||b.retryAt==DateTime.MaxValue||b.ready||b.pin.Text!=""||b.shareTray==null)throw new Exception("Retry missing");
   b.retryAt=DateTime.UtcNow.AddSeconds(-1);b.Tick();await b.WaitForAuto();
   if(b.node.Id==id||b.Visible||flashes!=0||b.notified)throw new Exception("Auto recovery");
   b.RestoreShare();if(!b.Visible||b.node==null)throw new Exception("Auto restore");
   b.HideShare();b.menuStop.PerformClick();
   if(!b.IsDisposed||b.node!=null||SharePrefs.Read().Automatic)throw new Exception("Auto persisted after stop");
  }
  using(var c=new RemoteWindow(null)){
   c.testing=true;c.StartPosition=FormStartPosition.Manual;c.Location=new Point(-4000,-4000);c.Show();
   c.EnableAutomatic();await c.WaitForAuto();
   c.node.StandardInput.Close();c.node.WaitForExit(3000);c.Tick();c.start.PerformClick();
   if(c.node!=null||!c.IsDisposed||SharePrefs.Read().Automatic)throw new Exception("Retry not cancelled");
  }
 }
 public async void RunRemoteTest(bool online){
  string path=AppDomain.CurrentDomain.BaseDirectory;
  try{
   if(!start.Enabled||selection.CheckedItems.Count!=2||choices.Count!=2||node!=null||start.Text!="Partager 2 réunions")throw new Exception("Initial selection");
   if(choices.Any(m=>!Meeting.CanShare(m)))throw new Exception("Eligibility");
   await TestNativeClose(true);await TestNativeClose(false);
   using(var b=new Bitmap(Width,Height)){DrawToBitmap(b,new Rectangle(0,0,Width,Height));b.Save(Path.Combine(path,"share.png"));}
   clear.PerformClick();refresh.PerformClick();
   if(selection.CheckedItems.Count!=0||start.Enabled||clear.Text!="Tout cocher")throw new Exception("Clear selection");
   clear.PerformClick();
   if(selection.CheckedItems.Count!=2||!start.Enabled)throw new Exception("Check all");
   testing=!online;selection.SetItemChecked(1,false);refresh.PerformClick();
   if(Selected().Length!=1||Selected()[0]!=choices[0].id)throw new Exception("Refresh lost manual choice");
   if(!start.Enabled)throw new Exception("Start unavailable");
   start.PerformClick();
   for(int i=0;i<1800&&node!=null&&url.Text=="";i++)await System.Threading.Tasks.Task.Delay(100);
   if(node==null||url.Text==""||pin.Text.Length==0||selection.Enabled)throw new Exception("Session failed "+status.Text);
   if(online){
    System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
    string health=Path.Combine(path,"test-network.txt");
    File.WriteAllText(health,"");
    bool ready=false;
    for(int n=0;n<6&&!ready;n++){
     try{
      var request=System.Net.WebRequest.CreateHttp(url.Text.Replace("/mcp","/.well-known/oauth-protected-resource/mcp"));
      request.AllowAutoRedirect=false;request.Timeout=6000;request.ReadWriteTimeout=6000;
      using(var response=await request.GetResponseAsync())using(var stream=new StreamReader(response.GetResponseStream())){
       if(Json.Parse(stream.ReadToEnd()).Str("resource")!=url.Text)throw new Exception("HTTPS discovery");
       ready=true;
      }
     }catch(System.Net.WebException ex){
      var reply=ex.Response as System.Net.HttpWebResponse;
      File.AppendAllText(health,(n+1)+" "+ex.Status+" "+(reply==null?"":reply.StatusCode+" "+reply.Server+" "+reply.ContentType)+"\r\n");
      if(reply!=null)reply.Dispose();
     }
     if(!ready)await System.Threading.Tasks.Task.Delay(3800);
    }
    if(!ready)throw new Exception("HTTPS not ready");
    File.AppendAllText(health,"TLS metadata OK\r\n");
    var probe=System.Net.WebRequest.CreateHttp(url.Text);
    probe.AllowAutoRedirect=false;probe.Method="POST";probe.ContentLength=0;probe.ContentType="application/json";
    try{using(var r=await probe.GetResponseAsync()){throw new Exception("Challenge missing");}}
    catch(System.Net.WebException ex){
     using(var r=ex.Response as System.Net.HttpWebResponse){
      if(r==null||r.StatusCode!=System.Net.HttpStatusCode.Unauthorized||!(r.Headers["WWW-Authenticate"]??"").Contains("resource_metadata"))throw;
     }
    }
    File.AppendAllText(health,"Public OAuth challenge OK\r\n");
    var psi=new ProcessStartInfo(Path.Combine(home,"node.exe"),"online-proof.cjs"){WorkingDirectory=home,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true};
    using(var proof=Process.Start(psi)){
     job.Attach(proof);
     proof.StandardInput.WriteLine(Json.Write(new{url=url.Text,pin=pin.Text}));proof.StandardInput.Close();
     string outcome=await proof.StandardOutput.ReadToEndAsync();proof.WaitForExit();
     File.AppendAllText(health,outcome+"\r\n");
     if(proof.ExitCode!=0)throw new Exception("Test OAuth HTTPS");
    }
   }
   int pid=node.Id;Stop("Fin de test");
   await System.Threading.Tasks.Task.Delay(1300);
   try{using(var prior=Process.GetProcessById(pid)){if(!prior.HasExited)throw new Exception("Still running");}}catch(ArgumentException){}
   if(node!=null||pin.Text!=""||url.Text!=""||!start.Enabled)throw new Exception("Stop failed");
   testing=true;
   configure.PerformClick();
   if(installer==null||!installer.StartInfo.CreateNoWindow||!installer.StartInfo.RedirectStandardInput||node!=null)throw new Exception("Silent setup");
   for(int i=0;i<200&&installer!=null&&setupStep!="browser";i++)await System.Threading.Tasks.Task.Delay(30);
   if(setupStep!="browser"||testPages!=1||selection.Enabled)throw new Exception("Login "+status.Text+" "+setupStep);
   using(var b=new Bitmap(Width,Height)){DrawToBitmap(b,new Rectangle(0,0,Width,Height));b.Save(Path.Combine(path,"silent.png"));}
   start.PerformClick();
   for(int i=0;i<200&&installer!=null;i++)await System.Threading.Tasks.Task.Delay(50);
   if(installer!=null||prefs.Fixed||node!=null||!configure.Enabled||!start.Enabled)throw new Exception("Setup cancel");
   configure.PerformClick();
   for(int i=0;i<200&&installer!=null&&setupStep!="choose";i++)await System.Threading.Tasks.Task.Delay(50);
   if(setupStep!="choose"||accounts.Items.Count!=2||configure.Enabled||!accounts.Visible)throw new Exception("Account picker "+setupStep);
   accounts.SelectedIndex=1;configure.PerformClick();
   for(int i=0;i<200&&installer!=null&&setupStep!="domain";i++)await System.Threading.Tasks.Task.Delay(50);
   if(setupStep!="domain"||testPages!=3||!configure.Enabled)throw new Exception("Onboarding "+setupStep);
   configure.PerformClick();
   for(int i=0;i<200&&installer!=null;i++)await System.Threading.Tasks.Task.Delay(50);
   if(installer!=null||setupResult!="done"||!prefs.Fixed||node!=null||!start.Enabled)throw new Exception("Receipt "+setupResult+" "+status.Text);
   if(copyUrl.Enabled||url.Text!=""||!closed.Visible||!pairing.Text.Contains("activer OAuth"))throw new Exception("Initial offline guidance");
   using(var b=new Bitmap(Width,Height)){DrawToBitmap(b,new Rectangle(0,0,Width,Height));b.Save(Path.Combine(path,"inactive.png"));}
   var restored=SharePrefs.Read();
   restored.EnsureKey();
   if(Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(SharePrefs.Folder,"profile.dat"))).Contains(restored.key))throw new Exception("Protection");
   string testOrigin="https://spokenmark-"+restored.Hash.Substring(0,16)+".demo.workers.dev";
   prefs=SharePrefs.Read();if(!prefs.Fixed||prefs.origin!=testOrigin)throw new Exception("Import");
   prefs.saved=Json.Write(new{issuer=testOrigin,v=1,known=new object[0]});prefs.labels="Claude";prefs.Save();
   var legacy=Json.Write(new{prefs.key,prefs.origin,prefs.saved,prefs.labels,ids=choices[0].id});
   File.WriteAllBytes(Path.Combine(SharePrefs.Folder,"profile.dat"),ProtectedData.Protect(Encoding.UTF8.GetBytes(legacy),Encoding.UTF8.GetBytes("SpokenMark.Remote.1"),DataProtectionScope.CurrentUser));
   using(var reopened=new RemoteWindow(null)){
    reopened.StartPosition=FormStartPosition.Manual;reopened.Location=new Point(-4000,-4000);reopened.Show();
    if(reopened.selection.CheckedItems.Count!=2||!reopened.start.Enabled||!reopened.forget.Visible||reopened.url.Text!=""||reopened.copyUrl.Enabled||!reopened.closed.Visible||reopened.node!=null)throw new Exception("Old profile must not limit selection or expose offline URL");
    using(var b=new Bitmap(reopened.Width,reopened.Height)){reopened.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));b.Save(Path.Combine(path,"fixed.png"));}
    reopened.Close();
   }
   uncheckedHere.Clear();LoadMeetings();
   testing=true;start.PerformClick();
   if(copyUrl.Enabled||url.Text!=""||copyCode.Enabled)throw new Exception("URL available before OAuth is ready");
   for(int i=0;i<200&&node!=null&&!ready;i++)await System.Threading.Tasks.Task.Delay(100);
   if(!ready||pin.Text==""||!copyCode.Enabled||!copyUrl.Enabled||forget.Visible||url.Text!=testOrigin+"/mcp")throw new Exception("Fixed start");
   Tick();
   using(var b=new Bitmap(Width,Height)){DrawToBitmap(b,new Rectangle(0,0,Width,Height));b.Save(Path.Combine(path,"active.png"));}
   await TestBackground();
   Stop("Fin");
   if(url.Text!=""||pin.Text!=""||copyUrl.Enabled||!closed.Visible||prefs.origin!=testOrigin)throw new Exception("Fixed stop");
   Revoke();if(SharePrefs.Read().saved!=""||SharePrefs.Read().origin!=testOrigin)throw new Exception("Unpair");
   ToggleAll();if(selection.CheckedItems.Count!=0||start.Enabled)throw new Exception("Clear selection");
   foreach(string reason in new[]{"tray","button","expire","disconnect","duringStart"})await TestStop(reason);
   await TestAutomatic();
   File.WriteAllText(Path.Combine(path,"share-test.txt"),"OK "+(online?"HTTPS":"isolated"));
  }catch(Exception e){File.WriteAllText(Path.Combine(path,"share-test.txt"),"FAIL "+e.GetType().Name+" "+(e is System.Net.WebException?"Network":e.Message));}
  finally{EndShare();}
 }
#endif
}

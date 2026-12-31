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
 static readonly string SetupIntro=Lang.T("SpokenMark ouvrira Cloudflare et publiera un relais vide sur ton compte. Choisis Workers Free. Sans configuration, l’adresse change à chaque partage.","SpokenMark will open Cloudflare and deploy an empty relay to your account. Choose Workers Free. Without setup, each session uses a different address.");
 static readonly string SetupTitle=Lang.T("Garder la même adresse MCP","Keep the same MCP address");
 static readonly string SetupButton=Lang.T("Configurer l’URL fixe","Set up a fixed URL");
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
  Text=Lang.T("SpokenMark   ·   Partage distant","SpokenMark   ·   Remote sharing");ClientSize=new Size(762,594);MinimizeBox=true;
  Ui.Mark(this,25,13,36);
  Ui.Text(this,Lang.T("Partager avec Claude ou ChatGPT","Share with Claude or ChatGPT"),73,10,664,42,18,true);
  subtitle=Ui.Text(this,"",25,52,704,26,10);
  automatic=Ui.Put(this,new Switch{Text=Lang.T("Partage automatique","Automatic sharing"),AutoCheck=false,AccessibleName=Lang.T("Partage automatique","Automatic sharing")},485,44,253,38);
  automatic.Click+=delegate{if(Continuous)UserStop();else EnableAutomatic();};
  var card=Ui.Put(this,new Sheet(),24,92,714,187);
  summary=Ui.Text(card,"",15,10,398,30,11,true);
  clear=Ui.Action(card,Lang.T("Tout décocher","Clear all"),419,9,147,34,delegate{if(Continuous){using(var a=new Access())a.ShowDialog(this);LoadMeetings();}else ToggleAll();});
  refresh=Ui.Action(card,Lang.T("Actualiser","Refresh"),576,9,120,34,LoadMeetings);
  selection=Ui.Put(card,new CheckedListBox{CheckOnClick=true,IntegralHeight=false,BorderStyle=BorderStyle.None,AccessibleName=Lang.T("Réunions à partager","Meetings to share"),Font=Ui.Face(11)},19,53,673,122);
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
  accounts=Ui.Put(setup,new ComboBox{Visible=false,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName=Lang.T("Compte Cloudflare","Cloudflare account"),Font=Ui.Face(10)},16,57,434,34);
  accounts.SelectedIndexChanged+=delegate{if(installer!=null&&setupStep=="choose"&&!cancelling)configure.Enabled=accounts.SelectedIndex>=0;};
  configure=Ui.Action(setup,SetupButton,474,49,222,44,Setup);
  details=Ui.Put(this,new Sheet(),24,292,714,133);
  closed=Ui.Text(details,Lang.T("Adresse fixe enregistrée   ·   Partage arrêté","Fixed address saved   ·   Sharing stopped"),16,8,675,35,11,true);
  mode=Ui.Text(details,Lang.T("Adresse MCP","MCP address"),16,10,137,35,10,true);
  url=new TextBox{ReadOnly=true,BackColor=Color.White,Font=Ui.Face(9.4f),AccessibleName=Lang.T("Adresse MCP","MCP address")};
  Ui.Hint(url,Lang.T("Vérification en cours…","Checking…"));Ui.Field(details,url,155,10,418,35,Ui.LT);
  copyUrl=Ui.Action(details,Lang.T("Copier","Copy"),583,10,114,35,()=>Copy(url));
  codeTitle=Ui.Text(details,Lang.T("Code unique","One-time code"),16,52,137,35,10,true);
  pin=new TextBox{ReadOnly=true,BackColor=Color.White,UseSystemPasswordChar=true,Font=Ui.Face(),AccessibleName=Lang.T("Code de validation OAuth","OAuth verification code")};
  Ui.Field(details,pin,155,52,418,35,Ui.LT);
  copyCode=Ui.Action(details,Lang.T("Copier","Copy"),583,52,114,35,()=>Copy(pin));
  hint=Ui.Text(details,Lang.T("Choisis OAuth et l’inscription automatique (DCR). Colle le code uniquement sur la page SpokenMark.","Select OAuth and dynamic client registration (DCR). Paste the code only on the SpokenMark page."),16,91,680,33,9.4f);
  pairing=Ui.Text(details,"",16,51,432,65,10);
  forget=Ui.Action(details,Lang.T("Révoquer les accès","Revoke access"),474,63,222,40,Forget);
  privacy=Ui.Text(this,"",25,434,710,52,9.8f);
  status=Ui.Text(this,"",24,489,466,49,10,true);
  expiry=Ui.Text(this,"",24,539,470,34,9.4f);
  hideShare=Ui.Action(this,Lang.T("Masquer","Hide"),410,503,117,50,HideShare);
  start=Ui.Action(this,Lang.T("Partager","Share"),497,503,241,50,Toggle,true);
  try{prefs=SharePrefs.Read();LoadMeetings();}
  catch{prefs=new SharePrefs();LoadMeetings();status.Text=Lang.T("Profil de partage illisible. Aucune connexion restaurée.","Cannot read sharing profile. No connection restored.");configure.Enabled=start.Enabled=clear.Enabled=refresh.Enabled=selection.Enabled=false;}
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
   Stop(Lang.T("Partage arrêté.","Sharing stopped."));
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
  shareMenu.Items.Add(Lang.T("Afficher le partage","Show sharing"),null,delegate{RestoreShare();});
  shareMenu.Items.Add(new ToolStripSeparator());
  menuStop=shareMenu.Items.Add(Lang.T("Arrêter le partage","Stop sharing"),null,delegate{UserStop();});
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
   menuStatus.Text=ready?Lang.T("Partage automatique   ·   Lecture seule","Automatic sharing   ·   Read only"):node!=null?Lang.T("Connexion en cours…","Connecting…"):Lang.T("Reconnexion automatique…","Reconnecting…");
   menuStop.Text=Lang.T("Arrêter le partage","Stop sharing");
   shareTray.Text=ready?Lang.T("SpokenMark   ·   Partage automatique actif","SpokenMark   ·   Automatic sharing on"):Lang.T("SpokenMark   ·   Reconnexion automatique","SpokenMark   ·   Reconnecting");
   return;
  }
  var n=selection.CheckedItems.Count;
  var when=end.ToLocalTime().ToString("HH:mm");
  menuStatus.Text=ready?n+(n==1?Lang.T(" réunion"," meeting"):Lang.T(" réunions"," meetings"))+Lang.T("   ·   Fin à ","   ·   Ends at ")+when:Lang.T("Connexion en cours…","Connecting…");
  menuStop.Text=ready?Lang.T("Arrêter le partage","Stop sharing"):Lang.T("Annuler le partage","Cancel sharing");
  shareTray.Text=ready?Lang.T("SpokenMark   ·   Partage actif jusqu’à ","SpokenMark   ·   Sharing until ")+when:Lang.T("SpokenMark   ·   Connexion en cours","SpokenMark   ·   Connecting");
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
   try{shareTray.ShowBalloonTip(4000,Lang.T("SpokenMark   ·   Partage en arrière-plan","SpokenMark   ·   Sharing in background"),
    Lang.T("Fin à ","Ends at ")+end.ToLocalTime().ToString("HH:mm")+Lang.T(". Clic droit sur l’icône bleue pour arrêter.",". Right-click the tray icon to stop."),ToolTipIcon.Info);}catch{}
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
#if TEST
  if(!testing)
#endif
  if(!Ui.Confirm(this,Lang.T("Partager aussi les futures réunions ?","Share future meetings too?"),
    (String.IsNullOrEmpty(prefs.labels)?"":prefs.labels+"\n\n")+
    Lang.T("Avec l’accord des participants, autorise la lecture des textes cochés et futurs via Cloudflare, même après redémarrage. Les réunions décochées seront exclues de la recherche et de tout MCP. Retrait dans Accès MCP.",
   "With participants’ permission, allow access to checked and future transcripts via Cloudflare, including after restart. Unchecked meetings will be excluded from search and all MCP access. Withdraw in MCP access."),Lang.T("Activer","Enable")))return;
  try{
   foreach(string id in uncheckedHere)if(!Access.Exclude(Meeting.Get(id,true)))throw new IOException();
  }catch{
   status.Text=Lang.T("Partage désactivé. Vérifie les exclusions MCP.","Sharing remains off. Check MCP exclusions.");
   return;
  }
  prefs.autoAll=true;
  try{prefs.Save();}catch{prefs.autoAll=false;status.Text=Lang.T("Activation impossible. Vérifie ton profil Windows.","Could not enable sharing. Check your Windows profile.");return;}
  uncheckedHere.Clear();LoadMeetings();Start();
 }
 void UserStop(){
  if(Continuous){
   prefs.autoAll=false;
   try{prefs.Save();}
   catch{
    retryAt=DateTime.MaxValue;background=false;
    Stop(Lang.T("Arrêt local uniquement. Réessaie de désactiver la reprise.","Stopped locally. Try disabling automatic restart again."));
    Ui.Alert(this,Lang.T("La connexion est coupée, mais la préférence n’a pas pu être enregistrée. Le partage peut reprendre au prochain démarrage. Vérifie les droits du profil Windows.","The connection is closed but the setting could not be saved. Sharing might restart next time. Check your Windows profile permissions."),Lang.T("Arrêt automatique non enregistré","Could not save stop preference"));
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
  try{Clipboard.SetText(box.Text);status.Text=box==url?Lang.T("URL copiée. Laisse le partage actif pendant la connexion.","URL copied. Leave sharing on while connecting."):Lang.T("Code copié. Utilise-le uniquement sur l’adresse ci-dessus.","Code copied. Use it only at the address above.");}
  catch{status.Text=Lang.T("Presse-papiers occupé. Réessaie.","Clipboard busy. Try again.");}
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
   foreach(var m in choices)selection.Items.Add(m.app+"     ·     "+m.date.ToString("dddd dd MMMM yyyy     ·     HH:mm:ss",System.Globalization.CultureInfo.GetCultureInfo(Lang.T("fr-FR","en-US"))),!uncheckedHere.Contains(m.id));
   if(first>=0&&first<choices.Count)selection.TopIndex=first;
   if(!Continuous)status.Text=choices.Count==0?Lang.T("Aucune transcription terminée et accessible.","No accessible completed transcripts."):Lang.T("Vérifie la sélection avant de la partager.","Check your selection before sharing.");
  }catch{selection.Items.Clear();choices.Clear();status.Text=Lang.T("Impossible de charger les réunions.","Cannot load meetings.");}
  finally{selection.EndUpdate();loading=false;UpdateSelection();}
 }
 void UpdateSelection(){
  if(IsDisposed)return;
  int n=selection.CheckedItems.Count;
  bool active=node!=null||Continuous,editing=!active&&installer==null;
  automatic.Visible=prefs.Fixed;
  automatic.Checked=Continuous;automatic.Enabled=prefs.Fixed&&(editing||Continuous);
  subtitle.Width=automatic.Left-subtitle.Left-4;
  subtitle.Text=Continuous?Lang.T("Lecture seule   ·   Toutes les transcriptions terminées","Read only   ·   All completed transcripts"):Lang.T("Lecture seule   ·   Session manuelle d’une heure","Read only   ·   Manual one-hour session");
  privacy.Text=Continuous?Lang.T("Les services autorisés peuvent lire les transcriptions actuelles et futures via Cloudflare, sauf exclusions MCP. Arrêter le partage désactive la reprise automatique.","Authorized services can read current and future transcripts through Cloudflare, except MCP exclusions. Stop sharing also disables automatic restart."):prefs.Fixed?Lang.T("En mode automatique, décocher exclut aussi de la recherche et du MCP local. Les textes cochés et futurs sont accessibles via Cloudflare. Audio et notes restent privés.","In automatic mode, unchecked meetings are also excluded from search and local MCP. Checked and future transcripts can be read via Cloudflare. Audio and notes stay private."):Lang.T("Les services autorisés pourront lire les textes cochés via Cloudflare. Audio et notes restent sur ce PC. La croix masque la fenêtre et laisse le partage actif.","Authorized services can read checked transcripts through Cloudflare. Audio and notes stay local. Closing this window keeps sharing active.");
  hideShare.Visible=active;
  double scale=ClientSize.Width/762.0;
  start.SetBounds((int)Math.Round((active?538:497)*scale),hideShare.Top,(int)Math.Round((active?200:241)*scale),hideShare.Height);
  status.Width=(int)Math.Round((active?376:466)*scale);expiry.Width=(int)Math.Round((active?380:470)*scale);
  summary.Text=Continuous?n+(n==1?Lang.T(" transcription accessible"," accessible transcript"):Lang.T(" transcriptions accessibles"," accessible transcripts")):n==0?Lang.T("Choisir les réunions","Choose meetings"):n+(n>1?Lang.T(" réunions sélectionnées"," meetings selected"):Lang.T(" réunion sélectionnée"," meeting selected"));
  start.Enabled=active||editing&&n>0&&n<=256;
  selection.Enabled=editing;refresh.Enabled=editing||Continuous;
  if(installer==null)configure.Enabled=editing;
  clear.Enabled=Continuous||editing&&choices.Count>0;
  clear.Text=Continuous?Lang.T("Accès MCP","MCP access"):n==0?Lang.T("Tout cocher","Select all"):Lang.T("Tout décocher","Clear all");
  setup.Visible=!prefs.Fixed&&!active;details.Visible=prefs.Fixed||active;
  copyCode.Enabled=ready&&pin.Text!="";
  mode.Text=prefs.Fixed?Lang.T("URL fixe","Fixed URL"):Lang.T("URL temporaire","Temporary URL");
  closed.Visible=prefs.Fixed&&!active;
  mode.Visible=url.Parent.Visible=copyUrl.Visible=active;
  if(!ready)url.Clear();
  copyUrl.Enabled=active&&ready&&url.Text!="";
  url.Enabled=pin.Parent.Enabled=active&&ready;
  hint.Visible=codeTitle.Visible=pin.Parent.Visible=copyCode.Visible=active;
  pairing.Visible=!active&&prefs.Fixed;
  pairing.Width=prefs.labels==""?673:432;
  pairing.Text=prefs.labels==""?Lang.T("Clique sur Partager pour activer OAuth et afficher l’URL à copier dans ChatGPT ou Claude. La session peut rester en arrière-plan.","Click Share to enable OAuth and reveal the URL for ChatGPT or Claude. Sharing can run in the background."):Lang.T("Clique sur Partager pour activer OAuth. Accès autorisé pour ","Click Share to enable OAuth. Access will cover ")+prefs.labels+".";
  forget.Visible=!active&&prefs.Fixed&&prefs.labels!="";
  forget.Enabled=editing&&prefs.saved!="";
  start.Text=active?(ready||Continuous?Lang.T("Arrêter le partage","Stop sharing"):Lang.T("Annuler","Cancel")):n==0?Lang.T("Partager","Share"):Lang.T("Partager ","Share ")+n+(n>1?Lang.T(" réunions"," meetings"):Lang.T(" réunion"," meeting"));
  start.BackColor=active?Ui.Red:Ui.Teal;
  if(installer!=null){
   start.Text=cancelling?Lang.T("Annulation…","Cancelling…"):Lang.T("Annuler la configuration","Cancel setup");
   start.Enabled=!cancelling&&setupStep!="cleanup"&&setupStep!="end";
   start.BackColor=Color.White;start.ForeColor=Ui.Ink;
  }else start.ForeColor=Color.White;
  if(!active){
   expiry.Text=installer!=null?Lang.T("Aucun partage pendant la configuration.","Sharing is off during setup."):prefs.Fixed?Lang.T("Adresse fixe   ·   Accès fermé","Fixed address   ·   Access closed"):Lang.T("Adresse temporaire   ·   Accès fermé","Temporary address   ·   Access closed");
   if(n>256)status.Text=Lang.T("Sélectionne 256 réunions au maximum.","Select up to 256 meetings.");
   else if(status.Text==Lang.T("Sélectionne 256 réunions au maximum.","Select up to 256 meetings."))status.Text=Lang.T("Vérifie la sélection avant de la partager.","Check your selection before sharing.");
  }
 }
 void Forget(){
  if(node!=null||installer!=null)return;
  if(!Ui.Confirm(this,Lang.T("Déconnecter Claude et ChatGPT ?","Disconnect Claude and ChatGPT?"),Lang.T("L’adresse fixe et ta sélection seront conservées. Un nouveau code sera nécessaire pour autoriser à nouveau ces services.","Your fixed address and selection will be kept. These services will need a new code to reconnect."),Lang.T("Déconnecter","Disconnect")))return;
  Revoke();
 }
 void Revoke(){
  var saved=prefs.saved;var labels=prefs.labels;
  try{prefs.saved=prefs.labels="";prefs.Save();status.Text=Lang.T("Accès révoqués. Un nouveau code sera nécessaire.","Access revoked. A new code will be required.");}
  catch{prefs.saved=saved;prefs.labels=labels;status.Text=Lang.T("Échec de la révocation. Ne relance pas le partage.","Could not revoke access. Keep sharing off.");}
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
   status.Text=Lang.T("Configuration impossible. Vérifie le dossier MCP\\Remote.","Setup failed. Check the MCP\\Remote folder.");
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
  configure.Enabled=false;configure.Text=Lang.T("En cours…","In progress…");
  status.Text=Lang.T("Configuration de l’adresse fixe","Fixed address setup");
  switch(kind){
   case "prepare":
    setupTitle.Text=Lang.T("1 sur 3   ·   Préparation","1 of 3   ·   Getting ready");
    intro.Text=Lang.T("Installation temporaire de l’outil Cloudflare. La première préparation peut prendre quelques minutes.","Installing the temporary Cloudflare tool. First setup can take several minutes.");
    break;
   case "login":
    setupTitle.Text=Lang.T("2 sur 3   ·   Connexion à Cloudflare","2 of 3   ·   Sign in to Cloudflare");
    intro.Text=Lang.T("Ouverture de la page de connexion dans ton navigateur…","Opening sign-in in your browser…");break;
   case "browser":
    setupTitle.Text=Lang.T("2 sur 3   ·   Connexion à Cloudflare","2 of 3   ·   Sign in to Cloudflare");
    intro.Text=Lang.T("Autorise Wrangler dans ton navigateur. SpokenMark reprendra automatiquement après ta connexion.","Authorize Wrangler in your browser. SpokenMark will continue automatically.");
    providerUrl=e.Str("url");
    if(!Regex.IsMatch(providerUrl,@"\Ahttps://dash\.cloudflare\.com/oauth2/auth\?[A-Za-z0-9._~%+=&-]+\z")||providerUrl.Length>4096)throw new IOException();
    configure.Text=Lang.T("Rouvrir Cloudflare","Reopen Cloudflare");configure.Enabled=true;OpenProvider();break;
   case "accounts":
    setupTitle.Text=Lang.T("2 sur 3   ·   Connexion à Cloudflare","2 of 3   ·   Sign in to Cloudflare");
    intro.Text=Lang.T("Recherche des comptes Cloudflare disponibles…","Looking for available Cloudflare accounts…");break;
   case "choose":
    setupTitle.Text=Lang.T("2 sur 3   ·   Choisis ton compte Workers Free","2 of 3   ·   Choose a Workers Free account");
    intro.Visible=false;accounts.Items.Clear();
    var items=e["items"] as object[];
    if(items==null||items.Length<2)throw new IOException();
    foreach(var item in items)accounts.Items.Add((string)item);
    accounts.SelectedIndex=-1;accounts.Visible=accounts.Enabled=true;
    configure.Text=Lang.T("Utiliser ce compte","Use this account");accounts.Focus();break;
   case "domain":
    setupTitle.Text=Lang.T("3 sur 3   ·   Réserve ton sous-domaine gratuit","3 of 3   ·   Reserve a free subdomain");
    intro.Text=Lang.T("Choisis un nom disponible sur la page Cloudflare. Une fois le nom réservé, clique sur Continuer.","Choose an available name in Cloudflare. After reserving it, click Continue.");
    providerUrl=e.Str("url");
    if(!Regex.IsMatch(providerUrl,@"\Ahttps://dash\.cloudflare\.com/[a-fA-F0-9]{32}/workers/onboarding\z"))throw new IOException();
    configure.Text=Lang.T("Continuer","Continue");configure.Enabled=true;OpenProvider();break;
   case "deploy":
    setupTitle.Text=Lang.T("3 sur 3   ·   Création de l’adresse","3 of 3   ·   Creating your address");
    intro.Text=Lang.T("Cloudflare prépare ton relais. Les réunions restent sur ce PC.","Cloudflare is preparing your relay. Meetings stay on this PC.");break;
   case "cleanup":
    setupTitle.Text=Lang.T("Fin de la configuration","Finishing setup");
    intro.Text=Lang.T("Déconnexion de Wrangler et suppression des fichiers temporaires…","Signing out of Wrangler and removing temporary files…");break;
   default:throw new IOException();
  }
  UpdateSelection();
 }
 void OpenProvider(){
#if TEST
  if(testing){testPages++;return;}
#endif
  try{using(var browser=Process.Start(new ProcessStartInfo(providerUrl){UseShellExecute=true})){}}
  catch{status.Text=Lang.T("Ouverture impossible. Vérifie ton navigateur par défaut.","Could not open your default browser.");}
 }
 void CancelSetup(){
  if(installer==null||cancelling)return;
  cancelling=true;cancelUntil=DateTime.UtcNow.AddSeconds(35);
  accounts.Visible=configure.Enabled=false;
  intro.Visible=true;intro.Text=Lang.T("Fermeture de la connexion et nettoyage des fichiers temporaires…","Closing connection and cleaning up temporary files…");
  setupTitle.Text=Lang.T("Fermeture de l’assistant","Closing setup");status.Text=Lang.T("Aucune réunion partagée.","No meetings shared.");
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
   if(prefs.Import())status.Text=Lang.T("Adresse enregistrée. Lance ton premier partage.","Address saved. Start sharing when ready.");
   else if(cancelling||setupResult=="cancel")status.Text=Lang.T("Configuration annulée. Aucune réunion partagée.","Setup cancelled. No meetings shared.");
   else{
    setupTitle.Text=Lang.T("Configuration à reprendre","Setup incomplete");
    configure.Text=Lang.T("Réessayer","Retry");
    status.Text=Lang.T("L’adresse fixe n’est pas encore activée.","The fixed address is not active yet.");
    switch(setupResult){
     case "npm":intro.Text=Lang.T("Installe Node.js avec npm dans son emplacement Windows standard, puis réessaie.","Install Node.js with npm in the default Windows location, then retry.");break;
     case "prepare":intro.Text=Lang.T("Téléchargement de Wrangler impossible. Vérifie la connexion Internet et l’espace disponible.","Cannot download Wrangler. Check your connection and free space.");break;
     case "login":intro.Text=Lang.T("Cloudflare n’a pas confirmé la connexion. Réessaie et autorise Wrangler dans le navigateur.","Cloudflare did not confirm sign-in. Retry and authorize Wrangler in your browser.");break;
     case "accounts":intro.Text=Lang.T("Aucun compte disponible. Vérifie tes droits Cloudflare et ton accès à Workers.","No available account. Check your Cloudflare permissions and Workers access.");break;
     case "deploy":intro.Text=Lang.T("Publication impossible. Vérifie les droits Workers et l’activation du sous-domaine workers.dev dans Cloudflare.","Deployment failed. Check Workers permissions and enable the workers.dev subdomain.");break;
     case "address":intro.Text=Lang.T("Adresse non reconnue. Vérifie le sous-domaine workers.dev du compte.","Address not recognized. Check your workers.dev subdomain.");break;
     default:intro.Text=Lang.T("Vérifie le dossier MCP\\Remote et les droits de ton profil Windows, puis réessaie.","Check the MCP\\Remote folder and Windows profile permissions and try again.");break;
    }
   }
  }catch{status.Text=Lang.T("Adresse non reconnue. Relance la configuration.","Address not recognized. Restart setup.");}
  if(interrupted||cleanupWarning)status.Text=Lang.T("Vérifie la déconnexion de Wrangler dans Cloudflare.","Check that Wrangler is signed out in Cloudflare.");
  UpdateSelection();
  if(closeAfterSetup)Close();
 }


 void Toggle(){if(installer!=null)CancelSetup();else if(node!=null||Continuous)UserStop();else{
#if !TEST
   if(!Ui.Confirm(this,Lang.T("Partager pendant une heure ?","Share for one hour?"),
    Lang.T("Confirme l’accord des participants. Les textes cochés seront accessibles aux services autorisés via Cloudflare. Arrêter coupe l’accès sans effacer les copies déjà transmises.",
     "Confirm participants agree. Authorized services can read checked transcripts via Cloudflare. Stopping revokes access but cannot erase copies already sent."),Lang.T("Partager","Share")))return;
#endif
   Start();
  }}
 void Start(){
  if(ending||installer!=null||node!=null||!Continuous&&(selection.CheckedItems.Count==0||selection.CheckedItems.Count>256))return;
  retryAt=DateTime.MaxValue;launched=DateTime.UtcNow;
  try{
   var ids=Continuous?null:Selected();
   if(ids!=null&&ids.Any(id=>!Meeting.CanShare(Meeting.Get(id)))){LoadMeetings();status.Text=Lang.T("Une réunion a changé. Vérifie la liste.","A meeting changed. Review the list.");return;}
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
   child.StandardInput.WriteLine(Json.Write(new{meetings=ids,@fixed=config,automatic=Continuous,english=Lang.English}));child.StandardInput.Flush();
   end=Continuous?DateTime.MaxValue:DateTime.UtcNow.AddHours(1);
   ShowShareTray();RefreshShareTray();
   status.Text=prefs.Fixed?Lang.T("Connexion à ton adresse fixe…","Connecting to your fixed address…"):Lang.T("Ouverture du tunnel HTTPS…","Opening the HTTPS tunnel…");expiry.Text=Lang.T("En attente de Cloudflare","Waiting for Cloudflare");
   UpdateSelection();
  }catch{Stop(Lang.T("Démarrage impossible. Vérifie le dossier MCP\\Remote.","Unable to start. Check the MCP\\Remote folder."));}
 }
 void Receive(string line){
  try{
   var data=Json.Parse(line);
   switch(data.Str("kind")){
    case "checking":
     status.Text=Lang.T("Vérification des paramètres OAuth…","Checking OAuth settings…");expiry.Text=Lang.T("Attends la validation avant de connecter ChatGPT.","Wait for verification before connecting ChatGPT.");break;
    case "offline":
     discoveryFailed=true;break;
    case "ready":
     var address=data.Str("url");
     if(prefs.Fixed?address!=prefs.origin+"/mcp":!Regex.IsMatch(address,@"\Ahttps://[a-z0-9-]+\.trycloudflare\.com/mcp\z"))throw new IOException();
     if(Continuous!=Object.Equals(data.ContainsKey("automatic")?data["automatic"]:null,true))throw new IOException();
     ready=true;retrySeconds=5;url.Text=address;url.SelectionStart=0;
     RefreshShareTray();UpdateSelection();
     if(Continuous)expiry.Text=Lang.T("En continu   ·   Reprise au démarrage","Continuous   ·   Resumes at startup");
     status.Text=prefs.labels==""?Lang.T("Partage actif   ·   OAuth vérifié","Sharing on   ·   OAuth verified"):Lang.T("Partage actif   ·   OAuth vérifié   ·   ","Sharing on   ·   OAuth verified   ·   ")+prefs.labels;break;
    case "pin":
     pin.Text=data.Str("pin");copyCode.Enabled=ready&&pin.Text!="";break;
    case "save":
     if(!prefs.Fixed)throw new IOException();
     prefs.saved=data.Str("state");prefs.labels=data.Str("labels");
     prefs.Save();
     string receipt=data.Str("receipt");
     if(receipt!=""){
      if(!Regex.IsMatch(receipt,@"\A[0-9]{1,12}\z"))throw new IOException();
      node.StandardInput.WriteLine(Json.Write(new{stored=receipt}));node.StandardInput.Flush();
     }
     break;
    case "connected":
     string label=data.Str("label");if(label!="Claude"&&label!="ChatGPT")return;
     status.Text=(prefs.Fixed?prefs.labels:label)+Lang.T("   ·   Lecture autorisée","   ·   Read access");break;
   }
  }catch{Stop(Lang.T("Réponse invalide ou enregistrement du profil impossible.","Invalid response or unable to save profile."));}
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
    else if(Visible&&retryAt!=DateTime.MaxValue)expiry.Text=Lang.T("Nouvel essai dans ","Retrying in ")+Math.Max(1,(int)Math.Ceiling((retryAt-DateTime.UtcNow).TotalSeconds))+" s";
    return;
   }
   if(!ready&&DateTime.UtcNow>=launched.AddMinutes(3)){Stop(Lang.T("Connexion trop longue.","Connection timed out."));return;}
  }
  if(node==null)return;
  if(!Continuous&&DateTime.UtcNow>=end){EndShare();return;}
  if(node.HasExited){Stop(discoveryFailed?Lang.T("Paramètres OAuth indisponibles. Relance le partage.","OAuth settings unavailable. Restart sharing."):Lang.T("Connexion interrompue. Vérifie le réseau et relance.","Connection interrupted. Check your network and restart."));return;}
  if(ready&&Visible&&!Continuous)expiry.Text=Lang.T("Fin à ","Ends at ")+end.ToLocalTime().ToString("HH:mm")+Lang.T("   ·   Actif même en arrière-plan.","   ·   Also active in the background.");
 }
 void Stop(string message){
  var old=node;node=null;ready=false;
  if(job!=null){job.Dispose();job=null;}
  if(old!=null){
   try{old.StandardInput.Close();if(!old.WaitForExit(350))old.Kill();}catch{}old.Dispose();
  }
  if(Continuous&&!ending&&!IsDisposed&&!Disposing){
   retryAt=DateTime.UtcNow.AddSeconds(retrySeconds);retrySeconds=Math.Min(120,retrySeconds*2);
   pin.Clear();status.Text=Lang.T("Connexion interrompue   ·   Reprise automatique","Connection interrupted   ·   Retrying automatically");
   expiry.Text=Lang.T("Nouvel essai à ","Retrying at ")+retryAt.ToLocalTime().ToString("HH:mm:ss");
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
  if(shareTray==null||!hideShare.Visible||menuStop.Text!=Lang.T("Arrêter le partage","Stop sharing"))throw new Exception("Tray missing");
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
   a.uncheckedHere.Add("invalid-id");
   a.EnableAutomatic();
   if(a.Continuous||SharePrefs.Read().Automatic||a.node!=null)throw new Exception("Unsafe activation");
   a.uncheckedHere.Clear();
   var hidden=a.choices[0];
   a.selection.SetItemChecked(0,false);
   a.EnableAutomatic();await a.WaitForAuto();
   if(!hidden.Blocked()||Meeting.Get(hidden.id)!=null||a.choices.Count!=1)throw new Exception("Exclusion lost");
   if(!SharePrefs.Read().Automatic||a.selection.Enabled||a.clear.Text!=Lang.T("Accès MCP","MCP access"))throw new Exception("Auto policy");
   using(var b=new Bitmap(a.Width,a.Height)){a.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));b.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"continuous.png"));}
   int original=a.node.Id;a.Close();
   a.launched=DateTime.UtcNow.AddHours(-2);a.Tick();
   if(a.Visible||a.node.Id!=original||a.notified)throw new Exception("Auto hide");
   a.EndShare();
  }
  using(var b=new RemoteWindow(null)){
   b.testing=true;b.StartPosition=FormStartPosition.Manual;b.Location=new Point(-4000,-4000);
   if(!b.ArmBackground())throw new Exception("Auto launch missing");
   if(b.choices.Count!=1)throw new Exception("Exclusion lost on restart");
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
   if(selection.CheckedItems.Count!=0||start.Enabled||clear.Text!=Lang.T("Tout cocher","Select all"))throw new Exception("Clear selection");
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
   var excluded=choices[0];
   try{await TestAutomatic();}
   finally{string tag=Path.Combine(excluded.dir,".mcp-ignore");if(File.Exists(tag)&&File.ReadAllText(tag)=="SpokenMark MCP • exclusion locale")File.Delete(tag);}
   File.WriteAllText(Path.Combine(path,"share-test.txt"),"OK "+(online?"HTTPS":"isolated"));
  }catch(Exception e){File.WriteAllText(Path.Combine(path,"share-test.txt"),"FAIL "+e.GetType().Name+" "+(e is System.Net.WebException?"Network":e.Message));}
  finally{EndShare();}
 }
#endif
}

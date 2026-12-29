using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;

internal static class CaptureChoice {
 internal static bool Automatic,Microphone=true;
 internal static string FileName {get{return Path.Combine(Path.GetDirectoryName(Speech.Root),"capture-choice.txt");}}
 static string FollowPath{get{return Path.Combine(Path.GetDirectoryName(FileName),"meeting-mic.txt");}}
 internal static bool Follow{get{
  try{return !File.Exists(FollowPath)||File.ReadAllText(FollowPath).Trim()!="v1:independent";}catch{return true;}
 }}
 internal static void SetFollow(bool follow){
  Speech.Save(FollowPath,follow?"v1:follow":"v1:independent");
 }
 internal static void Save(bool automatic,bool mic){
  Directory.CreateDirectory(Path.GetDirectoryName(FileName));
  Speech.Save(FileName,"v1:"+(automatic?"auto":"manual")+":"+(mic?"mic":"muted"));
  Automatic=automatic;Microphone=mic;
 }
 internal static void Ensure(Func<bool> prompt){
  string value=File.Exists(FileName)?File.ReadAllText(FileName).Trim():"";
  if(value=="v1:auto:mic"||value=="v1:manual:mic"||value=="v1:auto:muted"||value=="v1:manual:muted"){
   Automatic=value.StartsWith("v1:auto:");Microphone=value.EndsWith(":mic");return;
  }
  Save(prompt(),true);
 }
 internal static bool Ask(){
  using(var f=new WelcomeChoice())return f.ShowDialog()==DialogResult.Yes;
 }
}
sealed class WelcomeChoice:SpokenForm {
 internal WelcomeChoice(){
  Text=Lang.T("SpokenMark   ·   Première ouverture","SpokenMark   ·   Welcome");Font=Ui.Face();BackColor=Ui.Paper;
  FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;
  AutoScaleMode=AutoScaleMode.None;ClientSize=new Size(572,455);StartPosition=FormStartPosition.CenterScreen;
  Ui.Mark(this,28,25,36);
  Ui.Text(this,Lang.T("Enregistrer automatiquement ?","Record meetings automatically?"),79,17,475,48,17,true);
  Ui.Text(this,Lang.T("SpokenMark peut enregistrer les participants et ton micro sur ce PC dès qu’il détecte un appel Teams ou Meet.","SpokenMark can record both sides of a Teams or Google Meet call on this PC as soon as it detects the call."),28,76,512,65,11);
  var card=Ui.Put(this,new Sheet(),28,152,516,114);
  Ui.Text(card,Lang.T("Micro coupé par défaut si muet ou état inconnu.","Mic off by default if muted or status is unknown."),15,8,486,40,10,true);
  Ui.Text(card,Lang.T("La sortie audio de secours peut inclure des notifications. Préviens les participants et obtiens les accords nécessaires.","Backup output capture may include notifications. Inform participants and obtain the necessary permissions."),15,45,486,57,10);
  Ui.Text(this,Lang.T("En mode automatique, Chrome s’ouvrira une fois pour bloquer la mini-fenêtre automatique de Meet dans le profil ouvert.","In automatic mode, Chrome will open once to block automatic Picture-in-Picture for Meet in the profile it opens."),28,276,516,62,10);
  Ui.Text(this,Lang.T("Ton choix sera mémorisé. Tu pourras le modifier dans Capture.","Your choice will be saved. Change it in Record at any time."),28,344,516,37,10);
  var manual=Ui.Action(this,Lang.T("Mode manuel","Manual mode"),28,389,179,42);
  manual.DialogResult=DialogResult.No;CancelButton=manual;ActiveControl=manual;
  Ui.Action(this,Lang.T("Activer avec mon micro","Enable with my microphone"),220,389,324,42,null,true).DialogResult=DialogResult.Yes;
 }
}
sealed class PrivacyWindow:SpokenForm {
 readonly Switch protection;
 readonly ComboBox expiry;
 readonly StoragePolicy original;
 internal PrivacyWindow(){
  original=StoragePolicy.Read();
  Text=Lang.T("SpokenMark   ·   Confidentialité locale","SpokenMark   ·   Local privacy");BackColor=Ui.Paper;Font=Ui.Face();
  FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;
  AutoScaleMode=AutoScaleMode.None;ClientSize=new Size(610,556);StartPosition=FormStartPosition.CenterParent;
  Ui.Mark(this,25,22,34);
  Ui.Text(this,Lang.T("Confidentialité locale","Local privacy"),72,12,510,51,17,true);
  var safe=Ui.Put(this,new Sheet(),24,75,562,193);
  protection=Ui.Put(safe,new Switch{Text=Lang.T("Chiffrer les prochaines réunions","Encrypt future meetings"),Checked=original.Encrypt},17,11,524,35);
  Ui.Text(safe,Lang.T("Après traitement, les pistes, les textes et les notes sont protégés par ton compte Windows. Des fichiers temporaires peuvent rester en clair pendant la capture et la transcription.","After processing, your Windows account protects tracks, transcripts and notes. Temporary files can remain unencrypted during recording and transcription."),17,49,526,70,10);
  Ui.Text(safe,Lang.T("La lecture se fait dans SpokenMark. Perdre ton profil Windows peut rendre les archives illisibles. Les accès MCP restent valables.","Use SpokenMark to play them. Losing your Windows profile may make archives unreadable. MCP access stays enabled."),17,119,526,63,10,true);
  var keep=Ui.Put(this,new Sheet(),24,282,562,182);
  Ui.Text(keep,Lang.T("Conserver mes réunions","Keep my meetings"),17,9,518,33,12,true);
  expiry=Ui.Put(keep,new ComboBox{Font=Ui.Face(11),DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName=Lang.T("Durée de conservation","Retention period")},18,50,522,34);
  expiry.Items.Add(Lang.T("Ne jamais supprimer","Never delete"));
  foreach(int days in StoragePolicy.Delays)if(days>0)expiry.Items.Add(Lang.T("Corbeille après ","Recycle after ")+days+Lang.T(" jours"," days"));
  expiry.SelectedIndex=Array.IndexOf(StoragePolicy.Delays,original.Days);
  Ui.Text(keep,Lang.T("Un délai s’applique aux réunions créées après son activation. Les réunions terminées vont à la Corbeille avec leurs notes. Un retour à « Ne jamais supprimer » annule les échéances.","A time limit applies to meetings created after you enable it. Completed meetings and notes go to the Recycle Bin. Never delete cancels scheduled removals."),17,87,525,85,10);
  var cancel=Ui.Action(this,Lang.T("Annuler","Cancel"),241,488,140,41);
  cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
  Ui.Action(this,Lang.T("Enregistrer","Save"),394,488,192,41,SaveChoice,true);
 }
 void SaveChoice(){
  int days=StoragePolicy.Delays[expiry.SelectedIndex];
  if(days>0&&days!=original.Days&&!Ui.Confirm(this,Lang.T("Activer la mise à la Corbeille ?","Move to the Recycle Bin?"),
      Lang.T("Les réunions inscrites à la conservation limitée seront envoyées à la Corbeille Windows après ","Meetings covered by this policy will move to the Windows Recycle Bin after ")+days+Lang.T(" jours sans modification. Ce choix inclut les enregistrements, transcriptions et notes. La Corbeille peut être vidée par Windows."," days without changes. This includes recordings, transcripts and notes. Windows may empty the Recycle Bin."),Lang.T("Confirmer","Confirm")))return;
  try{
   var policy=original.Change(protection.Checked,days);policy.Save();
   DialogResult=DialogResult.OK;
  }catch{Ui.Alert(this,Lang.T("Impossible d’enregistrer ce réglage. Tes choix précédents sont conservés.","Could not save this setting. Previous choices were kept."),Lang.T("Confidentialité locale","Local privacy"));}
 }
}

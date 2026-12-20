using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;

internal static class CaptureChoice {
 internal static bool Automatic,Microphone=true;
 internal static string FileName {get{return Path.Combine(Path.GetDirectoryName(Speech.Root),"capture-choice.txt");}}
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
  Text="SpokenMark   ·   Première ouverture";Font=Ui.Face();BackColor=Ui.Paper;
  FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;
  AutoScaleMode=AutoScaleMode.None;ClientSize=new Size(572,389);StartPosition=FormStartPosition.CenterScreen;
  Ui.Mark(this,28,25,36);
  Ui.Text(this,"Enregistrer automatiquement ?",79,17,475,48,17,true);
  Ui.Text(this,"Dès qu’une réunion Teams ou Google Meet est détectée, SpokenMark peut enregistrer les participants et ton microphone sur ce PC.",28,76,512,65,11);
  var card=Ui.Put(this,new Sheet(),28,152,516,114);
  Ui.Text(card,"Le micro reste actif même en mode muet dans la réunion.",15,8,486,40,10,true);
  Ui.Text(card,"La sortie audio de secours peut inclure des notifications. Préviens les participants et obtiens les accords nécessaires.",15,45,486,57,10);
  Ui.Text(this,"Ton choix sera mémorisé. Tu pourras le modifier dans Capture.",28,274,516,37,10);
  var manual=Ui.Action(this,"Mode manuel",28,323,179,42);
  manual.DialogResult=DialogResult.No;CancelButton=manual;ActiveControl=manual;
  Ui.Action(this,"Activer avec mon micro",220,323,324,42,null,true).DialogResult=DialogResult.Yes;
 }
}
sealed class PrivacyWindow:SpokenForm {
 readonly Switch protection;
 readonly ComboBox expiry;
 readonly StoragePolicy original;
 internal PrivacyWindow(){
  original=StoragePolicy.Read();
  Text="SpokenMark   ·   Confidentialité locale";BackColor=Ui.Paper;Font=Ui.Face();
  FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;
  AutoScaleMode=AutoScaleMode.None;ClientSize=new Size(610,556);StartPosition=FormStartPosition.CenterParent;
  Ui.Mark(this,25,22,34);
  Ui.Text(this,"Confidentialité locale",72,12,510,51,17,true);
  var safe=Ui.Put(this,new Sheet(),24,75,562,193);
  protection=Ui.Put(safe,new Switch{Text="Chiffrer les prochaines réunions",Checked=original.Encrypt},17,11,524,35);
  Ui.Text(safe,"Après traitement, les pistes, les textes et les notes sont protégés par ton compte Windows. Des fichiers temporaires peuvent rester en clair pendant la capture et la transcription.",17,49,526,70,10);
  Ui.Text(safe,"La lecture se fait dans SpokenMark. Perdre ton profil Windows peut rendre les archives illisibles. Les accès MCP restent valables.",17,119,526,63,10,true);
  var keep=Ui.Put(this,new Sheet(),24,282,562,182);
  Ui.Text(keep,"Conserver mes réunions",17,9,518,33,12,true);
  expiry=Ui.Put(keep,new ComboBox{Font=Ui.Face(11),DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Durée de conservation"},18,50,522,34);
  expiry.Items.Add("Ne jamais supprimer");
  foreach(int days in StoragePolicy.Delays)if(days>0)expiry.Items.Add("Corbeille après "+days+" jours");
  expiry.SelectedIndex=Array.IndexOf(StoragePolicy.Delays,original.Days);
  Ui.Text(keep,"Un délai s’applique aux réunions créées après son activation. Les réunions terminées vont à la Corbeille avec leurs notes. Un retour à « Ne jamais supprimer » annule les échéances.",17,87,525,85,10);
  var cancel=Ui.Action(this,"Annuler",241,488,140,41);
  cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
  Ui.Action(this,"Enregistrer",394,488,192,41,SaveChoice,true);
 }
 void SaveChoice(){
  int days=StoragePolicy.Delays[expiry.SelectedIndex];
  if(days>0&&days!=original.Days&&!Ui.Confirm(this,"Activer la mise à la Corbeille ?",
      "Les réunions inscrites à la conservation limitée seront envoyées à la Corbeille Windows après "+days+" jours sans modification. Ce choix inclut les enregistrements, transcriptions et notes. La Corbeille peut être vidée par Windows.","Confirmer"))return;
  try{
   var policy=original.Change(protection.Checked,days);policy.Save();
   DialogResult=DialogResult.OK;
  }catch{Ui.Alert(this,"Impossible d’enregistrer ce réglage. Tes choix précédents sont conservés.","Confidentialité locale");}
 }
}

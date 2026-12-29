using System;
using System.IO;
using System.Diagnostics;
using System.Windows.Forms;
using System.Web.Script.Serialization;

// Registers the unpacked folder for this Windows user. No service or elevation.
static class Install {
 static string Home=AppDomain.CurrentDomain.BaseDirectory;
 static string PathTo(string name){return Path.Combine(Home,name);}
 static void Link(string folder,string args){
  Directory.CreateDirectory(folder);
  dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
  string file=Path.Combine(folder,"SpokenMark.lnk");
  dynamic link=shell.CreateShortcut(file);
  link.TargetPath=PathTo("SpokenMark.exe");link.Arguments=args;
  link.WorkingDirectory=Home;link.IconLocation=PathTo("SpokenMark.exe")+",0";
  link.Description="SpokenMark";link.Save();
 }
 static void Register(string start,string programs,string data){
  foreach(string n in new[]{"SpokenMark.exe","SpokenMark-Search.exe","SpokenMark-MCP.exe","Whisper/ggml-large-v3-turbo.bin","Whisper/vad.bin","Whisper/whisper-cli.exe","MCP/Remote/node.exe"})
   if(!File.Exists(PathTo(n)))throw new IOException(Lang.T("Dossier incomplet. Extrais toute l’archive avant de lancer l’installation.","Incomplete folder. Extract the entire archive before installing."));
  Directory.CreateDirectory(data);
  var config=new {mcpServers=new{spokenmark=new{command=PathTo("SpokenMark-MCP.exe"),args=new[]{"--stdio"}}}};
  File.WriteAllText(Path.Combine(data,"spokenmark.mcp.json"),new JavaScriptSerializer().Serialize(config));
  Link(programs,""); Link(start,"--tray");
 }
#if SETUP
 internal static void Finish(string folder){
  Home=folder;
  Register(Environment.GetFolderPath(Environment.SpecialFolder.Startup),Environment.GetFolderPath(Environment.SpecialFolder.Programs),UserData.Root);
  Process.Start(new ProcessStartInfo(PathTo("SpokenMark.exe")){UseShellExecute=false,WorkingDirectory=Home});
 }
#else
 [STAThread] public static int Main(string[] args){
  Application.EnableVisualStyles();
  try{
#if TEST
   if(args.Length!=1||args[0]!="--test")return 2;
   Register(PathTo("mock/start"),PathTo("mock/programs"),PathTo("mock/data"));
#else
   if(!Ui.Confirm(null,Lang.T("Installer SpokenMark pour ce compte ?","Install SpokenMark for this account?"),Lang.T("Conserve ce dossier à son emplacement actuel. SpokenMark ajoutera ses raccourcis au menu Démarrer et au démarrage Windows. Au premier lancement, tu choisiras entre capture automatique avec micro et mode manuel.","Keep this folder in place. SpokenMark adds Start menu and Windows startup shortcuts. On first launch, choose automatic recording with your microphone or manual mode."),Lang.T("Installer","Install")))return 0;
   Register(Environment.GetFolderPath(Environment.SpecialFolder.Startup),Environment.GetFolderPath(Environment.SpecialFolder.Programs),UserData.Root);
   Process.Start(new ProcessStartInfo(PathTo("SpokenMark.exe")){UseShellExecute=false,WorkingDirectory=Home});
#endif
   return 0;
  }catch(Exception e){
#if TEST
   File.WriteAllText(PathTo("test-error.txt"),e.ToString());
#else
   Ui.Alert(null,e.Message,Lang.T("Installation interrompue","Installation interrupted"));
#endif
   return 1;
  }
 }
#endif
}

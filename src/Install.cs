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
   if(!File.Exists(PathTo(n)))throw new IOException("Dossier incomplet. Extrais toute l’archive avant de lancer l’installation.");
  Directory.CreateDirectory(data);
  var config=new {mcpServers=new{spokenmark=new{command=PathTo("SpokenMark-MCP.exe"),args=new[]{"--stdio"}}}};
  File.WriteAllText(Path.Combine(data,"spokenmark.mcp.json"),new JavaScriptSerializer().Serialize(config));
  Link(programs,""); Link(start,"--tray");
 }
 [STAThread] public static int Main(string[] args){
  Application.EnableVisualStyles();
  try{
#if TEST
   if(args.Length!=1||args[0]!="--test")return 2;
   Register(PathTo("mock/start"),PathTo("mock/programs"),PathTo("mock/data"));
#else
   if(!Ui.Confirm(null,"Installer SpokenMark pour ce compte ?","Conserve ce dossier à son emplacement actuel. SpokenMark ajoutera ses raccourcis au menu Démarrer et au démarrage Windows. Les réunions Teams et Meet et ton micro seront enregistrés automatiquement. Préviens les participants et recueille les accords nécessaires.","Installer"))return 0;
   Register(Environment.GetFolderPath(Environment.SpecialFolder.Startup),Environment.GetFolderPath(Environment.SpecialFolder.Programs),UserData.Root);
   Process.Start(new ProcessStartInfo(PathTo("SpokenMark.exe")){UseShellExecute=false,WorkingDirectory=Home});
#endif
   return 0;
  }catch(Exception e){
#if TEST
   File.WriteAllText(PathTo("test-error.txt"),e.ToString());
#else
   Ui.Alert(null,e.Message,"Installation interrompue");
#endif
   return 1;
  }
 }
}

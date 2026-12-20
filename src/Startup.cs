using System;
using System.IO;
using System.Diagnostics;
static class Startup {
 [STAThread] public static void Main(){
  var home=AppDomain.CurrentDomain.BaseDirectory;
  Process.Start(new ProcessStartInfo(Path.Combine(home,"SpokenMark.exe"),"--tray"){
    UseShellExecute=false,WorkingDirectory=home
  });
 }
}

using System;
using System.IO;
internal static class UserData {
 public static readonly string Root=Resolve();
 static string Resolve(){
  string home=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
  if(String.IsNullOrEmpty(home))throw new IOException("Profil Windows indisponible.");
  string current=Path.Combine(home,"SpokenMark"),legacy=Path.Combine(home,"EchoLocal");
  // Existing profiles keep their entire private tree. Never merge two archives.
  return !Directory.Exists(current)&&Directory.Exists(legacy)?legacy:current;
 }
}

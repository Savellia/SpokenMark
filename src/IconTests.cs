using System;
using System.Windows.Forms;
using System.Drawing;
using System.Reflection;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

// UI harness, built separately from the release. All data is simulated.
static class IconTests {
 [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,int id,IntPtr w,IntPtr l);
 [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern uint ExtractIconEx(string path,int i,out IntPtr big,out IntPtr small,uint n);
 [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr h);
 static Assembly client;
 static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
 static void Log(string text){File.AppendAllText("icons.txt",text+"\r\n");}
 static void IconIsMark(IntPtr h,string name){
  Check(h!=IntPtr.Zero,name+" icon missing");
  using(var icon=(Icon)Icon.FromHandle(h).Clone())
  using(var b=icon.ToBitmap()){
   int teal=0,white=0;
   for(int y=0;y<b.Height;y++)for(int x=0;x<b.Width;x++){
    var c=b.GetPixel(x,y);
    if(c.A>180&&c.G>80&&c.G-c.R>60&&Math.Abs(c.G-c.B)<20)teal++;
    if(c.A>180&&c.R>=200&&c.G>=200&&c.B>=200)white++;
   }
   Check(teal>b.Width*b.Height/3&&white>=2,name+" wrong logo "+teal+" "+white);
  }
 }
 static void Shell(string file){
  IntPtr big,small;
  Check(ExtractIconEx(file,0,out big,out small,1)>0,file+" resource");
  try{IconIsMark(big,file+" shell large");IconIsMark(small,file+" shell small");}
  finally{DestroyIcon(big);DestroyIcon(small);}
  Log(Path.GetFileName(file)+" shell OK");
 }
 static Form New(string name,params object[] args){return (Form)Activator.CreateInstance(client.GetType(name,true),args);}
 static void Inspect(Form f,string name,bool mark=true){
  Check(f.ShowIcon&&f.Icon!=null,name+" form");
  IconIsMark(SendMessage(f.Handle,0x7f,IntPtr.Zero,IntPtr.Zero),name+" small");
  IconIsMark(SendMessage(f.Handle,0x7f,(IntPtr)1,IntPtr.Zero),name+" large");
  if(mark)Check(f.Controls.Find("BrandMark",true).Length==1,name+" header");
  using(var b=new Bitmap(f.Width,f.Height)){
   f.DrawToBitmap(b,new Rectangle(Point.Empty,f.Size));b.Save(name+".png");
  }
  Log(name+" title and taskbar OK");
 }
 static void Window(Form f,string name,bool mark=true){
  using(f){
   f.StartPosition=FormStartPosition.Manual;f.Location=new Point(-4400,-4000);
   f.Show();Application.DoEvents();
   Inspect(f,name,mark);
   if(name=="Dashboard"){
    using(var embed=Modules.Search()){
     Check(!embed.TopLevel&&embed.Controls.Find("BrandMark",true).Length==0,"duplicate embedded mark");
    }
    for(int i=0;i<4;i++){
     bool confirm=i!=3;
     using(var dialog=new SpokenNotice(confirm?"Déconnecter Claude et ChatGPT ?":"SpokenMark",
      "L’adresse fixe et ta sélection seront conservées. Un nouveau code sera nécessaire pour autoriser à nouveau ces services.",confirm?"Déconnecter":null)){
      Exception error=null;
      dialog.Shown+=delegate{
       try{
        Check(dialog.Owner==f&&!dialog.ShowInTaskbar,"modal owner");
        Check(dialog.ActiveControl.Text==(confirm?"Annuler":"OK"),"default focus");
        Inspect(dialog,confirm?"Confirmation":"Information");
        if(i==1)dialog.Controls.OfType<Button>().Single(x=>x.Text=="Déconnecter").PerformClick();
        else if(i==2)dialog.Close();
        else ((Button)dialog.AcceptButton).PerformClick();
       }catch(Exception e){error=e;dialog.Close();}
      };
      var r=dialog.Prompt(f);if(error!=null)throw error;
      Check(r==(i==1||i==3?DialogResult.OK:DialogResult.Cancel),"dialog result "+i+" "+r);
     }
    }
    typeof(Dashboard).GetField("exiting",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(f,true);
   }
   f.Close();Application.DoEvents();
  }
 }
 [STAThread] public static int Main(string[] args){
  try{
   File.WriteAllText("icons.txt","");
   AppDomain.CurrentDomain.AssemblyResolve+=delegate(object src,ResolveEventArgs e){
    using(var s=typeof(IconTests).Assembly.GetManifestResourceStream(new AssemblyName(e.Name).Name)){
     if(s==null)return null;
     using(var m=new MemoryStream()){s.CopyTo(m);return Assembly.Load(m.ToArray());}
    }
   };
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   foreach(string path in args)Shell(path);
   client=Assembly.LoadFrom("SpokenMark-Search.exe");
   var mtype=client.GetType("Meeting",true);
   Check(Path.GetFullPath((string)mtype.GetField("Root").GetValue(null))==Path.GetFullPath("fixtures"),"private archive disallowed");
   Check(Path.GetFullPath(Speech.Root)==Path.GetFullPath("fixtures"),"private audio disallowed");
   var meeting=mtype.GetMethod("Require").Invoke(null,new object[]{"Teams_2026-12-18_09-10-11-222"});
   Window(new Dashboard(false),"Dashboard",false);
   Window(new ReaderForm(),"Transcriptions");
   Window(New("Desk",false),"Recherche");
   Window(New("NoteBox","Teams   18/12/2026   09:10","00:00:12.000"),"Note");
   Window(New("Access"),"Acces");
   Window(New("Player",meeting,0),"Lecteur");
   Window(New("RemoteWindow",null,null),"Partage");
   Log("OK");return 0;
  }catch(Exception e){Log(e.ToString());return 1;}
 }
}

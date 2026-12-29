using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.IO;

// Both UI executables embed the same icon, including when search is loaded
// as a library. WinForms borrows the icon for the lifetime of the process.
class SpokenForm:Form {
 static readonly Icon appIcon=ReadIcon();
 static Icon ReadIcon(){
  using(var s=typeof(SpokenForm).Assembly.GetManifestResourceStream("SpokenMark.ico")){
   return s==null?Icon.ExtractAssociatedIcon(Application.ExecutablePath):new Icon(s,SystemInformation.IconSize);
  }
 }
 public SpokenForm(){ShowIcon=true;Icon=appIcon;}
}
sealed class BrandMark:Control {
 public BrandMark(){SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);Name="BrandMark";TabStop=false;AccessibleRole=AccessibleRole.Graphic;AccessibleName="SpokenMark";}
 protected override void OnPaint(PaintEventArgs e){Ui.DrawMark(e.Graphics,ClientRectangle,Ui.Teal);}
}
static class Ui {
 public static readonly Color Ink=Color.FromArgb(22,39,58),Muted=Color.FromArgb(79,98,118),Teal=Color.FromArgb(0,104,97),Mint=Color.FromArgb(222,244,238),Paper=Color.FromArgb(243,246,249),Edge=Color.FromArgb(211,222,230),Red=Color.FromArgb(181,42,61);
 public const AnchorStyles LT=AnchorStyles.Left|AnchorStyles.Top,RT=AnchorStyles.Right|AnchorStyles.Top,LR=LT|AnchorStyles.Right,All=LR|AnchorStyles.Bottom,LB=AnchorStyles.Left|AnchorStyles.Bottom,RB=AnchorStyles.Right|AnchorStyles.Bottom,LRB=LB|AnchorStyles.Right;
 public static Font Face(float pt=10,bool bold=false){return new Font(bold?"Segoe UI Semibold":"Segoe UI",pt,FontStyle.Regular);}
 public static void Mark(Control p,int x,int y,int side){Put(p,new BrandMark(),x,y,side,side);}
 public static void DrawMark(Graphics g,Rectangle bounds,Color fill){
  var state=g.Save();
  try{
   g.TranslateTransform(bounds.Left,bounds.Top);
   g.ScaleTransform(bounds.Width/36f,bounds.Height/36f);
   g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;
   using(var shape=Round(new Rectangle(0,0,36,36),10))
   using(var brush=new SolidBrush(fill))
   using(var p=new Pen(Color.White,3){StartCap=LineCap.Round,EndCap=LineCap.Round}){
    g.FillPath(brush,shape);
    if(bounds.Width==16&&bounds.Height==16){
     // Keep a full pixel of contrast between bars in the smallest caption.
     g.SmoothingMode=SmoothingMode.None;g.PixelOffsetMode=PixelOffsetMode.Default;
     g.ScaleTransform(36f/16f,36f/16f);
     g.FillRectangle(Brushes.White,2,6,1,4);
     g.FillRectangle(Brushes.White,4,4,2,8);
     g.FillRectangle(Brushes.White,7,2,2,12);
     g.FillRectangle(Brushes.White,10,5,2,6);
     using(var mint=new SolidBrush(Color.FromArgb(146,245,206)))
      g.FillPolygon(mint,new Point[]{new Point(12,1),new Point(14,1),new Point(14,7),new Point(13,6),new Point(12,7)});
    }else{
     int[] bars={3,7,11,6};
     for(int i=0;i<bars.Length;i++)g.DrawLine(p,7+i*5,18-bars[i],7+i*5,18+bars[i]);
     using(var mint=new SolidBrush(Color.FromArgb(146,245,206)))
      g.FillPolygon(mint,new Point[]{new Point(26,3),new Point(31,3),new Point(31,16),new Point(28,13),new Point(26,16)});
    }
   }
  }finally{g.Restore(state);}
 }
 public static T Put<T>(Control parent,T v,int x,int y,int w,int h,AnchorStyles a=LT) where T:Control{
  v.SetBounds(x,y,w,h);parent.Controls.Add(v);v.Anchor=a;return v;
 }
 public static Label Text(Control p,string s,int x,int y,int w,int h,float size=10,bool bold=false,AnchorStyles a=LT){
  return Put(p,new Label{Text=s,AutoEllipsis=true,Font=Face(size,bold),TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false,ForeColor=bold?Ink:Muted},x,y,w,h,a);
 }
 public static FlatButton Action(Control p,string s,int x,int y,int w,int h,Action click=null,bool main=false,AnchorStyles a=LT){
  var b=Put(p,new FlatButton{Text=s,BackColor=main?Teal:Color.White,ForeColor=main?Color.White:Ink},x,y,w,h,a);
  if(click!=null)b.Click+=delegate{click();};return b;
 }
 public static GraphicsPath Round(Rectangle r,int radius){
  var path=new GraphicsPath();int d=radius*2;
  path.AddArc(r.X,r.Y,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);
  path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.X,r.Bottom-d,d,d,90,90);path.CloseFigure();return path;
 }
 public static void Box(Graphics g,Rectangle bounds,Color fill,Color edge,int radius=9){
  g.SmoothingMode=SmoothingMode.AntiAlias;
  using(var path=Round(bounds,radius))using(var brush=new SolidBrush(fill))using(var line=new Pen(edge)){g.FillPath(brush,path);g.DrawPath(line,path);}
 }
 public static void LabelAt(Graphics g,string s,Font f,Color c,int x,int y,int w,int h,bool right=false){
  if(w<2||h<2)return;
  TextRenderer.DrawText(g,s,f,new Rectangle(x,y,w,h),c,TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|(right?TextFormatFlags.Right:TextFormatFlags.Left));
 }
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessage(IntPtr h,int id,IntPtr p,string s);
 public static void Hint(TextBox v,string t){
  v.AccessibleName=t;v.HandleCreated+=delegate{SendMessage(v.Handle,0x1501,new IntPtr(1),t);};
  if(v.IsHandleCreated)SendMessage(v.Handle,0x1501,new IntPtr(1),t);
 }
 public static void Field(Control parent,TextBox input,int x,int y,int w,int h,AnchorStyles a){
  var outer=Put(parent,new Sheet(),x,y,w,h,a);
  input.BorderStyle=BorderStyle.None;input.ForeColor=Ink;
  Put(outer,input,12,(h-input.PreferredHeight)/2,w-24,input.PreferredHeight,LR);
  input.GotFocus+=delegate{outer.Highlight=true;outer.Invalidate();};
  input.LostFocus+=delegate{outer.Highlight=false;outer.Invalidate();};
  outer.MouseDown+=delegate{input.Focus();};
 }
 public static void SizeWindow(Form f,int w,int h,int minW=922,int minH=566){
  var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
  f.MinimumSize=f.SizeFromClientSizePublic(minW,minH);
  f.ClientSize=new Size(Math.Min(w,screen.Width-35),Math.Min(h,screen.Height-60));
  f.StartPosition=FormStartPosition.CenterScreen;
 }
 static Size SizeFromClientSizePublic(this Form f,int w,int h){return new Size(w+f.Width-f.ClientSize.Width,h+f.Height-f.ClientSize.Height);}
 public static void Folder(string path){try{ProcessFolder(path);}catch(Exception e){Alert(Form.ActiveForm,e.Message,Lang.T("Dossier indisponible","Folder unavailable"));}}
 public static void Alert(Control owner,string body,string title="SpokenMark"){
  using(var d=new SpokenNotice(title,body,null))d.Prompt(owner);
 }
 public static bool Confirm(Control owner,string title,string body,string action){
  using(var d=new SpokenNotice(title,body,action))return d.Prompt(owner)==DialogResult.OK;
 }
 static void ProcessFolder(string path){System.Diagnostics.Process.Start("explorer.exe","\""+Directory.CreateDirectory(path).FullName+"\"");}
}
sealed class SpokenNotice:SpokenForm {
 public SpokenNotice(string title,string body,string action){
  Text="SpokenMark";Font=Ui.Face();BackColor=Ui.Paper;ForeColor=Ui.Ink;
  FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=MinimizeBox=false;
  AutoScaleMode=AutoScaleMode.None;
  const int width=500;
  int height=Math.Max(46,Math.Min(230,TextRenderer.MeasureText(body,Font,new Size(width-48,10000),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+10));
  ClientSize=new Size(width,148+height);
  Ui.Mark(this,24,20,32);
  Ui.Text(this,title,68,15,width-90,42,13,true);
  var content=Ui.Put(this,new Panel{AutoScroll=true},24,65,width-48,height);
  Ui.Put(content,new Label{AutoSize=true,Text=body,MaximumSize=new Size(width-68,0),UseMnemonic=false},0,0,width-68,height);
  var safe=Ui.Action(this,action==null?"OK":Lang.T("Annuler","Cancel"),action==null?356:186,87+height,120,39,null,action==null);
  safe.DialogResult=action==null?DialogResult.OK:DialogResult.Cancel;
  AcceptButton=CancelButton=safe;ActiveControl=safe;
  if(action!=null)Ui.Action(this,action,316,87+height,160,39,null,true).DialogResult=DialogResult.OK;
 }
 public DialogResult Prompt(Control owner){
  var top=owner==null?Form.ActiveForm:owner.TopLevelControl as Form;
  bool owned=top!=null&&top.Visible&&!top.IsDisposed;
  ShowInTaskbar=!owned;StartPosition=owned?FormStartPosition.CenterParent:FormStartPosition.CenterScreen;
  return owned?ShowDialog(top):ShowDialog();
 }
}
class FlatButton:Button{
 bool over,down;public bool Quiet{get;set;}
 public FlatButton(){
  DoubleBuffered=true;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;
  Cursor=Cursors.Hand;Font=Ui.Face(10,true);BackColor=Color.White;ForeColor=Ui.Ink;
 }
 protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
 protected override void OnMouseLeave(EventArgs e){over=down=false;Invalidate();base.OnMouseLeave(e);}
 protected override void OnMouseDown(MouseEventArgs e){down=true;Invalidate();base.OnMouseDown(e);}
 protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.Clear(Parent==null?Ui.Paper:Parent.BackColor);
  var fill=Enabled?BackColor:Color.FromArgb(235,240,244);
  if(Enabled&&(over||down))fill=ForeColor==Color.White?ControlPaint.Dark(fill,down?.22f:.06f):Ui.Mint;
  Ui.Box(g,new Rectangle(0,0,Width-1,Height-1),fill,Quiet||BackColor!=Color.White?fill:Ui.Edge,7);
  TextRenderer.DrawText(g,Text,Font,ClientRectangle,Enabled?ForeColor:Color.FromArgb(108,124,141),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
  if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(4,4,Width-8,Height-8),ForeColor,fill);
 }
}
class Switch:CheckBox{
 public Switch(){DoubleBuffered=true;AutoSize=false;Cursor=Cursors.Hand;Font=Ui.Face(10.5f,true);ForeColor=Ui.Ink;}
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.Clear(Parent.BackColor);int y=(Height-22)/2;
  Color c=Enabled?(Checked?Ui.Teal:Color.FromArgb(114,132,152)):Color.FromArgb(155,171,184);
  Ui.Box(g,new Rectangle(1,y,39,22),c,c,11);g.FillEllipse(Brushes.White,Checked?21:4,y+3,16,16);
  Ui.LabelAt(g,Text,Font,Enabled?ForeColor:Ui.Muted,53,0,Width-54,Height);
  if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle);
 }
 protected override void OnCheckedChanged(EventArgs e){base.OnCheckedChanged(e);Invalidate();}
}
class Sheet:Panel{
 public bool Highlight;
 public Sheet(){BackColor=Color.White;DoubleBuffered=ResizeRedraw=true;}
 protected override void OnPaintBackground(PaintEventArgs e){e.Graphics.Clear(Parent==null?Ui.Paper:Parent.BackColor);if(Width>24&&Height>24)Ui.Box(e.Graphics,new Rectangle(0,0,Width-1,Height-1),BackColor,Highlight?Ui.Teal:Ui.Edge,Height<48?7:12);}
}

// Only application labels pass through this helper. Stored transcripts, MCP wire
// values, meeting identifiers and privacy preferences keep their original form.
internal static class Lang {
 internal static string Folder {
  get{
#if TEST
   return AppDomain.CurrentDomain.BaseDirectory;
#else
   return UserData.Root;
#endif
  }
 }
 internal static string Preference {
  get{
   try{var s=File.ReadAllText(Path.Combine(Folder,"language.txt")).Trim();if(s=="en"||s=="fr")return s;}catch{}
   return "auto";
  }
 }
 static bool Choose(){
  string pref=Preference;
#if TEST
  return pref=="en";
#else
  return pref=="en"||(pref=="auto"&&System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName!="fr");
#endif
 }
 internal static readonly bool English=Choose();
 public static string T(string fr,string en){return English?en:fr;}
 public static string Speaker(string name){return English&&name=="Moi"?"Me":name;}
 public static string State(string value){
  if(!English)return value;
  return value.Replace("Transcription terminée","Transcription complete").Replace("WAV conservé","WAV kept")
   .Replace("Analyse","Analyzing").Replace("Moi","Me").Replace("Vérification FLAC","Checking FLAC")
   .Replace("En attente","Waiting").Replace("En direct","Live").Replace("Direct","Live")
   .Replace("attente de parole","waiting for speech").Replace("Chiffrement local","Encrypting locally")
   .Replace("Échec","Failed").Replace("Mémoire faible","Low memory").Replace("reprise automatique","auto resume").Replace("CPU éco","Low-memory CPU");
 }
}

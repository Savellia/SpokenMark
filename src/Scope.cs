using System;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;

class ScopeView : Control {
 readonly Color[] colors={Color.FromArgb(0,205,177),Color.FromArgb(117,170,255),Color.FromArgb(207,163,255)};
 readonly string[] titles={"Participants",Lang.T("Mon microphone","My microphone"),Lang.T("Mixage","Mix")};
 readonly string[] origins={Lang.T("Son de la réunion","Meeting audio"),Lang.T("Entrée Windows","Windows input"),Lang.T("Participants et micro","Participants and microphone")};
 readonly int[,] history=new int[3,200];
 readonly int[] peak=new int[3];
 int next;
 bool active;
 string micState="";
 public ScopeView(){DoubleBuffered=true;ResizeRedraw=true;BackColor=Color.FromArgb(17,30,48);}
 public void ResetScope(){
  Array.Clear(history,0,history.Length);Array.Clear(peak,0,3);next=0;active=false;
  origins[0]=Lang.T("Son de la réunion","Meeting audio");origins[1]=Lang.T("Entrée Windows","Windows input");micState="";Invalidate();
 }
 public void SetSource(string remote,string mic){active=true;origins[0]=remote;origins[1]=mic;}
 public void UpdateScope(Capture c,bool enabled){
  micState=!enabled?Lang.T("Coupé","Muted"):c.MicStatus;
  int target=(int)(c.Time.TotalMilliseconds/50)-5;
  next=Math.Max(next,target-200);
  while(next<target){
   int[] frame=c.ReadPeaks(next*800L);
   for(int k=0;k<3;k++){
    if(k==1&&micState!="")frame[k]=peak[k]=0;
    history[k,next%200]=frame[k];peak[k]=Math.Max(frame[k],(int)(peak[k]*.78));
   }
   next++;
  }
  Invalidate();
 }
 static double Db(int v){return 20*Math.Log10(Math.Max(1,v)/32768.0);}
 Font label=Ui.Face(11,true),small=Ui.Face(9.4f),metric=Ui.Face(10,true);
 protected override void Dispose(bool disposing){if(disposing){label.Dispose();small.Dispose();metric.Dispose();}base.Dispose(disposing);}
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.Clear(Ui.Paper);if(Width<450||Height<130)return;
  var navy=Color.FromArgb(21,37,56);var faint=Color.FromArgb(173,193,211);
  Ui.Box(g,new Rectangle(0,0,Width-1,Height-1),navy,navy,14);
  int hh=Height/3,waveStart=Math.Min(330,(int)(Width*.34)),end=Width-191;
  using(var grid=new Pen(Color.FromArgb(44,63,83)))using(var rule=new Pen(Color.FromArgb(64,85,104)))
  using(var empty=new SolidBrush(Color.FromArgb(54,75,95))){
   for(int k=0;k<3;k++){
    int y=k*hh,center=y+hh/2;
    using(var brush=new SolidBrush(colors[k])){
     if(k!=0)g.DrawLine(grid,22,y,Width-22,y);
     g.FillEllipse(brush,23,center-14,9,9);
     Ui.LabelAt(g,titles[k],label,Color.White,42,center-23,waveStart-55,25);
     Ui.LabelAt(g,origins[k],small,faint,42,center+2,waveStart-53,23);
     string db=!active?Lang.T("En attente","Waiting"):k==1&&micState!=""?micState:peak[k]<10?"Silence":Db(peak[k]).ToString("0.0")+" dBFS";
     Ui.LabelAt(g,db,metric,peak[k]>=32760?Color.Orange:colors[k],end+10,center-26,Width-end-35,24,true);
     for(int i=0;i<=10;i++){int x=waveStart+(end-waveStart)*i/10;g.DrawLine(grid,x,y+14,x,y+hh-14);}
     g.DrawLine(rule,waveStart,center,end,center);
     for(int i=0;i<200;i++){
      int v=history[k,(next+i)%200];if(v<10)continue;
      int h=Math.Max(1,(int)((hh*.40)*Math.Pow(v/32768.0,.38)));
      g.FillRectangle(brush,waveStart+i*(end-waveStart)/200f,center-h,Math.Max(1,(end-waveStart)/200f-.65f),h*2);
     }
     double fill=active&&(k!=1||micState=="")?(Db(peak[k])+60)/60:0;
     for(int i=0;i<28;i++)g.FillRectangle(i<fill*28?(i>=26?Brushes.Orange:brush):empty,Width-164+i*5,center+8,3,10);
    }
   }
  }
 }
}

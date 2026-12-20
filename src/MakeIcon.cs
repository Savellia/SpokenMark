using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

// Build-time only. Small images use 32-bit DIBs for .NET Framework,
// larger Explorer thumbnails use the PNG format supported by Windows.
static class MakeIcon {
 static byte[] Frame(int size){
  using(var b=new Bitmap(size,size,PixelFormat.Format32bppArgb))
  using(var stream=new MemoryStream())
  using(var w=new BinaryWriter(stream)){
   using(var g=Graphics.FromImage(b))Ui.DrawMark(g,new Rectangle(0,0,size,size),Ui.Teal);
   if(size>=64)b.Save(stream,ImageFormat.Png);
   else{
    int stride=(size+31)/32*4;
    w.Write(40);w.Write(size);w.Write(size*2);w.Write((short)1);w.Write((short)32);
    w.Write(0);w.Write(4*size*size);w.Write(new byte[16]);
    var mask=new byte[size*stride];
    for(int y=0;y<size;y++)for(int x=0;x<size;x++){
     var c=b.GetPixel(x,size-1-y);
     w.Write(c.ToArgb());
     if(c.A==0)mask[y*stride+x/8]|=(byte)(128>>(x%8));
    }
    w.Write(mask);
   }
   return stream.ToArray();
  }
 }
 static byte[] Png(int n){
  using(var image=new Bitmap(n,n,PixelFormat.Format32bppArgb))
  using(var m=new MemoryStream()){
   using(var g=Graphics.FromImage(image))Ui.DrawMark(g,new Rectangle(0,0,n,n),Ui.Teal);
   image.Save(m,ImageFormat.Png);return m.ToArray();
  }
 }
 public static void Main(string[] args){
  if(args.Length==2){
   Directory.CreateDirectory(args[1]);
   foreach(int side in new[]{44,50,150,256,512})File.WriteAllBytes(Path.Combine(args[1],"mark-"+side+".png"),Png(side));
  }
  int[] sizes={16,20,24,28,32,36,40,48,64,96,128,256};
  var frames=Array.ConvertAll(sizes,Frame);
  using(var output=new BinaryWriter(File.Create(args[0]))){
   output.Write((short)0);output.Write((short)1);output.Write((short)sizes.Length);
   int offset=6+sizes.Length*16;
   for(int i=0;i<sizes.Length;i++){
    output.Write((byte)sizes[i]);output.Write((byte)sizes[i]);output.Write((short)0);
    output.Write((short)1);output.Write((short)32);output.Write(frames[i].Length);output.Write(offset);
    offset+=frames[i].Length;
   }
   foreach(var f in frames)output.Write(f);
  }
 }
}

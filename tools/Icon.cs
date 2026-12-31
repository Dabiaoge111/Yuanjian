using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
class MakeIcon {
 static byte[] Mark(int size) {
   using(var img = new Bitmap(size,size))
   using(var g = Graphics.FromImage(img))
   using(var ink = new LinearGradientBrush(new Rectangle(0,0,100,100),Color.FromArgb(94,153,232),Color.FromArgb(83,74,184),45f))
   using(var line = new Pen(Color.White,7f))
   using(var shape = new GraphicsPath())
   using(var output = new MemoryStream()) {
    g.SmoothingMode = SmoothingMode.AntiAlias;
    g.ScaleTransform(size/100f,size/100f);
    line.StartCap=line.EndCap=LineCap.Round;
    for(int i=0;i<4;i++) shape.AddArc(i==0||i==3?2:54,i<2?2:54,44,44,180+i*90,90);
    shape.CloseFigure();
    g.FillPath(ink,shape);
    g.DrawBezier(line,18,77,32,32,68,68,82,23);
    img.Save(output,ImageFormat.Png);
    return output.ToArray();
   }
 }
 static void Main() {
   int[] sizes={16,24,32,48,64,128,256};
   byte[][] images=Array.ConvertAll(sizes,Mark);
   using(var w=new BinaryWriter(File.Create("build/yuanjian.ico"))) {
    w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
    int start=6+16*sizes.Length;
    for(int i=0;i<sizes.Length;i++) {
     w.Write((byte)sizes[i]);w.Write((byte)sizes[i]);w.Write((short)0);
     w.Write((short)1);w.Write((short)32);w.Write(images[i].Length);w.Write(start);
     start+=images[i].Length;
    }
    foreach(var data in images) w.Write(data);
   }
 }
}

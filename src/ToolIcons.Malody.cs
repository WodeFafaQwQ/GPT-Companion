using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace DragonCompanion {
public static partial class LineIcons {
 // Malody V's mark is a blue M with a white highlight. Selecting only white
 // pixels loses both legs of the M; trace the full bright mark instead.
 public static Bitmap OutlineMalody(Bitmap source,int size=64){int width=source.Width+2,height=source.Height+2;var mask=new float[width*height];
  for(int y=0;y<source.Height;y++)for(int x=0;x<source.Width;x++){var c=source.GetPixel(x,y);float value=Math.Max(c.R,Math.Max(c.G,c.B));mask[(y+1)*width+x+1]=c.A/255f*Math.Max(0,Math.Min(1,(value-80)/80f));}
  // Drop tiny detached glints and compression specks, preserving the M and
  // the distinct downward triangle above it at their original positions.
  var seen=new bool[mask.Length];for(int i=0;i<mask.Length;i++){if(seen[i]||mask[i]<.5f)continue;var pixels=new List<int>();var queue=new Queue<int>();queue.Enqueue(i);seen[i]=true;while(queue.Count>0){int p=queue.Dequeue();pixels.Add(p);foreach(int n in new[]{p-1,p+1,p-width,p+width})if(n>=0&&n<mask.Length&&!seen[n]&&mask[n]>=.5f){seen[n]=true;queue.Enqueue(n);}}if(pixels.Count<source.Width*source.Height*.0015f)foreach(int p in pixels)mask[p]=0;}
  const int supersample=4;var output=new Bitmap(size,size,PixelFormat.Format32bppArgb);using(var high=new Bitmap(size*supersample,size*supersample,PixelFormat.Format32bppArgb))using(var g=Graphics.FromImage(high)){g.ScaleTransform(supersample,supersample);g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;using(var outer=Theme.Round(new RectangleF(0,0,size,size),size*.19f)){g.SetClip(outer);g.FillPath(Brushes.White,outer);using(var pen=new Pen(Theme.Purple,Math.Max(1.1f,size/48f))){pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
    // Scale only the mark, keeping the established rounded frame unchanged.
    var saved=g.Save();g.TranslateTransform(size*.05f,size*.05f);g.ScaleTransform(.9f,.9f);
    var shadow=g.Save();g.TranslateTransform(size*.012f,size*.018f);using(var shade=new SolidBrush(Color.FromArgb(38,102,70,165)))using(var edge=new Pen(Color.FromArgb(24,102,70,165),pen.Width*2.1f))DrawContours(g,mask,width,height,source.Width,source.Height,size,edge,false,shade);g.Restore(shadow);
    using(var face=new LinearGradientBrush(new PointF(size*.16f,0),new PointF(size*.82f,size),Color.FromArgb(253,250,255),Color.FromArgb(214,197,240)))DrawContours(g,mask,width,height,source.Width,source.Height,size,pen,false,face,shape=>{
     var clip=g.Save();g.SetClip(shape,CombineMode.Intersect);Func<float,float,PointF> p=(x,y)=>new PointF(x*size/256f,y*size/256f);
     using(var side=new SolidBrush(Color.FromArgb(76,143,111,191))){g.FillPolygon(side,new[]{p(17,22),p(32,44),p(32,191),p(65,215),p(65,229),p(17,193)});g.FillPolygon(side,new[]{p(240,22),p(225,44),p(225,191),p(190,216),p(190,229),p(240,193)});}
     using(var highlight=new Pen(Color.FromArgb(220,255,255,255),size*.014f)){highlight.LineJoin=LineJoin.Round;g.DrawLines(highlight,new[]{p(32,26),p(53,26),p(128,122),p(203,26),p(225,26)});}
     using(var crease=new Pen(Color.FromArgb(76,132,98,183),size*.008f)){crease.LineJoin=LineJoin.Round;g.DrawLines(crease,new[]{p(32,44),p(128,162),p(225,44)});g.DrawLine(crease,p(128,162),p(128,211));}
     g.Restore(clip);
    });g.Restore(saved);
    float inset=pen.Width/2;using(var frame=Theme.Round(new RectangleF(inset,inset,size-pen.Width,size-pen.Width),size*.19f-inset))g.DrawPath(pen,frame);
   }}using(var target=Graphics.FromImage(output)){target.CompositingMode=CompositingMode.SourceCopy;target.InterpolationMode=InterpolationMode.HighQualityBicubic;target.DrawImage(high,new Rectangle(0,0,size,size));}}return output;
 }
}
}

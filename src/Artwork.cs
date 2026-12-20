using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

internal static class Art
{
    internal static readonly Color Ink=Color.FromArgb(19,23,33);
    internal static readonly Color Card=Color.FromArgb(31,37,51);
    internal static readonly Color Pale=Color.FromArgb(240,244,251);
    internal static readonly Color Muted=Color.FromArgb(167,178,199);
    internal static readonly Color[] Tint={ Color.FromArgb(93,232,200), Color.FromArgb(122,194,249) };
    internal static readonly Color Blue=Color.FromArgb(12,101,171);
    internal static readonly Color Low=Color.FromArgb(255,176,107);

    internal static GraphicsPath Rect(float x,float y,float w,float h,float r)
    {
        var path=new GraphicsPath();
        float s=2*r;
        path.AddArc(x,y,s,s,180,90);
        path.AddArc(x+w-s,y,s,s,270,90);
        path.AddArc(x+w-s,y+h-s,s,s,0,90);
        path.AddArc(x,y+h-s,s,s,90,90);
        path.CloseFigure();
        return path;
    }

    internal static void Box(Graphics g, Color color, float x,float y,float w,float h,float r)
    {
        Rounded.Fill(g,color,x,y,w,h,r);
    }

    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    // At small sizes keep the case upright and its edges on the pixel grid.
    internal static void Brand(Graphics g,float x,float y,float side)
    {
        var state=g.Save();
        g.TranslateTransform(x,y);
        g.ScaleTransform(side/64f,side/64f);
        bool small=side<=20;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        if(!small)
        {
            g.TranslateTransform(32,32);
            g.RotateTransform(12);
            g.ScaleTransform(.96f,.96f);
            g.TranslateTransform(-32,-32);
        }
        float left=small?12:13, width=64-2*left;
        Box(g,Color.FromArgb(6,81,158),22,1,20,12,4);
        Box(g,Color.FromArgb(64,196,242),23,1,18,9,3);
        Box(g,Color.FromArgb(8,63,148),left,8,width,54,10);
        using(var face=Rect(left,7,width,52,10))
        using(var paint=new LinearGradientBrush(new Point(20,7),new Point(43,58),
            Color.FromArgb(28,220,217),Color.FromArgb(15,86,216)))
        {
            paint.WrapMode=WrapMode.TileFlipXY;
            g.FillPath(paint,face);
            if(!small)
                using(var rim=new Pen(Color.FromArgb(106,202,255,255),1))
                    g.DrawPath(rim,face);
        }
        using(var bolt=new GraphicsPath())
        {
            bolt.AddPolygon(new[]{new PointF(36,14),new PointF(20,36),new PointF(31,36),
                new PointF(28,52),new PointF(44,30),new PointF(33,30)});
            using(var shadow=new SolidBrush(Color.FromArgb(76,0,44,124)))
            {
                g.TranslateTransform(0,1.5f);
                g.FillPath(shadow,bolt);
                g.TranslateTransform(0,-1.5f);
            }
            g.FillPath(Brushes.White,bolt);
            using(var edge=new Pen(Color.White,small?3.5f:2.4f){LineJoin=LineJoin.Round})
                g.DrawPath(edge,bolt);
        }
        g.Restore(state);
    }
    internal static Bitmap LogoPixels(int side)
    {
        return VectorPixels(side,side,side<64?6:3,g=>Brand(g,0,0,side));
    }
    static Bitmap VectorPixels(int width,int height,int factor,Action<Graphics> draw)
    {
        var result=new Bitmap(width,height);
        using(var large=new Bitmap(width*factor,height*factor))
        using(var vector=Graphics.FromImage(large))
        using(var output=Graphics.FromImage(result))
        using(var edges=new System.Drawing.Imaging.ImageAttributes())
        {
            vector.PixelOffsetMode=PixelOffsetMode.Half;
            vector.ScaleTransform(factor,factor);
            vector.SmoothingMode=SmoothingMode.AntiAlias;
            draw(vector);
            output.InterpolationMode=InterpolationMode.HighQualityBicubic;
            output.PixelOffsetMode=PixelOffsetMode.Half;
            edges.SetWrapMode(WrapMode.TileFlipXY);
            output.DrawImage(large,new Rectangle(0,0,width,height),0,0,large.Width,large.Height,GraphicsUnit.Pixel,edges);
        }
        return result;
    }
    internal static Icon Logo(int side)
    {
        using(var bmp=LogoPixels(side))
        {
            IntPtr hIcon=bmp.GetHicon();
            try { using (var icon=Icon.FromHandle(hIcon)) return (Icon)icon.Clone(); }
            finally { DestroyIcon(hIcon); }
        }
    }

    internal static void Device(Graphics g,int index,int x,int y,Color color,bool light)
    {
        // Supersample rotated silhouettes and keys without resampling any text.
        float s;
        using(var matrix=g.Transform) s=matrix.Elements[0];
        using(var image=VectorPixels((int)Math.Ceiling(94*s),(int)Math.Ceiling(76*s),4,paint=>{
            paint.ScaleTransform(s,s);
            PaintDevice(paint,index,8,10,color,light);
        }))
        {
            var origin=new[]{new PointF(x-8,y-10)};
            // DrawImageUnscaled already accounts for the child window's viewport.
            using(var matrix=g.Transform) matrix.TransformPoints(origin);
            var state=g.Save();
            g.ResetTransform();
            g.DrawImageUnscaled(image,Point.Round(origin[0]));
            g.Restore(state);
        }
    }
    static void PaintDevice(Graphics g,int index,int x,int y,Color color,bool light)
    {
        var state=g.Save();
        g.TranslateTransform(x,y);
        Color depth=index==0?Color.FromArgb(25,112,111):Color.FromArgb(36,96,142);
        Color face=index==0?Color.FromArgb(146,248,220):Color.FromArgb(216,237,251);
        if(index==1)
        {
            g.TranslateTransform(38,27);
            g.RotateTransform(-10);
            using(var shear=new Matrix(1,0,-0.15f,1,0,0)) g.MultiplyTransform(shear);
            Box(g,Color.FromArgb(light?18:50,Color.Black),-37,-13,77,38,7);
            Box(g,depth,-38,-18,76,40,6);
            Box(g,color,-38,-18,76,36,6);
            Box(g,depth,-34,-14,68,28,3);
            for(int j=0;j<4;j++)
            for(int k=0;k<11;k++)
            {
                if(j==3 && k>2 && k<8) continue;
                float keyWidth=j==3 && k==2 ? 35:5;
                Color key=(j==0 && k==0) || (j==2 && k==10) ? Color.FromArgb(114,240,210):j==3 ? color:face;
                Box(g,key,-32.5f+k*6,-12+j*6.4f,keyWidth,5.1f,1.1f);
            }
        }
        else
        {
            g.TranslateTransform(24,28);
            g.RotateTransform(20);
            Box(g,Color.FromArgb(light?18:50,Color.Black),-17,-23,39,55,18);
            Box(g,depth,-19,-27,38,57,18);
            using(var shell=Rect(-19,-28,38,54,18))
            using(var fill=new LinearGradientBrush(new Point(-17,-10),new Point(19,5),face,color))
                g.FillPath(fill,shell);
            using(var p=new Pen(depth,1.5f))
            {
                g.DrawLine(p,0,-28,0,-4);
                g.DrawBezier(p,-19,-5,-4,-1,4,-1,19,-5);
            }
            Box(g,depth,-3.5f,-20,7,13,3.5f);
            Box(g,face,-1.3f,-18,2.6f,7,1.3f);
            Box(g,Color.FromArgb(110,depth),-2,14,4,4,2);
        }
        g.Restore(state);
    }

    static void Lightning(Graphics g,float x,float y,float height,Color color)
    {
        var st=g.Save();
        g.TranslateTransform(x,y);
        g.ScaleTransform(height/16,height/16);
        var shape=new PointF[]{new PointF(0,-7.5f),new PointF(5.5f,-7.5f),new PointF(1,-1.7f),
            new PointF(5.5f,-1.7f),new PointF(-2.8f,8),new PointF(-1.2f,1.3f),new PointF(-5.4f,1.3f)};
        using(var fill=new SolidBrush(color)) g.FillPolygon(fill,shape);
        g.Restore(st);
    }
    internal static void ChargeBadge(Graphics g,float x,float y, Color foreground,Color surface)
    {
        Box(g,surface,x-12,y-12,24,24,12);
        Lightning(g,x,y,16,foreground);
    }

    // Clip only the device strokes under the bolt. The gap stays transparent
    // on both wallpaper and settings backgrounds, with no second ink color.
    static void ClipBolt(Graphics g,float x,float y)
    {
        using(var path=new GraphicsPath())
        {
            path.AddPolygon(new[]{new PointF(x-1,y-7),new PointF(x+6,y-7),
                new PointF(x+6,y+8),new PointF(x-4,y+8),new PointF(x-3,y+2),
                new PointF(x-6,y+2)});
            g.SetClip(path,CombineMode.Exclude);
        }
    }

    // Keep percentages stationary when the charging state changes.
    internal static void Readout(Graphics g,Tray owner,float center,float y,Color keyboard,Color mouse)
    {
        if(owner.Mask==0) { Mini(g,6,center,y,keyboard); return; }
        using(var font=new Font("Segoe UI",12,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var format=new StringFormat(StringFormat.GenericTypographic))
        {
            format.FormatFlags|=StringFormatFlags.NoWrap;
            var text=new string[2];
            int gap=owner.Mask==3?14:0;
            int total=gap;
            int[] span=new int[2];
            for(int i=0;i<2;i++)
            {
                if((owner.Mask&(1<<i))==0) continue;
                var r=owner.Last[i];
                text[i]=r==null?"—":r.Level+"%";
                int digits=(int)Math.Ceiling(g.MeasureString(text[i],font,100,format).Width);
                span[i]=(i==1?16:11)+8+digits;
                total+=span[i];
            }
            // Both 100% readings must fit the same five pinned cells.
            if(gap>0 && total>110)
            {
                int trim=Math.Min(gap-6,total-110);
                total-=trim;
                gap-=trim;
            }
            float x=(float)Math.Round(center-total/2f);
            for(int i=1;i>=0;i--)
            {
                if(text[i]==null) continue;
                Color ink=i==1 ? keyboard:mouse;
                if(owner.Stale[i]) ink=Color.FromArgb(190,ink);
                float start=x;
                using(var pen=new Pen(ink,1.15f) {LineJoin=LineJoin.Round})
                using(var brush=new SolidBrush(ink))
                {
                    bool charging=owner.IsCharging(i);
                    float boltX=x+(i==1?15:10), boltY=y+3;
                    var state=g.Save();
                    if(charging) ClipBolt(g,boltX,boltY);
                    if(i==1)
                    {
                        using(var frame=Rect(x+0.5f,y-5.5f,15,11,1.4f)) g.DrawPath(pen,frame);
                        for(int k=0;k<5;k++) for(int row=0;row<2;row++)
                            g.FillRectangle(brush,x+2.35f+k*2.5f,y-3.4f+row*2.55f,1.35f,1.35f);
                        g.FillRectangle(brush,x+4,y+2,8,1.2f);
                        x+=16;
                    }
                    else
                    {
                        using(var frame=Rect(x+0.5f,y-7.5f,10,15,5)) g.DrawPath(pen,frame);
                        g.DrawLine(pen,x+5.5f,y-5,x+5.5f,y-2);
                        x+=11;
                    }
                    g.Restore(state);
                    if(charging) Lightning(g,boltX,boltY,12,ink);
                    g.DrawString(text[i],font,brush,x+8,y-8,format);
                }
                x=start+span[i]+gap;
            }
        }
    }

    internal static void Mini(Graphics g,int index,float x,float y, Color color)
    {
        var st=g.Save();
        g.TranslateTransform(x,y);
        using(var p=new Pen(color,1.6f) {StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
        {
            if(index==2)
            {
                using(var shape=Rect(-3,-8,6,11,3)) g.DrawPath(p,shape);
                g.DrawArc(p,-6,-6,12,12,0,180);
                g.DrawLine(p,0,6,0,9);
            }
            if(index==3)
            {
                for(int i=0;i<3;i++) g.DrawArc(p,-11+i*3,-7+i*3,22-i*6,22-i*6,225,90);
                Box(g,color,-1,4,2,2,1);
            }
            if(index==4)
            {
                g.DrawArc(p,-8,-7,16,16,-53,286);
                g.DrawLine(p,0,-9,0,0);
            }
            if(index==5)
            {
                g.DrawLines(p,new[]{new Point(-5,2),new Point(0,-3),new Point(5,2)});
            }
            if(index==6)
            {
                using(var shape=Rect(-9,-5,16,10,2)) g.DrawPath(p,shape);
                g.DrawLine(p,9,-1,9,1);
                Box(g,color,-7,-3,9,6,1);
            }
            if(index==7)
            {
                g.DrawPolygon(p,new[]{new Point(-8,-3),new Point(-5,-3),new Point(0,-7),new Point(0,7),new Point(-5,3),new Point(-8,3)});
                g.DrawArc(p,-4,-5,9,10,-45,90);
                g.DrawArc(p,-7,-8,15,16,-45,90);
            }
        }
        g.Restore(st);
    }
}

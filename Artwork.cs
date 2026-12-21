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
    internal static readonly Color[] Tint={ Color.FromArgb(93,232,200), Color.FromArgb(191,169,255) };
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
        using (var path=Rect(x,y,w,h,r))
        using (var brush=new SolidBrush(color)) g.FillPath(brush,path);
    }

    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    internal static Icon Logo(int side)
    {
        using (var bmp=new Bitmap(side,side))
        using (var g=Graphics.FromImage(bmp))
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(side/16f,side/16f);
            Box(g,Art.Ink,0,0,16,16,4);
            Box(g,Tint[0],2,4,11,8,2);
            Box(g,Tint[0],13,6,1.5f,4,0.65f);
            Box(g,Ink,3.4f,5.4f,8.2f,5.2f,0.8f);
            Box(g,Tint[1],4.4f,6.4f,4.6f,3.2f,0.4f);
            IntPtr hIcon=bmp.GetHicon();
            try { using (var icon=Icon.FromHandle(hIcon)) return (Icon)icon.Clone(); }
            finally { DestroyIcon(hIcon); }
        }
    }

    internal static void Device(Graphics g,int index, int x,int y, Color color)
    {
        var state=g.Save();
        g.TranslateTransform(x,y);
        Box(g,Color.FromArgb(25,color),0,0,48,48,13);
        using (var p=new Pen(color,1.9f))
        {
            if(index==0)
            {
                using(var path=Rect(15,10,18,28,9)) g.DrawPath(p,path);
                Box(g,color,22.6f,15,2.8f,6,1.4f);
            }
            else
            {
                using(var path=Rect(9,14,30,20,3)) g.DrawPath(p,path);
                for(int i=0;i<5;i++)
                    for(int j=0;j<2;j++) Box(g,color,13+i*5,18+j*4,2,2,0.6f);
                Box(g,color,17,27,14,2,1);
            }
        }
        g.Restore(state);
    }
}

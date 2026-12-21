using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class Popup : ContextMenuStrip
{
    readonly float scale;
    internal Popup(Action settings,Action quit)
    {
        using(var g=CreateGraphics()) scale=g.DpiX/96f;
        ShowImageMargin=false;
        ShowCheckMargin=false;
        AutoSize=false;
        Padding=new Padding(Px(6));
        Size=new Size(Px(206),Px(102));
        BackColor=Art.Ink;
        Renderer=new FlatRenderer();
        Add("Настройки",false,settings);
        Add("Выход",true,quit);
        using (var shape=Art.Rect(0,0,Width,Height,Px(13))) Region=new Region(shape);
    }
    int Px(int n) { return (int)Math.Round(n*scale); }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if(scale<=0) return;
        for(int i=0;i<Items.Count;i++)
        {
            var item=Items[i] as Entry;
            if(item!=null) item.Place(new Rectangle(0,Px(6+48*i),Width,Px(42)));
        }
    }
    void Add(string name,bool quit,Action act)
    {
        var item=new Entry(name,quit,scale) { AutoSize=false, Size=new Size(Width-Padding.Horizontal,Px(42)),
            Margin=new Padding(0,0,0,quit ? 0 : Px(6)) };
        item.Click+=delegate { act(); };
        Items.Add(item);
    }
    sealed class FlatRenderer : ToolStripRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            var g=e.Graphics;
            var w=e.ToolStrip.Width;
            var h=e.ToolStrip.Height;
            float s=w/206f;
            g.Clear(Art.Ink);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var border=new Pen(Color.FromArgb(66,74,92),s))
            using(var frame=Art.Rect(0.5f,0.5f,w-1.2f,h-1.2f,13*s))
                g.DrawPath(border,frame);
            using(var pen=new Pen(Color.FromArgb(48,55,71)))
                g.DrawLine(pen,17*s,h/2,w-17*s,h/2);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) {}
    }
    sealed class Entry : ToolStripMenuItem
    {
        readonly bool quit;
        readonly float s;
        internal Entry(string label,bool exit,float scale) : base(label)
        {
            s=scale; quit=exit;
            AccessibleName=label;
        }
        internal void Place(Rectangle bounds) { if(Bounds!=bounds) SetBounds(bounds); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            Color color=quit ? Color.FromArgb(255,144,148) : Art.Tint[0];
            var state=g.Save();
            g.ScaleTransform(s,s);
            g.TranslateTransform(6,0);
            if(Selected || Pressed)
                Art.Box(g,Color.FromArgb(Pressed?46:27,color),0,0,Width/s-12,Height/s,8);
            using(var p=new Pen(color,1.8f))
            {
                p.StartCap=p.EndCap=LineCap.Round;
                p.LineJoin=LineJoin.Round;
                g.TranslateTransform(23,21);
                if(quit)
                {
                    g.DrawArc(p,-7.5f,-7,15,15, -52,284);
                    g.DrawLine(p,0,-9,0,-1);
                }
                else
                {
                    var points=new PointF[32];
                    for(int i=0;i<points.Length;i++)
                    {
                        double a=(i-0.5)*Math.PI/16;
                        float r=i%4<2?9.1f:7.1f;
                        points[i]=new PointF(r*(float)Math.Cos(a),r*(float)Math.Sin(a));
                    }
                    g.DrawPolygon(p,points);
                    g.DrawEllipse(p,-3,-3,6,6);
                }
            }
            g.Restore(state);
            using(var f=new Font("Segoe UI",15*s,FontStyle.Regular,GraphicsUnit.Pixel))
                TextRenderer.DrawText(g,Text,f,new Rectangle((int)(51*s),0,Width-(int)(56*s),Height),
                    quit && Selected ? color : Art.Pale,
                    TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine);
        }
    }
}

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class Popup : ContextMenuStrip
{
    readonly float scale;
    internal readonly WindowSurface SurfaceLayer;
    internal bool Light;
    readonly Timer motion=new Timer { Interval=15 };
    readonly System.Diagnostics.Stopwatch clock=new System.Diagnostics.Stopwatch();
    bool hiding,finishing;
    int direction;
    Action pendingAction;
    byte from;
    ToolStripDropDownCloseReason reason;
    internal bool Moving {get {return motion.Enabled;}}
    protected override CreateParams CreateParams
    {
        get { var p=base.CreateParams; p.ExStyle|=WindowSurface.Layered; return p; }
    }

    internal Popup(Action settings,Action quit)
    {
        AccessibleName=Tray.AppName;
        using(var g=CreateGraphics()) scale=g.DpiX/96f;
        DropShadowEnabled=false;
        ShowImageMargin=false;
        ShowCheckMargin=false;
        AutoSize=false;
        Padding=new Padding(Px(5));
        Size=new Size(Px(182),Px(88));
        BackColor=Art.Ink;
        Renderer=new FlatRenderer();
        Add("Настройки",false,settings);
        Add("Выход",true,quit);
        SurfaceLayer=new WindowSurface(this,12*scale);
        motion.Tick+=Animate;
    }
    static bool MotionEnabled {get {return SystemInformation.IsMenuAnimationEnabled && !SystemInformation.HighContrast;}}
    protected override void OnOpening(System.ComponentModel.CancelEventArgs e)
    {
        motion.Stop();
        hiding=false;
        BackColor=Light?Color.White:Art.Card;
        SurfaceLayer.Slide=0;
        SurfaceLayer.Alpha=MotionEnabled?(byte)0:(byte)255;
        base.OnOpening(e);
    }
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        var screen=Screen.FromControl(this).Bounds;
        direction=Top+Height/2<screen.Top+screen.Height/2?-1:1;
        SurfaceLayer.Refresh();
        if(SurfaceLayer.Alpha<255) {clock.Restart();motion.Start();}
    }
    protected override void OnClosing(ToolStripDropDownClosingEventArgs e)
    {
        if(!finishing && !IsDisposed && !Disposing && Visible && MotionEnabled &&
           e.CloseReason!=ToolStripDropDownCloseReason.CloseCalled && SurfaceLayer.Alpha>0)
        {
            e.Cancel=true;
            if(!hiding)
            {
                hiding=true;
                reason=e.CloseReason;
                from=SurfaceLayer.Alpha;
                clock.Restart();
                motion.Start();
            }
            return;
        }
        motion.Stop();
        base.OnClosing(e);
    }
    void Animate(object sender,EventArgs e)
    {
        double t=Math.Min(1,clock.Elapsed.TotalMilliseconds/(hiding?90:145));
        double ease=1-Math.Pow(1-t,3);
        SurfaceLayer.Alpha=(byte)Math.Round(hiding?from*(1-t*t):255*ease);
        SurfaceLayer.Slide=direction*Px(5)*(255-SurfaceLayer.Alpha)/255;
        SurfaceLayer.Present();
        if(t<1) return;
        motion.Stop();
        if(hiding)
        {
            finishing=true;
            try { Close(reason); }
            finally { finishing=hiding=false; }
        }
    }
    protected override void OnClosed(ToolStripDropDownClosedEventArgs e)
    {
        motion.Stop();
        var action=pendingAction;
        pendingAction=null;
        base.OnClosed(e);
        if(action!=null) action();
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            if(motion!=null) motion.Dispose();
            if(SurfaceLayer!=null) SurfaceLayer.Dispose();
        }
        base.Dispose(disposing);
    }
    int Px(int n) { return (int)Math.Round(n*scale); }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if(scale<=0) return;
        for(int i=0;i<Items.Count;i++)
        {
            var item=Items[i] as Entry;
            if(item!=null) item.Place(new Rectangle(0,Px(5+41*i),Width,Px(37)));
        }
    }
    void Add(string name,bool quit,Action act)
    {
        var item=new Entry(name,quit,scale) { AutoSize=false, Size=new Size(Width-Padding.Horizontal,Px(37)),
            Margin=new Padding(0,0,0,quit ? 0 : Px(4)) };
        item.Click+=delegate {
            if(!Visible) { act(); return; }
            if(pendingAction!=null) return;
            pendingAction=act;
            Close(ToolStripDropDownCloseReason.ItemClicked);
        };
        Items.Add(item);
    }
    sealed class FlatRenderer : ToolStripRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            var g=e.Graphics;
            var w=e.ToolStrip.Width;
            var h=e.ToolStrip.Height;
            var menu=(Popup)e.ToolStrip;
            float s=w/182f;
            g.Clear(menu.BackColor);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var border=new Pen(menu.Light?Color.FromArgb(207,217,230):Color.FromArgb(65,75,94),s))
            using(var frame=Art.Rect((s-1)/2,(s-1)/2,w-s,h-s,11.5f*s))
                g.DrawPath(border,frame);
            using(var pen=new Pen(menu.Light?Color.FromArgb(230,235,243):Color.FromArgb(48,57,75)))
                g.DrawLine(pen,14*s,h/2,w-14*s,h/2);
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
            bool light=((Popup)Owner).Light;
            Color color=quit ? (light?Color.FromArgb(185,42,61):Color.FromArgb(255,144,148)) : Settings.Accent(1,light);
            var state=g.Save();
            g.ScaleTransform(s,s);
            g.TranslateTransform(5,0);
            if(Selected || Pressed)
                Art.Box(g,Color.FromArgb(Pressed?46:27,color),0,0,Width/s-10,Height/s,8);
            using(var p=new Pen(color,1.8f))
            {
                p.StartCap=p.EndCap=LineCap.Round;
                p.LineJoin=LineJoin.Round;
                g.TranslateTransform(20,18.5f);
                g.ScaleTransform(.9f,.9f);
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
            using(var f=new Font("Segoe UI",14*s,FontStyle.Regular,GraphicsUnit.Pixel))
                TextRenderer.DrawText(g,Text,f,new Rectangle((int)(45*s),0,Width-(int)(50*s),Height),
                    Selected ? color : light?Art.Ink:Art.Pale,
                    TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine);
        }
    }
}

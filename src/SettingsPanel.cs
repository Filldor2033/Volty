using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// The switch is a logical hit area. Its track, thumb and card share one paint
// pass, so a theme change cannot leave a rectangular child window behind.
internal sealed class Switch
{
    internal readonly int Index;
    internal readonly Rectangle Bounds;
    internal readonly string Name;
    internal event EventHandler CheckedChanged;
    bool value;
    internal bool Checked
    {
        get { return value; }
        set
        {
            if(this.value==value) return;
            this.value=value;
            if(CheckedChanged!=null) CheckedChanged(this,EventArgs.Empty);
        }
    }
    internal Switch(int index,Rectangle bounds,bool initial)
    {
        Index=index;
        Bounds=bounds;
        value=initial;
        Name=index==3?"Расположение в трее":index==2?"Автозапуск":"Показывать в трее — "+Tray.Kinds[index];
    }
    internal void Paint(Graphics g,bool light,bool focused)
    {
        float x=Bounds.X+4,y=Bounds.Y+4;
        Color track=Checked ? (light?Art.Blue:Art.Tint[1]) :
            (light?Color.FromArgb(161,173,191):Color.FromArgb(80,92,111));
        var state=g.Save();
        Art.Box(g,track,x,y,44,24,12);
        Art.Box(g,Checked && !light ? Art.Ink : Color.White,x+(Checked ? 23:3),y+3,18,18,9);
        if(focused)
            using(var path=Art.Rect(x-2,y-2,48,28,14))
            using(var pen=new Pen(light?Art.Ink:Art.Pale)) g.DrawPath(pen,path);
        g.Restore(state);
    }
}

internal sealed class SettingsPanel : Control
{
    internal const int Offset=90;
    readonly Settings form;
    readonly Switch[] options;
    readonly float scale;
    int selected,pressed=-1;

    internal SettingsPanel(Settings parent,float dpi,params Switch[] choices)
    {
        form=parent;
        scale=dpi;
        options=choices;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|
            ControlStyles.Selectable|ControlStyles.Opaque,true);
        TabStop=true;
        AccessibleName="Устройства и параметры";
        foreach(var choice in options)
            choice.CheckedChanged+=delegate { Invalidate(); };
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.Clear(form.BackColor);
        g.ScaleTransform(scale,scale);
        g.TranslateTransform(0,-Offset);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        form.PaintCards(g);
        for(int i=0;i<options.Length;i++)
        {
            var item=options[i];
            bool focus=Focused && ShowFocusCues && selected==i;
            if(item.Index==3) form.DrawPosition(g,focus);
            else item.Paint(g,form.Light,focus);
        }
    }
    int OptionAt(Point p)
    {
        for(int i=0;i<options.Length;i++)
            if(options[i].Bounds.Contains((int)(p.X/scale),(int)(p.Y/scale)+Offset)) return i;
        return -1;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor=OptionAt(e.Location)<0?Cursors.Default:Cursors.Hand;
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left) return;
        pressed=OptionAt(e.Location);
        if(pressed<0) return;
        selected=pressed;
        Focus();
        Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        int hit=OptionAt(e.Location);
        if(e.Button==MouseButtons.Left && hit>=0 && hit==pressed)
        {
            var item=options[hit];
            item.Checked=item.Index==3?e.X/scale<item.Bounds.Left+item.Bounds.Width/2:!item.Checked;
        }
        pressed=-1;
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override bool ProcessCmdKey(ref Message msg,Keys key)
    {
        var item=options[selected];
        if(key==Keys.Space || key==Keys.Enter) {item.Checked=!item.Checked;return true;}
        if(item.Index==3 && (key==Keys.Right || key==Keys.Left)) {item.Checked=key==Keys.Left;return true;}
        int step=key==Keys.Tab || key==Keys.Down ? 1:key==(Keys.Shift|Keys.Tab) || key==Keys.Up ? -1:0;
        if(step!=0 && selected+step>=0 && selected+step<options.Length)
        {
            selected+=step; Invalidate(); return true;
        }
        return base.ProcessCmdKey(ref msg,key);
    }

    protected override AccessibleObject CreateAccessibilityInstance() { return new PanelAccess(this); }
    sealed class PanelAccess : ControlAccessibleObject
    {
        readonly SettingsPanel panel;
        internal PanelAccess(SettingsPanel p):base(p) {panel=p;}
        public override int GetChildCount() {return panel.options.Length;}
        public override AccessibleObject GetChild(int i)
        {
            return i<0 || i>=GetChildCount()?null:new ChoiceAccess(panel,i);
        }
    }
    sealed class ChoiceAccess : AccessibleObject
    {
        readonly SettingsPanel panel;
        readonly Switch item;
        internal ChoiceAccess(SettingsPanel p,int i) { panel=p; item=p.options[i]; }
        public override string Name { get {return item.Name;} set {} }
        public override string Value { get {return item.Index==3?(item.Checked?"До системных":"После системных"):
            item.Checked?"Включено":"Выключено";} set {} }
        public override AccessibleRole Role {get {return AccessibleRole.CheckButton;}}
        public override AccessibleStates State { get {return AccessibleStates.Focusable |
            (item.Checked?AccessibleStates.Checked:0) |
            (panel.Focused && panel.options[panel.selected]==item?AccessibleStates.Focused:0);} }
        public override Rectangle Bounds
        {
            get
            {
                var r=item.Bounds; r.Offset(0,-Offset);
                return panel.RectangleToScreen(Rectangle.Round(new RectangleF(r.X*panel.scale,r.Y*panel.scale,
                    r.Width*panel.scale,r.Height*panel.scale)));
            }
        }
        public override string DefaultAction {get {return "Переключить";}}
        public override void DoDefaultAction() {panel.BeginInvoke((Action)delegate {item.Checked=!item.Checked;});}
    }
}

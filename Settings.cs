using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using System.IO;
using System.Runtime.InteropServices;

internal sealed class Switch : CheckBox
{
    internal int Index;
    internal bool Light;
    internal Switch(int index)
    {
        Index=index;
        AutoSize=false;
        Cursor=Cursors.Hand;
        AccessibleName=index==2 ? "Запускать при входе в Windows" : "Показывать в трее — "+Tray.Names[index];
        BackColor=Art.Card;
        SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.ScaleTransform(Width/52f,Height/32f);
        Art.Box(g,Checked ? (Light?Settings.Accent(Index%2,true):Art.Tint[Index%2]) : (Light?Color.FromArgb(170,181,197):Color.FromArgb(72,81,101)),4,4,44,24,12);
        Art.Box(g,Checked && !Light ? Art.Ink : Color.White,Checked?27:7,7,18,18,9);
        if (Focused && ShowFocusCues)
            using(var path=Art.Rect(1,1,50,30,15)) g.DrawPath(Pens.White,path);
    }
}

internal sealed class Settings : Form
{
    readonly Tray owner;
    readonly float scale;
    readonly Icon mark;
    readonly WindowButton refresh;
    internal readonly WindowButton Theme,Minimize,CloseButton;
    readonly ToolTip hint=new ToolTip();
    internal bool Light;
    static readonly Color Chrome=Color.FromArgb(27,34,49);
    Color Ink { get {return Light ? Art.Ink : Art.Pale;} }
    Color Card { get {return Light ? Color.White : Art.Card;} }
    Color Muted { get {return Light ? Color.FromArgb(83,98,122) : Art.Muted;} }
    internal static Color Accent(int index,bool light)
    {
        return !light ? Art.Tint[index] : index==0 ? Color.FromArgb(0,115,98) : Color.FromArgb(101,68,176);
    }
    const int Bar=43;
    internal readonly Switch[] Toggles=new Switch[2];
    internal Settings(Tray tray)
    {
        owner=tray;
        Text="Настройки заряда";
        AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.None;
        using(var g=CreateGraphics()) scale=g.DpiX/96f;
        ClientSize=new Size(Px(500),Px(473+Bar));
        using(var window=Art.Rect(0,0,Width,Height,Px(17))) Region=new Region(window);
        StartPosition=FormStartPosition.CenterScreen;
        MaximizeBox=false;
        MinimizeBox=true;
        BackColor=Art.Ink;
        DoubleBuffered=true;
        KeyPreview=true;
        mark=Art.Logo(SystemInformation.SmallIconSize.Width);
        Icon=mark;
        Theme=AddButton(ActionIcon.Theme,376,"Светлая тема",ToggleTheme);
        Minimize=AddButton(ActionIcon.Minimize,416,"Свернуть",delegate {WindowState=FormWindowState.Minimized;});
        CloseButton=AddButton(ActionIcon.Close,456,"Закрыть в трей",Close);
        for(int i=0;i<2;i++)
        {
            var s=new Switch(i);
            s.SetBounds(Px(405),Px(Bar+136+105*(1-i)),Px(52),Px(32));
            s.Checked=(tray.Mask & (1<<i))!=0;
            s.CheckedChanged+=Change;
            Toggles[i]=s;
            Controls.Add(s);
        }
        var startup=new Switch(2) { Checked=Startup.Enabled };
        startup.SetBounds(Px(405),Px(Bar+340),Px(52),Px(32));
        startup.CheckedChanged+=delegate {
            if(startup.Checked==Startup.Enabled) return;
            if(!Startup.Set(startup.Checked))
            {
                startup.Checked=Startup.Enabled;
                MessageBox.Show(this,"Windows не удалось изменить настройку автозапуска.","Volty");
            }
        };
        Controls.Add(startup);
        refresh=new WindowButton(ActionIcon.Refresh) {Text="Обновить",AccessibleName="Обновить заряд"};
        refresh.SetBounds(Px(350),Px(Bar+408),Px(125),Px(39));
        refresh.Click+=delegate { owner.Poll(); };
        Controls.Add(refresh);
        try { Light=File.Exists(owner.ThemePath) && File.ReadAllText(owner.ThemePath)=="light"; }
        catch(IOException) {}
        catch(UnauthorizedAccessException) {}
        ApplyTheme();
        UpdateState();
    }
    int Px(int v) { return (int)Math.Round(v*scale); }

    WindowButton AddButton(ActionIcon glyph,int x,string text,Action action)
    {
        var b=new WindowButton(glyph) {AccessibleName=text,BackColor=Chrome};
        b.SetBounds(Px(x),Px(6),Px(38),Px(31));
        b.Click+=delegate {action();};
        Controls.Add(b);
        hint.SetToolTip(b,text);
        return b;
    }
    void ToggleTheme()
    {
        Light=!Light;
        ApplyTheme();
        try { File.WriteAllText(owner.ThemePath,Light?"light":"dark"); }
        catch(IOException) {}
        catch(UnauthorizedAccessException) {}
    }
    void ApplyTheme()
    {
        BackColor=Light?Color.FromArgb(239,244,249):Art.Ink;
        refresh.BackColor=BackColor;
        Theme.Light=refresh.Light=Light;
        Theme.AccessibleName=Light?"Тёмная тема":"Светлая тема";
        hint.SetToolTip(Theme,Theme.AccessibleName);
        foreach(Control item in Controls)
        {
            var toggle=item as Switch;
            if(toggle!=null) { toggle.Light=Light; toggle.BackColor=Card; }
        }
        Invalidate(true);
    }

    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int message,IntPtr wp,IntPtr lp);
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left || e.Y>=Px(Bar) || e.Clicks!=1) return;
        Point p=PointToScreen(e.Location);
        ReleaseCapture();
        SendMessage(Handle,0xA1,new IntPtr(2),new IntPtr((p.X&65535)|(p.Y<<16)));
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing) {hint.Dispose(); if(mark!=null) mark.Dispose();}
        base.Dispose(disposing);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode==Keys.Escape) Close();
        else base.OnKeyDown(e);
    }

    void Change(object sender,EventArgs e)
    {
        var s=(Switch)sender;
        int bit=1<<s.Index;
        int next=s.Checked ? owner.Mask|bit : owner.Mask&~bit;
        if (next!=owner.Mask && !owner.Save(next)) s.Checked=!s.Checked;
        Invalidate();
    }

    internal void UpdateState()
    {
        refresh.Enabled=!owner.Busy;
        Invalidate();
    }

    static void Label(Graphics g,string value,int x,int y,float size,Color color,bool bold=false)
    {
        using (var f=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using (var b=new SolidBrush(color))
            g.DrawString(value,f,b,x,y,StringFormat.GenericTypographic);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g=e.Graphics;
        g.ScaleTransform(scale,scale);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        using(var brush=new SolidBrush(Chrome)) g.FillRectangle(brush,0,0,500,Bar);
        g.DrawIcon(mark,new Rectangle(13,10,23,23));
        Label(g,"Volty",44,12,14,Color.White,true);
        g.TranslateTransform(0,Bar);
        Label(g,"Устройства",26,20,27,Ink,true);
        Label(g,owner.Mask==0 ? "Остался только значок для доступа к настройкам." :
            "Выберите устройства для показа рядом с часами.",27,63,15,Muted);
        for(int i=0;i<2;i++)
        {
            int y=105+(1-i)*105;
            Art.Box(g,Card,25,y,450,94,15);
            Art.Device(g,i,43,y+23,Accent(i,Light));
            Label(g,Tray.Names[i],107,y+17,17,Ink,true);
            var r=owner.Last[i];
            bool old=owner.Stale[i];
            Color color=old?Muted : r!=null && r.Level<=15 && !r.Charging?(Light?Color.FromArgb(177,70,10):Art.Low):Accent(i,Light);
            string value=r==null ? "—" : r.Level+"%";
            Label(g,value,107,y+46,15,color,true);
            string state=r==null ? (owner.Busy?"Проверяем…":"Нет данных") :
                old ? "Данные на "+r.At.ToString("HH:mm") : r.Charging ? "Заряжается" : "От батареи";
            Label(g,state,161,y+46,14,Muted);
            Art.Box(g,Light?Color.FromArgb(219,227,239):Color.FromArgb(57,66,85),108,y+73,267,4,2);
            if(r!=null && r.Level>0) Art.Box(g,color,108,y+73,Math.Max(4,r.Level*2.67f),4,2);
        }
        Art.Box(g,Card,25,315,450,78,15);
        Label(g,"Автозапуск",44,327,17,Ink,true);
        Label(g,"Запускать при входе в Windows",44,355,14,Muted);
        string status=owner.Busy ? "Проверяем заряд…" :
            owner.CheckedAt==DateTime.MinValue ? "Ожидание данных" : "Проверено в "+owner.CheckedAt.ToString("HH:mm:ss");
        Label(g,status,27,408,14,Ink);
        Label(g,"Настройки сохраняются автоматически",27,431,13,Muted);
    }
}

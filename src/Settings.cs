using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using System.IO;
using System.Runtime.InteropServices;

internal sealed class Settings : Form
{
    readonly Tray owner;
    readonly float scale;
    readonly Icon mark, smallMark;
    readonly Bitmap headerLogo;
    internal readonly WindowSurface SurfaceLayer;
    protected override CreateParams CreateParams
    {
        get { var p=base.CreateParams; p.ExStyle|=WindowSurface.Layered; return p; }
    }
    readonly WindowButton refresh;
    internal readonly WindowButton Theme,Minimize,CloseButton;
    readonly ToolTip hint=new ToolTip();
    internal bool Light;
    Color Chrome {get {return Light ? Color.White : Color.FromArgb(27,34,49);}}
    Color Ink { get {return Light ? Art.Ink : Art.Pale;} }
    Color Card { get {return Light ? Color.White : Art.Card;} }
    Color Muted { get {return Light ? Color.FromArgb(83,98,122) : Art.Muted;} }
    internal static Color Accent(int index,bool light)
    {
        return !light ? Art.Tint[index] : index==0 ? Color.FromArgb(0,115,98) : Art.Blue;
    }
    const int Bar=43;
    internal readonly Switch Placement;
    internal readonly SettingsPanel Panel;
    internal readonly Switch[] Toggles=new Switch[2];
    internal Settings(Tray tray)
    {
        owner=tray;
        Text=Tray.AppName+" — Настройки";
        AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.None;
        mark=Art.Logo(SystemInformation.IconSize.Width);
        smallMark=Art.Logo(SystemInformation.SmallIconSize.Width);
        Icon=mark;
        using(var g=CreateGraphics()) scale=g.DpiX/96f;
        headerLogo=Art.LogoPixels(Px(23));
        ClientSize=new Size(Px(544),Px(552+Bar));
        StartPosition=FormStartPosition.CenterScreen;
        MaximizeBox=false;
        MinimizeBox=true;
        BackColor=Art.Ink;
        DoubleBuffered=true;
        KeyPreview=true;
        Theme=AddButton(ActionIcon.Theme,420,"Светлая тема",ToggleTheme);
        Minimize=AddButton(ActionIcon.Minimize,460,"Свернуть",delegate {WindowState=FormWindowState.Minimized;});
        CloseButton=AddButton(ActionIcon.Close,500,"Закрыть в трей",Close);
        for(int i=0;i<2;i++)
        {
            var s=new Switch(i,new Rectangle(198+255*(1-i),109,52,32),(tray.Mask & (1<<i))!=0);
            s.CheckedChanged+=Change;
            Toggles[i]=s;
        }
        Placement=new Switch(3,new Rectangle(186,310,314,42),owner.Inline);
        Placement.CheckedChanged+=delegate {
            if(!owner.SetPosition(Placement.Checked)) Placement.Checked=owner.Inline;
        };
        var startup=new Switch(2,new Rectangle(453,476,52,32),Startup.Enabled);
        startup.CheckedChanged+=delegate {
            if(startup.Checked==Startup.Enabled) return;
            if(!Startup.Set(startup.Checked))
            {
                startup.Checked=Startup.Enabled;
                MessageBox.Show(this,"Windows не удалось изменить настройку автозапуска.",Tray.AppName);
            }
        };

        refresh=new WindowButton(ActionIcon.Refresh) {Text="Обновить",AccessibleName="Обновить заряд"};
        refresh.SetBounds(Px(395),Px(Bar+26),Px(125),Px(39));
        refresh.Click+=delegate { owner.Poll(); };
        Controls.Add(refresh);
        Panel=new SettingsPanel(this,scale,Toggles[1],Toggles[0],Placement,startup);
        Panel.SetBounds(0,Px(Bar+SettingsPanel.Offset),ClientSize.Width,Px(450));
        Controls.Add(Panel);
        Light=owner.Menu.Light;
        ApplyTheme();
        UpdateState();
        SurfaceLayer=new WindowSurface(this,17*scale);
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
        owner.Menu.Light=Light;
        BackColor=Light?Color.FromArgb(239,244,249):Art.Ink;
        refresh.BackColor=BackColor;
        foreach(var button in new[]{Theme,Minimize,CloseButton})
        {
            button.Light=Light;
            button.BackColor=Chrome;
        }
        refresh.Light=Light;
        Theme.AccessibleName=Light?"Тёмная тема":"Светлая тема";
        hint.SetToolTip(Theme,Theme.AccessibleName);
        Invalidate(true);
    }

    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int message,IntPtr wp,IntPtr lp);
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        // WinForms updates the icons while applying the window styles.
        // Set the final WM_SETICON pair after that step.
        SendMessage(Handle,0x80,new IntPtr(1),mark.Handle);
        SendMessage(Handle,0x80,IntPtr.Zero,smallMark.Handle);
    }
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
        if(disposing && SurfaceLayer!=null) SurfaceLayer.Dispose();
        if(disposing && headerLogo!=null) headerLogo.Dispose();
        base.Dispose(disposing);
        if(disposing) {hint.Dispose(); if(mark!=null) mark.Dispose(); if(smallMark!=null) smallMark.Dispose();}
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
        Panel.Invalidate();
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
        using(var brush=new SolidBrush(Chrome)) g.FillRectangle(brush,0,0,544,Bar);
        if(Light) g.FillRectangle(Brushes.Gainsboro,0,Bar-1,544,1);
        var logoState=g.Save();
        g.ResetTransform();
        g.DrawImageUnscaled(headerLogo,Px(13),Px(10));
        g.Restore(logoState);
        Label(g,Tray.AppName,44,10,16,Ink,true);
        g.TranslateTransform(0,Bar);
        Label(g,"Устройства",24,14,26,Ink,true);
        string status=owner.Busy ? "Проверяем заряд…" :
            owner.CheckedAt==DateTime.MinValue ? "Ожидание данных" : "Проверено в "+owner.CheckedAt.ToString("HH:mm:ss");
        Label(g,status,25,53,14,Muted);
    }

    internal void PaintCards(Graphics g)
    {
        for(int i=1;i>=0;i--) DrawDevice(g,i,24+255*(1-i));
        Surface(g,24,295,496,146);
        Label(g,"Положение",44,319,17,Ink,true);
        DrawPreview(g);
        Surface(g,24,456,496,72);
        Color accent=Accent(0,Light);
        Art.Box(g,Color.FromArgb(24,accent),43,472,40,40,12);
        Art.Mini(g,4,63,492,accent);
        Label(g,"Автозапуск",98,467,17,Ink,true);
        Label(g,"При входе в Windows",98,493,14,Muted);
    }

    void Surface(Graphics g,int x,int y,int w,int h)
    {
        Art.Box(g,Color.FromArgb(Light?9:30,Color.Black),x,y+2,w,h,17);
        Art.Box(g,Card,x,y,w,h,17);
        using(var path=Art.Rect(x,y,w-1,h-1,16.5f))
        using(var border=new Pen(Color.FromArgb(Light?12:14,Ink))) g.DrawPath(border,path);
    }
    void DrawDevice(Graphics g,int index,int x)
    {
        var r=owner.Last[index];
        bool stale=owner.Stale[index];
        var accent=Accent(index,Light);
        var tint=Art.Tint[index];
        bool charging=owner.IsCharging(index);
        Surface(g,x,94,241,186);
        using(var shape=Art.Rect(x+0.5f,94.5f,239,184,16))
        using(var glow=new LinearGradientBrush(new Point(x-1,93),new Point(x+243,282),
            Color.FromArgb(Light?64:43,tint),Color.FromArgb(0,tint)))
        {
            glow.Blend=new Blend {Factors=new[]{0f,0.65f,0.93f,1f,1f},Positions=new[]{0f,0.23f,0.42f,0.62f,1f}};
            g.FillPath(glow,shape);
        }
        Art.Device(g,index,x+22,111,tint,Light);
        if(charging) Art.ChargeBadge(g,x+(index==1?95:67),154,Ink,Card);
        if(r!=null && r.Wired && !stale) Label(g,"USB",x+132,116,13,Muted,true);
        using(var font=new Font("Segoe UI",16,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(Ink))
        using(var fmt=new StringFormat(StringFormat.GenericTypographic))
        {
            fmt.FormatFlags=StringFormatFlags.NoWrap;
            fmt.Trimming=StringTrimming.EllipsisCharacter;
            g.DrawString(owner.DeviceName(index),font,brush,new RectangleF(x+19,177,204,25),fmt);
        }
        string state=r==null ? (owner.Busy?"Проверяем…":"Нет данных") :
            stale ? "На "+r.At.ToString("HH:mm") : r.Charging ? "Заряжается" :
            !r.Level.HasValue?"Нет данных":r.Wired && r.Level==100?"Заряжено":
            r.Level<=15?"Низкий заряд":r.Wired?"По кабелю":r.ChargeState.HasValue?"От батареи":"Из Windows";
        var tone=r==null || stale?Muted:r.Level<=15 && !r.Charging?(Light?Color.FromArgb(181,72,8):Art.Low):accent;
        Label(g,r==null?"—":r.Percent,x+18,202,30,tone,true);
        if(charging)
        {
            using(var font=new Font("Segoe UI",14,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var brush=new SolidBrush(Ink))
            using(var fmt=new StringFormat(StringFormat.GenericTypographic))
            {
                fmt.Alignment=StringAlignment.Center;
                fmt.LineAlignment=StringAlignment.Center;
                fmt.FormatFlags|=StringFormatFlags.NoWrap;
                float width=(float)Math.Ceiling(g.MeasureString(state,font,200,fmt).Width)+24;
                var pill=new RectangleF(x+221-width,212,width,29);
                Art.Box(g,Color.FromArgb(17,Ink),pill.Left,pill.Top,pill.Width,pill.Height,10);
                g.DrawString(state,font,brush,pill,fmt);
            }
        }
        else Label(g,state,x+109,217,14,Muted);
        Art.Box(g,Light?Color.FromArgb(224,231,241):Color.FromArgb(53,63,81),x+20,253,201,6,3);
        if(r!=null && r.Level>0) Art.Box(g,tone,x+20,253,Math.Max(6,r.Level.Value*2.01f),6,3);
    }

    internal void DrawPosition(Graphics g,bool focus)
    {
        var r=Placement.Bounds;
        Art.Box(g,Light?Color.FromArgb(230,237,245):Art.Ink,r.X,r.Y,r.Width,r.Height,12);
        using(var font=new Font("Segoe UI",14,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var fmt=new StringFormat(StringFormat.GenericTypographic))
        {
            fmt.Alignment=fmt.LineAlignment=StringAlignment.Center;
            for(int i=0;i<2;i++)
            {
                bool active=Placement.Checked==(i==0);
                var cell=new RectangleF(r.X+3+i*r.Width/2,r.Y+3,r.Width/2-6,r.Height-6);
                if(active) Art.Box(g,Light?Art.Blue:Art.Tint[1],cell.X,cell.Y,cell.Width,cell.Height,9);
                using(var brush=new SolidBrush(active?(Light?Color.White:Art.Ink):Muted))
                    g.DrawString(i==0?"До системных":"После системных",font,brush,cell,fmt);
            }
        }
        if(focus)
            using(var border=Art.Rect(r.X-2,r.Y-2,r.Width+4,r.Height+4,14))
            using(var pen=new Pen(Ink)) g.DrawPath(pen,border);
    }

    void DrawPreview(Graphics g)
    {
        Color backdrop=Light?Color.FromArgb(234,239,247):Color.FromArgb(17,21,31);
        Art.Box(g,backdrop,44,369,456,52,12);
        int middle=395;
        Color faint=Light?Muted:Color.FromArgb(201,210,226);
        bool beforeArrow=owner.Inline && owner.Strip.BeforeArrow;
        Art.Mini(g,5,beforeArrow?240:66,middle,faint);
        bool mic=owner.Strip.BeforeMic || !owner.Strip.InTray;
        bool inline=owner.Inline;
        int system=inline?317:139;
        if(mic) Art.Mini(g,2,system-39,middle,faint);
        Art.Mini(g,3,system,middle,faint);
        Art.Mini(g,7,system+35,middle,faint);
        Label(g,"РУС",system+62,385,14,faint);
        Label(g,DateTime.Now.ToString("HH:mm"),system+115,386,13,Ink);
        Art.Readout(g,owner,beforeArrow?141:inline?(mic?172:191):401,middle,Ink,Ink);
    }
}

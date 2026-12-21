using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using Accessibility;

// One per-pixel-alpha surface with a single hit target, aligned with the taskbar.
internal sealed class Indicator : Form
{
    readonly Tray owner;
    readonly Timer follow=new Timer { Interval=400 };
    readonly ToolTip hint=new ToolTip { ShowAlways=true, InitialDelay=420, AutoPopDelay=10000 };
    readonly NotifyIcon compact;
    readonly Icon mark;
    bool hover,light,keysLight,mouseLight;
    float scale=1;
    Rectangle lastTray, lastArea;
    DateTime recheck;
    bool room;
    IntPtr shiftedTray, originalPrevious;
    int gap;
    DateTime retryAfter;
    string tip="";
    internal string Tip {get {return tip;}}
    internal bool Compact {get {return compact.Visible;}}

    internal Indicator(Tray tray)
    {
        owner=tray;
        FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None;
        TopMost=true;
        Text="Заряд устройств";
        mark=Art.Logo(SystemInformation.SmallIconSize.Width);
        compact=new NotifyIcon {Icon=mark,ContextMenuStrip=tray.Menu};
        follow.Tick+=delegate { Align(false); };
        follow.Start();
    }
    protected override bool ShowWithoutActivation {get {return true;}}
    protected override CreateParams CreateParams
    {
        get
        {
            var cp=base.CreateParams;
            cp.ExStyle|=0x80000|0x08000000|0x80; // layered, no activation, tool window
            return cp;
        }
    }
    protected override void OnPaintBackground(PaintEventArgs e) {}
    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        hover=true;
        PaintLayer();
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hover=false;
        PaintLayer();
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if(e.Button!=MouseButtons.Right || !ClientRectangle.Contains(e.Location)) return;
        hint.Hide(this);
        SetForegroundWindow(Handle);
        Point p=PointToScreen(e.Location);
        bool above=p.Y>Screen.FromControl(this).Bounds.Top+Screen.FromControl(this).Bounds.Height/2;
        owner.Menu.Show(p,above ? ToolStripDropDownDirection.AboveLeft : ToolStripDropDownDirection.BelowLeft);
    }
    internal void UpdateValues()
    {
        string value=owner.Summary();
        if(tip!=value)
        {
            tip=value;
            hint.SetToolTip(this,tip);
            AccessibleName=tip.Replace("\n",", ");
            string shortText=tip.Replace("\n","  ");
            compact.Text=shortText.Length>63?shortText.Substring(0,62)+"…":shortText;
        }
        if (owner.Menu.Visible) recheck=DateTime.MinValue;
        else Align(true);
    }

    static IntPtr Child(IntPtr h,string name)
    {
        return h==IntPtr.Zero ? IntPtr.Zero:FindWindowEx(h,IntPtr.Zero,name,null);
    }

    // Query only button positions so we can leave the task buttons untouched.
    static bool HasRoom(IntPtr bar,Rectangle area,int width)
    {
        IntPtr list=Child(Child(Child(bar,"ReBarWindow32"),"MSTaskSwWClass"),"MSTaskListWClass");
        if(list==IntPtr.Zero) return false;
        IAccessible buttons=null;
        try
        {
            Guid iid=typeof(IAccessible).GUID;
            if(AccessibleObjectFromWindow(list,0xfffffffc,ref iid,out buttons)!=0 || buttons==null) return false;
            int last=area.Left;
            int count=buttons.accChildCount;
            for(int i=1;i<=count;i++)
            {
                int x,y,w,h;
                buttons.accLocation(out x,out y,out w,out h,i);
                if(w<=0 || h<=0) continue;
                last=Math.Max(x+w,last);
            }
            return area.Right-last>=width;
        }
        catch(COMException) { return false; }
        catch(ArgumentException) { return false; }
        finally { if(buttons!=null && Marshal.IsComObject(buttons)) Marshal.ReleaseComObject(buttons); }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int l,t,r,b; public Rectangle Value {get {return Rectangle.FromLTRB(l,t,r,b);}} }
    // Win10: move the single notification container over unused task-list space.
    // Keep Explorer's sizes unchanged. Move it back only if it is still where we put it.
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,int cmd);
    [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
    const int MoveOnly=0x1|0x10|0x200;
    internal void RestorePosition()
    {
        if(shiftedTray==IntPtr.Zero) return;
        IntPtr bar=FindWindow("Shell_TrayWnd",null);
        Rect a,b;
        if(Child(bar,"TrayNotifyWnd")==shiftedTray && GetWindowRect(bar,out a) && GetWindowRect(shiftedTray,out b))
        {
            bool correct=a.r-b.r==gap;
            bool sibling=originalPrevious!=IntPtr.Zero && GetParent(originalPrevious)==bar;
            SetWindowPos(shiftedTray,originalPrevious,a.r-a.l-(b.r-b.l),b.t-a.t,0,0,
                MoveOnly | (correct?0:2) | (sibling?0:4));
        }
        shiftedTray=originalPrevious=IntPtr.Zero;
        gap=0;
    }
    bool Reserve(IntPtr handle,Rectangle area,Rectangle tray,int width)
    {
        if(shiftedTray!=IntPtr.Zero && shiftedTray!=handle) RestorePosition();
        int existing=area.Right-tray.Right;
        if(existing==width && shiftedTray==handle && gap==width) return true;
        if(DateTime.UtcNow<retryAfter || (existing!=0 && (shiftedTray!=handle || existing!=gap))) return false;
        if(shiftedTray==IntPtr.Zero) originalPrevious=GetWindow(handle,3);
        int x=area.Width-width-tray.Width;
        if(!SetWindowPos(handle,IntPtr.Zero,x,tray.Top-area.Top,0,0,MoveOnly))
        {
            retryAfter=DateTime.UtcNow.AddSeconds(5);
            return false;
        }
        shiftedTray=handle;
        gap=width;
        Rect placed;
        if(GetWindowRect(handle,out placed) && placed.r==area.Right-width) return true;
        RestorePosition();
        retryAfter=DateTime.UtcNow.AddSeconds(5);
        return false;
    }

    void Align(bool changed)
    {
        if(IsDisposed || owner.Menu.Visible) return;
        IntPtr bar=FindWindow("Shell_TrayWnd",null);
        IntPtr tray=Child(bar,"TrayNotifyWnd");
        Rect a,b;
        if(bar==IntPtr.Zero || !GetWindowRect(bar,out a) || !GetWindowRect(tray,out b) ||
            a.Value.Width<=a.Value.Height || b.l-a.l<160)
        {
            RestorePosition(); Hide(); compact.Visible=true; return;
        }
        var area=a.Value;
        var bounds=b.Value;
        if(!IsWindowVisible(bar) || !Screen.FromHandle(bar).Bounds.Contains(new Point(bounds.Left+2,area.Top+area.Height/2)))
        {
            Hide(); return;
        }
        var anchor=WindowFromPoint(new Point(bounds.Left+2,area.Top+area.Height/2));
        if(GetAncestor(anchor,2)!=bar && anchor!=Handle)
        {
            // A fullscreen application or another desktop is covering the taskbar.
#if !UI_PREVIEW
            Hide(); return;
#endif
        }
        bool sample=changed || DateTime.UtcNow>=recheck || bounds!=lastTray || area!=lastArea;
        if(sample)
        {
            bool oldLight=light;
            float oldScale=scale;
            using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                light=key!=null && object.Equals(1,key.GetValue("SystemUsesLightTheme"));
            scale=Math.Min(area.Height/26f,Math.Max(1f,GetDpiForWindow(bar)/96f));
            var host=Child(Child(bar,"ReBarWindow32"),"MSTaskSwWClass");
            Rect rect;
            var space=GetWindowRect(host,out rect) ? rect.Value : area;
            space.Width=Math.Min(space.Right,area.Right-bounds.Width)-space.Left;
            room=HasRoom(bar,space,Px(LogicalWidth));
            recheck=DateTime.UtcNow.AddSeconds(3);
            lastTray=bounds;
            lastArea=area;
            changed=changed || oldLight!=light || oldScale!=scale || drawnTip!=tip;
        }
        int w=Px(LogicalWidth);
        if(!room || !Reserve(tray,area,bounds,w))
        {
            RestorePosition();
            Hide();
            compact.Visible=true;
            return;
        }
        compact.Visible=false;
        var target=new Rectangle(area.Right-w,area.Top,w,area.Height);
        if(Bounds!=target) { Bounds=target; changed=true; }
        bool show=!Visible;
        if(show) Show();
        if(show || changed) PaintLayer();
        if((show || sample) && Visible && !hover && SampleBackground()) PaintLayer();
        if(Visible && !hover && !owner.Menu.Visible &&
            GetAncestor(WindowFromPoint(new Point(target.Left+2,target.Top+target.Height/2)),2)==bar)
            SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x13);
    }
    int ValueWidth(int index)
    {
        var r=owner.Last[index];
        return r!=null && r.Level==100 ? 37 : 29;
    }
    internal int LogicalWidth
    {
        get
        {
            if(owner.Mask==0) return 34;
            int width=owner.Mask==3 ? 28 : 16;
            if((owner.Mask&2)!=0) width+=25+ValueWidth(1);
            if((owner.Mask&1)!=0) width+=19+ValueWidth(0);
            return width;
        }
    }
    int Px(int n) {return (int)Math.Round(n*scale);}

    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window,IntPtr dc);
    [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc,int x,int y);

    // Check only two blank pixels per device inside our own transparent margin.
    // Keep just the contrast choice. No screenshots or wallpaper data are saved.
    bool Bright(IntPtr dc,int x,bool previous)
    {
        int lum=0;
        foreach(int y in new[]{Top+Px(4),Bottom-Px(5)})
        {
            if(WindowFromPoint(new Point(x,y))!=Handle) return light;
            uint rgb=GetPixel(dc,x,y);
            if(rgb==0xffffffff) return light;
            lum+=((int)(rgb&255)*2126+(int)((rgb>>8)&255)*7152+(int)((rgb>>16)&255)*722)/10000;
        }
        return lum/2>(previous?120:150);
    }
    bool SampleBackground()
    {
        IntPtr dc=GetDC(IntPtr.Zero);
        if(dc==IntPtr.Zero) return false;
        try
        {
            bool k=owner.Mask==3?Bright(dc,Left+Px(37),keysLight):false;
            bool m=Bright(dc,owner.Mask==3?Right-Px(30):Left+Width/2,mouseLight);
            if(owner.Mask!=3) k=m;
            bool changed=k!=keysLight || m!=mouseLight;
            keysLight=k;
            mouseLight=m;
            return changed;
        }
        finally { ReleaseDC(IntPtr.Zero,dc); }
    }

    internal Bitmap DrawStrip(bool hot,bool onLight,bool? mouseOnLight=null)
    {
        int split=owner.Mask==3 ? 8+25+ValueWidth(1)+6 : LogicalWidth;
        bool rightLight=mouseOnLight??onLight;
        var bitmap=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            g.TranslateTransform(0,Height/2f);
            g.ScaleTransform(scale,scale);
            Color fg=onLight?Color.FromArgb(26,31,42):Color.White;
            if(owner.Mask==0)
            {
                using(var p=new Pen(fg,1.6f))
                using(var frame=Art.Rect(7,-5,18,10,2))
                {
                    g.DrawPath(p,frame);
                    g.DrawLine(p,27,-1,27,1);
                    Art.Box(g,fg,9.5f,-2.5f,10,5,0.8f);
                }
            }
            float x=8;
            using(var font=new Font("Segoe UI",14,FontStyle.Bold,GraphicsUnit.Pixel))
            for(int i=1;i>=0;i--)
            {
                if((owner.Mask&(1<<i))==0) continue;
                var r=owner.Last[i];
                bool bright=i==0 ? rightLight : onLight;
                Color ink=bright ? Color.FromArgb(15,21,32) : Color.White;
                var tone=owner.Stale[i]?Color.FromArgb(194,ink):ink;
                using(var p=new Pen(tone,1.5f))
                {
                    if(i==1)
                    {
                        using(var frame=Art.Rect(x,-6,20,12,2)) g.DrawPath(p,frame);
                        for(int k=0;k<5;k++) for(int j=0;j<2;j++)
                            Art.Box(g,tone,x+2.6f+3.3f*k,-3.9f+j*3,1.7f,1.5f,0.3f);
                        Art.Box(g,tone,x+5,2.4f,10,1.5f,0.5f);
                        x+=25;
                    }
                    else
                    {
                        using(var frame=Art.Rect(x+1,-9,12,18,6)) g.DrawPath(p,frame);
                        Art.Box(g,tone,x+6,-6.5f,2,5,1);
                        x+=19;
                    }
                }
                string text=r==null?"—":r.Level+"%";
                using(var brush=new SolidBrush(tone))
                {
                    g.DrawString(text,font,brush,x,-10,StringFormat.GenericTypographic);
                    x+=ValueWidth(i)+12;
                }
            }
        }
        // Outline the actual glyphs rather than filling the space between devices.
        // This keeps both halves legible over a transparent taskbar with mixed wallpaper.
        using(bitmap)
        using(var halo=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb))
        {
            var data=bitmap.LockBits(new Rectangle(0,0,Width,Height),ImageLockMode.ReadOnly,bitmap.PixelFormat);
            int stride=data.Stride;
            byte[] alpha=new byte[stride*Height];
            Marshal.Copy(data.Scan0,alpha,0,alpha.Length);
            bitmap.UnlockBits(data);
            var pixels=new byte[alpha.Length];
            int radius=Math.Max(1,Px(1)), divide=Px(split);
            for(int y=radius;y<Height-radius;y++)
            for(int x=radius;x<Width-radius;x++)
            {
                int pos=y*stride+4*x;
                int strongest=0;
                for(int dy=-radius;dy<=radius;dy++)
                for(int dx=-radius;dx<=radius;dx++)
                    strongest=Math.Max(strongest,alpha[pos+dy*stride+dx*4+3]);
                byte a=(byte)(strongest*85/100);
                pixels[pos+3]=a;
                if(x<divide ? onLight : rightLight) pixels[pos]=pixels[pos+1]=pixels[pos+2]=a;
            }
            data=halo.LockBits(new Rectangle(0,0,Width,Height),ImageLockMode.WriteOnly,halo.PixelFormat);
            Marshal.Copy(pixels,0,data.Scan0,pixels.Length);
            halo.UnlockBits(data);
            var result=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(result))
            {
                // Alpha 1 retains a common hit target, including transparent gaps.
                g.Clear(Color.FromArgb(hot?24:1,onLight?Color.Black:Color.White));
                g.DrawImageUnscaled(halo,0,0);
                g.DrawImageUnscaled(bitmap,0,0);
            }
            return result;
        }
    }

    string drawnTip;
    void PaintLayer()
    {
        if(!Visible || IsDisposed) return;
        using(var image=DrawStrip(hover,keysLight,mouseLight))
        {
            IntPtr dc=CreateCompatibleDC(IntPtr.Zero);
            IntPtr native=image.GetHbitmap(Color.FromArgb(0));
            IntPtr prev=SelectObject(dc,native);
            try
            {
                var point=Location;
                var size=Size;
                var origin=Point.Empty;
                var blend=new Blend {alpha=255, format=1};
                if(UpdateLayeredWindow(Handle,IntPtr.Zero,ref point,ref size,dc,ref origin,0,ref blend,2))
                    drawnTip=tip;
                else { RestorePosition(); Hide(); compact.Visible=true; }
            }
            finally
            {
                SelectObject(dc,prev);
                DeleteObject(native);
                DeleteDC(dc);
            }
        }
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing && !IsDisposed) { follow.Dispose(); RestorePosition(); hint.Dispose(); compact.Dispose(); mark.Dispose(); }
        base.Dispose(disposing);
    }
    [StructLayout(LayoutKind.Sequential, Pack=1)] struct Blend {public byte op,flags,alpha,format;}
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int ht,int flags);
    [DllImport("user32.dll")] static extern IntPtr FindWindow(string cls,string title);
    [DllImport("user32.dll")] static extern IntPtr FindWindowEx(IntPtr h,IntPtr after,string cls,string title);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect rect);
    [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,int flag);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr w,uint id,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IAccessible acc);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h,IntPtr d,ref Point dst,ref Size size,IntPtr source,ref Point src,int key,ref Blend blend,int flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr h,IntPtr item);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr h);
}

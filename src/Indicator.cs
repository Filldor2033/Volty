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
    readonly Timer follow=new Timer { Interval=300 };
    readonly Timer transition=new Timer { Interval=50 };
    readonly WinEventProc onShellEvent;
    IntPtr foregroundHook,barHook,watchedBar,watchedTray;
    Rectangle readyArea,readyTray,readyTarget;
    bool pendingVisibility;
    int transitionStart;
    readonly StripTip hint=new StripTip();
    IntPtr lastCover;
    bool captureActive;
    readonly NotifyIcon compact;
    readonly Icon mark;
    bool hover,light,keysLight,mouseLight,aligning,realign,closing;
    Rectangle shellHighlight;
    int lastShellMove;
    readonly System.Collections.Generic.Dictionary<Rectangle,Bitmap> hotFrames=
        new System.Collections.Generic.Dictionary<Rectangle,Bitmap>();
    float scale=1;
    Rectangle lastTray, lastArea;
    DateTime recheck;
    bool room;
    readonly TraySlots slots;
    DateTime nextAttempt;
    internal bool InTray {get; private set;}
    internal bool BeforeArrow {get; private set;}
    internal bool BeforeMic { get {return InTray && slots.BeforeMic;} }
    internal int InlineStart {get; private set;}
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
        Text=Tray.AppName;
        mark=Art.Logo(SystemInformation.SmallIconSize.Width);
        slots=new TraySlots(this,mark);
        compact=new NotifyIcon {Icon=mark,ContextMenuStrip=tray.Menu};
        onShellEvent=ShellEvent;
        const uint Foreground=3, SkipOwnProcess=2;
        foregroundHook=SetWinEventHook(Foreground,Foreground,IntPtr.Zero,onShellEvent,0,0,SkipOwnProcess);
        transition.Tick+=delegate {
            SyncVisibility();
            if(!closing && !aligning && Visible)
            {
                UpdateHover(Cursor.Position,Environment.TickCount);
                if(InTray && !hover && !captureActive && !owner.Menu.Visible) PrepareNextFrame();
            }
            if(transition.Interval==15 && unchecked(Environment.TickCount-transitionStart)>=500)
                transition.Interval=50;
        };
        // A z-order change need not change the foreground window (e.g. F11).
        transition.Start();
        follow.Tick+=delegate { Align(false); };
        follow.Start();
    }

    void WatchPanel(IntPtr bar,IntPtr tray)
    {
        if(watchedBar==bar && watchedTray==tray) return;
        if(barHook!=IntPtr.Zero) UnhookWinEvent(barHook);
        watchedBar=bar;
        watchedTray=tray;
        readyTarget=Rectangle.Empty;
        uint process;
        uint thread=GetWindowThreadProcessId(bar,out process);
        // Shell visibility, stacking and location changes on the taskbar thread.
        barHook=thread==0 ? IntPtr.Zero : SetWinEventHook(0x8002,0x800b,IntPtr.Zero,onShellEvent,process,thread,2);
    }

    // Out-of-context events arrive on our UI thread. Coalesce them before
    // querying the shell, which can still be in the middle of changing z-order.
    void ShellEvent(IntPtr hook,uint type,IntPtr window,int obj,int child,uint thread,uint time)
    {
        if(!closing && IsHandleCreated && hook==barHook && obj==0 && slots.IsTip(window) &&
           (type==0x8002 || type==0x8003))
        {
            // Handle an inter-cell hide before queued painting or HID updates.
            TrackShellTip();
            return;
        }
        if(closing || !IsHandleCreated || pendingVisibility) return;
        if(hook!=foregroundHook && (obj!=0 || (window!=watchedBar && window!=watchedTray))) return;
        pendingVisibility=true;
        BeginInvoke((Action)delegate {
            pendingVisibility=false;
            if(closing || IsDisposed) return;
            transitionStart=Environment.TickCount;
            transition.Interval=15;
            SyncVisibility();
        });
    }

    void TrackShellTip(int notifiedId=0)
    {
        if(!closing && !aligning && Visible && InTray && !captureActive && !owner.Menu.Visible)
            slots.TrackTip(Cursor.Position,Environment.TickCount,notifiedId);
    }

#if UI_PREVIEW
    internal bool PreviewCovered;
    internal bool PreviewCapture;
    internal IntPtr PreviewTip { get {return hint.PreviewHandle;} }
    internal Rectangle PreviewHighlight { get {return shellHighlight;} }
#endif
    // Both clipping and Print Screen temporarily cover the taskbar. Freeze
    // the frame underneath, including an already open tip, until they leave.
    bool IsCaptureWindow(IntPtr top)
    {
        if(top==IntPtr.Zero) return false;
        var cls=new System.Text.StringBuilder(128);
        GetClassName(top,cls,cls.Capacity);
        string name=cls.ToString();
        if(name=="Shell_ScreenshotOverlay") return true;
        if(name!="Windows.UI.Core.CoreWindow" && name!="Microsoft.UI.Content.DesktopChildSiteBridge" &&
           name!="WinUIDesktopWin32WindowClass" && name!="ScreenClippingHost") return false;
        uint id;
        GetWindowThreadProcessId(top,out id);
        try
        {
            using(var app=System.Diagnostics.Process.GetProcessById((int)id))
                return string.Equals(app.ProcessName,"ScreenClippingHost",StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(app.ProcessName,"SnippingTool",StringComparison.OrdinalIgnoreCase);
        }
        catch(ArgumentException) { return false; }
        catch(InvalidOperationException) { return false; }
        catch(System.ComponentModel.Win32Exception) { return false; }
    }

    bool IsCovered(IntPtr bar,Rectangle area,Rectangle tray)
    {
        var point=new Point(tray.Left+2,area.Top+area.Height/2);
        if(!Screen.FromHandle(bar).Bounds.Contains(point))
        {
            lastCover=IntPtr.Zero;
            captureActive=false;
            return true;
        }
#if UI_PREVIEW
        captureActive=PreviewCapture;
        return PreviewCovered;
#else
        IntPtr top=WindowFromPoint(point);
        IntPtr root=GetAncestor(top,2);
        if(root!=lastCover)
        {
            lastCover=root;
            captureActive=root!=bar && top!=Handle && IsCaptureWindow(root);
        }
        return top!=Handle && root!=bar;
#endif
    }

    internal void SyncVisibility()
    {
        if(closing || aligning || IsDisposed || owner.Menu.Visible || watchedBar==IntPtr.Zero) return;
        Rect a,b;
        if(!IsWindowVisible(watchedBar) || !GetWindowRect(watchedBar,out a) || !GetWindowRect(watchedTray,out b))
        {
            captureActive=false;
            lastCover=IntPtr.Zero;
            if(Visible) Hide();
            return;
        }
        bool covered=IsCovered(watchedBar,a.Value,b.Value);
        if(captureActive) return;
        if(covered)
        {
            if(Visible) Hide();
            return;
        }
        if(Visible)
        {
            if(!hover) RestoreStripOrder();
            return;
        }
        if(compact.Visible) return;
        if(readyTarget.IsEmpty || a.Value!=readyArea || b.Value!=readyTray)
        {
            Align(false);
            return;
        }
        // No HID polling, icon enumeration or desktop sampling on this path.
        if(Bounds!=readyTarget) Bounds=readyTarget;
        hover=false;
        Show();
        PaintLayer();
        RestoreStripOrder();
        recheck=DateTime.MinValue;
    }

    // The original strip only counted pointer events on its own surface as
    // hover. A backing button must not prevent the strip from coming to the
    // front after Explorer finishes its Start animation.
    void RestoreStripOrder()
    {
        if(!Visible || closing || captureActive || owner.Menu.Visible) return;
        var top=WindowFromPoint(new Point(Left+2,Top+Height/2));
        if(top!=Handle && watchedBar!=IntPtr.Zero && GetAncestor(top,2)==watchedBar)
            SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x13);
    }
    protected override void WndProc(ref Message m)
    {
        const int DeviceChange=0x0219, DevNodesChanged=7;
        if(m.Msg==TrayCell.Callback)
        {
            const int RightButtonUp=0x205, MouseMove=0x200;
            if(!closing && slots!=null && slots.ContainsId(m.WParam.ToInt64()))
            {
                if(m.LParam==new IntPtr(RightButtonUp)) ShowMenu(Cursor.Position);
                else if(m.LParam==new IntPtr(MouseMove) && !aligning && Visible && InTray &&
                        !captureActive && !owner.Menu.Visible)
                {
                    // The pointer can already be in the next cell when this
                    // message arrives. Match the button Explorer just painted.
                    int offset=slots.CellOffset(m.WParam.ToInt32());
                    if(offset>=0)
                    {
                        lastShellMove=Environment.TickCount;
                        if(offset!=shellHighlight.Left-Px(1)) TrackShellTip(m.WParam.ToInt32());
                        SetHover(true,HighlightAt(offset,Width,Height,slots.CellWidth,Px(1)));
                        hint.Hide();
                    }
                }
            }
            return;
        }
        if(m.Msg==DeviceChange && m.WParam==new IntPtr(DevNodesChanged) && !closing && owner!=null)
            owner.DevicesChanged();
        base.WndProc(ref m);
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
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if(!Visible && !closing)
        {
            hover=false;
            shellHighlight=Rectangle.Empty;
            slots.EndHover();
            hint.Hide();
        }
    }
    internal static Rectangle HighlightAt(int x,int width,int height,int cell,int margin)
    {
        if(x<0 || x>=width || cell<=2*margin || width%cell!=0) return Rectangle.Empty;
        return new Rectangle(x/cell*cell+margin,0,cell-2*margin,height);
    }
    internal void UpdateHover(Point p,int now)
    {
        if(captureActive) return;
        if(!Visible || owner.Menu.Visible) { hint.Hide(); return; }
        bool inside=Bounds.Contains(p);
        IntPtr hit=inside?WindowFromPoint(p):IntPtr.Zero;
        bool shell=inside && InTray && GetAncestor(hit,2)==watchedBar;
        inside=inside && (hit==Handle || shell);
        if(shell) slots.TrackTip(p,now);
        else slots.EndHover();
        if(shell && !shellHighlight.IsEmpty && unchecked(now-lastShellMove)<60) return;
        SetHover(inside,shell ? HighlightAt(p.X-Left,Width,Height,slots.CellWidth,Px(1)) : Rectangle.Empty);
        if(inside && !shell) hint.Update(this,p,now,tip,scale);
        else hint.Hide();
    }
    void SetHover(bool inside,Rectangle highlight)
    {
        if(hover!=inside || shellHighlight!=highlight)
        {
            hover=inside;
            shellHighlight=highlight;
            PaintLayer(true);
        }
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if(e.Button!=MouseButtons.Right || !ClientRectangle.Contains(e.Location)) return;
        ShowMenu(PointToScreen(e.Location));
    }
    void ShowMenu(Point p)
    {
        if(closing || owner.Menu.Visible) return;
        slots.EndHover();
        hint.Hide();
        SetForegroundWindow(Handle);
        var screen=Screen.FromPoint(p).Bounds;
        bool above=p.Y>screen.Top+screen.Height/2;
        owner.Menu.Show(p,above ? ToolStripDropDownDirection.AboveLeft : ToolStripDropDownDirection.BelowLeft);
    }
    internal void UpdateValues()
    {
        if(closing || IsDisposed) return;
        string value=owner.Summary();
        if(tip!=value)
        {
            tip=value;
            slots.SetTip(tip);
            AccessibleName=tip.Replace("\n",", ");
            compact.Text=tip.Length<=63?tip:owner.Summary(true);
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
        if(closing || IsDisposed || owner.Menu.Visible) return;
        // Explorer and accessibility callbacks can re-enter the message loop.
        // Coalesce a pending device change without nesting two slot updates.
        if(aligning) {realign|=changed; return;}
        aligning=true;
        try
        {
            do
            {
                realign=false;
                AlignCore(changed);
                changed=true;
            } while(realign && !closing && !IsDisposed && !owner.Menu.Visible);
        }
        finally {aligning=false;}
    }

    void AlignCore(bool changed)
    {
        if(changed) readyTarget=Rectangle.Empty;
        if(!owner.Inline) { if(InTray || slots.Overflow) slots.Clear(); InTray=BeforeArrow=false; nextAttempt=DateTime.MinValue; }
        if(owner.Inline && shiftedTray!=IntPtr.Zero) RestorePosition();
        IntPtr bar=FindWindow("Shell_TrayWnd",null);
        IntPtr tray=Child(bar,"TrayNotifyWnd");
        Rect a,b;
        if(bar==IntPtr.Zero || !GetWindowRect(bar,out a) || !GetWindowRect(tray,out b) ||
            a.Value.Width<=a.Value.Height || b.l-a.l<160)
        {
            RestorePosition(); slots.Clear(); InTray=false; Hide(); compact.Visible=true; return;
        }
        var area=a.Value;
        var bounds=b.Value;
        WatchPanel(bar,tray);
        if(!IsWindowVisible(bar) || !Screen.FromHandle(bar).Bounds.Contains(new Point(bounds.Left+2,area.Top+area.Height/2)))
        {
            Hide(); return;
        }
        bool covered=IsCovered(bar,area,bounds);
        if(captureActive) return;
        if(covered && Visible) Hide();
        // Register inline cells even when a fullscreen app currently covers
        // the bar. Windows can then restore their individual visibility.
        if(covered && !owner.Inline) return;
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
            room=owner.Inline && InTray || HasRoom(bar,space,Px(LogicalWidth));
            recheck=DateTime.UtcNow.AddSeconds(3);
            lastTray=bounds;
            lastArea=area;
            changed=changed || oldLight!=light || oldScale!=scale || drawnTip!=tip;
        }
        int w=Px(LogicalWidth);
        Rectangle target=Rectangle.Empty;
        if(owner.Inline && DateTime.UtcNow>=nextAttempt)
        {
            bool previousMic=BeforeMic;
            bool previousArrow=BeforeArrow;
            if(slots.Locate(tray,Math.Min(w,Px(120)),Px(1),sample,out target))
            {
                InlineStart=target.Left;
                target=new Rectangle(target.Left,area.Top,target.Width,area.Height);
                InTray=true;
                BeforeArrow=false;
            }
            else
            {
                if(!slots.Overflow) slots.Clear();
                nextAttempt=DateTime.UtcNow.AddMilliseconds(slots.Overflow?600:2000);
                InTray=false;
                BeforeArrow=true;
                if(!GetWindowRect(tray,out b)) return;
                bounds=b.Value;
            }
            if((previousMic!=BeforeMic || previousArrow!=BeforeArrow) && owner.Window!=null && !owner.Window.IsDisposed)
                owner.Window.Panel.Invalidate();
        }
        if(!InTray)
        {
            if(!room || (!owner.Inline && !Reserve(tray,area,bounds,w)))
            {
                RestorePosition();
                Hide();
                compact.Visible=true;
                return;
            }
            target=new Rectangle((owner.Inline?bounds.Left:area.Right)-w,area.Top,w,area.Height);
        }
        compact.Visible=false;
        readyArea=area;
        readyTray=GetWindowRect(tray,out b)?b.Value:bounds;
        readyTarget=target;
        if(covered) return;
        if(Bounds!=target) { Bounds=target; changed=true; }
        bool show=!Visible;
        if(show) Show();
        if(show || changed) PaintLayer();
        if((show || sample) && Visible && !hover && SampleBackground()) PaintLayer();
        RestoreStripOrder();
    }
    int ValueWidth(int index)
    {
        var r=owner.Last[index];
        return r!=null && r.Level==100 ? 31 : 24;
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

    internal static void PaintShellHover(Graphics g,Rectangle native,bool lightTheme)
    {
        // Explorer already tints the hovered button by about 10%.
        // Match that tint elsewhere and leave the glyphs untouched.
        Color tint=lightTheme?Color.Black:Color.White;
        g.Clear(Color.FromArgb(26,tint));
        g.CompositingMode=CompositingMode.SourceCopy;
        using(var brush=new SolidBrush(Color.FromArgb(1,tint))) g.FillRectangle(brush,native);
        g.CompositingMode=CompositingMode.SourceOver;
    }

    internal Bitmap DrawStrip(bool hot,bool onLight,bool? mouseOnLight=null,Rectangle native=default(Rectangle))
    {
        var result=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(result))
        {
            // Alpha 1 keeps the gaps clickable without a visible background.
            if(hot && !native.IsEmpty) PaintShellHover(g,native,light);
            else g.Clear(Color.FromArgb(hot?22:1,onLight?Color.Black:Color.White));
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(scale,scale);
            Art.Readout(g,owner,Width/(2*scale),Height/(2*scale),
                onLight ? Color.Black:Color.White,(mouseOnLight??onLight) ? Color.Black:Color.White);
        }
        return result;
    }

    string drawnTip;
    // Warm one frame per idle tick, outside the time-critical taskbar show path.
    void PrepareNextFrame()
    {
        int cell=slots.CellWidth;
        if(cell<=0 || hotFrames.Count>=Width/cell) return;
        for(int x=0;x<Width;x+=cell)
        {
            var area=HighlightAt(x,Width,Height,cell,Px(1));
            if(area.IsEmpty || hotFrames.ContainsKey(area)) continue;
            hotFrames[area]=DrawStrip(true,keysLight,mouseLight,area);
            break;
        }
    }
    void ClearFrames()
    {
        foreach(var frame in hotFrames.Values) frame.Dispose();
        hotFrames.Clear();
    }
    void PaintLayer(bool hoverOnly=false)
    {
        if(closing || !Visible || IsDisposed) return;
        if(!hoverOnly) ClearFrames();
        Bitmap image;
        if(hover && !shellHighlight.IsEmpty)
        {
            if(!hotFrames.TryGetValue(shellHighlight,out image))
                hotFrames[shellHighlight]=image=DrawStrip(true,keysLight,mouseLight,shellHighlight);
            UploadFrame(image);
            return;
        }
        using(image=DrawStrip(hover,keysLight,mouseLight)) UploadFrame(image);
    }
    void UploadFrame(Bitmap image)
    {
        if(WindowSurface.Upload(Handle,image,Location,255)) drawnTip=tip;
        else { slots.Clear(); InTray=false; RestorePosition(); Hide(); compact.Visible=true; }
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing && !closing)
        {
            closing=true;
            if(foregroundHook!=IntPtr.Zero) UnhookWinEvent(foregroundHook);
            if(barHook!=IntPtr.Zero) UnhookWinEvent(barHook);
            transition.Dispose();
            follow.Dispose();
            ClearFrames();
            slots.Dispose();
            RestorePosition();
            hint.Dispose();
            compact.Dispose();
            mark.Dispose();
        }
        base.Dispose(disposing);
    }

    delegate void WinEventProc(IntPtr hook,uint type,IntPtr window,int obj,int child,uint thread,uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,WinEventProc callback,uint process,uint thread,uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int ht,int flags);
    [DllImport("user32.dll")] static extern IntPtr FindWindow(string cls,string title);
    [DllImport("user32.dll")] static extern IntPtr FindWindowEx(IntPtr h,IntPtr after,string cls,string title);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect rect);
    [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,int flag);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,System.Text.StringBuilder text,int size);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr w,uint id,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IAccessible acc);
}

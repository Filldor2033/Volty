using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using Accessibility;
using Node=WindowsBattery.Node;

class Tests
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr FindWindow(string cls,string title);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rectangle coords);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int id,IntPtr wp,IntPtr lp);
    [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr w,uint id,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IAccessible acc);
    static bool IsInline(Indicator strip)
    {
        if(strip.InTray) return strip.Left==strip.InlineStart && !strip.BeforeArrow;
#if PIN_TEST
        return false;
#else
        Rectangle bounds;
        var tray=FindWindowEx(FindWindow("Shell_TrayWnd",null),IntPtr.Zero,"TrayNotifyWnd",null);
        return strip.BeforeArrow && GetWindowRect(tray,out bounds) && strip.Right==bounds.X;
#endif
    }
    static void CheckVisibility(Indicator strip)
    {
        var target=strip.Bounds;
        bool inline=strip.InTray;
        // Do not pump messages or wait for the 300 ms layout timer.
        for(int i=0;i<3;i++)
        {
            strip.PreviewCovered=true;
            strip.SyncVisibility();
            Check(!strip.Visible && !strip.Compact);
            strip.PreviewCovered=false;
            strip.SyncVisibility();
            Check(strip.Visible && strip.Bounds==target && strip.InTray==inline);
        }
        Console.WriteLine("Visibility restored at "+target);
    }
    static void CheckSharedPopup(Indicator strip)
    {
        var left=new Point(strip.Left+2,strip.Top+strip.Height/2);
        var outside=new Point(strip.Right+10,left.Y);
        var foreground=GetForegroundWindow();
        strip.UpdateHover(outside,0);
        strip.UpdateHover(left,100);
        Check(!IsWindowVisible(strip.PreviewTip));
        strip.UpdateHover(left,550);
        var tip=strip.PreviewTip;
        Rectangle box;
        if(!IsWindowVisible(tip) || !GetWindowRect(tip,out box)) throw new Exception("Tracking tip not visible");
        Check(box.Y>=strip.Bottom || box.Height<=strip.Top);
        for(int x=left.X;x<strip.Right;x+=3)
        {
            strip.UpdateHover(new Point(x,left.Y),600+x-left.X);
            Rectangle next;
            Check(tip==strip.PreviewTip && IsWindowVisible(tip) && GetWindowRect(tip,out next) && next==box);
        }
        strip.PreviewCovered=strip.PreviewCapture=true;
        strip.SyncVisibility();
        strip.UpdateHover(outside,900);
        Check(strip.Visible && IsWindowVisible(tip));
        strip.PreviewCovered=strip.PreviewCapture=false;
        strip.SyncVisibility();
        strip.UpdateHover(outside,950);
        Check(!IsWindowVisible(tip) && foreground==GetForegroundWindow());
        Console.WriteLine("Shared popup stayed stationary through hover and capture, size {0}x{1}",box.Width-box.X,box.Height-box.Y);
    }

    static void CheckShellTips(Indicator strip)
    {
        if(!strip.InTray) return;
        var toolbar=FindWindow("Shell_TrayWnd",null);
        foreach(string cls in new[]{"TrayNotifyWnd","SysPager","ToolbarWindow32"})
            toolbar=FindWindowEx(toolbar,IntPtr.Zero,cls,null);
        var id=typeof(IAccessible).GUID;
        IAccessible acc;
        Check(AccessibleObjectFromWindow(toolbar,0xfffffffc,ref id,out acc)==0);
        try
        {
            int width=0,count=0;
            for(int i=1;i<=acc.accChildCount;i++)
            {
                int x,y,w,h;
                acc.accLocation(out x,out y,out w,out h,i);
                if(w<=0 || h<=0 || x<strip.Left || x+w>strip.Right) continue;
                string text=(acc.get_accName(i)??"").Replace("\r\n","\n");
                if(text!=strip.Tip) throw new Exception("Unexpected shell tip at "+x+": "+text);
                width+=w;
                count++;
            }
            Check(width==strip.Width && count>0);
            Console.WriteLine("Shared shell tooltip verified for {0} cells",count);
        }
        finally { Marshal.ReleaseComObject(acc); }
    }

    static void CheckOrder(Indicator strip)
    {
        Check(IsInline(strip));
        if(strip.BeforeArrow) { Console.WriteLine("Unpinned test binary before chevron at "+strip.Right); return; }
        var toolbar=FindWindow("Shell_TrayWnd",null);
        foreach(string cls in new[]{"TrayNotifyWnd","SysPager","ToolbarWindow32"})
            toolbar=FindWindowEx(toolbar,IntPtr.Zero,cls,null);
        var id=typeof(IAccessible).GUID;
        IAccessible acc;
        Check(AccessibleObjectFromWindow(toolbar,0xfffffffc,ref id,out acc)==0);
        try
        {
            int? mic=null,net=null;
            int best=0;
            for(int i=1;i<=acc.accChildCount;i++)
            {
                int x,y,w,h;
                acc.accLocation(out x,out y,out w,out h,i);
                if(w<=0 || h<=0) continue;
                string label=(acc.get_accName(i)??"").ToLowerInvariant();
                int rank=TraySlots.MicPriority(label);
                if(rank>best) {mic=x; best=rank;}
                else if(label.Contains("интернет") || label.Contains("internet access") || label.Contains("сеть")) net=x;
            }
            Console.WriteLine("Charge right={0}, microphone left={1}, network left={2}",strip.Right,mic,net);
            Check(strip.BeforeMic==mic.HasValue && strip.Right==(mic??net));
        }
        finally { Marshal.ReleaseComObject(acc); }
    }
    static void CheckIcons(Settings window)
    {
        for(int i=0;i<2;i++)
        {
            var handle=SendMessage(window.Handle,0x7f,new IntPtr(i),IntPtr.Zero);
            Check(handle!=IntPtr.Zero);
            using(var icon=Icon.FromHandle(handle))
            {
                Console.WriteLine("Window icon {0}: {1}",i,icon.Size);
                Check(icon.Size==(i==0?SystemInformation.SmallIconSize:SystemInformation.IconSize));
                using(var bitmap=icon.ToBitmap()) bitmap.Save(i==0?"SmallIcon.png":"TaskbarIcon.png");
            }
        }
    }
    static void Press(SettingsPanel panel,int x,int y)
    {
        float s=panel.Width/544f;
        var lp=new IntPtr((int)(s*x)|((int)(s*(y-SettingsPanel.Offset))<<16));
        SendMessage(panel.Handle,0x201,new IntPtr(1),lp);
        SendMessage(panel.Handle,0x202,IntPtr.Zero,lp);
        Application.DoEvents();
    }

    static void Capture(Settings window,string file)
    {
        var p=window.Panel;
        window.Refresh();
        Application.DoEvents();
        Thread.Sleep(180);
        var origin=p.PointToScreen(Point.Empty);
        foreach(var point in new[]{new Point(5,5),new Point(p.Width-5,p.Height-5),new Point(p.Width/2,p.Height/2)})
            if(WindowFromPoint(p.PointToScreen(point))!=p.Handle) {Console.WriteLine("Panel obscured: "+file);return;}
        using(var live=new Bitmap(p.Width,p.Height))
        using(var paint=Graphics.FromImage(live))
        {
            paint.CopyFromScreen(origin,Point.Empty,live.Size);
            live.Save(file);
            Console.WriteLine("Captured "+file);
        }
    }
    static int TrayEdge()
    {
        Rectangle r;
        Check(GetWindowRect(FindWindowEx(FindWindow("Shell_TrayWnd",null),IntPtr.Zero,"TrayNotifyWnd",null),out r));
        return r.Width; // native RECT right
    }
    static void CheckTipTransition()
    {
        var state=new TipTransition();
        Check(!state.Resume(1,0,false) && !state.Resume(2,180,false));
        Check(!state.Resume(2,700,true));
        Check(!state.Resume(2,720,false)); // no restart on ordinary dismissal
        Check(state.Resume(3,730,false));
        state.Requested(3,730);
        Check(!state.Resume(3,750,false));
        Check(!state.Resume(3,780,true));
        Check(!state.Resume(4,790,true) && !state.Resume(4,795,true) && state.Resume(4,797,false));
        state.Requested(4,797);
        Check(!state.Resume(4,799,true) && state.Resume(3,802,false));
        state.Reset();
        Check(!state.Resume(1,800,false));
        Check(!state.Resume(1,1300,true) && state.Resume(0,1600,false));
        state.Reset();
        for(int t=0;t<420;t+=10) Check(!state.Resume(t/10%5,t,false));
        Check(state.Resume(2,420,false));
        state.Requested(2,420);
        Check(!state.Resume(2,430,false) && state.Resume(2,455,false));
        state.Requested(2,455);
        Check(!state.Resume(2,520,false));
        state.Reset();
        Check(!state.Resume(4,550,false)); // leaving the whole strip re-arms the delay
        Check(!state.Resume(4,970,true));
        foreach(int id in new[]{3,2,1,0,1,2,3,4})
        {
            Check(state.Resume(id,980,false));
            state.Requested(id,980);
            Check(!state.Resume(id,981,true));
        }
        Console.WriteLine("Shell tooltip transitions passed");
    }

    static void CheckShellHighlight()
    {
        foreach(int count in new[]{2,3,5})
        foreach(int cell in new[]{24,30,36,48})
        foreach(bool light in new[]{false,true})
        using(var image=new Bitmap(count*cell,40,System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
        using(var g=Graphics.FromImage(image))
        {
            int margin=(int)Math.Round(cell/24.0);
            for(int x=-1;x<=image.Width;x++)
            {
                var hot=Indicator.HighlightAt(x,image.Width,image.Height,cell,margin);
                if(x<0 || x==image.Width) {Check(hot.IsEmpty);continue;}
                Check(hot.Left==x-x%cell+margin && hot.Width==cell-2*margin);
                if(x%cell!=0) continue;
                Indicator.PaintShellHover(g,hot,light);
                for(int p=0;p<image.Width;p++)
                {
                    var pixel=image.GetPixel(p,5);
                    if(pixel.A!=(hot.Contains(p,5)?1:26) || Math.Abs(pixel.R-(light?0:255))>1)
                        throw new Exception("Unexpected hover tint "+pixel+" at "+p+" inside "+hot+" light="+light);
                    double alpha=1-(1-pixel.A/255.0)*(hot.Contains(p,5)?0.9:1);
                    Check(Math.Abs(alpha-0.102)<0.003);
                }
            }
        }
        Console.WriteLine("Tray hover passed for 2, 3 and 5 cells at four scales in both themes");
    }
    static void Check(bool success) { if (!success) throw new Exception("Test failed"); }
    static void CheckMotion(Popup menu,bool show)
    {
        var limit=DateTime.UtcNow.AddSeconds(2);
        bool intermediate=false;
        bool animated=menu.Moving;
        while(menu.Moving && DateTime.UtcNow<limit)
        {
            Application.DoEvents();
            var alpha=menu.SurfaceLayer.Alpha;
            if(alpha>0 && alpha<255) intermediate=true;
            Thread.Sleep(5);
        }
        Application.DoEvents();
        Console.WriteLine("Menu visible={0}, animated={1}, partial alpha={2}",menu.Visible,animated,intermediate);
        Check(menu.Visible==show && !menu.Moving && (!animated || intermediate));
    }
    static void CheckCurves(Settings form)
    {
        foreach(float scale in new[]{1f,1.25f,1.5f,2f})
        {
            using(var b=new Bitmap((int)(324*scale),(int)(52*scale)))
            using(var g=Graphics.FromImage(b))
            {
                g.Clear(Art.Card);
                g.ScaleTransform(scale,scale);
                g.TranslateTransform(-181,-305);
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                form.DrawPosition(g,false);
                int left=(int)(8*scale),top=(int)(8*scale);
                int width=(int)Math.Floor(151*scale+.5),height=(int)(36*scale);
                b.Save("Position"+(int)(100*scale)+".png");
                int partial=0;
                for(int y=0;y<8*scale;y++)
                for(int x=0;x<8*scale;x++)
                {
                    int blue=b.GetPixel(left+x,top+y).B;
                    // The exposed background on the outside also has its own radius.
                    if(x+y<3*scale) continue;
                    Check(blue==b.GetPixel(left+width-1-x,top+y).B);
                    Check(blue==b.GetPixel(left+x,top+height-1-y).B);
                    if(blue>Art.Ink.B && blue<Art.Tint[1].B) partial++;
                }
                Check(partial>=5 && b.GetPixel(left+width/2,top).B==Art.Tint[1].B);
                Console.WriteLine("Scale {0}%: mirrored curves / {1} partial pixels",scale*100,partial);
            }
        }
    }
    static byte[] Packet(string hex) { return hex.Split('-').Select(s=>Convert.ToByte(s,16)).ToArray(); }

    static void CheckUsb()
    {
        var mouse=Packet("11-06-37-38-50-41-1C-05-05-00-00-50-01-00-00-00-00-00-00-00-00");
        for(int i=1;i<mouse.Length;i++) mouse[i]^=255;
        Check(Batteries.ParseMouse(mouse)==null);
        var m=Batteries.ParseMouse(mouse,true);
        Check(m.Wired && m.Level==80 && m.Charging);
        mouse[11]=154;
        Check(Batteries.ParseMouse(mouse,true)==null);

        var keys=Packet("00-55-10-14-00-00-01-00-00-00-00-00-92-45-0C-D6-80-15-01-00-00-07-00-16-0A-22-00-01-00");
        Array.Resize(ref keys,65);
        var k=Batteries.ParseKeyboard(keys);
        Check(k.Wired && !k.Level.HasValue && k.Charging && k.Percent=="—");
        keys[26]=64;
        Check(Batteries.ParseKeyboard(keys).Percent=="64%");
        keys[26]=101;
        Check(Batteries.ParseKeyboard(keys)==null);
        keys[26]=0;
        Array.Resize(ref keys,33);
        Check(Batteries.ParseKeyboard(keys).Percent=="0%");
        Console.WriteLine("USB mouse and keyboard reports passed");
    }

    static void CheckWindowsBatteries()
    {
        var m=Guid.NewGuid();
        var k=Guid.NewGuid();
        var nodes=new[]{
            new Node {Id=m,Container=true,Online=true,Name="Test Mouse",Categories="Input.Mouse"},
            new Node {Id=m,Online=true,Level=0},
            new Node {Id=k,Online=true,Kinds=2,Name="Test Keyboard"},
            new Node {Id=k,Online=true,Level=100,Charge=1}
        };
        var readings=new Reading[2];
        WindowsBattery.Merge(readings,nodes.Reverse());
        Check(readings[0].Name=="Test Mouse" && readings[0].Level==0 && !readings[0].ChargeState.HasValue);
        Check(readings[1].Name=="Test Keyboard" && readings[1].Level==100 && readings[1].Charging);
        var direct=new Reading(45,false,"Receiver");
        readings[0]=direct;
        WindowsBattery.Merge(readings,nodes);
        Check(readings[0]==direct);
        nodes[0].Online=false;
        nodes[3].Level=101;
        readings=new Reading[2];
        WindowsBattery.Merge(readings,nodes);
        Check(readings.All(r=>r==null));
        WindowsBattery.Merge(readings,new[]{
            new Node {Id=Guid.NewGuid(),Online=true,Level=50,Categories="Audio",Kinds=1},
            new Node {Id=Guid.NewGuid(),Online=true,Level=50,Categories="Input.Gaming.Gamepad",Kinds=2},
            new Node {Id=Guid.NewGuid(),Online=true,Level=50,Kinds=3},
            new Node {Id=Guid.NewGuid(),Online=true,Level=50},
            new Node {Id=Guid.NewGuid(),Online=true,Kinds=1},
            new Node {Id=Guid.Empty,Online=true,Kinds=1,Level=1},
            new Node {Id=m,Online=true,Level=21,Kinds=2},
            new Node {Id=m,Online=true,Level=40,Kinds=2}
        });
        Check(readings.All(r=>r==null));
        WindowsBattery.Merge(readings,new[]{
            new Node {Id=m,Online=true,Level=36,Charge=2,Kinds=3,Primary="Input.Mouse",Name="MX\nTest"}
        });
        Check(readings[0].Name=="MXTest" && !readings[0].ChargeState.HasValue && readings[1]==null);
        Console.WriteLine("Windows battery matching tests passed");
    }

    [STAThread]
    static int Main(string[] args)
    {
        try { RunTests(args); return 0; }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
    }
    static void RunTests(string[] args)
    {
        Tray.SetProcessDPIAware();
        CheckTipTransition();
        CheckShellHighlight();
        CheckWindowsBatteries();
        CheckUsb();
        string longName=new string('A',100);
        string fitted=Tray.FitTip(longName," • 100% • заряжается",longName," • 76% • от батареи");
        Check(fitted.Length==127 && fitted.Contains("100% • заряжается") && fitted.EndsWith("76% • от батареи"));
        Check(Tray.FitTip("","",longName," • 33%").Equals("Volty\n"+longName+" • 33%"));
        byte[] mouse = Packet("11-06-37-38-50-41-1C-05-05-00-09-54-00-54-00-00-00-00-00-00-00");
        for (int i=1;i<mouse.Length;i++) mouse[i]^=255;
        Check(Batteries.ParseMouse(mouse).Level==84);
        mouse[12]=254; Check(Batteries.ParseMouse(mouse).Charging);
        mouse[12]=255; Check(!Batteries.ParseMouse(mouse).Charging);
        mouse[11]=255; Check(Batteries.ParseMouse(mouse).Level==0);
        mouse[11]=0; Check(Batteries.ParseMouse(mouse)==null);
        mouse[10]=254; mouse[11]=235; Check(Batteries.ParseMouse(mouse)==null);
        Check(Batteries.ParseMouse(new byte[]{0x11,0xf9})==null);
        Check(Batteries.ParseMouse(new byte[21])==null);
        byte[] keys=Packet("00-55-10-14-00-00-01-00-00-00-00-00-92-45-0C-D6-80-15-01-00-00-07-00-22-00-02-0C-00-00-00-00-00-00");
        Check(Batteries.ParseKeyboard(keys).Level==12);
        keys[26]=100; keys[27]=1; Check(Batteries.ParseKeyboard(keys).Charging);
        keys[26]=101; Check(Batteries.ParseKeyboard(keys)==null);
        keys[26]=42; keys[15]=0; Check(Batteries.ParseKeyboard(keys)==null);
        Check(Batteries.ParseKeyboard(new byte[10])==null);
        Console.WriteLine("Parser tests passed");
        if(args.Contains("live"))
        {
            var nodes=WindowsBattery.Enumerate();
            var detected=new Reading[2];
            WindowsBattery.Merge(detected,nodes);
            Console.WriteLine("Windows battery readings for active mice and keyboards: "+detected.Count(r=>r!=null));
            for (int i=0;i<5;i++)
            {
                var values=Batteries.Scan();
                Console.WriteLine("Mouse / Keyboard: "+string.Join(" / ",values.Select(r=>r==null?"--":r.Percent+(r.Wired?" USB ":" ")+(r.Charging?"charging":""))));
                Thread.Sleep(1000);
            }
        }
        if(args.Contains("ui"))
        {
            // Run a real STA message loop and let WinForms tear it down
            // before the test process and the CLR begin shutting down.
            var ui=new Thread(RunUI);
            ui.SetApartmentState(ApartmentState.STA);
            ui.Start();
            ui.Join();
            Console.WriteLine("UI thread released");
        }
    }

    static void RunUI()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        EventHandler start=null;
        start=delegate {
            Application.Idle-=start;
            try { TestTray(); }
            finally { Application.ExitThread(); }
        };
        Application.Idle+=start;
        Application.Run();
    }

    static void TestTray()
    {
        int original=TrayEdge();
        string file=Path.GetFullPath(Guid.NewGuid()+".test.ini");
        try
        {
            using (var tray=new Tray(file))
            {
                var strip=tray.Strip;
                Console.WriteLine("Strip "+strip.Bounds+" visible "+strip.Visible+" compact "+strip.Compact);
                Check(tray.Inline && IsInline(strip) && TrayEdge()==original);
                Check(tray.SetPosition(false) && strip.Right==original && TrayEdge()==strip.Left);
                CheckVisibility(strip);
                Check(tray.SetPosition(true) && IsInline(strip) && TrayEdge()==original);
                CheckVisibility(strip);
                Check(tray.Mask==3 && strip.Visible && !strip.Compact);
                Check(tray.Menu.Items.Count==2 && tray.Menu.Items[0].Text=="Настройки" && tray.Menu.Items[1].Text=="Выход");
                var mouseUp=typeof(Indicator).GetMethod("OnMouseUp",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                foreach(int n in new[]{1,2})
                {
                    mouseUp.Invoke(strip,new object[]{new MouseEventArgs(MouseButtons.Left,n,10,10,0)});
                    Check(tray.Window==null && !tray.Menu.Visible);
                }
                tray.Apply(new[]{new Reading(84,null,"Example Mouse"),new Reading(12,false,"Example Keyboard")},DateTime.Now);
                Check(strip.Text=="Volty" && tray.Menu.AccessibleName=="Volty");
                Check(strip.Tip.StartsWith("Volty\nExample Keyboard") && strip.Tip.EndsWith("Example Mouse • 84%"));
                Check(strip.Tip.Contains("12% • от батареи"));
                if(strip.InTray)
                {
                    var highlights=new System.Collections.Generic.HashSet<Rectangle>();
                    for(int i=1;i<=5;i++)
                    {
                        SendMessage(strip.Handle,TrayCell.Callback,(IntPtr)i,(IntPtr)0x200);
                        if(!strip.PreviewHighlight.IsEmpty) highlights.Add(strip.PreviewHighlight);
                    }
                    if(strip.Width==120) Check(highlights.Count==5);
                    foreach(var msg in new[]{0x202,0x203,0x200})
                        SendMessage(strip.Handle,TrayCell.Callback,(IntPtr)1,(IntPtr)msg);
                    Check(!tray.Menu.Visible && tray.Window==null);
                    SendMessage(strip.Handle,TrayCell.Callback,(IntPtr)1,(IntPtr)0x205);
                    Check(tray.Menu.Visible && tray.Menu.Items.Count==2);
                    tray.Menu.Close();
                    Check(!tray.Menu.Visible);
                    Console.WriteLine("Shell right-click opened the menu, left clicks ignored");
                }
                CheckSharedPopup(strip);
                CheckShellTips(strip);
                CheckVisibility(strip);
                CheckShellTips(strip);
                Application.DoEvents();
                for(int x=2;x<strip.Width;x+=4)
                    Check(WindowFromPoint(strip.PointToScreen(new Point(x,strip.Height/2)))==strip.Handle);
                using(var b=new Bitmap(strip.Width,strip.Height))
                using(var g=Graphics.FromImage(b))
                {
                    using(var frame=strip.DrawStrip(false,false))
                    {
                        g.Clear(Color.FromArgb(32,32,32));
                        g.DrawImageUnscaled(frame,0,0);
                    }
                    b.Save("OnTaskbar.png");
                }
                mouseUp.Invoke(strip,new object[]{new MouseEventArgs(MouseButtons.Right,1,25,20,0)});
                Application.DoEvents();
                Check(tray.Menu.Visible);
                Console.WriteLine("Menu "+tray.Menu.Bounds+" items "+tray.Menu.Items[0].Bounds+" and "+tray.Menu.Items[1].Bounds);
                tray.Menu.Items[0].Select();
                CheckMotion(tray.Menu,true);
                using(var b=tray.Menu.SurfaceLayer.Render())
                {
                    Check(b.GetPixel(0,0).A==0 && b.GetPixel(b.Width/2,1).A==255);
                    b.Save("Popup.png");
                }
                tray.Menu.Close(ToolStripDropDownCloseReason.AppClicked);
                CheckMotion(tray.Menu,false);
                Check(tray.Window==null);
                mouseUp.Invoke(strip,new object[]{new MouseEventArgs(MouseButtons.Right,1,25,20,0)});
                CheckMotion(tray.Menu,true);
                var button=tray.Menu.Items[0].Bounds;
                var where=new IntPtr((button.Top+button.Height/2)*65536+button.Width/2);
                SendMessage(tray.Menu.Handle,0x200,IntPtr.Zero,where);
                SendMessage(tray.Menu.Handle,0x201,new IntPtr(1),where);
                SendMessage(tray.Menu.Handle,0x202,IntPtr.Zero,where);
                CheckMotion(tray.Menu,false);
                DateTime until=DateTime.Now.AddSeconds(6);
                while(tray.Busy && DateTime.Now<until) { Application.DoEvents(); Thread.Sleep(20); }
                Check(!tray.Busy && tray.Window.Visible);
                Check(tray.Window.Text=="Volty — Настройки" && Application.ProductName=="Volty");
                CheckIcons(tray.Window);
                Check(tray.Window.FormBorderStyle==FormBorderStyle.None);
                Check(tray.Window.Placement.Checked);
                CheckCurves(tray.Window);
                tray.Window.TopMost=true;
                tray.Window.BringToFront();
                Capture(tray.Window,"FirstOpen.png");
                Press(tray.Window.Panel,224,125);
                Check(tray.Mask==1);
                Capture(tray.Window,"FirstToggle.png");
                Press(tray.Window.Panel,224,125);
                Check(tray.Mask==3);
                var stable=DateTime.UtcNow.AddMilliseconds(2400);
                while(DateTime.UtcNow<stable) {Application.DoEvents();Thread.Sleep(30);}
                Check(strip.Visible && IsInline(strip));
                CheckOrder(strip);
                tray.Apply(new[]{new Reading(80,false),new Reading(43,true)},DateTime.Now);
                tray.Apply(new[]{new Reading(80,true,Batteries.MouseName,true),
                                 new Reading(null,true,Batteries.KeyboardName,true)},DateTime.Now);
                Check(!tray.Stale[1] && tray.IsCharging(1) && tray.Last[1].Percent=="—");
                Check(strip.Tip.Contains("процент недоступен • USB • заряжается") && !strip.Tip.Contains("43%"));
                Check(strip.Tip.Contains("80% • USB • заряжается"));
                CheckSharedPopup(strip);
                CheckShellTips(strip);
                using(var wired=tray.Window.SurfaceLayer.Render()) wired.Save("Wired.png");
                using(var icons=strip.DrawStrip(false,false)) icons.Save("WiredTray.png");
                tray.Apply(new Reading[2],DateTime.Now.AddSeconds(1));
                Check(!tray.IsCharging(1) && tray.Last[0]==null && tray.Last[1]==null);
                tray.Apply(new[]{new Reading(84,true,Batteries.MouseName),new Reading(10,true,Batteries.KeyboardName)},DateTime.Now);
                tray.Window.Theme.PerformClick();
                tray.Window.Refresh();
                tray.Window.Theme.PerformClick();
                tray.Window.Refresh();
                for(int pass=0;pass<2;pass++)
                using(var bitmap=new Bitmap(tray.Window.Width,tray.Window.Height))
                {
                    tray.Window.Refresh();
                    Application.DoEvents();
                    Thread.Sleep(150);
                    tray.Window.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));
                    Capture(tray.Window,pass==0?"PanelDark.png":"PanelLight.png");
                    var bar=bitmap.GetPixel(bitmap.Width/2,18);
                    Check(pass==0 ? bar.R<60 : bar.R>230);
                    foreach(var control in new[]{tray.Window.Theme,tray.Window.Minimize,tray.Window.CloseButton})
                        Check(control.BackColor.ToArgb()==bar.ToArgb());
                    Check(tray.Window.Panel.Controls.Count==0);
                    foreach(var toggle in tray.Window.Toggles)
                    {
                        var rect=toggle.Bounds;
                        rect.Offset(0,43);
                        if(toggle.Checked)
                        {
                            var track=bitmap.GetPixel(rect.Left+rect.Width/4,rect.Top+rect.Height/2);
                            Check(track.B>track.G && track.G>track.R && track.ToArgb()==(pass==0?Art.Tint[1]:Art.Blue).ToArgb());
                        }
                        var left=bitmap.GetPixel(rect.Left,rect.Top+rect.Height/2);
                        var outside=bitmap.GetPixel(rect.Left-1,rect.Top+rect.Height/2);
                        Check(Math.Abs(left.R-outside.R)<5 && Math.Abs(left.B-outside.B)<5);
                    }
                    using(var masked=tray.Window.SurfaceLayer.Render())
                    {
                        Check(masked.GetPixel(0,0).A==0 && masked.GetPixel(25,1).A==255);
                        float scale=masked.Width/544f;
                        foreach(int center in new[]{84,325})
                        {
                            int colored=0;
                            for(int y=164;y<=190;y++)
                            for(int x=center-10;x<=center+10;x++)
                            {
                                Color pixel=masked.GetPixel((int)(x*scale),(int)(y*scale));
                                if(pixel.G-pixel.R>40) colored++;
                            }
                            Console.WriteLine("Device artwork at {0}: {1} accent pixels",center,colored);
                            Check(colored>80);
                        }
                        masked.Save(pass==0?"Preview.png":"Light.png");
                        var box=tray.Window.Toggles[1].Bounds;
                        box.Offset(0,43);
                        box.Inflate(8,6);
                        using(var clip=masked.Clone(box,masked.PixelFormat)) clip.Save(pass==0?"Toggle.png":"ToggleLight.png");
                    }
                    if(pass==0)
                    {
                        Press(tray.Window.Panel,418,331);
                        Check(!strip.InTray && strip.Right==original);
                    }
                    else
                    {
                        Check(tray.Menu.Light);
                        mouseUp.Invoke(strip,new object[]{new MouseEventArgs(MouseButtons.Right,1,25,20,0)});
                        tray.Menu.Items[0].Select();
                        CheckMotion(tray.Menu,true);
                        using(var menu=tray.Menu.SurfaceLayer.Render())
                        {
                            Check(menu.GetPixel(10,menu.Height-12).R>220);
                            menu.Save("PopupLight.png");
                        }
                        tray.Menu.Close(ToolStripDropDownCloseReason.Keyboard);
                        CheckMotion(tray.Menu,false);
                    }
                    tray.Window.Theme.PerformClick();
                    Check(tray.Window.Light==(pass==0));
                }
                Press(tray.Window.Panel,267,331);
                Check(IsInline(strip) && tray.Inline);
                CheckOrder(strip);
                tray.Apply(new[]{new Reading(84,false),new Reading(12,false)},DateTime.Now);
                using(var b=new Bitmap(strip.Width+40,strip.Height*4))
                using(var g=Graphics.FromImage(b))
                {
                    for(int i=0;i<4;i++)
                    {
                        if(i==3) tray.Apply(new[]{new Reading(100,false),new Reading(100,false)},DateTime.Now);
                        g.FillRectangle(i==1?Brushes.WhiteSmoke:Brushes.Black,0,i*strip.Height,b.Width,strip.Height);
                        if(i==2) g.FillRectangle(Brushes.White,0,i*strip.Height,strip.Width/2,strip.Height);
                        using(var frame=strip.DrawStrip(false,i==1 || i==2,i==1))
                        {
                            g.DrawImageUnscaled(frame,0,i*strip.Height);
                            for(int y=0;y<frame.Height;y++) Check(frame.GetPixel(frame.Width-3,y).A<=24);
                        }
                    }
                    b.Save("Icons.png");
                }
                using(var b=new Bitmap(strip.Width,strip.Height*3))
                using(var g=Graphics.FromImage(b))
                {
                    for(int i=1;i<=3;i++)
                    {
                        tray.Apply(new[]{new Reading(84,(i&1)!=0),new Reading(10,(i&2)!=0)},DateTime.Now);
                        Check(tray.IsCharging(0)==((i&1)!=0) && tray.IsCharging(1)==((i&2)!=0));
                        Check(tray.Summary().Contains("заряжается"));
                        g.FillRectangle(i==2?Brushes.WhiteSmoke:Brushes.Black,0,(i-1)*strip.Height,b.Width,strip.Height);
                        using(var frame=strip.DrawStrip(false,i==2))
                        {
                            g.DrawImageUnscaled(frame,0,(i-1)*strip.Height);
                            for(int x=0;x<frame.Width;x++) for(int y=0;y<frame.Height;y++)
                            {
                                var px=frame.GetPixel(x,y);
                                Check(px.R==px.G && px.G==px.B);
                            }
                        }
                    }
                    b.Save("Charging.png");
                }
                tray.Apply(new Reading[2],DateTime.Now.AddSeconds(35));
                Check(!tray.IsCharging(0) && !tray.IsCharging(1) && !tray.Summary().Contains("заряжается"));
                tray.Window.Minimize.PerformClick();
                Application.DoEvents();
                Check(tray.Window.WindowState==FormWindowState.Minimized);
                tray.Menu.Items[0].PerformClick();
                Check(tray.Window.WindowState==FormWindowState.Normal);
                var s=tray.Window.Toggles;
                for(int n=0;n<3;n++)
                {
                    s[0].Checked=false;
                    s[1].Checked=false;
                    s[0].Checked=true;
                    s[1].Checked=true;
                    Application.DoEvents();
                    Check(tray.Mask==3 && IsInline(strip));
                }
                CheckOrder(strip);
                tray.Apply(new[]{new Reading(55,null,"Test Mouse"),new Reading(50,null,"Test Keyboard")},DateTime.Now);
                s[0].Checked=false; Check(tray.Mask==2 && !strip.Tip.Contains("Test Mouse"));
                CheckShellTips(strip);
                s[1].Checked=false; Check(tray.Mask==0 && strip.Visible);
                Check(strip.Tip=="Volty • Настройки");
                CheckShellTips(strip);
                s[0].Checked=true; Check(tray.Mask==1 && strip.Tip.Contains("Test Mouse") && !strip.Tip.Contains("Test Keyboard"));
                CheckShellTips(strip);
                tray.Window.Placement.Checked=false;
                tray.Window.CloseButton.PerformClick();
                Check(tray.Window.IsDisposed);
                until=DateTime.Now.AddSeconds(6);
                while(tray.Busy && DateTime.Now<until) { Application.DoEvents(); Thread.Sleep(20); }
                Check(!tray.Busy);
                Check(strip.Visible);
                tray.Apply(new[]{new Reading(84,false),new Reading(12,false)},DateTime.Now);
                tray.Apply(new Reading[2],DateTime.Now.AddSeconds(30));
                Check(tray.Stale[0] && tray.Last[0].Level==84 && strip.Tip.Contains("на "));
                tray.Apply(new Reading[2],DateTime.Now.AddMinutes(6));
                Check(tray.Last[0]==null && tray.Last[1]==null);
            }
            using(var tray=new Tray(file)) Check(tray.Mask==1 && !tray.Inline && tray.Strip.Tip.Contains("Мышь") && !tray.Strip.Tip.Contains("Клавиатура"));
            Console.WriteLine("Tray right edge before/after "+original+" / "+TrayEdge());
            Check(TrayEdge()==original);
            Console.WriteLine("Tray and persistence tests passed");
        }
        finally
        {
            if(File.Exists(file)) File.Delete(file);
            string position=Path.ChangeExtension(file,"position");
            if(File.Exists(position)) File.Delete(position);
            string theme=Path.ChangeExtension(file,"theme");
            if(File.Exists(theme)) File.Delete(theme);
        }
    }
}

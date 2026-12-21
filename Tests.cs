using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;
using System.IO;

class Tests
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr FindWindow(string cls,string title);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rectangle coords);
    static int TrayEdge()
    {
        Rectangle r;
        Check(GetWindowRect(FindWindowEx(FindWindow("Shell_TrayWnd",null),IntPtr.Zero,"TrayNotifyWnd",null),out r));
        return r.Width; // native RECT right
    }
    static void Check(bool success) { if (!success) throw new Exception("Test failed"); }
    static byte[] Packet(string hex) { return hex.Split('-').Select(s=>Convert.ToByte(s,16)).ToArray(); }

    [STAThread]
    static void Main(string[] args)
    {
        Tray.SetProcessDPIAware();
        byte[] mouse = Packet("11-06-37-38-50-41-1C-05-05-00-09-54-00-54-00-00-00-00-00-00-00");
        for (int i=1;i<mouse.Length;i++) mouse[i]^=255;
        Check(Batteries.ParseMouse(mouse).Level==84);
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
            for (int i=0;i<5;i++)
            {
                var values=Batteries.Scan();
                Console.WriteLine("Mouse / Keyboard: "+string.Join(" / ",values.Select(r=>r==null?"--":r.Level+"%")));
                Thread.Sleep(1000);
            }
        }
        if(args.Contains("ui")) TestTray();
    }

    static void TestTray()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        int original=TrayEdge();
        string file=Path.GetFullPath(Guid.NewGuid()+".test.ini");
        try
        {
            using (var tray=new Tray(file))
            {
                var strip=tray.Strip;
                Console.WriteLine("Strip "+strip.Bounds+" visible "+strip.Visible+" compact "+strip.Compact);
                Check(strip.Right==original && TrayEdge()==strip.Left);
                Check(tray.Mask==3 && strip.Visible && !strip.Compact);
                Check(tray.Menu.Items.Count==2 && tray.Menu.Items[0].Text=="Настройки" && tray.Menu.Items[1].Text=="Выход");
                var mouseUp=typeof(Indicator).GetMethod("OnMouseUp",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                foreach(int n in new[]{1,2})
                {
                    mouseUp.Invoke(strip,new object[]{new MouseEventArgs(MouseButtons.Left,n,10,10,0)});
                    Check(tray.Window==null && !tray.Menu.Visible);
                }
                tray.Apply(new[]{new Reading(84,false),new Reading(12,false)},DateTime.Now);
                Check(strip.Tip.StartsWith("Type 84") && strip.Tip.EndsWith("84%"));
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
                using(var b=new Bitmap(tray.Menu.Width,tray.Menu.Height))
                {
                    tray.Menu.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));
                    b.Save("Popup.png");
                }
                tray.Menu.Close();
                tray.Menu.Items[0].PerformClick();
                DateTime until=DateTime.Now.AddSeconds(6);
                while(tray.Busy && DateTime.Now<until) { Application.DoEvents(); Thread.Sleep(20); }
                Check(!tray.Busy && tray.Window.Visible);
                Check(tray.Window.FormBorderStyle==FormBorderStyle.None && !tray.Window.Region.IsVisible(0,0));
                for(int pass=0;pass<2;pass++)
                using(var bitmap=new Bitmap(tray.Window.Width,tray.Window.Height))
                {
                    tray.Window.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));
                    using(var masked=new Bitmap(bitmap.Width,bitmap.Height))
                    using(var g=Graphics.FromImage(masked))
                    {
                        g.Clip=tray.Window.Region;
                        g.DrawImageUnscaled(bitmap,0,0);
                        masked.Save(pass==0?"Preview.png":"Light.png");
                    }
                    tray.Window.Theme.PerformClick();
                    Check(tray.Window.Light==(pass==0));
                }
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
                tray.Window.Minimize.PerformClick();
                Application.DoEvents();
                Check(tray.Window.WindowState==FormWindowState.Minimized);
                tray.Menu.Items[0].PerformClick();
                Check(tray.Window.WindowState==FormWindowState.Normal);
                var s=tray.Window.Toggles;
                s[0].Checked=false; Check(tray.Mask==2 && !strip.Tip.Contains("MCHOSE"));
                s[1].Checked=false; Check(tray.Mask==0 && strip.Visible);
                s[0].Checked=true; Check(tray.Mask==1 && strip.Tip.Contains("MCHOSE") && !strip.Tip.Contains("Type 84"));
                tray.Window.CloseButton.PerformClick();
                Check(tray.Window.IsDisposed);
                Check(strip.Visible);
                tray.Apply(new[]{new Reading(84,false),new Reading(12,false)},DateTime.Now);
                tray.Apply(new Reading[2],DateTime.Now.AddSeconds(30));
                Check(tray.Stale[0] && tray.Last[0].Level==84 && strip.Tip.Contains("на "));
                tray.Apply(new Reading[2],DateTime.Now.AddMinutes(6));
                Check(tray.Last[0]==null && tray.Last[1]==null);
            }
            using(var tray=new Tray(file)) Check(tray.Mask==1 && !tray.Strip.Tip.Contains("Type 84"));
            Console.WriteLine("Tray right edge before/after "+original+" / "+TrayEdge());
            Check(TrayEdge()==original);
            Console.WriteLine("Tray and persistence tests passed");
        }
        finally
        {
            if(File.Exists(file)) File.Delete(file);
            string theme=Path.ChangeExtension(file,"theme");
            if(File.Exists(theme)) File.Delete(theme);
        }
    }
}

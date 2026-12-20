using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Calculate coverage in device pixels. Mirror one quadrant to make all four
// arcs identical, without a half-covered row along the straight edges.
internal static class Rounded
{
    internal static void Mask(Bitmap image,float radius)
    {
        double r=Math.Min(radius,Math.Min(image.Width,image.Height)/2.0);
        int limit=(int)Math.Ceiling(r);
        for(int y=0;y<limit;y++)
        {
            for(int x=0;x<limit;x++)
            {
                double dx=r-x,dy=r-y;
                if(dx*dx+dy*dy<=r*r) break;
                double area=0;
                if((dx-1)*(dx-1)+(dy-1)*(dy-1)<r*r || dx<1 || dy<1)
                {
                    // Integrate the exact horizontal span over 32 subpixel rows.
                    for(int i=0;i<32;i++)
                    {
                        double v=Math.Max(0,dy-(i+.5)/32);
                        double span=1-dx+Math.Sqrt(Math.Max(0,r*r-v*v));
                        area+=Math.Max(0,Math.Min(1,span));
                    }
                }
                int a=(int)Math.Round(area*255/32);
                int right=image.Width-1-x,bottom=image.Height-1-y;
                Apply(image,x,y,a);
                if(right!=x) Apply(image,right,y,a);
                if(bottom!=y)
                {
                    Apply(image,x,bottom,a);
                    if(right!=x) Apply(image,right,bottom,a);
                }
            }
        }
    }
    static void Apply(Bitmap b,int x,int y,int coverage)
    {
        if(coverage==0) { b.SetPixel(x,y,Color.FromArgb(0)); return; }
        Color c=b.GetPixel(x,y);
        b.SetPixel(x,y,Color.FromArgb((c.A*coverage+127)/255,c));
    }

    internal static void Fill(Graphics g,Color color,float x,float y,float width,float height,float radius)
    {
        float[] m;
        using(var transform=g.Transform) m=transform.Elements;
        // Rotated artwork stays in its own local coordinate system.
        if(m[1]!=0 || m[2]!=0 || m[0]<=0 || m[3]<=0 || width<5 || height<5)
        {
            using(var shape=Art.Rect(x,y,width,height,radius))
            using(var brush=new SolidBrush(color)) g.FillPath(brush,shape);
            return;
        }
        int left=(int)Math.Floor(x*m[0]+m[4]+.5),top=(int)Math.Floor(y*m[3]+m[5]+.5);
        int w=(int)Math.Floor(width*m[0]+.5),h=(int)Math.Floor(height*m[3]+.5);
        if(w<=0 || h<=0) return;
        using(var tile=new Bitmap(w,h,PixelFormat.Format32bppPArgb))
        {
            using(var paint=Graphics.FromImage(tile)) paint.Clear(color);
            float r=radius*Math.Min(m[0],m[3]);
            if(radius*2>=Math.Min(width,height)) r=Math.Min(w,h)/2f;
            Mask(tile,r);
            var state=g.Save();
            g.ResetTransform();
            g.DrawImageUnscaled(tile,left,top);
            g.Restore(state);
        }
    }
}

// A binary window region cannot describe the partial pixels at an outer
// corner. Keep WinForms input and accessibility, but composite the frame
// through the same premultiplied-alpha API as the tray indicator.
internal sealed class WindowSurface : IDisposable
{
    internal const int Layered=0x80000;
    readonly Control host;
    readonly float radius;
    Bitmap frame;
    bool pending,painting,disposed;
    internal WindowSurface(Control window,float r)
    {
        host=window;
        radius=r;
        Watch(host);
        host.VisibleChanged+=delegate { if(host.Visible) Refresh(); else Clear(); };
    }
    void Watch(Control control)
    {
        control.Invalidated+=delegate { Queue(); };
        foreach(Control child in control.Controls) Watch(child);
    }
    void Queue()
    {
        if(pending || painting || disposed || !host.Visible || !host.IsHandleCreated) return;
        pending=true;
        host.BeginInvoke((Action)delegate {
            pending=false;
            Refresh();
        });
    }
    internal Bitmap Render()
    {
        painting=true;
        try
        {
            // TextRenderer and WM_PRINT do not preserve alpha on opaque controls.
            // Normalize RGB first, then apply the outer mask exactly once.
            using(var rgb=new Bitmap(host.Width,host.Height,PixelFormat.Format32bppRgb))
            {
                host.DrawToBitmap(rgb,host.ClientRectangle);
                var result=new Bitmap(rgb.Width,rgb.Height,PixelFormat.Format32bppPArgb);
                using(var g=Graphics.FromImage(result)) g.DrawImageUnscaled(rgb,0,0);
                Rounded.Mask(result,radius);
                return result;
            }
        }
        finally { painting=false; }
    }
    internal void Refresh()
    {
        if(disposed || painting || !host.Visible || !host.IsHandleCreated || host.Width<1 || host.Height<1) return;
        var form=host as Form;
        if(form!=null && form.WindowState==FormWindowState.Minimized) return;
        Clear();
        frame=Render();
        Present();
    }
    internal byte Alpha=255;
    internal int Slide;
    internal void Present()
    {
        if(frame==null || !host.Visible || disposed) return;
        if(Slide==0) Upload(host.Handle,frame,host.Location,Alpha);
        else using(var offset=new Bitmap(frame.Width,frame.Height,PixelFormat.Format32bppPArgb))
        {
            using(var g=Graphics.FromImage(offset)) g.DrawImageUnscaled(frame,0,Slide);
            Upload(host.Handle,offset,host.Location,Alpha);
        }
    }
    void Clear()
    {
        if(frame!=null) frame.Dispose();
        frame=null;
    }
    public void Dispose() { disposed=true; Clear(); }

    internal static bool Upload(IntPtr window,Bitmap frame,Point point,byte opacity)
    {
        IntPtr dc=CreateCompatibleDC(IntPtr.Zero);
        IntPtr native=frame.GetHbitmap(Color.FromArgb(0));
        IntPtr prev=SelectObject(dc,native);
        try
        {
            var size=frame.Size;
            var origin=Point.Empty;
            var blend=new Blend {alpha=opacity, format=1};
            return UpdateLayeredWindow(window,IntPtr.Zero,ref point,ref size,dc,ref origin,0,ref blend,2);
        }
        finally
        {
            SelectObject(dc,prev);
            DeleteObject(native);
            DeleteDC(dc);
        }
    }
    [StructLayout(LayoutKind.Sequential, Pack=1)] struct Blend {public byte op,flags,alpha,format;}
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h,IntPtr d,ref Point dst,ref Size size,IntPtr source,ref Point src,int key,ref Blend blend,int flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr h,IntPtr item);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr h);
}

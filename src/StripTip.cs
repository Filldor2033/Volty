using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// A single native tracking tooltip, anchored to the whole strip. No tool
// is registered for an individual cell, so moving across it cannot rearm it.
internal sealed class StripTip : IDisposable
{
    const int AddTool=0x400+50, UpdateText=0x400+57, Track=0x400+17,
              Position=0x400+18, MaxWidth=0x400+24, BubbleSize=0x400+30;
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Tool
    {
        public int size,flags;
        public IntPtr owner,id;
        public int left,top,right,bottom;
        public IntPtr instance;
        [MarshalAs(UnmanagedType.LPWStr)] public string text;
        public IntPtr param,reserved;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr CreateWindowEx(int ex,string cls,string name,uint style,int x,int y,int w,int h,
        IntPtr parent,IntPtr menu,IntPtr module,IntPtr param);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr h,int message,IntPtr w,ref Tool tool);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr h,int message,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,int flags);
    [StructLayout(LayoutKind.Sequential)]
    struct CommonControls {public int size,classes;}
    [DllImport("comctl32.dll")] static extern bool InitCommonControlsEx(ref CommonControls controls);

    IntPtr handle;
#if UI_PREVIEW
    internal IntPtr PreviewHandle {get {return handle;}}
#endif
    Tool tool;
    Rectangle anchor;
    int entered;
    bool tracking,open;

    internal void Update(Control owner,Point cursor,int now,string text,float scale)
    {
        var bounds=owner.Bounds;
        if(!bounds.Contains(cursor)) { Hide(); return; }
        if(!tracking) { entered=now; tracking=true; }
        if(unchecked(now-entered)<420 || (open && bounds==anchor && tool.text==text)) return;
        if(handle==IntPtr.Zero)
        {
            var controls=new CommonControls {size=Marshal.SizeOf(typeof(CommonControls)),classes=4};
            InitCommonControlsEx(ref controls);
            // Topmost tool window, non-activating. Always show over an inactive owner.
            handle=CreateWindowEx(0x08000088,"tooltips_class32",null,0x800000C3,0,0,0,0,
                                  owner.Handle,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
            if(handle==IntPtr.Zero) return;
            tool=new Tool {size=Marshal.OffsetOf(typeof(Tool),"reserved").ToInt32(),owner=owner.Handle,id=(IntPtr)1,
                           flags=0x20|0x80,text=text}; // TTF_TRACK | TTF_ABSOLUTE
            if(SendMessage(handle,AddTool,IntPtr.Zero,ref tool)==IntPtr.Zero)
            {
                Dispose();
                return;
            }
        }
        if(tool.text!=text)
        {
            tool.text=text;
            SendMessage(handle,UpdateText,IntPtr.Zero,ref tool);
        }
        anchor=bounds;
        var screen=Screen.FromRectangle(bounds).Bounds;
        int gap=(int)Math.Ceiling(5*scale);
        int limit=Math.Min((int)(450*scale),screen.Width-4*gap);
        SendMessage(handle,MaxWidth,IntPtr.Zero,(IntPtr)limit);
        int size=SendMessage(handle,BubbleSize,IntPtr.Zero,ref tool).ToInt32();
        int width=size&0xffff, height=(size>>16)&0xffff;
        if(width==0 || height==0) {width=limit; height=(int)(80*scale);}
        int x=Math.Max(screen.Left+gap,Math.Min(bounds.Left+(bounds.Width-width)/2,screen.Right-width-gap));
        int y=bounds.Top-screen.Top<screen.Height/2 ? bounds.Bottom+gap : bounds.Top-height-gap;
        SendMessage(handle,Position,IntPtr.Zero,(IntPtr)((x&0xffff)|(y<<16)));
        if(!open) SendMessage(handle,Track,(IntPtr)1,ref tool);
        SetWindowPos(handle,(IntPtr)(-1),x,y,0,0,0x11);
        open=true;
    }
    internal void Hide()
    {
        tracking=false;
        if(open) SendMessage(handle,Track,IntPtr.Zero,ref tool);
        open=false;
    }
    public void Dispose()
    {
        Hide();
        if(handle!=IntPtr.Zero) DestroyWindow(handle);
        handle=IntPtr.Zero;
    }
}

using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Full-screen Start can put the taskbar above the desktop strip. Give only
// Volty's contiguous, visible pins one mouse target on that surface too.
// The strip still draws all pixels. Explorer keeps its original buttons.
internal sealed class TrayHover : NativeWindow
{
    const int Child=0x40000000, Transparent=0x20, NoActivate=0x8000000, NoParentNotify=4;
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h,ref Point point);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int ht,int flags);
    [DllImport("user32.dll")] static extern bool ValidateRect(IntPtr h,IntPtr rect);
    [DllImport("user32.dll")] static extern IntPtr GetWindowDpiAwarenessContext(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rectangle rect);
    [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);

    internal void Clear()
    {
        if(Handle!=IntPtr.Zero) DestroyHandle();
    }
    internal bool Fits(IntPtr tray,Rectangle area)
    {
        Rectangle r;
        return Handle!=IntPtr.Zero && GetParent(Handle)==tray && GetWindowRect(Handle,out r) &&
            Rectangle.FromLTRB(r.X,r.Y,r.Width,r.Height)==area;
    }
    internal void Attach(IntPtr tray,Rectangle area)
    {
        if(Fits(tray,area)) return;
        Clear();
        if(tray==IntPtr.Zero || area.IsEmpty) return;
        IntPtr previous=IntPtr.Zero;
        try
        {
            previous=SetThreadDpiAwarenessContext(GetWindowDpiAwarenessContext(tray));
            if(previous==IntPtr.Zero) return;
            Point p=area.Location;
            if(!ScreenToClient(tray,ref p)) return;
            CreateHandle(new CreateParams {
                Parent=tray,Style=Child,ExStyle=Transparent|NoActivate|NoParentNotify,
                X=p.X,Y=p.Y,Width=area.Width,Height=area.Height
            });
            if(!SetWindowPos(Handle,IntPtr.Zero,p.X,p.Y,area.Width,area.Height,0x50)) Clear();
        }
        catch(EntryPointNotFoundException) { Clear(); }
        catch(System.ComponentModel.Win32Exception) { Clear(); }
        finally { if(previous!=IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
        if(!Fits(tray,area)) Clear();
    }
    protected override void WndProc(ref Message m)
    {
        switch(m.Msg)
        {
            case 0x0F: ValidateRect(Handle,IntPtr.Zero); return; // WM_PAINT
            case 0x14: m.Result=(IntPtr)1; return; // WM_ERASEBKGND
            case 0x21: m.Result=(IntPtr)4; return; // MA_NOACTIVATEANDEAT
            case 0x84: m.Result=(IntPtr)1; return; // HTCLIENT
            // Start owns this layer. Don't activate the game, show menus
            // or forward movement to the toolbar's individual buttons.
            case 0x200: case 0x201: case 0x202: case 0x203: case 0x204:
            case 0x205: case 0x206: case 0x207: case 0x208: case 0x209:
            case 0x7B: return;
        }
        base.WndProc(ref m);
    }
}

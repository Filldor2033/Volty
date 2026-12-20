using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Explorer can receive hover before the overlay after Start opens.
// Each backing icon therefore has the same useful tooltip as the overlay.
internal sealed class TrayCell : IDisposable
{
    internal const int Callback=0x8000+73;
    const int Add=0, Modify=1, Remove=2;
    const uint MessageIconAndTip=1|2|4;
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Data
    {
        public int size;
        public IntPtr window;
        public uint id, flags, message;
        public IntPtr icon;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string tip;
        public uint state, stateMask;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string info;
        public uint version;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] public string title;
        public uint infoFlags;
        public Guid guid;
        public IntPtr balloon;
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern bool Shell_NotifyIcon(int action,[In] ref Data data);

    [StructLayout(LayoutKind.Sequential)]
    struct Identifier
    {
        public int size;
        public IntPtr window;
        public uint id;
        public Guid guid;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds {public int left,top,right,bottom;}
    [DllImport("shell32.dll")]
    static extern int Shell_NotifyIconGetRect(ref Identifier identifier,out Bounds bounds);

    const uint UseGuid=0x20;
    Data data;
    Identifier identifier;
    bool registered,disposed;
    internal TrayCell(Control owner,int index,Icon icon,string label)
    {
        data=new Data { size=Marshal.SizeOf(typeof(Data)),window=owner.Handle,
            id=(uint)(1+index),flags=MessageIconAndTip|UseGuid,message=Callback,icon=icon.Handle,tip=label,
            guid=new Guid("ac45923b-7ec3-428d-b7fd-c094fbdc1fa"+index) };
#if UI_PREVIEW && !PIN_TEST
        // Tests run under another executable and must not claim Volty's pins.
        data.flags=MessageIconAndTip;
        data.guid=Guid.Empty;
#endif
        identifier=new Identifier {size=Marshal.SizeOf(typeof(Identifier)),window=data.window,id=data.id,guid=data.guid};
        // Full-screen Start can keep Explorer above normal topmost windows.
        // Leave the native toolbar tooltip enabled for that case, and request
        // mouse notifications so the same context menu works on either layer.
        registered=Shell_NotifyIcon(Add,ref data);
    }
    internal Rectangle Location()
    {
        Bounds b;
        if(disposed || Shell_NotifyIconGetRect(ref identifier,out b)!=0 ||
            b.right<=b.left || b.bottom<=b.top) return Rectangle.Empty;
        return Rectangle.FromLTRB(b.left,b.top,b.right,b.bottom);
    }
    internal void SetTip(string tip)
    {
        if(registered && data.tip==tip) return;
        data.tip=tip;
        Send();
    }
    internal void Update(Icon icon,bool force)
    {
        if(!force && registered && data.icon==icon.Handle) return;
        data.icon=icon.Handle;
        Send();
    }
    void Send()
    {
        if(disposed) return;
        registered=Shell_NotifyIcon(Modify,ref data) || (!disposed && Shell_NotifyIcon(Add,ref data));
    }
    public void Dispose()
    {
        if(disposed) return;
        disposed=true;
        Shell_NotifyIcon(Remove,ref data);
    }
}

using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// A cell is identified by our window and a stable ID. The overlay handles
// input for the whole strip, so individual cells have no mouse callbacks.
internal sealed class TrayCell : IDisposable
{
    const int Add=0, Modify=1, Remove=2;
    const uint IconAndTip=2|4;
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

    const uint UseGuid=0x20;
    Data data;
    internal TrayCell(Control owner,int index,Icon icon,string label)
    {
        data=new Data { size=Marshal.SizeOf(typeof(Data)),window=owner.Handle,
            id=(uint)(1+index),flags=IconAndTip|UseGuid,icon=icon.Handle,tip=label,
            guid=new Guid("ac45923b-7ec3-428d-b7fd-c094fbdc1fa"+index) };
#if UI_PREVIEW && !PIN_TEST
        // Tests run under another executable and must not claim Volty's pins.
        data.flags=IconAndTip;
        data.guid=Guid.Empty;
#endif
        Shell_NotifyIcon(Add,ref data);
    }
    internal void Update(Icon icon,bool force)
    {
        if(!force && data.icon==icon.Handle) return;
        data.icon=icon.Handle;
        if(!Shell_NotifyIcon(Modify,ref data)) Shell_NotifyIcon(Add,ref data);
    }
    public void Dispose() { Shell_NotifyIcon(Remove,ref data); }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

internal sealed class Hid
{
    internal string Path, Name;
    internal ushort Page, Usage, Input, Output, Feature;

    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    static extern int CM_Get_Device_Interface_List_SizeW(out int length, ref Guid guid, string id, int flags);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    static extern int CM_Get_Device_Interface_ListW(ref Guid guid, string id, [Out] char[] list, int length, int flags);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern SafeFileHandle CreateFile(string path, uint access, int share, IntPtr security, int mode, int flags, IntPtr template);
    [DllImport("hid.dll", CharSet=CharSet.Unicode)]
    static extern bool HidD_GetProductString(SafeFileHandle h, StringBuilder value, int bytes);
    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr ptr);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr ptr);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr ptr, [Out] ushort[] caps);
    [DllImport("hid.dll",SetLastError=true)] internal static extern bool HidD_SetFeature(SafeFileHandle h, byte[] data, int length);
    [DllImport("hid.dll",SetLastError=true)] internal static extern bool HidD_GetFeature(SafeFileHandle h, [In,Out] byte[] data, int length);

    internal SafeFileHandle Open(bool async)
    {
        return CreateFile(Path,0xc0000000,3,IntPtr.Zero,3,async ? 0x40000000 : 0,IntPtr.Zero);
    }

    internal static IEnumerable<Hid> Devices()
    {
        Guid guid;
        HidD_GetHidGuid(out guid);
        int size;
        if (CM_Get_Device_Interface_List_SizeW(out size, ref guid, null, 0) != 0) throw new IOException("HID list size");
        var list = new char[size];
        if (CM_Get_Device_Interface_ListW(ref guid, null, list, size, 0) != 0) throw new IOException("HID list");
        foreach (var path in new string(list).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries))
        {
            string key = path.ToLowerInvariant();
            if (!(key.Contains("vid_0c45&pid_fefe") || key.Contains("vid_0c45&pid_80d6")
                || key.Contains("vid_5253&pid_1020")
                || key.Contains("vid_3837&pid_4150") || key.Contains("vid_3837&pid_1001"))) continue;
            var caps = new ushort[32];
            var name = new StringBuilder(126);
            using (var h = CreateFile(path,0,3,IntPtr.Zero,3,0,IntPtr.Zero))
            {
                IntPtr ptr;
                if (h.IsInvalid || !HidD_GetPreparsedData(h,out ptr)) continue;
                try { if (HidP_GetCaps(ptr,caps) != 0x110000) continue; }
                finally { HidD_FreePreparsedData(ptr); }
                if (caps[1] < 0xff00) continue;
                HidD_GetProductString(h,name,252);
            }
            yield return new Hid {Path=path,Name=name.ToString().Trim(),Usage=caps[0],Page=caps[1],
                                  Input=caps[2],Output=caps[3],Feature=caps[4]};
        }
    }
}

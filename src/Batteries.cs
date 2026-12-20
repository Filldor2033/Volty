using System;
using System.IO;
using System.Threading;
using System.Linq;

internal sealed class Reading
{
    internal readonly int? Level;
    internal readonly bool Wired;
    internal string Percent { get {return Level.HasValue?Level.Value+"%":"—";} }
    internal readonly bool? ChargeState;
    internal bool Charging { get {return ChargeState==true;} }
    internal readonly string Name;
    internal readonly DateTime At = DateTime.Now;
    internal Reading(int? level, bool? charging, string name=null, bool wired=false)
    {
        Level=level;
        ChargeState=charging;
        Name=name;
        Wired=wired;
    }
}

internal static class Batteries
{
    internal const string MouseName="MCHOSE K7 Ultra", KeyboardName="Type 84 Magnetic Pro BL";
    internal static bool WiredMouse(Hid d)
    {
        return d.Page==0xff01 && d.Usage==1 && d.Feature==65 &&
            string.Equals(d.Name,MouseName,StringComparison.OrdinalIgnoreCase) &&
            d.Path.IndexOf("vid_3837&pid_4150&mi_02",StringComparison.OrdinalIgnoreCase)>=0;
    }

    internal static bool WiredKeyboard(Hid d)
    {
        return d.Page==0xff68 && d.Usage==0x61 && d.Input==65 && d.Output==65 &&
            string.Equals(d.Name,KeyboardName,StringComparison.OrdinalIgnoreCase) &&
            d.Path.IndexOf("vid_0c45&pid_80d6&mi_02",StringComparison.OrdinalIgnoreCase)>=0;
    }

    // Match the model as well as the shared receiver ID and vendor collection.
    internal static Reading[] Scan()
    {
        var result = new Reading[2];
        Hid[] devices;
        try { devices = Hid.Devices().ToArray(); }
        catch (IOException) { devices=new Hid[0]; }
        // The unplugged radio link may still have a cached report. Prefer USB.
        foreach (var d in devices.OrderByDescending(x=>WiredKeyboard(x) || WiredMouse(x)))
        {
            try
            {
                if (d.Page == 0xff01 && d.Usage == 1 && d.Feature >= 21 &&
                    d.Name.Equals(MouseName,StringComparison.OrdinalIgnoreCase) &&
                    (WiredMouse(d) || d.Path.IndexOf("vid_5253&pid_1020",StringComparison.OrdinalIgnoreCase)>=0 ||
                     d.Path.IndexOf("vid_3837&pid_1001",StringComparison.OrdinalIgnoreCase)>=0))
                    result[0] = result[0] ?? Mouse(d);
                if (WiredKeyboard(d)) result[1]=result[1] ?? Keyboard(d);
                else if (d.Page == 0xff60 && d.Usage == 0x61 && d.Input == 33 && d.Output == 33 &&
                    d.Name.Equals(KeyboardName+" 2.4G",StringComparison.OrdinalIgnoreCase) &&
                    d.Path.IndexOf("vid_0c45&pid_fefe&mi_03",StringComparison.OrdinalIgnoreCase)>=0)
                    result[1] = result[1] ?? Keyboard(d);
            }
            catch (IOException) {}
            catch (UnauthorizedAccessException) {}
            catch (OperationCanceledException) {}
            catch (ArgumentException) {}
        }
        if(result[0]==null || result[1]==null) WindowsBattery.Fill(result);
        return result;
    }

    // MCHOSE 0x11 short report, 0x06 reads battery and link status.
    static Reading Mouse(Hid d)
    {
        using (var h = d.Open(false))
        {
            if (h.IsInvalid) return null;
            var query = Enumerable.Repeat((byte)0xff,21).ToArray();
            query[0] = 0x11;
            query[1] ^= 0x06;
            for (int i=0; i<7; i++)
            {
                if (i>0) Thread.Sleep(30*i);
                if (!Hid.HidD_SetFeature(h,query,21)) continue;
                Thread.Sleep(16);
                var reply = new byte[21];
                reply[0]=0x11;
                if (!Hid.HidD_GetFeature(h,reply,21)) continue;
                var r = ParseMouse(reply,WiredMouse(d));
                if (r != null) return r;
            }
        }
        return null;
    }

    internal static Reading ParseMouse(byte[] raw,bool wired=false)
    {
        if (raw.Length!=21 || raw[0]!=0x11 || raw[1]!=0xf9) return null;
        byte[] b = (byte[])raw.Clone();
        for (int i=1;i<b.Length;i++) b[i] ^= 0xff;
        // The link bit describes the radio only. On the cable it is clear.
        if (BitConverter.ToUInt16(b,2)!=0x3837 || BitConverter.ToUInt16(b,4)!=0x4150 ||
            (!wired && (b[10]&8)==0) || b[11]>100) return null;
        return new Reading(b[11],b[12]==1,MouseName,wired);
    }

    // Sonix GET_DEVICE_INFO uses the same first 20 bytes on both transports.
    static Reading Keyboard(Hid d)
    {
        using (var h=d.Open(true))
        {
            if (h.IsInvalid) return null;
            using (var io=new FileStream(h,FileAccess.ReadWrite,1,true))
            using (var timeout=new CancellationTokenSource(900))
            {
                var query=new byte[d.Output];
                query[1]=0xaa;
                query[2]=0x10;
                query[3]=0x14;
                query[6]=1;
                io.WriteAsync(query,0,query.Length,timeout.Token).GetAwaiter().GetResult();
                var reply=new byte[d.Input];
                while (!timeout.IsCancellationRequested)
                {
                    if (io.ReadAsync(reply,0,reply.Length,timeout.Token).GetAwaiter().GetResult()!=reply.Length) break;
                    var r=ParseKeyboard(reply);
                    if (r!=null) return r;
                }
            }
        }
        return null;
    }

    internal static Reading ParseKeyboard(byte[] b)
    {
        bool wired=b.Length==65;
        if ((!wired && b.Length!=33) || b[0]!=0 || b[1]!=0x55 || b[2]!=0x10 || b[3]!=20 ||
            BitConverter.ToUInt16(b,13)!=0x0c45 || BitConverter.ToUInt16(b,15)!=0x80d6) return null;
        // This firmware returns 0 in USB mode even at 43% over radio.
        // Keep the independent charge flag without inventing a percentage.
        int? level=b[26];
        if(wired && (b[26]==0 || b[26]==255)) level=null;
        else if(b[26]>100) return null;
        return new Reading(level,b[27]==1,KeyboardName,wired);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

// Read Windows properties only. A Bluetooth battery service, the HID interface
// and the friendly name can belong to three nodes of one physical device.
internal static class WindowsBattery
{
    internal sealed class Node
    {
        internal Guid Id;
        internal string Name, Categories, Primary;
        internal int Kinds;
        internal int? Level, Charge;
        internal bool Container;
        internal bool? Online;
    }

    const int Mouse=1, Keyboard=2;
    static int Kind(string tag)
    {
        if(string.Equals(tag,"Input.Mouse",StringComparison.OrdinalIgnoreCase)) return Mouse;
        if(string.Equals(tag,"Input.Keyboard",StringComparison.OrdinalIgnoreCase)) return Keyboard;
        return 0;
    }
    static readonly Guid Computer=new Guid("00000000-0000-0000-ffff-ffffffffffff");
    static readonly Guid MouseClass=new Guid("4d36e96f-e325-11ce-bfc1-08002be10318");
    static readonly Guid KeyClass=new Guid("4d36e96b-e325-11ce-bfc1-08002be10318");

    internal static void Fill(Reading[] result)
    {
        try { Merge(result,Enumerate()); }
        catch(EntryPointNotFoundException) {} // Pre-1809 Windows without DevGetObjects.
        catch(DllNotFoundException) {}
    }

    internal static void Merge(Reading[] result,IEnumerable<Node> nodes)
    {
        // Stable order when several mice are connected. Never combine unrelated
        // devices through the null or built-in "computer" container.
        foreach(var group in nodes.Where(n=>n.Id!=Guid.Empty && n.Id!=Computer)
                                  .GroupBy(n=>n.Id).OrderBy(g=>g.Key))
        {
            if(group.Any(n=>n.Container && n.Online==false)) continue;
            var parts=group.Where(n=>n.Online!=false).ToArray();
            if(!parts.Any(n=>n.Online==true)) continue;
            var levels=parts.Where(n=>n.Level>=0 && n.Level<=100)
                            .Select(n=>n.Level.Value).Distinct().ToArray();
            if(levels.Length!=1) continue;
            int kinds=0;
            foreach(var part in parts) kinds|=Kind(part.Primary);
            if(kinds==0)
            {
                var tags=parts.SelectMany(n=>(n.Categories??"").Split('\0')).ToArray();
                if(tags.Any(t=>t.StartsWith("Audio",StringComparison.OrdinalIgnoreCase) ||
                    t.StartsWith("Input.Gaming",StringComparison.OrdinalIgnoreCase))) continue;
                foreach(string tag in tags) kinds|=Kind(tag);
            }
            if(kinds==0) foreach(var n in parts) kinds|=n.Kinds;
            // Composite receivers with two input types and one level are ambiguous.
            if(kinds!=Mouse && kinds!=Keyboard) continue;
            int index=kinds==Mouse?0:1;
            if(result[index]!=null) continue;
            var states=parts.Where(n=>n.Charge==0 || n.Charge==1)
                            .Select(n=>n.Charge.Value).Distinct().ToArray();
            bool? charging=states.Length==1?(bool?)(states[0]==1):null;
            var name=parts.OrderByDescending(n=>n.Container).ThenByDescending(n=>n.Level.HasValue)
                          .Select(n=>n.Name).FirstOrDefault(s=>!string.IsNullOrWhiteSpace(s));
            if(name!=null) name=new string(name.Where(c=>!char.IsControl(c)).Take(100).ToArray()).Trim();
            result[index]=new Reading(levels[0],charging,name);
        }
    }

    // DEVPROPCOMPKEY, DEVPROPERTY and DEV_OBJECT (devpropdef.h, devquerydef.h).
    [StructLayout(LayoutKind.Sequential)]
    struct Key
    {
        public Guid Format;
        public uint Pid,Store;
        public IntPtr Locale;
        internal Key(string format,uint id) : this() {Format=new Guid(format); Pid=id;}
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Property
    {
        public Key Key;
        public uint Type;
        public int Size;
        public IntPtr Data;
        internal int? Number()
        {
            return Type==3 && Size==1 ? (int?)Marshal.ReadByte(Data) : null;
        }
        internal string Text()
        {
            if((Type!=0x12 && Type!=0x2012) || Size<2 || Size>8192) return null;
            return Marshal.PtrToStringUni(Data,Size/2).TrimEnd('\0');
        }
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Device
    {
        public uint Type;
        public IntPtr Id;
        public int Count;
        public IntPtr Properties;
    }
    [DllImport("cfgmgr32.dll")]
    static extern int DevGetObjects(uint type,uint flags,int keyCount,[In] Key[] keys,
        int filterCount,IntPtr filters,out int count,out IntPtr items);
    [DllImport("cfgmgr32.dll")]
    static extern void DevFreeObjects(int count,IntPtr items);

    const string Power="49cd1f76-5626-4b17-a4e8-18b4aa1a2213";
    const string DeviceInfo="a45c254e-df1c-4efd-8020-67d146a850e0";
    const string ContainerInfo="78c34fc8-104a-4aca-9ea4-524d52996e57";
    static readonly Key Life=new Key(Power,10), State=new Key(Power,11),
        BluetoothLevel=new Key("104ea319-6ee2-4701-bd47-8ddbf425bbe5",2),
        ContainerId=new Key("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c",2),
        ClassId=new Key(DeviceInfo,10), Friendly=new Key(DeviceInfo,14),
        Present=new Key("540b947e-8b40-45bc-a8a2-6a0b894cbda2",5),
        Primary=new Key(ContainerInfo,97),
        Connected=new Key(ContainerInfo,55), Categories=new Key(ContainerInfo,90),
        DisplayName=new Key("656a3bb3-ecc0-43fd-8477-4ae0404a96cd",12288);

    internal static List<Node> Enumerate()
    {
        var nodes=new List<Node>();
        Query(nodes,2,new[]{DisplayName,Connected,Primary,Categories,Life,State,BluetoothLevel});
        Query(nodes,3,new[]{ContainerId,Present,ClassId,Friendly,Life,State,BluetoothLevel});
        return nodes;
    }

    static void Query(List<Node> nodes,uint type,Key[] keys)
    {
        int count;
        IntPtr items;
        if(DevGetObjects(type,0,keys.Length,keys,0,IntPtr.Zero,out count,out items)<0) return;
        try
        {
            int stride=Marshal.SizeOf(typeof(Device)), step=Marshal.SizeOf(typeof(Property));
            for(int i=0;i<count;i++)
            {
                var obj=(Device)Marshal.PtrToStructure(IntPtr.Add(items,i*stride),typeof(Device));
                var n=new Node {Container=type==2};
                if(n.Container) Guid.TryParse(Marshal.PtrToStringUni(obj.Id),out n.Id);
                for(int j=0;j<obj.Count;j++)
                {
                    var p=(Property)Marshal.PtrToStructure(IntPtr.Add(obj.Properties,j*step),typeof(Property));
                    if(p.Data==IntPtr.Zero || p.Size<=0) continue;
                    var key=p.Key;
                    if(key.Equals(Present) || key.Equals(Connected))
                    {
                        if(p.Type==0x11 && p.Size==1) n.Online=Marshal.ReadByte(p.Data)!=0;
                    }
                    else if(key.Equals(ContainerId) && p.Type==13 && p.Size==16)
                        n.Id=(Guid)Marshal.PtrToStructure(p.Data,typeof(Guid));
                    else if(key.Equals(ClassId) && p.Type==13 && p.Size==16)
                    {
                        var id=(Guid)Marshal.PtrToStructure(p.Data,typeof(Guid));
                        n.Kinds=id==MouseClass?Mouse:id==KeyClass?Keyboard:0;
                    }
                    else if(key.Equals(Friendly) || key.Equals(DisplayName)) n.Name=p.Text();
                    else if(key.Equals(Categories)) n.Categories=p.Text();
                    else if(key.Equals(Primary)) n.Primary=p.Text();
                    else if(key.Equals(State)) n.Charge=p.Number();
                    else if(key.Equals(Life) || key.Equals(BluetoothLevel))
                    {
                        var level=p.Number();
                        if(level<=100) n.Level=level;
                    }
                }
                if(n.Id!=Guid.Empty && (n.Container || n.Kinds!=0 || n.Level.HasValue ||
                    n.Charge.HasValue || n.Name!=null)) nodes.Add(n);
            }
        }
        finally {DevFreeObjects(count,items);}
    }
}

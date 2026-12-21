using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Accessibility;

// Reserve adjacent cells for one transparent hit target. Only our own icons
// are ever passed as the source index to TB_MOVEBUTTON.
internal sealed class TraySlots : IDisposable
{
    const int TB_BUTTONCOUNT=0x418, TB_MOVEBUTTON=0x452;
    const int TB_GETTOOLTIPS=0x423, TB_GETHOTITEM=0x447, TTM_POPUP=0x422;
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
    [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr w,uint id,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IAccessible acc);
    [DllImport("user32.dll")] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr w,int msg,IntPtr wp,IntPtr lp,int flags,int time,out IntPtr result);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    readonly List<TrayCell> slots=new List<TrayCell>();
    string tip=Tray.AppName;
    readonly Icon empty;
    readonly Control owner;
    readonly Icon mark;
    IntPtr lastToolbar;
    internal bool Overflow {get; private set;}
    DateTime refresh;
    Rectangle last;
    int previousCount;
    int lastAnchor=-1;
    internal bool BeforeMic {get; private set;}
    internal bool ContainsId(long id) { return id>0 && id<=slots.Count; }
    internal int CellWidth {get {return slots.Count==0 ? 0 : last.Width/slots.Count;}}
    Rectangle[] byId=new Rectangle[0];
    int[] buttonById=new int[0];
    IntPtr nativeTip;
    readonly TipTransition transition=new TipTransition();
    internal bool IsTip(IntPtr h) {return h!=IntPtr.Zero && h==nativeTip;}
    internal void EndHover() {transition.Reset();}

    // Keep a single dwell timer across all of our cells. Never change
    // Explorer's tooltip delays or change anything on a neighbouring icon.
    internal void TrackTip(Point point,int now,int notifiedId=0)
    {
        if(nativeTip==IntPtr.Zero || Overflow || !last.Contains(point) || WindowFromPoint(point)!=lastToolbar)
        {
            EndHover();
            return;
        }
        int i=0;
        while(i<byId.Length && !byId[i].Contains(point)) i++;
        if(i>=byId.Length || i>=buttonById.Length || i>=slots.Count) {EndHover();return;}
        bool fromPin=notifiedId==i+1;
        if(!transition.Resume(i,now,IsWindowVisible(nativeTip))) return;
        // Confirm both the real pin and the current hot button. A taskbar
        // layout change, pointer exit or stale notification cancels the request.
        IntPtr hot,unused;
        if(buttonById[i]<0 || (!fromPin && slots[i].Location()!=byId[i])) return;
        if(!fromPin && (SendMessageTimeout(lastToolbar,TB_GETHOTITEM,IntPtr.Zero,IntPtr.Zero,2,10,out hot)==IntPtr.Zero ||
                         hot.ToInt64()!=buttonById[i])) return;
        Point current=Cursor.Position;
        if(!byId[i].Contains(current) || WindowFromPoint(current)!=lastToolbar ||
           IsWindowVisible(nativeTip)) return;
        transition.Requested(i,now);
        SendMessageTimeout(nativeTip,TTM_POPUP,IntPtr.Zero,IntPtr.Zero,2,12,out unused);
    }
    internal int CellOffset(int id)
    {
        return id>0 && id<=byId.Length && last.Contains(byId[id-1]) ? byId[id-1].Left-last.Left : -1;
    }

    internal TraySlots(Control control,Icon logo)
    {
        owner=control;
        mark=logo;
        using(var b=new Bitmap(16,16))
        {
            var h=b.GetHicon();
            try {using(var icon=Icon.FromHandle(h)) empty=(Icon)icon.Clone();}
            finally {DestroyIcon(h);}
        }
    }

    static int Message(IntPtr h,int id,int from=0,int to=0)
    {
        IntPtr r;
        return SendMessageTimeout(h,id,(IntPtr)from,(IntPtr)to,2,200,out r)==IntPtr.Zero ? -1:r.ToInt32();
    }
    internal void SetTip(string value)
    {
        if(tip==value) return;
        tip=value;
        foreach(var slot in slots.ToArray()) slot.SetTip(value);
    }

    // Identify our pins by their shell rectangles, independent of the live
    // tooltip, device names, language, or the user's icon ordering.
    bool Owns(Rectangle bounds)
    {
        if(bounds.IsEmpty) return false;
        foreach(var slot in slots) if(slot.Location()==bounds) return true;
        return false;
    }
    void Resize(int n)
    {
        while(slots.Count>n)
        {
            // Removing a shell icon can pump messages. Detach it first.
            var old=slots[slots.Count-1];
            slots.RemoveAt(slots.Count-1);
            old.Dispose();
        }
        while(slots.Count<n)
        {
            slots.Add(new TrayCell(owner,slots.Count,empty,tip));
        }
    }
    internal void Clear()
    {
        Resize(0);
        byId=new Rectangle[0];
        buttonById=new int[0];
        nativeTip=IntPtr.Zero;
        EndHover();
        last=Rectangle.Empty;
        refresh=DateTime.MinValue;
        BeforeMic=false;
        Overflow=false;
        lastToolbar=IntPtr.Zero;
        lastAnchor=-1;
    }
    internal bool Locate(IntPtr tray,int width,int scaleUnit,bool force,out Rectangle result)
    {
        result=Rectangle.Empty;
        var pager=FindWindowEx(tray,IntPtr.Zero,"SysPager",null);
        if(pager==IntPtr.Zero) return false;
        var toolbar=FindWindowEx(pager,IntPtr.Zero,"ToolbarWindow32",null);
        if(toolbar==IntPtr.Zero) return false;
        if(lastToolbar!=toolbar)
        {
            foreach(var slot in slots) slot.Update(empty,true);
            lastToolbar=toolbar;
            EndHover();
            nativeTip=IntPtr.Zero;
        }
        if(nativeTip==IntPtr.Zero || force)
            SendMessageTimeout(toolbar,TB_GETTOOLTIPS,IntPtr.Zero,IntPtr.Zero,2,30,out nativeTip);
        int count=Message(toolbar,TB_BUTTONCOUNT);
        if(count<=0 || count>512) return false;

        IAccessible acc=null;
        try
        {
            var id=typeof(IAccessible).GUID;
            if(AccessibleObjectFromWindow(toolbar,0xfffffffc,ref id,out acc)!=0 || acc==null) return false;
            // Even when the icon count is unchanged, Explorer can move a button
            // as microphone use starts/stops. Recheck both edges of the gap.
            if(!force && BeforeMic && count==previousCount && lastAnchor>0 &&
               DateTime.UtcNow<refresh && !last.IsEmpty)
            {
                int x,y,w,h;
                acc.accLocation(out x,out y,out w,out h,lastAnchor+1);
                string name=acc.get_accName(lastAnchor+1)??"";
                if(MicPriority(name)>0 && x==last.Right && y==last.Top &&
                   Owns(new Rectangle(x-w,y,w,h)))
                {
                    result=last;
                    return true;
                }
            }
            for(int attempt=0;attempt<14;attempt++)
            {
                int n=acc.accChildCount;
                if(n!=Message(toolbar,TB_BUTTONCOUNT) || n<=0 || n>512) return false;
                int mic=-1,net=-1,mine=0,priority=0;
                var rects=new Rectangle[n];
                var own=new bool[n];
                var visible=new List<int>();
                var locations=slots.ConvertAll(slot=>slot.Location()).ToArray();
                var cells=new HashSet<Rectangle>(locations);
                for(int i=0;i<n;i++)
                {
                    int x,y,w,h;
                    acc.accLocation(out x,out y,out w,out h,i+1);
                    if(w<=0 || h<=0) continue;
                    rects[i]=new Rectangle(x,y,w,h);
                    visible.Add(i);
                    if(cells.Contains(rects[i])) {own[i]=true;mine++;continue;}
                    string name=acc.get_accName(i+1)??"";
                    string label=name.ToLowerInvariant();
                    int score=MicPriority(label);
                    if(score>priority) {mic=i; priority=score;}
                    else if(label.Contains("интернет") || label.Contains("internet access") || label.Contains("сеть")) net=i;
                }
                visible.Sort((i,j)=>rects[i].Left.CompareTo(rects[j].Left));
                int anchor=mic>=0 ? mic:net;
                if(anchor<0) return false;
                int cell=rects[anchor].Width;
                int need=(int)Math.Ceiling((width-2*scaleUnit)/(double)cell);
                if(need<1 || need>10) return false;
                if(need!=slots.Count) {Resize(need);continue;}
                if(mine!=need)
                {
                    foreach(var slot in slots) slot.Update(mark,false);
                    Overflow=true;
                    BeforeMic=false;
                    last=Rectangle.Empty;
                    return false;
                }
                // End the entire strip immediately before the mic, or network if hidden.
                int end=visible.IndexOf(anchor);
                int start=end;
                while(start>0 && own[visible[start-1]]) start--;
                if(end-start==need)
                {
                    Rectangle line=Rectangle.Empty;
                    int x=rects[anchor].Left-need*cell;
                    for(int j=start;j<end;j++)
                    {
                        var r=rects[visible[j]];
                        if(r.Left!=x || r.Top!=rects[anchor].Top || r.Width!=cell) return false;
                        line=j==start?r:Rectangle.Union(line,r);
                        x=r.Right;
                    }
                    lastAnchor=mic;
                    foreach(var slot in slots) slot.Update(empty,false);
                    Overflow=false;
                    BeforeMic=mic>=0;
                    if(last!=line) EndHover();
                    result=last=line;
                    byId=locations;
                    buttonById=Array.ConvertAll(locations,r=>Array.IndexOf(rects,r));
                    previousCount=n;
                    refresh=DateTime.UtcNow.AddSeconds(2);
                    return true;
                }
                int from=-1;
                for(int j=0;j<visible.Count;j++)
                    if(own[visible[j]] && (j<start || j>end)) {from=visible[j]; break;}
                if(from<0 || Message(toolbar,TB_BUTTONCOUNT)!=n) return false;
                int left,top,cw,ch;
                acc.accLocation(out left,out top,out cw,out ch,from+1);
                if(!Owns(new Rectangle(left,top,cw,ch))) return false;
                // Moving from the left reduces the anchor's index by one.
                if(Message(toolbar,TB_MOVEBUTTON,from,from<anchor?anchor-1:anchor)!=1) return false;
            }
        }
        catch(COMException) {}
        catch(ArgumentException) {}
        catch(InvalidCastException) {}
        finally { if(acc!=null && Marshal.IsComObject(acc)) Marshal.ReleaseComObject(acc); }
        return false;
    }
    internal static int MicPriority(string name)
    {
        string text=name.ToLowerInvariant();
        if(!text.Contains("микрофон") && !text.Contains("microphone")) return 0;
        return text.Contains("использ") || text.Contains("in use") || text.Contains("using") ? 2 : 1;
    }
    public void Dispose() { Clear(); empty.Dispose(); }
}

internal sealed class TipTransition
{
    int observed=-1,shown=-1,entered,changedAt,requestedAt,requests;
    internal void Reset() { observed=shown=-1; requests=0; }
    internal void Requested(int cell,int now)
    {
        if(observed==cell) { requests++; requestedAt=now; }
    }

    internal bool Resume(int cell,int now,bool visible)
    {
        if(observed<0) entered=now;
        if(cell!=observed)
        {
            observed=cell;
            changedAt=now;
            requests=0;
        }
        if(visible)
        {
            // A move notification can precede the hide event for the old cell.
            if(shown<0 || requests>0 || unchecked(now-changedAt)>=40) shown=cell;
            return false;
        }
        if(shown<0 && unchecked(now-entered)<StripTip.Delay) return false;
        if(shown==cell && unchecked(now-changedAt)>40) return false;
        // A fast crossing can race the toolbar changing its active tool.
        // Retry once if the first request did not produce a visible popup.
        return requests==0 || (requests==1 && unchecked(now-requestedAt)>=32);
    }
}

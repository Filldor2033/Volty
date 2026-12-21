using System;
using System.Drawing;
using System.Windows.Forms;

// A single non-activating popup. It belongs to the whole strip, so crossing
// a boundary between Explorer's reserved icons cannot restart the delay.
internal sealed class StripTip : Form
{
    internal const int Delay=420;
    Rectangle anchor;
    string summary;
    int entered,pad;
    bool tracking;

    internal StripTip()
    {
        FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false;
        AutoScaleMode=AutoScaleMode.None;
        StartPosition=FormStartPosition.Manual;
        TopMost=true;
        DoubleBuffered=true;
        BackColor=SystemColors.Info;
        ForeColor=SystemColors.InfoText;
        Font=SystemFonts.StatusFont;
        AccessibleRole=AccessibleRole.ToolTip;
    }
    protected override bool ShowWithoutActivation {get {return true;}}
    protected override CreateParams CreateParams
    {
        get
        {
            var cp=base.CreateParams;
            cp.ExStyle|=0x08000000|0x80; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            return cp;
        }
    }
#if UI_PREVIEW
    internal IntPtr PreviewHandle {get {return IsHandleCreated?Handle:IntPtr.Zero;}}
#endif
    const TextFormatFlags Format=TextFormatFlags.NoPrefix|TextFormatFlags.WordBreak|TextFormatFlags.NoPadding;
    internal void Update(Control owner,Point cursor,int now,string text,float scale)
    {
        var bounds=owner.Bounds;
        if(!bounds.Contains(cursor)) { Hide(); return; }
        if(!tracking) { entered=now; tracking=true; }
        if(unchecked(now-entered)<Delay || (Visible && bounds==anchor && summary==text)) return;
        anchor=bounds;
        summary=text;
        AccessibleName=text;
        var screen=Screen.FromRectangle(bounds).Bounds;
        pad=(int)Math.Ceiling(5*scale);
        int limit=Math.Min((int)(450*scale),screen.Width-4*pad);
        var size=TextRenderer.MeasureText(text,Font,new Size(limit,int.MaxValue),Format);
        int width=Math.Min(limit,size.Width)+2*pad, height=size.Height+2*pad;
        int x=Math.Max(screen.Left+pad,Math.Min(bounds.Left+(bounds.Width-width)/2,screen.Right-width-pad));
        int y=bounds.Top-screen.Top<screen.Height/2 ? bounds.Bottom+pad : bounds.Top-height-pad;
        Bounds=new Rectangle(x,y,width,height);
        if(!Visible) Show();
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.DrawRectangle(SystemPens.WindowFrame,0,0,Width-1,Height-1);
        TextRenderer.DrawText(e.Graphics,summary,Font,Rectangle.Inflate(ClientRectangle,-pad,-pad),ForeColor,Format);
    }
    internal new void Hide()
    {
        tracking=false;
        if(Visible) base.Hide();
    }
}

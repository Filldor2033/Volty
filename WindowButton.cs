using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal enum ActionIcon { Theme,Minimize,Close,Refresh }

internal sealed class WindowButton : Button
{
    internal readonly ActionIcon Glyph;
    internal bool Light;
    bool hover,held;

    internal WindowButton(ActionIcon glyph)
    {
        Glyph=glyph;
        FlatStyle=FlatStyle.Flat;
        FlatAppearance.BorderSize=0;
        Cursor=Cursors.Hand;
        DoubleBuffered=true;
        UseVisualStyleBackColor=false;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover=true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover=held=false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); held=e.Button==MouseButtons.Left; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { held=false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        bool refresh=Glyph==ActionIcon.Refresh;
        float scale=Height/(refresh?39f:31f);
        var state=g.Save();
        g.ScaleTransform(scale,scale);
        Color ink=Color.White;
        if(refresh)
        {
            Color fill=Light?Color.FromArgb(215,230,241):Color.FromArgb(42,53,74);
            if(hover && Enabled) fill=Light?Color.FromArgb(195,218,237):Color.FromArgb(56,70,95);
            if(held) fill=Light?Color.FromArgb(180,206,228):Color.FromArgb(35,45,65);
            Art.Box(g,fill,0,0,Width/scale,39,9);
            ink=Enabled?(Light ? Art.Ink : Art.Pale):Art.Muted;
        }
        else if(hover)
        {
            Color fill=Glyph==ActionIcon.Close?Color.FromArgb(214,55,80):Color.FromArgb(held?55:29,Color.White);
            Art.Box(g,fill,1,1,Width/scale-2,29,8);
        }
        g.TranslateTransform(refresh?22:Width/scale/2,Height/scale/2);
        using(var p=new Pen(ink,1.5f) {StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
        {
            switch(Glyph)
            {
                case ActionIcon.Close:
                    g.DrawLine(p,-4,-4,4,4);
                    g.DrawLine(p,4,-4,-4,4);
                    break;
                case ActionIcon.Minimize:
                    g.DrawLine(p,-5,2,5,2);
                    break;
                case ActionIcon.Theme:
                    if(!Light)
                    {
                        g.DrawEllipse(p,-3,-3,6,6);
                        for(int i=0;i<8;i++) { g.DrawLine(p,0,-5.5f,0,-7.2f); g.RotateTransform(45); }
                    }
                    else
                    {
                        using(var path=new GraphicsPath())
                        {
                            path.AddBezier(0,-7,-9,-6,-9,6,0,7);
                            path.AddBezier(0,7,3,7,6,5,7,2);
                            path.AddBezier(7,2,1,5,-3,-2,0,-7);
                            g.FillPath(Brushes.White,path);
                        }
                    }
                    break;
                case ActionIcon.Refresh:
                    g.DrawArc(p,-6,-6,12,12,12,302);
                    g.DrawLines(p,new[]{new PointF(4.6f,-7.7f),new PointF(4.6f,-3.6f),new PointF(0.5f,-3.6f)});
                    break;
            }
        }
        g.Restore(state);
        if(refresh)
        {
            var area=new Rectangle((int)(37*scale),0,Width-(int)(38*scale),Height);
            using(var font=new Font("Segoe UI",14*scale,FontStyle.Bold,GraphicsUnit.Pixel))
                TextRenderer.DrawText(g,Text,font,area,ink,TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter);
        }
        if(Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-4,-4));
    }
}

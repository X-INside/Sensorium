using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// NotifyIcon uses a WinForms popup outside the WPF tree. Reuse the same
// standard, accent and high-contrast brushes, without changing menu actions.
sealed class TrayRenderer : ToolStripProfessionalRenderer {
    public TrayRenderer(){RoundedEdges=false;}
    static Color ColorFor(string key){
        var c=Art.Ink(key).Color;
        return Color.FromArgb(c.A,c.R,c.G,c.B);
    }
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){
        e.Graphics.Clear(ColorFor("Popup"));
    }
    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e){}
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
        using(var p=new Pen(ColorFor("CardEdge")))
            e.Graphics.DrawRectangle(p,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
    }
    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
        int y=e.Item.Height/2;
        using(var p=new Pen(ColorFor("Divider")))e.Graphics.DrawLine(p,10,y,e.Item.Width-10,y);
    }
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
        if(!e.Item.Selected)return;
        int w=e.Item.Width,h=e.Item.Height;
        using(var path=new GraphicsPath())
        using(var brush=new SolidBrush(ColorFor("Selected"))){
            path.AddArc(4,1,8,8,180,90);path.AddArc(w-12,1,8,8,270,90);
            path.AddArc(w-12,h-9,8,8,0,90);path.AddArc(4,h-9,8,8,90,90);
            path.CloseFigure();
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            e.Graphics.FillPath(brush,path);
        }
    }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
        e.TextColor=ColorFor("TextPrimary");base.OnRenderItemText(e);
    }
    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e){
        var rect=e.ImageRectangle;
        int x=rect.Left+rect.Width/2,y=rect.Top+rect.Height/2;
        using(var p=new Pen(ColorFor("Accent"),1.8f)){
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            e.Graphics.DrawLines(p,new[]{new Point(x-5,y),new Point(x-1,y+4),new Point(x+6,y-4)});
        }
    }
}

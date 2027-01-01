using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;

// Shared between the desktop and the in-app preview.
sealed class WidgetPanel : Border {
    // Draw the outline behind the original TextBlocks. Their text remains
    // accessible and the stroke never changes measurement or column alignment.
    sealed class RowFace : DockPanel {
        Pen pen;
        readonly string[] words=new string[3];
        readonly double[] widths=new double[3];
        readonly Geometry[] paths=new Geometry[3];
        public void Outline(WidgetItem item,int tenths){
            if(tenths==0 && pen==null)return;
            pen=null;
            if(tenths>0){
                // Half of a centered stroke is covered by the foreground glyph.
                pen=new Pen(Art.Ink(item.ShadowColor),tenths/5.0){LineJoin=PenLineJoin.Round};
                pen.Freeze();
            }
            InvalidateVisual();
        }
        public void ReadingChanged(){
            if(pen!=null)InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc){
            base.OnRender(dc);
            if(pen==null)return;
            for(int i=0;i<Children.Count;i++){
                var block=(TextBlock)Children[i];
                if(block.ActualWidth<=0 || String.IsNullOrEmpty(block.Text))continue;
                if(words[i]!=block.Text || widths[i]!=block.ActualWidth){
                    var face=new Typeface(block.FontFamily,block.FontStyle,block.FontWeight,block.FontStretch);
                    var text=new FormattedText(block.Text,CultureInfo.CurrentUICulture,block.FlowDirection,
                        face,block.FontSize,Brushes.White,null,TextOptions.GetTextFormattingMode(block),
                        VisualTreeHelper.GetDpi(block).PixelsPerDip);
                    if(block.TextTrimming!=TextTrimming.None && text.Width>block.ActualWidth){
                        text.MaxTextWidth=block.ActualWidth;
                        text.MaxLineCount=1;
                        text.Trimming=block.TextTrimming;
                    }
                    double x=block.TextAlignment==TextAlignment.Right?Math.Max(0,block.ActualWidth-text.Width):0;
                    paths[i]=text.BuildGeometry(new Point(x,0));
                    if(paths[i].CanFreeze)paths[i].Freeze();
                    words[i]=block.Text;widths[i]=block.ActualWidth;
                }
                var p=block.TranslatePoint(new Point(),this);
                dc.PushTransform(new TranslateTransform(p.X,p.Y));
                dc.DrawGeometry(null,pen,paths[i]);
                dc.Pop();
            }
        }
    }
    sealed class Row {
        public readonly WidgetItem Item;
        public readonly TextBlock Label,Value,Unit;
        public readonly RowFace Face=new RowFace();
        public Row(WidgetItem item,Metric metric,WidgetLayout layout,FontFamily family){
            Item=item;
            double scale=layout.FontSize/14.0;
            TextElement.SetFontFamily(Face,family);
            Label=Line(item.Name(metric),13*scale,item.TextColor,false);
            Label.TextTrimming=TextTrimming.CharacterEllipsis;
            Value=Line("—",layout.FontSize,item.TextColor,true);
            Value.TextAlignment=TextAlignment.Right;
            Typography.SetNumeralAlignment(Value,FontNumeralAlignment.Tabular);
            Value.Margin=new Thickness(Math.Ceiling(5*scale),0,0,0);
            Unit=Line(item.Unit,10.5*scale,item.TextColor,false);
            if(layout.Bold)Label.FontWeight=Value.FontWeight=Unit.FontWeight=FontWeights.Bold;
            Unit.Opacity=0.71;
            Unit.Margin=new Thickness(Math.Ceiling(4*scale),Math.Round(2*scale),0,0);
            DockPanel.SetDock(Unit,Dock.Right);Face.Children.Add(Unit);
            DockPanel.SetDock(Value,Dock.Right);Face.Children.Add(Value);
            Face.Children.Add(Label);
            Style(layout);
        }
        // Measure typical upper bounds once. The desktop must not jump when a reading gains a digit.
        public void Measure(){
            switch(Item.Unit){
                case "°C":Value.Text="888";break;
                case "RPM":Value.Text="88888";break;
                case "MHz":Value.Text="8,888";break;
                case "V":case "A":Value.Text="88.888";break;
                case "W":case "GB":Value.Text="888.88";break;
                case "KB/s":Value.Text="8888888.8";break;
                default:Value.Text="888.8";break;
            }
            Face.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
            // The initial pass may still contain the missing-value dash. Reserve
            // space before the first sample, even in an offscreen layout pass.
            Value.MinWidth=Math.Ceiling(Value.DesiredSize.Width-Value.Margin.Left);
            Value.Text="—";
        }
        public void Style(WidgetLayout layout){
            int blur=layout.Blur;
            Face.Outline(Item,layout.OutlineTenths);
            Label.Foreground=Value.Foreground=Unit.Foreground=Art.Ink(Item.TextColor);
            Label.Opacity=Item.TextColor=="FFFFFF"?0.81:0.94;
            // Only the glyphs cast a shadow. The row has no background or separator.
            Face.Effect=blur==0?null:new DropShadowEffect{
                ShadowDepth=0.8,Direction=270,BlurRadius=blur,Opacity=1,
                Color=Art.Ink(Item.ShadowColor).Color,RenderingBias=RenderingBias.Quality
            };
        }
        public void Update(Metric m,bool failed){
            string name=Item.Name(m);
            if(Label.Text!=name){Label.Text=name;Face.ReadingChanged();}
            double? v=m==null || failed?null:m.Current;
            string text=!v.HasValue?"—":m.Unit=="°C" || m.Unit=="RPM"?
                v.Value.ToString("0",CultureInfo.InvariantCulture):m.Text(v,false);
            if(Value.Text!=text){Value.Text=text;Face.ReadingChanged();}
        }
    }
    Row[] rows=new Row[0];
    readonly StackPanel columns=new StackPanel{Orientation=Orientation.Horizontal};
    static TextBlock Line(string text,double size,string hex,bool strong){
        return new TextBlock{Text=text,FontSize=size,Foreground=Art.Ink(hex),
            FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center};
    }
    readonly TextBlock state=Line("",11,"FFD485",false);
    readonly Border lamp=new Border{Width=6,Height=6,CornerRadius=new CornerRadius(3)};
    readonly LinearGradientBrush tint=new LinearGradientBrush(Art.Ink("292A2D").Color,Art.Ink("1E1E20").Color,90);
    public WidgetPanel(){
        TextElement.SetFontFamily(this,new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI"));UseLayoutRounding=true;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        var stack=new StackPanel();
        var head=new DockPanel{Height=22,Margin=new Thickness(0,0,0,6)};
        var halo=new Border{Width=12,Height=12,Background=Art.Ink("206CCB5F"),CornerRadius=new CornerRadius(6),Child=lamp};
        DockPanel.SetDock(halo,Dock.Right);head.Children.Add(halo);
        DockPanel.SetDock(state,Dock.Right);state.Margin=new Thickness(0,0,6,0);head.Children.Add(state);
        var mark=new System.Windows.Shapes.Path{Data=Geometry.Parse("M0,7 H4 L6.5,1 10.5,14 13.5,6 H18"),
            Stroke=Art.Ink("5DE4D2"),StrokeThickness=1.8,StrokeLineJoin=PenLineJoin.Round,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
            VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(1,0,7,0)};
        head.Children.Add(mark);
        head.Children.Add(Line("Sensorium",13,"FFFFFF",true));
        stack.Children.Add(head);
        stack.Children.Add(columns);
        Child=stack;Padding=new Thickness(13,9,11,10);CornerRadius=new CornerRadius(8);
        BorderThickness=new Thickness(1);BorderBrush=Art.Ink("32FFFFFF");Background=tint;
    }
    public void SetSurface(bool glass,double percent){
        CornerRadius=new CornerRadius(8);
        tint.Opacity=percent/100;
    }
    public void Build(WidgetLayout layout,Catalog catalog){
        var family=WidgetFonts.Resolve(layout.FontName);
        rows=layout.Items.Select(i=>new Row(i,catalog.Get(i.Id),layout,family)).ToArray();
        columns.Children.Clear();
        double scale=layout.FontSize/14.0;
        double height=Math.Ceiling(layout.FontSize*1.3);
        foreach(var row in rows){
            row.Measure();
            height=Math.Max(height,Math.Ceiling(row.Face.DesiredSize.Height));
        }
        height+=layout.LineGap;
        // Wrap from top to bottom, then left to right, keeping each column on screen.
        var area=SystemParameters.WorkArea;
        int maxRows=Math.Max(1,(int)((area.Height-90)/height));
        int count=Math.Max(1,(rows.Length+maxRows-1)/maxRows);
        int perColumn=(rows.Length+count-1)/count;
        for(int i=0;i<count;i++){
            var group=rows.Skip(i*perColumn).Take(perColumn).ToArray();
            var col=new StackPanel{Margin=new Thickness(i==0?0:20,0,0,0)};
            double width=150,unitWidth=Math.Ceiling(23*scale);
            foreach(var r in group){
                unitWidth=Math.Max(unitWidth,Math.Ceiling(r.Unit.DesiredSize.Width-r.Unit.Margin.Left));
            }
            foreach(var r in group)
                width=Math.Max(width,r.Label.DesiredSize.Width+r.Value.DesiredSize.Width+unitWidth+r.Unit.Margin.Left+3);
            double available=Math.Floor((area.Width-26-20*(count-1))/count);
            col.Width=Math.Min(Math.Min(300*Math.Max(1,scale),Math.Ceiling(width)),Math.Max(1,available));
            foreach(var r in group){
                if(col.Children.Count>0 && (r.Item.Id==Catalog.N+"temperature/2" ||
                    r.Item.Id=="disk/1/temp/0" || r.Item.Id==Catalog.M+"fan/6"))
                    col.Children.Add(new Border{Height=1,Margin=new Thickness(0,5,0,5),Background=Art.Ink("2AFFFFFF")});
                r.Unit.Width=unitWidth;
                r.Face.Height=height;
                col.Children.Add(r.Face);
            }
            if(rows.Length==0)col.Children.Add(Line("尚未添加传感器",12,"CCCCCC",false));
            columns.Children.Add(col);
        }
        // SetLayout measures immediately, before WPF has propagated the column changes.
        Child.InvalidateMeasure();
        InvalidateMeasure();
    }
    public void Reveal(WidgetItem item){
        foreach(var row in rows)if(row.Item==item)row.Face.BringIntoView();
    }
    public void Restyle(WidgetLayout layout,WidgetItem item=null){
        foreach(var row in rows)if(item==null || row.Item==item)row.Style(layout);
    }
    public void Refresh(Catalog catalog,bool paused,bool failed,bool waiting){
        bool any=false;
        foreach(var row in rows){
            Metric m=catalog.Get(row.Item.Id);
            row.Update(m,failed);
            any|=m!=null && m.Current.HasValue;
        }
        state.Text=failed?"已停止":paused?"已暂停":waiting?"连接中":!any && rows.Length>0?"无数据":"";
        lamp.Background=Art.Ink(state.Text==""?"78DE7A":"FFD485");
    }
}

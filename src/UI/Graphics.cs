using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

static class Art {
    static readonly Dictionary<string,SolidColorBrush> cache=new Dictionary<string,SolidColorBrush>();
    public static SolidColorBrush Ink(string key) {
        SolidColorBrush b;
        if(Fluent.Lookup(key,out b))return b;
        if(!cache.TryGetValue(key,out b)){
            b=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+key));b.Freeze();cache[key]=b;
        }
        return b;
    }
    public const string Accent="Accent", White="TextPrimary", Muted="Secondary", Amber="Orange", Cyan="Blue", Purple="Purple";
    public static string Tone(string kind) {
        switch(kind){
            case Catalog.Fan:return "Green";
            case Catalog.Usage:return Purple;
            case Catalog.Size:case Catalog.Speed:return Cyan;
            case Catalog.Volt:case Catalog.Clock:return Purple;
            case Catalog.Amp:case Catalog.Power:return Amber;
            default:return "Teal";
        }
    }
    static readonly Dictionary<string,string> icons=new Dictionary<string,string> {
        {"桌面小组件","M2,3 H18 V17 H2 Z M8,3 V17 M8,9.5 H18"},
        {Catalog.Cpu,"M4,4 H16 V16 H4 Z M7.3,7.3 H12.7 V12.7 H7.3 Z M7,1 V4 M13,1 V4 M7,16 V19 M13,16 V19 M1,7 H4 M1,13 H4 M16,7 H19 M16,13 H19"},
        {Catalog.Board,"M3,2 H17 V18 H3 Z M6,5 H11 V10 H6 Z M14,5 V12 M6,14 H11 M6,16 H11"},
        {Catalog.Card,"M1,3 H3 V17 M3,5 H18 V14 H3 M6,14 V16 H12 V14 M13,9.5 A2.5,2.5 0 1 0 8,9.5 A2.5,2.5 0 1 0 13,9.5 M15.5,8 V11"},
        {Catalog.Memory,"M1.5,5 H18.5 V13 H1.5 Z M4,8 V10 M8,8 V10 M12,8 V10 M16,8 V10 M3,13 V15 M6,13 V15 M9,13 V15 M14,13 V15 M17,13 V15"},
        {Catalog.Temp,"M8,11 V4 A2.5,2.5 0 0 1 13,4 V11 A4.3,4.3 0 1 1 8,11 M10.5,7 V14 M9.5,14 H11.5 M16,5 H18 M16,9 H17"},
        {Catalog.Fan,"M12,10 A2,2 0 1 1 8,10 A2,2 0 1 1 12,10 M9,8 Q4,1 11,1.6 Q15,2 11,8 M12,9 Q19,4 18.4,11 Q18,15 12,11 M11,12 Q16,19 9,18.4 Q5,18 9,12 M8,11 Q1,16 1.6,9 Q2,5 8,9"},
        {Catalog.Volt,"M2,16 A8.5,8.5 0 1 1 18,16 H2 M10,12 L14,7 M5,11 H6 M10,6 V7"},
        {Catalog.Amp,"M1,10 H5 L8,3 12,17 15,10 H19"},
        {Catalog.Clock,"M1,11 H4 V4 H9 V16 H14 V9 H19"},
        {Catalog.Usage,"M9,2 A8,8 0 1 0 18,11 H9 Z M12,2 Q17,3 18,8 H12 Z"},
        {Catalog.Size,"M3,5 A7,3 0 1 1 17,5 A7,3 0 1 1 3,5 M3,5 V15 A7,3 0 0 0 17,15 V5 M3,10 A7,3 0 0 0 17,10"},
    };
    public static readonly FontFamily Symbols=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
    static readonly Dictionary<string,int> fluentIcons=new Dictionary<string,int>{
        {"主页",0xE80F},{"设置",0xE713},{"硬件适配",0xE713},{"plus",0xE710},{"time",0xE823},{"pause",0xE769},
        {"play",0xE768},{"reset",0xE72C},{"export",0xE74E},{"down",0xE70D},{"right",0xE76C},
        {Catalog.Disk,0xEDA2},{Catalog.Power,0xE945},{Catalog.Speed,0xE8CB},{Catalog.Other,0xE9D9}
    };
    public static FrameworkElement Icon(string key,string ink,double size=17,bool filled=false){
        int glyph;
        if(fluentIcons.TryGetValue(key,out glyph) || key=="tack"){
            if(key=="tack")glyph=filled?0xE841:0xE718;
            return new TextBlock{Text=((char)glyph).ToString(),FontFamily=Symbols,FontSize=size-1,Foreground=Ink(ink),
                Width=size+1,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        }
        var p=new System.Windows.Shapes.Path{Data=Geometry.Parse(icons[key]),Stroke=Ink(ink),StrokeLineJoin=PenLineJoin.Round,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeThickness=1.55,
            Width=20,Height=20,Fill=filled?Ink(ink):null};
        return new Viewbox{Width=size,Height=size,Child=p,VerticalAlignment=VerticalAlignment.Center};
    }
}

sealed class Spark : FrameworkElement {
    public Metric Model;
    readonly SolidColorBrush color;
    LinearGradientBrush fill;
    readonly Pen pen;
    readonly bool large;
    public Spark(string hex,bool isLarge=false){
        large=isLarge;color=Art.Ink(hex);pen=new Pen(color,isLarge?2.1:1.55){LineJoin=PenLineJoin.Round};
    }
    void UpdateFill(){
        var c=color.Color;
        if(fill!=null && fill.GradientStops[1].Color==Color.FromArgb(0,c.R,c.G,c.B))return;
        fill=new LinearGradientBrush(Color.FromArgb(52,c.R,c.G,c.B),Color.FromArgb(0,c.R,c.G,c.B),90);
        fill.Freeze();
    }
    protected override void OnRender(DrawingContext dc){
        double w=ActualWidth-8,h=ActualHeight-8;
        if(Model==null || w<=1 || h<=1 || Model.Timeline.Count==0)return;
        UpdateFill();
        var points=Model.Timeline.ToArray();
        double min=Double.MaxValue,max=Double.MinValue;
        foreach(var t in points)if(t.Item2.HasValue){min=Math.Min(min,t.Item2.Value);max=Math.Max(max,t.Item2.Value);}
        if(min>max)return;
        double step=Model.Unit=="V"||Model.Unit=="A"?0.01:Model.Unit=="GB"?0.02:
            Model.Unit=="RPM"?50:Model.Unit=="MHz"?100:Model.Unit=="°C"?4:1;
        double span=Math.Max(step,max-min),mid=(min+max)/2;
        if(min>=0 && mid<span/2)mid=span/2;
        if(Model.Unit=="%" && max<=100 && mid+span/2>100)mid=100-span/2;
        if(large){
            w-=100;
            for(int i=0;i<=2;i++){
                double y=4+h*i/2;
                dc.DrawLine(new Pen(Art.Ink("Divider"),1),new Point(4,y),new Point(w+5,y));
                var label=new FormattedText(Model.Text(mid+span*(1-i)/2),System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,new Typeface("Segoe UI"),12,Art.Ink(Art.Muted),VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(label,new Point(w+14,Math.Max(0,Math.Min(ActualHeight-17,y-9))));
            }
        }
        double end=points.Last().Item1, duration=Math.Max(1,end-points[0].Item1);
        int index=0;
        while(index<points.Length){
            if(!points[index].Item2.HasValue){index++;continue;}
            var curve=new StreamGeometry();var area=new StreamGeometry();
            var p=new Point();
            int first=index;
            using(var line=curve.Open())using(var band=area.Open()){
                while(index<points.Length && points[index].Item2.HasValue){
                    var t=points[index];
                    p=new Point(4+w*(1-(end-t.Item1)/duration),4+h*(0.5-(t.Item2.Value-mid)/span));
                    if(first==index){line.BeginFigure(p,false,false);band.BeginFigure(new Point(p.X,h+5),true,true);}
                    else line.LineTo(p,true,true);
                    band.LineTo(p,true,true);
                    index++;
                }
                band.LineTo(new Point(p.X,h+5),true,false);
            }
            dc.DrawGeometry(fill,null,area);
            dc.DrawGeometry(null,pen,curve);
            if(index==points.Length || first+1==index)dc.DrawEllipse(color,null,p,large?3:2.2,large?3:2.2);
        }
    }
}

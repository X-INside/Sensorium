using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Collections.Generic;

partial class Dashboard {
    UniformGrid cards;
    ScrollViewer cardScroll;
    readonly List<HomeCard> liveCards=new List<HomeCard>();
    void InitHome(){
        cards=Find<UniformGrid>("Cards");
        cardScroll=Find<ScrollViewer>("CardScroll");
        cards.SizeChanged+=(s,e)=>{if(e.WidthChanged && e.NewSize.Width>0)cards.Columns=Math.Max(1,(int)(e.NewSize.Width/232));};
        var label=new StackPanel{Orientation=Orientation.Horizontal};
        label.Children.Add(Art.Icon("plus","OnAccent",16));
        var name=Text("添加卡片",14,"OnAccent");name.Margin=new Thickness(5,0,0,0);label.Children.Add(name);
        Btn("AddCards").Content=label;
        Btn("AddCards").Click+=(s,e)=>OpenPicker();
        Btn("DetailPin").Click+=(s,e)=>{if(detail!=null){TogglePin(detail);ShowPin(Btn("DetailPin"),detail);}};
        InitPicker();
    }
    void TogglePin(Metric m){
        if(!pins.Remove(m.Id))pins.Add(m.Id);
        SaveSettings();Rebuild(false);
    }
    void ShowPin(Button b,Metric m){
        bool on=pins.Contains(m.Id);
        b.Content=Art.Icon("tack",on?Art.Accent:"Tertiary",16,on);
        b.ToolTip=on?"从主页移除":"固定到主页";
        System.Windows.Automation.AutomationProperties.SetName(b,b.ToolTip+" · "+m.Name+" "+m.Kind);
    }
    Button PinButton(Metric m){
        var b=new Button{Width=30,Height=29,Style=(Style)win.FindResource("Bare"),Margin=new Thickness(5,0,6,0)};
        ShowPin(b,m);
        b.Click+=(s,e)=>{TogglePin(m);e.Handled=true;};
        return b;
    }
    void BuildCards(bool top){
        double offset=cardScroll.VerticalOffset;
        liveCards.Clear();cards.Children.Clear();
        foreach(var m in filtered){
            var card=new HomeCard(this,m);
            liveCards.Add(card);cards.Children.Add(card.Box);
        }
        Find<StackPanel>("HomeEmpty").Visibility=filtered.Count==0?Visibility.Visible:Visibility.Collapsed;
        bool query=search.Text.Trim().Length>0;
        Label("HomeMessage").Text=frames==0?"正在读取本机传感器…":query?"没有匹配的卡片":"还没有固定的传感器";
        Label("HomeHelp").Text=frames==0?"":query?"清空搜索或点击「添加卡片」查找其他传感器":"点击「添加卡片」，或在分类列表点图钉固定到主页";
        cardScroll.ScrollToVerticalOffset(top?0:offset);
    }
    static string CardTitle(Metric m){
        if(m.CustomName!=null)return m.Name;
        // Keep the drive letter and channel on small cards. Full device
        // identity is available on hover and in the sensor detail dialog.
        if(m.Device==Catalog.Disk){
            int model=m.Name.LastIndexOf(" · ",StringComparison.Ordinal);
            if(model>m.Name.IndexOf(" · ",StringComparison.Ordinal))return m.Name.Substring(0,model);
        }
        if(m.Id==Catalog.BoardCpu || m.Name.Contains(m.Kind))return m.Name;
        if(m.Kind==Catalog.Volt && !m.Name.StartsWith("GPU"))return m.Name;
        if(m.Kind==Catalog.Fan || m.Kind==Catalog.Size || m.Kind==Catalog.Speed)return m.Name;
        return m.Name+" · "+m.Kind;
    }
    static string CardColor(Metric m){
        if(m.Kind==Catalog.Temp){
            if(m.Device==Catalog.Card)return "Teal";
            if(m.Device==Catalog.Board && m.Id!=Catalog.BoardCpu)return "Rose";
            return "Blue";
        }
        if(m.Kind==Catalog.Size)return "Teal";
        return Art.Tone(m.Kind);
    }
    sealed class HomeCard {
        public readonly Metric M;
        public readonly Grid Box;
        public readonly Button Face,Pin;
        public readonly TextBlock Value,Low,High;
        readonly Spark trend;
        public HomeCard(Dashboard ui,Metric m){
            M=m;
            string color=CardColor(m);
            Box=new Grid{Margin=new Thickness(5),Height=162};
            var layout=new Grid();
            layout.RowDefinitions.Add(new RowDefinition{Height=new GridLength(23)});
            layout.RowDefinitions.Add(new RowDefinition{Height=new GridLength(56)});
            layout.RowDefinitions.Add(new RowDefinition());
            var head=new DockPanel{Margin=new Thickness(0,0,25,0)};
            var icon=Art.Icon(m.Kind,color,18);
            icon.Margin=new Thickness(0,0,9,0);
            head.Children.Add(icon);
            var title=Text(CardTitle(m),14,Art.White,true);
            title.ToolTip=m.NameInfo+" · "+m.Kind+"\n"+m.Origin+"\n拖动调整顺序 · 右键重命名";
            head.Children.Add(title);layout.Children.Add(head);
            var mid=new Grid();
            mid.ColumnDefinitions.Add(new ColumnDefinition());
            mid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            Value=Text("—",30,Art.White,true);
            Value.Typography.NumeralAlignment=FontNumeralAlignment.Tabular;
            var valueLine=new StackPanel{Orientation=Orientation.Horizontal};
            valueLine.Children.Add(Value);
            var unit=Text(m.Unit,14,Art.Muted);unit.Margin=new Thickness(5,9,0,0);valueLine.Children.Add(unit);
            var scale=new Viewbox{Child=valueLine,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,
                HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)};
            Cell(mid,scale,0);
            var limits=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            High=Limit(limits,"↑","最高值");Low=Limit(limits,"↓","最低值");
            Cell(mid,limits,1);
            Grid.SetRow(mid,1);layout.Children.Add(mid);
            trend=new Spark(color){Model=m,Margin=new Thickness(-3,0,-3,0)};
            Grid.SetRow(trend,2);layout.Children.Add(trend);
            Face=new Button{Content=layout,Style=(Style)ui.win.FindResource("CardStyle"),Height=Double.NaN,
                Padding=new Thickness(15,13,15,11),HorizontalContentAlignment=HorizontalAlignment.Stretch,
                VerticalContentAlignment=VerticalAlignment.Stretch};
            System.Windows.Automation.AutomationProperties.SetName(Face,CardTitle(m));
            Face.Click+=(s,e)=>ui.Inspect(m);
            Face.MouseRightButtonUp+=(s,e)=>{e.Handled=true;ui.EditName(m);};
            Box.Children.Add(Face);
            Pin=ui.PinButton(m);
            Pin.Opacity=0.72;
            Box.MouseEnter+=(s,e)=>Pin.Opacity=1;
            Box.MouseLeave+=(s,e)=>Pin.Opacity=0.72;
            Pin.VerticalAlignment=VerticalAlignment.Top;Pin.HorizontalAlignment=HorizontalAlignment.Right;
            Pin.Margin=new Thickness(0,10,7,0);Box.Children.Add(Pin);
            ui.EnableMove(this);
            Update();
        }
        static TextBlock Limit(StackPanel p,string arrow,string title){
            var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,ToolTip=title,Height=18};
            var sign=Text(arrow,13,"Tertiary");sign.Margin=new Thickness(0,0,4,0);row.Children.Add(sign);
            var number=Text("",12,Art.Muted);row.Children.Add(number);p.Children.Add(row);return number;
        }
        public void Update(){
            Value.Text=M.Text(M.Current,false);Low.Text=M.Text(M.Low,false);High.Text=M.Text(M.High,false);
            trend.InvalidateVisual();
        }
    }
    void MovePin(Metric from,Metric to){
        int before=pins.IndexOf(from.Id),after=pins.IndexOf(to.Id);
        if(before<0||after<0||before==after)return;
        pins.RemoveAt(before);pins.Insert(after,from.Id);
        SaveSettings();Rebuild(false);
    }
    void EnableMove(HomeCard card){
        Point start=new Point();
        bool tracking=false,dragging=false;
        HomeCard target=null;
        Action clear=()=>{
            if(target!=null)target.Face.ClearValue(Control.BorderBrushProperty);
            card.Box.Opacity=1;card.Face.Cursor=Cursors.Hand;
            dragging=tracking=false;target=null;
        };
        card.Face.PreviewMouseLeftButtonDown+=(s,e)=>{start=e.GetPosition(cardScroll);tracking=true;};
        card.Face.PreviewMouseMove+=(s,e)=>{
            if(!tracking || e.LeftButton!=MouseButtonState.Pressed || !card.Face.IsMouseCaptured)return;
            var point=e.GetPosition(cardScroll);
            if(!dragging && (point-start).Length<6)return;
            dragging=true;card.Box.Opacity=0.48;card.Face.Cursor=Cursors.SizeAll;
            if(point.Y<22)cardScroll.ScrollToVerticalOffset(cardScroll.VerticalOffset-16);
            else if(point.Y>cardScroll.ActualHeight-22)cardScroll.ScrollToVerticalOffset(cardScroll.VerticalOffset+16);
            if(target!=null)target.Face.ClearValue(Control.BorderBrushProperty);
            target=liveCards.FirstOrDefault(x=>x!=card && new Rect(x.Box.RenderSize).Contains(e.GetPosition(x.Box)));
            if(target!=null)target.Face.BorderBrush=Art.Ink(Art.Accent);
        };
        card.Face.PreviewMouseLeftButtonUp+=(s,e)=>{
            if(!dragging){tracking=false;return;}
            var drop=target;clear();e.Handled=true;card.Face.ReleaseMouseCapture();
            if(drop!=null)MovePin(card.M,drop.M);
        };
        card.Face.LostMouseCapture+=(s,e)=>clear();
    }
}

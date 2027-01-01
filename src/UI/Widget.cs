using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

sealed class DesktopWidget : Window {
    public readonly WidgetPanel Panel=new WidgetPanel();
    public readonly WidgetGlass Glass;
    public DesktopWidget(){
        Title="Sensorium · 桌面小组件";
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true;Background=Brushes.Transparent;ShowActivated=false;ShowInTaskbar=false;
        WindowStartupLocation=WindowStartupLocation.Manual;
        Content=Panel;
        watch.Tick+=(s,e)=>CheckPointer();
        IsVisibleChanged+=(s,e)=>ApplyPointerMode();
        SourceInitialized+=(s,e)=>ApplyPointerMode();
        Glass=new WidgetGlass(this);
        MouseLeftButtonDown+=(s,e)=>{
            if(through || e.LeftButton!=MouseButtonState.Pressed)return;
            if(e.ClickCount==2){if(OpenMain!=null)OpenMain();return;}
            DragMove();Constrain();
            if(Moved!=null)Moved();
        };
    }
    public Action OpenMain,Moved;
    public void SetLayout(WidgetLayout layout,Catalog catalog){
        Panel.Build(layout,catalog);
        Panel.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
        // A visible window immediately remeasures its content when Width changes.
        Size target=Panel.DesiredSize;
        Width=target.Width;Height=target.Height;
        if(!Double.IsNaN(Left) && !Double.IsNaN(Top))Constrain();
    }
    public void Refresh(Catalog catalog,bool paused,bool failed,bool waiting){
        Panel.Refresh(catalog,paused,failed,waiting);
    }
    public void Locate(double? x=null,double? y=null){
        Rect area=SystemParameters.WorkArea;
        Left=x??(area.Right-Width-24);
        Top=y??Math.Round(area.Top+(area.Height-Height)/2);
        Constrain();
    }
    public void Constrain(){
        Rect a=SystemParameters.WorkArea;
        Left=Math.Max(a.Left,Math.Min(Left,a.Right-Width));
        Top=Math.Max(a.Top,Math.Min(Top,a.Bottom-Height));
    }

    // Layered window hit testing must let clicks reach other processes too.
    const int ExStyle=-20,Transparent=0x20,ToolWindow=0x80;
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")]
    static extern int GetWindowLong(IntPtr window,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongW")]
    static extern int SetWindowLong(IntPtr window,int index,int value);
    [StructLayout(LayoutKind.Sequential)]
    struct CursorPoint { public int X,Y; }
    [DllImport("user32.dll")]
    static extern bool GetCursorPos(out CursorPoint point);
    readonly DispatcherTimer watch=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(100)};
    bool through,fade,faded;
    public void Configure(bool onTop,bool passThrough,bool autoFade){
        Topmost=onTop;through=passThrough;fade=autoFade;
        Cursor=through?Cursors.Arrow:Cursors.SizeAll;
        ApplyPointerMode();
    }
    void ApplyPointerMode(){
        var handle=new WindowInteropHelper(this).Handle;
        if(handle!=IntPtr.Zero){
            int style=GetWindowLong(handle,ExStyle);
            int next=(through?style|Transparent:style&~Transparent)|ToolWindow;
            if(style!=next)SetWindowLong(handle,ExStyle,next);
        }
        watch.IsEnabled=IsVisible && through && fade;
        if(!watch.IsEnabled)Fade(false);
    }
    void CheckPointer(){
        CursorPoint p;
        if(!IsVisible || !GetCursorPos(out p))return;
        Point pt=PointFromScreen(new Point(p.X,p.Y));
        double margin=faded?6:1;
        Fade(pt.X>=-margin && pt.X<ActualWidth+margin && pt.Y>=-margin && pt.Y<ActualHeight+margin);
    }
    void Fade(bool hidden){
        if(faded==hidden)return;
        faded=hidden;
        Glass.Suspend(hidden);
        double start=Opacity;
        Opacity=hidden?0.04:1;
        BeginAnimation(OpacityProperty,new DoubleAnimation(start,Opacity,TimeSpan.FromMilliseconds(hidden?85:170)){FillBehavior=FillBehavior.Stop});
    }
}

partial class Dashboard {
    DesktopWidget widget;
    WidgetLayout layout=WidgetLayout.Default();
    string layoutPath;
    string widgetPath;
    CheckBox widgetVisible,widgetTop,widgetThrough,widgetFade,widgetGlass;
    Slider shade;
    double plainShade=85,glassShade=45;
    bool widgetReady=false,widgetClosing;

    void InitWidget(){
        widget=new DesktopWidget();
        widgetVisible=Find<CheckBox>("WidgetVisible");
        widgetTop=Find<CheckBox>("WidgetTop");
        widgetThrough=Find<CheckBox>("WidgetThrough");
        widgetFade=Find<CheckBox>("WidgetFade");
        widgetGlass=Find<CheckBox>("WidgetGlass");
        widget.Glass.StatusChanged+=ShowGlassStatus;
        shade=Find<Slider>("WidgetShade");
        widgetPath=Path.Combine(Path.GetDirectoryName(settings),"widget.txt");
        layoutPath=Path.Combine(Path.GetDirectoryName(settings),"widget-layout.txt");
#if !VALIDATE
        initialLayout=!File.Exists(layoutPath);
        try{layout=WidgetLayout.Read(layoutPath);}
        catch(Exception ex){problem="无法读取小组件布局 · "+ex.Message;}
#endif
        widget.SetLayout(layout,catalog);
        widget.Locate();
#if !VALIDATE
        LoadWidget();
        win.ContentRendered+=(s,e)=>StartWidget();
#endif
        foreach(var box in new[]{widgetVisible,widgetTop,widgetThrough,widgetFade,widgetGlass})
            box.Click+=(s,e)=>{ApplyWidget();SaveWidget();};
        shade.ValueChanged+=(s,e)=>UpdateShade();
        shade.AddHandler(UIElement.MouseLeftButtonUpEvent,new MouseButtonEventHandler((s,e)=>SaveWidget()),true);
        shade.KeyUp+=(s,e)=>SaveWidget();
        Btn("WidgetReset").Click+=(s,e)=>{widget.Locate();SaveWidget();};
        widget.Moved=SaveWidget;
        widget.OpenMain=ShowMain;
        widget.Closing+=(s,e)=>{
            if(widgetClosing)return;
            e.Cancel=true;
            Dispatch(()=>{if(!widgetClosing){widgetVisible.IsChecked=false;ApplyWidget();SaveWidget();}});
        };
        win.Closed+=(s,e)=>{widgetClosing=true;widget.Close();};
        InitWidgetEditor();
        ApplyWidget();
    }
    void StartWidget(){
        if(widgetReady)return;
        widgetReady=true;
        ApplyWidget();
    }
    void RefreshWidget(){
        if(widgetVisible.IsChecked==true)widget.Refresh(catalog,engine.Paused,failed,frames==0);
        if(EditingWidget)RefreshWidgetPreview();
    }
    void ShowGlassStatus(){
        bool fallback=widgetGlass.IsChecked==true && widget.Glass.Unavailable;
        Label("GlassStatus").Visibility=fallback?Visibility.Visible:Visibility.Collapsed;
        Label("WidgetShadeName").Text=widgetGlass.IsChecked==true && !fallback?"毛玻璃底色浓度":"背景不透明度";
        shade.Value=widgetGlass.IsChecked==true && !fallback?glassShade:plainShade;
    }
    void UpdateShade(){
        bool glass=widgetGlass.IsChecked==true;
        if(glass && !widget.Glass.Unavailable)glassShade=shade.Value;
        else plainShade=shade.Value;
        widget.Glass.Configure(glass,plainShade,glassShade);
        Label("WidgetStrength").Text=shade.Value.ToString("0")+"%";
        if(EditingWidget)preview.SetSurface(glass && !widget.Glass.Unavailable,shade.Value);
    }
    void ApplyWidget(){
        bool enabled=widgetVisible.IsChecked==true,pass=widgetThrough.IsChecked==true;
        Label("WidgetHelp").Text=pass?"关闭鼠标穿透后可拖动小组件":"拖动调整位置，双击返回主窗口";
        widget.Configure(widgetTop.IsChecked==true,pass,widgetFade.IsChecked==true);
        widget.Glass.Configure(widgetGlass.IsChecked==true,plainShade,glassShade);
        ShowGlassStatus();
        UpdateShade();
        RefreshWidget();
        if(!widgetReady || widgetClosing)return;
        if(enabled && !widget.IsVisible)widget.Show();
        if(!enabled && widget.IsVisible)widget.Hide();
    }
    void LoadWidget(){
        if(!File.Exists(widgetPath))return;
        try{
            double? x=null,y=null;
            foreach(string line in File.ReadLines(widgetPath).Take(16)){
                string[] pair=line.Split('=');
                if(pair.Length!=2)continue;
                int n;
                if(!Int32.TryParse(pair[1],NumberStyles.Integer,CultureInfo.InvariantCulture,out n))continue;
                switch(pair[0]){
                    case "visible":widgetVisible.IsChecked=n!=0;break;
                    case "topmost":widgetTop.IsChecked=n!=0;break;
                    case "through":widgetThrough.IsChecked=n!=0;break;
                    case "fade":widgetFade.IsChecked=n!=0;break;
                    case "glass":widgetGlass.IsChecked=n!=0;break;
                    case "glassShade":if(n>=0 && n<=100)glassShade=n;break;
                    case "shade":if(n>=0 && n<=100)plainShade=n;break;
                    case "x":x=n;break;
                    case "y":y=n;break;
                }
            }
            widget.Locate(x,y);
        }catch(Exception ex){problem="无法读取小组件设置 · "+ex.Message;}
    }
    void SaveWidget(){
#if !VALIDATE
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(widgetPath));
            File.WriteAllLines(widgetPath,new[]{
                "visible="+(widgetVisible.IsChecked==true?"1":"0"),
                "topmost="+(widgetTop.IsChecked==true?"1":"0"),
                "through="+(widgetThrough.IsChecked==true?"1":"0"),
                "fade="+(widgetFade.IsChecked==true?"1":"0"),
                "glass="+(widgetGlass.IsChecked==true?"1":"0"),
                "glassShade="+glassShade.ToString("0",CultureInfo.InvariantCulture),
                "shade="+plainShade.ToString("0",CultureInfo.InvariantCulture),
                "x="+widget.Left.ToString("0",CultureInfo.InvariantCulture),
                "y="+widget.Top.ToString("0",CultureInfo.InvariantCulture)
            });
        }catch(Exception ex){problem="无法保存小组件设置 · "+ex.Message;SetAccess(new string[0]);}
#endif
    }
}

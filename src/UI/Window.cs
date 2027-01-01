using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shell;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Reflection;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Text;
using Microsoft.Win32;

[assembly: AssemblyTitle("Sensorium")]
[assembly: AssemblyProduct("Sensorium")]

partial class Dashboard {
    [STAThread] static int Main(string[] args) {
        try {
            Probe.Identify();
#if VALIDATE
            if(args.Length==1 && args[0]=="--channels")return Probe.AuditChannels();
            if(args.Length==1 && args[0]=="--temperatures")return Probe.AuditTemperatures();
#endif
            var app=new Application();
#if VALIDATE
            var ui=new Dashboard();
            app.Run(ui.win);
            return ui.passed?0:2;
#else
            using(var session=new DesktopSession())return session.Run(app,args);
#endif
        } catch(Exception ex) {
#if VALIDATE
            File.WriteAllText(Output("error.txt"),ex.ToString());
#else
            MessageBox.Show(ex.GetBaseException().Message,"Sensorium 启动失败",MessageBoxButton.OK,MessageBoxImage.Error);
#endif
            return 1;
        }
    }
    readonly Window win;
    T Find<T>(string name) where T:class {return (T)win.FindName(name);}
    TextBlock Label(string name){return Find<TextBlock>(name);}
    Button Btn(string name){return Find<Button>(name);}
    Catalog catalog=new Catalog();
    readonly LiveEngine engine=new LiveEngine();
    readonly Stopwatch active=Stopwatch.StartNew();
    double elapsedBeforeReload;
    double ActiveSeconds {get{return elapsedBeforeReload+active.Elapsed.TotalSeconds;}}
    long lastDuration;
    string[] lastNotes=new string[0];
    bool useDefaultPins,initialLayout;
    readonly List<string> pins=new List<string>();
    static readonly string[] defaults={
        Catalog.B+"TCPU",Catalog.CTemp,Catalog.L+"load/0",Catalog.CPower,
        Catalog.GTemp,Catalog.N+"temperature/2",Catalog.G+"load",Catalog.GPower,
        Catalog.B+"TVRM",Catalog.B+"VCPU",Catalog.M+"fan/1","/ram/load/0"
    };
    readonly string settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Sensorium","preferences.txt");
    DateTime last;
    bool finished,closing,failed;
    int frames;
    string problem="";
    TextBox search;
    static TextBlock Text(string title,double size=13,string color=Art.White,bool bold=false) {
        return new TextBlock{Text=title,FontSize=size,VerticalAlignment=VerticalAlignment.Center,Foreground=Art.Ink(color),
            FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis};
    }
    static TextBlock Glyph(int code,double size=13) {
        return new TextBlock{Text=((char)code).ToString(),FontFamily=Art.Symbols,FontSize=size,VerticalAlignment=VerticalAlignment.Center};
    }
    void Tool(string name,string icon,string label){
        var p=new StackPanel{Orientation=Orientation.Horizontal};
        p.Children.Add(Art.Icon(icon,Art.White,16));
        var t=Text(label,14);t.Margin=new Thickness(7,0,0,0);p.Children.Add(t);Btn(name).Content=p;
    }
    void ApplySettings(IEnumerable<string> lines){
        pins.Clear();engine.Interval=1000;
        bool configured=false;
        foreach(string l in lines.Take(512)){
            if(l=="interval=2" || l=="interval=5")engine.Interval=(l=="interval=2"?2000:5000);
            if(l=="home=1")configured=true;
            if((l.StartsWith("star=") || l.StartsWith("pin=")) && l.Length<200){
                string id=l.Substring(l.IndexOf('=')+1);
                if(id=="cache/nct6798d/temp/22")id=Catalog.B+"TCPU";
                if(id.Length>0 && !pins.Contains(id))pins.Add(id);
            }
        }
        useDefaultPins=!configured && pins.Count==0;
        if(useDefaultPins)pins.AddRange(defaults);
    }
    string[] PreferenceLines(){
        return new[]{"interval="+engine.Interval/1000,"home=1"}.Concat(pins.Select(k=>"pin="+k)).ToArray();
    }
    void LoadPreferences(string current,string legacy){
        if(File.Exists(current)){
            ApplySettings(File.ReadLines(current).Take(512).ToArray());
            return;
        }
        if(!File.Exists(legacy))return;
        ApplySettings(File.ReadLines(legacy).Take(512).ToArray());
        Directory.CreateDirectory(Path.GetDirectoryName(current));
        // Never replace a profile created by another instance.
        using(var stream=new FileStream(current,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var writer=new StreamWriter(stream,Encoding.UTF8))
            foreach(string line in PreferenceLines())writer.WriteLine(line);
    }
    void ReadSettings(){
        ApplySettings(new string[0]);
#if !VALIDATE
        try{
            LoadPreferences(settings,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SensorView","preferences.txt"));
        } catch(Exception e){problem="无法读取偏好设置 · "+e.Message;}
#endif
    }
    void SaveSettings(){
#if !VALIDATE
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(settings));
            File.WriteAllLines(settings,PreferenceLines(),Encoding.UTF8);
        } catch(Exception e){problem="无法保存偏好设置 · "+e.Message;SetAccess(new string[0]);}
#endif
    }
    Dashboard() {
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Shell.xaml"))
            win=(Window)XamlReader.Load(stream);
        var work=SystemParameters.WorkArea;
        win.MinWidth=Math.Min(work.Width,win.MinWidth);
        win.MinHeight=Math.Min(work.Height,win.MinHeight);
        win.Height=Math.Min(win.Height,work.Height-36);
        win.Width=Math.Min(win.Width,work.Width-44);
        WindowChrome.SetWindowChrome(win,new WindowChrome{CaptionHeight=42,CornerRadius=new CornerRadius(0),ResizeBorderThickness=new Thickness(6),GlassFrameThickness=new Thickness(0),UseAeroCaptionButtons=false});
        WindowChrome.SetIsHitTestVisibleInChrome(Find<StackPanel>("WindowTools"),true);
        WindowChrome.SetIsHitTestVisibleInChrome(Btn("PaneToggle"),true);
        WindowChrome.SetIsHitTestVisibleInChrome(Find<Border>("SearchBar"),true);
        InitAppearance();
        Label("SettingsVersion").Text="Sensorium  "+SensoriumVersion.Tag;
        Btn("Pin").Content=Glyph(0xE718,14);
        Btn("Pin").Click+=(s,e)=>{win.Topmost=!win.Topmost;Btn("Pin").Foreground=Art.Ink(win.Topmost?Art.Accent:Art.Muted);Btn("Pin").ToolTip=win.Topmost?"取消置顶":"窗口置顶";};
        Btn("Min").Content=Glyph(0xE921,11);Btn("Min").Click+=(s,e)=>SystemCommands.MinimizeWindow(win);
        Btn("Max").Content=Glyph(0xE922,11);
        Btn("Max").Click+=(s,e)=>{if(win.WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(win);else SystemCommands.MaximizeWindow(win);};
        win.StateChanged+=(s,e)=>{
            bool max=win.WindowState==WindowState.Maximized;
            Btn("Max").Content=Glyph(max?0xE923:0xE922,11);Btn("Max").ToolTip=max?"还原":"最大化";
            Find<Border>("Frame").Padding=new Thickness(max?7:0);
        };
        Btn("Exit").Content=Glyph(0xE8BB,11);Btn("Exit").Click+=(s,e)=>win.Close();
        ReadSettings();
        InitNames();
        InitWidget();
        Tool("Rate","time",engine.Interval/1000+" 秒");
        Tool("Pause","pause","暂停");Tool("Reset","reset","重置");Tool("Export","export","导出");
        Btn("Rate").Click+=(s,e)=>{
            SetSampleRate(engine.Interval==1000?2:engine.Interval==2000?5:1);
        };
        Btn("Pause").Click+=(s,e)=>TogglePause();
        Btn("Reset").Click+=(s,e)=>ResetStats();
        Btn("Export").Click+=(s,e)=>Export();
        Btn("Dismiss").Content=Glyph(0xE8BB);Btn("Dismiss").Click+=(s,e)=>Inspect(null);
        var overlay=Find<Grid>("Overlay");
        overlay.MouseDown+=(s,e)=>{if(e.OriginalSource==overlay)Inspect(null);};
        search=Find<TextBox>("Search");
        Btn("Clear").Content=Glyph(0xE8BB,10);
        Btn("Clear").Click+=(s,e)=>{search.Clear();search.Focus();};
        search.TextChanged+=(s,e)=>{
            bool empty=search.Text.Length==0;
            Find<DockPanel>("SearchHint").Visibility=empty?Visibility.Visible:Visibility.Collapsed;
            Btn("Clear").Visibility=empty?Visibility.Collapsed:Visibility.Visible;
            Rebuild(true);
        };
        win.PreviewKeyDown+=(s,e)=>{
            if(nameEditor.Visibility==Visibility.Visible){
                if(e.Key==Key.Escape){CancelName();e.Handled=true;}
                if(e.Key==Key.Enter && nameInput.IsKeyboardFocused){CommitName(nameInput.Text);e.Handled=true;}
                return;
            }
            if(detail!=null && e.Key==Key.F2){EditName(detail);e.Handled=true;return;}
            if(page==SettingsPage)return;
            if(page==ProfilePage){
                if(RulePickerOpen){
                    if(e.Key==Key.Escape){CloseRulePicker();e.Handled=true;}
                    return;
                }
                if(e.Key==Key.Escape || (e.SystemKey==Key.Left && Keyboard.Modifiers==ModifierKeys.Alt)){
                    Navigate(SettingsPage);Btn("OpenProfiles").Focus();e.Handled=true;return;
                }
                if(e.Key==Key.S && Keyboard.Modifiers==ModifierKeys.Control){SaveProfiles();e.Handled=true;}
                if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){ChooseRule(null);e.Handled=true;}
                return;
            }
            if(PickerOpen){
                if(e.Key==Key.Escape){ClosePicker();e.Handled=true;}
                if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){pickerQuery.Focus();pickerQuery.SelectAll();e.Handled=true;}
                return;
            }
            if(EditingWidget){
                if(e.Key==Key.S && Keyboard.Modifiers==ModifierKeys.Control){SaveWidgetLayout();e.Handled=true;}
                if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){OpenPicker();e.Handled=true;}
                return;
            }
            if(e.Key==Key.Escape){if(detail!=null)Inspect(null);else search.Clear();e.Handled=true;}
            if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){Inspect(null);search.Focus();search.SelectAll();e.Handled=true;}
        };
        var host=Probe.Host;
        Label("Machine").Text=host.cpu+"    /    "+host.board;
        SetAccess(new string[0]);
        InitTable();InitTiles();InitHome();InitProfiles();InitNav();Rebuild(true);
        Btn("Reset").IsEnabled=Btn("Export").IsEnabled=false;
        engine.Publish=(sample,epoch,time,ms,notes)=>Dispatch(()=>{
            if(!closing && !engine.Paused && engine.Epoch==epoch)Receive(sample,time,ms,notes);
        });
        engine.Failed=error=>Dispatch(()=>{
            failed=true;State("采集停止","Warning");Label("Stats").Text="采集失败，请重启窗口";
            RefreshWidget();
            Btn("Pause").IsEnabled=Btn("Rate").IsEnabled=false;
            SetAccess(new[]{error});if(frames==0)Label("Empty").Text=Label("HomeMessage").Text=error;
        });
        engine.Closed=()=>Dispatch(()=>{finished=true;if(closing)win.Close();});
        win.ContentRendered+=(s,e)=>StartSampling();
        win.Closing+=(s,e)=>{
            if(finished || !started)return;
            e.Cancel=true;if(closing)return;closing=true;State("正在退出","Warning");
            engine.Stop();
            var timeout=new DispatcherTimer{Interval=TimeSpan.FromSeconds(6)};
            timeout.Tick+=(s2,e2)=>{timeout.Stop();if(!finished){finished=true;win.Close();}};timeout.Start();
        };
#if VALIDATE
        SetUpChecks();
#endif
    }
    bool started;
    void StartSampling(){
        if(started)return;
        started=true;engine.Start();
        WatchProfileFile();
    }
    void Dispatch(Action a){if(!win.Dispatcher.HasShutdownStarted)win.Dispatcher.BeginInvoke(a);}
    void SetAccess(string[] notes){
        var h=Probe.Host;
        var t=Label("Access");
        bool privileged=h.pawnInstalled && (h.admin || engine.Connected);
        var issues=new List<string>(notes);
        if(!String.IsNullOrEmpty(problem))issues.Add(problem);
        if(!h.admin && !engine.Connected)issues.Add("未连接本机采集器，部分 CPU 和主板数据不可用。");
        if(!h.pawnInstalled)issues.Add("未检测到 PawnIO 服务。");
        issues.AddRange(catalog.ProfileIssues);
        if(h.board==catalog.Profiles.Model && h.bios!=catalog.Profiles.Bios)issues.Add("BIOS 版本有变化，已停用特定主板映射。");
        t.Text=!privileged?"受限模式":issues.Count>0?"采集提示  ·  "+issues.Count:"本机采集";
        t.Foreground=Art.Ink(issues.Count>0?"Warning":"Success");
        t.ToolTip="适配 · CPU "+(catalog.HasCpuProfile?"14700KF":"通用")+"  /  主板 "+(catalog.HasBoardProfile?"Z790-A":"通用")+
            "  /  显卡 "+(catalog.HasGpuProfile?"4070 SUPER":"通用")+"\n"+HardwareProfiles.PathName+"\n"+
            "LibreHardwareMonitor "+h.libVersion+"  ·  BIOS "+h.bios+"\n"+
            (privileged?(engine.Connected?"独立采集器  ·  已安装 PawnIO":"管理员权限  ·  已安装 PawnIO"):"部分传感器不可用")+
            (issues.Count>0?"\n"+String.Join("\n",issues):"");
    }
    void State(string status,string color){
        Label("Status").Text=status;Find<System.Windows.Shapes.Ellipse>("Light").Fill=Art.Ink(color);
        UpdateTrayStatus(status);
    }
    void UpdateTrayStatus(string status){
        if(tray!=null){
            string tip="Sensorium · "+status;
            if(status=="监测中")tip+=" · "+catalog.Items.Count(m=>m.Current.HasValue)+" / "+catalog.Items.Count+" 项有效";
            if(tray.Text!=tip)tray.Text=tip;
        }
    }
    void Receive(Sample s,DateTime time,long ms,string[] notes) {
        last=time;frames++;lastDuration=ms;lastNotes=notes;
        bool changed=catalog.Update(s,ActiveSeconds);
        PresentFrame(changed || frames==1);
#if VALIDATE
        CheckFrame(s);
#endif
    }
    void PresentFrame(bool rebuild){
        if(rebuild){
            if(catalog.Items.Count>0){
                if(useDefaultPins && !catalog.LocalDefaults){
                    pins.Clear();pins.AddRange(catalog.Recommended().Select(m=>m.Id));
                }
                if(initialLayout && !EditingWidget)layout=WidgetLayout.ForCatalog(catalog);
                initialLayout=useDefaultPins=false;
            }
            widget.SetLayout(layout,catalog);
            string gpu=Probe.Host.gpu==null?"":Probe.Host.gpu.name;
            if(gpu=="" && catalog.Get(Catalog.GTemp)!=null)gpu=catalog.Get(Catalog.GTemp).Origin;
            var h=Probe.Host;
            Label("Machine").Text=h.cpu.Replace("Intel(R) Core(TM) ","").Replace("Intel(R) Core(TM)","").Trim()+
                (gpu.Length>0?"    /    "+gpu.Replace("NVIDIA GeForce ",""):"")+"    /    "+h.board;
            Label("Machine").ToolTip=h.cpu+"\n"+gpu+"\n"+h.board+"  ·  BIOS "+h.bios;
            Btn("Reset").IsEnabled=catalog.Items.Count>0;
            Rebuild(false);
            if(PickerOpen)FillPicker();
        }
        int count=catalog.Items.Count(m=>m.Current.HasValue);
        State(count>0?"监测中":"未获取读数",count>0?"Success":"Warning");
        Label("Stats").Text=count+" / "+catalog.Items.Count+" 项有效     ·     采集 "+lastDuration+" ms     ·     更新于 "+last.ToString("HH:mm:ss");
        SetAccess(lastNotes);RefreshValues();
    }
    void TogglePause() {
        if(failed || closing)return;
        bool pause=!engine.Paused;
        if(pause)active.Stop();else active.Start();
        engine.Pause(pause);
        ShowPause(pause);
    }
    void ShowPause(bool pause){
        Tool("Pause",pause?"play":"pause",pause?"继续":"暂停");
        Btn("Pause").ToolTip=pause?"继续采集":"暂停采集";
        State(pause?"已暂停":"正在刷新",pause?"Warning":"Success");
        RefreshWidget();
    }
    void ResetStats(){
        double now=ActiveSeconds;
        foreach(var m in catalog.Items){
            double? value=m.Current;
            m.Reset();m.Update(value,now);
        }
        RefreshValues();
    }
    static string Quote(string v){
        if(!String.IsNullOrWhiteSpace(v) && "=+-@".IndexOf(v.TrimStart()[0])>=0)v="'"+v;
        return "\""+v.Replace("\"","\"\"")+"\"";
    }
    static string Number(double? v){return v.HasValue?v.Value.ToString("0.######",System.Globalization.CultureInfo.InvariantCulture):"";}
    string Csv() {
        var b=new StringBuilder("本地采样时间,设备,类型,传感器,单位,当前值,最低值,最高值,平均值,有效样本,来源,通道,说明\r\n");
        foreach(var m in filtered)
            b.AppendLine(String.Join(",",Quote(last.ToString("yyyy-MM-dd HH:mm:ss.fff")),Quote(m.Device),Quote(m.Kind),Quote(m.Name),Quote(m.Unit),
                Number(m.Current),Number(m.Low),Number(m.High),Number(m.Average),m.Count.ToString(),Quote(m.Source),Quote(m.Id),Quote(m.Note)));
        return b.ToString();
    }
    void Export(){
        var dlg=new SaveFileDialog{Filter="CSV 文件 (*.csv)|*.csv",FileName="Sensorium-"+last.ToString("yyyyMMdd-HHmmss")+".csv",DefaultExt=".csv"};
        string snapshot=Csv();
        if(dlg.ShowDialog(win)==true){
            try{File.WriteAllText(dlg.FileName,snapshot,new UTF8Encoding(true));}
            catch(Exception ex){MessageBox.Show(win,ex.Message,"导出失败",MessageBoxButton.OK,MessageBoxImage.Warning);}
        }
    }
}

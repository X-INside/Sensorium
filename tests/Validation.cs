#if VALIDATE
using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Collections.Generic;

partial class Dashboard {
    bool passed;
    static string Output(string name){return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name);}
    readonly StringBuilder tests=new StringBuilder();
    void Test(bool ok,string test){
        tests.AppendLine((ok?"OK ":"FAIL ")+test);
        File.WriteAllText(Output("test.txt"),tests.ToString());
    }
    void SetUpChecks(){
        win.ShowInTaskbar=false;win.Opacity=0;win.ShowActivated=false;
        Test(Probe.Host.admin && Probe.Host.pawnInstalled,"admin + installed PawnIO "+Probe.Host.cpu+" "+Probe.Host.board);
        Test(win.Title=="Sensorium · 硬件监控" && typeof(Dashboard).Assembly.GetName().Name=="Sensorium","window and assembly names");
        var original=PreferenceLines();
        string old=Output("old-profile.txt"),current=Output("new-profile-"+Guid.NewGuid().ToString("N")+".txt");
        File.WriteAllLines(old,new[]{"interval=2","pin="+Catalog.GTemp,"pin="+Catalog.CTemp});
        LoadPreferences(current,old);
        Test(File.Exists(current) && File.Exists(old) && engine.Interval==2000 && pins.SequenceEqual(new[]{Catalog.GTemp,Catalog.CTemp}),"import ordered pins, rate and keep old preferences");
        File.WriteAllLines(current,new[]{"home=1","interval=5"});
        LoadPreferences(current,old);
        Test(pins.Count==0 && engine.Interval==5000,"existing empty dashboard wins over legacy settings");
        ApplySettings(original);
        var timeout=new DispatcherTimer{Interval=TimeSpan.FromSeconds(115)};
        timeout.Tick+=(s,e)=>{timeout.Stop();Test(false,"timeout "+Label("Stats").Text+" "+Label("Access").ToolTip);win.Close();};
        timeout.Start();
        var m=new Metric();
        m.Update(0,0);m.Update(2,1);m.Update(null,2);m.Update(7,62);
        Test(m.Timeline.Count==2 && m.Count==3 && m.Low==0 && m.High==7 && m.Average==3,"rolling timestamps, zero, null, sample mean");
        m.Reset();Test(m.Count==0 && m.Timeline.Count==0 && m.Current==null,"empty reset");
        var model=new Catalog();
        var example=new Sample();
        example.Put("LHM cache","NCT6798D","cache/nct6798d/temp/22","PECI_0_CAL","Temperature","°C",51);
        example.Put("NCT6798D PECI","NCT6798D",Catalog.B+"TCPU","CPU 主板读数","Temperature","°C",42);
        model.Update(example,1);
        var board=model.Get(Catalog.B+"TCPU");
        Test(board!=null && board.Current==42 && model.Items.Count==1,"board CPU separates direct 42 C from 51 C fan input");
        example.readings[1].value=null;
        model.Update(example,2);
        Test(board!=null && board.Current==null && board.Count==1 && board.High==42,"no mixed temperature fallback on missing sample");
    }
    void Shot(string name){
        win.UpdateLayout();
        var grid=Find<Grid>("Root");
        var bmp=new RenderTargetBitmap((int)grid.ActualWidth,(int)grid.ActualHeight,96,96,PixelFormats.Pbgra32);
        bmp.Render(grid);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
        using(var file=File.Create(Output(name+".png")))png.Save(file);
    }
    void Fire(Button b){b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    void HomeTests(){
        var original=PreferenceLines();
        Test(page==Home && nav.ContainsKey(WidgetPage) && nav.Count==2+Catalog.Devices.Length+Catalog.Groups.Length && liveCards.Count==12 && rows.Count==0,"home and widget navigation");
        Test(liveCards.All(card=>card.Value.Text==card.M.Text(card.M.Current,false)),"current card values");
        Test(Csv().Split('\n').Length==liveCards.Count+2,"home export includes pinned cards");
        ApplySettings(new[]{"interval=5","star=cache/nct6798d/temp/22","star=z790a-s/TCPU","star="+Catalog.GPower});
        Navigate(Home);
        Test(liveCards.Count==2 && pins[0]==Catalog.B+"TCPU" && engine.Interval==5000,"old favorites migrate once, preserve interval");
        MovePin(liveCards[0].M,liveCards[1].M);
        string check=Output("home-settings-test.txt");File.WriteAllLines(check,PreferenceLines(),Encoding.UTF8);
        ApplySettings(File.ReadLines(check));Rebuild(false);
        Test(liveCards[0].M.Id==Catalog.GPower && pins[1]==Catalog.B+"TCPU","reorder + preferences disk round trip");
        Fire(liveCards[0].Face);Test(detail.Id==Catalog.GPower,"card opens detail");
        Fire(Btn("DetailPin"));Fire(Btn("Dismiss"));Fire(liveCards[0].Pin);
        ApplySettings(PreferenceLines());Rebuild(false);
        Test(pins.Count==0 && liveCards.Count==0 && !Btn("Export").IsEnabled,"cleared dashboard remains empty across reload");
        Shot("empty");Fire(Btn("AddCards"));
        Test(options.Count==catalog.Items.Count,"picker covers all detected sensors");
        pickerQuery.Text="12vhpwr";
        Test(options.Count==3,"input channel search");
        foreach(var b in options.Values.ToArray())Fire(b);
        Test(PickerOpen && liveCards.Count==3 && pins.Distinct().Count()==3,"multiple cards from picker");
        Shot("picker-filtered");Fire(Btn("PickerDone"));search.Text="电流";
        Test(liveCards.Count==1 && liveCards[0].M.Kind==Catalog.Amp,"search pinned cards");
        Navigate(Catalog.Volt);
        var voltage=catalog.Get(Catalog.B+"VCPU");
        Fire(PinButton(voltage));Navigate(Home);
        Test(liveCards.Count==4 && liveCards.Last().M==voltage,"pin a sensor from category");
        var all=catalog.Items.Select(x=>"pin="+x.Id).ToArray();
        ApplySettings(all);Rebuild(true);win.UpdateLayout();
        Test(cards.Children.Count==catalog.Items.Count && cardScroll.ScrollableHeight>0,"all sensor cards fit in a scrollable panel");
        ApplySettings(original);Navigate(Home);
        Fire(Btn("AddCards"));Shot("picker");Fire(Btn("PickerClose"));
    }
    void CheckFrame(Sample s){
        var old=s.readings.FirstOrDefault(r=>r.id=="cache/nct6798d/temp/22");
        var direct=catalog.Get(Catalog.B+"TCPU");
        if(frames==1)File.WriteAllText(Output("board-temp.csv"),"time,old_slot22,direct_4f4\r\n");
        File.AppendAllText(Output("board-temp.csv"),last.ToString("HH:mm:ss.fff")+","+Number(old==null?null:old.value)+","+Number(direct==null?null:direct.Current)+"\r\n");
        if(frames==1){
            Test(catalog.Items.Count>0,"First live frame "+Label("Stats").Text+" "+Label("Machine").Text);
            Shot("startup");
        }
        if(frames==9){Shot("preview");HomeTests();}
        if(frames==64){
            Test(direct!=null && direct.Count>0 && direct.Source=="NCT6798D PECI" && catalog.Get("cache/nct6798d/temp/22")==null,"live board CPU via 0x4F4, samples "+(direct==null?0:direct.Count));
            Inspect(direct);Shot("board-cpu");Inspect(null);
            File.WriteAllText(Output("home.csv"),Csv(),Encoding.UTF8);
            Test(catalog.Items.Count>150,"channels "+catalog.Items.Count+" "+Label("Access").ToolTip);
            foreach(string k in new[]{Catalog.CTemp,Catalog.CPower,Catalog.C+"ia",Catalog.C+"max",Catalog.C+"vid-max",Catalog.C+"vid-mean",Catalog.C+"power/other",Catalog.B+"TVRM",Catalog.B+"VCPU",Catalog.GTemp,Catalog.GPower,Catalog.N+"temperature/2",Catalog.N+"temperature/3","/memory/dimm/1/temperature/0","disk/0/temp/0"}){
                var m=catalog.Get(k);Test(m!=null && m.Count>0,k+" "+(m==null?"missing":m.Count+" "+m.Text(m.Current)));
            }
            Test(catalog.Items.Count(m=>m.Id.StartsWith("gpu/0/input/") && m.Count>0)==7,"7 input channels");
            Test(catalog.Items.Count(m=>m.Id.EndsWith("/vid") && m.Count>0)==20,"20 physical VID");
            Test(catalog.Items.All(m=>m.Timeline.Count<64 && m.Timeline.Count>0 && m.Timeline.Last().Item1-m.Timeline.Peek().Item1<=60),"live 60s rolling window");
            Test(catalog.Items.Where(m=>m.Count>0).All(m=>m.Low<=m.Average && m.Average<=m.High),"statistics bounds");
            Shot("overview");
            Navigate(Catalog.Card);Test(filtered.All(m=>m.Device==Catalog.Card),"GPU filter");
            search.Text="12vhpwr";
            Test(filtered.Count==3 && rows.Count==3 && Csv().Split('\n').Length==5,"search in GPU filter, export filtered snapshot");Shot("rails");
            var c=catalog.Get(Catalog.CTemp)??catalog.Items.First();
            Navigate(Catalog.Cpu);search.Text="P-Core #2 VID";Test(rows.Count==1,"search through collapsed groups");
            Navigate(Catalog.Temp);var section=body.Children.OfType<Button>().LastOrDefault();
            int before=rows.Count;if(section!=null)Fire(section);
            Test(rows.Count>before,"expand nested group");if(section!=null)Fire(section);
            Navigate(Catalog.Volt);Shot("voltage");
            Navigate(Catalog.Power);Shot("power");
            Navigate(Home);Inspect(catalog.Get(Catalog.B+"VCPU")??c);Shot("detail");Fire(Btn("Dismiss"));
            Test(detail==null,"details closed");
            win.Width=984;win.Height=610;Shot("small");
            Fire(Btn("Pause"));Test(engine.Paused && !active.IsRunning,"paused");
            var resume=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1450)};
            resume.Tick+=(o,e)=>{
                resume.Stop();Test(frames==64,"no samples while paused");Fire(Btn("Reset"));
                Test(catalog.Items.All(m=>m.Count==(m.Current.HasValue?1:0) && m.Timeline.Count==1),"stats reset");
                Fire(Btn("Rate"));Test(engine.Interval==2000,"rate set to 2s");
                Fire(Btn("Pause"));
            };
            resume.Start();
        }
        if(frames==66){
            Test(!engine.Paused && catalog.Items.Any(m=>m.Count==3),"resumed, stats restarted");
            passed=!tests.ToString().Contains("FAIL ");
            win.Close();
        }
    }
}
#endif

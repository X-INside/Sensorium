using System;
using System.Linq;
using System.Drawing;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

partial class Dashboard {
    const string LoginKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static string LoginCommand { get{return "\""+Assembly.GetExecutingAssembly().Location+"\" --tray";} }
    Forms.NotifyIcon tray;
    Forms.ContextMenuStrip trayMenu;
    Forms.ToolStripMenuItem startupMenu,widgetMenu;
    Icon trayIcon;
    WindowState restoreState=WindowState.Normal;

    static bool LoginEnabled(){
        using(var key=Registry.CurrentUser.OpenSubKey(LoginKey)){
            return key!=null && String.Equals(key.GetValue("Sensorium") as string,LoginCommand,StringComparison.OrdinalIgnoreCase);
        }
    }
    void SyncLogin(){
        var toggle=Find<CheckBox>("SettingsLogin");
        try{
            bool enabled=LoginEnabled();
            toggle.IsChecked=startupMenu.Checked=enabled;
        }catch(Exception e){
            toggle.IsEnabled=startupMenu.Enabled=false;
            toggle.ToolTip="无法读取启动项 · "+e.Message;
        }
    }
    void SetLogin(bool enabled){
        try{
            using(var key=Registry.CurrentUser.CreateSubKey(LoginKey)){
                if(key.GetValue("Sensorium")!=null && !LoginEnabled())
                    throw new InvalidOperationException("已有其他路径的 Sensorium 启动项，请先检查该启动项。");
                if(enabled)key.SetValue("Sensorium",LoginCommand,RegistryValueKind.String);
                else key.DeleteValue("Sensorium",false);
            }
        }catch(Exception ex){
            problem="无法修改开机自启 · "+ex.Message;
            SetAccess(new string[0]);
            tray.ShowBalloonTip(3500,"Sensorium",problem,Forms.ToolTipIcon.Warning);
        }
        SyncLogin();
    }
    void InitTray(){
        using(var file=Assembly.GetExecutingAssembly().GetManifestResourceStream("Tray.ico"))
            trayIcon=new Icon(file,16,16);
        trayMenu=new Forms.ContextMenuStrip{Renderer=new TrayRenderer(),ShowCheckMargin=true,ShowImageMargin=false,
            Padding=new Forms.Padding(0,5,0,5),Font=new Font("Microsoft YaHei UI",10)};
        trayMenu.HandleCreated+=(s,e)=>{
            if(Environment.OSVersion.Version.Build<22000)return;
            int round=2;
            DwmSetWindowAttribute(trayMenu.Handle,WindowCorners,ref round,4);
        };
        trayMenu.Items.Add("打开 Sensorium",null,(s,e)=>ShowMain());
        widgetMenu=new Forms.ToolStripMenuItem("显示桌面小组件",null,(s,e)=>{
            widgetVisible.IsChecked=widgetVisible.IsChecked!=true;
            ApplyWidget();SaveWidget();
        });
        trayMenu.Items.Add(widgetMenu);
        startupMenu=new Forms.ToolStripMenuItem("开机自启",null,(s,e)=>SetLogin(!startupMenu.Checked));
        trayMenu.Items.Add(startupMenu);
        trayMenu.Items.Add(new Forms.ToolStripSeparator());
        trayMenu.Items.Add("退出 Sensorium",null,(s,e)=>win.Close());
        foreach(Forms.ToolStripItem item in trayMenu.Items){
            if(item is Forms.ToolStripMenuItem)item.Padding=new Forms.Padding(6,7,18,7);
        }
        trayMenu.Opening+=(s,e)=>{widgetMenu.Checked=widgetVisible.IsChecked==true;SyncLogin();};
        tray=new Forms.NotifyIcon{Icon=trayIcon,Text="Sensorium · 硬件监控",ContextMenuStrip=trayMenu};
        tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)ShowMain();};
        tray.Visible=true;
        var settingsToggle=Find<CheckBox>("SettingsLogin");
        settingsToggle.Click+=(s,e)=>SetLogin(settingsToggle.IsChecked==true);
        SyncLogin();
        win.StateChanged+=(s,e)=>{
            if(win.WindowState==WindowState.Minimized)win.Hide();
            else restoreState=win.WindowState;
        };
        win.Closed+=(s,e)=>DisposeTray();
    }
    void DisposeTray(){
        if(tray==null)return;
        tray.Visible=false;tray.Dispose();tray=null;
        trayMenu.Dispose();trayIcon.Dispose();
    }
    void ShowMain(){
        if(closing)return;
        if(win.WindowState==WindowState.Minimized)win.WindowState=restoreState;
        if(!win.IsVisible)win.Show();
        win.Activate();
    }
    void StartHidden(bool login){
        // Never call Show on the main window at logon, even for a single frame.
        if(login)widgetVisible.IsChecked=true;
        StartWidget();
        StartSampling();
    }

    // Signals can only activate or stop the current UI. A new version starts
    // itself at the caller's privilege level; the old app never loads its code.
    sealed class DesktopSession : IDisposable {
        readonly Mutex gate;
        readonly EventWaitHandle activate,reload,background;
        readonly string address;
        public DesktopSession():this(SensorWire.User){}
        internal DesktopSession(string scope){
            string prefix=@"Local\Sensorium."+scope+".";
            gate=new Mutex(false,prefix+"Instance");
            activate=new EventWaitHandle(false,EventResetMode.AutoReset,prefix+"Activate");
            reload=new EventWaitHandle(false,EventResetMode.AutoReset,prefix+"Reload");
            background=new EventWaitHandle(false,EventResetMode.ManualReset,prefix+"Background");
            address="Sensorium.Reload."+scope+"."+System.Diagnostics.Process.GetCurrentProcess().SessionId;
        }
        RegisteredWaitHandle showWait,updateWait;
        bool acquired,allowLegacy;
        bool Lock(int timeout){
            try{acquired=gate.WaitOne(timeout);}
            catch(AbandonedMutexException){acquired=true;}
            return acquired;
        }
        bool TakeOver(Dashboard ui){
            using(var pipe=ReloadPipe.Listen(address)){
                var incoming=pipe.WaitForConnectionAsync();
                background.Reset();
                reload.Set();
                // 2.0.x can only release its mutex. Starting in 2.1 the old UI
                // waits for our acknowledgement before releasing that mutex.
                // Leave the completion handle owned by its task. A legacy
                // shutdown can still have an outstanding connection operation.
                int result;
                try{result=WaitHandle.WaitAny(new WaitHandle[]{((IAsyncResult)incoming).AsyncWaitHandle,gate},7000);}
                catch(AbandonedMutexException){acquired=true;return false;}
                if(result==1){acquired=true;return allowLegacy;}
                if(result!=0)return false;
                incoming.GetAwaiter().GetResult();
                ReloadPipe.Receive(pipe,ui.RestoreHistory);
                return Lock(7000);
            }
        }
        public int Run(Application app,string[] args){
            bool login=args.Contains("--tray"),hidden=login;
            bool reloadRequested=args.Contains("--reload");
            allowLegacy=reloadRequested && args.Contains("--legacy-2.0");
            Dashboard ui;
            if(!Lock(0)){
                if(!reloadRequested){
                    if(!login)activate.Set();
                    return 0;
                }
                ui=new Dashboard();
                try{if(!TakeOver(ui))return 4;}
                catch(Exception){return 5;}
                if(!allowLegacy && ui.reloadSummary==null)return 5;
                hidden=background.WaitOne(0);
            }else{
                if(reloadRequested && !allowLegacy)return 5;
                ui=new Dashboard();
            }
            app.MainWindow=ui.win;
            app.ShutdownMode=ShutdownMode.OnMainWindowClose;
            try{
                ui.InitTray();
                ui.UpdateTrayStatus(ui.Label("Status").Text);
                if(ui.reloadSummary!=null && Console.IsOutputRedirected){
                    try{Console.WriteLine(ui.reloadSummary);}
                    catch(System.IO.IOException){} // The updater may have already exited.
                }
                if(args.Contains("--enable-startup"))ui.SetLogin(true);
                showWait=ThreadPool.RegisterWaitForSingleObject(activate,(o,t)=>ui.Dispatch(ui.ShowMain),null,Timeout.Infinite,false);
                updateWait=ThreadPool.RegisterWaitForSingleObject(reload,(o,t)=>ui.Dispatch(()=>{
                    if(ui.closing)return;
                    if(ui.profileDirty || ui.RulePickerOpen || (ui.draft!=null && !ui.draft.SameAs(ui.layout)) || ui.nameEditor.Visibility==Visibility.Visible || ui.PickerOpen){
                        ui.ShowMain();
                        ui.tray.ShowBalloonTip(4000,"Sensorium","请先保存或撤销正在进行的编辑，再更新界面。",Forms.ToolTipIcon.Info);
                        return;
                    }
                    if(!ui.win.IsVisible)background.Set();
                    try{
                        // This callback and Receive run on the same dispatcher.
                        // No sample can slip in between snapshot and shutdown.
                        ReloadPipe.Send(address,ui.SaveHistory());
                    }catch(Exception){
                        ui.tray.ShowBalloonTip(4000,"Sensorium","统计数据交接未完成，已保留当前界面和记录。",Forms.ToolTipIcon.Warning);
                        return;
                    }
                    ui.win.Close();
                }),null,Timeout.Infinite,false);
                if(hidden)ui.StartHidden(login);else ui.win.Show();
                app.Run();
                return 0;
            }finally{ui.DisposeTray();}
        }
        public void Dispose(){
            if(showWait!=null)showWait.Unregister(null);
            if(updateWait!=null)updateWait.Unregister(null);
            if(acquired)gate.ReleaseMutex();
            gate.Dispose();activate.Dispose();reload.Dispose();background.Dispose();
        }
    }
}

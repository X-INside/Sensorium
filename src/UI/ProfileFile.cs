using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Threading;

partial class Dashboard {
    string profileFileIssue;

    void InitProfileFile(){
        profileDisk=catalog.Profiles.DiskHash;
        Find<Hyperlink>("ProfileFileLink").Click+=(s,e)=>{
            e.Handled=true;
            try{
                // A missing file can be recreated from the last good rules, never from a draft.
                if(!File.Exists(profilePath)){
                    var active=catalog.Profiles.Warning==null?catalog.Profiles:HardwareProfiles.Defaults();
                    profileDisk=active.Commit(profilePath,"");
                    SetProfileFileIssue(null);
                }
                using(Process.Start(ProfileEditorCommand())){}
            }catch(Exception ex){ShowProfileFileError("无法打开配置文件 · "+ex.Message);}
        };
        Btn("CopyProfilePath").Click+=(s,e)=>{
            try{
                Clipboard.SetText(profilePath);
                profileNotice="已复制配置文件路径";
                RefreshProfiles();
            }catch(Exception ex){ShowProfileFileError("无法复制路径 · "+ex.Message);}
        };
        Btn("ProfileReload").Click+=(s,e)=>SyncProfileFile(true);
    }
    void ShowProfileFileError(string message){
        // A transient clipboard/editor error must not invalidate a valid draft.
        var status=Label("ProfileStatus");
        status.Text=message;status.ToolTip=message+"\n"+profilePath;
        status.Foreground=Art.Ink("Error");
    }
    ProcessStartInfo ProfileEditorCommand(){
        return new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+profilePath+"\""){
            UseShellExecute=false
        };
    }
    void WatchProfileFile(){
        // One small local file. Check its contents even when an editor preserves
        // the write time or replaces the file, and while sampling is paused.
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        timer.Tick+=(s,e)=>SyncProfileFile(false);
        win.Closed+=(s,e)=>timer.Stop();
        timer.Start();
    }
    void SetProfileFileIssue(string message,bool conflict=false){
        Btn("ProfileReload").Visibility=conflict?Visibility.Visible:Visibility.Collapsed;
        if(profileFileIssue==message)return;
        profileFileIssue=message;
        UpdateProfileNav();
        UpdateSettingsSummary();
        RefreshProfiles();
    }
    void SyncProfileFile(bool adopt){
        if(closing || failed || RulePickerOpen || PickerOpen || nameEditor.Visibility==Visibility.Visible)return;
        if(EditingWidget && (colors.IsOpen || fontPopup.IsOpen || System.Windows.Input.Mouse.Captured!=null))return;
        Catalog next;
        int retained;
        try{
            var disk=HardwareProfiles.ReadChanged(profilePath,adopt?null:profileDisk);
            if(disk==null){SetProfileFileIssue(null);return;}
            if(profileDirty && !adopt){
                SetProfileFileIssue("文件已在外部修改，草稿已保留。选择「采用文件」将放弃草稿。",true);
                return;
            }
            if(!catalog.HasSample){
                SetProfileFileIssue("配置已更改，等待首轮采样后应用");
                return;
            }
            next=catalog.Preview(disk);
            retained=catalog.Retained(next,true);
            profileDisk=disk.DiskHash;
        }catch(Exception ex){
            SetProfileFileIssue("未应用文件，沿用现有规则 · "+ex.Message);
            return;
        }
        UseProfile(next,"已同步配置文件",retained);
    }
    void UseProfile(Catalog next,string action,int retained){
        catalog=next;
        engine.Profiles=next.Profiles;
        profileDirty=false;
        profileError=profileFileIssue=null;
        profileNotice=action+"  ·  保留 "+retained+" 项统计";
        Btn("ProfileReload").Visibility=Visibility.Collapsed;
        proposed=next.Profiles;
        profileDoc=page==ProfilePage?proposed.Edit():null;
        UpdateProfileNav();
        var inspected=detail;
        PresentFrame(true);
        if(inspected!=null)Inspect(next.Get(inspected.Id));
        if(engine.Paused)ShowPause(true);
        if(page==ProfilePage)DrawProfiles(false);
    }
}

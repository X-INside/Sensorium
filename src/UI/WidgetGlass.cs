using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

// The layered widget needs a backdrop that works while inactive and click-through.
// Windows composes it behind the HWND, outside WPF's own opacity animation.
sealed class WidgetGlass {
    const int AccentPolicy=19, Acrylic=4, Disabled=0;
    const int WM_SETTINGCHANGE=0x1A, WM_THEMECHANGED=0x31A, WM_DWMCOMPOSITIONCHANGED=0x31E;
    [StructLayout(LayoutKind.Sequential)]
    struct Accent { public int State,Flags,Color,Animation; }
    [StructLayout(LayoutKind.Sequential)]
    struct Attribute { public int Name;public IntPtr Data;public int Size; }
    [DllImport("user32.dll")]
    static extern int SetWindowCompositionAttribute(IntPtr hwnd,ref Attribute attribute);
    const int CornerPreference=33,Round=2,Default=0;
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);

    readonly DesktopWidget owner;
    IntPtr hwnd;
    bool requested,suspended,pending;
    double plainShade,glassShade;
    public bool Active {get;private set;}
    public bool Unavailable {get;private set;}
    public event Action StatusChanged;

    public WidgetGlass(DesktopWidget widget){
        owner=widget;
        owner.SourceInitialized+=(s,e)=>{
            hwnd=new WindowInteropHelper(owner).Handle;
            HwndSource.FromHwnd(hwnd).AddHook(WindowMessage);
            Update(true);
        };
        owner.IsVisibleChanged+=(s,e)=>Update(false);
        owner.Closed+=(s,e)=>{hwnd=IntPtr.Zero;};
    }
    public void Configure(bool enabled,double shade,double tint){
        bool changed=requested!=enabled;
        requested=enabled;plainShade=shade;glassShade=tint;
        Update(changed);
    }
    public void Suspend(bool value){
        suspended=value;
        Update(false);
    }
    IntPtr WindowMessage(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled){
        if(!pending && (msg==WM_SETTINGCHANGE || msg==WM_THEMECHANGED || msg==WM_DWMCOMPOSITIONCHANGED)){
            pending=true;
            owner.Dispatcher.BeginInvoke(new Action(()=>{pending=false;Update(true);}));
        }
        return IntPtr.Zero;
    }
    static bool SystemAllowsGlass(){
        if(Environment.OSVersion.Version.Build<22000 || SystemParameters.HighContrast)return false;
        try{
            return Object.Equals(Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "EnableTransparency",1),1);
        }catch(System.Security.SecurityException){return false;}
        catch(UnauthorizedAccessException){return false;}
        catch(System.IO.IOException){return false;}
    }
    void Update(bool refresh){
        bool wasUnavailable=Unavailable;
        if(refresh)Unavailable=requested && !SystemAllowsGlass();
        if(hwnd!=IntPtr.Zero){
            bool enabled=requested && !Unavailable && owner.IsVisible && !suspended;
            if(enabled!=Active || (enabled && refresh)){
                bool ok=SetEffect(enabled);
                Active=enabled && ok;
                if(enabled && !ok)Unavailable=true;
            }
        }
        bool useGlass=requested && !Unavailable;
        owner.Panel.SetSurface(useGlass,useGlass?glassShade:plainShade);
        if(wasUnavailable!=Unavailable && StatusChanged!=null)StatusChanged();
    }
    bool SetEffect(bool on){
        // Accent policy is Windows-version dependent. Retain the original
        // transparent panel when the compositor declines this material.
        var policy=new Accent{State=on?Acrylic:Disabled,Color=on?0x20222222:0};
        var attr=new Attribute{Name=AccentPolicy,Size=Marshal.SizeOf(policy)};
        attr.Data=Marshal.AllocHGlobal(attr.Size);
        try{
            // Round the compositor material too. A WPF border alone only
            // rounds the foreground and leaves a square blur at each corner.
            int corners=on?Round:Default;
            DwmSetWindowAttribute(hwnd,CornerPreference,ref corners,sizeof(int));
            Marshal.StructureToPtr(policy,attr.Data,false);
            bool ok=SetWindowCompositionAttribute(hwnd,ref attr)!=0;
            if(!ok && on){
                corners=Default;
                DwmSetWindowAttribute(hwnd,CornerPreference,ref corners,sizeof(int));
            }
            return ok;
        }catch(EntryPointNotFoundException){return false;}
        catch(DllNotFoundException){return false;}
        finally{Marshal.FreeHGlobal(attr.Data);}
    }
}

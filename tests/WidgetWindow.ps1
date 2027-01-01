# Run in a fresh STA process on an interactive desktop. The dashboard stays
# invisible and sampling is disabled. Only move the test widget, never the pointer.
. "$PSScriptRoot\Offline.ps1" @args
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class WidgetHitTest {
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out int value,int size);
    [StructLayout(LayoutKind.Sequential)] public struct Pt {public int X,Y;}
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Pt p);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Pt p);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hwnd,int index);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
    [DllImport("gdi32.dll")] static extern int GetPixel(IntPtr dc,int x,int y);
    public static int TestRed(Pt p){
        var dc=GetDC(IntPtr.Zero);
        try{return GetPixel(dc,p.X,p.Y)&255;}
        finally{ReleaseDC(IntPtr.Zero,dc);}
    }
}
'@
function Wait-WidgetLayout([int]$ms){
    $loop=[Windows.Threading.DispatcherFrame]::new()
    $tick=[Windows.Threading.DispatcherTimer]::new()
    $tick.Interval=[TimeSpan]::FromMilliseconds($ms)
    $tick.add_Tick({$tick.Stop();$loop.Continue=$false})
    $tick.Start()
    [Windows.Threading.Dispatcher]::PushFrame($loop)
}
function Set-WidgetOption([string]$name,[bool]$value){
    $control=$window.FindName($name)
    $control.IsChecked=$value
    $control.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
}
function Test-WidgetFade([bool]$overlap){
    $point=[WidgetHitTest+Pt]::new()
    $scale=[Windows.Media.VisualTreeHelper]::GetDpi($widget)
    $stable=0
    for($attempt=0;$attempt -lt 18;$attempt++){
        if(![WidgetHitTest]::GetCursorPos([ref]$point)){throw 'Cannot test cursor position'}
        $x=$point.X/$scale.DpiScaleX
        $y=$point.Y/$scale.DpiScaleY
        $within=($x -ge $widget.Left -and $x -lt $widget.Left+$widget.ActualWidth -and
                 $y -ge $widget.Top -and $y -lt $widget.Top+$widget.ActualHeight)
        if($within -ne $overlap){
            if($overlap){$widget.Locate($x-80,$y-150)}
            else{$widget.Locate($(if($x -gt 360){12.0}else{420.0}),100.0)}
            $stable=0
        }
        Wait-WidgetLayout 90
        $expected=if($overlap){0.04}else{1.0}
        if([math]::Abs($widget.Opacity-$expected) -lt 0.01){$stable++}else{$stable=0}
        if($stable -ge 2){return}
    }
    throw "Expected widget opacity $expected, got $($widget.Opacity)"
}
function Test-WidgetHit([bool]$pass){
    $handle=[Windows.Interop.WindowInteropHelper]::new($widget).Handle
    $flags=[WidgetHitTest]::GetWindowLong($handle,-20)
    if(($flags -band 0x80088) -ne 0x80088 -or [bool]($flags -band 0x20) -ne $pass){throw "Widget flags $flags, pass $pass"}
    $center=$widget.PointToScreen([Windows.Point]::new(80,90))
    $point=[WidgetHitTest+Pt]::new()
    $point.X=$center.X
    $point.Y=$center.Y
    if(([WidgetHitTest]::WindowFromPoint($point) -eq $handle) -eq $pass){throw "Hit test did not follow pass-through = $pass"}
}
function Test-WidgetGlass {
    if($widget.Glass.Unavailable){
        if($widget.Glass.Active){throw 'Unavailable glass should stay off'}
        'PASS unavailable glass fallback (effect not measured)'
        return
    }
    # The only pixels read are above our own calibration card. No images are captured.
    $card=[Windows.Window]::new()
    $card.WindowStyle='None';$card.ResizeMode='NoResize'
    $card.Width=$widget.Width+32;$card.Height=$widget.Height+32
    $card.Left=100;$card.Top=125;$card.Background='White'
    $card.ShowActivated=$false;$card.ShowInTaskbar=$false;$card.Topmost=$true
    $pattern=[Windows.Controls.Canvas]::new()
    for($x=0;$x -lt $card.Width;$x+=16){
        $stripe=[Windows.Controls.Border]::new()
        $stripe.Width=8;$stripe.Height=$card.Height;$stripe.Background='Black'
        [Windows.Controls.Canvas]::SetLeft($stripe,$x)
        $null=$pattern.Children.Add($stripe)
    }
    $card.Content=$pattern
    function Read-TestPixel([int]$x,[int]$y){
        $pt=$widget.PointToScreen([Windows.Point]::new($x,$y))
        $p=[WidgetHitTest+Pt]::new()
        $p.X=$pt.X;$p.Y=$pt.Y
        $win=[Windows.Interop.WindowInteropHelper]::new($card).Handle
        if([WidgetHitTest]::WindowFromPoint($p) -ne $win){throw 'Calibration card obscured or click-through disabled'}
        [WidgetHitTest]::TestRed($p)
    }
    function Measure-TestStripes {
        $samples=68,76,84,92,100 | ForEach-Object {Read-TestPixel $_ 49}
        $bounds=$samples | Measure-Object -Minimum -Maximum
        $bounds.Maximum-$bounds.Minimum
    }
    try{
        Set-WidgetOption 'WidgetFade' $false
        Set-WidgetOption 'WidgetTop' $false
        $card.Show()
        $widget.Locate(116.0,141.0)
        Set-WidgetOption 'WidgetTop' $true
        $window.FindName('WidgetShade').Value=45
        Wait-WidgetLayout 260
        $startup=Measure-TestStripes
        if(!$widget.Glass.Active){throw 'Glass was not enabled on startup'}
        Set-WidgetOption 'WidgetGlass' $false
        $window.FindName('WidgetShade').Value=45
        Wait-WidgetLayout 240
        $plain=Measure-TestStripes
        Set-WidgetOption 'WidgetGlass' $true
        $window.FindName('WidgetShade').Value=45
        Wait-WidgetLayout 350
        $glass=Measure-TestStripes
        $corner=Read-TestPixel 1 1
        $card.Content=$null
        $card.Background='Red'
        Wait-WidgetLayout 180
        $red=Read-TestPixel 82 49
        $card.Background='Blue'
        Wait-WidgetLayout 180
        $blue=Read-TestPixel 82 49
        "Striped card contrast startup $startup, plain $plain, glass $glass. Red channel over red / blue $red / $blue. Black corner $corner"
        if(!$widget.Glass.Active -or $plain -lt 80 -or $startup -ge $plain*0.55 -or $glass -ge $plain*0.55 -or $red-$blue -lt 15){throw 'Backdrop was not blurred or was opaque'}
        if($corner -gt 15){throw 'Backdrop extended beyond rounded corners'}
        'PASS compositor blur and color response, corner clipping, click-through and switching'
    }finally{
        $card.Close()
        $widget.Locate($null,$null)
        Set-WidgetOption 'WidgetFade' $true
    }
}
$type.GetField('started',$bf).SetValue($ui,$true)
$type.GetField('finished',$bf).SetValue($ui,$true)
$window.Opacity=0
$window.ShowInTaskbar=$false
$window.ShowActivated=$false
$window.FindName('WidgetTop').IsChecked=$true
$window.FindName('WidgetThrough').IsChecked=$true
$window.FindName('WidgetFade').IsChecked=$true
$widget.Locate($null,$null)
try{
    $type.GetMethod('InitTray',$bf).Invoke($ui,$null)
    $tray=$type.GetField('tray',$bf).GetValue($ui)
    $window.FindName('WidgetVisible').IsChecked=$false
    $type.GetMethod('StartHidden',$bf).Invoke($ui,@($true))
    Wait-WidgetLayout 250
    if(!$tray.Visible -or $window.IsVisible -or [Windows.Interop.WindowInteropHelper]::new($window).Handle -ne [IntPtr]::Zero){throw 'Main window was created at login'}
    if(!$window.FindName('SettingsLogin') -or !$widget.IsVisible){throw 'Missing startup switch or widget'}
    'PASS hidden login, no main window handle, widget and tray available'
    $tray.ContextMenuStrip.Items[0].PerformClick()
    Wait-WidgetLayout 150
    if(!$window.IsVisible){throw 'Tray failed to open dashboard'}
    $mainHandle=[Windows.Interop.WindowInteropHelper]::new($window).Handle
    $material=0
    $corner=0
    $status=[WidgetHitTest]::DwmGetWindowAttribute($mainHandle,38,[ref]$material,4)
    $null=[WidgetHitTest]::DwmGetWindowAttribute($mainHandle,33,[ref]$corner,4)
    $mica=$type.GetField('micaActive',$bf).GetValue($ui)
    if($mica -and ($status -ne 0 -or $material -ne 2 -or $frame.Background.Color.A -ne 0)){throw 'Missing Mica backdrop'}
    if(!$mica -and $frame.Background.Color.A -ne 255){throw 'Missing solid window fallback'}
    "PASS window material: Mica=$mica; DWM backdrop=$material, corners=$corner"
    if(!$widget.IsVisible -or $widget.ShowInTaskbar -or $widget.Owner){throw 'Widget startup or ownership'}
    Test-WidgetHit $true
    Test-WidgetGlass
    $height=$widget.ActualHeight
    $width=$widget.ActualWidth
    Invoke-SidebarPage $widgetPage
    $window.FindName('LayoutSize').Value=22
    $window.FindName('LayoutGap').Value=8
    $window.FindName('LayoutBold').IsChecked=$true
    $window.FindName('LayoutOutline').Value=1.1
    Invoke-LayoutControl 'LayoutSave'
    "Requested $($widget.Width) x $($widget.Height) at $($widget.Left),$($widget.Top) from $width x $height"
    Wait-WidgetLayout 125
    "Actual $($widget.ActualWidth) x $($widget.ActualHeight) at $($widget.Left),$($widget.Top) work area $([Windows.SystemParameters]::WorkArea) panel $($widget.Panel.DesiredSize)"
    if($widget.ActualWidth -le $width -or $widget.ActualHeight -le $height -or
        ($widget.Left+$widget.ActualWidth) -gt [Windows.SystemParameters]::WorkArea.Right){throw 'Published typography sizing'}
    if(!$window.FindName('WidgetEditor').IsVisible){throw 'Editor closed on save'}
    Invoke-LayoutControl 'LayoutReset'
    Invoke-LayoutControl 'LayoutSave'
    Wait-WidgetLayout 100
    if($widget.ActualWidth -ne $width -or $widget.ActualHeight -ne $height){throw 'Restoring published typography failed'}
    $window.FindName('LayoutRows').Children[0].Child.Children[1].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    Invoke-LayoutControl 'LayoutSave'
    Wait-WidgetLayout 90
    if($widget.ActualHeight -ne $height-20){throw 'Visible widget failed to shrink'}
    Invoke-LayoutControl 'LayoutReset'
    Invoke-LayoutControl 'LayoutSave'
    Invoke-SidebarPage $homePage
    Wait-WidgetLayout 90
    if($widget.ActualHeight -ne $height){throw 'Visible widget failed to expand'}
    Test-WidgetHit $true
    $window.WindowState='Minimized'
    Wait-WidgetLayout 100
    if($window.IsVisible -or !$tray.Visible){throw 'Minimized dashboard did not hide to tray'}
    if(!$widget.IsVisible -or $widget.WindowState -eq 'Minimized'){throw 'Widget followed main window minimize'}
    Test-WidgetFade $true
    if($widget.Glass.Active){throw 'Glass still obscures the desktop after fade'}
    Test-WidgetFade $false
    if(!$widget.Glass.Unavailable -and !$widget.Glass.Active){throw 'Glass did not return after fade'}
    Set-WidgetOption 'WidgetThrough' $false
    Wait-WidgetLayout 80
    Test-WidgetHit $false
    Set-WidgetOption 'WidgetVisible' $false
    if($widget.IsVisible){throw 'Widget still visible'}
    Set-WidgetOption 'WidgetThrough' $true
    Set-WidgetOption 'WidgetVisible' $true
    Wait-WidgetLayout 80
    Test-WidgetHit $true
    if(!$widget.IsVisible){throw 'Widget was not shown again'}
    $tray.ContextMenuStrip.Items[1].PerformClick()
    if($widget.IsVisible){throw 'Tray failed to hide widget'}
    $tray.ContextMenuStrip.Items[1].PerformClick()
    $tray.ContextMenuStrip.Items[0].PerformClick()
    Wait-WidgetLayout 125
    if(!$widget.IsVisible -or !$window.IsVisible -or $window.WindowState -ne 'Normal'){throw 'Tray restore failed'}
    $window.WindowState='Minimized'
    Wait-WidgetLayout 75
    $tray.ContextMenuStrip.Items[$tray.ContextMenuStrip.Items.Count-1].PerformClick()
    if($tray.Visible -or $widget.IsVisible){throw 'Tray shutdown failed'}
    'PASS minimize to tray, restore, tray menu, hidden exit and cleanup'
} finally {
    if($type.GetField('tray',$bf).GetValue($ui)){$window.Close()}
    if([IO.File]::Exists($tempWidget)){[IO.File]::Delete($tempWidget)}
    if([IO.File]::Exists($tempLayout)){[IO.File]::Delete($tempLayout)}
}
if($widget.IsVisible){throw 'Widget outlived the application'}
'PASS widget startup, live sizing, native click-through, minimize, fade out/in, interactive mode, hide/show and shutdown'

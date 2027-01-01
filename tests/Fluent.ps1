# STA only. Replay real archived frames without starting another sampler or changing Windows settings.
. "$PSScriptRoot\Offline.ps1" @args
$ui=[Activator]::CreateInstance($type,$true)
$window=$type.GetField('win',$bf).GetValue($ui)
$frame=$window.FindName('Frame')
$catalog=$type.GetField('catalog',$bf).GetValue($ui)
$theme=$exe.GetType('Fluent',$true)
$apply=$theme.GetMethod('Apply',[Reflection.BindingFlags]'Static,NonPublic')
try{$window.FindName('SettingsLogin').IsChecked=$type.GetMethod('LoginEnabled',[Reflection.BindingFlags]'Static,NonPublic').Invoke($null,$null)}
catch [System.Security.SecurityException]{$window.FindName('SettingsLogin').IsEnabled=$false}
$recorded=Get-ChildItem -LiteralPath "$root\bin\Check" -Directory -Filter 'Channels-*' | Sort-Object Name -Descending | Select-Object -First 1
if(!$recorded){throw 'Missing offline channel capture'}
$null=$catalog.Update($sample,0)
foreach($m in $catalog.Items){$m.Reset()}
$groups=Import-Csv -LiteralPath "$($recorded.FullName)\channels.csv" -Encoding UTF8 | Group-Object frame
foreach($group in $groups){
    $batch=[Activator]::CreateInstance($st,$true)
    foreach($row in $group.Group){
        $v=if($row.value -ne ''){[double]$row.value}else{$null}
        $dev=$catalog.Get($row.id)
        $batch.Put($row.source,[string]$dev.Origin,$row.id,$row.label,'',$row.unit,$v)
    }
    $type.GetField('elapsedBeforeReload',$bf).SetValue($ui,[double]$group.Name)
    $type.GetMethod('Receive',$bf).Invoke($ui,@($batch,$stamp.AddSeconds([int]$group.Name),[long]0,[string[]]@()))
}
$window.FindName('Status').Text='离线回放'
$window.FindName('Access').Text='历史样本'
$window.FindName('Access').Foreground=$window.FindName('Stats').Foreground
$window.FindName('Stats').Text="$($groups.Count) 帧  /  $($catalog.Items.Count) 项"
$expected=$catalog.Get('z790a-s/TCPU').Count
$ink=$window.FindName('Heading')
foreach($mode in 'dark','light'){
    $apply.Invoke($null,@($mode -eq 'light'))
    Invoke-SidebarPage $homePage
    Save-DashboardPreview "fluent-$mode.png"
    if($mode -eq 'dark'){$dark=$ink.Foreground.ToString()}
    elseif($dark -eq $ink.Foreground.ToString()){throw 'Palette did not change'}
    Invoke-LayoutControl 'AddCards'
    Save-DashboardPreview "picker-$mode.png"
    Invoke-LayoutControl 'PickerClose'
    Invoke-SidebarPage $widgetPage
    Save-DashboardPreview "settings-$mode.png"
    $device=$exe.GetType('Catalog').GetField('Cpu').GetRawConstantValue()
    Invoke-SidebarPage $device
    Save-DashboardPreview "table-$mode.png"
    $type.GetMethod('Inspect',$bf).Invoke($ui,@($catalog.Get('i7-14700kf/power/pkg')))
    Save-DashboardPreview "detail-$mode.png"
    Invoke-LayoutControl 'Dismiss'
}
$theme.GetMethod('ReadSystem').Invoke($null,$null)
Invoke-SidebarPage $homePage
Save-WidgetPreview $frame ([Windows.Size]::new(984,600)) 'compact.png'
if(!$type.GetField('compact',$bf).GetValue($ui)){throw 'Expected compact navigation'}
Invoke-LayoutControl 'PaneToggle'
if($type.GetField('compact',$bf).GetValue($ui)){throw 'Navigation did not expand'}
Invoke-SidebarPage $widgetPage
Save-WidgetPreview $frame ([Windows.Size]::new(984,600)) 'expanded.png'
if($catalog.Get('z790a-s/TCPU').Count -ne $expected){throw 'Style change reset statistics'}
'PASS live theme switching, desktop and compact navigation, archived curves, sensor picker, details and widget page'

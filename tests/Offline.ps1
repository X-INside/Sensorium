$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$release=Join-Path $root 'bin\Release'
if($args -contains '-Preview'){$release=Join-Path $root 'bin\Preview'}
$out=Join-Path $root 'bin\Offline'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$here=Join-Path $root 'archive\SensorProbe\checks\Live\live.csv'
if(!(Test-Path -LiteralPath $here)){throw 'The local independent sample archive is required for this offline test.'}
$env:PSModulePath="$PSHOME\Modules;"+$env:PSModulePath
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase,System.Xaml
$lib=[Reflection.Assembly]::LoadFrom((Join-Path $release 'lib\LibreHardwareMonitorLib.dll'))
$exe=[Reflection.Assembly]::LoadFrom((Join-Path $release 'Sensorium.exe'))
$bf=[Reflection.BindingFlags]'Instance,Public,NonPublic'
$probe=$exe.GetType('Probe',$true)
$probe.GetMethod('Identify').Invoke($null,$null)
$app=[Windows.Application]::new()
$type=$exe.GetType('Dashboard',$true)
$ui=[Activator]::CreateInstance($type,$true)
$window=$type.GetField('win',$bf).GetValue($ui)
if($window.Title -ne 'Sensorium · 硬件监控' -or $exe.GetName().Name -ne 'Sensorium'){throw 'Branding mismatch'}
$profile=$type.GetMethod('PreferenceLines',$bf).Invoke($ui,$null)
$old=Join-Path $out 'legacy.txt'
$file=[IO.Path]::Combine($out,([guid]::NewGuid().ToString()+'.test'))
[IO.File]::WriteAllLines($old,[string[]]@('interval=2','pin=gpu/0/temp','pin=z790a-s/TCPU'))
$type.GetMethod('LoadPreferences',$bf).Invoke($ui,[object[]]@([string]$file,[string]$old))
if(([IO.File]::ReadAllLines($file) -join ',') -ne 'interval=2,home=1,pin=gpu/0/temp,pin=z790a-s/TCPU'){throw 'Legacy settings migration failed'}
[IO.File]::WriteAllLines($file,[string[]]@('interval=5','home=1'))
$type.GetMethod('LoadPreferences',$bf).Invoke($ui,[object[]]@([string]$file,[string]$old))
if(($type.GetMethod('PreferenceLines',$bf).Invoke($ui,$null) -join ',') -ne 'interval=5,home=1'){throw 'Existing profile was overwritten'}
$arguments=[object[]]::new(1)
$arguments[0]=[string[]]$profile
$type.GetMethod('ApplySettings',$bf).Invoke($ui,$arguments)
$st=$exe.GetType('Sample',$true)
$sample=[Activator]::CreateInstance($st,$true)
$put=$st.GetMethod('Put')
$data=Import-Csv -LiteralPath $here -Encoding UTF8
foreach($line in $data) {
    $v=$null
    if($line.当前值 -ne ''){$v=[double]::Parse($line.当前值,[Globalization.CultureInfo]::InvariantCulture)}
    $device=[string]$line.设备
    if($line.通道 -match '^disk/([012])/temp/'){
        # Restore the physical device field omitted by the original CSV export.
        $disk=[int]$Matches[1]
        $letter=@('C:','E:','F:')[$disk]
        $model=($line.传感器 -replace '^硬盘 [0-9]+ · ','') -replace ' · #[0-9]+$',''
        $device="Disk $disk ($letter) · $model"
    }
    $put.Invoke($sample,[object[]]@([string]$line.来源,$device,[string]$line.通道,[string]$line.传感器,[string]$line.类型,[string]$line.单位,$v))
}
$stamp=[datetime]::Parse($data[0].本地采样时间)
$type.GetMethod('Receive',$bf).Invoke($ui,[object[]]@($sample,$stamp,[long]0,[string[]]@()))
$cards=$type.GetField('liveCards',$bf).GetValue($ui)
$ordered=@($cards | ForEach-Object { $_.M.Id })
$expected=@($profile | Where-Object { $_.StartsWith('pin=') } | ForEach-Object { $_.Substring(4) })
if(($ordered -join ',') -ne ($expected -join ',')){throw 'Card IDs do not match profile'}
$items=$type.GetField('catalog',$bf).GetValue($ui).Items.Count
if($items -ne $data.Count){throw "Expected $($data.Count), received $items"}
$window.FindName('Status').Text='离线自检'
$window.FindName('Stats').Text='历史样本 · 仅用于界面测试'
$frame=$window.FindName('Frame')
$size=[Windows.Size]::new(1270,860)
function Save-DashboardPreview([string]$name){
    $frame.Measure($size)
    $frame.Arrange([Windows.Rect]::new($size))
    $frame.UpdateLayout()
    $bmp=[Windows.Media.Imaging.RenderTargetBitmap]::new(1270,860,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($frame)
    $png=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $stream=[IO.File]::Create((Join-Path $out $name))
    try{$png.Save($stream)}finally{$stream.Dispose()}
}
Save-DashboardPreview 'home.png'
$catalog=$type.GetField('catalog',$bf).GetValue($ui)
$widget=$type.GetField('widget',$bf).GetValue($ui)
$panelType=$widget.Panel.GetType()
$layoutType=$exe.GetType('WidgetLayout',$true)
$preset=$layoutType.GetMethod('Default').Invoke($null,$null)
$type.GetField('layout',$bf).SetValue($ui,$preset)
$widget.SetLayout($preset,$catalog)
$widgetRows=$panelType.GetField('rows',$bf).GetValue($widget.Panel)
function Save-WidgetPreview([Windows.FrameworkElement]$element,[Windows.Size]$dims,[string]$name){
    $element.Measure($dims)
    $element.Arrange([Windows.Rect]::new($dims))
    $element.UpdateLayout()
    $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new($dims.Width,$dims.Height,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($element)
    $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream=[IO.File]::Create((Join-Path $out $name))
    try{$encoder.Save($stream)}finally{$stream.Dispose()}
}
$widget.Refresh($catalog,$false,$false,$false)
Save-WidgetPreview $widget.Content ([Windows.Size]::new($widget.Width,$widget.Height)) 'widget.png'
if($widgetRows[10].Value.ActualWidth -lt 30 -or $widgetRows[1].Value.ActualWidth -lt 30){throw 'First-frame clipping of fan speed or Vcore'}
if($window.FindName('WidgetOptions') -or $window.FindName('WidgetButton')){throw 'Duplicate widget popup in title bar'}
# Labels may be repeated (CPU) or user-edited. Check both the channel and its display.
$fanPath='/lpc/nct6798d/0/fan/'
$ids=@('z790a-s/TCPU','z790a-s/VCPU','cache/nct6798d/temp/13','z790a-s/TVRM',
    '/gpu-nvidia/0/temperature/2','/gpu-nvidia/0/temperature/3','/memory/dimm/3/temperature/0',
    'disk/1/temp/0','disk/1/temp/2','disk/2/temp/2')+@(6,1,0,2,3,4,5 | ForEach-Object {"$fanPath$_"})
$captions='CPU','CPU 核心','PCH','VRM','GPU Hotspot','GPU 显存','DIMM4','ZHITAI 1','ZHITAI 2','Lexar','Pump','CPU','#1 VK','#2 Core','#3 Top','#4 HUB','#5 End'
$accents=@{0='FFFF00';1='FFFF80';9='FF8080';10='00FFFF';16='FE924F'}
if($widgetRows.Count -ne $ids.Count){throw 'Desktop row count'}
for($i=0;$i -lt $ids.Count;$i++){
    $wr=$widgetRows[$i]
    $m=$catalog.Get($ids[$i])
    $caption=if($m.CustomName){$m.CustomName}else{$captions[$i]}
    $color=if($accents.ContainsKey($i)){$accents[$i]}else{'FFFFFF'}
    $format=if($m.Unit -eq 'V'){'0.000'}else{'0'}
    $reading=if($null -eq $m.Current){'—'}else{$m.Current.ToString($format,[Globalization.CultureInfo]::InvariantCulture)}
    if(!$m -or $wr.Item.Id -cne $ids[$i] -or $wr.Item.Caption -cne $captions[$i] -or $wr.Label.Text -cne $caption -or
        $wr.Value.Text -cne $reading -or $wr.Unit.Text -cne $m.Unit -or $wr.Value.Foreground.ToString() -cne "#FF$color" -or
        $wr.Label.Foreground.ToString() -cne "#FF$color" -or $wr.Label.ActualWidth -lt 60 -or $wr.Unit.ActualWidth -lt 20){
        throw "Desktop row $i $($wr.Item.Id) $($wr.Label.Text) $($wr.Value.Text) $($wr.Unit.Text)"
    }
}
$edge=[Activator]::CreateInstance($exe.GetType('Catalog'),$true)
$oneFrame=[Activator]::CreateInstance($st,$true)
$oneFrame.Put('LHM','Board',$ids[11],'CPU','Fan','RPM',0.0)
$oneFrame.Put('CPU','CPU','i7-14700kf/package','Package','Temperature','°C',82.0)
$null=$edge.Update($oneFrame,0)
$widget.Refresh($edge,$false,$false,$false)
if($widgetRows[11].Value.Text -cne '0' -or $widgetRows[0].Value.Text -cne '—'){throw 'Stopped fan or missing board CPU was replaced'}
$widget.Refresh($edge,$false,$true,$false)
if($widgetRows[11].Value.Text -cne '—'){throw 'Stale widget reading after failure'}
$widget.Refresh($catalog,$false,$false,$false)
# Exercise the widget profile in isolation. Never write to the installed app's files.
$tempWidget=Join-Path $out ([guid]::NewGuid().ToString()+'.widget')
$type.GetField('widgetPath',$bf).SetValue($ui,$tempWidget)
$window.FindName('WidgetVisible').IsChecked=$true
$window.FindName('WidgetGlass').IsChecked=$false
$type.GetMethod('ApplyWidget',$bf).Invoke($ui,$null)
$window.FindName('WidgetShade').Value=100
$window.FindName('WidgetGlass').IsChecked=$true
$type.GetMethod('ApplyWidget',$bf).Invoke($ui,$null)
$window.FindName('WidgetTop').IsChecked=$false
$window.FindName('WidgetThrough').IsChecked=$false
$window.FindName('WidgetShade').Value=60
$widget.Locate(73.0,87.0)
$type.GetMethod('SaveWidget',$bf).Invoke($ui,$null)
$window.FindName('WidgetTop').IsChecked=$true
$window.FindName('WidgetThrough').IsChecked=$true
$window.FindName('WidgetShade').Value=95
$widget.Locate(-5000.0,-5000.0)
if($widget.Left -lt 0 -or $widget.Top -lt 0){throw 'Widget moved off the primary display'}
$type.GetMethod('LoadWidget',$bf).Invoke($ui,$null)
$type.GetMethod('ApplyWidget',$bf).Invoke($ui,$null)
if($widget.Topmost -or $window.FindName('WidgetThrough').IsChecked -or $widget.Content.Background.Opacity -ne 0.6 -or
    $widget.Left -ne 73 -or $widget.Top -ne 87){throw 'Widget profile did not persist'}
if(!$widget.Glass.Unavailable){
    $window.FindName('WidgetGlass').IsChecked=$false
    $type.GetMethod('ApplyWidget',$bf).Invoke($ui,$null)
    if($window.FindName('WidgetShade').Value -ne 100){throw 'Plain opacity overwritten by acrylic tint'}
    $window.FindName('WidgetGlass').IsChecked=$true
    $type.GetMethod('ApplyWidget',$bf).Invoke($ui,$null)
    if($window.FindName('WidgetShade').Value -ne 60){throw 'Acrylic tint lost'}
}
[IO.File]::Delete($tempWidget)
# Editor uses a private working copy. Save only to an isolated file.
function Invoke-LayoutControl([string]$name) {
    $window.FindName($name).RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
}
$widgetPage='桌面小组件'
$homePage='主页'
function Invoke-SidebarPage([string]$name) {
    $target=$type.GetField('nav',$bf).GetValue($ui)[$name]
    if(!$target){throw "Missing sidebar entry $name"}
    $target.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
}
$tempLayout=Join-Path $out ([guid]::NewGuid().ToString()+'.layout')
$type.GetField('layoutPath',$bf).SetValue($ui,$tempLayout)
$checkpoint=$type.GetMethod('PreferenceLines',$bf).Invoke($ui,$null) -join ','
Invoke-SidebarPage $widgetPage
if($window.FindName('WidgetEditor').Visibility -ne 'Visible' -or $window.FindName('MonitorPage').Visibility -ne 'Collapsed' -or
   $type.GetField('page',$bf).GetValue($ui) -ne $widgetPage){throw 'Widget settings did not replace monitor content'}
Save-WidgetPreview $frame ([Windows.Size]::new(984,600)) 'widget-compact.png'
Save-DashboardPreview 'widget-editor.png'
$draft=$type.GetField('draft',$bf).GetValue($ui)
$preview=$type.GetField('preview',$bf).GetValue($ui)
if($draft.Items.Count -ne 17 -or $draft.Items[0] -eq $preset.Items[0]){throw 'Editor must use a deep copy'}
$fontQuery=$window.FindName('FontQuery')
$fontButtons=$window.FindName('FontList').Children
$type.GetMethod('FillWidgetFonts',$bf).Invoke($ui,$null)
Save-WidgetPreview $window.FindName('WidgetFontPopup').Child ([Windows.Size]::new(332,350)) 'widget-fonts.png'
$fontQuery.Text='微软雅黑'
if(!($fontButtons | Where-Object {$_.Tag.Source -eq 'Microsoft YaHei'})){throw 'Chinese font search failed'}
$fontQuery.Text='cOnSoLaS'
if($fontButtons[0].Tag.Source -ne 'Consolas'){throw 'Font search failed'}
$fontButtons[0].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
$window.FindName('LayoutSize').Value=18
$window.FindName('LayoutBold').IsChecked=$true
$window.FindName('LayoutGap').Value=0
$beforeGap=$panelType.GetField('rows',$bf).GetValue($preview)[0].Face.Height
$window.FindName('LayoutGap').Value=6
$fontRows=$panelType.GetField('rows',$bf).GetValue($preview)
if($draft.FontName -cne 'Consolas' -or $draft.FontSize -ne 18 -or !$draft.Bold -or $draft.LineGap -ne 6 -or
    $fontRows[0].Face.Height -ne ($beforeGap+6) -or $widgetRows[0].Value.FontSize -ne 14){throw 'Font/spacing preview or live isolation'}
foreach($row in $fontRows){
    if($row.Value.FontSize -ne 18 -or $row.Label.FontFamily.Source -notlike 'Consolas*' -or $row.Unit.FontWeight -ne [Windows.FontWeights]::Bold -or
       $row.Value.FontWeight -ne [Windows.FontWeights]::Bold -or $row.Label.FontWeight -ne [Windows.FontWeights]::Bold){throw 'Font not applied to all readings'}
}
Save-DashboardPreview 'widget-typography.png'
Invoke-SidebarPage $homePage
if($window.FindName('MonitorPage').Visibility -ne 'Visible' -or $window.FindName('WidgetEditor').Visibility -ne 'Collapsed' -or
   $type.GetField('widgetNavStatus',$bf).GetValue($ui).Text -ne '未保存'){throw 'Lost pending widget indicator'}
Invoke-LayoutControl 'AddCards'
if($window.FindName('PickerTitle').Text -ne '添加卡片'){throw 'Home picker targeted the widget draft'}
Invoke-LayoutControl 'PickerClose'
Invoke-SidebarPage '温度'
Invoke-SidebarPage $widgetPage
if($type.GetField('draft',$bf).GetValue($ui) -ne $draft -or $window.FindName('LayoutSize').Value -ne 18 -or
   $window.FindName('LayoutGap').Value -ne 6 -or !$window.FindName('LayoutCancel').IsEnabled){throw 'Navigation lost widget draft'}
$window.FindName('LayoutSize').Value=32
$window.FindName('LayoutGap').Value=20
$preview.Measure([Windows.Size]::new([double]::PositiveInfinity,[double]::PositiveInfinity))
if($preview.DesiredSize.Height -gt [Windows.SystemParameters]::WorkArea.Height -or
   $preview.DesiredSize.Height -lt 1000 -or $preview.DesiredSize.Width -lt 300){throw "Invalid max-font size $($preview.DesiredSize)"}
Save-WidgetPreview $preview $preview.DesiredSize 'widget-large.png'
foreach($row in $panelType.GetField('rows',$bf).GetValue($preview)){
    if($row.Value.ActualHeight -gt $row.Face.ActualHeight -or $row.Unit.ActualWidth -le 0 -or
       $row.Value.ActualWidth -lt 24 -or $row.Label.ActualWidth -lt 64){throw "Bad max-size widget row $($row.Item.Id)"}
}
Invoke-LayoutControl 'LayoutCancel'
if($window.FindName('WidgetEditor').Visibility -ne 'Visible' -or $window.FindName('LayoutCancel').IsEnabled -or
   $type.GetField('widgetNavStatus',$bf).GetValue($ui).Text -ne '17'){throw 'Undo did not restore saved layout in place'}
$draft=$type.GetField('draft',$bf).GetValue($ui)
if($draft.FontName -cne 'Segoe UI' -or $draft.FontSize -ne 14 -or $draft.Bold -or $draft.LineGap -ne 1){throw 'Cancel changed typography'}
function Invoke-WidgetDrag([int]$index,[double]$change,[bool]$cancel){
    $frame.UpdateLayout()
    $grip=$window.FindName('LayoutRows').Children[$index].Child.Children[0]
    $grip.RaiseEvent([Windows.Controls.Primitives.DragStartedEventArgs]::new(15.0,18.0))
    $grip.RaiseEvent([Windows.Controls.Primitives.DragDeltaEventArgs]::new(0.0,$change))
    $grip.RaiseEvent([Windows.Controls.Primitives.DragCompletedEventArgs]::new(0.0,$change,$cancel))
}
Invoke-WidgetDrag 0 105 $true
if($draft.Items[0].Id -ne $ids[0]){throw 'Cancelled drag changed order'}
Invoke-WidgetDrag 0 105 $false
if($draft.Items[2].Id -ne $ids[0]){throw 'Drag down failed'}
Invoke-WidgetDrag 2 -110 $false
if($draft.Items[0].Id -ne $ids[0]){throw 'Drag up failed'}
$chip=[Windows.Controls.Border]::new()
$type.GetMethod('PrepareWidgetColor',$bf).Invoke($ui,@($draft.Items[0],$false,$chip))
$window.FindName('ColorHex').Text='#83E1BA'
Save-WidgetPreview $window.FindName('ColorPopup').Child ([Windows.Size]::new(258,275)) 'widget-colors.png'
$window.FindName('ColorHex').Text='xxx'
if($draft.Items[0].TextColor -cne '83E1BA' -or $window.FindName('ColorDone').IsEnabled){throw 'Invalid color accepted'}
$type.GetMethod('PrepareWidgetColor',$bf).Invoke($ui,@($draft.Items[0],$true,$chip))
$rgb=$type.GetField('rgb',$bf).GetValue($ui)
$rgb[0].Value=221
$rgb[1].Value=17
$rgb[2].Value=238
$window.FindName('LayoutBlur').Value=8
$previewRows=$panelType.GetField('rows',$bf).GetValue($preview)
if($draft.Items[0].ShadowColor -cne 'DD11EE' -or $previewRows[0].Face.Effect.Color.ToString() -cne '#FFDD11EE' -or
   $previewRows[0].Label.Foreground.ToString() -cne '#FF83E1BA' -or $previewRows[16].Face.Effect.BlurRadius -ne 8 -or
   $widgetRows[0].Face.Effect.BlurRadius -eq 8 -or $previewRows[11].Item.ShadowColor -ne '000000'){throw 'Incorrect color or shadow preview'}
$window.FindName('LayoutBlur').Value=0
if($null -ne $previewRows[0].Face.Effect){throw 'Zero blur should remove text shadow'}
Save-DashboardPreview 'widget-no-outline.png'
$window.FindName('LayoutOutline').Value=1.2
Save-DashboardPreview 'widget-outline.png'
if($draft.OutlineTenths -ne 12 -or $previewRows[0].Face.Effect -or
    $window.FindName('LayoutOutlineValue').Text -ne '1.2 px'){throw 'Outline requires a nonzero shadow'}
$stroke=$previewRows[0].Face.GetType().GetField('pen',$bf).GetValue($previewRows[0].Face)
if($stroke.Thickness -ne 2.4 -or $stroke.Brush.ToString() -ne '#FFDD11EE'){throw 'Stroke not applied to correct row'}
$paths=$previewRows[0].Face.GetType().GetField('paths',$bf).GetValue($previewRows[0].Face)
if(@($paths|Where-Object {$_ -and !$_.IsEmpty()}).Count -ne 3){throw 'Expected outlines on label, reading and unit'}
$priorPath=$paths[1]
$preview.Refresh($edge,$false,$false,$false)
Save-DashboardPreview 'widget-outline-missing.png'
if($paths[1] -eq $priorPath){throw 'Outline did not follow changed reading'}
$preview.Refresh($catalog,$false,$false,$false)
Invoke-LayoutControl 'LayoutCancel'
if($widgetRows[0].Item.TextColor -ne 'FFFF00' -or [IO.File]::Exists($tempLayout)){throw 'Cancel altered live layout'}
Invoke-LayoutControl 'LayoutAdd'
$window.FindName('PickerQuery').Text='CPU 封装'
$pickerItems=$type.GetField('options',$bf).GetValue($ui)
$newId='i7-14700kf/power/pkg'
if(!$pickerItems.ContainsKey($newId)){throw 'Widget picker search failed'}
$pickerItems[$newId].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
Invoke-LayoutControl 'PickerDone'
$draft=$type.GetField('draft',$bf).GetValue($ui)
if($draft.Items.Count -ne 18 -or $draft.Items[17].Unit -ne 'W'){throw 'Adding a wattage channel failed'}
$draft.Move($draft.Items[17],0)
$draft.Move($draft.Items[2],18)
$type.GetMethod('BuildWidgetEditor',$bf).Invoke($ui,$null)
$window.FindName('LayoutRows').Children[2].Child.Children[1].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
if($draft.Items.Count -ne 17 -or $draft.Items[0].Id -ne $newId -or $draft.Items[16].Id -ne $ids[1] -or $draft.Find($ids[2])){throw 'Move/remove selected wrong channel'}
$type.GetMethod('PrepareWidgetColor',$bf).Invoke($ui,@($draft.Items[0],$false,$chip))
$window.FindName('ColorHex').Text='abcdef'
$type.GetMethod('PrepareWidgetColor',$bf).Invoke($ui,@($draft.Items[0],$true,$chip))
$window.FindName('ColorHex').Text='#332211'
$window.FindName('LayoutBlur').Value=5
$fontQuery.Text='Microsoft YaHei UI'
$fontButtons[0].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
$window.FindName('LayoutSize').Value=22
$window.FindName('LayoutBold').IsChecked=$true
$window.FindName('LayoutGap').Value=9
$window.FindName('LayoutOutline').Value=0.7
$scroll=$window.FindName('LayoutScroll')
$frame.UpdateLayout()
$scroll.ScrollToVerticalOffset(104)
$frame.UpdateLayout()
$offset=$scroll.VerticalOffset
$activeRow=$window.FindName('LayoutRows').Children[0]
Invoke-LayoutControl 'LayoutSave'
$frame.UpdateLayout()
if($window.FindName('WidgetEditor').Visibility -ne 'Visible' -or $window.FindName('LayoutError').Text -ne '已保存' -or
   $scroll.VerticalOffset -ne $offset -or $offset -le 0 -or $window.FindName('LayoutRows').Children[0] -ne $activeRow){throw 'Save closed or rebuilt editor'}
$loaded=$layoutType.GetMethod('Read').Invoke($null,@([string]$tempLayout))
$displayed=$panelType.GetField('rows',$bf).GetValue($widget.Panel)
if($loaded.FontName -cne 'Microsoft YaHei UI' -or $loaded.FontSize -ne 22 -or !$loaded.Bold -or $loaded.LineGap -ne 9 -or
   $displayed[0].Value.FontSize -ne 22 -or $displayed[0].Value.FontWeight -ne [Windows.FontWeights]::Bold){throw 'Typography persistence failed'}
if($loaded.Items.Count -ne 17 -or $loaded.Items[0].Id -cne $newId -or $loaded.Items[0].TextColor -cne 'ABCDEF' -or
    $loaded.Items[0].ShadowColor -cne '332211' -or $loaded.Blur -ne 5 -or $displayed[0].Value.Text -ne $catalog.Get($newId).Text($catalog.Get($newId).Current,$false) -or
    $displayed[0].Face.Effect.BlurRadius -ne 5 -or ($type.GetMethod('PreferenceLines',$bf).Invoke($ui,$null) -join ',') -ne $checkpoint){throw 'Saved layout, colors, value or pins'}
if($loaded.OutlineTenths -ne 7 -or $type.GetField('layout',$bf).GetValue($ui) -eq $draft){throw 'Outline not saved or working copy shared'}
$window.FindName('LayoutOutline').Value=1.5
Invoke-LayoutControl 'LayoutSave'
$window.FindName('LayoutOutline').Value=0
$window.FindName('LayoutRows').Children[0].Child.Children[1].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
if($window.FindName('LayoutError').Text -ne '有未保存的修改'){throw 'Dirty state not shown'}
Invoke-LayoutControl 'LayoutCancel'
$committed=$type.GetField('layout',$bf).GetValue($ui)
if($committed.OutlineTenths -ne 15 -or $committed.Items.Count -ne 17 -or $committed.Items[0].Id -ne $newId -or
  !$committed.SameAs($layoutType.GetMethod('Read').Invoke($null,@([string]$tempLayout)))){throw 'Cancel lost last saved changes'}
Invoke-SidebarPage $homePage
Invoke-SidebarPage $widgetPage
if($window.FindName('LayoutOutline').Value -ne 1.5){throw 'Reopen lost saved outline'}
Invoke-LayoutControl 'LayoutReset'
if($window.FindName('LayoutSize').Value -ne 14 -or $window.FindName('LayoutBold').IsChecked -or $window.FindName('LayoutGap').Value -ne 1){throw 'Typography reset failed'}
if($window.FindName('LayoutOutline').Value -ne 0){throw 'Outline reset failed'}
Invoke-LayoutControl 'LayoutSave'
Invoke-SidebarPage $homePage
$widgetRows=$panelType.GetField('rows',$bf).GetValue($widget.Panel)
if($widgetRows[0].Item.Id -ne $ids[0] -or $widgetRows[14].Item.Id -ne $ids[14]){throw 'Layout reset failed'}
[IO.File]::WriteAllLines($tempLayout,[string[]]@('layout=1','blur=4',"z790a-s/TCPU`tCPU`t°C`t556677`t112233"))
$legacyWidget=$layoutType.GetMethod('Read').Invoke($null,@([string]$tempLayout))
if($legacyWidget.Items.Count -ne 1 -or $legacyWidget.Items[0].TextColor -ne '556677' -or $legacyWidget.Items[0].ShadowColor -ne '112233' -or
    $legacyWidget.FontName -cne 'Segoe UI' -or $legacyWidget.Blur -ne 4 -or $legacyWidget.LineGap -ne 1){throw 'Legacy widget layout compatibility'}
[IO.File]::WriteAllLines($tempLayout,[string[]]@('layout=2','blur=5',"font`tSegoe UI`t14`t1`t1","z790a-s/TCPU`tCPU`t°C`tFFFF00`t000000"))
$v2=$layoutType.GetMethod('Read').Invoke($null,@([string]$tempLayout))
if($v2.OutlineTenths -ne 0 -or !$v2.Bold -or $v2.Blur -ne 5 -or $v2.Items.Count -ne 1){throw 'Layout v2 compatibility'}
$large=$layoutType.GetMethod('Default').Invoke($null,$null)
$large.Items.Clear()
$large.Save($tempLayout)
$large=$layoutType.GetMethod('Read').Invoke($null,@([string]$tempLayout))
if($large.Items.Count -ne 0){throw 'Empty widget selection not preserved'}
$preview.Build($large,$catalog)
$preview.Refresh($catalog,$false,$false,$false)
foreach($metric in $catalog.Items){$large.Toggle($metric)}
$large.Save($tempLayout)
$large=$layoutType.GetMethod('Read').Invoke($null,@([string]$tempLayout))
$preview.Build($large,$catalog)
$preview.Refresh($catalog,$false,$false,$false)
$preview.Measure([Windows.Size]::new([double]::PositiveInfinity,[double]::PositiveInfinity))
if($preview.DesiredSize.Height -gt [Windows.SystemParameters]::WorkArea.Height -or
   $preview.DesiredSize.Width -gt [Windows.SystemParameters]::WorkArea.Width){throw "Widget overflow $($preview.DesiredSize)"}
$manyRows=$panelType.GetField('rows',$bf).GetValue($preview)
$regularBounds=$preview.DesiredSize
if($manyRows.Count -ne $catalog.Items.Count){throw 'Lost sensor in a large layout'}
foreach($wr in $manyRows){
    $m=$catalog.Get($wr.Item.Id)
    if($wr.Unit.Text -ne $m.Unit -or ($m.Unit -notin '°C','RPM' -and $wr.Value.Text -cne $m.Text($m.Current,$false))){throw "Precision mismatch for $($m.Id)"}
}
$large.FontSize=32
$large.Bold=$true
$large.LineGap=20
$preview.Build($large,$catalog)
$preview.Refresh($catalog,$false,$false,$false)
$preview.Measure([Windows.Size]::new([double]::PositiveInfinity,[double]::PositiveInfinity))
if($preview.DesiredSize.Height -gt [Windows.SystemParameters]::WorkArea.Height -or
   $preview.DesiredSize.Width -gt [Windows.SystemParameters]::WorkArea.Width){throw "Max size widget overflow $($preview.DesiredSize)"}
[IO.File]::Delete($tempLayout)
$type.GetMethod('Navigate',$bf).Invoke($ui,@('温度'))
$tile=$window.FindName('Tiles').Children[0].Content
$board=$catalog.Get('z790a-s/TCPU')
if($tile.Children[0].Children[1].Text -ne $board.Name -or $tile.Children[1].Children[2].Model -ne $board -or
   $tile.Children[1].Children[0].Text -ne $board.Text($board.Current,$false)){throw 'CPU summary does not match the board channel'}
if(!$catalog.Get('i7-14700kf/package')){throw 'Missing independent package temperature'}
$tile.Parent.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
if($type.GetField('detail',$bf).GetValue($ui) -ne $board){throw 'Summary opened a different temperature'}
$window.FindName('Dismiss').RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
$type.GetMethod('Navigate',$bf).Invoke($ui,@('硬盘'))
$rows=$type.GetField('rows',$bf).GetValue($ui)
if($rows.Count -ne 6 -or $catalog.Get('disk/1/temp/2').OriginalName -notlike '*E:*温度 #2*' -or
   $catalog.Get('disk/0/temp/0').OriginalName -notlike '*C:*综合温度*'){throw 'Disk letter or channel visibility mismatch'}
Save-DashboardPreview 'disks.png'
$type.GetMethod('Navigate',$bf).Invoke($ui,@('容量'))
$capacity=$type.GetMethod('Csv',$bf).Invoke($ui,$null) | ConvertFrom-Csv
if($capacity.Count -ne 5){throw 'Missing RAM or VRAM capacity'}
foreach($row in $capacity){
    $raw=$data | Where-Object 通道 -eq $row.通道
    $gb=[double]$raw.当前值
    if($raw.单位 -eq 'MiB'){$gb/=1024}
    $metric=$catalog.Get($row.通道)
    if($row.单位 -cne 'GB' -or $metric.Text($metric.Current,$true) -cne ($gb.ToString('0.00',[Globalization.CultureInfo]::InvariantCulture)+' GB')){
        throw "Capacity formatting mismatch for $($row.通道)"
    }
    foreach($value in @($row.当前值,$row.最低值,$row.最高值,$row.平均值,$metric.Timeline.Peek().Item2)){
        if([math]::Abs([double]$value-$gb) -gt 0.000001){throw "Capacity scaling mismatch for $($row.通道)"}
    }
}
if($catalog.Get('gpu/0/pcie/0').Unit -cne 'KB/s'){throw 'Transfer rate unit changed'}
$type.GetMethod('Navigate',$bf).Invoke($ui,@('风扇'))
Save-DashboardPreview 'fans.png'
$fan=$catalog.Get('/lpc/nct6798d/0/fan/3')
$duty=$catalog.Get('/lpc/nct6798d/0/control/3')
$type.GetMethod('EditName',$bf).Invoke($ui,@($fan))
Save-DashboardPreview 'rename.png'
function Invoke-DashboardButton([string]$name){
    $window.FindName($name).RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
}
Invoke-DashboardButton 'CancelName'
Invoke-DashboardButton 'Dismiss'
# All actual edits use a temporary file. The active profile is never a test target.
$tempNames=Join-Path $out ([guid]::NewGuid().ToString()+'.names')
$type.GetField('namesPath',$bf).SetValue($ui,$tempNames)
$catalog.LoadNames($tempNames)
$prior=$fan.Current
$count=$fan.Count
$type.GetMethod('Inspect',$bf).Invoke($ui,@($fan))
Invoke-DashboardButton 'Rename'
$inputName=$window.FindName('NameInput')
$inputName.Text='  顶部 #3 = Top  '
Invoke-DashboardButton 'SaveName'
$alias='顶部 #3 = Top'
$widgetRows=$panelType.GetField('rows',$bf).GetValue($widget.Panel)
if($widgetRows[14].Label.Text -cne $alias){throw 'Widget did not follow edited caption'}
if($fan.Name -cne $alias -or $duty.Name -cne "$alias 占空比" -or !$fan.Contains('机箱风扇 3') -or !$fan.Contains($alias)){throw 'Alias, fan duty or search'}
if($fan.Count -ne $count -or $fan.Current -ne $prior -or $window.FindName('DetailName').Text -notlike "$alias*"){throw 'Detail or statistics changed'}
$export=$type.GetMethod('Csv',$bf).Invoke($ui,$null) | ConvertFrom-Csv | Where-Object 通道 -eq $fan.Id
if($export.传感器 -cne $alias){throw 'CSV did not use the edited name'}
$fresh=[Activator]::CreateInstance($exe.GetType('Catalog'),$true)
$fresh.LoadNames($tempNames)
$null=$fresh.Update($sample,0)
if($fresh.Get($fan.Id).Name -cne $alias){throw 'Name did not survive a new session'}
Invoke-DashboardButton 'Rename'
$inputName.Text='cancel'
Invoke-DashboardButton 'CancelName'
if($fan.Name -cne $alias){throw 'Cancellation changed a name'}
$catalog.SaveName($tempNames,$duty,'独立占空比')
Invoke-DashboardButton 'Rename'
Invoke-DashboardButton 'DefaultNameButton'
if($fan.Name -cne '机箱风扇 3' -or $duty.Name -cne '独立占空比'){throw 'Default reset or separate duty override'}
Invoke-DashboardButton 'Dismiss'
$emptyHome=$ordered.Count -eq 0
if($emptyHome){
    $arguments[0]=[string[]]@('home=1','pin=z790a-s/TCPU')
    $type.GetMethod('ApplySettings',$bf).Invoke($ui,$arguments)
}
$type.GetMethod('Navigate',$bf).Invoke($ui,@('主页'))
$pin=$cards[0].M
$type.GetMethod('EditName',$bf).Invoke($ui,@($pin))
$inputName.Text='核心温度, "A"'
Invoke-DashboardButton 'SaveName'
if($cards[0].M -ne $pin -or [Windows.Automation.AutomationProperties]::GetName($cards[0].Face) -cne $inputName.Text){throw 'Home title or order changed'}
Invoke-DashboardButton 'Dismiss'
Invoke-DashboardButton 'AddCards'
$window.FindName('PickerQuery').Text='核心温度,'
if(!$type.GetField('options',$bf).GetValue($ui).ContainsKey($pin.Id)){throw 'Picker name search failed'}
Invoke-DashboardButton 'PickerClose'
if($emptyHome){
    $arguments[0]=[string[]]$profile
    $type.GetMethod('ApplySettings',$bf).Invoke($ui,$arguments)
}
if(($type.GetMethod('PreferenceLines',$bf).Invoke($ui,$null) -join ',') -ne ($profile -join ',')){throw 'Renaming changed saved pins or interval'}
[IO.File]::Delete($tempNames)
$version=[Diagnostics.FileVersionInfo]::GetVersionInfo($exe.Location).ProductVersion
if($version -cne [IO.File]::ReadAllText((Join-Path $root 'VERSION')).Trim() -or !$window.FindName('SettingsVersion').Text.EndsWith($version)){throw 'Version mismatch'}
$report=@("PASS $($window.Title) $version",'PASS import and existing configuration priority',"PASS $items historical channels, $($ordered.Count) pinned cards in order","PASS $($profile[0])")
$report+='PASS RAM and VRAM in GB, statistics, timeline, CSV and unchanged transfer rate unit'
$report+='PASS board CPU summary, separate package and six visible drive temperatures with letters'
$report+='PASS rename, persistence, reset, cancel, linked fan controls, search, CSV, home and picker'
$report+='PASS widget sidebar navigation, retained unsaved draft, independent home picker and undo in place'
$report+='PASS 17 widget IDs, order, captions, colors, values, non-overlap, zero RPM, missing data, renaming and settings'
$report+='PASS widget add, remove, reorder, RGB, hex, per-row shadows, blur, save, reload, cancel and reset'
$report+="PASS empty selection and all $($manyRows.Count) widget channels in $regularBounds and $($preview.DesiredSize) at max font and spacing"
$report+='PASS Chinese and English font search, text sizing, weight, spacing, preview, save, cancel, reset and version 1 compatibility'
$report+='PASS independent text outlines, live geometry, v2 migration, save-in-place, preserved scroll and cancellation after repeated saves'
$report+='PASS independent plain opacity and glass tint, first-frame widget value widths'
$report | Set-Content -LiteralPath (Join-Path $out 'test.txt') -Encoding UTF8
$report

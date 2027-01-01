# Offline only. Redirect all writes to a unique copy beside the previews.
. "$PSScriptRoot\Fluent.ps1" @args
function Get-EditorField([string]$field){$type.GetField($field,$bf).GetValue($ui)}
function Set-EditorField([string]$field,$value){$type.GetField($field,$bf).SetValue($ui,$value)}
function Invoke-ProfileButton($button){$button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))}
function Select-ProfileTab([int]$index){Invoke-ProfileButton $window.FindName('ProfileTabs').Children[$index]}
function Get-ProfileFields($parent,[string]$attr){
    if($parent -is [Windows.Controls.TextBox] -and $parent.Tag -eq $attr){$parent;return}
    foreach($child in [Windows.LogicalTreeHelper]::GetChildren($parent)){
        if($child -is [Windows.DependencyObject]){Get-ProfileFields $child $attr}
    }
}
function Find-ProfileField([string]$attr,[int]$index=0){
    $box=@(Get-ProfileFields $window.FindName('ProfileContent') $attr)[$index]
    if(!$box){throw "No $attr field $index"}
    $box
}
$folder=New-Item -ItemType Directory -Path (Join-Path $out ('ProfileEditor-'+[guid]::NewGuid().ToString('N')))
$path=Join-Path $folder.FullName 'hardware.xml'
Copy-Item -LiteralPath "$release\profiles\hardware.xml" -Destination $path
Set-EditorField 'profilePath' ([string]$path)
$before=(Get-FileHash -LiteralPath $path).Hash
if((Get-EditorField 'profilePath') -ne $path){throw 'Unexpected editor path'}
$profPage=$type.GetField('ProfilePage',[Reflection.BindingFlags]'NonPublic,Static').GetRawConstantValue()
$settingsPage=$type.GetField('SettingsPage',[Reflection.BindingFlags]'NonPublic,Static').GetRawConstantValue()
if((Get-EditorField 'nav').ContainsKey($profPage)){throw 'Hardware profiles still in top-level navigation'}
$apply.Invoke($null,@($false))
Invoke-SidebarPage $settingsPage
Save-DashboardPreview 'settings-main.png'
if($window.FindName('SettingsView').Visibility -ne 'Visible' -or $window.FindName('ProfileEditor').Visibility -ne 'Collapsed' -or
    $window.FindName('SearchBar').Visibility -ne 'Collapsed' -or $window.FindName('SettingsProfileStatus').Text -notlike '*3 / 3'){throw 'Settings landing page mismatch'}
if(!$window.FindName('SettingsLogin') -or $window.FindName('StartAtLogin') -or $window.FindName('CompactLogin')){throw 'Unexpected sidebar startup control'}
$temporaryPrefs=Join-Path $folder.FullName 'preferences.txt'
Set-EditorField 'settings' ([string]$temporaryPrefs)
if((Get-EditorField 'settings') -ne $temporaryPrefs){throw 'Unsafe test preferences path'}
$initialRate=(Get-EditorField 'engine').Interval/1000
foreach($seconds in @(2,5,1,$initialRate)){
    Invoke-LayoutControl "SampleRate$seconds"
    if((Get-EditorField 'engine').Interval -ne 1000*$seconds){throw 'Rate selection did not reach sampler'}
}
if((Get-Content -LiteralPath $temporaryPrefs -TotalCount 1) -ne "interval=$initialRate"){throw 'Sample interval not persisted'}
'PASS single startup switch and synchronized sampler interval, temporary preferences only'
Save-WidgetPreview $frame ([Windows.Size]::new(984,600)) 'settings-small.png'
Invoke-LayoutControl 'OpenProfiles'
if((Get-EditorField 'page') -ne $profPage){throw 'Profile navigation failed'}
Save-DashboardPreview 'profiles-board.png'
if($window.FindName('ProfileSave').IsEnabled -or (Get-EditorField 'profileDirty')){throw 'Initially dirty editor'}
Select-ProfileTab 0
Save-DashboardPreview 'profiles-cpu.png'
Select-ProfileTab 2
Save-DashboardPreview 'profiles-gpu.png'
Select-ProfileTab 1
Save-WidgetPreview $frame ([Windows.Size]::new(984,600)) 'profiles-compact.png'
$apply.Invoke($null,@($true))
Save-DashboardPreview 'profiles-light.png'
$apply.Invoke($null,@($false))
$original=Get-EditorField 'catalog'
$adc='z790a-s/VCPU'
$unaffected='z790a-s/TCPU'
$points=$original.Get($unaffected).Timeline.ToArray()
$oldValue=$original.Get($adc).Current
$engine=Get-EditorField 'engine'
$engine.Paused=$true
(Find-ProfileField 'input').Text='3'
if($window.FindName('ProfileSave').IsEnabled -or !(Get-EditorField 'profileDirty')){throw 'Duplicate ADC allowed'}
Invoke-LayoutControl 'ProfileSave'
if((Get-FileHash -LiteralPath $path).Hash -ne $before){throw 'Invalid edit persisted'}
Invoke-LayoutControl 'ProfileUndo'
(Find-ProfileField 'gain').Text='1.2'
if(!$window.FindName('ProfileSave').IsEnabled -or $original.Get($adc).Current -ne $oldValue){throw 'Draft affected live value or invalid preview'}
Invoke-LayoutControl 'BackToSettings'
if((Get-EditorField 'page') -ne $settingsPage -or !(Get-EditorField 'profileDirty') -or $window.FindName('SettingsProfileStatus').Text -like '*3 / 3'){throw 'Breadcrumb or draft indicator failed'}
Invoke-SidebarPage $homePage
Invoke-SidebarPage $settingsPage
Invoke-LayoutControl 'OpenProfiles'
if((Find-ProfileField 'gain').Text -ne '1.2'){throw 'Lost draft'}
'PASS settings navigation, compact view, live matching indicator, breadcrumb and retained draft'
$previewCatalog=Get-EditorField 'profilePreview'
$previewVoltage=$previewCatalog.Get($adc).Current
if($previewVoltage -eq $oldValue -or $null -eq $previewVoltage){throw 'Voltage preview missing'}
Save-DashboardPreview 'profiles-edit.png'
Invoke-LayoutControl 'ProfileSave'
$next=Get-EditorField 'catalog'
if((Get-EditorField 'profileDirty') -or $next.Get($adc).Current -ne $previewVoltage -or $next.Get($adc).Count -ne 1){throw "Save error $($window.FindName('ProfileStatus').Text)"}
if($next.Get($unaffected).Count -ne $original.Get($unaffected).Count -or $next.Get($unaffected).Average -ne $original.Get($unaffected).Average -or $points.Count -ne $next.Get($unaffected).Timeline.Count){throw 'Lost unaffected history'}
if((Get-FileHash -LiteralPath "$path.bak").Hash -ne $before){throw 'Previous profile was not backed up'}
if($window.FindName('ProfileEditor').Visibility -ne 'Visible' -or (Get-EditorField 'engine').Profiles.Fingerprint -ne $next.Profiles.Fingerprint){throw 'Live sampler did not switch or editor closed'}
if(!$engine.Paused -or $window.FindName('Status').Text -ne ([string][char]0x5DF2+[char]0x6682+[char]0x505C)){throw 'Lost pause state'}
$engine.Paused=$false
'PASS save while paused retains sampler and window pause state'
'PASS dedicated page, dark, light, compact, validation, draft isolation, atomic save, backup and selective statistics'
Invoke-ProfileButton $window.FindName('ProfileContent').Children[1].Children[1]
Save-DashboardPreview 'profiles-fans.png'
(Find-ProfileField 'name').Text='Intake'
Invoke-LayoutControl 'ProfileSave'
$fan='/lpc/nct6798d/0/fan/0'
$newFan=(Get-EditorField 'catalog').Get($fan)
if($newFan.OriginalName -ne 'Intake' -or $newFan.Count -ne $original.Get($fan).Count){throw 'Renaming reset history'}
Select-ProfileTab 3
Invoke-ProfileButton $window.FindName('ProfileContent').Children[0].Children[1]
$window.FindName('RuleSearch').Text='TCPU'
Save-DashboardPreview 'profiles-picker.png'
$choice=$window.FindName('RuleChoices').Children | Where-Object Tag -eq $unaffected | Select-Object -First 1
if(!$choice){throw 'Cannot choose a sensor'}
Invoke-ProfileButton $choice
(Find-ProfileField 'offset').Text='1'
(Find-ProfileField 'name').Text='CPU test'
Save-DashboardPreview 'profiles-custom.png'
Invoke-LayoutControl 'ProfileSave'
$applied=(Get-EditorField 'catalog').Get($unaffected)
if($applied.Current -ne $original.Get($unaffected).Current+1 -or $applied.Count -ne 1 -or $applied.OriginalName -ne 'CPU test'){throw "Rule failed: $($window.FindName('ProfileStatus').Text)"}
Invoke-LayoutControl 'ProfileDefaults'
[IO.File]::AppendAllText($path,' ')
Invoke-LayoutControl 'ProfileSave'
if(!$window.FindName('ProfileReload').IsVisible -and $window.FindName('ProfileReload').Visibility -ne 'Visible'){throw 'Missing external change warning'}
if(!(Get-EditorField 'profileDirty') -or (Get-EditorField 'catalog').Get($unaffected).Current -ne $applied.Current){throw 'Lost data after external edit'}
Invoke-LayoutControl 'ProfileReload'
Invoke-LayoutControl 'ProfileSave'
if((Get-EditorField 'profileDirty')){throw "Failed to reload $($window.FindName('ProfileStatus').Text)"}
'PASS fan rename, custom rule search and calibration, external edit guard and reload'
$current=Get-EditorField 'catalog'
$gap=[Activator]::CreateInstance($st,$true)
foreach($reading in $batch.readings){
    if($reading.id -ne $unaffected -and $reading.id -ne 'gpu/0/temp'){$gap.readings.Add($reading)}
}
$null=$current.Update($gap,19)
$preview=$current.Preview($current.Profiles)
$retained=$current.Retained($preview,$true)
if($retained -ne 170 -or $null -ne $preview.Get($unaffected).Current -or
    $null -ne $preview.Get('gpu/0/temp').Current -or $preview.Get('gpu/0/temp').Count -ne $current.Get('gpu/0/temp').Count){throw "Gap interrupted history $retained"}
$null=$preview.Update($batch,20)
if($preview.Get($unaffected).Current -ne $applied.Current -or $null -eq $preview.Get('gpu/0/temp').Current){throw 'Incomplete recovery'}
'PASS missing driver frame retains metric history, gaps and calibration on recovery'
Invoke-LayoutControl 'ProfileDefaults'
Invoke-LayoutControl 'ProfileSave'
Select-ProfileTab 2
$control=$window.FindName('ProfileContent').Children[0].Child.Children[0].Children[2]
$control.IsChecked=$false
Invoke-ProfileButton $control
Invoke-LayoutControl 'ProfileSave'
$current=Get-EditorField 'catalog'
if($current.HasGpuProfile -or !$current.HasCpuProfile -or !$current.HasBoardProfile -or $current.Get('gpu/0/input/board/power') -or !$current.Get('gpu/0/power')){throw 'Selective GPU disable failed'}
Invoke-LayoutControl 'ProfileDefaults'
Invoke-LayoutControl 'ProfileSave'
$current=Get-EditorField 'catalog'
if($current.Items.Count -ne 170 -or !$current.HasGpuProfile){throw 'Default settings did not restore local mapping'}
'PASS live GPU fallback and restoring all 170 local sensors'
# Exercise the timer against a private file. Never launch Notepad or write the clipboard.
$localLink=$window.FindName('ProfileFileLink')
$cmd=$type.GetMethod('ProfileEditorCommand',$bf).Invoke($ui,@())
if($localLink -isnot [Windows.Documents.Hyperlink] -or !$localLink.ToolTip.EndsWith($path) -or
   !$window.FindName('CopyProfilePath') -or $cmd.Arguments -ne ('"'+$path+'"') -or
   $cmd.FileName -ne (Join-Path ([Environment]::SystemDirectory) 'notepad.exe') -or $cmd.UseShellExecute){throw 'Incorrect editor target'}
function Sync-ProfileTest {$type.GetMethod('SyncProfileFile',$bf).Invoke($ui,@($false))}
Select-ProfileTab 0
$lastKey=$current.Profiles.SamplingFingerprint
$previousText=[IO.File]::ReadAllText($path)
$xml=[xml]$previousText
$cpuView=$xml.SelectSingleNode('/profiles/views/panel[@module="cpu"]')
$cpuView.SetAttribute('description','External CPU description')
$cpuView.SelectSingleNode('row').SetAttribute('name','External label')
$xml.Save($path)
$expectedHash=(Get-FileHash -LiteralPath $path).Hash
$null=$type.GetMethod('WatchProfileFile',$bf).Invoke($ui,@())
$waitFrame=New-Object Windows.Threading.DispatcherFrame
$stopper=New-Object Windows.Threading.DispatcherTimer
$stopper.Interval=[TimeSpan]::FromMilliseconds(1500)
$stopper.Add_Tick({$stopper.Stop();$waitFrame.Continue=$false})
$stopper.Start()
[Windows.Threading.Dispatcher]::PushFrame($waitFrame)
$uiRows=$window.FindName('ProfileContent').Children
if($uiRows[0].Child.Children[0].Children[0].Children[1].Text -ne 'External CPU description' -or
   $uiRows[2].Child.Children[1].Child.Children[0].Text -ne 'External label'){throw 'External XML did not reach live UI'}
if((Get-FileHash -LiteralPath $path).Hash -ne $expectedHash -or (Get-EditorField 'profileDirty') -or
   $engine.Profiles.SamplingFingerprint -ne $lastKey -or $engine.Profiles.Fingerprint -eq $current.Profiles.Fingerprint){throw 'View edit rewrote file or changed sampling'}
'PASS hyperlink, editor arguments, copy control, timer, XML-backed labels and stable sampling identity'
Select-ProfileTab 1
Invoke-ProfileButton $window.FindName('ProfileContent').Children[1].Children[0]
[IO.File]::WriteAllText($path,'<profiles')
Sync-ProfileTest
if(!(Get-EditorField 'profileFileIssue') -or (Get-EditorField 'catalog').Items.Count -ne 170){throw 'Malformed file disturbed live readings'}
$xml.SelectSingleNode('/profiles/board/rail[@id="VCPU"]').SetAttribute('gain','1.15')
$xml.Save($path)
Sync-ProfileTest
if((Get-EditorField 'profileFileIssue') -or (Find-ProfileField 'gain').Text -ne '1.15' -or
   (Get-EditorField 'catalog').Get($adc).Current -eq $current.Get($adc).Current -or
   (Get-EditorField 'catalog').Get($fan).Count -ne $current.Get($fan).Count){throw 'Repair or live recalculation failed'}
(Find-ProfileField 'gain').Text='1.16'
[IO.File]::WriteAllText($path,$previousText)
Sync-ProfileTest
if((Find-ProfileField 'gain').Text -ne '1.16' -or $window.FindName('ProfileSave').IsEnabled -or
    $window.FindName('ProfileReload').Visibility -ne 'Visible'){throw 'External edit clobbered a live draft'}
Invoke-LayoutControl 'ProfileReload'
if((Find-ProfileField 'gain').Text -ne '1.11' -or (Get-EditorField 'profileDirty') -or (Get-EditorField 'profileFileIssue')){throw 'Adoption did not load external config'}
'PASS last valid file, automatic recovery, direct external conversion, unrelated history, draft conflict and adoption'

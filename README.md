# Sensorium

面向 Windows 11 的本地实时硬件监控工具。主页支持搜索、固定、移除和拖动排列卡片。分类列表与详情页展示当前值、极值、平均值和最近 60 秒的趋势。

[最新源码](https://github.com/X-INside/Sensorium/releases/latest) · [快速开始](#快速开始) · [桌面小组件](docs/images/widget.png) · [硬件适配](docs/profiles.md) · [传感器口径](docs/sensors.md)

![Sensorium 深色主页，使用离线样本展示传感器卡片与实时曲线](docs/images/dashboard.png)

## 快速开始

需要 Windows 11 x64、.NET Framework 4.8 和 Windows PowerShell 5.1。下载本仓库的源码并解压，或使用 Git 克隆到本地。在项目根目录用普通权限执行以下命令。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\bin\Release\Sensorium.exe
```

首次构建从官方发布页获取 [LibreHardwareMonitor 0.9.6](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/tag/v0.9.6) 和 [PawnIO.Modules 0.2.12](https://github.com/namazso/PawnIO.Modules/releases/tag/0.2.12)，校验 SHA-256 后缓存在 `vendor\`。构建不会安装驱动、服务或计划任务。已有依赖时可离线构建。

主界面可直接启动。需要读取受限硬件通道时，按[采集器安装说明](#首次安装采集器)单独配置权限。部分传感器还需要 [PawnIO](https://pawnio.eu/) 或显卡厂商的驱动。可读项目取决于硬件和驱动，未匹配专属规则的设备使用通用采集。

## 启动与设置

界面采用 [Windows 11 Fluent 设计](https://learn.microsoft.com/en-us/windows/apps/design/)，跟随系统的应用主题和强调色。主窗口使用云母背景，关闭透明效果或系统不支持时使用纯色背景。桌面小组件保留独立的深色底、毛玻璃浓度和逐项文字配色。

点击左上角的菜单按钮可收起或展开导航栏。默认情况下，窗口宽度小于 1100 个逻辑像素时自动收起。按 Ctrl+F 聚焦标题栏中的搜索框，按 Esc 清空搜索内容。

双击 `bin\Release\Sensorium.exe` 打开主窗口。主界面使用普通权限，首次安装的独立采集器按需读取需要管理员权限的传感器。完整读数还需要本机的 PawnIO 和 NVIDIA 驱动。程序不依赖 AIDA64，不更改硬件设置，也不自动记录采样日志。

- 在「设置」或托盘右键菜单中切换「开机自启」。开启后，当前用户登录 Windows 时只显示小组件和托盘图标。主窗口首次打开前不会创建窗口句柄。移动程序前先关闭自启，保留同目录配置文件和 lib 文件夹，移动后再打开自启。
- 最小化会把主窗口收进托盘，采样和小组件继续运行。单击托盘图标或再次启动程序可恢复主窗口。悬停图标查看采集状态，右键可显示或隐藏小组件。主窗口的 × 和托盘的「退出 Sensorium」都会退出程序。
- 登录启动项使用当前用户的 Run 注册表项和 `--tray` 参数。再次收到 `--tray` 时维持原窗口状态。首次设置时可额外传入 `--enable-startup` 登记启动项。[Windows 登录启动项说明](https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys)

- 点击「添加卡片」搜索传感器或一次选多项。分类页的图钉也能固定读数。拖动卡片主体调整顺序，右侧上下箭头表示本次统计的最高和最低值。
- 单击卡片或行查看详情，按 Esc 关闭。Ctrl+F 搜索当前页面。点击刷新间隔在 1、2、5 秒之间切换。导出保存当前筛选结果的 CSV 快照。
- 右键点击卡片、顶部摘要或列表行可直接改名。也可以在详情中点「重命名」或按 F2。按 Enter 保存，Esc 取消，「恢复默认」或清空保存可移除自定义名称。原名称和新名称都能用于搜索。导出使用当前显示名称，并保留原通道 ID。
- 名称按传感器 ID 单独保存在 `%LOCALAPPDATA%\Sensorium\names.txt`，每行的 ID 和名称之间用制表符分隔。主板风扇或水泵的占空比默认跟随转速名称，也可以单独改名。
- 重置会以当前值重新统计。关闭程序清除临时曲线和统计。卡片顺序与间隔存储在 `%LOCALAPPDATA%\Sensorium\preferences.txt`。首次启动自动导入上一版设置，保留原文件。若已有新配置，以新配置为准。

## 硬件与适配

点击左侧栏底部的「设置」，再选择「硬件适配」，可分别查看处理器、主板和显卡的匹配状态，修改风扇、电压和显卡分路规则，也可按传感器添加自定义规则。修改时会用当前样本预览换算结果。点击「保存并应用」或按 Ctrl+S 即时生效，原有卡片、个人别名和小组件按通道 ID 保留。设置页中的采样间隔和开机自启分别与工具栏和托盘同步。

[主板适配预览](docs/images/profiles.png) · [适配说明与示例](docs/profiles.md) · [内置模板](profiles/hardware.xml)

点击适配页右上角的 `hardware.xml` 可以用记事本打开发布版配置 `bin/Release/profiles/hardware.xml`，旁边的按钮可复制完整路径。界面与外部编辑器共用这一个文件。界面保存时先校验并备份，外部保存后自动同步。有未保存草稿时会保留草稿，等待选择。原始硬件访问仍由只读采集器负责。外部手工修改的文件可以用 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\Test-Profiles.ps1` 校验。

## 桌面小组件

首次启动时，小组件在主屏右侧居中显示，默认显示 17 项读数。小组件和主窗口共享同一轮采样，间隔、暂停和改名同步生效。最小化主窗口会保留小组件，退出 Sensorium 会同时关闭两者。

- 点击左侧栏「主页」下方的「桌面小组件」，即可在主窗口中调整全部小组件设置。页面上方的显示、置顶、鼠标穿透、移入淡出和背景选项即时生效并自动保存。默认启用鼠标穿透，点击、选择文字和滚动会交给下层窗口。指针移入时面板会淡出，移开后恢复。也可以单独关闭淡出。
- 「Windows 毛玻璃」默认开启。系统负责模糊小组件后方的窗口和桌面，传感器文字、描边和阴影单独绘制。指针移入触发淡出时，模糊也会暂停。编辑器预览显示底色与读数，实际毛玻璃效果以桌面窗口为准。
- 「毛玻璃底色浓度」默认为 45%，调低可以透出更多背景色，调高便于在浅色窗口上阅读。关闭毛玻璃会恢复原来的「背景不透明度」，两个数值分别保存。系统关闭透明效果、开启高对比度或不支持该材质时，程序使用普通背景，无需更改 Windows 设置。
- 需要移动时，先关闭「鼠标穿透」，拖动面板到新位置，再开启穿透。关闭穿透时双击面板可以返回主窗口。「恢复右侧居中」可以找回面板。
- 位置和显示设置保存在 `%LOCALAPPDATA%\Sensorium\widget.txt`。小组件使用传感器的自定义名称，未改名时优先显示预设短名称。

### 编辑传感器与样式

在「桌面小组件」页左侧编排列表，右侧查看实时预览，底部调整样式。点击「保存」或按 Ctrl+S 将传感器和样式应用到桌面，当前页面和滚动位置保持不变。切换页面时保留草稿，左侧栏会标出「未保存」。点击「撤销更改」可恢复到上次保存的布局和样式。退出程序前请保存想保留的修改。

1. 点击「添加传感器」或按 Ctrl+F，按设备筛选或搜索，点选多个读数后点击「完成」。拖动每行左侧的六点手柄排序，点行末的 × 移除。列表过长时小组件自动分列。
2. 点击每行的「文字」或「阴影」色块，从色板选色，或使用 RGB 滑块和六位十六进制色值。文字颜色同时作用于名称、数值和单位。
3. 使用底部「字体」搜索已安装字体的中文名或英文名。右侧样例显示数字和单位。默认使用 Segoe UI，字体不可用时自动回退。加粗开关统一作用于传感器名称、数值和单位。
4. 「字号」按数值设定，范围 10–32 px，默认 14 px，名称和单位等比例缩放。「行间距」在文字高度之外增加 0–20 px 的间隔，默认 1 px。面板会随字体和间距自动调整宽高。
5. 「阴影大小」统一调节所有读数的模糊半径，范围 0–12 px，默认 2 px 黑色阴影。设为 0 可关闭阴影并保留颜色。
6. 「描边强度」调节名称、数值和单位的外沿宽度，范围 0–2 px，步长 0.1 px，默认关闭。描边使用每行的阴影颜色，阴影大小设为 0 时仍可单独显示描边。
7. 「恢复默认布局」会在预览中恢复最初 17 项、顺序和样式，保存后才生效。布局单独保存在 `%LOCALAPPDATA%\Sensorium\widget-layout.txt`，兼容 1.5 和 1.6 版保存的布局，不影响主页卡片和传感器别名。

![桌面小组件的传感器排序、字体设置和实时预览](docs/images/widget.png)

## 版本与发布

在「设置」右上角可查看当前版本。版本号采用 `v1.0.yyyyMMddHHmmss`，按北京时间（UTC+8）精确到秒，保存在 [VERSION](VERSION) 中。同一秒内连续生成版本时，下一版会至少递增一秒。常规构建沿用已有编号，因此同一次发布的主程序、采集器和自检版可以共用同一版本。

- 本地开发时，用 `.\tools\Update-UI.ps1 -NewVersion` 生成新版本号并热更新界面。
- 首次构建可运行 `.\build.ps1 -NewVersion`。随后构建其他组件时省略 `-NewVersion`。
- 只需生成编号时运行 `.\tools\Version.ps1 -Next`。每次发布任选上述一种方式生成一次编号，将 `VERSION` 随代码提交。用 `git tag (Get-Content -LiteralPath .\VERSION)` 为该提交创建同名标签。这些本地命令不会自动推送或发布到 GitHub。

Windows「产品版本」保留完整标签。「文件版本」采用四段数字，第三段为自 2020-01-01 起的半日数，第四段为当前半日内的秒数。程序集与应用清单的标识版本固定为 `1.0.0.0`。

## 界面更新与采集器

修改界面、卡片或小组件后，在项目根目录用普通权限运行 [Update-UI.ps1](tools/Update-UI.ps1)。脚本在 `bin\Preview` 构建，确认配置和依赖与发布目录一致，备份原程序，并通过 `--reload` 切换正在运行的界面。存在未保存的小组件修改或正在编辑名称时会推迟切换。程序未运行时只更新文件。

界面热更新会保留最近 60 秒的曲线、当前值、最低值、最高值、累计平均值、有效样本数、刷新间隔和暂停状态。新旧界面按传感器 ID 通过本机会话内的临时管道交接，接收方确认恢复后旧界面才退出。历史数据不写入磁盘。暂停期间不推进曲线时间。正常退出再打开会开始新的监控会话。

新界面在确认交接前逐项核对统计值和曲线上的每个时间戳、读数。校验失败时旧界面继续运行。更新脚本会输出成功接续的传感器数量、采样轮数和曲线点数。可运行 `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\Reload.ps1` 用离线数据复测跨进程交接和异常拒绝行为。

切换时采集器等候重连 6 秒，期间不采新样本，也不会补造读数。新界面延续托盘或前台状态，重新读取保存的布局和别名。此脚本只更新本地界面，已安装的受保护采集器保持运行。

旧编号系列中的 2.0.x 无法传出本次记录。首次从 2.0.x 升级时，可运行 `.\tools\Update-UI.ps1 -NextLaunch` 只替换磁盘上的程序，保留正在运行的界面，等下次正常启动再使用新版。

常规热更新在没有收到历史数据时会拒绝切换。仅从 2.0.x 升级时允许旧协议。未保存的硬件适配草稿会阻止热更新，在适配页保存或撤销后即可更新。

### 首次安装采集器

从普通权限的 Windows PowerShell 5.1 x64 运行以下命令。确认管理员弹窗时使用同一账户。安装脚本会校验包内文件，已有安装或同名计划任务时停止，日常更新界面无需重复安装。

```powershell
.\build.ps1 -Collector
$hash = .\tools\Install-Collector.ps1
$sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$setup = (Resolve-Path -LiteralPath .\tools\Install-Collector.ps1).Path
$arguments = '-NoProfile -ExecutionPolicy Bypass -File "{0}" -UserSid "{1}" -PackageHash {2}' -f $setup,$sid,$hash
$install = Start-Process -FilePath powershell.exe -ArgumentList $arguments -Verb RunAs -WindowStyle Hidden -PassThru -Wait
if ($install.ExitCode) { throw "Collector setup exited with $($install.ExitCode)" }
```

采集器安装在 %ProgramFiles%\Sensorium。计划任务名称为 Sensorium Collector 加当前用户 SID，无触发器，操作只指向该目录中的 Sensorium.Collector.exe。普通用户权限下可按需运行该任务，修改任务或采集器需管理员授权。[Windows 任务权限说明](https://learn.microsoft.com/en-us/windows/win32/taskschd/security-contexts-for-running-tasks)

采集器不加载界面项目中的代码，使用仅限当前登录用户和会话的本地命名管道。界面只能发出读取、恢复两种请求。传输的是带大小限制的传感器帧，保留缺失值和 0 RPM。关闭界面后，采集器在重连等待期满后释放硬件并退出。[Windows 命名管道权限说明](https://learn.microsoft.com/en-us/windows/win32/ipc/named-pipe-security-and-access-rights)

如需卸载，先关闭开机自启并退出 Sensorium。等待采集器退出后，用管理员权限在任务计划程序中删除对应用户的 Sensorium Collector 任务，再移除上述采集器安装目录。此操作无需删除个人配置。更新采集器时重新构建并安装。

## 开发

项目为 .NET Framework 4.8 x64 的 WPF 应用，可直接打开 `Sensorium.csproj`。在项目根目录运行以下 PowerShell 命令。构建使用系统自带的 MSBuild。`tests\Profiles.ps1` 使用模拟数据，无需硬件或本机历史样本。

```powershell
.\build.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\Version.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\Profiles.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\Test-Profiles.ps1
```

实机自检需要 Windows 管理员授权。程序用独立配置测试迁移和卡片操作，采集本机传感器，约一分钟后自动退出。测试输出位于 `bin\Check`，发布版不包含测试入口。

```powershell
.\build.ps1 -Check
Start-Process -FilePath .\bin\Check\Sensorium.exe -Verb RunAs -WindowStyle Hidden -Wait
```

`tests\Offline.ps1` 及以它为基础的界面测试依赖未随仓库发布的本机采样归档。离线自检使用这些历史样本，核对主页卡片、传感器名称和桌面小组件，测试报告和预览图保存在 `bin\Offline`。`Fluent.ps1` 包含离线自检，还会回放 `bin\Check\Channels-*` 的最近一次采样，验证深浅色切换和紧凑导航，生成各页面的预览图。测试不会更改 Windows 主题。

在交互桌面上运行 `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\WidgetWindow.ps1` 会短暂显示测试面板和托盘图标，核对云母背景、系统圆角、登录隐藏、穿透、淡出、托盘恢复和完整退出。生成采集器后，可在普通权限的 Windows PowerShell 5.1 中运行 [通信测试](tests/Collector.ps1)。这些测试都不启动硬件采样。

桌面毛玻璃使用 `SetWindowCompositionAttribute`。微软建议优先使用 `DwmSetWindowAttribute`。[微软接口说明](https://learn.microsoft.com/en-us/windows/win32/dwm/setwindowcompositionattribute) 在本机 Windows 版本 26300 的分层窗口上测试时，后者的系统背景只显示纯色。重新适配时可用上述窗口测试检查合成结果，测试只在自建色卡上比较条纹、红蓝背景和圆角像素，不保存屏幕图像。

| 路径 | 内容 |
| --- | --- |
| `src/Hardware/` | CPU、主板、显卡、内存和磁盘采集 |
| `src/Collector/` | 独立采集器、普通权限客户端和本机通信协议 |
| `src/Engine.cs` | 采样线程、数据缺失处理、统计与曲线 |
| `src/Sampling/` | 原始数据整理、设备适配、自动发现和传感器目录 |
| `profiles/` | 硬件适配配置模板 |
| `src/UI/` | 窗口、主页、小组件和卡片选择器 |
| `assets/` | 图标、生成脚本和程序清单 |
| `vendor/`、`tools/` | 依赖缓存与构建工具，缓存文件不随仓库发布 |
| `tests/` | 实机与界面自检 |
| `archive/` | 原始项目、早期报告、对照工具和样本，仅本机保留 |

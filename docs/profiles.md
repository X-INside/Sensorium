# Sensorium 硬件适配配置

## 在 Sensorium 中编辑

点击左侧栏底部的「设置」，再选择「硬件适配」。顶部三个设备卡片显示正在使用的配置，区分已匹配、通用采集和已关闭。编辑中的变化以预览为准，保存后才影响监控。点击标题栏的「设置」或按 Alt+← 返回，草稿会保留。

- **处理器** 可查看拓扑要求、核心温度、请求电压和能量来源，或从表格点「自定义」建立规则。
- **主板** 可查看温度来源，编辑匹配条件、电压换算和风扇映射。修改名称不影响个人别名。通道编号按芯片枚举，调整映射不会控制风扇或改变硬件电压。
- **显卡** 可查看供电拓扑要求、分路电压、电流和功率，编辑两路供电的名称。
- **自定义规则** 可点「添加规则」或按 Ctrl+F 搜索通道。选取后自动填入来源设备、通道 ID 和原始单位，可进一步限定主板、BIOS 或 CPU。可修改名称、倍率、偏移或隐藏通道。没有连接的设备也可以手动添加通道。

切换页面会保留草稿。底部提示会说明保存后保留、重置、新增或移出的项目数量。点击「保存并应用」或按 Ctrl+S 会校验配置并即时生效，编辑器保持打开。未改变读数来源或换算口径的通道保留历史。改了倍率、偏移或 ADC 编号的项目从当前样本重新统计。移出目录的项目不再保留本次历史。采样暂停时保存仍保持暂停。

「撤销更改」放弃未保存的草稿。「恢复内置规则」会先将默认配置载入草稿，保存后才移除自定义规则。每次在界面保存会把上一份文件备份到同目录的 `hardware.xml.bak`。

## 在外部编辑器或 Agent 中修改

点击「设置 → 硬件适配」右上角的 `hardware.xml`，即可用记事本打开当前进程所用的文件。悬停可查看路径，旁边的复制按钮可将完整路径交给 Agent。发布版使用 `bin/Release/profiles/hardware.xml`，预览版使用 `bin/Preview/profiles/hardware.xml`。

1. 在传感器详情中找到通道 ID、来源和设备名称。可通过「导出」查看当前分类的通道 ID。只需要给一个读数起别名时，直接右键重命名。
2. 备份正在使用的 XML 文件。用 UTF-8 文本编辑器修改并保存。在项目目录运行下方命令检查格式。
3. 程序每秒检查一次文件，校验通过后自动应用，暂停时也能同步。文件损坏或临时锁定时继续使用上次有效配置，修复后自动重试。建议先将改动保存到临时副本，用下方命令加 `-Path` 校验，最后再替换运行中的文件。
4. 如果界面已有草稿，外部修改会触发冲突提示，阻止覆盖磁盘文件。先记录要保留的草稿内容，再点击「采用文件」载入磁盘版本。也可以将文件恢复到改动前的原始内容，继续编辑草稿。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\Test-Profiles.ps1
```

检查工具也接受 `-Path 文件路径` 或 `-Preview`。它不会启动采集、检查硬件是否真的存在或确认物理接线。文件缺失时使用内置设置，文件解析失败时会在采集状态中提示并回退到内置设置。构建和热更新仅在文件缺失时创建它，已有编辑会保留。源码中的 [profiles/hardware.xml](../profiles/hardware.xml) 是新安装的模板，同时编译进程序作为默认值。

## 页面展示和实际采集

`views` 下的三个 `panel` 由 `module` 指定为 `cpu`、`board` 或 `gpu`。`description` 是模块说明。`row` 按文件顺序显示，`id` 关联读数，`name`、`source` 和 `rule` 分别控制适配页的名称、采集来源和规则说明。改变显示说明不会改变硬件读取方式。旧文件如缺少 `views`，使用内置展示说明。设备身份、匹配状态、实时读数和个人别名由本机提供。

## 修改已有模块

| 部件 | 匹配依据 | 可编辑项 |
| --- | --- | --- |
| i7-14700KF | 采集器验证处理器型号、8P + 12E 与 28 线程布局、硬件库版本，随后报告 Intel DTS 通道 | `cpu` 的 `enabled`。拓扑字段用于校验。单通道设置用下方的 `device` |
| ASUS Z790-A GAMING WIFI S | 原生模块核对厂商、型号、BIOS 2107、NCT6798D、硬件库和 PawnIO。配置还会复核型号和 BIOS | `board` 的 `enabled`、风扇索引与名称、电压的 ADC 编号、倍率、名称和候选标记 |
| RTX 4070 SUPER | 单卡，设备 ID、子系统 ID 和供电拓扑通过验证，收到实际 NVAPI 整卡输入通道 | `gpu` 的 `enabled`、`pcie` 与 `12vhpwr` 分路名称。单通道可用 `device` 细调 |

三个模块独立启用。将某个模块的 `enabled` 改为 `false`，对应部件改用通用传感器。此开关只控制采样数据的采用方式，原始采集器仍遵守自己的访问条件。默认的 7 路风扇顺序沿用本机对照结果，实际插线未逐路物理核验。+12 V、VBAT、VCCSA 保留候选标记。

例如下面一行表示从缓存中取 ADC 0 的电压并乘以 1.11。该通道仍使用 `z790a-s/VCPU`，原有卡片、别名和小组件无需重新绑定。若原始通道缺失、重复或无效，结果留空。避免同时在 `rail` 和 `device` 中对同一电压重复设置倍率。

```xml
<rail id="VCPU" input="0" gain="1.11" name="CPU Vcore"/>
```

## 为其他硬件增加映射

在文件末尾的 `</profiles>` 前添加 `device` 块。下例中的主板名、BIOS 和通道 ID 都是示例，使用时替换成目标硬件的实际信息。无需删除原有三个模块。

```xml
<device board="ExampleBoard" bios="123">
  <channel id="/lpc/example/0/fan/2" unit="RPM" name="前置进风"/>
  <channel id="/lpc/example/0/voltage/3" unit="V" name="辅助供电" scale="2"/>
</device>
```

- `device` 至少指定 `board`（主板产品名）、`cpu`（处理器全名）、`model`（原始读数所属设备的名称）之一。可再指定 `bios` 和 `enabled`。填写的条件全部精确匹配才会生效。
- `channel` 必填 `id` 和 `unit`。单位按原始采集单位匹配，例如 `V`、`RPM`、`°C`、`MiB`、`GiB`。内存与显存容量在计算后转换为显示用 GB。
- `name` 修改默认名称。个人右键设置的别名优先。`hide="true"` 从目录隐藏对应通道。`scale` 默认 1，`offset` 默认 0，结果为读数乘以倍率再加偏移。只用已校验的系数，转速不允许附加偏移。对空值不做计算。
- 两个生效的规则同时命中一个通道时，忽略冲突的更改并提示。同一帧原始 ID 重复时，丢弃该通道本帧的值，下一帧唯一时恢复。
- XML 不接受脚本、DLL 路径、寄存器地址或读写命令。新增专有硬件访问需要在 `src/Hardware` 增加经过验证的只读实现。仅修改型号或 BIOS 字段不能解除硬件检查。

## 开发与验证

`src/Hardware/Acquisition.cs` 负责原始采集，独立进程用 `SensorWire` 传回整帧。普通权限采样线程通过 `src/Sampling/SensorFrame.cs` 处理重复通道、适配匹配、ADC 换算和外部规则。目录由 `Adapters.cs` 和 `Discovery.cs` 建立。UI、统计、导出及小组件共用同一套读数。

通用路径依赖 LibreHardwareMonitor、Windows 存储温度接口和可用的 NVIDIA NVML。它保留驱动提供的标签及通道编号，不假设其他 CPU 也是 20 核或相同的风扇顺序。多显卡情况下不依据枚举次序跨来源合并。硬件没有上报的温度、VID 或供电分路不会凭空生成。

在项目目录运行以下离线测试。第一项使用模拟输入，第二项需要本机的 18 帧历史采样，第三项验证跨进程统计和曲线交接。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\Profiles.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\ReplayChannels.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\Reload.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\ProfileEditor.ps1
```

最后一项使用历史样本和单独的配置副本，验证草稿、预览、保存、回退、漏读处理和统计保留，并生成适配页预览图。

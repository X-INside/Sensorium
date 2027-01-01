# Sensorium 传感器通道核查

2026-12-31 · i7-14700KF · ROG STRIX Z790-A GAMING WIFI S，BIOS 2107 · RTX 4070 SUPER

**未发现第二个已显示温度被混合通道替代的实例。** 本机只读实测 18 轮，原始通道每轮 379 项，界面 170 项全部有效。没有重复的完整通道 ID。此次未改变风扇设置，未施加负载。与 AIDA64 的对照采用此前保存的记录。

详细 CSV 和历史对照样本仅保留在本机。以下是读数口径、复核方法和结论。

## 主板温度

| 读数 | 本机来源 | 18 轮结果 |
| --- | --- | --- |
| CPU 主板读数 | 直接读 `0x4F4` | 39–47 °C。原缓存 22 每轮均偏高，平均高 7.39 °C，最大高 10 °C |
| 主板 | SYSTIN，来源 1 仅出现在 `0x027` | 31 °C。18 轮都与 `0x027` 和独立核对的 `0x490` 相同，但本次未观察到变化 |
| PCH 芯片组 | 来源 19 未出现在本机 16 个可选温度通道中，LHM 使用备用寄存器 `0x401` | 49–50 °C。缓存 13 与直接读数 18 轮全部相同 |
| VRM 供电 | ASUS EC，bank 0 的 `0x33` | 38–39 °C。独立于 NCT 温度源选择。此前 174 轮有效配对中 173 轮与参考相同 |

来源 28 同时出现在 `0x073`、`0x075` 和 `0x4A0`。本次 `0x073` 每轮都等于 PCH，而另外两处每轮都等于 CPU 专用读数。来源 11 同时出现在 `0x077`、`0x079`、`0x07B` 和 `0x07D`，数值分布在 33–50 °C，界面未使用这组来源。虽然本次 `0x07D` 也每轮等于 PCH，仍不足以认定其物理热源或固件的合并规则。

结合 [LHM 0.9.6 的通道定义](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/LibreHardwareMonitorLib/Hardware/Motherboard/Lpc/Nct677X.cs#L258-L295)及[去重和备用寄存器逻辑](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/LibreHardwareMonitorLib/Hardware/Motherboard/Lpc/Nct677X.cs#L678-L766)，此次保留主板与 PCH 的现有映射。此前 80 轮整机对照 中，主板与 PCH 对 AIDA64 的平均绝对差分别是 0.025 °C 和 0.125 °C。

## 确认的问题和修正

- **CPU 最高线程负载**。本次 18 轮与此前 80 轮各自都等于 28 个逻辑处理器中的最高负载。旧名称容易让人理解成对同核两线程求平均后取最大值。已按[库的实现](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/LibreHardwareMonitorLib/Hardware/Cpu/GenericCpu.cs#L245-L262)改名。核心温度、频率和 VID 编号不变。
- **显存占用率**。原百分比由 LHM 通过 NVAPI 获取，容量由 NVML 获取，两次读取算出的占用率相差最大 1.0717 个百分点。现在使用同一次 NVML 返回的已用量与总量计算。采样后用新版回放 18 轮，百分比均与容量一致。[原占用率实现](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/LibreHardwareMonitorLib/Hardware/Gpu/NvidiaGpu.cs#L643-L660)
- **GPU 热点、显存结温和整卡功耗占比**。当前显卡的编号与名称相符。温度编号会随驱动返回的温度目标数变化，功耗占比编号会受负载通道数影响。已按传感器名称和类型分配原有卡片 ID。模拟了 0、1、2、4 个常规温度目标和整卡占比编号改变，均通过。[温度编号规则](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/LibreHardwareMonitorLib/Hardware/Gpu/NvidiaGpu.cs#L70-L95) · [功耗编号规则](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/LibreHardwareMonitorLib/Hardware/Gpu/NvidiaGpu.cs#L280-L296)
- **同一轮通道冲突**。之前相同 ID 会让后一个值覆盖前一个。现在有冲突的输入在当轮留空，不计入极值和平均值，恢复唯一后正常更新。已有的 GPU 总线和显存负载仍以名称区分。

## 同值、交叉验证与限制

| 读数 | 检查结果 |
| --- | --- |
| IA Cores 与 CPU 封装 | 本次 18 轮相同。分别读取 PP0 `0x597C` 和封装 MSR `0x1B1`。[采集代码](../src/Hardware/RaptorLake.cs) 中两条路径独立。历史 8 组含 CPU 原始帧的样本共 212 轮，其中 22 轮不同 |
| CPU 最热核心和 VID | 18 轮逐一复算，最热核心与 20 核最高温相同。最高 VID 和平均 VID 与逐核复算在舍入精度内一致。与 AIDA64 单项 VID 的等价关系仍未确认 |
| GPU 热点和显存结温 | 旧 80 轮对照的平均绝对差分别是 0.19 和 0.58 °C，互换后分别升至 1.95 和 2.24 °C，支持现有对应关系 |
| PCIe 与 12VHPWR | 18 轮分路功率相加均等于同帧整卡输入，按毫瓦比较。历史 114 轮中交换分路会显著增大电压、电流和功率误差。整卡功耗占比是驱动单独报告的量，未认定与 AIDA64 的 TDP 百分比等价 |
| 主板电压 | 9 路均与预定 ADC 编号和分压系数一致，不能据此证明接线。历史供电验证中 +12 V 和 VBAT 基本恒定。VCCSA 本次出现 1.280 和 1.296 V 两档，另一次对照仅 13/18 同轮相同。三路继续标为候选 |
| 风扇与 DIMM | 历史 80 轮中 7 路主板转速分别与现有对应项的平均绝对差最小。占空比按通道号配对，未单独调速验证。两把 GPU 风扇均停转，两条 DIMM 当前都是 33 °C，不能靠本次值区分物理顺序 |
| 硬盘 | 硬盘 0、1 的综合温度均与各自的 #1 相同，硬盘 2 与 #2 相同，本次 18 轮及此前 80 轮均如此。系统返回独立索引，保留显示，不把同值通道当成已确认的两个独立测温点 |

## 桌面 CPU 与两块同型号致态的复查

2026-12-31 20:17–20:18。自检版独立采集 36 轮，另一进程只读观察参考软件已开放的共享值。每轮匹配 Sensorium 发布前最后一次观察，36 轮对应 31 个不同参考帧。这里对照的是小组件所绑定通道的共享值，未逐帧读取屏幕像素。

| 读数 | Sensorium 均值 | 参考均值 | 平均差值 | 平均绝对差 |
| --- | ---: | ---: | ---: | ---: |
| CPU 主板温度与 TCPU | 39.86 | 39.86 | 0.00 | 1.06 |
| CPU 封装与 TCPUPKG | 50.61 | 48.81 | +1.81 | 4.47 |
| CPU IA Cores 与 TCPUIAC | 49.72 | 48.81 | +0.92 | 5.19 |
| E 盘综合与 THDD1 | 40.19 | 41.17 | −0.97 | 1.08 |
| E 盘温度 #2 与 THDD1TS2 | 30.39 | 30.00 | +0.39 | 0.39 |

温度均为 °C，差值按未舍入的样本计算。主板 CPU 有 29 轮相同，最大高 8 °C、低 10 °C。主板寄存器从采集到整轮发布平均经过 659 毫秒。桌面「CPU」绑定 TCPU，原顶部显示封装，二者平均相差 10.75 °C。现已将顶部对齐到主板 CPU，仍独立展示处理器内部温度，未施加固定偏移。

本机设备标识比对显示，桌面「ZHITAI 1」和「ZHITAI 2」分别绑定 E 盘的综合温度与温度 #2。C 盘对应 THDD2 和 THDD2TS2，桌面未启用。Lexar 标签绑定 THDD3TS2，本次共享值未提供该项。程序独立读取 Windows 磁盘温度，无需参考软件。这些盘符为本次实测结果，界面在每次启动时重新查询。

## 复查

在项目根目录运行以下命令。自检版使用与发布版相同的采集代码，在原有 ISA 互斥锁内额外读取固定的温度寄存器，结果保存在本机 `bin/Check/Channels-时间戳`。发布版不包含该测试入口。回放脚本按本机 170 项完整数据验证。

```powershell
.\build.ps1
.\build.ps1 -Check
Start-Process -FilePath .\bin\Check\Sensorium.exe -ArgumentList '--channels' -Verb RunAs -WindowStyle Hidden -Wait
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\ReplayChannels.ps1
```

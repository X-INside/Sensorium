# Sensorium

本机的独立 Windows 硬件监控程序，使用 C#、WPF、.NET Framework 4.8 和 x64。开发从 `README.md`、`Sensorium.csproj`、`src/` 和 `tests/` 开始。历史探测与测量资料集中在 `archive/`，按需查阅。

- 在项目根目录运行 `.\build.ps1` 生成 `bin\Release\Sensorium.exe`。加 `-Check` 可生成独立的实机自检程序。普通构建不安装驱动。
- 版本号取自根目录 `VERSION`，格式为北京时间 `v1.0.yyyyMMddHHmmss`。发布新版本时运行一次 `.\tools\Version.ps1 -Next` 或在构建、热更新时加 `-NewVersion`。同一版本的后续构建沿用该文件，Git 标签与文件内容一致。
- `src/Hardware` 负责独立采集，`src/Engine.cs` 负责采样和统计，`src/UI` 负责主页、分类、详情和偏好设置。更改传感器 ID 时考虑用户保存的卡片。
- 修改本机正在使用的适配规则时，编辑 `bin/Release/profiles/hardware.xml`，也可从「设置 → 硬件适配」复制当前文件路径。`profiles/hardware.xml` 是新安装模板。校验方法见 `docs/profiles.md`。
- 本机适配为 14700KF、ROG STRIX Z790-A GAMING WIFI S（BIOS 2107）和 RTX 4070 SUPER。主板 CPU 温度取自 0x4F4，VRM 为 EC bank 0 的 0x33。详细口径见 `docs/sensors.md`。
- 监控仅采集数据。缺失值保持为空，风扇停转的 0 RPM 是有效值。参考软件、历史样本和旧命令行工具不参与日常运行。

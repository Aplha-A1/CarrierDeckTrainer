# Carrier Deck Trainer

适用于 Windows x64 上的 Steam《Carrier Deck》1.1.4，Build 17101646。程序用于本地单人游戏。

在 GitHub 的 **Releases** 页面下载 CarrierDeckTrainer.exe，在游戏目录外运行。Windows 需要 .NET Framework 4.8 桌面组件。先启动游戏或修改器均可。进入关卡后可以按快捷键或使用主窗口。标题栏的「中 / EN」可实时切换语言。

| 按键 | 功能 |
|---|---|
| F1 | 航母无限生命 |
| F2 | 舰载机无限生命 |
| F3 | 快速整备 |
| F4 | 快速调动 |
| F5 | 快速地勤 |
| F6 | 快速起降 |
| F7 | 快速甲板维修 |
| F8 | 全部开启 |
| F9 | 全部关闭 |

F3～F7 有独立的倍率选项。F6 保留原版起降许可、空中任务与弹射器复位时限。F7 在安全员到齐后推进设备维修或灭火计时。重启游戏后功能默认全关。正常退出修改器可恢复临时速度参数。

- [中文使用说明](release/使用说明.txt)
- [English User Guide](release/User%20Guide.txt)

## 编译

在工程目录运行 Build.cmd 生成 release/CarrierDeckTrainer.exe。运行 Build.cmd -Test 可同时执行离线测试。使用 Windows 自带的 .NET Framework 编译器和 WPF。

## Version 0.9.2

This release adds fast takeoff and landing, faster deck repairs and live switching between English and Simplified Chinese. See the English user guide for controls and operating notes.

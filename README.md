# NaiwaType

NaiwaType 是一个轻量、离线的 Windows 键鼠同步桌宠引擎，起初为让本地奶蛙皮肤跟着真实输入敲键、点鼠标而开发。角色画面从本地皮肤目录加载。透明窗口支持置顶与鼠标穿透，键帽实时响应物理键位。NaiwaType 由社区独立开发。

**[下载奶蛙便携版（解压即用）](https://github.com/Chen99999999/NaiwaType/releases/download/v0.2.1/NaiwaType-v0.2.1-Windows-Naiwa.zip)** · [仅下载引擎](https://github.com/Chen99999999/NaiwaType/releases/download/v0.2.1/NaiwaType-v0.2.1-Windows.exe) · [版本与 SHA-256](https://github.com/Chen99999999/NaiwaType/releases) · [报告问题](https://github.com/Chen99999999/NaiwaType/issues)

![公开版中奶蛙用右脚踩向反转后的鼠标按钮](docs/images/naiwa-v0.2.1.png)

## 功能

- **实时键鼠同步**。物理键位驱动键帽和双手动作，鼠标点击和滚轮驱动奶蛙移步、倾身并用右脚踩下，结束后回到原位。
- **透明桌面窗口**。拖动、缩放、置顶、穿透和系统托盘。设置可记住位置，并支持按需开启登录时启动。
- **离线运行**。下载一个 EXE 即可启动。皮肤从本地目录加载，运行无需账号、网络或云服务。
- **本地皮肤**。替换角色图片，按需增加眼部、动作帧与音效。本地素材与引擎分别维护。

## 安装与使用

1. 下载奶蛙便携 ZIP，核对 Release 附带的 SHA-256 并解压整个目录，然后双击 `NaiwaType.exe`。同级皮肤会自动加载。
2. 单独下载引擎的用户可通过「右键托盘图标 → 设置 → 选择本地皮肤」加载自己的皮肤。左键可拖动窗口。
3. 单击角色互动，双击触发大笑效果。声音可在设置中切换。

| 快捷键 | 操作 |
| --- | --- |
| Ctrl+Alt+F8 | 切换鼠标穿透 |
| Ctrl+Alt+F9 | 暂停或恢复全局输入监听 |

奶蛙便携包已在 Windows 10 22H2 验证自动加载、重启和键鼠同步。便携 EXE 未进行代码签名。Windows 11、实体多显示器组合和登录自启动仍待实机验收。若快捷键被其他应用占用，可从托盘菜单操作。

## 自定义皮肤

想让角色正对屏幕，可以用 v0.2.1 引擎加载有权使用的兼容正面皮肤。双手敲键、右脚踩鼠标和松开回位都支持。[加载正面皮肤](docs/front-skin.md)。

在托盘的设置中选择本地皮肤目录。使用自创素材，或使用许可允许你处理的素材。

| 路径 | 用途 |
| --- | --- |
| idle.png | 必需。带透明通道的角色静态图，最大 1200×1200，8 MiB |
| laugh/0001.png 等 | 可选。连续编号的动画帧，30 FPS，最多 600 帧 |
| laugh.wav | 可选。动画音轨，建议使用 PCM WAV，最大 25 MiB |

工具目录里的 [本地转换脚本](tools/import_naiwa.py) 适用于兼容的本地素材目录。脚本从指定目录读取文件，使用 Pillow 离线转换。已有本地完整版皮肤的用户可直接选择其中的素材目录并保留原来的姿势、眼部图层和大笑配音。公开 ZIP 附带 Codex Voice Input 的 MIT 授权侧身皮肤和笑声。脚掌素材由同一上游帧变换而来。素材准备可在本地运行 tools/prepare_public_naiwa.py。

## 隐私

NaiwaType 通过 Windows Raw Input 获取物理扫描码、鼠标状态和指针坐标，只在运行时用来驱动动作。程序不把扫描码转换成输入文本，不记录键序列，不读取剪贴板，也不发送遥测。磁盘仅保存窗口和皮肤等设置。输入监听可随时暂停。

可识别的 Win32 密码框支持隐藏输入动画。其他类型的密码框可能无法识别。需要在共享屏幕时隐藏键帽输入反馈，可先暂停监听。

## 开发与贡献

在 Windows 上，从项目根目录运行以下命令。构建脚本使用系统的 .NET Framework C# 编译器。

~~~powershell
.\build.ps1 -Test
~~~

- [贡献指南](CONTRIBUTING.md)涵盖基本测试、桌面测试和问题反馈。
- [路线图](ROADMAP.md)列出平台验证与皮肤扩展。
- [许可](LICENSE)覆盖本项目有权许可的原创代码及文档。[第三方声明](THIRD_PARTY_LICENSES.md)记录各自的许可边界。NaiwaType 是独立开发的社区项目。

## English

NaiwaType is a lightweight, offline Windows desktop pet engine with a transparent overlay. It visualizes physical keyboard and mouse input in real time. Import a skin you have permission to use from a local folder. The portable ZIP includes an MIT-licensed Naiwa skin and loads it automatically. The standalone EXE supports local skin imports. Input state stays in memory for animation, and the app has no telemetry.

Download the portable Windows executable above and run it directly. Use Ctrl+Alt+F8 to switch click-through, or Ctrl+Alt+F9 to pause input. The v0.2.1 binary is unsigned. The portable bundle passed startup and desktop input tests on Windows 10. Windows 11 and physical multi-monitor validation are pending.

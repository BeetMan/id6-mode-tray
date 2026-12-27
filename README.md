# ID6 Mode Tray

[![Windows build](https://github.com/BeetMan/id6-mode-tray/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/BeetMan/id6-mode-tray/actions/workflows/build.yml) · [MIT License](LICENSE) · [Code signing policy](CODE_SIGNING.md) · [隐私说明](PRIVACY.md)

ID6 Mode Tray 是 ID6 笔记本的 Windows 托盘工具。点击托盘图标即可切换性能模式、开启强冷，或在[自定义配置编辑器](#编辑自定义配置)中调整功耗和风扇曲线。

请保留原厂智控中心和 `GCUBridge` 服务。Mode Tray 通过本机 MQTT 服务发送控制命令，设备控制和配置保存由智控中心负责。

[下载安装包或免安装版](https://github.com/BeetMan/id6-mode-tray/releases/latest) · [安装说明](#安装) · [命令行](#命令行)

<p align="center">
  <img src="ModeTray/assets/screenshot-popup-light.png" width="320" alt="浅色托盘面板，当前为静音游戏，狂暴模式超频开关不可用">
  <img src="ModeTray/assets/screenshot-popup-dark.png" width="320" alt="深色托盘面板，当前为狂暴 · 极速，GPU 超频已开启">
</p>

## 当前功能

- Windows 11 Fluent 风格界面，跟随系统深浅色；每种模式有自己的识别色，托盘图标和面板标志随当前模式变色
- 托盘图标左键或右键打开模式面板，带从任务栏方向滑入的打开动画（系统关闭动画效果时自动跳过）
- 切换「办公模式」「游戏模式」「狂暴 · 静技」「狂暴 · 极速」
- 显示智控中心的全部自定义配置，包括未修改和已恢复默认的槽位，打开面板或刷新时检测变化
- 编辑当前自定义配置的功耗、温度墙、显卡超频和风扇曲线，恢复默认前自动备份，支持撤销恢复（实验性）
- 在狂暴模式下切换 GPU OC +150 MHz
- 一键开启或关闭强冷
- 显示当前模式、切换进度和操作结果提示
- 设置窗口：开机自启动，以及弹窗大小（80%–130%，拖动时实时预览，重启后保留）
- 提供命令行入口，方便脚本或快捷方式调用
- 适配四边任务栏、多显示器和高 DPI，长 Profile 列表可滚动
- 支持 Tab 导航（带焦点框）、Enter/空格切换以及 Esc 关闭面板，读屏软件会播报当前模式

## 运行要求

- Windows
- 已安装并可正常运行的智控中心
- 智控中心的 `GCUBridge` MQTT 服务正在本机运行
- .NET 10 Windows Desktop Runtime（Windows 11 26H2 及更新版本请使用 .NET 10 构建；旧 .NET 8 构建在新版任务栏上无法注册托盘图标）

智控中心可从机械师官方驱动下载页获取：

```text
https://www.machenike.com/driver/download/?id=344
```

程序默认连接本机 `127.0.0.1:13688`，并向 `Fan/Control` topic 发布控制消息。它不会直接写入固件，也不安装驱动。

## 开发基准版本

当前实现基于本机安装的智控中心进行观察和验证：

- UI 包：`CCU.WinUI`
- 包版本：`5.60.60.17`
- 架构：`x64`
- 主程序：`CCUWinUI.exe`
- 发布者显示名：`AISTONE GLOBAL (SUZHOU)`

不同版本的智控中心可能调整 MQTT 端口、topic、client 信息、动作名称或配置文件结构，因此其他版本需要重新验证。

## 测试设备

已在机械师曙光 16S Ultra 7 255HX + RTX 5070 Ti 上测试通过，其他配置暂未通过验证。

## 安装

从 [Releases](https://github.com/BeetMan/id6-mode-tray/releases) 下载，二选一：

- **安装包（推荐）**：`ID6ModeTray-<版本>-setup.exe`。按用户安装，不需要管理员权限，装到 `%LOCALAPPDATA%\Programs\ID6 Mode Tray`；会添加开始菜单快捷方式和卸载项，可选开机自启动和桌面快捷方式。升级时直接运行新版安装包，会先关闭正在运行的托盘再覆盖，安装选项会被记住。没有检测到 .NET 10 桌面运行时时会提示并可打开下载页。卸载时会移除开机自启动项，`%LOCALAPPDATA%\ID6ModeTray` 下的设置会保留。
- **免安装版**：`ID6ModeTray.zip`，解压到任意目录后运行 `ID6ModeTray.exe`。

两种格式都附带 `.sha256` 校验文件。程序未签名，首次运行可能出现 SmartScreen「未知发布者」提示。

## Code signing policy

当前版本尚未签名，正在准备申请 SignPath Foundation 的免费代码签名服务。维护者 [BeetMan](https://github.com/BeetMan) 负责提交、审查外部贡献和逐次人工批准签名。详见 [Code signing policy](CODE_SIGNING.md) 和 [Privacy policy](PRIVACY.md)。自动构建仅生成未签名的验证产物，不会自动发布版本。

## 使用方式

运行 `ID6ModeTray.exe` 后，系统托盘会出现 ID6 Mode Tray 图标。点击图标即可打开面板：

- 上半部分是标准模式，当前模式带彩色描边和对勾
- 中间是 GPU OC 和强冷开关
- 下半部分列出自定义配置，点击「编辑配置文件」可查看和调整参数
- 底部按钮可刷新状态、打开智控中心、打开设置（⚙）或退出

设置保存在 `%LOCALAPPDATA%\ID6ModeTray\settings.json`，不在程序目录里，更新程序不会丢失。智控中心运行时会独占它的设置文件，读不到配置名字，所以托盘会把上次读到的名字缓存在同一目录的 `profile-names.json` 里。

自定义 Profile 会从智控中心配置目录中的 `Mode4_Profile*.json` 自动发现，和智控中心一样显示全部槽位（`Activated` 只表示该配置改过出厂值，恢复默认后会变回 `false`，不再用来过滤）。如果 `profiles.json` 中存在相同 `profileIndex` 的条目，其 `label` 可作为显示名称兜底或覆盖。打开面板或点击“刷新”时会检测 Profile 与别名变化；单个损坏的 Profile 文件不会影响其他条目。

## 命令行

可以直接用命令行切换模式：

```powershell
ID6ModeTray.exe --switch office
ID6ModeTray.exe --switch gaming
ID6ModeTray.exe --switch turbo
ID6ModeTray.exe --switch turbo:silent
ID6ModeTray.exe --switch turbo:extreme
ID6ModeTray.exe --switch custom:2
```

也可以单独切换强冷或 GPU OC：

```powershell
ID6ModeTray.exe --fan-boost on
ID6ModeTray.exe --fan-boost off

ID6ModeTray.exe --oc on
ID6ModeTray.exe --oc off
```

注意：`--oc on/off` 只在当前处于狂暴模式时可用。

切换类命令成功时输出结果（例如 `已切换：办公模式`），失败时输出 `失败：<原因>`。退出码：`0` 成功，`1` 操作失败，`2` 参数无法识别。带任何参数启动时都不会进入托盘；只有不带参数运行才会启动托盘。

### 查询与脚本集成

```powershell
ID6ModeTray.exe --status
ID6ModeTray.exe --list
ID6ModeTray.exe --status --json
ID6ModeTray.exe --list --json
```

`--list` 列出可直接传给 `--switch` 的模式 ID。`--status` 显示当前模式、狂暴模式的 GPU OC 开关和强冷状态。例如，使用自定义配置时会看到以下输出。

```text
当前：Profile 3 - 静音游戏
狂暴模式 GPU OC：不适用
一键强冷：关闭
```

办公、游戏和自定义模式下，狂暴模式的开关均显示「不适用」。进入狂暴模式后，偏移量为 150 MHz 时显示「开启（+150 MHz）」，为 0 时显示「关闭」，其他值标为「非标准偏移」。要查看当前自定义配置自己的超频开关，请运行 `--custom-status 3`（将 3 换成当前配置编号），查看 `oc-switch`。

两条查询命令均支持 `--json`，结构版本为 `schemaVersion=1`。脚本判断狂暴模式的 +150 MHz 开关是否生效时，请读取 `--status --json` 中的 **`state.turboOcActive`**。`state.turboGpuOcOffset` 是保存的偏移量，离开狂暴模式后仍可能为 `150`。状态文件读取失败时，命令返回非零退出码，并在 JSON 中提供 `error.kind` 和 `error.message`。

模式切换、GPU OC 和强冷命令使用跨进程控制锁；UI 与 CLI 或多个 CLI 进程同时发起操作时，会串行执行而不是同时写入硬件控制命令。

程序是 WinExe。脚本需要等待查询完成或读取退出码时，请使用输出重定向、管道捕获或显式等待（例如 `Start-Process -Wait -PassThru`），不要仅依赖控制台提示符的返回时间。

## 编辑自定义配置

**实验性功能。** 在面板的「自定义配置」标题旁点击「编辑配置文件」，可在以下两页调整参数。

- **性能**：PL1、PL2、PL4（保证 PL1 ≤ PL2 ≤ PL4）、CPU 温度墙、显卡功耗 (TGP)、Dynamic Boost，以及显卡超频。打开超频前会弹窗确认，打开后才出现核心、显存频率偏移；超过智控中心的提示阈值时显示警告。超频打开时 TGP 和 Dynamic Boost 由智控中心接管。
- **风扇**：风扇灵敏度、CPU/GPU 分开控制，以及两条风扇曲线（每条 10 个点）。曲线不会下降；更高温度的档位保持原值，不会像智控中心那样被压低。

**松开滑块或切换开关后，修改立即生效。** 程序会重新读取参数，发现与写入值不一致时给出提示。只有当前生效的配置可以编辑。选择其他配置时，点击「切换到此 Profile」并确认后，会立即应用该配置。

| 性能 | 风扇 |
| --- | --- |
| ![性能页中的 CPU 功耗、温度墙和 GPU 设置](ModeTray/assets/screenshot-performance.png) | ![风扇页中的灵敏度、CPU 和 GPU 独立曲线](ModeTray/assets/screenshot-fans.png) |

截图使用示例数据，具体范围以智控中心服务返回的值为准。

点击「恢复默认」并确认后，程序会先把当前参数和风扇曲线备份到 `%LOCALAPPDATA%\ID6ModeTray\backups`，再恢复出厂值。每个配置保留最近 10 份备份。点击「撤销恢复」可逐项写回最近一次备份。编辑器不支持调节电压或重命名配置。

### 命令行

```powershell
ID6ModeTray.exe --custom-status 3
ID6ModeTray.exe --custom-set 3 pl1 105
ID6ModeTray.exe --custom-set 3 fan-switch on
```

`--custom-status N` 只读：向 GCUBridge 发送 `GETSTATUS`，显示 Profile N 能否编辑，以及各参数的当前值和服务给出的范围。`--custom-set N <字段> <值>` 只修改当前生效的自定义 Profile N 的一个参数，字段可以是 `pl1`、`pl2`、`pl4`、`tcc-switch`、`tcc`、`tgp`、`db-switch`、`db`、`oc-switch`、`gpu-core`、`gpu-mem`、`fan-switch`、`fan-speed`（开关值用 `on`/`off`，`pl4` 和 `tcc` 用窗口里显示的值：瓦数和温度）。数值会被限制在服务返回的范围内，并保证 PL1 ≤ PL2 ≤ PL4。风扇曲线和恢复默认只能在窗口里操作。写入后程序会再读一次状态，有不一致就报告并返回 `1`。如果当前不是这个 Profile，命令会拒绝写入，需要先用 `--switch custom:N` 切换（切换会立即应用该 Profile）。修改只通过 MQTT 发送，与智控中心界面的做法相同，由服务自行保存；程序不会写入智控中心的文件。

## 配置文件

`profiles.json` 跟随程序复制到输出目录，用来定义默认显示项和命令映射。一个条目包含：

```json
{
  "label": "办公模式",
  "action": "OPERATING_OFFICE_MODE",
  "operatingMode": 0,
  "profileIndex": 0
}
```

字段含义：

- `label`：界面显示名称
- `action`：发送给 `GCUBridge` 的动作名称
- `operatingMode`：智控中心模式编号
- `profileIndex`：模式或 Profile 槽位编号
- `silent` / `extreme`：狂暴模式下的细分状态匹配

程序运行时还会读取智控中心自己的状态和 Profile 文件，例如：

- `MainOption.json`
- `Mode3_Profile*.json`
- `Mode4_Profile*.json`
- UWP package settings 中的自定义 Profile 别名

这些文件只用于读取状态和显示名称；Mode Tray 本身不会修改它们。

## 构建

项目使用 .NET 10 SDK 和 WPF（Fluent 主题），托盘图标使用 WinForms 的 `NotifyIcon`。Windows CI 通过 NuGet 锁文件还原依赖，运行测试并检查未签名的 ZIP 和安装包。构建及签名申请准备见 [维护说明](docs/signpath.md)。

```powershell
dotnet build ModeTray\ModeTray.csproj -c Release
```

## 测试

测试项目使用临时 Profile 和状态文件，不会修改原厂配置：

```powershell
dotnet run --project tests\ModeTray.Tests\ModeTray.Tests.csproj -c Release
```

也可以运行完整还原、测试和构建：

```powershell
ModeTray\scripts\build-and-test.ps1
```

### 干净发布包

以下命令会先执行全部测试，再生成框架依赖发布包和安装包（需要 [Inno Setup 6](https://jrsoftware.org/isinfo.php)，会在常见安装位置自动查找 `ISCC.exe`，也可以用 `-Iscc` 指定；加 `-SkipInstaller` 只生成 zip）：

```powershell
ModeTray\scripts\publish-release.ps1
```

输出位于 `artifacts\ID6ModeTray`，并生成 `artifacts\ID6ModeTray.zip`、`artifacts\ID6ModeTray-<版本>-setup.exe`（版本取自 `ModeTray.csproj`）、`release-manifest.json` 和 SHA-256 校验文件。安装包脚本在 `ModeTray\installer\ID6ModeTray.iss`。脚本只清理 `artifacts` 下的同名发布产物，不会覆盖或重启当前运行目录中的 Tray。

### MQTT 依赖

项目通过 NuGet 引用开源的 [Eclipse Paho M2Mqtt](https://github.com/eclipse/paho.mqtt.m2mqtt) 4.3.0（EPL-1.0 / EDL-1.0 双许可），干净 clone 后 `dotnet restore` 即可构建，不再需要从智控中心提取任何文件。

```xml
<PackageReference Include="M2Mqtt" Version="4.3.0" NoWarn="NU1701" />
```

该包只提供 net45 版本，在 .NET 10 下以兼容模式加载（已屏蔽 NU1701 警告）。其公开 API 与智控中心自带的同版本 `M2Mqtt.Net.dll` 完全一致，并已在本机验证可正常连接 `GCUBridge`。发布包会附带 `THIRD-PARTY-NOTICES.txt` 和 `licenses\` 下的许可证文本。

## 图标

源码中包含 SVG 图标和生成 `.ico` 的脚本：

```powershell
ModeTray\scripts\generate-icon.ps1
```

如果重新生成图标，请确认生成结果仍位于：

```text
ModeTray\assets\id6-mode.ico
```

## 日志

程序会在运行目录写入：

```text
ID6ModeTray.log
```

日志用于记录启动、MQTT 连接、命令发送、状态等待和异常信息。连续重复日志会被压缩；单个日志最大 2 MiB，最多保留当前文件和两个轮转归档。日志文件属于运行产物，不应提交。

## 已知限制

- 依赖智控中心和 `GCUBridge` 服务；如果服务未运行，切换会失败
- 当前 MQTT 地址、topic、client id、用户名和密码来自本机观察结果，可能随智控中心版本变化
- 狂暴模式的 GPU OC 开关仅支持 `+150 MHz` 和 `0 MHz`。自定义配置有独立的超频开关和频率偏移设置
- 安装包不会自动安装 .NET 运行时，只会检测并提示下载

## 发布和风险边界

本项目自有代码和资源采用 [MIT 许可证](LICENSE)。第三方组件保留各自的许可证，详见 [第三方声明](ModeTray/THIRD-PARTY-NOTICES.txt)。安装版和免安装版均随附许可证文本。

这个项目是非官方兼容工具，不包含也不应包含下列材料：

- 智控中心安装目录的 DLL、EXE、资源文件或压缩嵌入依赖
- 反编译得到的 IL、资源转储或专有源码
- 驱动构建产物、测试证书、签名文件
- OpenRGB 或其他上游项目源码快照，除非以合适的子模块或许可证方式引入

仓库中的 `.gitignore` 使用保守白名单策略，目的是避免把本地分析材料、构建产物或厂商文件误提交。

## 免责声明

ID6 Mode Tray 与设备厂商或智控中心开发方无隶属、背书或授权关系。使用前请理解它会向本机智控中心服务发送性能和风扇相关控制命令；由此产生的功耗、噪音、温度或稳定性变化需要自行承担。

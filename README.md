# 飞智底座时钟 (DockClock)

把 **Flydigi（飞智）充电底座 2 Pro**（CD2，`VID 37D7 / PID 6001`）的 162 颗 RGB 点阵屏变成一个
24 小时制时钟：上半青色显示小时，下半橙色显示分钟。

![点阵预览](docs/preview.png)

这是一个独立社区项目，与飞智官方无关。

## 特性

- **24 小时制点阵时钟**：按底座真假错位的 LED 行逐行绘制，不是简单缩放图片。
- **对时准确**：每 15 分钟上传一段 180 帧的点阵动画（每帧 5 秒），底座在两次校准之间自己走时；
  程序会记住实测上传耗时，自动调整提前量，让切换尽量落在整分钟。
- **改时间不补传**：手动修改系统时间（含 NTP 校正）后立即按当前时间重新对时，不会把那段时间的窗口一个个补发。
- **托盘常驻**：最小化/关闭收进通知区域；再次运行 exe 会唤回同一窗口。
- **可选开机自启**：写入当前用户 `Run` 项，可在界面开关，卸载时自动清理。
- **纯本地**：不联网、不收集任何数据，只与底座通过 USB HID 通信。

## 硬件与系统要求

| 项目 | 要求 |
|---|---|
| 底座 | Flydigi 充电底座 2 Pro（CD2），USB HID `37D7:6001` |
| 系统 | Windows 10 / 11 x64 |
| 运行时 | .NET Framework 4.x（系统自带，无需安装） |
| 编译 | `csc.exe`（随 .NET Framework 提供）；打安装包需要 [Inno Setup 6/7](https://jrsoftware.org/isinfo.php) |

## 使用

### 安装版

运行 `DockClock-Setup-*.exe`，按向导安装（默认装到 `%LOCALAPPDATA%\Programs\DockClock`，无需管理员权限）。
安装器不会替你开启自启，需要的话在软件窗口里打开「开机自启」。

> 安装包未签名，首次运行可能出现 SmartScreen「未知发布者」提示，确认来源后点「更多信息 → 仍要运行」。

### 从源码运行

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\DockClock.build.exe
```

首次启动会立刻把当前时间推到屏幕上；窗口里可以调亮度、「立即同步」。

## 工作原理

程序通过底座暴露的 vendor HID 接口，把「帧序列」整体写入底座：

1. 命令 `97` 声明本次要发多少包，随后用命令 `98` 分块传输（每包最多 50 字节）；
2. 数据块 = 6 字节头（帧数、帧间隔、亮度、模式、方向、调色板数）+ 每帧 162 个 LED 的 RGB；
3. 帧间隔以 20 ms 为单位，固件只负责循环播放，不会自己生成画面——所以「时钟」本质上是由电脑
   算出未来 15 分钟的每一帧再推给底座。

协议细节、点阵几何与帧格式见 [`docs/protocol.md`](docs/protocol.md)。

## 目录结构

| 路径 | 说明 |
|---|---|
| `src/` | 程序源码：`Program`（入口）、`MainForm`（界面与调度）、`Theme`/`UiControls`（视觉与控件）、`HidDock`（HID 传输）、`Wedge`（点阵字形）、`SyncSchedule`（对时）、`AutoStart`（自启） |
| `tools/` | 开发工具：`RenderTests`（回归测试）、`Probe`（只读诊断）、`IconGen`（生成图标） |
| `packaging/DockClock.iss` | Inno Setup 安装脚本 |
| `docs/` | 协议文档与预览图 |
| `build.ps1` | 编译程序与工具、生成 `app.ico` |
| `pack.ps1` | 构建 + 打安装包 |
| `install.ps1` | 把构建结果装到本机 `%LOCALAPPDATA%\Programs\DockClock` |
| `autostart.ps1`、`启用/关闭开机自启.cmd` | 手动管理登录自启 |

`*.exe`、`dist/` 都是构建产物，已写进 `.gitignore`。

## 开发与测试

```powershell
.\build.ps1
.\DockRenderTest.exe                            # 1440 个时间的帧校验 + 对时/时间跳变模拟
.\DockRenderTest.exe --preview 21:45 .\p.png    # 导出某个时刻的点阵预览
.\DockProbe.exe                                 # 只读读取底座信息，不写入任何配置
```

`DockProbe.exe` 可用于排查「找不到底座」「固件版本」「当前灯效模式」等问题。

## 打包安装程序

```powershell
.\pack.ps1                     # 产物在 dist\DockClock-Setup-1.0.exe
.\pack.ps1 -OutDir D:\out      # 另外复制一份到指定目录
```

`pack.ps1` 会自动在常见路径与 `PATH` 中查找 `ISCC.exe`，也可以用 `-Iscc <路径>` 指定。

> **注意**：如果项目放在带有「低完整性」标记的目录里（例如某些沙箱工作区），生成的安装包会继承该标记，
> 双击时可能因为无权创建临时目录而报「错误 5」。把安装包复制到普通目录再运行即可。

## 已知限制

- 电脑关机或睡眠时底座无法更新时间，会停在最后一段动画；下次启动程序后重新对时。
- 点阵只有 162 颗 LED（16 行、行宽 14→3 递减），只够显示 `HH:MM`。
- 在 Flydigi Space Station 里切换灯效、或底座的充电电量动画/智能启停，可能覆盖时钟；点「立即同步」可恢复。
- 每次校准都会重写底座的灯效存储，长期写入寿命未知。
- 卸载会删除整个安装目录（包括程序生成的设置和日志）。

## 第三方与致谢

- HID 协议参考了社区文档：[OpenFlydigi](https://github.com/mkaliaha/openflydigi)、[FlyGlow](https://github.com/PsinaDev/FlyGlow)。
- 安装包使用 [Inno Setup](https://jrsoftware.org/isinfo.php) 构建。
- Flydigi、Space Station 等名称归其各自所有者所有。

## 许可证

[MIT](LICENSE)

# PrismPaws · 棱镜猫伴

*From your desktop to your world.*

**PrismPaws Studio** 是 Windows 上位机，**PrismPaws Firmware** 驱动 ESP32-P4 外接屏幕。仓库使用 `PrismPaws` 作为项目名，源码目录沿用 `cat_pet/`。

在 Windows 桌面上养一只跟着键鼠动作的小猫。切换角色时，两只猫会碰面、拍尾巴，再交接键盘。接上 ESP32-P4 小屏，可以通过 USB 或 Wi-Fi 同步桌宠，也可以用 40 mm 分光棱镜从正面看它。断开电脑后，屏幕仍能播放本地动画。

![选猫窗口，依次为囡囡、Echo、如意、进宝、BiuBiu 和泡泡](cat_pet/picker/preview.png)

## 从哪里开始

| 想做什么 | 需要准备 | 入口 |
| --- | --- | --- |
| 在浏览器预览 | Node.js 22.15 或 24、npm | [前端预览](#在浏览器预览) |
| 在 Windows 上运行六猫桌宠 | Windows x64、Rust MSVC、C++ 构建工具、WebView2、.NET Framework 4.8 | [桌面构建与快捷键](cat_pet/README.md) |
| 把桌宠投到小屏 | WT9932P4C61-TINY、ST7102 480 × 640 屏、USB 数据线 | [P4 固件](cat_pet/embedded/README.md) · [Windows 连接版](cat_pet/embedded/windows/README.md) · [PetLink 操作](cat_pet/embedded/windows/bridge/README.md) |
| 制作棱镜底座 | 40 mm 分光立方体、V1.1 开发板及配套屏、3D 打印机 | [R8 装配指南](PrismDock_R8/README.md) · [试配件](PrismDock_R8/calibration/) · [打印盘](PrismDock_R8/print/) |
| 调整模型和动画 | Blender 5.2、Node.js | [Echo](cat_pet/model/echo/README.md) · [泡泡](cat_pet/model/paopao/README.md) · [离线图集](cat_pet/embedded/art/README.md) |

## 在浏览器预览

在仓库根目录打开 PowerShell。只预览网页无需开发板或 Rust。

```powershell
cd cat_pet
.\Frontend.cmd ci
.\Frontend.cmd dev
```

打开 [本机预览](http://127.0.0.1:1420/?cat=black&mode=3d)，在页面内试试敲键、移动鼠标或点猫头。按 `Ctrl+C` 停止。网页只接收页面内的输入。透明桌宠、全局键鼠互动和选猫器需要[编译 Windows 桌面版](cat_pet/README.md)。

## 从桌面到棱镜

<p align="center">
  <img src="PrismDock_R8/preview/01_No_Pins.png" width="49%" alt="R8 无排针底座渲染图">
  <img src="cat_pet/embedded/verification/Prism-LCD.jpg" width="23%" alt="屏幕上的垂直镜像帧">
  <img src="cat_pet/embedded/verification/Prism-Upright.jpg" width="23%" alt="透过棱镜观察的正向参考帧">
</p>

左图是 R8 底座渲染图，中图和右图分别是屏幕输出与棱镜正向参考帧。**R8 已通过数字模型和打印盘检查，尚未完成实物试装。** 先确认有无排针，再打印对应的试配件。

- 桌面端基于 [KuroCat v5.2.4](https://github.com/qianyiai/KuroCat/tree/v5.2.4)。连接版把 3D 画布交给 PetLink，后者通过 HUSB 或 Wi-Fi 传输 JPEG。普通版与连接版不能同时运行。
- P4 负责硬件解码、显示和离线动画。板载 C61 提供 Wi-Fi。仅用 USB 时可以跳过 C61 更新。使用 FUSB 烧录和查看日志，使用 HUSB 投屏和配网。
- 普通模式会显示按键气泡。输入敏感内容前按 `Alt+Shift+P` 暂停，或关闭气泡。棱镜模式会隐藏投屏气泡。参见[连接与隐私说明](cat_pet/embedded/windows/bridge/README.md)。

## 构建与验证

仓库提供源码、模型、可打印文件和离线图集。Windows 程序与固件由使用者本地编译。首次 P4 构建会生成独立的配对材料。**不要发布 `firmware/main/pair/`、`pairing.txt`、P4 固件或已配对版 EXE。** 新身份只能用于配套固件。

从仓库根目录执行以下命令即可检查主要模块，无需给硬件写入数据。

| 环境 | 命令 | 范围 |
| --- | --- | --- |
| Windows，先安装前端依赖 | `.\cat_pet\Frontend.cmd build` | TypeScript 检查和 Vite 构建 |
| Windows，.NET Framework 4.8 | `.\cat_pet\embedded\windows\bridge\build.cmd` | PetLink 编译与自测 |
| Windows，Python 3.10+ 和 `cryptography` | `python -B cat_pet/embedded/tests/prism_loopback.py` | 临时证书回环、重连、暂停、旧协议 |
| Ubuntu / WSL，GCC 和 binutils | `bash cat_pet/embedded/tests/check.sh --host-only` | 协议、断线回退、棱镜、36 种表情和 30 组换班 |
| Python 3.10+ | `python -B PrismDock_R8/src/check_files.py` | 检查 14 个 STL 和 6 个 3MF，更新检查报告 |

前端还提供自动化测试。安装依赖后，在 PowerShell 中进入 `cat_pet/KuroCat/`，执行以下命令。

```powershell
$tests = (Get-ChildItem scripts -Filter 'test-*.mjs').FullName
node --experimental-strip-types --test @tests
```

### 验证记录

2026-12-23 使用 Node.js 22.15、Rust MSVC 和 .NET Framework 4.8 构建了 Windows 普通版与 USB 连接版，58 项前端测试、选猫器与 PetLink 自测、镜像和 TLS 回环测试均通过。使用 ESP-IDF v6.1 在隔离目录编译了 P4 和 C61，并通过产物校验。此次未烧录实板或进行真实网络投屏。上次软件修订见[更新记录](cat_pet/embedded/verification/Software-20261222.md)。

### 来源与许可

保留了 KuroCat、WT_BSP 等上游项目的许可和署名。仓库使用文字版 PetLink 标题，保留 21 首内置钢琴曲。第三方素材范围及新增内容的授权状态见[第三方说明](THIRD_PARTY.md)。

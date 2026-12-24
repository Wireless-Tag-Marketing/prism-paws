# 构建 PrismPaws Studio · 棱镜猫伴

已配对版输出 `PrismPaws.exe`，通用版输出 `PrismPaws-USB.exe`。已配对版包含与本地固件匹配的配对信息，只能交给可信设备使用。

在 Windows x64 上从 `cat_pet` 根目录运行以下 PowerShell 命令。普通版源码 `KuroCat/` 已包含囡囡、Echo、如意、进宝、BiuBiu 和泡泡。连接版使用单独的 `.tools/p4-desktop/KuroCat/` 副本。

## 一键构建

退出要更新的连接版后运行 `.\embedded\windows\build.cmd`。脚本在副本缺失时从六猫源码创建，存在时沿用副本，重新注入镜像，编译前端、PetLink 和 KuroCat，执行镜像与 PetLink 自测，更新 `embedded/dist/windows/` 和校验清单。普通版和单文件 EXE 保持原样。更新普通版源码或锁文件后，按第 1 步准备新的副本。

请安装 Node.js、Rust x64 MSVC、Windows C++ 构建工具、Windows SDK 和 .NET Framework 4.8。没有配对文件时可以构建 USB 运行目录。生成两款单文件 EXE 还需匹配的配对材料，运行 `powershell.exe -NoProfile -File .\embedded\windows\package\Build.ps1`。以下是分步构建说明。

## 1. 准备源码副本

一键构建会自动完成首次复制。手动操作或更新普通版源码时，先将已有副本另存到其他位置，再向空目录复制源码。跳过依赖、生成文件和编译缓存。

```powershell
if (Test-Path .tools/p4-desktop/KuroCat) { throw 'Target already exists' }
New-Item -ItemType Directory -Force .tools/p4-desktop | Out-Null
robocopy.exe KuroCat .tools/p4-desktop/KuroCat /E /XJ /R:1 /W:1 /XD node_modules target dist .git
if ($LASTEXITCODE -ge 8) { throw 'Cannot copy KuroCat' }
```

## 2. 注入镜像，验证并编译前端

`overlay.mjs` 可以重复执行，支持从旧版单向镜像升级。只改 `mirror.ts` 或 `pet_mirror.rs` 时同样要运行它，源文件才会同步到连接版。脚本发现预期的注入点变化时会报错。

```powershell
node embedded/windows/overlay.mjs
if ($LASTEXITCODE) { throw 'Overlay failed' }
Push-Location .tools/p4-desktop/KuroCat
try {
    if (-not (Test-Path node_modules/.bin/tsc.cmd)) {
        npm.cmd ci --cache ../../npm-cache --ignore-scripts --no-audit --no-fund
        if ($LASTEXITCODE) { throw 'Dependency install failed' }
    }
    npm.cmd run build --cache ../../npm-cache
    if ($LASTEXITCODE) { throw 'Frontend build failed' }
} finally { Pop-Location }
node embedded/tests/mirror.mjs
if ($LASTEXITCODE) { throw 'Mirror tests failed' }
```

锁文件变动时请在副本中重新执行 `npm.cmd ci`。本机验证使用 Node.js 22。镜像测试覆盖了旋转、屏幕坐标镜像、换班取景、桌面气泡、暂停投屏和异步旧帧丢弃。

## 3. 编译 Windows 可执行文件

在 MSVC 环境中使用系统 Cargo，默认输出为 `.tools/p4-desktop/KuroCat/src-tauri/target/release/KuroCat.exe`。

```powershell
Push-Location .tools/p4-desktop/KuroCat
try {
    cargo build --manifest-path src-tauri/Cargo.toml --target-dir src-tauri/target --release --locked --features tauri/custom-protocol --bin KuroCat
    if ($LASTEXITCODE) { throw 'KuroCat build failed' }
} finally { Pop-Location }
```

## 与 PetLink 配套发布

使用 `embedded/windows/bridge/build.cmd` 生成同版 `PetLink.exe`，详见 [PetLink 说明](bridge/README.md)。发布时将两个 EXE 一起放到连接版的 `runtime/`，保留六猫配置、素材与对应固件的配对文件。通过上一级的 `Start-P4.cmd` 启动，目标电脑需要 WebView2 Runtime。运行 `.\embedded\windows\build.cmd` 可自动完成上述步骤，输出在 `embedded/dist/windows/`。先在托盘退出普通版，再运行 `.\embedded\dist\windows\Start-P4.cmd`。通过同目录的 `选猫.exe` 切换角色。

USB 投屏无需配对文件。要使用无线连接，请先按[固件说明](../README.md)构建 P4，再执行一键构建。构建脚本会复制同一身份的配对文件并更新校验清单。更换设备身份后需重新构建连接版。

如需单文件版，在配对材料齐全且已完成一键构建后运行 `powershell.exe -NoProfile -File .\embedded\windows\package\Build.ps1`。该脚本校验文件清单及配对身份，下载或复用微软签名的 WebView2 引导程序，再生成并自测两种安装包。详见[使用说明](package/使用说明.txt)。`embedded/dist/Windows-EXE/` 中的已配对版内含设备凭据，请勿公开整个目录。

## 桌宠与 PetLink 的通信

`--p4` 启动时，KuroCat 给子进程设置 `PETLINK_PIPE_V3=1` 和 `PETLINK_CAPTURE=1`。PetLink 在标准输出上逐行发送 ASCII 命令 `VIEW epoch prism size dx dy rotation mirror_x mirror_y` 开始采集，发送 `IDLE epoch` 停止采集。没有后一项环境变量时仍只发送 VIEW。KuroCat 通过子进程的标准输入发送小端的 32 位 JPEG 长度和 32 位 epoch，紧接 JPEG 数据。长度为零表示隐私空帧。恢复发送或切换设置时会请求新画面，丢弃旧 epoch 的 JPEG。

棱镜图像在 480×640 画布上合成。桌宠按原比例放入以 `(240 + dx, 320 + dy)` 为中心的正方形，按顺时针方向每次旋转 90°，然后沿屏幕坐标轴翻转。默认边长 416 像素，沿上下方向翻转。透明桌面只渲染一次猫和键鼠，按键气泡在取样后单独绘制回桌面。开启不透明色键背景时会额外绘制桌面场景来保留用户的色键。

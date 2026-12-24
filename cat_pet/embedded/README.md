# PrismPaws Firmware · ESP32-P4 与 ESP32-C61

[项目首页](../../README.md) · [Windows 连接版](windows/README.md) · [PetLink 操作与协议](windows/bridge/README.md) · [离线渲染](art/README.md) · [R8 底座](../../PrismDock_R8/README.md)

P4 从 USB 或 Wi-Fi 接收桌宠画面，解码后送到屏幕。未连接、暂停或长时间没有新画面时，P4 会切换到本地动画。C61 负责无线联网，使用 HUSB 投屏无需配置 Wi-Fi。

## 硬件

本工程适配 **WT9932P4C61-TINY**。上板前核对丝印、P4 版本、Flash、屏幕排线和驱动 IC。不同批次的面板可能需要不同的指令和时序，相关实现见 [pet_display](firmware/components/pet_display/)。

| 项目 | 使用的配置 |
| --- | --- |
| 主控 | ESP32-P4 最低 v3.1，Flash 16 MB DIO 80 MHz，PSRAM 200 MHz，L2 缓存行 64 字节 |
| 屏幕 | ST7102，原生竖屏 480×640，双通道 MIPI DSI，RGB565 三缓冲转 RGB888，GPIO26 使能背光，GPIO27 复位 |
| 无线 | ESP32-C61，ESP-Hosted 2.12.12，SDIO slot 1 四线 40 MHz，P4 CLK18、CMD19、D0 至 D3 接 14 至 17 |
| 复位差异 | 采用相机示例和烧录桥接表中的 GPIO52 控制 C61 EN。早期 Wi-Fi 示例写 GPIO13，若板子版本不同需核对 |
| 接口 | FUSB 用于 P4 烧录和日志，HUSB 用于高速 USB CDC 数据。板载按键 GPIO35，低电平按下 |

改版屏幕在 ST7102 的退出休眠和开屏延时完成后，通过 MIPI DCS 依次写入 `0x53 → 0x2C` 和 `0x51 → 0xFF`。开机亮度设为 100%。GPIO26 在启动扫描后保持高电平，取消旧版约 80% 的 PWM 限制。

依据 [WT_BSP 板级定义](https://github.com/Wireless-TAG-Maker/WT_BSP/blob/1ae3b30/components/wt_bsp/boards/WT9932P4C61-TINY/board.c)、[DSI 小屏配置](https://github.com/Wireless-TAG-Maker/WT_BSP/blob/1ae3b30/examples/display/dsi/README_CN.md)、[WT_Camera_Demo](https://github.com/Wireless-TAG-Maker/WT_Camera_Demo/blob/714faf5/README.md) 和 [WT_USB_Display](https://github.com/Wireless-TAG-Maker/WT_USB_Display/tree/3a0c85b)。USB 副屏仓库的示例是 10.1 寸屏，这里借鉴其 P4 硬件 JPEG 解码方式，使用板载小屏的驱动和布局。

## 在 Ubuntu 或 WSL 中构建

以下 Bash 命令从本目录 `cat_pet/embedded/` 执行。激活 [ESP-IDF v6.1 正式版](https://github.com/espressif/esp-idf/releases/tag/v6.1) 并准备 rsync、OpenSSL、GCC 和 binutils。运行 `idf.py --version` 应显示 `ESP-IDF v6.1`。脚本只生成本地文件，不写入开发板。

```bash
idf.py --version
bash tests/check.sh --host-only
work=$(mktemp -d "$HOME/cat-pet-build.XXXXXXXX")
bash scripts/build-p4.sh "$work/p4"
```

如果需要自行构建 C61 固件及校验两套输出，在同一终端继续。板上已有兼容的 ESP-Hosted SDIO 从机时，无需为试用重复烧录 C61。

```bash
bash scripts/build-c61.sh "$work/p4/managed_components/espressif__esp_hosted" "$work/c61"
bash tests/check.sh
```

- `--host-only` 使用 GCC 运行协议、断线回退、显示模式及渲染测试，无需激活 SDK。完整测试会额外核对 `dist/p4/`、`dist/c61/` 的 SHA-256、已有的 Windows 清单和配对文件。
- [六猫图集](firmware/components/pet_render/pet_atlas.bin)已包含。更新头像或底图后，在本目录执行 `node art/atlas.mjs` 和 `bash art/check.sh`。
- P4 脚本会调用 [pair.sh](scripts/pair.sh)，首次构建在 `firmware/main/pair/` 生成本地证书、私钥和令牌。后续构建沿用该身份。`dist/windows/runtime/pairing.txt` 供对应的 PetLink 使用。新生成的配对文件无法连接使用其他身份的固件。
- **妥善保管构建目录及产物。** `$work/p4` 中也有配对文件。切换工程副本或修改默认配置时使用新工作目录。P4 工程对 ESP-IDF 6.1 启用了[局部 CPU1 启动等待修正](firmware/CMakeLists.txt)，不会修改系统 SDK。

## 首次上板

1. **备份并确认目标。** 将 FUSB 接到电脑。在 Windows 安装 esptool v5，进入编译生成的 `cat_pet/embedded/dist/p4/`。将示例串口替换为实际端口，先核对芯片和 Flash 容量，保留原厂固件或自行备份。

   ```powershell
   python -m esptool --chip esp32p4 -p COM7 flash-id
   ```

2. **写入 P4。** 确认设备、容量和备份后，按本次构建的参数分段写入。

   ```powershell
   python -m esptool --chip esp32p4 -p COM7 -b 460800 write-flash '@flash_args'
   ```

   引导程序、分区表、应用的偏移分别为 `0x2000`、`0x8000`、`0x10000`。单独的 `PrismPaws_Firmware.bin` 不能从地址零写入。合并镜像 `p4-merged.bin` 从 `0x0` 开始，会覆盖段间空隙，包括 NVS 配网区。

3. **检查离线动画。** 短按板载按键依次换猫，按约 1 至 2 秒松开可切换演示。参考[离线画面](art/demo.png)、[换班](art/handover.png)和[棱镜预览](verification/Prism-Offline.png)。
4. **连接 HUSB。** 按[连接版说明](windows/README.md)编译 Windows 程序。退出普通版 KuroCat，运行 `dist/windows/Start-P4.cmd`。在 PetLink 选择 HUSB 对应的实际串口，点「连接屏幕」。通过同目录的 `选猫.exe` 切换角色。
5. **按需启用 Wi-Fi。** 通过 USB 输入 2.4 GHz 热点名称和密码，保存并重启。电脑连到同一局域网，在 PetLink 的 Wi-Fi 页选择发现的地址或手动输入 IPv4。详见 [C61 说明](c61/README.md)和 [Wi-Fi 组件](firmware/components/pet_wifi/README.md)。两颗芯片的固件和烧录接口不同。
6. **校准 40 mm 棱镜。** 屏幕朝上，从下短边看。打开[校准窗口](verification/Prism-Calibrate-zh.png)，从居中 416 × 416、垂直镜像开始，调至 UP 正读、箭头朝上、L 在左且四边完整。保存后 USB、无线和离线共用设置。按住 BOOT 约 3 秒可临时显示 IP。

## 画面传输与隐私

- 连接版只在 3D 桌宠画布完成绘制后取帧，目标上限为每秒 40 帧。桌宠闲置或睡眠时仍按原渲染节奏降帧。Windows 管道输出 480×640 基线 JPEG，USB 保留原图。Wi-Fi 可根据传输耗时减小 JPEG 尺寸，P4 用 PPA 放大到全屏。原尺寸 JPEG 由硬件直接解码到空闲的 MIPI 帧缓冲。连接时需要 Windows 桌宠持续运行，当前不传音频，也没有屏幕触摸反控。
- Windows 管道传递图像，协议不含键盘事件或桌面截图。普通投屏的按键气泡仍然可见，棱镜模式会隐藏气泡。密码保护依赖前台程序正确标记输入框，输入敏感内容前可暂停发送或关闭气泡。暂停画面或断连后设备回到本地猫，连续约 2.5 秒没有成功解码也会回退。USB 活跃时优先于 Wi-Fi。
- USB 可以写入 Wi-Fi 配置，只连接信任的电脑。NVS 配置未启用静态加密。Wi-Fi 使用 TCP 37421、TLS 1.2、固定服务器证书 SHA-256 和 32 字节配对令牌。每套构建首次生成独立密钥，重建会沿用。不要公开分享设备固件、firmware/main/pair/ 或 dist/windows/runtime/pairing.txt。固件内嵌设备私钥。换一套设备密钥时应同步更新固件和连接工具配对文件。
- 数据帧头为 16 字节。前四字节 KCAT，版本 1，类型 0 握手、1 JPEG、2 暂停、3 USB 配网、4 无线缩放能力查询、5 显示模式能力查询、6 显示控制、7 棱镜 JPEG，接两字节保留零、四字节载荷长度和四字节标准 CRC32，整数均小端。单帧上限 128 KiB。连接只接受握手后的图像，接收器丢弃积压旧帧。相关实现见 [协议解析](firmware/main/packet.c)、[双通道接收](firmware/main/link.c)、[本地渲染](firmware/components/pet_render/) 和 [Windows 画面出口](windows/mirror.ts)。

## 验证范围

[软件验证记录](verification/Software-20261222.md)说明了断线、恢复、离线演示和配网测试。实板验收时应依次检查背光与方向、按键换猫、USB 和无线传输，再测试拔线、断网、锁屏、恢复和校准。上位机曲线统计发送速率，实际提交帧数以板端日志为准。

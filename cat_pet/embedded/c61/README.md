# ESP32-C61 无线协处理器

WT9932P4C61-TINY 上的 ESP32-P4 负责屏幕、动画、USB 和应用连接。ESP32-C61 运行 [ESP-Hosted-MCU 2.12.12](https://github.com/espressif/esp-hosted-mcu/tree/098525357e19c81099f2c3769938bd877190a8f5/slave)，通过四线 SDIO 提供 Wi-Fi。只使用 USB 时可跳过 C61 烧录。已装有兼容 SDIO 从机固件的板子可先测试连接。

## 构建

在 WSL 激活 ESP-IDF v6.1 正式版，进入本仓库的 `cat_pet/embedded/` 目录，执行以下命令。

```bash
idf.py --version
bash scripts/build-c61.sh
(cd dist/c61 && sha256sum -c SHA256SUMS)
```

默认从 `firmware/managed_components/espressif__esp_hosted/` 取源码。如果 P4 在单独的 Linux 工程目录中构建，第一项参数传该组件所在的目录，第二项可指定工作目录。如果使用了 [P4 构建说明](../README.md)中的 `work` 变量，在同一终端执行以下命令。

```bash
bash scripts/build-c61.sh \
  "$work/p4/managed_components/espressif__esp_hosted" \
  "$work/c61"
```

脚本每次在工作目录新建 `build.XXXXXXXX/`，复制所需的 `slave/`、`common/` 源码，套用 [依赖锁](dependencies.lock)，把锁中 `${IDF_PATH}` 替换成当前 SDK 的相对路径。原 P4 工程及托管组件保持不变。构建日志保存在新目录的 `build.log`，有效配置位于 `slave/sdkconfig`。

脚本检查实际生成的芯片目标、Wi-Fi、SDIO 引脚、传输模式、Flash 配置及组件版本。合并镜像时还会逐段核对每个二进制文件与对应偏移。输出目录为 `dist/c61/`。

| 文件 | 用途 |
|---|---|
| `flash_args`、`flasher_args.json` | ESP-IDF 生成的参数与地址 |
| `bootloader/bootloader.bin`、`partition_table/partition-table.bin`、`ota_data_initial.bin`、`network_adapter.bin` | 按地址分段写入，保留目录结构 |
| `c61-merged.bin` | 供只接受单个镜像的工具使用，起始地址为 `0x0`。合并镜像会覆盖段间空隙，包括 NVS 区域 |
| `build-info.json`、`SHA256SUMS` | SDK 版本、组件提交、硬件参数和产物校验值 |

## 硬件核对

主机端以 [WT_Camera_Demo 的 P4C61 配置](https://github.com/Wireless-TAG-Maker/WT_Camera_Demo/blob/714faf576343bd00fe80f62b82738ddbef007800/WT9932P4C61-TINY/sdkconfig.defaults) 和 [WT_BSP 桥接接线表](https://github.com/Wireless-TAG-Maker/WT_BSP/blob/1ae3b3089bf289c1c5686f456c75742907927573/components/wt_bsp/tools/p4_flash/README.md) 为准。从机端为 ESP32-C61 固定 SDIO 引脚。当前配置使用 slot 1、四线、40 MHz 高速模式和流式接收。

| 信号 | P4 GPIO | C61 GPIO |
|---|---|---|
| CLK | 18 | 26 |
| CMD | 19 | 25 |
| D0、D1、D2、D3 | 14、15、16、17 | 27、28、22、23 |
| C61 复位 | 52 | EN，故从机端 `ESP_SDIO_GPIO_RESET=-1` |

宿主与从机的 Flash 容量独立。这里沿用 ESP-Hosted 的 [4 MB 默认配置](https://github.com/espressif/esp-hosted-mcu/blob/098525357e19c81099f2c3769938bd877190a8f5/slave/sdkconfig.defaults) 和 [C61 双 OTA 分区表](https://github.com/espressif/esp-hosted-mcu/blob/098525357e19c81099f2c3769938bd877190a8f5/slave/partitions.esp32c61.csv)，DIO、80 MHz，两个应用分区各 1536 KiB。更换板卡时先检查 Flash 容量和修订版本。

## 接板后

如需更新 C61，按 [厂商桥接流程](https://github.com/Wireless-TAG-Maker/WT_BSP/blob/1ae3b3089bf289c1c5686f456c75742907927573/components/wt_bsp/tools/p4_flash/README.md) 操作。先备份要保留的板载固件和配置。在包含 WT_BSP 的工程中通过 FUSB 执行 `idf.py p4_flash` 会把 P4 原有应用换成 USB 转串口桥。桥运行后拔掉 FUSB，接 HUSB。将以下串口名替换成桥在当前环境中的实际端口。

```bash
cd dist/c61
PORT=/dev/ttyACM0
python -m esptool --chip esp32c61 -p "$PORT" flash-id
```

先确认目标为 ESP32-C61、芯片修订版至少 v1.0，且 Flash 至少 4 MB。若容量或修订版不符合，先核对板号和分区配置。核实无误后可以分段烧录。

```bash
sha256sum -c SHA256SUMS
python -m esptool --chip esp32c61 -p "$PORT" write-flash @flash_args
```

最后拔掉 HUSB，接回 FUSB，将桌宠 P4 固件写回 P4。再用 HUSB 测试桌宠的 USB 通信，或通过 P4 应用配置网络并测试无线连接。

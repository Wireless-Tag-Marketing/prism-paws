# P4 与 C61 联网

ESP-IDF v6.1 [已经包含 Wi-Fi Remote](https://github.com/espressif/esp-idf/tree/v6.1/components/esp_wifi/remote)。本组件使用 `esp_wifi` 的 STA 接口，配合 `espressif/esp_hosted` 2.12.12 和板载 ESP32-C61。P4 工程的默认配置需包含本目录的 `sdkconfig.wifi.defaults`。

## 开发板

参考仓库中的型号为 WT9932P4C61-TINY。ESP32-P4 使用 SDIO slot 1，4 位总线，CLK 接 GPIO18，CMD 接 GPIO19，D0 至 D3 依次使用 GPIO14 到 GPIO17。C61 的 EN 接 GPIO52，依据是 [WT_Camera_Demo 的配置](https://github.com/Wireless-TAG-Maker/WT_Camera_Demo/blob/714faf5/WT9932P4C61-TINY/sdkconfig.defaults) 与 [WT_BSP 烧录桥的接线表](https://github.com/Wireless-TAG-Maker/WT_BSP/blob/1ae3b30/components/wt_bsp/tools/p4_flash/README.md)。[WT_BSP 的 Wi-Fi 示例](https://github.com/Wireless-TAG-Maker/WT_BSP/blob/1ae3b30/examples/wifi/esp-hosted/wt9932p4c61-tiny/sdkconfig.defaults) 中复位引脚写的是 GPIO13。不同批次请对照实物原理图确认，必要时更改 `CONFIG_ESP_HOSTED_SDIO_GPIO_RESET_SLAVE`。

## 联网流程

优先从 USB 配网。主机调用配网命令时，P4 将 SSID 和密码作为一条记录写入 NVS 的 `pet_wifi` 命名空间，下一次启动生效。SSID 长度为 1 到 32 个 UTF-8 字节，WPA2/WPA3 个人网络密码长度为 8 到 63 个字节。开放网络的密码留空。使用 2.4 GHz 接入点。

若没有已保存的记录，可以在 `idf.py menuconfig` 的 **Component config → Cat companion Wi-Fi** 中配置编译时备用网络。两处都留空时不发起 Wi-Fi 关联，仍可使用 USB。编译配置及二进制会包含填写的备用凭据，默认 NVS 也没有单独加密，请妥善保管。

网络初始化在独立任务中执行。设备获取 DHCP 地址后才会在串口日志显示 `STA IPv4`，断线自动退避重连。若没有 C61 固件或 SDIO 初始化失败，仍可使用 USB，修复后重启 P4。

有多个同名接入点时，固件扫描全部信道后优先尝试强信号。屏幕上的 `WI-FI JOIN` 表示正在连接，`NO AP 2.4G` 对应未找到接入点（原因码 201），`WI-FI RETRY` 表示等待重试，`WI-FI ERROR` 表示联网任务或初始化失败。连上后显示 IPv4 地址，FUSB 同时报告信道和 RSSI。切换路由器后需按新地址连接。

## C61 固件

若板载 C61 已装兼容的 ESP-Hosted SDIO 从机程序，无需重复烧录。否则按[项目的 C61 构建和烧录指南](../../../c61/README.md)准备配套固件。`scripts/build-c61.sh` 会复制 P4 使用的 ESP-Hosted 源码，并用独立的依赖锁编译和校验从机。

[厂商的烧录桥流程](https://github.com/Wireless-TAG-Maker/WT_BSP/blob/1ae3b30/examples/wifi/esp-hosted/wt9932p4c61-tiny/README_CN.md)会先通过 FUSB 临时用烧录桥覆盖 P4 应用，随后切换到 HUSB 烧录 C61，最后要改接 FUSB，重新烧录 P4 桌宠程序。两个芯片的固件和串口不同。

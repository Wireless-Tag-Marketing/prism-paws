# 六猫离线渲染

固件中的 [pet_render](../firmware/components/pet_render/) 用纯 C 将离线演示绘制到 RGB565 帧缓冲区。短按 GPIO35 对应的按键会依次切换囡囡、Echo、如意、进宝、BiuBiu 和泡泡。板端负责目光、眨眼、前爪、键名气泡、按压、表情和换班动作。离线状态下的按键与点击是演示输入。完整的桌面 3D 画面由上位机提供。

下面两张图是 480 × 640 软件帧缓冲区的拼图。测试程序在左上角写入 DEMO 标记。第六只猫的离线切换还需在更新固件后上板验证。

![点击和敲键](demo.png)

![换班时的碰面](handover.png)

## 开发

接口见 [pet_render.h](../firmware/components/pet_render/include/pet_render.h)。从同一任务调用。普通帧预留上方 32 像素供状态文字使用。RGB565 数据按小端存放，图集中零值表示全透明。图集通过 ESP-IDF 的 EMBED_FILES 链入只读区，大小 2,984,608 字节。渲染函数不额外申请堆内存，一帧 480 × 640 像素需要调用方提供 614,400 字节。

正常构建固件无需 Node.js 或原来的 Windows 工程。以下维护命令以 `cat_pet/` 为当前目录。

1. 如需更新泡泡的模型快照，执行 `node tools/portraits.mjs`，访问 `http://127.0.0.1:1421/portraits#paopao`。该页面同时导出选猫预览和 [离线底图](paopao-base.png)。底图为 660 × 610，隐藏了眼睛和前爪，方便离线渲染器绘制眨眼和伸爪动作。更改镜头或构图后需要重新标定眼睛、肩部和按键位置。
2. 执行 `node embedded/art/atlas.mjs`。脚本从 [runtime/portraits](../../runtime/portraits/) 读取前五只猫的 RGBA8 快照，再读取泡泡的离线底图，生成 [pet_atlas.bin](../firmware/components/pet_render/pet_atlas.bin)。
3. 在 x86_64 Ubuntu 或 WSL 中执行 `bash embedded/art/check.sh`。测试通过 GCC、GNU ld、AddressSanitizer 和 UndefinedBehaviorSanitizer 运行主机版渲染器，校验图集长度、每只猫的六种表情、30 组有方向的交接及毫秒计数回绕。每次交接结束后，程序逐像素核对接班猫的画面。
4. 执行 `node embedded/art/preview.mjs`，查看 `embedded/art/.check/sheet-0.png` 至 `sheet-4.png` 的待机、输入、交接、接班和泡泡表情拼图。本次使用 Node.js 22.15。

原始桌宠素材源自 KuroCat v5.2.4 和本项目的自定义形象。分发时请保留 [KuroCat 的 MIT 许可和署名](KuroCat-LICENSE)。

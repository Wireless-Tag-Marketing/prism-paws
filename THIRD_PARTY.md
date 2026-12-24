# 来源与署名

本项目在 KuroCat 基础上加入六猫外观与换班、Windows 选猫器、PetLink、ESP32 固件和 PrismDock 结构件。各目录的原始许可及署名随源码保留。仓库没有为全部新增代码、模型和结构件统一指定许可证。

| 组件 | 来源与适用说明 |
| --- | --- |
| 桌面端 | [qianyiai/KuroCat v5.2.4](https://github.com/qianyiai/KuroCat/tree/03af1abfa5ca59e7089c2562ae7a2314e10f7544)，© 2026 KuroCat Contributors。[MIT 许可](cat_pet/KuroCat/LICENSE)随源码保存。桌面代码以修改后的源码目录收录，包含上游跨平台代码，本项目主要验证 Windows x64。 |
| 选猫缩略图、固件图集及棱镜屏幕示例 | 基于 KuroCat 和六猫自定义外观。参见[运行目录](cat_pet/runtime/LICENSE)、[离线渲染](cat_pet/embedded/art/KuroCat-LICENSE)和[底座示例](PrismDock_R8/src/KuroCat-LICENSE)中的署名。 |
| 大肥鱼运行时帧 | 源自 PC2005-cloud/dsh-pet，经 QCYTSN/dsh-dafeiyu 整理。[MIT 许可及来源](cat_pet/KuroCat/src/assets/dafeiyu/LICENSE-MIT.txt)。 |
| 钢琴采样 | Alexander Holm 的 Salamander Grand Piano V3，由 KuroCat 处理并编码。[CC BY 3.0 署名及改动](cat_pet/KuroCat/src/assets/audio/piano/ATTRIBUTION.txt)。 |
| 钢琴曲谱 | [乐谱源文件](cat_pet/KuroCat/src/piano/)保留 Mutopia 等来源说明。部分肖邦与李斯特 MIDI 来源为 Zhang 等的 [ATEPP 数据集](https://doi.org/10.5281/zenodo.7088404)，按源文件标注为 CC BY 4.0，已转为[播放数据](cat_pet/KuroCat/src/piano/pianoMasterpiecesLyricalScores.ts)。 |
| 屏幕驱动 | ST7102 指令表改编自 Wireless-Tag [WT_BSP](https://github.com/Wireless-TAG-Maker/WT_BSP/tree/1ae3b3089bf289c1c5686f456c75742907927573)。[改动说明](cat_pet/embedded/firmware/components/pet_display/st7102_commands.h)与 [Apache-2.0 许可](cat_pet/embedded/firmware/components/pet_display/LICENSE.WT_BSP)。 |
| ESP-IDF、TinyUSB 和 ESP-Hosted | 构建时按 [P4](cat_pet/embedded/firmware/dependencies.lock) 与 [C61](cat_pet/embedded/c61/dependencies.lock) 依赖锁获取。各组件保留各自的授权条款。 |

## 再分发前核对

- 上游随附资料未列出 5 首现代钢琴曲的单独再分发许可，因此本仓库省略了这两组谱面数据及菜单项。[内置曲库](cat_pet/KuroCat/src/piano/pianoPieceMeta.ts)保留 21 首曲目。
- 厂商屏幕规格书、开发板 STEP、转换后的板卡网格及带板卡的完整 Blender 工程未随仓库提供。[R8 指南](PrismDock_R8/README.md)说明了如何从厂商原件在本地还原装配。仓库中的打印件和 Blender 零件工程可独立使用。
- PetLink 构建默认显示文字标题。品牌名称用于识别适配硬件，厂商标志未随仓库提供。

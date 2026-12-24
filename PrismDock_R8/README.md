# PrismDock R8 · 一体式横压条

适配 WT9932P4C61-TINY V1.1、W280BF055I-20Z 屏幕和 40 mm 分光立方体。每台用一个新底座、一片带压条的背板和一个棱镜上盖。两种板卡共用底座，底座和插片须成套使用 R8，上盖可以沿用 Slim R6。

[四步装配图](preview/00_Assembly.png) · [带针版纵剖图](preview/08_Section.png) · [分解图](preview/12_Assembly.png) · [两款背面](preview/03_Compare.png) · [Blender 零件工程](PrismDock_40_R8_Parts.blend)

## 选打印文件

| 需求 | 打印盘 | 包含的零件 |
|---|---|---|
| 无排针整机 | [Slim_No_Pins.3mf](print/Slim_No_Pins.3mf) | R8 底座、无针插片、棱镜上盖 |
| 长脚朝下的排针整机 | [Slim_With_Pins.3mf](print/Slim_With_Pins.3mf) | R8 底座、带针插片、棱镜上盖 |
| 已有 R6 上盖，想试两块板 | [Slim_R8_Upgrade.3mf](print/Slim_R8_Upgrade.3mf) | R8 底座和两种插片，装配时选一片 |
| 已有 R8 底座和上盖 | [Slides_Only.3mf](print/Slides_Only.3mf) | 两种插片 |

分件 STL 可单独打印 [底座](print/01_Slim_R8.stl)、[上盖](print/02_Prism_Deck.stl)、[无针插片](print/03_No_Pins.stl) 或 [带针插片](print/03_With_Pins.stl)。整机盘中的插片都是第 1 档。只装一种板且已有 R6 上盖时，取对应整机盘，在切片软件中跳过上盖即可。

## 先试高度

**先打与板卡对应的一小盘**，选 [带排针试配件](calibration/Pins_Fit.3mf) 或 [无排针试配件](calibration/Bare_Fit.3mf)。[看试片外形](preview/11_Gauges.png)。用与正式件一样的材料、摆放方向和切片参数。下表均为从底座外底面量到压点下表面的高度，单位为 mm。

| 试片圆孔 | 无排针 | 带排针 | 整片选择 |
|---|---|---|---|
| 1 孔 | 7.20 | 14.20 | 整机盘自带 |
| 2 孔 | 7.35 | 14.35 | [无针 2 档](calibration/matched/Bare_2_Slide.stl) · [带针 2 档](calibration/matched/Pins_2_Slide.stl) |
| 3 孔 | 7.50 | 14.50 | [无针 3 档](calibration/matched/Bare_3_Slide.stl) · [带针 3 档](calibration/matched/Pins_3_Slide.stl) |

断电后，先不接排线。让板卡元件朝上，试片的圆孔在下，短臂朝向板子。从白色 J1 端试套约 7 mm，让下托面贴 PCB 底面，上压点越过板边或排针短脚。**从 3 孔往 1 孔试，选择能顺畅进退、上下余量最小的一档。** 有阻力就退出，别用力刮过焊点。2、3 档只抬高压点，USB 孔位、导槽和插榫不变。换档时在整机盘中删掉原插片，再导入对应的替换 STL，重新安排位置。

试片只检查 J1 附近的局部高度。还需检查两整排焊点，最高的中间焊点也要通过压条前端。若 3 孔也卡住、板子弯曲或需要按压才能前进，先停下核对短脚和焊锡高度。

## 打印和装配

- 各打印盘是毫米制几何模型，未绑定打印机或耗材。100% 原尺寸导入，保留零件独立。底座开口朝上，上盖棱镜槽朝上，插片的双 USB 外表面贴热床，长梁竖直打印。渲染图用颜色区分版本，实际单色即可。
- 建议从 0.4 mm 喷嘴、0.16 mm 层高、3 至 4 道墙开始。压条较长，降低细小截面处的速度，确认层间结合良好。检查两个 USB 孔之间约 0.81 mm 的细筋、止退键下沿、导槽上沿和固定孔顶面的切片。若需要支撑，仅局部添加，并清理孔内残留。
- 以猫爪和 J1 为前，双 Type-C 为后。无针插片内侧有一个凸点，带针版有两个。试片的孔数表示档位，和正式插片的凸点含义不同。

1. **先空配。** 插片从背面沿两边的三对导槽平推。突出较长的矩形榫要进入 J1 旁的固定孔。挡板外表面与底座背面齐平时，上盖应能完全落平。取下盖板，再将插片水平抽出。
2. **在壳外装板。** 断电接好白色 J1 的 100 mm 排线，确认触点方向。板卡元件朝上、排针长脚向下，从压条开口端把 USB 端推向挡板。两排针在下托臂外侧，microSD 卡座走让位槽。对齐两侧后，检查四处压点。参考 [插片内侧](preview/04_Slides.png) 和 [托臂与开发板](preview/06_Hold.png)。
3. **整组水平推入。** 托住板和挡板，将 J1 一端先送入底座，排线自由端留在上方，沿槽推到齐平。确认长脚不顶地、板面平、两只 USB 都对中。挡板封住 microSD 取卡口，外伸的卡片应先取下。[推入位置](preview/05_Install.png)
4. **接屏。** 排线由 J1 向前绕回，从压条中间越过 J2 和屏蔽罩，在靠 USB 一侧向上折返到屏端。让弯曲处保持圆顺，避开按键和四根支柱。把屏幕放到四柱上，检查四角都平稳。[排线走向](preview/07_Routing.png)
5. **盖好再放棱镜。** 猫爪朝前，把靠按键孔的一对内侧通风槽对准插片的止退键，竖直落盖。确认四边平整，再放入棱镜。上盖靠自重落座，平放时限制退出。拔线时扶住挡板，搬动或拆卸前先取下棱镜。拆板时先取盖、断开屏端排线、移出屏幕，再抽出整组。

## 配合尺寸

| 项目 / mm | 无排针 | 带排针 |
|---|---|---|
| PCB 下表面 | 5.60 | 11.20 |
| 压点接触对象 | 两侧前后 PCB 板边 | 两排首末短脚，厂家突出约 1.41 |
| 双 Type-C 中心高度 | 8.87 | 14.47 |
| 支承 | 六处支承台，外侧细托边辅助送入 | 插片下托臂，右臂避开 microSD |
| 排针长脚与内底 / 后门槛的净距 | — | 0.66 / 0.51 |

- 外壳 56.8 × 96.7 × 30.4。屏幕内腔 46.7 × 67.0，四根支柱从支承肩起高 7.10。棱镜槽 40.60 × 40.60，深 3.20。上盖与 Slim R6 逐个三角面比对一致。
- 矩形插榫截面 3.24 × 2.80，端部收窄导入。固定孔 3.98 × 3.40，挡板齐平时插入约 4.18。两条压梁中间贯通。上下限位和前后止退均靠打印件的几何配合，无弹性卡扣、紧固件、胶或软垫。
- 每个 Type-C 开孔 11.65 × 7.40，中心距 12.455。母座端面距挡板外表面约 4.41。已测试的插头胶壳模型为 11.0 × 6.6、圆角半径 1.9。更大的插头请先试配。

## 已验证的范围

Blender 5.2.1 用[开发板 V1.1 STEP](https://res.8ms.xyz/wiki_assets/WT9932P4C61-TINY/WT9932P4C61-TINY_3D_V1.1.step) 的网格缓存复核两个标称版本。用各实体的包围盒沿行程扫过，检查板卡进入插片 76 mm、整组进入底座 85 mm 的空间。插片另按 0.25 mm 检查 341 个位置，排线按 0.50 mm 检查 171 个位置。名义接触面在检测时留出 0.012 至 0.015 mm 数值偏移。四个压点另用射线实测，未检出预期接触以外的相交。2、3 档替换件检查了网格、压点高度和就位配合。

盖板固定不动时，从挡板齐平位置向后约 0.21 mm 碰到止退结构，向前约 0.22 mm 碰到底座止挡，向上约 0.30 mm 碰到限位。这是刚体模型结果。R8 尚未实打，无法从模型判断焊锡形状、层纹、长梁翘曲和摩擦力。屏幕沿用已试配的 R6 支承尺寸，渲染中的屏顶按柱顶以上 4 mm 示意，屏端插座为估测外形。排线按宽 16.1、厚 0.30、两端各插入 3.5 mm 估算，验证采用预弯曲路径，未模拟材料回弹。

[装配复核记录](src/mesh_check.json) · [网格和打印盘检查](src/print_check.json) · [Bambu Studio 读回结果](src/bambu_check.json) · [建模脚本](src/build.py) · [屏幕示例图许可](src/KuroCat-LICENSE)

## 编辑与重建

直接打印可使用上面的 3MF 和 STL。需要编辑网格时，用 Blender 5.2.1 打开 [PrismDock_40_R8_Parts.blend](PrismDock_40_R8_Parts.blend)。场景 01 包含底座、上盖和两种一档插片，场景 02 包含六个试配件，场景 03 包含四种二、三档替换插片。14 个零件可独立编辑。场景按毫米显示，零件位置便于对照，实际打印排版请以 3MF 为准。

[建模脚本](src/build.py) 从参数生成零件。手动修改 Blender 工程后请另存，运行脚本会覆盖同名输出，且不会读取手改的网格。以下 PowerShell 命令均从本目录运行，按实际安装位置调整 Blender 路径。

### 重建打印件

无需开发板 STEP。仅生成 14 个 STL 和 6 个 3MF 时使用 `--geometry`，如需同时生成可编辑零件工程，将它换成 `--parts-blend`。

```powershell
$blender = 'C:\Program Files\Blender Foundation\Blender 5.2\blender.exe'
& $blender -b --factory-startup --python-exit-code 1 --python .\src\build.py -- --geometry
```

使用 Python 3.10 或更高版本检查打印文件，命令会更新 `src/print_check.json`。安装了 Windows 版 Bambu Studio 时，还可运行第二条命令读回打印盘，更新 `src/bambu_check.json`。如安装路径不同，请先调整 [读回脚本](src/bambu_readback.py) 中的 `BAMBU`。

```powershell
python -B .\src\check_files.py
python -B .\src\bambu_readback.py
```

### 可选：重建带开发板的完整装配

1. 从厂商获取 [WT9932P4C61-TINY V1.1 STEP](https://res.8ms.xyz/wiki_assets/WT9932P4C61-TINY/WT9932P4C61-TINY_3D_V1.1.step)，按原文件名放在本目录。[转换脚本](src/prepare_step.py) 校验指定版本的 SHA-256。若不匹配，请核对文件版本、坐标系和元件编号。
2. 在独立 Python 环境中将 STEP 转为网格缓存，再用 Blender 生成完整工程。下方命令跳过渲染，省略末尾的 `-- --no-render` 可重新生成 12 幅场景图。

```powershell
python -m venv .venv-step
.\.venv-step\Scripts\python.exe -m pip install cadquery-ocp-novtk==7.9.3.1.1
.\.venv-step\Scripts\python.exe -B .\src\prepare_step.py .\WT9932P4C61-TINY_3D_V1.1.step
$blender = 'C:\Program Files\Blender Foundation\Blender 5.2\blender.exe'
& $blender -b --factory-startup --python-exit-code 1 --python .\src\build.py -- --no-render
```

完整工程 `PrismDock_40_R8.blend` 默认打开场景 05。01、02 为整机，03 对比两种接口位置，04 显示插片内侧，05 至 07 展示推入、承托和走线，08 至 10 为打印排版，11 是试配件，12 是分解装配。[装配页](preview/00_Assembly.html) 和 [矢量剖面](preview/08_Section.svg) 分别保存两张图解的源文件，独立于建模脚本。

厂商 STEP、`src/WT9932P4C61-TINY_V1.1.json.gz` 网格缓存和含开发板的完整工程仅在本地使用，已列入 [.gitignore](.gitignore)。参考电子件不进入打印文件或零件工程。

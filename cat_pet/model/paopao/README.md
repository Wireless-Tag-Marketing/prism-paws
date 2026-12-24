# 泡泡 · 美短银虎斑加白

[打开 Blender 模型](Paopao.blend) · [查看 Cycles 渲染图](Paopao.png) · [桌宠外观参数](../../KuroCat/src/paopao.json)

按两张实拍制作。睁眼照用于确定宽脸、灰绿色眼睛、眼线、粉鼻和白爪，闭眼照用于校对额纹、鼻头深色斑、嘴边不对称斑点和体侧银黑花纹。照片没有拍全背面和尾巴，模型沿可见花纹补全背纹和环尾，坐姿沿用桌宠比例。红项圈、银色鱼牌和金铃铛在集合 04 中，可单独隐藏。

## 查看与编辑

使用 Blender 5.2.1 制作。文件内已保存毛色、相机、灯光及中文名牌网格，无需原图和外部字体。按 F12 可渲染主相机。集合 05 另有正面、斜侧面及背面相机。短毛几何节点只在渲染时启用。

集合 01 中的 `Paopao.Body` 是连续的头身网格。左右耳分别为 `Paopao.Ear.L` 和 `Paopao.Ear.R`。在编辑模式调整基础网格，保留原点和朝向。毛色存储在顶点颜色属性 `Coat` 中。集合 02 与 03 包含五官、腿爪和尾巴，桌宠在运行时单独生成这些活动部件。

## 导出到桌宠

先保存模型，再从 `cat_pet` 根目录执行以下 PowerShell 命令。

```powershell
$blender = 'C:\Program Files\Blender Foundation\Blender 5.2\blender.exe'
& $blender --background --factory-startup model/paopao/Paopao.blend --python-exit-code 1 --python model/paopao/export_mesh.py
npm.cmd --prefix KuroCat run build
```

[导出器](export_mesh.py) 会把头身和右耳的顶点、三角面、线性 RGB 毛色及面部与项圈的贴合数据写入 [paopaoMesh.json](../../KuroCat/src/paopaoMesh.json)。桌宠两侧复用同一耳模。普通版与 P4 连接版的构建步骤见[桌宠说明](../../README.md)。

## 从脚本重建

以下命令使用本机微软雅黑粗体生成鱼牌。重建会覆盖 `Paopao.blend`、`Paopao.png` 和导出的网格。手工编辑后的模型请先另存副本。

```powershell
& $blender --background --factory-startup --python-exit-code 1 --python model/paopao/build_paopao.py -- render
```

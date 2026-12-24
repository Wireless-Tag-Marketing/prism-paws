# Echo · 橘白虎斑

[打开 Blender 文件](Echo.blend) · [查看 Cycles 渲染图](Echo.png) · [查看伸爪画面](Echo-mouse.png) · [对比七组桌宠动作](Echo-motion.html)

使用 Blender 5.2.1 LTS 制作。四张实拍参考中，正面坐姿用于确定眼距、耳位和白鼻梁，侧坐与侧卧用于确定背部的浅虎斑、白胸、白腿、肉垫和环尾。保留了原桌宠的圆润比例。照片没有完整展示背面，背部纹路按两侧可见花纹延伸。文件不依赖原照片或外部贴图。

## 在 Blender 中编辑

- 集合 01 的 `Echo.Body` 是头和躯干连成的一张网格，`Echo.Ear.L` 和 `Echo.Ear.R` 是独立耳朵。网格的 `Coat` 颜色属性保存毛色。细短毛由几何节点生成，仅在最终渲染中启用。
- 集合 02 至 04 分别放置五官与胡须、腿爪与尾巴、红项圈与蓝鱼牌。隐藏集合 04 的视口和渲染可查看无项圈版本。
- 集合 05 包含主相机、正面、斜侧、背面相机和棚灯。在 Blender 中按 F12 渲染当前相机。当前文件是可编辑坐姿，动画由桌宠引擎负责。

## 检查动态接缝

桌宠伸爪时，[3D 动作代码](../../KuroCat/src/catEngine3d.ts) 根据肩膀和爪掌的位置生成前腿。调整胸廓后，应检查伸向鼠标、收爪和举爪的过渡帧。肩根的第一圈顶点应留在躯干内，腕部的圆形末端应藏在爪掌内。提起时检查后爪是否贴住臀部，睡下时检查卷尾下缘。

[动作对比页](Echo-motion.html) 保存了本次修正前后的同视角画面，可以离线打开。页面中的图片是固定快照，重新导出网格不会自动更新。选猫界面使用[坐姿缩略图](../../runtime/portraits/orange-tabby.png)。

## 更新桌宠

以下 PowerShell 命令从 `cat_pet` 根目录运行。编辑后先保存模型。导出使用头身和右耳的局部基础网格，保留原点和朝向，在编辑模式下调整顶点。桌宠两侧复用同一耳模。

```powershell
$blender = 'C:\Program Files\Blender Foundation\Blender 5.2\blender.exe'
& $blender --background model/echo/Echo.blend --python-exit-code 1 --python model/echo/export_mesh.py
npm.cmd --prefix KuroCat run build
```

[导出器](export_mesh.py) 会写入 [echoMesh.json](../../KuroCat/src/echoMesh.json)，其中包含头身、耳朵的三角网格和面部深度、项圈半径采样。3D 模式读取这些数据。运行时毛色和五官比例由 [echo.json](../../KuroCat/src/echo.json) 与 [毛色着色器](../../KuroCat/src/furShader3d.ts) 控制。单独在 Blender 中修改顶点颜色、腿爪或鱼牌不会改变运行时对应的动态部件。桌面版与连接版的构建步骤见[桌宠说明](../../README.md)。

执行 `node tools/portraits.mjs` 并打开 [只导出 Echo](http://127.0.0.1:1421/portraits#echo)，即可更新 660 × 614 的选猫图。离线图集使用同一构图，若眼位和爪位发生变化，须重新标定 [atlas.mjs](../../embedded/art/atlas.mjs) 和 [pet_render.c](../../embedded/firmware/components/pet_render/pet_render.c)。验证方法见 [离线渲染说明](../../embedded/art/README.md)。

## 从脚本重建

以下命令会覆盖现有的 `Echo.blend`、`Echo.png` 和导出的网格。如果手工修改了模型，请先另存副本。只重新导出已编辑模型时使用上面的 `export_mesh.py`。

```powershell
& $blender --background --factory-startup --python-exit-code 1 --python model/echo/build_echo.py -- render
```

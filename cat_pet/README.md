# PrismPaws · Windows 六猫桌宠

[项目首页](../README.md) · [P4 连接版](embedded/windows/README.md) · [模型与图集](embedded/art/README.md)

## 编译普通版

以下命令在本目录 `cat_pet/` 下执行。准备 Windows 10 或 11 x64、Node.js 22.15 或 24、npm、Rust x64 MSVC、Visual Studio C++ 构建工具、Windows SDK、.NET Framework 4.8 和 WebView2 Runtime。首次构建需要获取 npm 与 Cargo 依赖。

```powershell
.\Frontend.cmd ci
.\Build-Desktop.cmd
.\Start-KuroCat.cmd
```

[构建脚本](Build-Desktop.cmd)使用系统工具链，运行前端检查、编译选猫器并将生成的 `KuroCat.exe` 复制到 `runtime/`。重新构建前请从托盘退出桌宠并关闭选猫器。若使用 WSL，请在 Windows 终端运行上述命令。

只预览网页时，完成第一步后改用 `.\Frontend.cmd dev`，访问[本机预览](http://127.0.0.1:1420/?cat=black&mode=3d)。只验证前端时，使用 `.\Frontend.cmd build`。修改 `package-lock.json` 后请重新运行 `.\Frontend.cmd ci`。

## 选猫

构建完成后双击 `选猫.exe`，点一只猫或按数字键 1–6，按 Esc 取消。也可以双击 [Start-KuroCat.cmd](Start-KuroCat.cmd) 启动上次的猫。拖动猫咪调整位置，右键猫咪或托盘图标打开菜单，选择退出即可结束。

| 选猫窗口内按键 | 名牌 | 外观 | 原版菜单中的名称 |
| --- | --- | --- | --- |
| 1 | 囡囡 | 棕红色索马里猫，绿眼睛、蓬松尾巴 | 囡囡 · 索马里猫 |
| 2 | Echo | 奶橘虎斑、白鼻梁、白胸和四只白爪 | Echo · 橘白虎斑 |
| 3 | 如意 | 蓝白长毛猫，白胸口、白爪尖 | 如意 · 蓝白长毛猫 |
| 4 | 进宝 | 蓝灰色英国短毛猫，圆脸铜眼 | 进宝 · 英短猫 |
| 5 | BiuBiu | 原版黑猫 | 经典小黑猫 |
| 6 | 泡泡 | 银黑虎斑、白鼻梁、鼻旁小斑、灰绿眼睛和白爪 | 泡泡 · 美短银虎斑加白 |

也可以右键桌宠，打开「外观与互动 → 角色外观 → 常驻伙伴」，或从托盘图标的「角色外观」切换。项圈颜色由所有猫共用，默认红色。名字和鱼形名牌材质按猫分别保存。原版的其他角色仍可选。

### 泡泡模型

[Blender 5.2 源文件](model/paopao/Paopao.blend) · [材质渲染图](model/paopao/Paopao.png) · [待机](runtime/portraits/paopao.png) · [伸爪](model/paopao/Paopao-mouse.png) · [编辑与导出](model/paopao/README.md)

泡泡使用独立的 `paopao` 角色和银色鱼牌。头身与耳朵的毛色保存在 Blender 顶点中，前腿的虎斑随关节一起弯曲。照片没有拍全的背面和尾巴按体侧斑纹补全。P4 连接版请使用连接版生成的 `embedded/dist/windows/选猫.exe`。如果桌面还开着旧版，先在托盘退出桌宠，再打开选猫器按 6。

### Echo 模型

[Blender 5.2 源文件](model/echo/Echo.blend) · [材质渲染图](model/echo/Echo.png) · [桌宠截图](runtime/portraits/orange-tabby.png) · [编辑与导出](model/echo/README.md)

Echo 继续使用 `orange-tabby`，原有名牌和选猫配置均可沿用。3D 桌宠加载 Blender 导出的头身和耳朵，眼睛、爪子、尾巴和名牌由桌宠引擎驱动。换班沿用分层动作，轮廓会和常驻模型略有差异。

### 老吴换班

桌宠运行时，保持 3D 默认正面视角并开启「老吴换班」，在选猫窗口或原版菜单选另一只猫。六只猫之间的 30 种交接都支持。新猫从右侧走来，拍尾巴、对峙，再坐到键盘前。整个动作约 5 秒。靠近屏幕右边时，开头可能只看到来猫伸出的爪子。把猫往左拖一点再切换，可以看到更多进场动作。

首次启动、重复选中同一只猫、2D 模式、旋转到其他视角、暂停或隐私保护、拖动、探头、喂食和钓鱼期间会跳过换班。需要动画时，先回到正常桌面状态，再选另一只猫。连续切换以最后一次选择为准。

换班沿用原版的分层动作素材。泡泡和 Echo 共用虎斑动作，分别绘制银黑和橘白花纹。囡囡、如意、进宝分别用长毛、白胸和短毛动作重新着色，毛尖、脸型和尾巴的轮廓会与常驻 3D 模型略有差异。两个角色各自读取名牌和材质。若关闭项圈或隐藏名牌，动画同步尊重该设置。

## 互动

| 操作 | 效果 |
| --- | --- |
| 在任意普通窗口按 A、K，移动或点击鼠标 | 猫爪敲键，对应键帽上方短暂显示键名，目光和爪子跟随鼠标 |
| 点猫头、鼻子或下巴 | 触发不同的互动 |
| Alt + Shift + 1 / 2 | 开心 / 生气 |
| Alt + Shift + 3 / 4 / 5 | 戳鼻 / 挠下巴 / 眩晕 |
| Alt + Shift + 6 / 0 | 打盹 / 唤醒 |
| Alt + Shift + P | 暂停或恢复键鼠同步 |

## 配置与隐私

- 通过选猫器或 [Start-KuroCat.cmd](Start-KuroCat.cmd) 使用便携配置。首次启动会复制[配置模板](runtime/defaults.json)和[三款自定义外观](runtime/cats.json)到 `.local/kuro-cat-pet/`。WebView2 缓存在 `.local/WebView2/`。直接运行 `runtime/KuroCat.exe` 会使用系统用户目录里的配置。
- 模板默认关闭开机自启、打字音、MCP 和 OBS，开启按键气泡和密码框保护。屏幕共享或普通投屏时他人也能看到键名，密码框保护依赖应用正确标记输入框。输入敏感内容前按 `Alt+Shift+P` 暂停，或关闭气泡。
- 程序按小时汇总敲键和鼠标点击次数，见[统计实现](KuroCat/src-tauri/src/activity_stats.rs)。不要分享 `.local/` 中的配置、统计与缓存。桌面端仍保留上游更新检查，安装官方更新可能覆盖本地修改。

## 开发

[KuroCat/](KuroCat/) 直接包含基于 [v5.2.4](https://github.com/qianyiai/KuroCat/tree/v5.2.4) 修改的源码，可直接在本仓库中开发。请保留 [MIT 许可和署名](KuroCat/LICENSE)。连接版的镜像代码只注入独立副本，参见[连接版构建步骤](embedded/windows/README.md)。

执行 `node tools/portraits.mjs` 后，可以打开 [30 种换班检查](http://127.0.0.1:1421/handover) 或 [3D 手动换班预览](http://127.0.0.1:1421/portraits#test)。前者逐组检查 9 个时间点，后者支持连续换猫、按键气泡测试。两者都不写入桌宠设置或缩略图。桌面调试时，设置进程环境变量 `KUROCAT_TRACE_HANDOVER=1` 并重定向标准错误，可记录换班舞台的序号、起止和时间戳。正常运行默认关闭。

### 移植入口

[选猫窗口](picker/Picker.cs)使用 WPF，运行 [picker/build.cmd](picker/build.cmd) 重新编译。它只修改当前配置的 `catBreed`。黑猫、Echo 和泡泡使用内置角色，另外三只使用自定义外观。更改模型后，可执行 `node tools/portraits.mjs`，打开 `/portraits#paopao` 只导出泡泡的头像和离线底图，或用 `/portraits#echo` 只导出 Echo。打开 `/portraits` 会重新生成全部六张头像并覆盖离线底图。`/portraits#test` 只预览，`/handover` 检查全部换班组合。按 q 和回车关闭服务。日常选猫无需启动网页服务。

| 功能 | 源文件及调用位置 |
| --- | --- |
| 系统输入和隐私 | [input_hook.rs](KuroCat/src-tauri/src/input_hook.rs) 负责键鼠事件、暂停和表情快捷键，[privacy.rs](KuroCat/src-tauri/src/privacy.rs) 负责识别密码框 |
| 事件分发 | [main.ts](KuroCat/src/main.ts) 的 `handleKuroInput` 处理 `kuro-input`，`kuro-pet-interaction` 转交给 [petInteraction.ts](KuroCat/src/petInteraction.ts) |
| 角色与外设 | [catEngine3d.ts](KuroCat/src/catEngine3d.ts) 中的 `onKeyDown`、`onKeyUp`、`onGlobalMouseMove`、`onMouseDown`、`onMouseUp` 和 `onCatTapAtClientPoint` 驱动模型。[keyboard3d.ts](KuroCat/src/keyboard3d.ts) 和 [keyboardLayout.ts](KuroCat/src/keyboardLayout.ts) 定义键盘 |
| 窗口与配置 | [lib.rs](KuroCat/src-tauri/src/lib.rs) 管理桌面窗口和启动流程，[config.rs](KuroCat/src-tauri/src/config.rs) 定义设置和默认值 |
| 换班 | [cast.ts](KuroCat/src/handoverLite/cast.ts) 定义角色和动作素材的对应关系，[coatLayer.ts](KuroCat/src/handoverLite/coatLayer.ts) 处理毛色，[scene.ts](KuroCat/src/handoverLite/scene.ts) 分别合成两只猫，[accessories.ts](KuroCat/src/handoverLite/accessories.ts) 绘制名牌 |

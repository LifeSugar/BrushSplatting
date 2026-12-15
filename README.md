# Brush Splatting

Unity 2022.3.62f3 · Embedded URP 14.0.12 · Windows DX11 · Linear · HDR · Deferred

## 从构图开始

打开菜单 **Brush Splatting → Pyramid of skulls**。在 Game 视图用 5∶4 查看《骷髅金字塔》，其他场景用 16∶9。Unity 独立播放器启动时进入柑橘静物，按 4 切换到头骨。

选 **Brush Splatting → Edit camera curves**。相机上的 **Brush Guides** 面板在编辑模式提供取景预览。拖动金色端点和青色手柄，或展开 Curves 修改坐标。左下角是原点。移动相机或物体后点 Update camera preview 刷新底图。Inspector 的预览分辨率较低，最终效果以 Game 视图为准。场景中自由观察的 Scene 相机不继承主相机的曲线和调色。

| 调节项 | 作用 |
|---|---|
| Radius / Strength | 单条曲线的影响半径和权重，半径以画幅高度为单位 |
| Influence | 全部曲线的方向权重，降到零可以对照几何与光照本身的走向 |
| Protect Edges | 强轮廓保留原有切线的程度，降低后可以让曲线跨越轮廓 |
| Sweep | 增强引导区域里的长笔，压低零散小笔的覆盖率 |
| Reference Aspect | 设计曲线时的宽高比，改变窗口大小时按画幅高度保持形状 |
| Brush Palette | 可选的相机局部笔触大小、颜色、颜料起伏与画布纹理。头骨场景使用 Size 2.12、Chroma 0.70、Exposure −0.76 EV |
| Size Range | 在 Select renderer settings 中调节三档笔距和长宽的分布，默认 0.76 |
| Simplify | 减少平缓区小笔触，降低抖动并延长笔画，默认 0.70。过高会损失局部细节 |
| Drag / Variation | 两端取色的混入量与逐笔冷暖变化 |
| Persistence | 运动矢量重投影的历史权重。快速运动时若有拖影，可降低或归零 |

曲线固定在相机画幅上。六条引导线分别处理帷幕、额头和桌布。曲线变化后会重建一张高度 96 像素的方向场，矢量按双角累加，方向反转不改变笔轴。脚本直接修改 curves 数组或 referenceAspect 后需调用 Invalidate()。运行时持续动画控制点会增加 CPU 重建与上传成本。移动物体不会带着曲线一起运动。

## 播放与检查

| 按键 | 功能 |
|---|---|
| 1 / 2 / 3 / 4 | 柑橘静物、基本几何体、交叉遮挡、骷髅金字塔 |
| G / V | 启停曲线、查看方向场 |
| [ / ] | 每次降低或提高 0.1 的 Simplify |
| Tab / S | 开关绘画效果、切换鼠标左右分屏 |
| D | 轮换绘画、源图、轮廓、几何切线、可见笔长、覆盖、厚度、分块负载 |
| 空格 / R | 播放或暂停运动、复位相机和物体 |
| Esc | 退出独立播放器 |

**Inspect passes** 将当前相机的出图写入 Library，包含 Painting、Free、Uniform、Source、Guides、Radius 等对照。Free 仅关闭曲线，Uniform 仅收窄尺度范围。素材已在 Assets/BrushSplatting/Demo 中序列化，日常使用不需要 Blender、Tripo、Python 或临时导入文件。

## 管线实现

1. Embedded URP 的 Runtime/UniversalRenderer.BrushInputs.cs 暴露当前延迟相机的深度、法线及运动矢量。Renderer Feature 在透明物体绘制后、URP 后处理前执行。半分辨率亮度、法线和深度梯度组成结构张量，分五步扩散双角切线。
2. **GPU 驱动**。CPU 设置固定三层网格和 dispatch 尺寸。GPU 筛选候选、确定笔触形状和位置，混合曲线与几何方向，并构建分块索引。常规渲染不回读笔触。稀疏网格仍有固定调度开销。
3. **逐笔取色**。沿笔轴在中心和两端取样，抑制跨度过大的亮暗混色，生成两端颜料并以 FP16 打包。片元沿笔轴插值，保留同一笔内部的色彩变化。与 Blender 的折射逐像素采样存在差异。
4. **分块光栅化**。每个 16×16 像素块使用三组位掩码。候选的有向包围盒测试后原子置位，组内压缩并按固定顺序加载到共享内存。优先合成细节笔，剩余透射率低于 0.012 时提前停止。笔距下限 4 像素，角点半径上限为本层笔距的 2.94 倍，保证每层 11×11 个局部槽位足够。扩大笔长时需同步检查分块索引边界。
5. 运动矢量重投影颜料历史，结合深度拒绝和邻域钳制。最后再施加由笔刷厚度得到的斜光及画布纹理。屏幕空间笔触在快速移动时仍可能滑动，透明材质缺少独立延迟法线和深度。当前验证范围为单采样、固定分辨率的桌面 Deferred 基础相机，不覆盖 XR、动态分辨率、移动端和多相机叠加。

## 本机实测

RTX 4070，DX11，Windows Development Player。1920×1080 离屏相机，关闭垂直同步，每档预热 65 帧后采 240 帧。下表为 D3D11 时间戳记录的 GPU 毫秒，不包含窗口呈现、CPU 和曲线编辑耗时。表中候选数是调度上限，部分候选会在 GPU 筛选时丢弃。

| 场景 | 候选数 | 笔触 P50 | 笔触 P95 | 运动笔触 P95 | 相机 P50 | 逐像素重采样 P50 | 无分块索引 P50 |
|---|---:|---:|---:|---:|---:|---:|---:|
| 柑橘 | 31,584 | 0.425 | 0.450 | 0.460 | 0.758 | 0.777 | 0.964 |
| 几何体 | 31,584 | 0.427 | 0.451 | 0.454 | 0.744 | 0.772 | 0.962 |
| 交叉 | 31,584 | 0.325 | 0.327 | 0.358 | 0.525 | 0.484 | 0.925 |
| 头骨 | 25,763 | 0.471 | 0.493 | 0.498 | 0.868 | 0.886 | 1.010 |

四场景共九档、8,640 个计时帧，运行错误为零。高密度档每帧 166,400 个候选，笔触 P95 最高 0.644 ms。不同场景、设备、温度与分辨率会改变耗时。参考路径 NoBins 逐格遍历本块全部局部槽位，PixelSampling 对每个覆盖片元重算同一套取色。两项耗时均为完整笔触阶段，不能把节省量直接相加。

1080p 与 1365×769 最小笔距测试中，NoBins 和 Optimized 的静态输出逐像素一致。逐笔预计算与 PixelSampling 的最大差为每个 8 位通道 1 级。提前停止与完整叠加存在近似误差，四场景最大通道差 13 级，平均绝对误差最高 0.150 级。Motion 的同机位初始帧用于重复性检查，InMotion 是移动后的画面。

## 复测与资产

* 安装了 Visual Studio 的环境可在 x64 开发者命令提示符执行 Tools\build-clock.cmd 生成 BrushClock.dll。该原生模块只供带 -brushBench 参数的 Windows 计时程序使用。
* 选 **Build verification player**。构建状态见 Build/Windows/status.txt。执行 Build\Windows\BrushSplatting.exe -force-d3d11 -brushBench -screen-fullscreen 0，完成后程序自动退出。
* Build/Windows/Measurements 中的 frames.csv 记录各档性能，complete.txt 记录错误数。用带 NumPy 和 Pillow 的 Python 执行 python Tools/validate.py，输出 comparison.csv。Unity 内置 FrameTiming 在此离屏测试中没有有效读数，计时采用 DX11 时间戳，每批结束才读取。
* 头骨使用 Tools/sculpt.py 的隐式曲面及简化网格，四个实例共用 3,990 顶点、8,000 三角形的 Cranium 8k.asset。四个不同配色的实例共 32,000 三角形，不含帷幕和桌布。制作工具依赖 NumPy、SciPy、scikit-image 与 fast-simplification。修改造型后可在项目根目录运行 python Tools/sculpt.py，再从编辑器脚本调用 BrushSplatting.Editor.Pyramid.Build()。它会重建头骨场景及其材质，需要先另存自己的改动。
* 交叉场景的模型和视角取自你提供的 Blender demo。笔刷图集在 Editor/BrushSetup.cs 中程序化生成。头骨场景只用原画作为构图参考，模型、布料和灯光都可以单独调整。
* 此次构建出现一条 URP 自带 StencilDeferred.hlsl 第 206 行灯光 cookie 向量截断警告。当前场景未使用灯光 cookie。

## 笔触预设

编辑模式打开 **Brush Splatting → Brush presets**，点击缩略图即可切换。当前使用的全局预设记在 BrushDeferred 渲染器上，可以撤销。修改相机、曲线或预设后点 **刷新预览**。**导出对照** 用主相机逐套渲染到 Library/BrushPresets，完成后恢复当前设置。预览和导出均使用 5∶4 的头骨构图，其他场景使用 16∶9。

运行时按 **P** 展开或收起选笔面板，按 **B** 切到下一支，**Shift+B** 返回上一支。运行时选择在离开场景时恢复。每次切换都会丢弃上一支笔的历史颜色，保留场景原有的曲线、曝光和饱和度。

| 序号 | 名称 | 适合的笔法 | 头骨场景 GPU P50 / P95，毫秒 |
|---|---|---|---|
| 0 | 经典榛形 Filbert | 原始预设，适合形体转折 | 0.471 / 0.499 |
| 1 | 刮刀厚涂 Palette knife | 用斜切色块概括亮面，边缘略微堆起 | 0.421 / 0.442 |
| 2 | 飞白干刷 Dry fan | 分束的毛边露出底色，适合桌布和叶片 | 0.579 / 0.602 |
| 3 | 弧形长锋 Ribbon | 笔腹弯曲，两端收尖，强调长曲线 | 0.441 / 0.465 |
| 4 | 圆头点彩 Dabs | 用短而圆的色点并置冷暖 | 0.482 / 0.507 |
| 5 | 交叉排线 Hatching | 两组线条沿切线交错，在轮廓处收拢 | 0.627 / 0.651 |

预设资产位于 Assets/BrushSplatting/Settings/Presets。点选某一支后，可在 Inspector 调整间距、长宽、压力、交叉角、取色范围与起伏等参数。要创建变体，可复制一份资产并追加到 BrushDeferred 上 Brush Splatting 的 Presets 数组末尾。索引 0 固定为原来的榛形笔。每套图集为 8×8，共 64 个笔印，线性 RGB 三个通道保存高度、覆盖和颜料颗粒。每次只绑定当前图集。五套新图集增加约 13.3 MiB 的未压缩 GPU 纹理数据，含 mip。

本次独立验证版位于 Build/BrushPresets/BrushSplatting.exe。复测时传入 -force-d3d11 -brushBench -brushPresetBench，结果写入播放器旁的 PresetMeasurements。四场景按已保存的版本构建，网页的头骨画面使用编辑器当前构图。RTX 4070、DX11、1920×1080 离屏相机，预热 65 帧后每项计时 240 帧，统计笔触阶段 GPU 时间，不计相机其余部分和窗口呈现。24 组预设静态输出均与逐格扫描参考路径逐像素一致。


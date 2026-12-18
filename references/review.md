# 构建、验收与恢复

在项目目录运行 `python -X utf8 world.py <命令>`。编辑 scene.json、model、engine、shaders 中的源文件。构建会重新生成 dist 与 .world 中的缓存。

| 命令 | 行为 |
| --- | --- |
| doctor | 检查路径、.NET SDK 和场景规格 |
| models | 增量调用 Blender，提交已验证的模块并刷新 models.ready |
| build | 构建模型、发布或复用自包含原生程序，暂存目录试绘成功后才换入 dist |
| play | 从最近一次编译的引擎启动开发窗口，监视场景和 HLSL |
| run | 保存源文件快照、构建、直接运行交付版 EXE 自动验收 |
| run --repeat | 同版重新测量，保留前一轮证据 |
| status | 查看源码和交付物变更、最近轮次与用量 |
| review 1 revise --note "…" --fix "…" | 记录图像或操作证据和待改事项 |
| review 2 accept --note "…" | 签收当前源码对应、技术检查通过且 detail=final 的最近一轮 |
| restore 1 | 备份当前源码并还原快照中的源码，随后用 run 重建 |
| charge --tokens 2000 --usd 0 | 按可获得的用量记账 |

开发预览监视项目源码。修改 HLSL 时编译受影响的入口，失败时保留已有着色器。修改场景中的环境和机位后自动刷新。涉及建模模块、地形、种子或 detail 时执行 models。改 C# 后关闭预览并重新 build、play。开发日志在 .world/live.log。发行版打开 dist/World.exe，连同 scene.json、shaders 和 models 一起分发。

在项目里可运行 `dist/World.exe --shot test.png --camera <机位id>` 截取固定时间画面。`--smoke` 使用隐藏窗口实际测试交换链、尺寸变化和移动。常规 run 也会执行这项检查。`--check` 检查着色器、GLB 和首帧读取。可附加 `--warp` 测试 CPU 软件渲染。独立验证 EXE 退出码时，在项目目录执行下方命令。自动化失败时读 .world/error.log 和 state.json。

```text
python -c "import subprocess, pathlib; subprocess.run([pathlib.Path('dist/World.exe').resolve(), '--smoke'], check=True, timeout=60)"
```

## 读取 runs/NNN

- report.json 的 adapter、driver、level 标记显卡、硬件或 WARP 与功能级别。loadMs 从托管入口到首帧回读，processLocalVideoMiB 来自 DXGI 本地显存段。performance 使用固定视角和行走各自预热后测量，p95ms 包含 CPU 提交与等待 GPU，省略窗口呈现和 PNG 编码。gpuMs 是 GPU 时间戳平均值，分为 shadow、scene、post。可用样本数见 gpuSamples。按相同分辨率、硬件和场景比较。
- 每个机位保存同名 PNG。calls 与 triangles 含阴影及全屏绘制。nearHits 统计中心九个深度样本中小于 1.6 米的个数。markers 检查构图，遮挡以实际画面为准。motionPercent 是固定机位相隔 1.1 秒 RGB 差总和大于 12 的像素占比。开场默认至少 0.01%，静态主题可设置 quality.minMotionPercent 为 0。
- 同机位 previous 对比中 changedPercent 为 RGB 差总和大于 42 的像素占比，sameFraming 标明是否对应相同机位、视场和时段。referenceColorDifferences 是九宫格每区平均颜色的绝对通道差均值，范围 0 到 255。skippedReferences 中含系统解码器无法读取的图片，例如部分 WebP，需单独打开复核。色差仅用来定位变化。
- 诊断图针对首机位。_basecolor 看固有色，_normals 看世界空间法线，_shadow 看光照可见性，_objects 看合批编号伪色，_depth 看 0 到 65 米视距。对照 objects 表排查材质与模块。灯光过曝先看基色和光强，阴影条纹先看法线和深度偏移。
- interactions 从出生点检查前方净空、实际阻挡和每个灯开关的可达性，使用与窗口相同的步进碰撞。搜索网格间距 0.24 米，超过 25 万格会记录问题，狭窄通道与大场地应结合实际路线检查。检查失败退出码为 2，构建或执行异常退出码为 1。
- 每轮有 source.zip，审查意见写入 review.json。恢复前备份在 .world/backups。预算按项目累计，maxRuns 包含失败尝试，seconds 计自动化执行时间。tokens 与 paidUSD 按实际可见用量或明确估算手工登记，未计量时如实标明。恢复后沿用累计用量。

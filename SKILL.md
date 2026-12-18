---
name: direct3d-world
description: 用 C#、Vortice.Windows、Direct3D 11、HLSL 和 Blender 从描述、参考图或已有工程制作和迭代 Windows 原生 3D 游戏场景。适用于可漫游 EXE、程序化建模、着色器热更新、昼夜特效、真机截图复核、碰撞交互和 GPU 性能诊断。
---

# Direct3D 场景工坊

负责美术决策、建模、HLSL、原生运行和视觉验收。尊重用户指定的题材、参考图、交付范围、成本和人工选稿节点。只问方案时直接讨论。局部修改沿用已有接口、资产和构图。

## 确定起点

已有 `scene.json`、`world.py`、`engine/World.csproj` 时，在项目运行 `python -X utf8 world.py status`，先读 `brief.md`、最近的报告、复核记录和图片。迁移 3d-world 工程时，先在新目录初始化，按[生产约定](references/production.md)接入已有规格与生成器。

创建项目时将 `<SKILL_DIR>` 换为本文件所在的绝对目录。两个可运行起点是海岬 `cape` 和林地 `grove`。无图省略 `--reference`，多张图重复该选项，长描述可用 `--brief-file`。

```text
python -X utf8 "<SKILL_DIR>/scripts/world.py" init "<新项目>" --preset cape --title "<标题>" --brief "<用户原文>" --reference "<图像路径>"
```

## 制作与复核

1. 查看所有参考图，保留原始需求。把尺度、主次、色板、近看要求、可走路线、目标设备和各图用途落实到 `brief.md` 与 `scene.json`。为关键构图写 `markers`，给每项 `art.checks` 安排对应机位或实际操作。
2. 在项目内执行 `python -X utf8 world.py doctor`。根据题材重做布局、资产和光影。优先复用已有生成器，缺失的几何在 `model/` 扩写，材质和动画在 `shaders/` 实现，渲染和交互系统在 `engine/` 扩写。大改布局可先验证 `detail=blockout`。
3. 执行 `python -X utf8 world.py run`。命令完成增量建模、发布原生程序、运行 Direct3D、截图和测量。让用户交互预览时可运行 `python -X utf8 world.py play`。按[验收与调试](references/review.md)读报告并查看本轮各机位 PNG、诊断图和参考图，核对前后变化与技术指标。
4. 需要修改时执行 `python -X utf8 world.py review <轮次> revise --note "<机位和证据>" --fix "<修改及复测条件>"`。修复源文件，重新运行并复查相同机位。构建中断时先读错误日志与状态，修复后重试。预算用尽时交代现有产物和待解决事项。
5. 成品技术检查通过且完成目视复核后，执行 `python -X utf8 world.py review <轮次> accept --note "<目视检查结果和限制>"`。交付完整 `dist/`、可编辑项目、`.world/models/` 下的 BLEND 与 GLB、报告和代表性截图。注明实测硬件、分辨率、离屏计时口径与 WARP 情况。

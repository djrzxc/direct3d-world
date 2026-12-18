# 原生场景制作

## 初始化与迁移

制作端使用 Windows x64、Python 3.10+、Blender 5.2 LTS 与 .NET 10 SDK。首次还原通过 NuGet 下载锁定的 Vortice.Direct3D11、Vortice.D3DCompiler 和 SharpGLTF.Core。入口会识别项目或 Skill 上级的 `.tools/dotnet/dotnet.exe`、安装时记录的 SDK、PATH 与标准 Blender 路径，指定其他版本时可设置 `DOTNET_BIN` 和 `BLENDER_BIN`。自包含程序在 Windows 10/11 x64 上使用 D3D11 和系统 D3DCompiler_47。发行目录里的模型与着色器可离线使用。

场景结构见 `assets/presets/cape.json` 与 `assets/presets/grove.json`。迁移同版本 Web 场景时，新建原生项目后拷入场景规格、需求、参考图、所需建模脚本和声明的输入文件。核对地形函数、着色器、材质与独有交互。原生包大小含自包含运行时，按设备与交付要求设置 `quality.bundleMiB`。现成示例采用 140 MiB。保留原项目以便同视角比较。

## 空间与机位

- 使用米、右手系、Y 向上。地面点是 [x,z]，相机坐标是 [x,y,z]。yaw 用弧度，fov 为垂直角度。Kit 会在 Blender 侧转换坐标，GLB 导出后还原。System.Numerics 行向量与 HLSL row_major 矩阵对应，深度区间为 0 到 1。
- `site.rows` 按 z 递增，每行 [z,左边界x,右边界x]。base 是基准高度，relief 是起伏幅度。pads 每项 [x,z,半径]，用于压平建筑地基。paths 为带宽度的路径折线，fences 为护栏折线。示例使用单层地表，改高程函数时同时修改 model/siteplan.py 和 engine/Scene.cs 的 Terrain.Height。
- `spawn.at` 与 `spawn.look` 是地面点。检查起步净空、边界、窄缝和门洞，角色半径 0.29 米、身高 1.78 米、视点高度 1.64 米。为建筑与树干提供带高度的旋转碰撞盒。
- `cameras` 第一项是开场画面，后续覆盖近看、背面、特效与不同时间。每项有 id、eye、target、fov 和 time。markers 中的 at 是三维锚点，rect 按左上右下、0 到 1 归一化。投影和可见性分开检查。微距可指定 maxNearHits。

需要验收指定行走路线时，设置 `spawn.route` 为从出生点依次直行的 [x,z] 列表，`spawn.interact` 为终点需能切换的灯所在模块 id。改建筑或出生坐标时同步调整路径。报告中的 interactions.walkthrough 记录通过的路点数和实际触发的模块。

## 扩展模型与资产库

模块有唯一 id、kind 和可选 inputs。kind 对应 `model/<kind>.py` 的 `build(k, spec)`，spec 是当前模块配置。seed 与 id 决定模块内的随机序列。示例包括 landscape 草坡与海岸、architecture 小屋和灯塔及石拱、vegetation 松树与灌木、boat 漂浮帆船。岸线和船体的 waterLevel 与 environment.waterLevel 对齐。其他主题自行扩写生成器。

例如新建 `model/lantern.py`，向 modules 添加 `{"id":"gate","kind":"lantern","locations":[[2,6]]}`，并将灯柱放在可接近的位置。

```python
def build(k, spec):
    for x, z in spec['locations']:
        k.transform((x, k.ground(x, z), z))
        k.column('Timber', 0, 0, -0.08, 2.1, 0.085, '#60402d', 8)
        k.box('Window', (0, 2.22, 0), (0.37, 0.46, 0.37), '#ffc566')
        k.column('Metal', 0, 0, 2.45, 2.64, 0.39, '#295e67', 8, 0.07)
        k.collide((0, 1, 0), (0.22, 2, 0.22))
        k.contact(0, 0, 0.45, 0.45)
        k.light((0, 2.22, 0), 'porch', (0, 1.4, 0.45))
```

Kit 的 box、column、beam、face、bands、blob 按材质合批并生成 UV 和顶点色。支持内嵌基色贴图及静态三角网格，导出 POSITION、NORMAL、COLOR_0、TEXCOORD_0、索引及材质。复杂 Blender 节点先烘焙。手工源文件放在 model/，为模块添加相对 model/ 的 inputs。建模缓存按场地、种子、精细度、生成器、共享脚本、模块参数、显式依赖和 Blender 版本校验。保持 inputs 完整。

```text
python -X utf8 "<SKILL_DIR>/scripts/world.py" save-module "<项目>" gate "<资产库>/lantern-v1"
python -X utf8 "<SKILL_DIR>/scripts/world.py" add-module "<另一项目>" "<资产库>/lantern-v1" --id courtyard
```

导入会验证文件摘要、版本和命名冲突，导入后核对坐标、基座、碰撞和灯光。每个模块共享一组开关，独立控制时分开建模。暖色局部灯使用前 8 盏激活光源，旋转灯束支持一个激活的 beacon。

## 着色器和运行时

- `environment` 中 sky、shallows、offshore 和 bloomColors 使用 #RRGGBB，sun 是指向太阳的向量。wind 控制树草风动，grass、flowers、birds 控制实例数量。sea 控制海面，sound 选 surf 或 wind。可增加 waveHeight、exposure、clouds、rain、snow，默认分别为 1、1、0.5、0、0，后三项取 0 到 1。
- 在 `environment.lighting.day`、`dusk`、`night` 下按需覆盖 key、energy、upper、lower、fill、haze、direction。灯光颜色采用 sRGB 十六进制，energy 和 fill 为倍率。
- Field.hlsl 计算地表贴图，World.hlsl 和 Ocean.hlsli 管理网格、动态植被和水体，Screen.hlsl 负责天空、抗锯齿、天气、辉光与灯束。Common.hlsli 对应 engine/Lighting.cs，改变常量缓冲时保持两端布局一致。着色器入口和绑定见 engine/Shaders.cs、Renderer.cs。同目录 include 使用双引号。
- 进入场景后按 WASD 行走，Shift 加速，拖动鼠标或方向键转向，PageUp 和 PageDown 抬头低头，C 或 1 至 9 切机位，R 复位，T 轮换时段，E 近距离切灯，M 切环境声，P 暂停动画，Esc 退出。

# direct3d-world · Direct3D 场景工坊

[English](README.en.md) · [下载 Codex 技能](https://github.com/djrzxc/direct3d-world/releases/download/v1.0.0/direct3d-world.zip) · [试玩《双人游乐会》](https://github.com/djrzxc/duo-festival/releases/download/v1.0.0/DuoFestival-Windows-x64.zip) · [查看游戏源码](https://github.com/djrzxc/duo-festival)

给 Codex 一段玩法描述或几张参考图，让它在 Windows 上搭建能直接运行的 3D 项目。你可以在 Blender 里打开角色和场景，在 C# 里改规则，再用同一组机位检查改动。

[![用 direct3d-world 制作的双人游乐会，展示沙包入洞、拔河和蒙眼听水](https://raw.githubusercontent.com/djrzxc/duo-festival/v1.0.0/docs/gameplay.webp)](https://github.com/djrzxc/duo-festival)

**案例 · 双人游乐会**　同一座海岛木台，轮流投沙包、同时拔河、蒙眼听水声。上方动图来自游戏的 Direct3D 11 渲染器。想听水位升高时音调怎么变，可以下载带声音的演示。[20 秒实机演示](https://github.com/djrzxc/duo-festival/releases/download/v1.0.0/DuoFestival-Gameplay.mp4) · [可编辑工程与 9 组模型](https://github.com/djrzxc/duo-festival/releases/download/v1.0.0/DuoFestival-Project.zip)

## 在 Codex 里试一次

制作环境为 Windows x64、Python 3.10 及以上、Blender 5.2 LTS 和 .NET 10 SDK。首次构建会从 NuGet 还原依赖。只想玩游戏，直接下载上面的 Windows 游戏包即可。

在 PowerShell 里安装技能。安装脚本读取 `CODEX_HOME`，默认安装到 `%USERPROFILE%\.codex\skills\direct3d-world`。如果你下载了技能 ZIP，解压后在上级目录运行第二条命令即可。

```powershell
git clone https://github.com/djrzxc/direct3d-world.git
python -X utf8 .\direct3d-world\scripts\world.py install
```

重启 Codex，在一个新工作目录里输入下面这段话。

```text
$direct3d-world 做一个可以走进去的海边灯塔。白天能沿着野花小路走到灯塔，
按 T 切到夜晚，屋内有暖光，灯束扫过海面。给我 Windows 可运行包、
可编辑的 Blender 模型，以及白天和夜晚的实机截图。
```

## 两个可运行的起点

| 白帆岬 · `cape` | 林间驿站 · `grove` |
| --- | --- |
| [![海岬、帆船与灯塔](docs/cape.png)](assets/presets/cape.json) | [![穿过石拱的林间小路](docs/crossing.png)](assets/presets/grove.json) |
| ![灯塔扫过夜空，窗户亮起](docs/night.png) | ![黄昏走近林间小屋](docs/yard.png) |

也可以直接运行模板。下面的命令从克隆目录的上一级开始，在新目录 `MyCape` 生成海岬工程。将 `cape` 换成 `grove` 即可选用林地预设。

```powershell
python -X utf8 .\direct3d-world\scripts\world.py init .\MyCape --preset cape
Set-Location .\MyCape
python -X utf8 world.py doctor
python -X utf8 world.py run
.\dist\World.exe
```

用 `WASD` 行走，拖动鼠标转向，`C` 切机位，`T` 切时段，靠近小屋按 `E` 开关灯。若工具安装在自定义位置，可用 `BLENDER_BIN` 和 `DOTNET_BIN` 指向各自的可执行文件。

## 从场景到游戏

`init` 复制可运行模板并写入需求。Codex 根据需求修改建模脚本、着色器和游戏代码。`run` 调用 Blender 生成资产、编译自包含 EXE、渲染各个机位并记录性能。每轮结果保存在 `runs/`，可以对照截图继续调整。

| 你想修改的内容 | 模板里的起点 | 《双人游乐会》的实现 |
| --- | --- | --- |
| 空间、机位和目标画面 | [预设](assets/presets/) | [海岛场地和 8 个机位](https://github.com/djrzxc/duo-festival/blob/v1.0.0/scene.json) |
| 角色、道具和材质 | [Blender 工具](assets/studio/model/kit.py) | [狐狸与小熊](https://github.com/djrzxc/duo-festival/blob/v1.0.0/model/players.py) · [运动器材](https://github.com/djrzxc/duo-festival/blob/v1.0.0/model/equipment.py) |
| 玩法、回合和反馈 | [C# 运行时](assets/studio/engine/) | [胜负判定](https://github.com/djrzxc/duo-festival/blob/v1.0.0/engine/Match.cs) · [水位与音调](https://github.com/djrzxc/duo-festival/blob/v1.0.0/engine/GameMixer.cs) · [联机同步](https://github.com/djrzxc/duo-festival/blob/v1.0.0/engine/Duel.cs) |
| 灯光和画面验收 | [HLSL](assets/studio/shaders/) · [检查代码](assets/studio/engine/Inspection.cs) | [实机截图与采样报告](https://github.com/djrzxc/duo-festival/tree/v1.0.0/docs) |

[技能指令](SKILL.md) · [制作约定与模块复用](references/production.md) · [热更新、截图和性能检查](references/review.md)

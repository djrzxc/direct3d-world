# direct3d-world

[简体中文](README.md) · [Download the Codex skill](https://github.com/djrzxc/direct3d-world/releases/download/v1.0.0/direct3d-world.zip) · [Play Duo Festival on Windows](https://github.com/djrzxc/duo-festival/releases/download/v1.0.0/DuoFestival-Windows-x64.zip) · [Game source](https://github.com/djrzxc/duo-festival)

Give Codex a scene description, a game idea or a reference image. This skill provides a Windows project template, procedural Blender tools, a C# Direct3D 11 renderer and a way to check the result from repeatable camera positions.

[![Duo Festival gameplay showing a beanbag toss, tug of war and a blindfolded water challenge](https://raw.githubusercontent.com/djrzxc/duo-festival/v1.0.0/docs/gameplay.webp)](https://github.com/djrzxc/duo-festival)

**Duo Festival** puts a fox and a bear on a seaside pier for three two-player games. Listen to the rising pitch of the water as a cup fills, then open the mixer to see how it works. [20-second clip with sound](https://github.com/djrzxc/duo-festival/releases/download/v1.0.0/DuoFestival-Gameplay.mp4) · [GameMixer.cs](https://github.com/djrzxc/duo-festival/blob/v1.0.0/engine/GameMixer.cs) · [Project with 9 editable models](https://github.com/djrzxc/duo-festival/releases/download/v1.0.0/DuoFestival-Project.zip)

## Install for Codex

Build on Windows x64 with Python 3.10+, Blender 5.2 LTS and the .NET 10 SDK. The first build restores locked NuGet dependencies. For custom locations, point `BLENDER_BIN` and `DOTNET_BIN` to the executables.

Run in PowerShell. If you downloaded the skill ZIP, extract it and run the second line from its parent folder. The installer uses `CODEX_HOME` when available and defaults to `%USERPROFILE%\.codex\skills\direct3d-world`.

```powershell
git clone https://github.com/djrzxc/direct3d-world.git
python -X utf8 .\direct3d-world\scripts\world.py install
```

Restart Codex, open a fresh working directory and try this prompt.

```text
$direct3d-world Build a walkable headland with a lighthouse. Add a path through
wildflowers. Let T switch to night, with light from the cottage windows and a
sweeping beacon. Deliver a Windows build, editable Blender files and screenshots
from the same spot at noon and midnight.
```

## Try the templates

| White Sail Cape · `cape` | Juniper Crossing · `grove` |
| --- | --- |
| [![Sailboat and lighthouse](docs/cape.png)](assets/presets/cape.json) | [![A forest path under a stone arch](docs/crossing.png)](assets/presets/grove.json) |
| ![The beacon after dark](docs/night.png) | ![A cottage at dusk](docs/yard.png) |

Run these commands from the parent of the cloned repository. Use a new directory for each project. To explore the woodland setting, substitute `grove` for `cape`.

```powershell
python -X utf8 .\direct3d-world\scripts\world.py init .\MyCape --preset cape
Set-Location .\MyCape
python -X utf8 world.py doctor
python -X utf8 world.py run
.\dist\World.exe
```

Move with `WASD`, drag to look around, press `C` to cycle cameras and `T` to change the time of day. Press `E` near a cottage to toggle its lights.

## How the game grew from the template

`init` creates a runnable starting project and records the brief. Codex edits the model generators, HLSL and game logic to fit that brief. `run` builds the assets, publishes a self-contained EXE and captures the scene. Inspect the images and GPU measurements in `runs/` after each iteration.

- The [scene specification](https://github.com/djrzxc/duo-festival/blob/v1.0.0/scene.json) sets up the pier and eight camera views.
- The [Blender toolkit](assets/studio/model/kit.py) supplies geometry primitives for the [characters](https://github.com/djrzxc/duo-festival/blob/v1.0.0/model/players.py) and [equipment](https://github.com/djrzxc/duo-festival/blob/v1.0.0/model/equipment.py).
- The [C# runtime](assets/studio/engine/) grew to include [match rules](https://github.com/djrzxc/duo-festival/blob/v1.0.0/engine/Match.cs) and [network play](https://github.com/djrzxc/duo-festival/blob/v1.0.0/engine/Duel.cs).
- The [inspection code](assets/studio/engine/Inspection.cs) produces [repeatable shots and a measurement report](https://github.com/djrzxc/duo-festival/tree/v1.0.0/docs).

[Skill instructions](SKILL.md) · [Building scenes and sharing modules](references/production.md) · [Preview, inspection and profiling](references/review.md)

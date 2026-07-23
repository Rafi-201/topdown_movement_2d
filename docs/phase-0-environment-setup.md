# Phase 0 — Environment & Addon Scaffold

> Companion PRD: [`top-down-movement-module-prd.md`](./top-down-movement-module-prd.md)
> Next: [Phase 1 — Core Movement](./phase-1-core-movement.md)

## Goal

Get the `Lost` project building with C#, and lay down the addon folder skeleton the rest of the phases will fill in. No gameplay code yet — this phase is purely plumbing, and it's the one phase where getting it wrong silently breaks every later phase, so verify each step.

## 1. Prerequisites

- **Godot 4.7**, .NET/Mono build (the regular non-.NET Godot build cannot run C# at all — check the download page says ".NET").
- **.NET SDK** installed and on `PATH` (Godot 4.3+ targets `net8.0`). Verify with:

  ```
  dotnet --version
  ```

  Any 8.x+ SDK works.

## 2. Enable C# in the project

`project.godot` in this repo already has a `[dotnet]` section with `project/assembly_name="Lost"`, which means C# was toggled on at some point in the editor — but no `Lost.csproj`/`Lost.sln` exist on disk yet, so the project has never actually been built.

Two ways to finish this step:

- **In-editor (recommended the first time you touch this project):** open the project in Godot, then `Project → Tools → C#` (or simply create any `.cs` script from the FileSystem dock). Godot generates `Lost.csproj` and `Lost.sln` for you.
- **Manually** (what this guide's repo files already contain): a `Lost.csproj` at the project root:

  ```xml
  <Project Sdk="Godot.NET.Sdk/4.7.0">
    <PropertyGroup>
      <TargetFramework>net8.0</TargetFramework>
      <EnableDynamicLoading>true</EnableDynamicLoading>
    </PropertyGroup>
  </Project>
  ```

Either way, confirm it actually builds:

```
dotnet build
```

Expected: `Build succeeded. 0 Warning(s) 0 Error(s)`. If `dotnet restore` fails to find `Godot.NET.Sdk`, it's almost always a network/NuGet-source issue (corporate proxy, offline) — the package is public on nuget.org.

## 3. Addon folder skeleton

Per PRD §10, the module lives entirely under `addons/topdown_movement_2d/` with **no references to any `Lost`-specific class, autoload, or project setting** — this is what makes it copy-pasteable into another project later (Phase 4 acceptance criteria).

```
addons/topdown_movement_2d/
├── plugin.cfg
├── scripts/
│   ├── TopDownMovementComponent.cs
│   ├── MovementProfile.cs
│   ├── VirtualJoystick.cs
│   └── input/
│       ├── IMovementInputSource.cs
│       ├── ActionInputSource.cs
│       └── MovementInputMap.cs
├── scenes/
│   ├── virtual_joystick.tscn
│   └── topdown_movement_component.tscn
├── resources/
│   └── default_movement_profile.tres
└── examples/
    ├── demo_scene.tscn
    └── Player.cs
```

This deviates from the PRD's structure in one place worth calling out now: the PRD sketches a single `InputVector2Provider.cs`. This guide splits that into an `input/` folder: `IMovementInputSource` (the shared contract), `ActionInputSource` (keyboard *and* gamepad — both bound to the same Godot `InputMap` actions, explained in Phase 2), and `MovementInputMap` (defines those actions). `VirtualJoystick` (Phase 3) implements the same interface for touch. Reasoning, covered in full in Phase 2: the PRD's own goal is "new input sources can be added later without touching movement code" — small, single-responsibility files satisfy that goal more directly than one growing file, at the cost of a few extra small files. Functionally identical; just organized differently than the PRD sketch.

Create the empty folders now:

```
mkdir -p addons/topdown_movement_2d/scripts/input
mkdir -p addons/topdown_movement_2d/scenes
mkdir -p addons/topdown_movement_2d/resources
mkdir -p addons/topdown_movement_2d/examples
```

## 4. `plugin.cfg`

```ini
[plugin]

name="Top-Down Movement 2D"
description="Drop-in Brawl-Stars-style top-down 2D movement: acceleration/friction CharacterBody2D movement, virtual joystick, keyboard/gamepad input, all tunable via a MovementProfile resource."
author="Safayet"
version="0.1.0"
script="Plugin.cs"
```

One nuance worth understanding before Phase 4: **you will not need to "enable" this in Project Settings → Plugins for it to work.** `plugin.cfg` + an `EditorPlugin` script are only required for editor-integration features (custom docks, import plugins, etc.), which this module doesn't need. `TopDownMovementComponent`, `MovementProfile`, and `VirtualJoystick` are all marked `[GlobalClass]`, which means Godot auto-registers them as soon as the files exist in the project — no plugin toggle needed. `plugin.cfg` is included anyway purely for addon-folder convention and discoverability (so it shows up correctly if someone drops it into the AssetLib-style `addons/` layout of another project).

## Verify before moving on

- [ ] `dotnet build` succeeds from the project root.
- [ ] `addons/topdown_movement_2d/` exists with the four subfolders above.
- [ ] `plugin.cfg` is present (the `Plugin.cs` it references gets written in Phase 4 — that's fine, `plugin.cfg` doesn't need to resolve yet since the plugin is never toggled on).

Next: [Phase 1 — Core Movement](./phase-1-core-movement.md).

# Phase 4 — Packaging & Portability

> Maps to PRD milestone **M4**.
> Previous: [Phase 3 — Virtual Joystick](./phase-3-virtual-joystick.md)
> Next: [Phase 5 — Polish](./phase-5-polish-and-signals.md)

## Goal

Turn "code that happens to live under `addons/`" into an actual, verifiably portable addon, per PRD §7.5 and the acceptance criterion "module folder has no compile-time dependency on any `Lost`-specific script, node, or autoload" (§12). Mostly this phase is about auditing decisions already made in Phases 1–3, plus adding the two files that make the folder self-describing as a Godot addon.

## 1. Current folder state

```
addons/topdown_movement_2d/
├── Plugin.cs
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
└── resources/
    └── default_movement_profile.tres
```

`examples/demo_scene.tscn` is the only piece missing from the PRD's §10 structure — that's Phase 6.

## 2. `Plugin.cs`

`addons/topdown_movement_2d/Plugin.cs`:

```csharp
#if TOOLS
using Godot;

namespace TopDownMovement2D;

[Tool]
public partial class Plugin : EditorPlugin
{
    public override void _EnterTree()
    {
    }

    public override void _ExitTree()
    {
    }
}
#endif
```

Referenced from `plugin.cfg` (written back in Phase 0):

```ini
[plugin]

name="Top-Down Movement 2D"
description="Drop-in Brawl-Stars-style top-down 2D movement: acceleration/friction CharacterBody2D movement, virtual joystick, keyboard/gamepad input, all tunable via a MovementProfile resource."
author="Safayet"
version="0.1.0"
script="Plugin.cs"
```

Worth being explicit about **why this does nothing**, so it isn't mistaken for missing functionality: `plugin.cfg` + an `EditorPlugin` script are Godot's mechanism for editor-integration features — custom docks, import plugins, autoloads registered on enable, etc. This module needs none of that. `TopDownMovementComponent`, `MovementProfile`, and `VirtualJoystick` are `[GlobalClass]`, so Godot registers them as usable types the moment the files exist in the project — regardless of whether this plugin is ever toggled on in **Project Settings → Plugins**. `Plugin.cs` exists purely so the addon folder is a valid, conventional Godot addon (some tooling and human expectations assume `plugin.cfg` resolves to a real script) — `#if TOOLS` keeps it out of exported game builds entirely, so it costs nothing at runtime either way.

## 3. `topdown_movement_component.tscn`

The PRD's drag-and-drop path (§7.1, "a component node... for pure drag-and-drop use") needs a scene, not just a script, so a developer can drag one file onto their `CharacterBody2D` instead of manually adding a `Node`, attaching a script, and assigning a profile by hand each time.

`addons/topdown_movement_2d/scenes/topdown_movement_component.tscn`:

```ini
[gd_scene load_steps=3 format=3]

[ext_resource type="Script" path="res://addons/topdown_movement_2d/scripts/TopDownMovementComponent.cs" id="1_component"]
[ext_resource type="Resource" path="res://addons/topdown_movement_2d/resources/default_movement_profile.tres" id="2_profile"]

[node name="TopDownMovementComponent" type="Node"]
script = ExtResource("1_component")
Profile = ExtResource("2_profile")
```

Pre-assigning `default_movement_profile.tres` means the drag-and-drop path produces *working* movement immediately (PRD acceptance criterion, §12: "calling one function results in working movement with no other code") — a developer only needs to swap the `Profile` for their own `.tres` once they want to diverge from the defaults; until then, it just works.

## 4. Portability audit

Go through each PRD §7.5 / §12 requirement against what Phases 1–3 actually built:

| Requirement | How it's satisfied |
|---|---|
| No compile-time dependency on `Lost`-specific types | Every script lives in the `TopDownMovement2D` namespace and only references `Godot.*` and its own sibling files. Confirm: `grep -r "Lost" addons/topdown_movement_2d/` should return nothing. |
| No dependency on project autoloads | None of the scripts call `GetNode("/root/SomeAutoload")` or anything project-specific — `TopDownMovementComponent` only ever reaches for its own parent (`GetParentOrNull<CharacterBody2D>()`) and nodes under a `NodePath` the developer assigns themselves. |
| No dependency on pre-existing project input map entries | This is *why* Phase 2 built `MovementInputMap.EnsureDefaultActions()` instead of assuming `topdown_move_*` actions already exist in `project.godot` — dropping this addon into a brand-new project, its `_Ready()` call creates the actions it needs on first run. A project that already defines them (e.g. because the addon was already copied in once) is left alone, not overwritten. |
| No dependency on project-specific rendering/physics settings | Movement only uses `CharacterBody2D.MoveAndSlide()` and `Velocity`, which work under any 2D physics/rendering configuration — nothing here reads `project.godot`'s `[rendering]` or `[physics]` sections. |
| No third-party asset-store packages | Confirm: `Lost.csproj` has no `<PackageReference>` beyond the Godot SDK itself. |

Run the actual grep to confirm the first row instead of eyeballing it:

```
grep -ri "lost" addons/topdown_movement_2d/ -r
```

Expect zero matches. If this ever returns something, it means a later phase accidentally leaked a project-specific reference in — treat that as a packaging regression, not a style nit, since it directly breaks the "copy-paste into another project" promise.

## 5. The actual portability test

Auditing code is necessary but not sufficient — the PRD's own acceptance criterion is behavioral: *"module folder has no compile-time dependency... [verify by] copy-pasting into another project's `addons/` folder and it works immediately"* (§7.5, §12). Do this for real once, even if briefly:

1. Create a throwaway Godot 4.x + .NET project anywhere outside this repo.
2. Copy `addons/topdown_movement_2d/` (the whole folder, nothing else from `Lost`) into the new project's `addons/`.
3. In the new project, build (`dotnet build` or the editor's Build button) — should succeed with zero changes to any file in the copied folder.
4. Create a `CharacterBody2D` test scene there, instance `topdown_movement_component.tscn` as a child, run it — keyboard movement should work immediately, with no input-map setup step in the new project.

If any of those steps requires editing a file inside the copied `addons/topdown_movement_2d/` folder, or requires the new project to already have some input action defined, that's a portability bug — go back and find what leaked the dependency before calling this phase done.

## Verify before moving on

- [ ] `dotnet build` succeeds in `Lost`.
- [ ] `grep -ri "lost" addons/topdown_movement_2d/ -r` returns nothing.
- [ ] `topdown_movement_component.tscn` opens cleanly in the editor and shows `Profile` pre-assigned to the default resource in the Inspector.
- [ ] Did the actual copy-to-a-fresh-project test in §5, at least once — not just the grep audit.

Next: [Phase 5 — Polish](./phase-5-polish-and-signals.md).

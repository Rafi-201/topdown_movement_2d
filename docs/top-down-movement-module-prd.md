# PRD: Top-Down 2D Movement Module (Brawl Stars–style)

> **Implementation guides:** [Phase 0 — Environment Setup](./phase-0-environment-setup.md) · [Phase 1 — Core Movement](./phase-1-core-movement.md) · [Phase 2 — Input Abstraction](./phase-2-input-abstraction.md) · [Phase 3 — Virtual Joystick](./phase-3-virtual-joystick.md) · [Phase 4 — Packaging](./phase-4-packaging.md) · [Phase 5 — Polish](./phase-5-polish-and-signals.md) · [Phase 6 — Example Character](./phase-6-example-character.md) · [Architecture](./architecture.md)

| | |
|---|---|
| **Status** | Draft |
| **Owner** | Safayet |
| **Engine / Stack** | Godot 4.7 (Mobile rendering), C# / .NET |
| **Target project** | Standalone, portable module — usable in `Lost` and droppable into other Godot C# projects |
| **Last updated** | 2026-07-20 |

## 1. Summary

Build an independent, drop-in 2D top-down movement module for Godot/C#, modeled after the feel of Brawl Stars: responsive twin-stick-style movement with acceleration/friction, driven by a virtual on-screen joystick on touch devices and keyboard/mouse or gamepad on desktop. The module ships as a self-contained package that any developer can add to a project, enable with one function call, and tune entirely through a `.tres` resource file — no code edits required to change feel.

## 2. Problem Statement

Top-down movement + mobile input handling is boilerplate that gets rewritten per-project: virtual joystick UI, input abstraction across touch/keyboard/gamepad, and movement tuning (speed/accel/friction) hardcoded into player scripts. This makes prototyping slower and makes movement feel inconsistent across projects. We want a single, reusable module that solves this once, is engine-idiomatic (Godot nodes + Resources), and is easy enough to integrate that a developer can go from "add module" to "character moving on screen" in minutes.

## 3. Goals

- **Plug-and-play**: adding the module to a scene and calling one method gives a fully working, input-driven, top-down moving character.
- **Cross-input**: seamless support for touch (virtual joystick), keyboard (WASD/arrows), mouse-assisted desktop play, and optionally gamepad — with sensible auto-detection of the active input method.
- **Designer-tunable, not just developer-tunable**: movement feel (max speed, acceleration, friction/deceleration, rotation behavior) is fully exposed via a `.tres` `Resource`, editable in the Godot Inspector, with zero code changes.
- **Independent / portable**: the module has no dependency on the rest of the `Lost` project and can be copied into any Godot 4.x C# project as a self-contained addon.
- **Brawl-Stars-like feel**: smooth acceleration into a direction, momentum-based deceleration (not instant stop/start), analog magnitude support (partial joystick push = partial speed).

## 4. Non-Goals

- Aiming / shooting system, attack input, or ability triggers (movement only; may expose hooks/signals for other systems to build on top of).
- Camera control, network/multiplayer replication of movement, or server-authoritative movement.
- Pathfinding / AI-driven movement (module targets player-controlled input only).
- Tile/terrain-based movement modifiers (e.g. slow zones) — out of scope for v1, listed as a future extension point.
- Full gamepad remapping UI — basic gamepad axis support is a stretch goal, not a v1 requirement.

## 5. Target Users

- Solo/small-team Godot C# developers prototyping top-down action games (the primary persona: the project owner reusing this across multiple game jams / prototypes).
- Designers who want to iterate on movement feel without touching code.

## 6. Inspiration Reference

Brawl Stars' top-down movement: a floating/dynamic virtual joystick appears where the thumb touches, character accelerates smoothly toward the input direction, has a soft deceleration on release rather than an instant stop, and supports analog magnitude (light push = walk, full push = run/full speed).

## 7. Functional Requirements

### 7.1 Activation API

A single call should enable full movement + input on a character node, e.g.:

```csharp
public override void _Ready()
{
    TopDownMovement2D.Attach(this, movementProfile: myProfile);
}
```

or, as a Godot node the developer drags onto their `CharacterBody2D` scene tree:

```csharp
// Component-style: attach a TopDownMovementComponent node as a child
// of a CharacterBody2D, assign a MovementProfile resource, done.
```

Both patterns should be supported: a **component node** (`TopDownMovementComponent`, extends `Node`, expects an ancestor `CharacterBody2D`) for pure drag-and-drop use, and a **static/instance API** (`Enable()` / `Disable()`) for developers who prefer code-first setup. No manual wiring of input actions, joystick UI, or physics process loops should be required beyond this.

### 7.2 Input System

- **Desktop**: keyboard (WASD + arrow keys) mapped to an 8-directional (normalized diagonal) input vector; mouse input is not required for movement direction in v1 (movement is direction-based, not point-and-click).
- **Touch / Mobile**: an on-screen virtual joystick UI control:
  - Dynamic/floating placement: joystick base appears at first touch point within a configurable touch region (default: left half of screen), OR fixed-position mode (configurable).
  - Dead zone (configurable, from the `.tres` profile) to avoid drift from small touch jitter.
  - Analog magnitude: partial displacement from joystick center yields proportional input strength (0–1), not just direction.
  - Visual feedback: base + knob textures/colors are overridable; default placeholder visuals ship with the module.
  - Multi-touch safe: joystick tracks its own touch index and ignores unrelated touches (e.g. a second finger for a future aim stick).
- **Gamepad** (stretch goal): left analog stick mapped to the same normalized input vector as touch joystick.
- **Auto-detection**: the module detects touch-capable platforms (`OS.HasFeature("mobile")` / `DisplayServer` touchscreen presence) and shows/enables the virtual joystick automatically; on desktop it stays hidden and keyboard input drives movement. Manual override (force show/hide joystick) is exposed for testing in-editor.
- **Unified input abstraction**: regardless of source (keyboard, touch joystick, gamepad), the module reduces input to a single normalized `Vector2` (direction × magnitude 0–1) consumed by the movement logic — new input sources can be added later without touching movement code.

### 7.3 Movement Logic

- Built on `CharacterBody2D` + `MoveAndSlide()`.
- Acceleration: velocity ramps toward `target_velocity = input_vector * max_speed` at `acceleration` units/sec².
- Friction/deceleration: when input magnitude is ~0, velocity decays toward zero at `friction` units/sec² (independent value from acceleration, to allow Brawl-Stars-like "slidey stop" or a crisp stop, depending on tuning).
- Optional rotation: character node optionally rotates to face movement direction at a configurable turn speed (toggle in profile; some games want a separately-aimed sprite, so this is off by default or minimal).
- Emits signals for consumers: `MovementStarted`, `MovementStopped`, `DirectionChanged(Vector2 direction)` — so animation/state-machine systems can react without polling.

### 7.4 Movement Profile Resource (`.tres`)

A custom `Resource` (`MovementProfile.cs`, `[GlobalClass]` / `Tool`) exposing at minimum:

| Property | Type | Description |
|---|---|---|
| `MaxSpeed` | float | Top movement speed (px/s) |
| `Acceleration` | float | Rate of speeding up toward max speed |
| `Friction` | float | Rate of slowing down when no input |
| `DeadZone` | float | Joystick/analog input dead zone (0–1) |
| `RotateToDirection` | bool | Whether the body rotates to face movement |
| `RotationSpeed` | float | Rotation lerp speed if enabled |
| `AllowDiagonalNormalization` | bool | Normalize diagonal keyboard input to avoid faster diagonal movement |

Developers create one or more `.tres` instances (e.g. `PlayerMovement.tres`, `HeavyEnemyMovement.tres`) in the Inspector and assign per character — no script edits needed to reskin movement feel per unit type.

### 7.5 Packaging / Portability

- Ships as a self-contained folder (Godot addon convention: `addons/topdown_movement_2d/`) containing: C# scripts, the virtual joystick scene (`.tscn`) + placeholder theme/textures, an example `MovementProfile.tres` default, and a demo/example scene showing setup.
- No references to `Lost`-specific classes, autoloads, or project settings; only dependency is Godot 4.x + .NET.
- Should be copy-pasteable into another project's `addons/` folder and work immediately (plus assigning input actions if the project doesn't already define them, or the module defines its own input action names to avoid collision).

## 8. Non-Functional Requirements

- **Performance**: no per-frame heap allocations in the hot movement/input path (avoid `new Vector2[]`, LINQ, etc. inside `_PhysicsProcess`); joystick UI uses Godot's `_GuiInput`/touch events, not per-frame polling where avoidable.
- **Platform support**: verified on Android/iOS export (touch joystick) and Windows/desktop export (keyboard); mobile rendering method already configured in this project.
- **Consistency**: identical `MovementProfile` values should produce the same feel across platforms (frame-rate independent via `delta`-scaled acceleration/friction).
- **No external plugin dependencies** (pure Godot + C#, no third-party asset store packages required).

## 9. Example Usage (target developer experience)

```csharp
public partial class Player : CharacterBody2D
{
	[Export] public MovementProfile Profile;

	private TopDownMovementComponent _movement;

	public override void _Ready()
	{
		_movement = GetNode<TopDownMovementComponent>("TopDownMovementComponent");
		_movement.Profile = Profile;
		_movement.Enable(); // one call: input + joystick UI + movement all active
	}
}
```

Or fully in-editor: drop `TopDownMovementComponent.tscn` as a child of the player's `CharacterBody2D`, assign a `MovementProfile.tres` in the Inspector, run the scene — character moves via keyboard on desktop, virtual joystick on mobile, no code required at all.

## 10. Proposed Module Structure

```
addons/topdown_movement_2d/
├── plugin.cfg
├── scripts/
│   ├── TopDownMovementComponent.cs
│   ├── MovementProfile.cs
│   ├── VirtualJoystick.cs
│   └── InputVector2Provider.cs      (unifies keyboard/joystick/gamepad -> Vector2)
├── scenes/
│   ├── virtual_joystick.tscn
│   └── topdown_movement_component.tscn
├── resources/
│   └── default_movement_profile.tres
└── examples/
    └── demo_scene.tscn
```

## 11. Milestones

1. **M1 – Core movement**: `CharacterBody2D` acceleration/friction movement driven by a hardcoded keyboard vector; `MovementProfile.tres` wired up and live-tunable in editor.
2. **M2 – Input abstraction**: unify keyboard input behind the shared input-vector interface; add gamepad stretch support.
3. **M3 – Virtual joystick**: build touch joystick scene (dynamic + fixed modes, dead zone, analog magnitude), auto-show on touch platforms.
4. **M4 – Packaging**: restructure into `addons/` folder, write example/demo scene, verify zero-dependency drop-in on a fresh project.
5. **M5 – Polish**: signals (`MovementStarted`/`Stopped`/`DirectionChanged`), rotation option, mobile export test pass (Android).

## 12. Acceptance Criteria

- [ ] Adding the module to a new `CharacterBody2D` scene and calling one function results in working movement with no other code.
- [ ] Changing values in a `MovementProfile.tres` in the Inspector changes movement feel at runtime without code changes or recompilation.
- [ ] On a touch/mobile export, a virtual joystick appears automatically and drives movement; on desktop, keyboard drives movement and the joystick stays hidden.
- [ ] Movement feels analog: partial joystick displacement produces proportionally slower movement, not just direction.
- [ ] Module folder has no compile-time dependency on any `Lost`-specific script, node, or autoload.
- [ ] No per-frame GC allocations introduced in the movement/input hot path (spot-checked).

## 13. Open Questions

- Should the joystick support a second "aim" stick now (for future combat systems) even though aiming is out of scope for v1, to avoid an input-architecture rework later?
- Should `MovementProfile` support per-surface modifiers (e.g. mud/ice) in v1, or purely as a documented extension point?
- Preferred default virtual joystick behavior: dynamic/floating (Brawl Stars style) or fixed-position — should this default differ, or always be developer-configured per project?
- Do we need an Input Map–based fallback (Godot `InputMap` actions) for keyboard, so developers can rebind keys via project settings instead of hardcoded `Key` enums?

## 14. Risks

- Touch input edge cases (multi-touch, UI overlap with joystick region) can be fiddly to get feeling right — budget extra iteration time for M3.
- Keeping the module truly dependency-free while still being convenient to use (e.g., auto-detecting `CharacterBody2D` ancestor) requires careful API design; risk of leaking assumptions about scene structure.
- Mobile export testing requires an actual device or emulator pass — desktop testing alone won't validate touch feel.

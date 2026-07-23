# Phase 6 — Example Character (Demo Scene)

> Corresponds to the PRD's `examples/demo_scene.tscn` (§10) and closes out all of §12's acceptance criteria.
> Previous: [Phase 5 — Polish](./phase-5-polish-and-signals.md)

## Goal

One scene that exercises everything built in Phases 1–5 at once: keyboard/gamepad movement, a live `MovementProfile`, the virtual joystick, collision against an obstacle, rotation-independent facing via signals, and a visible on-screen state readout — the "character moving on screen in minutes" experience the PRD's Summary (§1) promises.

## 1. `Player.cs` — the example character

`addons/topdown_movement_2d/examples/Player.cs`:

```csharp
using Godot;
using TopDownMovement2D;

namespace TopDownMovement2D.Examples;

public partial class Player : CharacterBody2D
{
    [Export] public MovementProfile Profile { get; set; }

    private TopDownMovementComponent _movement;
    private Node2D _body;
    private Node2D _facingIndicator;
    private Label _stateLabel;

    public override void _Ready()
    {
        _movement = GetNode<TopDownMovementComponent>("TopDownMovementComponent");
        if (Profile is not null)
            _movement.Profile = Profile;

        _body = GetNode<Node2D>("Body");
        _facingIndicator = GetNode<Node2D>("FacingIndicator");
        _stateLabel = GetNodeOrNull<Label>("%StateLabel");

        _movement.MovementStarted += OnMovementStarted;
        _movement.MovementStopped += OnMovementStopped;
        _movement.DirectionChanged += OnDirectionChanged;
    }

    private void OnMovementStarted()
    {
        if (_stateLabel is not null)
            _stateLabel.Text = "state: moving";
    }

    private void OnMovementStopped()
    {
        if (_stateLabel is not null)
            _stateLabel.Text = "state: idle";
    }

    private void OnDirectionChanged(Vector2 direction)
    {
        _body.Scale = new Vector2(direction.X < 0f ? -1f : 1f, 1f);
        _facingIndicator.Rotation = direction.Angle();
    }
}
```

This is deliberately the *only* code in the whole demo — everything else (movement math, input merging, joystick touch handling) is the addon doing its job. Notice what `Player.cs` does **not** do: no `_PhysicsProcess`, no reading `Input` directly, no touching `Velocity`. It only reacts to signals from Phase 5. That gap between "what the addon does" and "what a consuming script has to write" is the actual product this whole PRD asked for.

Two things worth explaining:

- **`Profile` is `[Export]` on `Player`, separately from the one already on `TopDownMovementComponent`.** This mirrors the PRD's §9 example usage exactly (`[Export] public MovementProfile Profile` on the player script, assigned into the component in `_Ready()`). It's optional — leaving it unassigned just keeps whatever `Profile` the `TopDownMovementComponent` scene instance already has (Phase 4's `default_movement_profile.tres`) — but exposing it here is what lets a level designer assign a *different* `.tres` per character instance (e.g. `HeavyEnemyMovement.tres`, PRD §7.4) straight from the Inspector, without opening the component's own sub-scene.
- **`GetNodeOrNull<Label>("%StateLabel")`** uses Godot 4's "unique name in owner" lookup (`%Name`) instead of a relative path like `"../../HUD/StateLabel"`. The label actually lives under a sibling `HUD` `CanvasLayer`, structurally far from `Player` in the tree — a relative path would be fragile (breaks if anything is reparented) and `%StateLabel` resolves it directly as long as the node's `unique_name_in_owner` is set in the scene, which the `.tscn` below does.

## 2. `demo_scene.tscn`

`addons/topdown_movement_2d/examples/demo_scene.tscn`:

```ini
[gd_scene load_steps=8 format=3]

[ext_resource type="PackedScene" path="res://addons/topdown_movement_2d/scenes/topdown_movement_component.tscn" id="1_movement"]
[ext_resource type="PackedScene" path="res://addons/topdown_movement_2d/scenes/virtual_joystick.tscn" id="2_joystick"]
[ext_resource type="Script" path="res://addons/topdown_movement_2d/examples/Player.cs" id="3_player"]

[sub_resource type="CircleShape2D" id="CircleShape2D_player"]
radius = 16.0

[sub_resource type="RectangleShape2D" id="RectangleShape2D_wall"]
size = Vector2(64, 400)

[node name="DemoScene" type="Node2D"]

[node name="Player" type="CharacterBody2D" parent="."]
script = ExtResource("3_player")

[node name="CollisionShape2D" type="CollisionShape2D" parent="Player"]
shape = SubResource("CircleShape2D_player")

[node name="Body" type="Polygon2D" parent="Player"]
color = Color(0.2, 0.6, 1, 1)
polygon = PackedVector2Array(-16, -16, 16, -16, 16, 16, -16, 16)

[node name="FacingIndicator" type="Polygon2D" parent="Player"]
color = Color(1, 1, 1, 1)
polygon = PackedVector2Array(20, 0, 8, -6, 8, 6)

[node name="Camera2D" type="Camera2D" parent="Player"]
current = true

[node name="TopDownMovementComponent" parent="Player" instance=ExtResource("1_movement")]
VirtualJoystickPath = NodePath("../../HUD/VirtualJoystick")

[node name="StaticBody2D" type="StaticBody2D" parent="."]
position = Vector2(200, 0)

[node name="CollisionShape2D" type="CollisionShape2D" parent="StaticBody2D"]
shape = SubResource("RectangleShape2D_wall")

[node name="HUD" type="CanvasLayer" parent="."]

[node name="VirtualJoystick" parent="HUD" instance=ExtResource("2_joystick")]

[node name="StateLabel" type="Label" parent="HUD"]
unique_name_in_owner = true
offset_left = 16.0
offset_top = 16.0
offset_right = 240.0
offset_bottom = 48.0
text = "state: idle"
```

Scene structure at a glance:

```
DemoScene (Node2D)
├── Player (CharacterBody2D, Player.cs)
│   ├── CollisionShape2D (circle, r=16)
│   ├── Body (Polygon2D — blue square, flips on direction)
│   ├── FacingIndicator (Polygon2D — white arrow, rotates to direction)
│   ├── Camera2D (current, follows the player)
│   └── TopDownMovementComponent  ← instance of Phase 4's scene
├── StaticBody2D (a wall, to prove collision still works through MoveAndSlide)
│   └── CollisionShape2D (rectangle)
└── HUD (CanvasLayer)
    ├── VirtualJoystick  ← instance of Phase 3's scene
    └── StateLabel (Label, unique-named %StateLabel)
```

Notes on the wiring:

- **`TopDownMovementComponent.VirtualJoystickPath = NodePath("../../HUD/VirtualJoystick")`** — relative from the component's own position in the tree (`Player/TopDownMovementComponent`): `..` → `Player`, `../..` → `DemoScene` (root), then down into `HUD/VirtualJoystick`. This is the one manual wiring step the PRD's "no manual wiring... beyond this" (§7.1) promise doesn't quite cover for free, because the joystick UI has to live under a `CanvasLayer` for correct screen-space rendering — it can't just be a child of the component the way `ActionInputSource` needs no wiring at all. One `NodePath` assignment in the Inspector (or, as here, in the `.tscn`) is the cost of that.
- **The wall (`StaticBody2D`) is there on purpose** — a demo with nothing to collide with wouldn't actually prove `MoveAndSlide()` collision resolution keeps working correctly with the acceleration/friction velocity model from Phase 1. Walk into it; the character should stop at the wall's surface, not clip through or jitter.
- **`Camera2D.current = true`** so running the scene directly is immediately useful — no manual camera setup needed to see the character move.

## 3. Running it

1. Open `addons/topdown_movement_2d/examples/demo_scene.tscn` in the Godot editor.
2. Run this scene directly (F6, or set it as the main scene temporarily via Project Settings if you want F5 to launch it).
3. **Desktop**: WASD/arrow keys (or a connected gamepad's left stick) move the character; the joystick UI stays invisible (`DisplayServer.IsTouchscreenAvailable()` is false on desktop).
4. **To test the joystick without a device**: enable *Project Settings → Input Devices → Pointing → Emulate Touch From Mouse*, then set `ForceShowJoystick = true` on the `TopDownMovementComponent` node in this scene (Inspector) and re-run — click-drag in the left half of the screen to steer.
5. Watch: `StateLabel` switches between `state: idle`/`state: moving`, the blue body flips left/right, the white `FacingIndicator` arrow tracks the exact movement angle independent of that flip, and walking into the wall stops the character cleanly.

## 4. Full PRD acceptance-criteria check (§12)

With Phase 6 in place, every criterion from the PRD is checkable directly, not just by inspection:

| Acceptance criterion | Where it's satisfied |
|---|---|
| Adding the module + one call → working movement, no other code | `topdown_movement_component.tscn` (Phase 4) ships with a default `Profile` pre-assigned; `AutoEnable = true` means movement works the instant the scene runs — see `Player.cs` above, which writes zero movement code. |
| `.tres` Inspector edits change feel live, no recompile | Phase 1 §"Verify," re-confirmable now: edit `default_movement_profile.tres` (or the running instance's `Profile` in the Inspector) while `demo_scene.tscn` is running. |
| Touch export → joystick auto-shows; desktop → keyboard, joystick hidden | Phase 3's `DisplayServer.IsTouchscreenAvailable()` check in `TopDownMovementComponent._Ready()`; visually confirmable in this demo on both platforms. |
| Analog: partial displacement → proportional speed | Phase 3's dead-zone remap in `VirtualJoystick.GetInputVector()`; drag the joystick partway in the demo and watch the character move slower than a full-radius drag. |
| No compile-time dependency on any `Lost`-specific script/node/autoload | Phase 4's audit + `grep -ri "lost" addons/topdown_movement_2d/ -r` (zero matches, including this examples folder). |
| No per-frame GC allocations in the movement/input hot path | Phase 5's audit of `_PhysicsProcess`/`GetCombinedInput`/each `IMovementInputSource`. |

All six are now either directly demonstrated by this scene or were verified by audit in earlier phases — the module is feature-complete against the PRD's v1 scope.

## What's intentionally still open

Per the PRD's own Non-Goals (§4) and Open Questions (§13), this demo does **not** include: aiming/attack input, a second "aim stick" on the joystick, per-surface movement modifiers, or a full gamepad-remapping UI. `FacingIndicator` in this demo exists specifically to show *where* an aiming system would hook in later (it's driven by the same `DirectionChanged` signal an aim system could also listen to, or override) — without this module taking a position on how aiming should actually work, which stays correctly out of scope for v1.

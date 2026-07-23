# Phase 1 — Core Movement

> Maps to PRD milestone **M1**.
> Previous: [Phase 0 — Environment Setup](./phase-0-environment-setup.md)
> Next: [Phase 2 — Input Abstraction](./phase-2-input-abstraction.md)

## Goal

A `CharacterBody2D` that accelerates toward a target velocity and decelerates back to zero, with every tunable number pulled from a `Resource` editable in the Inspector — no code edits to change how movement feels. Input is intentionally hardcoded to the keyboard for this phase; Phase 2 replaces that with the pluggable abstraction. Keeping input dumb here isolates the actual physics logic so it's easy to verify in isolation.

## 1. `MovementProfile.cs` — the tunable resource

`addons/topdown_movement_2d/scripts/MovementProfile.cs`:

```csharp
using Godot;

namespace TopDownMovement2D;

[GlobalClass]
[Tool]
public partial class MovementProfile : Resource
{
    [Export] public float MaxSpeed { get; set; } = 300f;
    [Export] public float Acceleration { get; set; } = 2000f;
    [Export] public float Friction { get; set; } = 1800f;

    [Export(PropertyHint.Range, "0,1,0.01")]
    public float DeadZone { get; set; } = 0.15f;

    [Export] public bool RotateToDirection { get; set; } = false;
    [Export] public float RotationSpeed { get; set; } = 10f;
    [Export] public bool AllowDiagonalNormalization { get; set; } = true;
}
```

Why each attribute:

- **`[GlobalClass]`** — registers `MovementProfile` as a first-class type in the Godot editor. Without it, you'd need to load the script manually every time you wanted a new profile; with it, "New Resource → MovementProfile" just shows up in the Inspector's type picker.
- **`[Tool]`** — lets the resource's values be read/written by editor code (relevant later if you build editor previews; harmless now).
- **`DeadZone` lives on the profile, not the joystick.** It's used by both the virtual joystick (Phase 3) and conceptually applies to any analog source (future gamepad stick drift). Keeping it on the shared profile means one number tunes dead zone behavior everywhere, per-character, matching the PRD's "designer-tunable" goal (§3).
- **`Friction` is a separate field from `Acceleration`**, not derived from it. This is the single most important number for "Brawl Stars feel" (PRD §6): high friction relative to acceleration gives a crisp stop; low friction gives the slidey, momentum-y stop Brawl Stars actually has. If you only remember one thing to play with, play with this ratio.

`resources/default_movement_profile.tres` — a ready-made instance so you're not forced to create one by hand before you can test anything:

```ini
[gd_resource type="Resource" script_class="MovementProfile" load_steps=2 format=3]

[ext_resource type="Script" path="res://addons/topdown_movement_2d/scripts/MovementProfile.cs" id="1_movement_profile"]

[resource]
script = ExtResource("1_movement_profile")
MaxSpeed = 300.0
Acceleration = 2000.0
Friction = 1800.0
DeadZone = 0.15
RotateToDirection = false
RotationSpeed = 10.0
AllowDiagonalNormalization = true
```

## 2. `TopDownMovementComponent.cs` — the movement logic

`addons/topdown_movement_2d/scripts/TopDownMovementComponent.cs`:

```csharp
using Godot;

namespace TopDownMovement2D;

[GlobalClass]
public partial class TopDownMovementComponent : Node
{
    [Export] public MovementProfile Profile { get; set; }
    [Export] public bool AutoEnable { get; set; } = true;

    private CharacterBody2D _body;
    private bool _enabled;

    public override void _Ready()
    {
        _body = GetParentOrNull<CharacterBody2D>();
        if (_body is null)
        {
            GD.PushError($"{nameof(TopDownMovementComponent)} must be a child of a CharacterBody2D.");
            return;
        }

        Profile ??= new MovementProfile();

        if (AutoEnable)
            Enable();
    }

    public void Enable() => _enabled = true;
    public void Disable() => _enabled = false;

    public override void _PhysicsProcess(double delta)
    {
        if (!_enabled || _body is null)
            return;

        // M1: hardcoded keyboard vector using Godot's built-in arrow-key actions.
        // Replaced with the pluggable input abstraction in Phase 2.
        Vector2 input = Input.GetVector("ui_left", "ui_right", "ui_up", "ui_down");
        float dt = (float)delta;

        if (input.LengthSquared() > 0f)
        {
            Vector2 targetVelocity = input * Profile.MaxSpeed;
            _body.Velocity = _body.Velocity.MoveToward(targetVelocity, Profile.Acceleration * dt);
        }
        else
        {
            _body.Velocity = _body.Velocity.MoveToward(Vector2.Zero, Profile.Friction * dt);
        }

        if (Profile.RotateToDirection && input.LengthSquared() > 0f)
        {
            float targetAngle = input.Angle();
            _body.Rotation = Mathf.LerpAngle(_body.Rotation, targetAngle, Profile.RotationSpeed * dt);
        }

        _body.MoveAndSlide();
    }
}
```

Design notes:

- **Why a `Node` component, not a `CharacterBody2D` subclass.** The PRD (§7.1) requires drag-and-drop onto *any* existing `CharacterBody2D`, including ones the developer already wrote their own script for. Subclassing `CharacterBody2D` would force the developer's player script to inherit from ours, or force a wrapper — a hard dependency the PRD explicitly rejects ("independent / portable," §3). A plain `Node` child that reaches up via `GetParentOrNull<CharacterBody2D>()` composes with anything.
- **`Velocity.MoveToward(target, delta)`** is Godot's built-in "move linearly toward a target vector at a max rate per call" — exactly acceleration/friction expressed as one line, and it's frame-rate independent because we scale the max-delta argument by `dt` ourselves. This is the whole "physics feel" of the module; everything else is bookkeeping.
- **Two branches (input vs. no input) instead of one formula** because acceleration and friction are conceptually different forces with independently-tunable rates — collapsing them into one `MoveToward` call using a single rate would lose the "slidey stop vs. crisp stop" tuning axis that's central to the Brawl Stars feel (PRD §6).
- **`Profile ??= new MovementProfile()`** — if a developer forgets to assign a profile, you get default-tuned movement instead of a null-reference crash or, worse, silently-zero movement they'll spend twenty minutes debugging.
- **Rotation is applied before `MoveAndSlide()`**, not after — `MoveAndSlide()` reads `Rotation` when resolving the body's shape for collision, so if a consumer later wants rotation-aware collision shapes, ordering already supports it.

## 3. Manual test scene

You don't need the full demo (that's Phase 6) to verify Phase 1 — a throwaway test scene is faster feedback:

1. In Godot: **Scene → New Scene → 2D Scene**, root node `CharacterBody2D`, rename it `TestPlayer`.
2. Add a child `CollisionShape2D` with a `CircleShape2D` (radius ~16) so it has something to collide with.
3. Add a child `ColorRect` (size ~32×32, centered) so you can see it move — placeholder visuals only, per PRD this ships without needing real art.
4. Select `TestPlayer`, add a child `Node`, rename it `TopDownMovementComponent`, attach `addons/topdown_movement_2d/scripts/TopDownMovementComponent.cs`.
5. In the Inspector, drag `addons/topdown_movement_2d/resources/default_movement_profile.tres` onto the `Profile` field.
6. Run the scene (F6). Arrow keys should move the `ColorRect` with a visible ramp-up and a visible coast-to-stop on release — not an instant snap in either direction.

## Verify before moving on

- [ ] `dotnet build` succeeds.
- [ ] Arrow keys move the test character; releasing keys decelerates rather than stopping instantly.
- [ ] Changing `Friction` in the Inspector *while the scene is running* changes how the character stops, live (Godot hot-reloads exported `Resource` value changes) — this is the PRD's live-tunability acceptance criterion, worth confirming now while it's this cheap to check.
- [ ] Diagonal movement (e.g. holding Up+Right) isn't faster than axis-aligned movement — `Input.GetVector` normalizes this for you; just eyeball it.

Next: [Phase 2 — Input Abstraction](./phase-2-input-abstraction.md).

# Phase 3 — Virtual Joystick

> Maps to PRD milestone **M3**.
> Previous: [Phase 2 — Input Abstraction](./phase-2-input-abstraction.md)
> Next: [Phase 4 — Packaging](./phase-4-packaging.md)

## Goal

A touch-driven on-screen joystick satisfying PRD §7.2 in full: dynamic (floating) or fixed placement, configurable dead zone, analog magnitude, placeholder visuals included, multi-touch safe, and it plugs into the `IMovementInputSource` abstraction from Phase 2 with zero changes to `TopDownMovementComponent`'s movement math. This is the phase the PRD itself flags as the riskiest (§14 Risks) — touch feel is fiddly — so the design below front-loads the parts most likely to need iteration.

## 1. `VirtualJoystick.cs`

`addons/topdown_movement_2d/scripts/VirtualJoystick.cs`:

```csharp
using Godot;

namespace TopDownMovement2D;

[GlobalClass]
public partial class VirtualJoystick : Control, IMovementInputSource
{
    public enum JoystickMode
    {
        Fixed,
        Dynamic
    }

    [Export] public JoystickMode Mode { get; set; } = JoystickMode.Dynamic;
    [Export] public Rect2 TouchRegion { get; set; } = new Rect2(0f, 0f, 0.5f, 1f);
    [Export] public float Radius { get; set; } = 80f;
    [Export] public MovementProfile Profile { get; set; }
    [Export] public NodePath BasePath { get; set; }
    [Export] public NodePath KnobPath { get; set; }

    private Control _base;
    private Control _knob;
    private Vector2 _origin;
    private Vector2 _current;
    private int _activeTouchIndex = -1;

    public bool IsActive => _activeTouchIndex != -1;

    public override void _Ready()
    {
        _base = GetNodeOrNull<Control>(BasePath);
        _knob = GetNodeOrNull<Control>(KnobPath);
        SetTracking(false);
    }

    public override void _Input(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventScreenTouch touch:
                HandleTouch(touch);
                break;
            case InputEventScreenDrag drag:
                HandleDrag(drag);
                break;
        }
    }

    public Vector2 GetInputVector()
    {
        if (_activeTouchIndex == -1)
            return Vector2.Zero;

        Vector2 offset = _current - _origin;
        float distance = offset.Length();
        float magnitude = Mathf.Clamp(distance / Radius, 0f, 1f);

        float deadZone = Profile?.DeadZone ?? 0.15f;
        if (magnitude < deadZone)
            return Vector2.Zero;

        float remapped = (magnitude - deadZone) / (1f - deadZone);
        return offset.Normalized() * remapped;
    }

    public void SetEnabled(bool enabled)
    {
        Visible = enabled;
        SetProcessInput(enabled);

        if (!enabled)
        {
            _activeTouchIndex = -1;
            SetTracking(false);
        }
    }

    private void HandleTouch(InputEventScreenTouch touch)
    {
        if (touch.Pressed)
        {
            if (_activeTouchIndex != -1)
                return;

            if (!IsInsideTouchRegion(touch.Position))
                return;

            _activeTouchIndex = touch.Index;
            _origin = Mode == JoystickMode.Dynamic ? touch.Position : GetFixedOrigin();
            _current = touch.Position;

            if (Mode == JoystickMode.Dynamic)
                PlaceBaseAt(_origin);

            SetTracking(true);
            UpdateKnobVisual();
        }
        else if (touch.Index == _activeTouchIndex)
        {
            _activeTouchIndex = -1;
            _current = _origin;
            SetTracking(false);
            UpdateKnobVisual();
        }
    }

    private void HandleDrag(InputEventScreenDrag drag)
    {
        if (drag.Index != _activeTouchIndex)
            return;

        _current = drag.Position;
        UpdateKnobVisual();
    }

    private bool IsInsideTouchRegion(Vector2 screenPosition)
    {
        Vector2 viewportSize = GetViewportRect().Size;
        var region = new Rect2(TouchRegion.Position * viewportSize, TouchRegion.Size * viewportSize);
        return region.HasPoint(screenPosition);
    }

    private Vector2 GetFixedOrigin()
    {
        return _base is null ? GlobalPosition : _base.GlobalPosition + _base.Size / 2f;
    }

    private void PlaceBaseAt(Vector2 globalPosition)
    {
        if (_base is null)
            return;

        _base.GlobalPosition = globalPosition - _base.Size / 2f;
    }

    private void UpdateKnobVisual()
    {
        if (_knob is null || _base is null)
            return;

        Vector2 offset = _current - _origin;
        float clampedDistance = Mathf.Min(offset.Length(), Radius);
        Vector2 clampedOffset = offset.Length() > 0f ? offset.Normalized() * clampedDistance : Vector2.Zero;

        _knob.GlobalPosition = _base.GlobalPosition + _base.Size / 2f + clampedOffset - _knob.Size / 2f;
    }

    private void SetTracking(bool tracking)
    {
        bool visible = tracking || Mode == JoystickMode.Fixed;
        if (_base is not null) _base.Visible = visible;
        if (_knob is not null) _knob.Visible = visible;
    }
}
```

Walking through the trickier decisions:

- **`_Input`, not `_GuiInput`.** Godot Controls normally handle input through `_GuiInput`, which is filtered by mouse/touch-pass rules and z-order among Controls. Using the raw `_Input` callback instead means the joystick reliably sees every touch event regardless of what else is in the UI tree above/below it — important since this module has to work correctly when dropped into a project with its own HUD.
- **Touch tracking is index-based, not "any touch."** `_activeTouchIndex` locks onto exactly the finger (`touch.Index`) that started the gesture inside `TouchRegion`, and every subsequent drag/release event is checked against that same index before being accepted. This is the multi-touch-safety requirement from PRD §7.2 — a second finger landing anywhere (e.g. a future aim stick) is ignored outright by this joystick instead of stealing or corrupting the drag.
- **Dead zone is remapped, not just clamped to zero.** Clamping alone (`if (magnitude < deadZone) return 0`) would make output jump discontinuously from `0` to `(1 - deadZone)` the instant a touch crosses the dead-zone boundary — a visible "pop" in movement speed. Remapping `[deadZone, 1] → [0, 1]` (the `remapped` line) makes magnitude increase continuously from the dead-zone edge, so the "partial push = partial speed" requirement (PRD §6) holds smoothly through the entire range, not just outside the dead zone.
- **Dead zone reads from `Profile.DeadZone`, not a field of its own on the joystick.** `TopDownMovementComponent` assigns its `MovementProfile` onto the joystick's `Profile` property on `_Ready()` (see Phase 2's wiring, extended below) — so dead zone stays a single number that tunes both "how twitchy does touch feel" and (already, from Phase 2) is available for a future analog-gamepad dead zone, all from the one Inspector-editable resource. The `??` fallback to `0.15f` only matters if someone uses `VirtualJoystick` completely standalone, outside the component.
- **Dynamic vs. Fixed only changes where `_origin` is computed, not the drag math.** `GetInputVector()` doesn't know or care which mode is active — it only ever looks at `_current - _origin`. This keeps the two modes from PRD §7.2 as a ~4-line difference (`HandleTouch`'s mode check) instead of two parallel implementations.
- **`SetEnabled(false)` resets `_activeTouchIndex`.** Without this, disabling the joystick mid-drag (e.g. `ForceHideJoystick` toggled at runtime, or a platform re-check) would leave a phantom "active" touch that never receives its release event, permanently reporting the last drag position as current input. This is exactly the kind of stuck-input bug that's easy to miss in a quick desktop test and only shows up on a real device — worth remembering for the Phase 5 mobile test pass.

## 2. Placeholder scene: `virtual_joystick.tscn`

Ships with the module per PRD §7.2 ("default placeholder visuals ship with the module") and §10 — no external image assets, just two `Panel` nodes styled into circles via `StyleBoxFlat` corner radii:

`addons/topdown_movement_2d/scenes/virtual_joystick.tscn`:

```ini
[gd_scene load_steps=4 format=3]

[ext_resource type="Script" path="res://addons/topdown_movement_2d/scripts/VirtualJoystick.cs" id="1_joystick"]

[sub_resource type="StyleBoxFlat" id="StyleBoxFlat_base"]
bg_color = Color(1, 1, 1, 0.25)
corner_radius_top_left = 64
corner_radius_top_right = 64
corner_radius_bottom_right = 64
corner_radius_bottom_left = 64

[sub_resource type="StyleBoxFlat" id="StyleBoxFlat_knob"]
bg_color = Color(1, 1, 1, 0.55)
corner_radius_top_left = 32
corner_radius_top_right = 32
corner_radius_bottom_right = 32
corner_radius_bottom_left = 32

[node name="VirtualJoystick" type="Control"]
layout_mode = 3
anchor_right = 1.0
anchor_bottom = 1.0
grow_horizontal = 2
grow_vertical = 2
mouse_filter = 2
script = ExtResource("1_joystick")
Radius = 64.0
BasePath = NodePath("Base")
KnobPath = NodePath("Knob")

[node name="Base" type="Panel" parent="."]
custom_minimum_size = Vector2(128, 128)
offset_right = 128.0
offset_bottom = 128.0
mouse_filter = 2
theme_override_styles/panel = SubResource("StyleBoxFlat_base")
visible = false

[node name="Knob" type="Panel" parent="."]
custom_minimum_size = Vector2(64, 64)
offset_right = 64.0
offset_bottom = 64.0
mouse_filter = 2
theme_override_styles/panel = SubResource("StyleBoxFlat_knob")
visible = false
```

- Root `VirtualJoystick` fills the whole viewport (`anchor_right/bottom = 1.0`) — it needs to cover the entire screen so `TouchRegion` (a *fraction* of that full rect) is what actually restricts where a touch is accepted, not the node's own bounds.
- `mouse_filter = 2` (`Ignore`) on all three nodes: none of this UI should ever intercept `_GuiInput`/mouse clicks meant for other UI — it only reacts through `_Input`, independent of the GUI filter chain.
- `Radius = 64.0` in the scene overrides the script's `80f` default so the knob's max travel visually matches the 128px base circle's radius exactly (64px) — a case where the *scene* instance tunes a value differently from the *script* default, which is normal and expected in Godot.
- Both `Base` and `Knob` start `visible = false` — `VirtualJoystick._Ready()` calls `SetTracking(false)`, which matches this, and `Dynamic` mode relies on nothing being visible until the first touch places `Base` at the touch point.

**A note on verifying this file:** this `.tscn` was hand-authored as text (not exported from the Godot editor) to keep this guide fully self-contained. The syntax follows Godot 4's documented scene format and the C# script's exported property names exactly, but the one thing that can't be verified without opening Godot itself is the file parsing cleanly — do that first, before wiring it into anything else:

- [ ] Open `addons/topdown_movement_2d/scenes/virtual_joystick.tscn` in the Godot editor. It should load without errors and show `VirtualJoystick → Base, Knob` in the scene tree.

## 3. Wiring into `TopDownMovementComponent`

Extending Phase 2's component (full file already contains this after the edits below — shown here as the diff from Phase 2 for clarity):

```csharp
[Export] public NodePath VirtualJoystickPath { get; set; }

// Manual overrides for testing a specific input mode in-editor (PRD §7.2).
// Leave both false to use platform auto-detection.
[Export] public bool ForceShowJoystick { get; set; } = false;
[Export] public bool ForceHideJoystick { get; set; } = false;

private VirtualJoystick _joystick;

public override void _Ready()
{
    // ...CharacterBody2D resolution, Profile ??=, EnsureDefaultActions(),
    // ActionInputSource registration all unchanged from Phase 2...

    _joystick = GetNodeOrNull<VirtualJoystick>(VirtualJoystickPath);
    if (_joystick is not null)
    {
        _joystick.Profile = Profile;
        bool showJoystick = ForceShowJoystick || (!ForceHideJoystick && DisplayServer.IsTouchscreenAvailable());
        _joystick.SetEnabled(showJoystick);
        AddInputSource(_joystick);
    }

    if (AutoEnable)
        Enable();
}
```

This is the payoff of Phase 2's design: adding full touch support to the component took **exactly this** — resolve the node, hand it the shared `Profile`, decide visibility, and register it as a source. `_PhysicsProcess` and `GetCombinedInput()` did not change at all. Because `AddInputSource` inserts at the front of the priority list (Phase 2), the joystick — when a finger is actually on it — always wins over keyboard/gamepad state, satisfying "on a touch/mobile export, a virtual joystick... drives movement" without needing to special-case platforms anywhere in the movement math.

`DisplayServer.IsTouchscreenAvailable()` is what implements PRD §7.2's auto-detection ("detects touch-capable platforms... on desktop it stays hidden"). `ForceShowJoystick`/`ForceHideJoystick` are the PRD's required manual override, useful for testing the joystick's feel on a desktop build without deploying to a device every iteration (bind it to a debug key, or just flip the Inspector checkbox and re-run).

## 4. Testing without a physical device

You don't need a phone to iterate on this — Godot can emulate touch from the mouse:

1. **Project Settings → Input Devices → Pointing → Emulate Touch From Mouse** → enable.
2. In your test scene (build one now: a `CharacterBody2D` with `TopDownMovementComponent` as before, plus a `CanvasLayer` containing an instance of `virtual_joystick.tscn`), set `TopDownMovementComponent.VirtualJoystickPath` to point at the joystick instance, and set `ForceShowJoystick = true` (so it's visible on your desktop even though `IsTouchscreenAvailable()` is false there).
3. Run the scene. Click-and-drag with the mouse in the left half of the window should behave exactly like a touch drag: base appears at click point, knob follows the drag clamped to `Radius`, character moves proportionally to drag distance, and releasing snaps the knob back and stops the character (with friction, not an instant stop — same deceleration path as keyboard).

This desktop emulation is good enough to validate dead zone feel, dynamic-vs-fixed placement, and the priority-over-keyboard behavior. It is **not** a substitute for a real device pass — multi-touch behavior and touch-region edge cases genuinely differ from mouse emulation, which is exactly why the PRD calls this out as a separate risk (§14) and Phase 5 includes a dedicated mobile export test.

## Verify before moving on

- [ ] `dotnet build` succeeds.
- [ ] `virtual_joystick.tscn` opens cleanly in the Godot editor.
- [ ] With mouse-emulated touch: dragging inside the joystick's region moves the character with visibly proportional (analog) speed — a small drag is slower than a full-radius drag, not just "on vs. off."
- [ ] Releasing the drag returns the character to keyboard control immediately (first-active-source-wins from Phase 2).
- [ ] Small, near-center jitter (tiny mouse movements right after clicking) produces no movement — confirms the dead zone.

Next: [Phase 4 — Packaging](./phase-4-packaging.md).

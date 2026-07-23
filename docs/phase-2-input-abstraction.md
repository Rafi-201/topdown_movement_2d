# Phase 2 — Input Abstraction

> Maps to PRD milestone **M2**.
> Previous: [Phase 1 — Core Movement](./phase-1-core-movement.md)
> Next: [Phase 3 — Virtual Joystick](./phase-3-virtual-joystick.md)

## Goal

Replace Phase 1's hardcoded `Input.GetVector("ui_left", ...)` with a pluggable abstraction, per PRD §7.2: "regardless of source (keyboard, touch joystick, gamepad), the module reduces input to a single normalized `Vector2`... new input sources can be added later without touching movement code." Gamepad (PRD's stretch goal) falls out of this almost for free, as you'll see below.

## 1. The contract: `IMovementInputSource`

`addons/topdown_movement_2d/scripts/input/IMovementInputSource.cs`:

```csharp
using Godot;

namespace TopDownMovement2D;

public interface IMovementInputSource
{
    bool IsActive { get; }
    Vector2 GetInputVector();
}
```

`IsActive` exists as a separate member (not just "check if the vector is zero") so the component can implement clean **priority ordering** between sources — see step 4.

## 2. `MovementInputMap.cs` — the module's own input actions

`addons/topdown_movement_2d/scripts/input/MovementInputMap.cs`:

```csharp
using Godot;

namespace TopDownMovement2D;

public static class MovementInputMap
{
    public const string MoveUp = "topdown_move_up";
    public const string MoveDown = "topdown_move_down";
    public const string MoveLeft = "topdown_move_left";
    public const string MoveRight = "topdown_move_right";

    public static void EnsureDefaultActions()
    {
        EnsureAction(MoveUp,
            new InputEventKey { Keycode = Key.W },
            new InputEventKey { Keycode = Key.Up },
            new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = -1f });

        EnsureAction(MoveDown,
            new InputEventKey { Keycode = Key.S },
            new InputEventKey { Keycode = Key.Down },
            new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = 1f });

        EnsureAction(MoveLeft,
            new InputEventKey { Keycode = Key.A },
            new InputEventKey { Keycode = Key.Left },
            new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = -1f });

        EnsureAction(MoveRight,
            new InputEventKey { Keycode = Key.D },
            new InputEventKey { Keycode = Key.Right },
            new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = 1f });
    }

    private static void EnsureAction(string action, params InputEvent[] events)
    {
        if (InputMap.HasAction(action))
            return;

        InputMap.AddAction(action);
        foreach (InputEvent ev in events)
            InputMap.ActionAddEvent(action, ev);
    }
}
```

This directly answers one of the PRD's open questions (§13): *"Do we need an Input Map–based fallback for keyboard, so developers can rebind keys via project settings?"* — **yes**, and this is why: the module defines its own `topdown_move_*` actions instead of Godot's built-in `ui_*` ones, for two reasons:

1. **No collision.** If the host project already uses `ui_left`/`ui_right` for a menu or something else, hijacking them for gameplay movement would be a silent conflict. Module-owned action names avoid that entirely (this is also why the PRD requires "no references to `Lost`-specific... project settings," §7.5 — owning your own action names is what makes that promise keepable).
2. **Rebindable for free.** Because these are real `InputMap` actions, they show up in **Project Settings → Input Map** like any other action. A developer can rebind WASD to IJKL without touching a line of code.

`EnsureAction` is idempotent and non-destructive: if the action already exists (e.g. the developer pre-configured it, or `_Ready()` runs twice in the editor), it's left alone rather than overwritten — respects manual rebinding.

## 3. `ActionInputSource.cs` — keyboard *and* gamepad, one class

`addons/topdown_movement_2d/scripts/input/ActionInputSource.cs`:

```csharp
using Godot;

namespace TopDownMovement2D;

public sealed class ActionInputSource : IMovementInputSource
{
    private readonly MovementProfile _profile;

    public ActionInputSource(MovementProfile profile)
    {
        _profile = profile;
    }

    public bool IsActive => GetInputVector().LengthSquared() > 0f;

    public Vector2 GetInputVector()
    {
        return _profile.AllowDiagonalNormalization
            ? Input.GetVector(MovementInputMap.MoveLeft, MovementInputMap.MoveRight, MovementInputMap.MoveUp, MovementInputMap.MoveDown)
            : GetRawVector();
    }

    private static Vector2 GetRawVector()
    {
        float x = Input.GetActionStrength(MovementInputMap.MoveRight) - Input.GetActionStrength(MovementInputMap.MoveLeft);
        float y = Input.GetActionStrength(MovementInputMap.MoveDown) - Input.GetActionStrength(MovementInputMap.MoveUp);
        return new Vector2(x, y);
    }
}
```

**Why this covers the PRD's gamepad stretch goal without a separate class:** `MovementInputMap` binds the *same four actions* to both keys and left-stick axes (`JoyAxis.LeftX`/`LeftY`). `Input.GetVector` (and `GetActionStrength`) already merge every physical binding on an action — that's a core Godot feature, not something this module builds. So "keyboard vs. gamepad" was never really two different input problems; it's one problem (four directional actions) with two sets of physical bindings. A dedicated `GamepadInputSource` class would just duplicate this logic under a different name.

**Why `GetInputVector` re-reads `_profile.AllowDiagonalNormalization` every call instead of caching it in the constructor:** `MovementProfile` is a live-tunable `Resource` — the whole point of Phase 1 was that Inspector edits apply without recompiling. Caching the flag once would silently break that for this one setting.

## 4. Wiring it into the component: priority-ordered sources

`addons/topdown_movement_2d/scripts/TopDownMovementComponent.cs` (relevant changes from Phase 1):

```csharp
using System.Collections.Generic;
using Godot;

namespace TopDownMovement2D;

[GlobalClass]
public partial class TopDownMovementComponent : Node
{
    [Export] public MovementProfile Profile { get; set; }
    [Export] public bool AutoEnable { get; set; } = true;

    private readonly List<IMovementInputSource> _inputSources = new();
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

        MovementInputMap.EnsureDefaultActions();
        _inputSources.Add(new ActionInputSource(Profile));

        if (AutoEnable)
            Enable();
    }

    public void Enable() => _enabled = true;
    public void Disable() => _enabled = false;

    /// <summary>
    /// Register an additional input source (e.g. a virtual joystick). Sources added
    /// this way are checked before ones already registered, so the most recently
    /// added source wins whenever it's active.
    /// </summary>
    public void AddInputSource(IMovementInputSource source) => _inputSources.Insert(0, source);

    public override void _PhysicsProcess(double delta)
    {
        if (!_enabled || _body is null)
            return;

        Vector2 input = GetCombinedInput();
        float dt = (float)delta;

        // ...unchanged from Phase 1 from here down...

        _body.MoveAndSlide();
    }

    private Vector2 GetCombinedInput()
    {
        foreach (IMovementInputSource source in _inputSources)
        {
            if (source.IsActive)
                return source.GetInputVector();
        }

        return Vector2.Zero;
    }
}
```

Two design decisions worth understanding before Phase 3 wires in the joystick:

- **`_inputSources` is a priority-ordered list, first active source wins** — not a blend of all active sources. Blending (e.g. averaging keyboard + joystick vectors) sounds appealing but produces worse behavior: if a stray touch or a controller with slight stick drift is "active" at the same time as deliberate keyboard input, blending would corrupt the deliberate input with noise. First-active-wins means whichever source the player is *actually* using right now drives movement, cleanly.
- **`AddInputSource` inserts at the front, not the back.** This is what lets Phase 3 add the virtual joystick as a *higher-priority* source than the base keyboard/gamepad source without this file changing again — exactly the "new input sources can be added later without touching movement code" goal from the PRD. On a touch device, if a player's finger is on the joystick, that should win over any incidental keyboard/controller state; putting the joystick at the front of the list gets that behavior automatically once it's registered.

## Verify before moving on

- [ ] `dotnet build` succeeds.
- [ ] Repeat the Phase 1 manual test: WASD *and* arrow keys both move the character (Phase 1 only had arrow keys via `ui_*`).
- [ ] Open **Project Settings → Input Map** after running the scene once — you should see `topdown_move_up/down/left/right` listed with their key + joypad-axis bindings, confirming `EnsureDefaultActions()` ran and actions are rebindable.
- [ ] If you have a gamepad handy: the left stick moves the character with analog magnitude (light push = slow), with no code specific to gamepad having been written.

Next: [Phase 3 — Virtual Joystick](./phase-3-virtual-joystick.md).

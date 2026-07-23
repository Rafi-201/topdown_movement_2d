using Godot;

namespace TopDownMovement2D;

/// <summary>
/// Defines the module's own InputMap actions and binds sensible defaults
/// (WASD + arrows + left gamepad stick) the first time they're needed.
///
/// The module owns its own action names (rather than repurposing Godot's
/// built-in "ui_*" actions) so it never collides with a host project's own
/// input map, and so a developer can rebind these from Project Settings →
/// Input Map like any other action — no code changes required.
/// </summary>
public static class MovementInputMap
{
    public const string MoveUp = "move_up";
    public const string MoveDown = "move_down";
    public const string MoveLeft = "move_left";
    public const string MoveRight = "move_right";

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
        // If the host project (or a previous run) already defined this action,
        // leave it alone — respects any manual rebinding in Project Settings.
        if (InputMap.HasAction(action))
            return;

        InputMap.AddAction(action);
        foreach (InputEvent ev in events)
            InputMap.ActionAddEvent(action, ev);
    }
}

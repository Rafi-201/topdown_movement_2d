using Godot;

namespace TopDownMovement2D;

/// <summary>
/// Keyboard AND gamepad in one source: both are bound to the same
/// MovementInputMap actions (see MovementInputMap.EnsureDefaultActions),
/// so Input.GetVector merges them for free — no separate gamepad class needed.
/// </summary>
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

    // Input.GetVector normalizes diagonals for you. When a profile opts out of
    // normalization (AllowDiagonalNormalization = false), fall back to a plain
    // axis sum so diagonal movement is deliberately ~1.41x — some games want that.
    private static Vector2 GetRawVector()
    {
        float x = Input.GetActionStrength(MovementInputMap.MoveRight) - Input.GetActionStrength(MovementInputMap.MoveLeft);
        float y = Input.GetActionStrength(MovementInputMap.MoveDown) - Input.GetActionStrength(MovementInputMap.MoveUp);
        return new Vector2(x, y);
    }
}

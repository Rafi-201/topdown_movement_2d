using Godot;

namespace TopDownMovement2D;

/// <summary>
/// A source of normalized (direction * magnitude, magnitude in 0..1) movement input.
/// Implement this to add a new input method without touching TopDownMovementComponent.
/// </summary>
public interface IMovementInputSource
{
    /// <summary>Whether this source currently has meaningful input to contribute.</summary>
    bool IsActive { get; }

    /// <summary>Direction * magnitude. Only meaningful while IsActive is true.</summary>
    Vector2 GetInputVector();
}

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

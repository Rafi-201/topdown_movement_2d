using System.Collections.Generic;
using Godot;

namespace TopDownMovement2D;

[GlobalClass]
public partial class TopDownMovementComponent : Node
{
    [Signal] public delegate void MovementStartedEventHandler();
    [Signal] public delegate void MovementStoppedEventHandler();
    [Signal] public delegate void DirectionChangedEventHandler(Vector2 direction);

    [Export] public MovementProfile Profile { get; set; }
    [Export] public bool AutoEnable { get; set; } = true;

    [Export] public NodePath VirtualJoystickPath { get; set; }

    // Manual overrides for testing a specific input mode in-editor (PRD §7.2).
    // Leave both false to use platform auto-detection.
    [Export] public bool ForceShowJoystick { get; set; } = false;
    [Export] public bool ForceHideJoystick { get; set; } = false;

    private readonly List<IMovementInputSource> _inputSources = new();
    private CharacterBody2D _body;
    private VirtualJoystick _joystick;
    private bool _enabled;
    private bool _wasMoving;
    private Vector2 _lastDirection;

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

        EmitMovementSignals(input);
    }

    private void EmitMovementSignals(Vector2 input)
    {
        bool isMoving = input.LengthSquared() > 0.0001f;

        if (isMoving && !_wasMoving)
            EmitSignal(SignalName.MovementStarted);
        else if (!isMoving && _wasMoving)
            EmitSignal(SignalName.MovementStopped);

        if (isMoving)
        {
            Vector2 direction = input.Normalized();
            if (!direction.IsEqualApprox(_lastDirection))
            {
                EmitSignal(SignalName.DirectionChanged, direction);
                _lastDirection = direction;
            }
        }

        _wasMoving = isMoving;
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

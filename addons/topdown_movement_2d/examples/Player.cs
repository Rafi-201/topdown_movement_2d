using Godot;
using TopDownMovement2D;

namespace TopDownMovement2D.Examples;

/// <summary>
/// Minimal example character for the module's demo scene (see demo_scene.tscn).
/// Shows the full target developer experience from PRD §9: assign a Profile,
/// let TopDownMovementComponent do the rest, and react to its signals instead
/// of polling Velocity every frame.
/// </summary>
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
		// Body flips left/right like a typical 2D character sprite.
		_body.Scale = new Vector2(direction.X < 0f ? -1f : 1f, 1f);

		// FacingIndicator points the exact direction, independent of the body flip -
		// stands in for the kind of separately-aimed element (aim reticle, weapon)
		// the PRD calls out in §7.3/§4 as a hook this module should support without
		// implementing aiming itself.
		_facingIndicator.Rotation = direction.Angle();
	}
}

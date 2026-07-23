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

	// Fractional screen rect (0..1 of the viewport) where a first touch is accepted.
	// Default: left half of the screen — movement thumb territory, leaving the right
	// half free for a future aim stick or action buttons.
	[Export] public Rect2 TouchRegion { get; set; } = new Rect2(0f, 0f, 0.5f, 1f);

	[Export] public float Radius { get; set; } = 80f;

	// Assigned by TopDownMovementComponent so dead zone stays centrally tunable
	// from the same MovementProfile that drives everything else (see Phase 1).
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

		// Remap [deadZone, 1] -> [0, 1] so magnitude is continuous right past the
		// dead zone edge instead of jumping from 0 to (1 - deadZone).
		float remapped = (magnitude - deadZone) / (1f - deadZone);
		return offset.Normalized() * remapped;
	}

	/// <summary>
	/// Enables/disables touch tracking and visibility entirely — used by
	/// TopDownMovementComponent's platform auto-detection (Phase 3 wiring)
	/// so the joystick doesn't intercept input at all on desktop, not just
	/// visually hide.
	/// </summary>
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
			// Already tracking a finger — ignore a second one (e.g. a future aim
			// stick's touch) so this joystick stays single-touch-safe.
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

# Phase 5 — Polish: Signals, Rotation, Mobile Export Pass

> Maps to PRD milestone **M5**.
> Previous: [Phase 4 — Packaging](./phase-4-packaging.md)
> Next: [Phase 6 — Example Character](./phase-6-example-character.md)

## Goal

The last milestone before this is a finished v1: signals so other systems (animation, state machines) can react to movement without polling every frame (PRD §7.3), the rotation option already scaffolded back in Phase 1 gets exercised and explained properly, an audit against the PRD's non-functional requirements (§8), and a real Android export test — the one verification step nothing in this repo can do for you.

## 1. Signals

`TopDownMovementComponent` now declares and emits three signals, exactly as specified in PRD §7.3:

```csharp
[Signal] public delegate void MovementStartedEventHandler();
[Signal] public delegate void MovementStoppedEventHandler();
[Signal] public delegate void DirectionChangedEventHandler(Vector2 direction);
```

And at the bottom of the class:

```csharp
private bool _wasMoving;
private Vector2 _lastDirection;

// called at the end of _PhysicsProcess, after MoveAndSlide()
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
```

Called from the end of `_PhysicsProcess`:

```csharp
_body.MoveAndSlide();

EmitMovementSignals(input);
```

Design choices:

- **Signals fire off `input` (player intent), not off `_body.Velocity` (physical result).** If a character is shoved into a wall and its actual velocity gets zeroed out by collision resolution while the player is still holding a direction, `MovementStarted`/`Stopped` firing on physical velocity would misreport "stopped" even though the player is still trying to move — confusing for anything listening for "is the player trying to move" (e.g. to decide whether to play a walk or idle animation). Reading intent (`input`) instead of the collision-affected result is the more useful signal for exactly the consumers the PRD names — "so animation/state-machine systems can react."
- **`MovementStarted`/`Stopped` are edge-triggered, not fired every frame.** `_wasMoving` tracks the previous frame's state so the signal only fires on the transition — a state machine listening for `MovementStarted` should get exactly one call per "player started moving" event, not sixty calls a second while held.
- **`DirectionChanged` only fires when direction actually changes**, using `IsEqualApprox` rather than exact equality (float comparison) — comparing normalized direction vectors, not raw input, so magnitude changes alone (e.g. easing a joystick further out in the same direction) don't spam the signal; only an actual change in facing does.
- **Threshold `0.0001f`, not `0f`,** for the "is moving" check — avoids the signal flapping on floating-point noise right at exactly zero, which `LengthSquared() > 0f` is vulnerable to after repeated vector math.

### Using the signals (state machine example)

```csharp
public override void _Ready()
{
    var movement = GetNode<TopDownMovementComponent>("TopDownMovementComponent");
    movement.MovementStarted += () => _animator.Play("run");
    movement.MovementStopped += () => _animator.Play("idle");
    movement.DirectionChanged += direction => _sprite.FlipH = direction.X < 0;
}
```

This is the entire point of exposing signals instead of making animation code poll `Velocity` every frame in its own `_Process` — one wiring call in `_Ready()`, zero coupling between the movement module and however the consuming project handles animation.

## 2. Rotation option

`RotateToDirection` and `RotationSpeed` were already fields on `MovementProfile` since Phase 1, and the rotation application was already in `TopDownMovementComponent._PhysicsProcess` since Phase 1 — this phase is really just about understanding *why* it defaults off and how to use it correctly, since it's easy to enable and get worse-looking results than not using it at all:

```csharp
if (Profile.RotateToDirection && input.LengthSquared() > 0f)
{
    float targetAngle = input.Angle();
    _body.Rotation = Mathf.LerpAngle(_body.Rotation, targetAngle, Profile.RotationSpeed * dt);
}
```

- **Defaults to `false`** because the PRD explicitly anticipates games where the body and its visible sprite are aimed independently — "some games want a separately-aimed sprite" (§7.3). Brawl Stars itself is this case: the character's *body* doesn't rotate to face movement direction at all; only a separate aim reticle/arm does, driven by a different input than movement. Turning `RotateToDirection` on is for simpler top-down games (e.g. a boat, car, or non-aiming character) where facing = movement direction.
- **`Mathf.LerpAngle`, not a direct assignment**, so rotation eases toward the target angle over `RotationSpeed` rather than snapping — consistent with the rest of the module's "nothing is instant" feel philosophy from Phase 1's acceleration/friction.
- **Only updates while there's input.** Without the `input.LengthSquared() > 0f` guard, a character coasting to a stop (Phase 1's friction phase, zero input but nonzero velocity) would hold its last rotation target forever since `input.Angle()` on a zero vector is `0`, which would snap rotation toward facing right (angle 0) the instant the player releases input — a visible, wrong pop. Gating on live input avoids that entirely.

## 3. Non-functional requirement audit (PRD §8)

Worth actually checking these against the finished code rather than assuming:

- **No per-frame heap allocations in the hot path.** `_PhysicsProcess` → `GetCombinedInput()` iterates `_inputSources` (declared as `List<IMovementInputSource>`, not the `IEnumerable<T>` interface) — calling `foreach` directly on a concrete `List<T>` uses its struct-based enumerator, so this doesn't box or allocate. Every input source's `GetInputVector()` returns a `Vector2` (struct) computed from engine calls (`Input.GetVector`, `Input.GetActionStrength`) that don't allocate per-call. No `new`, no LINQ, anywhere in `_PhysicsProcess` or anything it calls. Confirm this holds if you extend the module later — it's an easy invariant to accidentally break by, say, adding a LINQ `.Where()` inside `GetCombinedInput()`.
- **Joystick UI uses touch events, not per-frame polling.** `VirtualJoystick` only updates `_current`/knob position inside `_Input` event handlers (`HandleTouch`/`HandleDrag`), which only fire on actual touch events — there's no `_Process`/`_PhysicsProcess` override on `VirtualJoystick` polling touch state every frame.
- **Frame-rate independence.** Every accumulation (`Velocity.MoveToward(..., rate * dt)`, `LerpAngle(..., speed * dt)`) is scaled by `delta`, so the same `MovementProfile` produces the same feel at 30fps and 144fps — this was true from Phase 1 onward, worth re-confirming it wasn't broken by later phases (it wasn't; nothing added since touches this math).
- **No third-party dependencies.** `Lost.csproj` references only `Godot.NET.Sdk` — checked already in Phase 4's packaging audit.

## 4. Android export test pass

This is the one item nothing in this repo can verify for you — the PRD calls it out explicitly (§14 Risks: "Mobile export testing requires an actual device or emulator pass — desktop testing alone won't validate touch feel") and it's a real gap: Godot's Android touch input, screen-density scaling, and actual finger-sized (not mouse-cursor-precise) touches all behave differently than desktop mouse emulation from Phase 3.

Checklist for when you have an Android device or emulator available:

- [ ] **Export template installed** for Android (Editor → Manage Export Templates) and an export preset configured (Project → Export → Android), including a debug keystore if you don't have one yet.
- [ ] Build the [Phase 6 demo scene](./phase-6-example-character.md) (or your own test scene) and export/run on-device via **Remote Debug** (fastest iteration loop — no APK rebuild per change) or a full APK install.
- [ ] Joystick appears automatically with no manual override needed — confirms `DisplayServer.IsTouchscreenAvailable()` correctly detects the device (Phase 3's auto-detection).
- [ ] Drag feels responsive with a real finger, not just precise mouse input — dead zone in particular can feel different with fingertip imprecision vs. a mouse pixel; re-tune `MovementProfile.DeadZone` on-device if it feels twitchy or numb.
- [ ] Multi-touch: while dragging the joystick, touch elsewhere on screen with a second finger — movement should be unaffected (Phase 3's touch-index locking).
- [ ] Releasing the joystick and immediately touching again works cleanly — no stuck input from the previous gesture (this is exactly the bug class `SetEnabled`'s index reset in Phase 3 was written to prevent, but confirming on-device catches anything a code read might have missed).
- [ ] Backgrounding the app mid-drag (switch away and back) doesn't leave the joystick stuck "active" — Godot delivers a touch-release-equivalent on focus loss in most cases, but this is worth an explicit check since it's the kind of edge case that only shows up on a real OS, not desktop emulation.

If any of these feel off, the fix is almost always a `MovementProfile` tuning pass (`DeadZone`, `Radius` via a project-specific joystick scene variant, `Acceleration`/`Friction`) rather than a code change — which is the whole point of Phase 1's design: feel tuning shouldn't require touching `TopDownMovementComponent.cs` at all.

## Verify before moving on

- [ ] `dotnet build` succeeds.
- [ ] Wiring `MovementStarted`/`MovementStopped`/`DirectionChanged` to `GD.Print(...)` in a test script produces exactly one start/stop print per press/release, and one direction-changed print per actual direction change — not a print every physics frame.
- [ ] Toggling `RotateToDirection` on in a running test scene visibly rotates the character to face movement direction, easing rather than snapping.
- [ ] The Android checklist above — even if only once, on whatever device/emulator you have access to.

Next: [Phase 6 — Example Character](./phase-6-example-character.md).

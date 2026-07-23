# Architecture — `topdown_movement_2d`

> Companion PRD: [`top-down-movement-module-prd.md`](./top-down-movement-module-prd.md)
> Implementation guides: [Phase 0](./phase-0-environment-setup.md) → [Phase 6](./phase-6-example-character.md)

## Folder structure

```
addons/topdown_movement_2d/
│
├── plugin.cfg                              addon descriptor (editor discovery only)
├── Plugin.cs                               empty EditorPlugin — no runtime role, #if TOOLS
│
├── scripts/
│   ├── MovementProfile.cs      [Resource]  tunable data: MaxSpeed, Acceleration,
│   │                                       Friction, DeadZone, RotateToDirection...
│   │
│   ├── TopDownMovementComponent.cs [Node]  orchestrator — owns Profile, owns the
│   │                                       input-source list, drives CharacterBody2D
│   │
│   ├── VirtualJoystick.cs   [Control]      touch input source + its own visuals
│   │      implements IMovementInputSource
│   │
│   └── input/
│       ├── IMovementInputSource.cs         the Strategy contract
│       ├── ActionInputSource.cs            keyboard + gamepad (via InputMap actions)
│       └── MovementInputMap.cs             defines/binds the module's InputMap actions
│
├── scenes/
│   ├── topdown_movement_component.tscn     drag-in component, Profile pre-assigned
│   └── virtual_joystick.tscn               Base + Knob placeholder visuals
│
├── resources/
│   └── default_movement_profile.tres       ready-made MovementProfile instance
│
└── examples/
    ├── Player.cs                           consumer: subscribes to signals only
    └── demo_scene.tscn                     wires everything together end-to-end
```

## Runtime object graph

```
                     ┌────────────────────────┐
                     │   CharacterBody2D       │  (host script, e.g. Player.cs)
                     │   "the character"       │
                     └───────────▲─────────────┘
                                 │ GetParentOrNull<CharacterBody2D>()
                                 │
                     ┌───────────┴─────────────┐
                     │ TopDownMovementComponent │◄──────────── [Signal] MovementStarted
                     │        (Node)            │◄──────────── [Signal] MovementStopped
                     └───────────┬─────────────┘◄──────────── [Signal] DirectionChanged
                                 │                                     │
                 ┌───────────────┼────────────────┐                   ▼
                 │               │                │           external listeners
                 ▼               ▼                ▼           (Player.cs, animation,
        MovementProfile   List<IMovementInputSource>   CharacterBody2D.Velocity   state machines...)
         (Resource,        checked in priority order      + MoveAndSlide()
          live-tunable)     "first active wins"
                                 │
                  ┌──────────────┴───────────────┐
                  ▼                               ▼
          VirtualJoystick                 ActionInputSource
          (Control, touch)                (keyboard + gamepad)
                  │                               │
          ┌───────┴───────┐                       ▼
          ▼               ▼                MovementInputMap
        Base             Knob              (InputMap actions:
      (visual only)   (visual only)         move_up/down/left/right)
```

## Component interaction — sequence flows

Three separate timelines matter: one-time setup, the per-frame physics loop, and touch
events (which arrive independently of the physics loop, whenever the OS delivers them).

### 1. Initialization — `_Ready()`, bottom-up

Godot calls `_Ready()` child-first, so `TopDownMovementComponent` (a child of `Player`)
finishes setup *before* `Player._Ready()` runs.

```
Engine builds scene tree, then calls _Ready() bottom-up
   │
   ▼
TopDownMovementComponent._Ready()
   │
   ├──► GetParentOrNull<CharacterBody2D>() ─────────────► CharacterBody2D (Player)
   │     stores as _body; PushError + abort if null
   │
   ├──► Profile ??= new MovementProfile()
   │
   ├──► MovementInputMap.EnsureDefaultActions() ────────► Godot InputMap
   │     registers move_up/down/left/right (key + joypad-axis
   │     bindings) only if not already present
   │
   ├──► new ActionInputSource(Profile) ──────────────────► ActionInputSource
   │     _inputSources.Add(...)                            (keeps a live reference to Profile,
   │                                                          not a copy)
   │
   ├──► GetNodeOrNull<VirtualJoystick>(VirtualJoystickPath) ─► VirtualJoystick
   │     if found:
   │        ├─ joystick.Profile = Profile ─────────────────► VirtualJoystick
   │        ├─ joystick.SetEnabled(showJoystick) ───────────► VirtualJoystick
   │        │    showJoystick decided from ForceShowJoystick /
   │        │    ForceHideJoystick / DisplayServer.IsTouchscreenAvailable()
   │        └─ AddInputSource(joystick) ── inserted at index 0
   │             (front of _inputSources ⇒ highest priority)
   │
   └──► if AutoEnable: Enable() ─► _enabled = true

Player._Ready()   (runs AFTER the line above, since Player is the parent)
   │
   ├──► GetNode<TopDownMovementComponent>("TopDownMovementComponent")
   ├──► _movement.Profile = Profile        (optional: overrides with Player's own Profile)
   ├──► GetNode<Node2D>("Body"), GetNode<Node2D>("FacingIndicator"), GetNodeOrNull<Label>("%StateLabel")
   └──► subscribe to signals:
          _movement.MovementStarted  += OnMovementStarted
          _movement.MovementStopped  += OnMovementStopped
          _movement.DirectionChanged += OnDirectionChanged
```

### 2. Every physics tick — `_PhysicsProcess(delta)`

```
Godot Engine ──► TopDownMovementComponent._PhysicsProcess(delta)
                            │
                            ▼
                   GetCombinedInput()
                            │
                ┌───────────┴────────────┐
                ▼ (checked first)         ▼ (fallback)
        VirtualJoystick.IsActive?   ActionInputSource.IsActive?
        (_activeTouchIndex != -1,   (Input.GetVector(...) != 0,
         set asynchronously by       reads move_up/down/left/right
         _Input() — see §3)          from Godot InputMap)
                │ yes                       │ yes
                ▼                           ▼
    VirtualJoystick.GetInputVector()  ActionInputSource.GetInputVector()
        reads Profile.DeadZone ──►        reads Profile.AllowDiagonalNormalization ──►
              MovementProfile                   MovementProfile
                │                           │
                └─────────────┬─────────────┘
                               ▼
                       Vector2 input   (Vector2.Zero if neither active)
                               │
        ┌──────────────────────┼──────────────────────┐
        ▼                      ▼                       ▼
  reads Profile.MaxSpeed   reads Profile.Acceleration/   reads Profile.RotateToDirection
  ──► MovementProfile      Friction ──► MovementProfile   /RotationSpeed ──► MovementProfile
        │                      │                       │
        └──────────────────────┼───────────────────────┘
                               ▼
              body.Velocity = Velocity.MoveToward(target, rate * dt)
              body.Rotation = LerpAngle(...)             (if enabled)
                               │
                               ▼
                       body.MoveAndSlide() ────────────► Godot physics engine
                               │
                               ▼
                    EmitMovementSignals(input)
                               │
              ┌────────────────┼─────────────────┐
              ▼                ▼                  ▼
     EmitSignal(          EmitSignal(        EmitSignal(
     MovementStarted)     MovementStopped)   DirectionChanged, dir)
              │                │                  │
              └────────────────┴──────────────────┘
                               ▼
                   any subscriber, e.g. Player:
                   OnMovementStarted/Stopped → StateLabel.Text = ...
                   OnDirectionChanged        → Body.Scale flip,
                                                FacingIndicator.Rotation = dir.Angle()
```

### 3. Touch input — independent of the physics tick

`VirtualJoystick` reacts to raw OS input events the instant they arrive; it does not wait
for `_PhysicsProcess`. By the time step 2 above runs, `_activeTouchIndex`/`_current` are
already up to date from whatever happened here since the last tick.

```
OS touch event ──► Godot Engine ──► VirtualJoystick._Input(event)
                                            │
                        ┌───────────────────┼────────────────────┐
                        ▼                   ▼                    ▼
              InputEventScreenTouch  InputEventScreenTouch  InputEventScreenDrag
                  (pressed)              (released)
                        │                   │                    │
                        ▼                   ▼                    ▼
                 HandleTouch()        HandleTouch()         HandleDrag()
                 ├─ IsInsideTouchRegion()?                  ├─ index matches
                 ├─ _activeTouchIndex = touch.Index         │  _activeTouchIndex?
                 ├─ _origin = touch position                ├─ _current = drag position
                 │  (or fixed origin, by Mode)               └─ UpdateKnobVisual()
                 ├─ PlaceBaseAt() ──► Base (Control)              │
                 └─ UpdateKnobVisual() ──► Base, Knob             ▼
                        │                   │              Base/Knob repositioned
                        ▼                   ▼
                Base/Knob shown      _activeTouchIndex = -1
                (SetTracking(true))  Base/Knob hidden
                                     (SetTracking(false), Dynamic mode)
```

## Design patterns in play

- **Strategy** — `IMovementInputSource` is the contract; `ActionInputSource` and `VirtualJoystick` are interchangeable implementations `TopDownMovementComponent` consumes without knowing which one is active.
- **Component (composition over inheritance)** — `TopDownMovementComponent` is a plain `Node` that reaches up to its parent `CharacterBody2D` rather than subclassing it, so it can attach to a body that already has its own script.
- **Observer** — `MovementStarted` / `MovementStopped` / `DirectionChanged` are Godot signals; consumers (`Player.cs`) subscribe instead of the component knowing anything about animation or state-machine code.
- **Priority chain** — `GetCombinedInput()` walks the registered sources in order and returns the first one where `IsActive` is true (joystick registered at the front, so it wins over keyboard/gamepad whenever a finger is actually on it).

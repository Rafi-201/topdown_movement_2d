#if TOOLS
using Godot;

namespace TopDownMovement2D;

// Exists only so plugin.cfg has a valid script reference and the addon
// follows normal Godot addon-folder convention. TopDownMovementComponent,
// MovementProfile, and VirtualJoystick are all [GlobalClass] and register
// themselves automatically without this plugin being enabled in
// Project Settings -> Plugins (see Phase 0 for why).
[Tool]
public partial class Plugin : EditorPlugin
{
    public override void _EnterTree()
    {
    }

    public override void _ExitTree()
    {
    }
}
#endif

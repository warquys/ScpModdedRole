#if CLIENT
using System;
using Il2Cpp;
using Il2CppPlayerRoles;
#else
using PlayerRoles;
#endif
using ScpModdedRole;

namespace Ghosts;

/// <summary>
/// A human the SCPs count as theirs, and that tesla gates ignore. Compiled into the plugin and into the client mod.
/// </summary>
[ModdedRole("example:ghost")]
[VanillaBaseModdedRole(RoleTypeId.ClassD)]
#if CLIENT
// The interop turns the game's interfaces into classes: they are listed here instead.
[GameInterfaces(typeof(ICustomNameRole), typeof(ITeslaControllerRole))]
public class Ghost : HumanRole, IModdedRole
#else
public class Ghost : HumanRole, ICustomNameRole, ITeslaControllerRole, IModdedRole
#endif
{
#if CLIENT
    public Ghost(IntPtr pointer) : base(pointer) => ModdedRoles.RunGameConstructor(this);
#endif

    public string CustomRoleName => "Ghost";
    public override float MaxHealth => 250;
    public override Team Team => Team.SCPs;
    public bool CanActivateShock => false;
    public bool IsInIdleRange(TeslaGate gate) => false;
}

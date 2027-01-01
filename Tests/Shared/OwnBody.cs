#if CLIENT
using System;
using Il2CppPlayerRoles;
#else
using PlayerRoles;
#endif

namespace ScpModdedRole.Tests;

/// <summary>
/// One class for several roles.
/// </summary>
[ModdedRole(Id, Resource)]
#if CLIENT
[GameInterfaces(typeof(ICustomNameRole))]
public class OwnBody : HumanRole, IModdedRole
#else
public class OwnBody : HumanRole, ICustomNameRole, IModdedRole
#endif
{
    public const string Id = IdPrefix + "own";
    public const string VanillaId = IdPrefix + "vanilla";

    // The client does not declare these two.
    public const string UnknownId = IdPrefix + "unknown";
    public const string UnknownVanillaId = IdPrefix + "unknown-vanilla";
    public const string Resource = "tests/own-body";

    private const string IdPrefix = "tests:";

#if CLIENT
    public OwnBody(IntPtr pointer) : base(pointer) => ModdedRoles.RunGameConstructor(this);
#endif

    public string CustomRoleName => $"Own Body {this.GetRoleModdedId()?.Substring(IdPrefix.Length)}";
    public override float MaxHealth => 77;
}

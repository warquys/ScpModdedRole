using PlayerRoles;
using UnityEngine;

namespace ScpModdedRole;

/// <summary>
/// A role made of data only, with no class: for roles read from a file or created by a command.
/// </summary>
public sealed class RoleDefinition
{
    /// <inheritdoc cref="ModdedRoleAttribute.RoleModdedId"/>
    public required string Id { get; init; }
    public string Name { get; init; } = "";

    /// <summary>
    /// Vanilla human role whose resources are borrowed.
    /// </summary>
    public RoleTypeId Body { get; init; } = RoleTypeId.Tutorial;

    /// <summary>
    /// The body's when <see langword="null"/>.
    /// </summary>
    public Team? Team { get; init; }

    /// <summary>
    /// The body's when <see langword="null"/>.
    /// </summary>
    public Color? Color { get; init; }
    public float MaxHealth { get; init; } = 100f;
}

/// <summary>
/// The class behind every <see cref="RoleDefinition"/>.
/// </summary>
internal sealed class DefinedRole : HumanRole, ICustomNameRole, IModdedRole
{
    // Null while Unity creates the component.
    internal RoleDefinition Definition { get; set; }

    public string CustomRoleName => Definition?.Name ?? "";
    public override Team Team => Definition?.Team ?? base.Team;
    public override Color RoleColor => Definition?.Color ?? base.RoleColor;
    public override float MaxHealth => Definition?.MaxHealth ?? base.MaxHealth;
}

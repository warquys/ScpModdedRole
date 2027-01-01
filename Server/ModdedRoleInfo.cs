using System;
using System.Collections.Generic;
using System.Linq;
using LabApi.Features.Wrappers;
using PlayerRoles;
using ScpModdedRole.Protocol;
using UnityEngine;

namespace ScpModdedRole;

/// <summary>
/// A registered role.
/// </summary>
public sealed class ModdedRoleInfo
{
    internal ModdedRoleInfo(PlayerRoleBase template, RoleSheet sheet)
    {
        Template = template;
        Sheet = sheet;

        Color32 color = template.RoleColor;
        sheet.Team = (byte)template.Team;
        sheet.Red = color.r;
        sheet.Green = color.g;
        sheet.Blue = color.b;
        sheet.Name = GetName();
        sheet.ClassVersion = Definition == null ? Type.Assembly.GetName().Version.ToString() : "";
        FallbackId = Resources.FindFallback(template.Team, (RoleTypeId)sheet.Body);
    }

    /// <inheritdoc cref="ModdedRoleAttribute.RoleModdedId"/>
    public string Id => Sheet.Id;

    /// <summary>
    /// Stands for <see cref="Id"/> on the network. New at each registration: never store it.
    /// </summary>
    public int NetworkId => Sheet.NetworkId;

    /// <summary>
    /// The role's class.
    /// </summary>
    public Type Type => Template.GetType();

    /// <summary>
    /// For a role without a class, else <see langword="null"/>.
    /// </summary>
    public RoleDefinition Definition => (Template as DefinedRole)?.Definition;

    /// <summary>
    /// The prefab its instances are copied from.
    /// </summary>
    public PlayerRoleBase Template { get; }
    public string Name => Sheet.Name;
    public Team Team => (Team)Sheet.Team;

    /// <summary>
    /// What a client that cannot show the role sees.
    /// </summary>
    public RoleTypeId FallbackId { get; }

    /// <summary>
    /// The RoleTypeId lent to the role at the moment, or <see langword="null"/>. It changes over time: never store it.
    /// </summary>
    public RoleTypeId? LentId { get; internal set; }

    /// <summary>
    /// The players who have the role.
    /// </summary>
    public IEnumerable<Player> Players => ReferenceHub.AllHubs.Where(IsHeldBy).Select(Player.Get);

    internal RoleSheet Sheet { get; }
    internal long LastUsed { get; set; }

    public override string ToString() => $"{Name} ({Id})";

    internal bool IsHeldBy(ReferenceHub hub) => ModdedRoles.TryGet(hub, out ModdedRoleInfo info) && info == this;

    private string GetName()
    {
        if (Template is ICustomNameRole namedRole) return namedRole.CustomRoleName ?? "";
        return Type.Name;
    }
}

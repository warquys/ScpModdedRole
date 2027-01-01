using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using LabApi.Features.Wrappers;
using PlayerRoles;
using ScpModdedRole.Protocol;
using UnityEngine;

namespace ScpModdedRole;

/// <summary>
/// Adds and removes roles while the server runs. A role is a class deriving from a role class of the game and marked
/// <see cref="IModdedRole"/>, with a <see cref="ModdedRoleAttribute"/>; or a <see cref="RoleDefinition"/>.
/// </summary>
public static class ModdedRoles
{
    #region Properties & Variables

    private static readonly Dictionary<string, ModdedRoleInfo> RoleById = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<int, ModdedRoleInfo> RoleByNetworkId = [];

    // Weak: the game destroys its instances without telling.
    private static readonly ConditionalWeakTable<PlayerRoleBase, StrongBox<string>> IdByInstance = new();

    private static int _lastNetworkId;

    /// <summary>
    /// Every registered role.
    /// </summary>
    public static IReadOnlyCollection<ModdedRoleInfo> All => RoleById.Values;

    #endregion

    #region Methods

    /// <summary>
    /// Gives a prefab the name used by <see cref="ModdedRoleAttribute"/>. The client mod registers its own under the same
    /// name.
    /// </summary>
    public static void RegisterResource(string name, GameObject prefab) => RolePrefabs.Register(name, prefab);

    /// <summary>
    /// Registers a role class described by its attributes: <see cref="ModdedRoleAttribute"/> is required.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The id is taken, or the class is not usable: the message says why.
    /// </exception>
    public static ModdedRoleInfo Register<T>() where T : PlayerRoleBase, IModdedRole
        => Register(typeof(T), null, null);

    /// <summary>
    /// Registers a role class under another id, as many times as needed. <paramref name="role"/> replaces the attribute of
    /// the class; without a resource, the class's <see cref="VanillaBaseModdedRoleAttribute"/> is used. The class knows
    /// which role it is with <see cref="GetRoleModdedId"/>. The client mod makes the same call.
    /// </summary>
    /// <inheritdoc cref="Register{T}()"/>
    public static ModdedRoleInfo Register<T>(ModdedRoleAttribute role) where T : PlayerRoleBase, IModdedRole
    {
        ArgumentNullException.ThrowIfNull(role);
        return Register(typeof(T), role, null);
    }

    /// <summary>
    /// Registers a role class under another id, with another vanilla role lending its resources. Both attributes of the
    /// class are ignored. The client mod makes the same call.
    /// </summary>
    /// <inheritdoc cref="Register{T}()"/>
    public static ModdedRoleInfo Register<T>(ModdedRoleAttribute role, VanillaBaseModdedRoleAttribute vanillaBase)
        where T : PlayerRoleBase, IModdedRole
    {
        ArgumentNullException.ThrowIfNull(role);
        ArgumentNullException.ThrowIfNull(vanillaBase);
        return Register(typeof(T), role, vanillaBase);
    }

    /// <summary>
    /// Registers a role made of data only.
    /// </summary>
    /// <exception cref="ArgumentException">The id is taken, or the body is not a human role.</exception>
    public static ModdedRoleInfo Register(RoleDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        RoleAttributes.CheckId(definition.Id, definition.Name);
        if (!definition.Body.TryGetRoleTemplate(out HumanRole _))
        {
            throw new ArgumentException(
                $"{definition.Name}: a role without a class needs a human body, not {definition.Body}.");
        }
        return Add(typeof(DefinedRole), new RoleSheet { Id = definition.Id, Body = (sbyte)definition.Body }, definition);
    }

    /// <summary>
    /// Registers every role class of an assembly that has a <see cref="ModdedRoleAttribute"/>.
    /// </summary>
    public static IReadOnlyList<ModdedRoleInfo> RegisterAll(Assembly assembly)
        => assembly.GetTypes().Where(IsDescribedRole).Select(type => Register(type, null, null)).ToList();

    /// <summary>
    /// Removes a role: its players become the role's fallback, where they stand, with what they carry.
    /// </summary>
    /// <returns><see langword="false"/> if the id is not registered.</returns>
    public static bool Unregister(string id)
    {
        if (!TryGet(id, out ModdedRoleInfo info)) return false;

        foreach (ReferenceHub hub in ReferenceHub.AllHubs.Where(info.IsHeldBy).ToList())
            hub.roleManager.ServerSetRole(info.FallbackId, RoleChangeReason.RemoteAdmin, RoleSpawnFlags.None);
        LentIds.Release(info);
        // The template stays, unused: the game cannot remove a pool.
        RoleById.Remove(id);
        RoleByNetworkId.Remove(info.NetworkId);
        Sync.AnnounceRemoved(info);
        return true;
    }

    /// <summary>
    /// Removes every role of an assembly (when its plugin is disabled).
    /// </summary>
    public static void UnregisterAll(Assembly assembly)
    {
        foreach (ModdedRoleInfo info in RoleById.Values.Where(info => info.Type.Assembly == assembly).ToList())
            Unregister(info.Id);
    }

    /// <summary>
    /// The modded role an id names, in any form; <see langword="false"/> for a role of the game.
    /// </summary>
    public static bool TryGet(RoleId id, out ModdedRoleInfo info)
    {
        info = null;
        return id switch
        {
            string name => RoleById.TryGetValue(name, out info),
            int networkId => RoleByNetworkId.TryGetValue(networkId, out info),
            RoleTypeId lentId => LentIds.TryGet(lentId, out info),
            null => false,
        };
    }

    /// <summary>
    /// The modded role of a player.
    /// </summary>
    public static bool TryGet(ReferenceHub hub, out ModdedRoleInfo info)
    {
        info = null;
        return hub != null && TryGet(hub.roleManager.CurrentRole.GetRoleModdedId(), out info);
    }

    /// <summary>
    /// Tells a class registered under several ids which role it is; <see langword="null"/> for a role of the game.
    /// </summary>
    public static string GetRoleModdedId(this PlayerRoleBase role)
        => role != null && IdByInstance.TryGetValue(role, out StrongBox<string> id) ? id.Value : null;

    /// <summary>
    /// Can this player's client show the role? A modded role it has not confirmed is replaced by its fallback role.
    /// </summary>
    public static bool CanShow(Player player, RoleId id)
        => TryGet(id, out ModdedRoleInfo info) ? Sync.HasConfirmed(player.ReferenceHub, info) : id.TryResolve(out _);

    /// <summary>
    /// For a role deriving directly from an abstract role class.
    /// </summary>
    /// <example>
    /// <code>public override RoleTypeId RoleTypeId => ModdedRoles.LentIdOf(this);</code>
    /// </example>
    public static RoleTypeId LentIdOf(PlayerRoleBase role)
        => TryGet(role.GetRoleModdedId(), out ModdedRoleInfo info) ? info.LentId.GetValueOrDefault(RoleTypeId.None) : RoleTypeId.None;

    /// <summary>
    /// Gives a player the role a class describes with its <see cref="ModdedRoleAttribute"/>.
    /// </summary>
    /// <inheritdoc cref="Give(Player, RoleId, RoleChangeReason, RoleSpawnFlags)"/>
    public static bool Give<T>(
        Player player,
        RoleChangeReason reason = RoleChangeReason.RemoteAdmin,
        RoleSpawnFlags flags = RoleSpawnFlags.All)
        where T : PlayerRoleBase, IModdedRole
    {
        ModdedRoleAttribute role = typeof(T).GetCustomAttribute<ModdedRoleAttribute>();
        if (role == null) throw new ArgumentException($"{typeof(T).Name} has no [ModdedRole(id)]: give the id.");
        return Give(player, role.RoleModdedId, reason, flags);
    }

    /// <summary>
    /// Gives a player a role, of the game or modded.
    /// </summary>
    /// <returns>
    /// <see langword="false"/> if the id names no role or if a plugin refused the change.
    /// </returns>
    /// <exception cref="InvalidOperationException">Too many different modded roles are alive.</exception>
    public static bool Give(
        Player player,
        RoleId id,
        RoleChangeReason reason = RoleChangeReason.RemoteAdmin,
        RoleSpawnFlags flags = RoleSpawnFlags.All)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (!id.TryResolve(out RoleId stableId)) return false;

        RoleTypeId role;
        if (TryGet(stableId, out ModdedRoleInfo info)) role = LentIds.Lend(info);
        else stableId.TryGetValue(out role);
        player.ReferenceHub.roleManager.ServerSetRole(role, reason, flags);
        return player.ReferenceHub.IsRole(stableId);
    }

    internal static bool TryFind(RoleId id, out string moddedId, out PlayerRoleBase template)
    {
        bool isFound = TryGet(id, out ModdedRoleInfo info);
        moddedId = isFound ? info.Id : null;
        template = isFound ? info.Template : null;
        return isFound;
    }

    internal static void SetId(PlayerRoleBase role, string id) => IdByInstance.GetOrCreateValue(role).Value = id;

    private static ModdedRoleInfo Register(Type type, ModdedRoleAttribute role, VanillaBaseModdedRoleAttribute vanillaBase)
    {
        RoleAttributes.Resolve(type, ref role, ref vanillaBase);
        var sheet = new RoleSheet { Id = role.RoleModdedId, Body = (sbyte)RoleTypeId.None };
        if (vanillaBase == null) sheet.Resource = role.Resource;
        else sheet.Body = (sbyte)vanillaBase.Body;
        return Add(type, sheet, null);
    }

    private static ModdedRoleInfo Add(Type type, RoleSheet sheet, RoleDefinition definition)
    {
        ModdedRolesPlugin.EnsureInitialized();
        if (TryGet(sheet.Id, out ModdedRoleInfo owner))
        {
            throw new ArgumentException(
                $"Role id {sheet.Id} is already used by {owner.Name} ({owner.Type.Assembly.GetName().Name}).");
        }

        PlayerRoleBase template = Resources.Build(type, sheet);
        if (template is DefinedRole definedRole) definedRole.Definition = definition;
        SetId(template, sheet.Id);
        Resources.AddPools(template);

        _lastNetworkId++;
        sheet.NetworkId = _lastNetworkId;
        var info = new ModdedRoleInfo(template, sheet);
        RoleById[info.Id] = info;
        RoleByNetworkId[info.NetworkId] = info;
        Sync.AnnounceAdded(info);
        return info;
    }

    private static bool IsDescribedRole(Type type)
        => typeof(PlayerRoleBase).IsAssignableFrom(type)
            && typeof(IModdedRole).IsAssignableFrom(type)
            && type.IsDefined(typeof(ModdedRoleAttribute), false);

    #endregion
}

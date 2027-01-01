using System;
using System.Collections.Generic;
using Il2CppPlayerRoles;

namespace ScpModdedRole;

/// <summary>
/// The modded roles this client can show.
/// </summary>
internal static class BuiltRoles
{
    private static readonly Dictionary<string, BuiltRole> RoleById = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<int, BuiltRole> RoleByNetworkId = [];

    /// <summary>
    /// The modded role an id names, in any form; <see langword="false"/> for a role of the game.
    /// </summary>
    public static bool TryGet(RoleId id, out BuiltRole role)
    {
        role = null;
        return id switch
        {
            string name => RoleById.TryGetValue(name, out role),
            int networkId => RoleByNetworkId.TryGetValue(networkId, out role),
            RoleTypeId lentId => LentIds.TryGet(lentId, out role),
            null => false,
        };
    }

    public static void Add(BuiltRole role)
    {
        RoleById[role.Sheet.Id] = role;
        RoleByNetworkId[role.Sheet.NetworkId] = role;
        LentIds.Show(role);
    }

    public static void Remove(int networkId)
    {
        LentIds.Hide(networkId);
        if (!RoleByNetworkId.TryGetValue(networkId, out BuiltRole role)) return;

        RoleByNetworkId.Remove(networkId);
        // The same string may already name a newer registration.
        if (RoleById.TryGetValue(role.Sheet.Id, out BuiltRole current) && current == role) RoleById.Remove(role.Sheet.Id);
    }

    public static void Clear()
    {
        LentIds.Clear();
        RoleById.Clear();
        RoleByNetworkId.Clear();
    }
}

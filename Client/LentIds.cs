using System.Collections.Generic;
using System.Linq;
using Il2CppPlayerRoles;
using MelonLoader;

namespace ScpModdedRole;

/// <summary>
/// The RoleTypeIds the server currently lends, and the roles they stand for in the game's role list.
/// </summary>
internal static class LentIds
{
    private static readonly Dictionary<sbyte, int> NetworkIdByLentId = [];

    public static bool TryGet(RoleTypeId lentId, out BuiltRole role)
    {
        role = null;
        return NetworkIdByLentId.TryGetValue((sbyte)lentId, out int networkId) && BuiltRoles.TryGet(networkId, out role);
    }

    /// <summary>
    /// Puts a role that has just been built under the ids already lent to it.
    /// </summary>
    public static void Show(BuiltRole role)
    {
        foreach (sbyte lentId in LentTo(role.Sheet.NetworkId))
            Bind(lentId, role.Sheet.NetworkId);
    }

    public static void Hide(int networkId)
    {
        foreach (sbyte lentId in LentTo(networkId))
            PlayerRoleLoader.AllRoles.Remove((RoleTypeId)lentId);
    }

    /// <summary>
    /// A <paramref name="networkId"/> of 0 frees the lent id.
    /// </summary>
    public static void Bind(sbyte lentId, int networkId)
    {
        var roleTypeId = (RoleTypeId)lentId;
        if (!NetworkIdByLentId.ContainsKey(lentId) && PlayerRoleLoader.AllRoles.ContainsKey(roleTypeId))
        {
            MelonLogger.Error($"ScpModdedRole: the id {lentId} lent by the server is already a role of this game.");
            return;
        }

        if (networkId == 0) NetworkIdByLentId.Remove(lentId);
        else NetworkIdByLentId[lentId] = networkId;

        if (!TryGet(roleTypeId, out BuiltRole role))
        {
            PlayerRoleLoader.AllRoles.Remove(roleTypeId);
            RoleTranslations.TranslatedNames.Remove(roleTypeId);
            return;
        }

        RoleBuilder.SetRoleId(role.Template, roleTypeId);
        PlayerRoleLoader.AllRoles[roleTypeId] = role.Template;
        RoleTranslations.TranslatedNames[roleTypeId] = role.Sheet.Name;
    }

    public static void Clear()
    {
        foreach (sbyte lentId in NetworkIdByLentId.Keys.ToArray())
            Bind(lentId, 0);
    }

    private static sbyte[] LentTo(int networkId)
        => NetworkIdByLentId.Where(pair => pair.Value == networkId).Select(pair => pair.Key).ToArray();
}

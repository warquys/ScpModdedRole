using System;
using HarmonyLib;
using Il2CppMirror;
using Il2CppPlayerRoles;
using MelonLoader;
using ScpModdedRole.Protocol;

namespace ScpModdedRole.Patches;

/// <summary>
/// Reads "carrier, network id, lent id" and lets the game create the role that id stands for.
/// </summary>
[HarmonyPatch]
internal static class RoleMessagePatches
{
    [HarmonyPatch(typeof(PlayerRoleManager), nameof(PlayerRoleManager.InitializeNewRole))]
    [HarmonyPrefix]
    private static void ReadModdedId(ref RoleTypeId targetId, NetworkReader data)
    {
        if ((sbyte)targetId != ModdedProtocol.Carrier || data == null) return;

        int networkId = NetworkReaderExtensions.ReadInt(data);
        sbyte lentId = NetworkReaderExtensions.ReadSByte(data);
        try
        {
            if (!LentIds.TryGet((RoleTypeId)lentId, out BuiltRole role) || role.Sheet.NetworkId != networkId)
                LentIds.Bind(lentId, networkId);
        }
        catch (Exception exception)
        {
            MelonLogger.Error($"ScpModdedRole: role {networkId} as {lentId}: {exception}");
        }
        targetId = LentIds.TryGet((RoleTypeId)lentId, out _) ? (RoleTypeId)lentId : RoleTypeId.Tutorial;
    }

    /// <summary>
    /// A pooled instance may date from another lent id, or from before the sheet.
    /// </summary>
    [HarmonyPatch(typeof(PlayerRoleManager), nameof(PlayerRoleManager.GetRoleBase))]
    [HarmonyPostfix]
    private static void PrepareInstance(RoleTypeId targetId, PlayerRoleBase __result)
    {
        if (!LentIds.TryGet(targetId, out BuiltRole role)) return;

        RoleBuilder.SetRoleId(__result, targetId);
        if (role.Type == null) RoleBuilder.ApplySheet(__result, role.Sheet);
    }
}

using HarmonyLib;
using PlayerRoles;

namespace ScpModdedRole.Patches;

/// <summary>
/// A pooled instance may date from another lent id.
/// </summary>
[HarmonyPatch]
internal static class RoleInstancePatches
{
    [HarmonyPatch(typeof(PlayerRoleManager), "GetRoleBase")]
    [HarmonyPostfix]
    private static void PrepareInstance(RoleTypeId targetId, PlayerRoleBase __result)
    {
        if (!LentIds.TryGet(targetId, out ModdedRoleInfo info)) return;

        Resources.SetRoleId(__result, targetId);
        ModdedRoles.SetId(__result, info.Id);
        if (__result is DefinedRole definedRole) definedRole.Definition = info.Definition;
        LentIds.Touch(info);
    }
}

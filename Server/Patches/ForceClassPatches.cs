using System;
using System.Linq;
using CommandSystem.Commands.RemoteAdmin;
using HarmonyLib;
using PlayerRoles;

namespace ScpModdedRole.Patches;

/// <summary>
/// Lets <c>forceclass</c> take the string of any role, or the name of a modded role without spaces.
/// </summary>
[HarmonyPatch]
internal static class ForceClassPatches
{
    [HarmonyPatch(typeof(ForceRoleCommand), "TryParseRole")]
    [HarmonyPrefix]
    private static bool FindRole(string s, ref PlayerRoleBase prb, ref bool __result)
    {
        RoleId id = s;
        if (!ModdedRoles.TryGet(id, out ModdedRoleInfo info))
            info = ModdedRoles.All.FirstOrDefault(role => IsNamed(role, s));
        if (info != null)
        {
            LentIds.Lend(info);
            id = info.Id;
        }
        if (!id.TryGetTemplate(out PlayerRoleBase template)) return true;

        prb = template;
        __result = true;
        return false;
    }

    private static bool IsNamed(ModdedRoleInfo info, string name)
        => string.Equals(info.Name.Replace(" ", ""), name, StringComparison.OrdinalIgnoreCase);
}

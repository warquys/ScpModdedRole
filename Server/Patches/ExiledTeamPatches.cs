using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using LabApi.Features.Console;
using PlayerRoles;

namespace ScpModdedRole.Patches;

/// <summary>
/// Exiled has its own table of teams, where an unknown id is dead: it then refuses the corpses of modded roles. The game's
/// answer is used for lent ids. Not needed if Exiled asks the game one day.
/// </summary>
internal static class ExiledTeamPatches
{
    // Exiled is optional: its types are only named in text.
    public static void ApplyIfInstalled(Harmony harmony)
    {
        Assembly exiled = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(assembly => assembly.GetName().Name == "Exiled.API");
        if (exiled == null) return;

        Type extensions = exiled.GetType("Exiled.API.Extensions.RoleExtensions");
        if (extensions == null) return;

        MethodInfo getTeam = AccessTools.Method(extensions, "GetTeam", [typeof(RoleTypeId)]);
        if (getTeam == null || getTeam.ReturnType != typeof(Team)) return;

        harmony.Patch(getTeam, postfix: new HarmonyMethod(typeof(ExiledTeamPatches), nameof(AnswerForLentIds)));
        if (ModdedRolesPlugin.Verbose) Logger.Info("ScpModdedRole: Exiled found, its table of teams now knows modded roles.");
    }

    private static void AnswerForLentIds(RoleTypeId roleType, ref Team __result)
    {
        if (LentIds.TryGet(roleType, out ModdedRoleInfo info)) __result = info.Team;
    }
}

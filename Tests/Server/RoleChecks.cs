using System;
using System.Collections;
using System.Runtime.CompilerServices;
using LabApi.Features.Wrappers;
using PlayerRoles;
using SlTest;
using UnityEngine;

namespace ScpModdedRole.Tests;

/// <summary>
/// What the tests share: finding roles, and the questions to the real client that <c>Tests/Client</c> answers.
/// </summary>
internal static class RoleChecks
{
    public const string GhostId = "example:ghost";
    public const string GuardId = "tests:guard";

    /// <summary>
    /// Told to the client when it has no class for the role.
    /// </summary>
    public const string NoClass = "-";

    public static ModdedRoleInfo Ghost => FindRole(GhostId);

    public static ModdedRoleInfo FindRole(string id) => ModdedRoles.TryGet(id, out ModdedRoleInfo info) ? info : null;

    public static bool HasRole(Player player, string id)
        => player.ReferenceHub.TryGetModdedRoleId(out string currentId) && currentId == id;

    /// <summary>
    /// The client sees this modded role, whatever the form of the id.
    /// </summary>
    public static IEnumerator AskModded(
        Player player,
        ModdedRoleInfo info,
        string type,
        string name,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
    {
        StandNearClient(player);
        object[] expected
            = [
                player.ReferenceHub.netId,
                info.Id,
                (int)info.LentId.Value,
                (int)info.Team,
                type,
                info.Name,
                info.NetworkId,
            ];
        return Game.Test.Ask("modded", string.Join("|", expected), name, file: file, line: line);
    }

    /// <summary>
    /// The client sees this role of the game, and no modded one.
    /// </summary>
    public static IEnumerator AskVanilla(
        Player player,
        RoleTypeId role,
        string name,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
    {
        StandNearClient(player);
        return Game.Test.Ask("vanilla", $"{player.ReferenceHub.netId}:{(int)role}", name, file: file, line: line);
    }

    public static bool Throws<TException>(Action action) where TException : Exception
    {
        try
        {
            action();
            return false;
        }
        catch (TException)
        {
            return true;
        }
    }

    /// <summary>
    /// The server tells a living player that those out of sight are spectators.
    /// </summary>
    private static void StandNearClient(Player player)
    {
        if (!TestContext.RealClient(out Player client) || client == player || !client.IsAlive) return;

        player.Position = client.Position + Vector3.up * 0.2f;
    }
}

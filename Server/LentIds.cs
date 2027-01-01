using System;
using System.Collections.Generic;
using System.Linq;
using LabApi.Features.Console;
using PlayerRoles;

namespace ScpModdedRole;

/// <summary>
/// RoleTypeId fits in one byte, so a modded role only borrows one, the first time a player gets the role. It keeps it for
/// as long as ids are plentiful; when none is free, the id of the role unused for the longest time is taken back. Only a
/// role with a living player cannot lose its id, so the limit is on the different modded roles alive at the same time, not
/// on the registered ones.
/// </summary>
internal static class LentIds
{
    private static readonly RoleTypeId[] Pool = CreatePool();
    private static readonly Dictionary<RoleTypeId, ModdedRoleInfo> RoleByLentId = [];

    private static long _clock;

    /// <summary>
    /// Lowered by the tests, or with the environment variable SCPMODDEDROLE_MAX_IDS.
    /// </summary>
    public static int Max { get; set; } = ReadMax();

    public static int Capacity => Math.Min(Max, Pool.Length);
    public static IReadOnlyDictionary<RoleTypeId, ModdedRoleInfo> All => RoleByLentId;

    public static bool TryGet(RoleTypeId lentId, out ModdedRoleInfo info) => RoleByLentId.TryGetValue(lentId, out info);

    public static RoleTypeId Lend(ModdedRoleInfo info)
    {
        Touch(info);
        if (info.LentId.HasValue) return info.LentId.Value;

        if (!TryFindFree(out RoleTypeId lentId)) lentId = TakeBack();
        RoleByLentId[lentId] = info;
        info.LentId = lentId;
        Resources.SetRoleId(info.Template, lentId);
        PlayerRoleLoader.AllRoles[lentId] = info.Template;
        Sync.AnnounceLent(lentId, info);
        return lentId;
    }

    /// <summary>
    /// Marks the role as the last to lose its id.
    /// </summary>
    public static void Touch(ModdedRoleInfo info)
    {
        _clock++;
        info.LastUsed = _clock;
    }

    /// <summary>
    /// Takes the role's id away: whatever still remembers it now remembers the fallback role.
    /// </summary>
    public static void Release(ModdedRoleInfo info)
    {
        if (!info.LentId.HasValue) return;

        RoleTypeId lentId = info.LentId.Value;
        Traces.Rewrite(lentId, info.FallbackId);
        RoleByLentId.Remove(lentId);
        PlayerRoleLoader.AllRoles.Remove(lentId);
        info.LentId = null;
        Sync.AnnounceLent(lentId, null);
    }

    private static bool TryFindFree(out RoleTypeId lentId)
    {
        foreach (RoleTypeId candidate in Pool.Take(Capacity))
        {
            if (RoleByLentId.ContainsKey(candidate) || PlayerRoleLoader.AllRoles.ContainsKey(candidate)) continue;

            lentId = candidate;
            return true;
        }
        lentId = RoleTypeId.None;
        return false;
    }

    private static RoleTypeId TakeBack()
    {
        ModdedRoleInfo oldest = RoleByLentId.Values
            .OrderBy(info => info.LastUsed)
            .FirstOrDefault(info => !ReferenceHub.AllHubs.Any(info.IsHeldBy));
        if (oldest == null)
        {
            throw new InvalidOperationException(
                $"ScpModdedRole: {Capacity} different modded roles are alive, no RoleTypeId is left.");
        }

        RoleTypeId lentId = oldest.LentId.Value;
        if (ModdedRolesPlugin.Verbose) Logger.Info($"ScpModdedRole: id {(int)lentId} taken back from {oldest}.");
        Release(oldest);
        return lentId;
    }

    /// <summary>
    /// 30 to 59 are left out: the game may add roles, and other mods may use some. So are -1 (None),
    /// -128 ("no role" to the game) and 127 (<see cref="Protocol.ModdedProtocol.Carrier"/>).
    /// </summary>
    private static RoleTypeId[] CreatePool()
    {
        IEnumerable<int> positiveIds = Enumerable.Range(60, 67);
        IEnumerable<int> negativeIds = Enumerable.Range(2, 126).Select(id => -id);
        return positiveIds.Concat(negativeIds).Select(id => (RoleTypeId)id).ToArray();
    }

    private static int ReadMax()
    {
        string value = Environment.GetEnvironmentVariable("SCPMODDEDROLE_MAX_IDS");
        return int.TryParse(value, out int max) && max > 0 ? max : int.MaxValue;
    }
}

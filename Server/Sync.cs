using System;
using System.Collections.Generic;
using System.Linq;
using Anomaly.Server.Api.Networking;
using Anomaly.Shared.Networking;
using HarmonyLib;
using LabApi.Features.Console;
using LabApi.Features.Wrappers;
using Mirror;
using PlayerRoles;
using PlayerRoles.FirstPersonControl.NetworkMessages;
using PlayerRoles.Ragdolls;
using ScpModdedRole.Protocol;

namespace ScpModdedRole;

/// <summary>
/// The client says hello and receives every sheet and lent id; it builds the roles and confirms them; then the server shows
/// them to it. A role added later goes the same way. A client that reconnects starts again.
/// </summary>
internal static class Sync
{
    #region Properties & Variables

    private const int ReservedMessageBytes = 256;

    private static readonly Dictionary<ReferenceHub, HashSet<int>> ConfirmedNetworkIds = [];

    // Internal to Mirror.
    private static readonly Action<NetworkIdentity, NetworkConnection> HideForConnection = GetServerMethod("HideForConnection");
    private static readonly Action<NetworkIdentity, NetworkConnection> ShowForConnection = GetServerMethod("ShowForConnection");

    #endregion

    #region Methods

    public static bool HasConfirmed(ReferenceHub client, ModdedRoleInfo info)
        => client != null
            && ConfirmedNetworkIds.TryGetValue(client, out HashSet<int> networkIds)
            && networkIds.Contains(info.NetworkId);

    public static void ReceiveHello(Player player, ModdedHello hello)
    {
        if (hello.ProtocolVersion != ModdedProtocol.Version)
        {
            Logger.Warn($"ScpModdedRole: {player.Nickname} runs protocol {hello.ProtocolVersion}, "
                + $"the server {ModdedProtocol.Version}: fallback roles for this player.");
            return;
        }

        ConfirmedNetworkIds[player.ReferenceHub] = [];
        List<ModdedSheets> messages = Pack(ModdedRoles.All.Select(info => info.Sheet));
        messages[0].Reset = true;
        foreach (ModdedSheets message in messages)
            Send(player, message);
        Send(player, new ModdedLent
        {
            Lent = LentIds.All.Keys.Select(lentId => (sbyte)lentId).ToArray(),
            Ids = LentIds.All.Values.Select(info => info.NetworkId).ToArray(),
        });
    }

    public static void ReceiveReady(Player player, ModdedReady message)
    {
        ReferenceHub client = player.ReferenceHub;
        if (!ConfirmedNetworkIds.TryGetValue(client, out HashSet<int> networkIds)) return;

        // A role without a lent id has no player and no corpse to show.
        var newRoles = new HashSet<ModdedRoleInfo>();
        foreach (int networkId in message.Ids)
        {
            if (!ModdedRoles.TryGet(networkId, out ModdedRoleInfo info) || !networkIds.Add(networkId)) continue;
            if (info.LentId.HasValue) newRoles.Add(info);
        }
        if (newRoles.Count == 0) return;

        if (ModdedRolesPlugin.Verbose)
            Logger.Info($"ScpModdedRole: {player.Nickname} now sees {string.Join(", ", newRoles)}.");
        ShowPlayers(client, newRoles);
        ShowCorpses(client, newRoles);
    }

    public static void Forget(ReferenceHub client)
    {
        if (client != null) ConfirmedNetworkIds.Remove(client);
    }

    public static void Clear() => ConfirmedNetworkIds.Clear();

    public static void AnnounceAdded(ModdedRoleInfo info) => Broadcast(new ModdedSheets { Sheets = [info.Sheet] });

    public static void AnnounceRemoved(ModdedRoleInfo info)
    {
        foreach (HashSet<int> networkIds in ConfirmedNetworkIds.Values)
            networkIds.Remove(info.NetworkId);
        Broadcast(new ModdedSheets { Removed = [info.NetworkId] });
    }

    /// <summary>
    /// A <see langword="null"/> <paramref name="info"/> means that the id is free again.
    /// </summary>
    public static void AnnounceLent(RoleTypeId lentId, ModdedRoleInfo info)
    {
        int networkId = info == null ? 0 : info.NetworkId;
        Broadcast(new ModdedLent { Lent = [(sbyte)lentId], Ids = [networkId] });
    }

    // The client saw these players as the fallback role until now.
    private static void ShowPlayers(ReferenceHub client, HashSet<ModdedRoleInfo> roles)
    {
        foreach (ReferenceHub hub in ReferenceHub.AllHubs.ToList())
        {
            if (!ModdedRoles.TryGet(hub, out ModdedRoleInfo info) || !roles.Contains(info)) continue;

            using NetworkWriterPooled spoofedData = NetworkWriterPool.Get();
            RoleTypeId visibleRole = FpcServerPositionDistributor.GetVisibleRole(client, hub);
            RoleTypeId? replacedRole
                = FpcServerPositionDistributor.InvokeRoleSyncEvent(hub, client, visibleRole, spoofedData);
            FpcServerPositionDistributor.SendRole(client, hub, replacedRole ?? visibleRole, spoofedData);
        }
    }

    private static void ShowCorpses(ReferenceHub client, HashSet<ModdedRoleInfo> roles)
    {
        NetworkConnectionToClient connection = client.connectionToClient;
        foreach (BasicRagdoll corpse in Traces.FindCorpses())
        {
            if (!LentIds.TryGet(corpse.Info.RoleType, out ModdedRoleInfo info) || !roles.Contains(info)) continue;
            if (!corpse.netIdentity.observers.ContainsKey(connection.connectionId)) continue;

            HideForConnection(corpse.netIdentity, connection);
            ShowForConnection(corpse.netIdentity, connection);
        }
    }

    private static List<ModdedSheets> Pack(IEnumerable<RoleSheet> sheets)
    {
        var messages = new List<ModdedSheets>();
        var currentSheets = new List<RoleSheet>();
        int size = 0;
        foreach (RoleSheet sheet in sheets)
        {
            bool isFull = currentSheets.Count == ModdedSheets.MaxSheets
                || size + sheet.Size > ModdedSheets.MaxBytes - ReservedMessageBytes;
            if (isFull)
            {
                messages.Add(new ModdedSheets { Sheets = currentSheets.ToArray() });
                currentSheets.Clear();
                size = 0;
            }
            currentSheets.Add(sheet);
            size += sheet.Size;
        }
        messages.Add(new ModdedSheets { Sheets = currentSheets.ToArray() });
        return messages;
    }

    private static void Broadcast(IAnomalyMessage message)
    {
        foreach (ReferenceHub client in ConfirmedNetworkIds.Keys.ToList())
        {
            Player player = client == null ? null : Player.Get(client);
            if (player != null) Send(player, message);
        }
    }

    private static void Send(Player player, IAnomalyMessage message)
    {
        try
        {
            if (!ClientMessaging.TrySend(player, message) && ModdedRolesPlugin.Verbose)
                Logger.Warn($"ScpModdedRole: {message.MessageName} not sent to {player.Nickname}.");
        }
        catch (Exception exception)
        {
            Logger.Warn($"ScpModdedRole: {message.MessageName} not sent to {player.Nickname}: {exception.Message}");
        }
    }

    private static Action<NetworkIdentity, NetworkConnection> GetServerMethod(string name)
        => AccessTools.MethodDelegate<Action<NetworkIdentity, NetworkConnection>>(
            AccessTools.Method(typeof(NetworkServer), name));

    #endregion
}

using System;
using HarmonyLib;
using LabApi.Features.Console;
using Mirror;
using PlayerRoles;
using ScpModdedRole.Protocol;

namespace ScpModdedRole.Patches;

/// <summary>
/// A lent id leaves the server as "carrier, network id, lent id", or as the fallback role for a client without the role.
/// </summary>
[HarmonyPatch]
internal static class RoleMessagePatches
{
    // Write, not the struct's constructor: too small, the JIT may inline it and bypass the patch.
    [HarmonyPatch(typeof(RoleSyncInfo), nameof(RoleSyncInfo.Write), [typeof(NetworkWriter)])]
    [HarmonyPrefix]
    private static void SendModdedId(
        ref RoleTypeId ____targetRole,
        ref NetworkWriter ____prependedSpoofedData,
        uint ____receiverNetId)
    {
        if (!LentIds.TryGet(____targetRole, out ModdedRoleInfo info)) return;

        RoleTypeId lentId = ____targetRole;
        ____targetRole = info.FallbackId;
        try
        {
            if (!ReferenceHub.TryGetHubNetID(____receiverNetId, out ReferenceHub receiver)) return;
            if (!Sync.HasConfirmed(receiver, info)) return;

            // The game writes this block right after the role: the client gets both in the same message.
            ____prependedSpoofedData = CreateBlock(info.NetworkId, lentId, ____prependedSpoofedData);
            ____targetRole = (RoleTypeId)ModdedProtocol.Carrier;
        }
        catch (Exception exception)
        {
            Logger.Error($"ScpModdedRole: {exception}");
        }
    }

    private static NetworkWriter CreateBlock(int networkId, RoleTypeId lentId, NetworkWriter spoofedData)
    {
        var block = new NetworkWriter();
        block.WriteInt(networkId);
        block.WriteSByte((sbyte)lentId);
        if (spoofedData == null) return block;

        var spoofedBytes = spoofedData.ToArraySegment();
        block.WriteBytes(spoofedBytes.Array, spoofedBytes.Offset, spoofedBytes.Count);
        return block;
    }
}

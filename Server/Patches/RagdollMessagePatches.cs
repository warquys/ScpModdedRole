using HarmonyLib;
using Mirror;
using PlayerRoles.Ragdolls;

namespace ScpModdedRole.Patches;

/// <summary>
/// The client builds a corpse from the role in its spawn message, and fails on an unknown one. Corpses reach a joining
/// client before it has confirmed any role: it gets the fallback role's, then the real one (<see cref="Sync"/>).
/// </summary>
[HarmonyPatch]
internal static class RagdollMessagePatches
{
    private static NetworkConnection _receiver;

    [HarmonyPatch(typeof(NetworkServer), "SendSpawnMessage")]
    [HarmonyPrefix]
    private static void RememberReceiver(NetworkConnection conn) => _receiver = conn;

    [HarmonyPatch(typeof(NetworkServer), "SendSpawnMessage")]
    [HarmonyFinalizer]
    private static void ForgetReceiver() => _receiver = null;

    [HarmonyPatch(typeof(RagdollDataReaderWriter), nameof(RagdollDataReaderWriter.WriteRagdollData))]
    [HarmonyPrefix]
    private static void WriteFallbackRole(ref RagdollData info)
    {
        if (_receiver == null || !LentIds.TryGet(info.RoleType, out ModdedRoleInfo role)) return;

        ReferenceHub client = null;
        if (_receiver.identity != null) ReferenceHub.TryGetHubNetID(_receiver.identity.netId, out client);
        if (!Sync.HasConfirmed(client, role)) info = Traces.WithRole(info, role.FallbackId);
    }
}

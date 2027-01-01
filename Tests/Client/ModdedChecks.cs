using Il2Cpp;
using Il2CppPlayerRoles;
using Il2CppPlayerRoles.FirstPersonControl;
using MelonLoader;
using SlTest;

[assembly: MelonInfo(typeof(ScpModdedRole.Tests.TestMod), "ScpModdedRole.Tests", "0.0.1", "VT & Omega Dev Team", null)]
[assembly: MelonGame("Northwood", "SCPSL")]
[assembly: MelonAdditionalDependencies("ScpModdedRole", "SlTest.Client")]
[assembly: Anomaly.Client.Api.Compatibility.SupportedGameVersion("14.2.9")]

namespace ScpModdedRole.Tests;

public sealed class TestMod : MelonMod
{
    public override void OnInitializeMelon()
    {
        ModdedRoles.Register<OwnBody>();
        ModdedRoles.Register<OwnBody>(
            new ModdedRoleAttribute(OwnBody.VanillaId),
            new VanillaBaseModdedRoleAttribute(RoleTypeId.ClassD));
    }
}

/// <summary>
/// What the game's own native code answers about a modded role on the client.
/// </summary>
[ClientCheckClass]
public static class ModdedChecks
{
    /// <summary>
    /// Arg = a name: gives this client the prefab the server registered under the same name.
    /// </summary>
    [ClientCheck("resource", Timeout = 5)]
    private static bool? Resource(ClientRequest request)
    {
        ModdedRoles.RegisterResource(request.Arg, PlayerRoleLoader.AllRoles[RoleTypeId.Scientist].gameObject);
        return true;
    }

    /// <summary>
    /// Arg = "netId|moddedId|lentId|team|class|name|networkId" (class "-": no class on this client).
    /// </summary>
    [ClientCheck("modded", Timeout = 5, Hold = 0.2)]
    private static bool? Modded(ClientRequest request)
    {
        string[] expected = request.Arg.Split('|');
        ReferenceHub hub = FindHub(expected[0]);
        if (hub == null) return FailMissing(request);

        PlayerRoleBase role = hub.roleManager.CurrentRole;
        hub.TryGetModdedRoleId(out string id);
        string className = role.GetType().Assembly.GetName().Name == "Assembly-CSharp" ? "-" : role.GetType().Name;
        var lentId = (RoleTypeId)sbyte.Parse(expected[2]);
        bool isComplete = IsComplete(role, hub);
        bool isSameInEveryForm = hub.IsRole(expected[1])
            && hub.IsRole(int.Parse(expected[6]))
            && hub.IsRole(lentId)
            && !lentId.IsVanilla();
        request.Detail = $"id {id}, as {(int)role.RoleTypeId}, {hub.GetTeam()} by player, {lentId.GetTeam()} by id, "
            + $"human {lentId.IsHuman()}, class {className}, name '{role.RoleName}', complete {isComplete}, "
            + $"same in every form {isSameInEveryForm}";
        return isComplete
            && isSameInEveryForm
            && id == expected[1]
            && role.RoleTypeId == lentId
            && (int)hub.GetTeam() == int.Parse(expected[3])
            && lentId.GetTeam() == hub.GetTeam()
            && className == expected[4]
            && role.RoleName == expected[5];
    }

    /// <summary>
    /// Arg = "netId:controlNetId": both stand in a tesla gate; the game must only see the second.
    /// </summary>
    [ClientCheck("tesla", Timeout = 5, Hold = 0.2)]
    private static bool? Tesla(ClientRequest request)
    {
        string[] netIds = request.Arg.Split(':');
        ReferenceHub ghost = FindHub(netIds[0]);
        ReferenceHub control = FindHub(netIds[1]);
        if (ghost == null || control == null) return FailMissing(request);

        bool isGhostInRange = false;
        bool isGhostInIdleRange = false;
        bool isControlInRange = false;
        foreach (TeslaGate gate in TeslaGate.AllGates)
        {
            isGhostInRange |= gate.PlayerInRange(ghost);
            isGhostInIdleRange |= gate.IsInIdleRange(ghost);
            isControlInRange |= gate.PlayerInRange(control);
        }
        request.Detail
            = $"modded in range {isGhostInRange}, idle {isGhostInIdleRange}, control in range {isControlInRange}";
        return !isGhostInRange && !isGhostInIdleRange && isControlInRange;
    }

    /// <summary>
    /// Arg = "netId:role": a plain vanilla role is left alone, and no lent id is known for it.
    /// </summary>
    [ClientCheck("vanilla", Timeout = 5, Hold = 0.2)]
    private static bool? Vanilla(ClientRequest request)
    {
        string[] expected = request.Arg.Split(':');
        ReferenceHub hub = FindHub(expected[0]);
        if (hub == null) return FailMissing(request);

        bool isModded = hub.TryGetModdedRoleId(out string id);
        RoleTypeId visibleRole = hub.roleManager.CurrentRole.RoleTypeId;
        bool isSameInEveryForm = visibleRole.IsVanilla()
            && hub.IsRole(visibleRole)
            && hub.IsRole($"scpsl:{visibleRole}");
        request.Detail
            = $"role {(int)visibleRole}, modded {id ?? "-"}, same in every form {isSameInEveryForm}";
        return !isModded && isSameInEveryForm && (int)visibleRole == int.Parse(expected[1]);
    }

    private static ReferenceHub FindHub(string netId)
        => ReferenceHub.TryGetHubNetID(uint.Parse(netId), out ReferenceHub hub) ? hub : null;

    private static bool FailMissing(ClientRequest request)
    {
        request.Detail = "player missing";
        return false;
    }

    private static bool IsComplete(PlayerRoleBase role, ReferenceHub hub)
    {
        FpcStandardRoleBase fpcRole = role.TryCast<FpcStandardRoleBase>();
        if (fpcRole == null || fpcRole.FpcModule == null) return false;
        if (!hub.isLocalPlayer && fpcRole.FpcModule.CharacterModelInstance == null) return false;
        return fpcRole.VoiceModule != null && fpcRole.VisibilityController != null && fpcRole.Ragdoll != null;
    }
}

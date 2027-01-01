using System.Linq;
using System.Threading.Tasks;
using LabApi.Features.Wrappers;
using NUnit.Framework;
using PlayerRoles;
using PlayerRoles.Ragdolls;
using PlayerStatsSystem;
using SlTest;
using UnityEngine;
using static ScpModdedRole.Tests.RoleChecks;
using TestContext = SlTest.TestContext;

namespace ScpModdedRole.Tests;

/// <summary>
/// A role class of another plugin, <c>Example/</c>.
/// </summary>
public class GhostTests
{
    [Test, InGame]
    public async Task IsTheModdersClassForTheGame()
    {
        Player ghost = Game.Test.Target;
        Player human = Game.Test.Plain;
        TestContext.Ra($"forceclass {ghost.PlayerId} {GhostId}");
        await TestContext.WaitUntil(() => HasRole(ghost, GhostId), 3f);
        CheckIdentity(ghost, human);
        await CheckTeslaGates(ghost, human);
        await AskModded(ghost, Ghost, "Ghost", "client: the modder's class, team and name");

        ghost.SetRole(RoleTypeId.ClassD);
        await new WaitForSeconds(0.3f);
        Game.Test.Check(
            "back to a vanilla role",
            !ModdedRoles.TryGet(ghost.ReferenceHub, out _) && ghost.MaxHealth == 100 && ghost.Team == Team.ClassD);
        await AskVanilla(ghost, RoleTypeId.ClassD, "client: back to a vanilla role");
    }

    [Test, InGame]
    public async Task FightsDiesAndLeavesACorpse()
    {
        Player ghost = Game.Test.Target;
        Player human = Game.Test.Plain;
        ModdedRoles.Give(ghost, GhostId);
        await new WaitForSeconds(0.3f);
        RoleTypeId ghostRole = ghost.Role;
        Hit(ghost, human, 20f);
        Game.Test.Check("hurts a human", human.Health < 100, $"{human.Health}");

        Player scp = Game.Test.SpawnDummy("Scp");
        scp.SetRole(RoleTypeId.Scp049);
        await new WaitForSeconds(0.3f);
        float healthBefore = scp.Health;
        Hit(ghost, scp, 20f);
        Game.Test.Check("does not hurt an SCP", scp.Health == healthBefore, $"{healthBefore} -> {scp.Health}");

        Hit(human, ghost, 40f);
        Game.Test.Check("is hurt", ghost.Health == 210, $"{ghost.Health}");

        await Game.Test.Kill(human);
        Game.Test.Check("control: a vanilla role leaves a corpse on this server", Game.Test.Corpse != null);

        await Game.Test.Kill(ghost);
        BasicRagdoll corpse = Game.Test.Corpse;
        Game.Test.Check(
            "dies and leaves a corpse with its role",
            !ghost.IsAlive && corpse != null && corpse.Info.RoleType == ghostRole);
        await Game.Test.AskCorpse(corpse, ghostRole, "client: the corpse");
    }

    private static void CheckIdentity(Player ghost, Player human)
    {
        PlayerRoleBase role = ghost.RoleBase;
        RoleTypeId id = role.RoleTypeId;
        Game.Test.Check(
            "forceclass example:ghost creates the modder's class",
            role.GetType().Name == "Ghost" && role is IModdedRole && Ghost.LentId == id,
            $"{role.GetType().Name}, id {(int)id}");
        Game.Test.Check(
            "overrides and interfaces",
            role.Team == Team.SCPs && role.RoleName == "Ghost" && ghost.MaxHealth == 250 && ghost.Health == 250,
            $"{role.Team}, {role.RoleName}, {ghost.Health}/{ghost.MaxHealth}");
        Game.Test.Check(
            "lookups by id agree with lookups by player",
            id.GetTeam() == Team.SCPs
                && ghost.ReferenceHub.GetTeam() == Team.SCPs
                && !id.IsHuman()
                && !ghost.ReferenceHub.IsHuman()
                && ghost.ReferenceHub.IsSCP(),
            $"by id {id.GetTeam()}, human {id.IsHuman()}");
        Game.Test.Check(
            "friend of the SCPs, enemy of the humans",
            !HitboxIdentity.IsEnemy(id, RoleTypeId.Scp049)
                && HitboxIdentity.IsEnemy(id, RoleTypeId.ClassD)
                && HitboxIdentity.IsEnemy(ghost.ReferenceHub, human.ReferenceHub));
    }

    private static async Task CheckTeslaGates(Player ghost, Player human)
    {
        TeslaGate gate = TeslaGate.AllGates.FirstOrDefault();
        Assert.That(gate, Is.Not.Null, "there is no tesla gate");

        Vector3 inside = gate.Position + Vector3.up;
        ghost.IsGodModeEnabled = true;
        human.IsGodModeEnabled = true;
        ghost.Position = inside;
        human.Position = inside;
        await new WaitForSeconds(0.5f);
        Game.Test.Check(
            "tesla gates ignore it",
            !gate.PlayerInRange(ghost.ReferenceHub)
                && !gate.IsInIdleRange(ghost.ReferenceHub)
                && gate.PlayerInRange(human.ReferenceHub));

        // A living player is not told where the players out of sight are.
        if (TestContext.RealClient(out Player client)) client.SetRole(RoleTypeId.Spectator);
        await Game.Test.Ask(
            "tesla",
            $"{ghost.ReferenceHub.netId}:{human.ReferenceHub.netId}",
            "client: tesla gates ignore it");
        ghost.IsGodModeEnabled = false;
        human.IsGodModeEnabled = false;
    }

    private static void Hit(Player attacker, Player target, float damage)
        => target.ReferenceHub.playerStats.DealDamage(
            new JailbirdDamageHandler(attacker.ReferenceHub, damage, Vector3.forward));
}

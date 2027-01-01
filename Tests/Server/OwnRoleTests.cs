using System.Threading.Tasks;
using LabApi.Features.Wrappers;
using NUnit.Framework;
using PlayerRoles.Ragdolls;
using SlTest;
using UnityEngine;
using static ScpModdedRole.Tests.RoleChecks;
using TestContext = SlTest.TestContext;

namespace ScpModdedRole.Tests;

/// <summary>
/// The player of the real game. Without it (SlTestUseClient), these tests are skipped.
/// </summary>
public class OwnRoleTests
{
    private Player _client;

    [SetUp]
    public void TakeClient()
    {
        if (!TestContext.RealClient(out _client)) Assert.Ignore(TestContext.NoClient);
    }

    [Test, InGame]
    public async Task PlaysTheRole()
    {
        Assert.That(ModdedRoles.Give(_client, GhostId), $"{_client.Role}");
        await new WaitForSeconds(1f);
        Assert.That(HasRole(_client, GhostId), $"{(int)_client.Role}, {_client.Health}");
        await AskModded(_client, Ghost, "Ghost", "the client has the role");
    }

    [Test, InGame]
    public async Task ComesBackAmongModdedPlayersAndCorpses()
    {
        Player ghost = Game.Test.Target;
        ModdedRoles.Give(ghost, GhostId);
        await new WaitForSeconds(0.3f);
        await Game.Test.Kill(ghost);
        BasicRagdoll corpse = Game.Test.Corpse;
        Assert.That(corpse != null, "no corpse");

        ModdedRoles.Give(ghost, GhostId);
        await Game.Test.Reconnect("the client comes back");
        await AskModded(ghost, Ghost, "Ghost", "the modded player");
        await Game.Test.AskCorpse(corpse, Ghost.LentId.Value, "the modded corpse");
    }
}

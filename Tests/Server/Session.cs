using LabApi.Features.Wrappers;
using SlTest;

namespace ScpModdedRole.Tests;

/// <summary>
/// The tests wait until the real client has confirmed the role of the example.
/// </summary>
public class Session : TestFixture
{
    public override bool IsServerReady => RoleChecks.Ghost != null;

    public override bool IsClientReady(Player client) => ModdedRoles.CanShow(client, RoleChecks.GhostId);
}

using MelonLoader;
using ScpModdedRole;

[assembly: MelonInfo(typeof(Ghosts.GhostMod), "Ghost", "1.0.0", "VT & Omega Dev Team", null)]
[assembly: MelonGame("Northwood", "SCPSL")]
[assembly: MelonAdditionalDependencies("ScpModdedRole", "Anomaly.Client")]
[assembly: Anomaly.Client.Api.Compatibility.SupportedGameVersion("14.2.9")]

namespace Ghosts;

public sealed class GhostMod : MelonMod
{
    // While the mod loads: Anomaly refuses types added once connected.
    public override void OnInitializeMelon() => ModdedRoles.Register<Ghost>();
}

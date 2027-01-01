using System;
using LabApi.Features;
using LabApi.Loader.Features.Plugins;
using ScpModdedRole;

namespace Ghosts;

public sealed class GhostPlugin : Plugin
{
    public override string Name => "Ghost";
    public override string Description => "Example of a modded role";
    public override string Author => "VT & Omega Dev Team";
    public override Version Version => new(1, 0, 0);
    public override Version RequiredApiVersion => new(LabApiProperties.CompiledVersion);

    public override void Enable() => ModdedRoles.Register<Ghost>();

    public override void Disable() => ModdedRoles.UnregisterAll(typeof(GhostPlugin).Assembly);
}

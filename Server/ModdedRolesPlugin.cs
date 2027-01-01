using System;
using System.Linq;
using Anomaly.Server.Api.Events.Arguments;
using Anomaly.Server.Api.Events.Handlers;
using HarmonyLib;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Features;
using LabApi.Features.Console;
using LabApi.Loader.Features.Plugins;
using ScpModdedRole.Patches;
using ScpModdedRole.Protocol;
using PlayerEvents = LabApi.Events.Handlers.PlayerEvents;

namespace ScpModdedRole;

/// <summary>
/// Nothing to configure: other plugins use <see cref="ScpModdedRole"/>, which also starts this one if it is loaded later.
/// </summary>
public sealed class ModdedRolesPlugin : Plugin
{
    private static Harmony _harmony;

    public override string Name => "ScpModdedRole";
    public override string Description => "New roles written as game role classes, shared by the server and the modded clients.";
    public override string Author => "VT & Omega Dev Team";
    public override Version Version => new(0, 0, 1);
    public override Version RequiredApiVersion => new(LabApiProperties.CompiledVersion);

    /// <summary>
    /// Detailed log, with the environment variable SCPMODDEDROLE_VERBOSE=1.
    /// </summary>
    internal static bool Verbose { get; } = Environment.GetEnvironmentVariable("SCPMODDEDROLE_VERBOSE") == "1";

    public override void Enable() => EnsureInitialized();

    public override void Disable()
    {
        if (_harmony == null) return;

        foreach (ModdedRoleInfo info in ModdedRoles.All.ToList())
            ModdedRoles.Unregister(info.Id);
        ClientEvents.MessageReceived -= OnMessageReceived;
        PlayerEvents.Left -= OnLeft;
        PlayerEvents.ChangedRole -= OnChangedRole;
        _harmony.UnpatchAll(_harmony.Id);
        _harmony = null;
        Sync.Clear();
    }

    internal static void EnsureInitialized()
    {
        if (_harmony != null) return;

        _harmony = new Harmony("scpmoddedrole");
        ModdedMessages.Register();
        ClientEvents.MessageReceived += OnMessageReceived;
        PlayerEvents.Left += OnLeft;
        PlayerEvents.ChangedRole += OnChangedRole;
        _harmony.PatchAll(typeof(ModdedRolesPlugin).Assembly);
        ExiledTeamPatches.ApplyIfInstalled(_harmony);
        Logger.Info("ScpModdedRole: ready.");
    }

    private static void OnMessageReceived(ClientMessageReceivedEventArgs ev)
    {
        if (ev.Player == null || ev.Player.ReferenceHub == null) return;

        try
        {
            if (ev.Message is ModdedHello hello) Sync.ReceiveHello(ev.Player, hello);
            else if (ev.Message is ModdedReady ready) Sync.ReceiveReady(ev.Player, ready);
        }
        catch (Exception exception)
        {
            Logger.Error($"ScpModdedRole: {exception}");
        }
    }

    private static void OnLeft(PlayerLeftEventArgs ev) => Sync.Forget(ev.Player.ReferenceHub);

    private static void OnChangedRole(PlayerChangedRoleEventArgs ev)
    {
        if (LentIds.TryGet(ev.OldRole, out ModdedRoleInfo info)) LentIds.Touch(info);
    }
}

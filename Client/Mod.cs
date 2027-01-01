using System;
using System.Collections.Generic;
using System.Linq;
using Anomaly.Client.Api.Events.Args;
using Anomaly.Client.Api.Events.Handlers;
using Anomaly.Client.Api.Networking;
using Anomaly.Client.Api.Scheduling;
using Anomaly.Shared.Networking;
using MelonLoader;
using ScpModdedRole.Protocol;
using UnityEngine;

[assembly: MelonInfo(typeof(ScpModdedRole.Mod), "ScpModdedRole", "0.0.1", "VT & Omega Dev Team", null)]
[assembly: MelonID("scpmoddedrole")]
[assembly: MelonGame("Northwood", "SCPSL")]
[assembly: MelonAdditionalDependencies("Anomaly.Client")]
[assembly: MelonPriority(-100)]
[assembly: Anomaly.Client.Api.Compatibility.SupportedGameVersion("14.2.9")]

namespace ScpModdedRole;

/// <summary>
/// Says hello to the server, builds the roles it announces a few frames apart, and confirms them.
/// </summary>
public sealed class Mod : MelonMod
{
    #region Properties & Variables

    private const int FramesBetweenBuilds = 3;
    private const int FramesBetweenClassRetries = 30;
    private const int MaxHelloAttempts = 240;

    private static readonly TimeSpan HelloRetryDelay = TimeSpan.FromSeconds(0.25);
    private static readonly List<RoleSheet> SheetsToBuild = [];
    private static readonly List<RoleSheet> UnconfirmedSheets = [];

    /// <summary>
    /// Detailed log, with the environment variable SCPMODDEDROLE_VERBOSE=1.
    /// </summary>
    internal static bool Verbose { get; } = Environment.GetEnvironmentVariable("SCPMODDEDROLE_VERBOSE") == "1";

    #endregion

    #region Methods

    public override void OnInitializeMelon()
    {
        ModdedMessages.Register();
        NetworkMessageEvents.AnomalyMessageReceived += OnServerMessage;
        ClientEvents.Ready += OnReady;
        ClientEvents.Disconnected += OnDisconnected;
    }

    public override void OnDeinitializeMelon()
    {
        NetworkMessageEvents.AnomalyMessageReceived -= OnServerMessage;
        ClientEvents.Ready -= OnReady;
        ClientEvents.Disconnected -= OnDisconnected;
    }

    public override void OnUpdate()
    {
        if (NativeClasses.IsWaiting && Time.frameCount % FramesBetweenClassRetries == 0) RetryClasses();

        if (SheetsToBuild.Count == 0 && UnconfirmedSheets.Count == 0) return;
        if (Time.frameCount % FramesBetweenBuilds != 0) return;

        if (SheetsToBuild.Count > 0) BuildNext();
        else ConfirmBuiltRoles();
    }

    private static void RetryClasses()
    {
        try
        {
            NativeClasses.Retry();
        }
        catch (Exception exception)
        {
            MelonLogger.Error($"ScpModdedRole: a role class was refused, its look-alike is used: {exception}");
        }
    }

    private static void BuildNext()
    {
        RoleSheet sheet = SheetsToBuild[0];
        SheetsToBuild.RemoveAt(0);
        try
        {
            BuiltRole role = RoleBuilder.Build(sheet);
            if (role == null) return;

            BuiltRoles.Add(role);
            UnconfirmedSheets.Add(sheet);
        }
        catch (Exception exception)
        {
            MelonLogger.Error($"ScpModdedRole: {sheet.Name} ({sheet.Id}) not built, its fallback is shown: {exception}");
        }
    }

    private static void ConfirmBuiltRoles()
    {
        int[] networkIds = UnconfirmedSheets.Take(ModdedReady.Max).Select(sheet => sheet.NetworkId).ToArray();
        if (!TrySend(new ModdedReady { Ids = networkIds })) return;

        UnconfirmedSheets.RemoveRange(0, networkIds.Length);
        if (Verbose) MelonLogger.Msg($"ScpModdedRole: {networkIds.Length} role(s) confirmed.");
    }

    private static void ReceiveSheets(ModdedSheets message)
    {
        if (message.Reset) Reset();
        foreach (int networkId in message.Removed)
            Remove(networkId);
        SheetsToBuild.AddRange(message.Sheets);
    }

    private static void Remove(int networkId)
    {
        BuiltRoles.Remove(networkId);
        SheetsToBuild.RemoveAll(sheet => sheet.NetworkId == networkId);
        UnconfirmedSheets.RemoveAll(sheet => sheet.NetworkId == networkId);
    }

    private static void ReceiveLentIds(ModdedLent message)
    {
        for (int i = 0; i < message.Lent.Length; i++)
            LentIds.Bind(message.Lent[i], message.Ids[i]);
    }

    private static void Reset()
    {
        SheetsToBuild.Clear();
        UnconfirmedSheets.Clear();
        BuiltRoles.Clear();
    }

    // The client is ready before its authenticated session can be used.
    private static void SendHello(int attempt)
    {
        if (TrySend(new ModdedHello())) return;

        if (attempt >= MaxHelloAttempts)
        {
            MelonLogger.Warning("ScpModdedRole: hello not sent (no session).");
            return;
        }
        Scheduler.In(HelloRetryDelay, () => SendHello(attempt + 1));
    }

    private static bool TrySend(IAnomalyMessage message)
    {
        // Asked first: Anomaly logs a warning when a message is sent before the session exists.
        if (!AnomalyMessaging.TryGetPayloadBudget(message, out _)) return false;

        try
        {
            AnomalyMessaging.Send(message);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    #endregion

    #region Handlers

    private static void OnReady(ClientReadyEventArgs _) => SendHello(0);

    private static void OnDisconnected(ClientDisconnectedEventArgs _) => Reset();

    private static void OnServerMessage(AnomalyMessageReceivedEventArgs ev)
    {
        try
        {
            if (ev.Message is ModdedSheets sheets) ReceiveSheets(sheets);
            else if (ev.Message is ModdedLent lentIds) ReceiveLentIds(lentIds);
        }
        catch (Exception exception)
        {
            MelonLogger.Error($"ScpModdedRole: {ev.Message?.GetType().Name}: {exception}");
        }
    }

    #endregion
}

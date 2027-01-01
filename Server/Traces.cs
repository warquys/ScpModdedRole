using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Footprinting;
using HarmonyLib;
using Mirror;
using PlayerRoles;
using PlayerRoles.FirstPersonControl.Spawnpoints;
using PlayerRoles.Ragdolls;
using UnityEngine;

namespace ScpModdedRole;

/// <summary>
/// The game remembers the role of players long gone: corpses, the previous owner of an item, the last user of a generator…
/// Before an id is lent to another role, those memories are rewritten. That happens rarely, so nothing is patched where they
/// are read.
/// </summary>
internal static class Traces
{
    private const BindingFlags AnyDeclared
        = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly FieldInfo FootprintRole = AccessTools.Field(typeof(Footprint), nameof(Footprint.Role));
    private static readonly Dictionary<Type, FieldInfo[]> FootprintFieldsByType = [];

    public static void Rewrite(RoleTypeId oldRole, RoleTypeId newRole)
    {
        foreach (BasicRagdoll corpse in FindCorpses())
            RewriteCorpse(corpse, oldRole, newRole);

        foreach (NetworkIdentity identity in NetworkServer.spawned.Values.ToList())
        {
            if (identity == null) continue;

            foreach (MonoBehaviour component in identity.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (component != null) RewriteFootprints(component, oldRole, newRole);
            }
        }

        foreach (ReferenceHub hub in ReferenceHub.AllHubs)
            ForgetSentRole(hub.roleManager.PreviouslySentRole, oldRole);

        ForgetSpawnpoint(typeof(RoundConsistentSpawnpointHandler), "CachedRoleSpawnpoints", oldRole);
        ForgetSpawnpoint(typeof(ConditionalSpawnpointHandler), "RoleSpawnpoints", oldRole);
    }

    /// <summary>
    /// RagdollManager.AllRagdolls misses the corpses created since the last frame.
    /// </summary>
    public static List<BasicRagdoll> FindCorpses()
    {
        var corpses = new List<BasicRagdoll>();
        foreach (NetworkIdentity identity in NetworkServer.spawned.Values)
        {
            if (identity != null && identity.TryGetComponent(out BasicRagdoll corpse)) corpses.Add(corpse);
        }
        return corpses;
    }

    public static RagdollData WithRole(RagdollData data, RoleTypeId role)
        => new(
            data.OwnerHub,
            data.Handler,
            role,
            data.StartRelativePosition,
            data.StartRelativeRotation,
            data.Scale,
            data.Nickname,
            data.CreationTime,
            data.Serial);

    private static void RewriteCorpse(BasicRagdoll corpse, RoleTypeId oldRole, RoleTypeId newRole)
    {
        RagdollData data = corpse.Info;
        if (data.Handler != null) RewriteFootprints(data.Handler, oldRole, newRole);
        if (data.RoleType == oldRole) corpse.NetworkInfo = WithRole(data, newRole);
    }

    private static void RewriteFootprints(object owner, RoleTypeId oldRole, RoleTypeId newRole)
    {
        foreach (FieldInfo field in GetFootprintFields(owner.GetType()))
        {
            // Footprint is a struct: this is a copy, to be written back.
            object footprint = field.GetValue(owner);
            if ((RoleTypeId)FootprintRole.GetValue(footprint) != oldRole) continue;

            FootprintRole.SetValue(footprint, newRole);
            field.SetValue(owner, footprint);
        }
    }

    private static FieldInfo[] GetFootprintFields(Type ownerType)
    {
        if (FootprintFieldsByType.TryGetValue(ownerType, out FieldInfo[] knownFields)) return knownFields;

        var fields = new List<FieldInfo>();
        for (Type type = ownerType; type != null && type != typeof(MonoBehaviour); type = type.BaseType)
            fields.AddRange(type.GetFields(AnyDeclared).Where(field => field.FieldType == typeof(Footprint)));

        FieldInfo[] result = fields.ToArray();
        FootprintFieldsByType[ownerType] = result;
        return result;
    }

    private static void ForgetSentRole(Dictionary<uint, RoleTypeId> sentRoles, RoleTypeId role)
    {
        foreach (uint receiver in sentRoles.Where(pair => pair.Value == role).Select(pair => pair.Key).ToList())
            sentRoles.Remove(receiver);
    }

    // The game keeps one spawn point per role and per round.
    private static void ForgetSpawnpoint(Type handler, string fieldName, RoleTypeId role)
    {
        FieldInfo field = AccessTools.Field(handler, fieldName);
        if (field == null) return;
        if (field.GetValue(null) is IDictionary spawnpointByRole) spawnpointByRole.Remove(role);
    }
}

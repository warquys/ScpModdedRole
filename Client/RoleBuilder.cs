using System;
using System.Collections.Generic;
using Il2CppGameObjectPools;
using Il2CppInterop.Runtime;
using Il2CppPlayerRoles;
using Il2CppPlayerRoles.FirstPersonControl;
using Il2CppPlayerRoles.FirstPersonControl.Thirdperson;
using Il2CppPlayerRoles.PlayableScps;
using MelonLoader;
using ScpModdedRole.Protocol;
using UnityEngine;

namespace ScpModdedRole;

/// <summary>
/// A role ready to be shown: the client's twin of the server's template.
/// </summary>
internal sealed class BuiltRole
{
    public BuiltRole(RoleSheet sheet, PlayerRoleBase template, Type type)
    {
        Sheet = sheet;
        Template = template;
        Type = type;
    }

    public RoleSheet Sheet { get; }
    public PlayerRoleBase Template { get; }

    /// <summary>
    /// The modder's class, or <see langword="null"/> when the role is only a look-alike made from its sheet.
    /// </summary>
    public Type Type { get; }
}

/// <summary>
/// Builds the prefab of a role: the resources of a vanilla role or of a mod, with the role's class if this client has it.
/// </summary>
internal static class RoleBuilder
{
    // The game cannot remove a pool: templates are kept from one connection to the next.
    private static readonly Dictionary<string, PlayerRoleBase> Templates = [];
    private static readonly Dictionary<IntPtr, string> IdByTemplate = [];

    public static bool TryGetTemplateId(PlayerRoleBase role, out string id) => IdByTemplate.TryGetValue(role.Pointer, out id);

    /// <summary>
    /// Returns <see langword="null"/> when this client must see the fallback role.
    /// </summary>
    public static BuiltRole Build(RoleSheet sheet)
    {
        Type type = FindClass(sheet);
        if (type != null)
        {
            PlayerRoleBase template = GetTemplate(sheet, type);
            if ((byte)template.Team == sheet.Team) return new BuiltRole(sheet, template, type);

            // The spawn data depends on the team: a different one would shift the whole role message.
            MelonLogger.Warning($"ScpModdedRole: {sheet.Id}: team {template.Team} here, {(Team)sheet.Team} on the server.");
        }
        if (sheet.RequiresClientClass) return null;

        PlayerRoleBase lookAlike = GetTemplate(sheet, null);
        ApplySheet(lookAlike, sheet);
        return new BuiltRole(sheet, lookAlike, null);
    }

    /// <summary>
    /// Gives a look-alike what the role's class would have said.
    /// </summary>
    public static void ApplySheet(PlayerRoleBase role, RoleSheet sheet)
    {
        HumanRole human = role.TryCast<HumanRole>();
        if (human == null) return;

        human._team = (Team)sheet.Team;
        human._roleColor = new Color32(sheet.Red, sheet.Green, sheet.Blue, byte.MaxValue);
    }

    public static void SetRoleId(PlayerRoleBase role, RoleTypeId id)
    {
        HumanRole human = role.TryCast<HumanRole>();
        if (human != null)
        {
            human._roleId = id;
            return;
        }

        FpcStandardScp scp = role.TryCast<FpcStandardScp>();
        if (scp != null) scp._roleTypeId = id;
    }

    private static Type FindClass(RoleSheet sheet)
    {
        Type type = ModdedRoles.FindClass(sheet.Id);
        if (type == null) return null;

        string version = type.Assembly.GetName().Version?.ToString();
        if (version == sheet.ClassVersion) return type;

        MelonLogger.Warning($"ScpModdedRole: {sheet.Id}: this client has version {version}, the server {sheet.ClassVersion}.");
        return null;
    }

    private static PlayerRoleBase GetTemplate(RoleSheet sheet, Type type)
    {
        string key = $"{sheet.Id}|{type?.FullName}|{sheet.Body}|{sheet.Resource}";
        if (Templates.TryGetValue(key, out PlayerRoleBase known) && known != null) return known;

        GameObject copy = RolePrefabs.Copy(FindSource(sheet), sheet.Id);
        PlayerRoleBase role = copy.GetComponent<PlayerRoleBase>();
        if (type != null) role = ReplaceRole(copy, role, type);
        if (role == null) throw new InvalidOperationException($"the prefab '{sheet.Resource}' has no role component");

        AddPools(role);
        IdByTemplate[role.Pointer] = sheet.Id;
        Templates[key] = role;
        return role;
    }

    private static GameObject FindSource(RoleSheet sheet)
    {
        if (sheet.Resource == "") return PlayerRoleLoader.AllRoles[(RoleTypeId)sheet.Body].gameObject;

        if (!RolePrefabs.TryGet(sheet.Resource, out GameObject prefab))
            throw new InvalidOperationException($"no resource named '{sheet.Resource}' on this client");
        return prefab;
    }

    private static PlayerRoleBase ReplaceRole(GameObject prefab, PlayerRoleBase oldRole, Type type)
    {
        PlayerRoleBase newRole = prefab.AddComponent(Il2CppType.From(type)).Cast<PlayerRoleBase>();
        if (oldRole == null) return newRole;

        NativeFields.Copy(oldRole, newRole);
        int movedCount = NativeFields.ReplaceReferences(prefab, oldRole, newRole);
        UnityEngine.Object.DestroyImmediate(oldRole);
        if (Mod.Verbose) MelonLogger.Msg($"ScpModdedRole: {prefab.name}: {type.Name} added, {movedCount} reference(s) moved.");
        return newRole;
    }

    private static void AddPools(PlayerRoleBase role)
    {
        FpcStandardRoleBase fpcRole = role.TryCast<FpcStandardRoleBase>();
        if (fpcRole != null && fpcRole.FpcModule != null && fpcRole.FpcModule.CharacterModelTemplate != null)
        {
            CharacterModel model = fpcRole.FpcModule.CharacterModelTemplate.GetComponent<CharacterModel>();
            if (model != null) PoolManager.Singleton.TryAddPool(model);
        }
        PoolManager.Singleton.TryAddPool(role);
    }
}

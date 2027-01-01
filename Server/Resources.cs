using System;
using System.Collections.Generic;
using System.Reflection;
using GameObjectPools;
using HarmonyLib;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.FirstPersonControl.Thirdperson;
using PlayerRoles.PlayableScps;
using Respawning.NamingRules;
using ScpModdedRole.Protocol;
using UnityEngine;

namespace ScpModdedRole;

/// <summary>
/// Builds the prefab of a role: the resources of a vanilla role or of a mod, with the role's class as its role component.
/// </summary>
internal static class Resources
{
    #region Properties & Variables

    private const BindingFlags AnyDeclared
        = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly AccessTools.FieldRef<HumanRole, RoleTypeId> HumanRoleId
        = AccessTools.FieldRefAccess<HumanRole, RoleTypeId>("_roleId");
    private static readonly AccessTools.FieldRef<FpcStandardScp, RoleTypeId> ScpRoleId
        = AccessTools.FieldRefAccess<FpcStandardScp, RoleTypeId>("_roleTypeId");

    #endregion

    #region Methods

    /// <exception cref="ArgumentException">The body or the resource does not suit the class.</exception>
    public static PlayerRoleBase Build(Type type, RoleSheet sheet)
    {
        bool hasResource = sheet.Resource != "";
        RoleTypeId bodyId = hasResource ? RoleTypeId.Tutorial : (RoleTypeId)sheet.Body;
        if (!bodyId.TryGetRoleTemplate(out PlayerRoleBase body))
            throw new ArgumentException($"{type.Name}: {bodyId} is not a role of the game.");

        Type gameClass = FindGameClass(type);
        GameObject source = body.gameObject;
        if (hasResource && !RolePrefabs.TryGet(sheet.Resource, out source))
        {
            throw new ArgumentException(
                $"{type.Name}: no resource named '{sheet.Resource}'. Call ModdedRoles.RegisterResource before Register.");
        }
        if (!hasResource && !gameClass.IsInstanceOfType(body))
        {
            throw new ArgumentException(
                $"{type.Name} derives from {gameClass.Name}, but {bodyId} is a {body.GetType().Name}: "
                + "choose a body of the same kind.");
        }

        GameObject copy = RolePrefabs.Copy(source, sheet.Id);
        try
        {
            PlayerRoleBase role = ReplaceRole(copy, type, gameClass);
            FillMissing(role, gameClass, body);
            return role;
        }
        catch
        {
            UnityEngine.Object.Destroy(copy);
            throw;
        }
    }

    /// <summary>
    /// Adds the pools the game creates for its own roles while loading.
    /// </summary>
    public static void AddPools(PlayerRoleBase role)
    {
        if (role is IFpcRole fpcRole && fpcRole.FpcModule != null)
        {
            GameObject modelTemplate = fpcRole.FpcModule.CharacterModelTemplate;
            if (modelTemplate != null && modelTemplate.TryGetComponent(out CharacterModel model))
                PoolManager.Singleton.TryAddPool(model);
        }
        PoolManager.Singleton.TryAddPool(role);
    }

    /// <summary>
    /// Has no effect on a role deriving from another class, which overrides RoleTypeId with
    /// <see cref="ModdedRoles.LentIdOf"/>.
    /// </summary>
    public static void SetRoleId(PlayerRoleBase role, RoleTypeId id)
    {
        if (role is HumanRole human) HumanRoleId(human) = id;
        else if (role is FpcStandardScp scp) ScpRoleId(scp) = id;
    }

    /// <summary>
    /// The vanilla role shown to a client that cannot show the modded one. It must read the same spawn data: a team with
    /// unit names has one more byte.
    /// </summary>
    public static RoleTypeId FindFallback(Team team, RoleTypeId body)
    {
        bool hasUnits = NamingRulesManager.TryGetNamingRule(team, out _);
        RoleTypeId defaultFallback = hasUnits ? RoleTypeId.NtfPrivate : RoleTypeId.Tutorial;
        if (body == RoleTypeId.None || !body.TryGetRoleTemplate(out PlayerRoleBase bodyRole)) return defaultFallback;
        if (bodyRole is not HumanRole) return body;

        bool bodyHasUnits = NamingRulesManager.TryGetNamingRule(bodyRole.Team, out _);
        return bodyHasUnits == hasUnits ? body : defaultFallback;
    }

    private static Type FindGameClass(Type type)
    {
        while (type.Assembly != typeof(PlayerRoleBase).Assembly)
            type = type.BaseType;
        return type;
    }

    private static PlayerRoleBase ReplaceRole(GameObject prefab, Type type, Type gameClass)
    {
        PlayerRoleBase oldRole = prefab.GetComponent<PlayerRoleBase>();
        var newRole = (PlayerRoleBase)prefab.AddComponent(type);
        if (oldRole == null) return newRole;

        foreach (FieldInfo field in GetRoleFields(gameClass))
        {
            if (field.DeclaringType.IsInstanceOfType(oldRole)) field.SetValue(newRole, field.GetValue(oldRole));
        }
        ReplaceReferences(prefab, oldRole, newRole);
        UnityEngine.Object.DestroyImmediate(oldRole);
        return newRole;
    }

    /// <summary>
    /// Lists the instance fields from the game class up to PlayerRoleBase; the pool's own state is left alone.
    /// </summary>
    private static IEnumerable<FieldInfo> GetRoleFields(Type gameClass)
    {
        for (Type type = gameClass; typeof(PlayerRoleBase).IsAssignableFrom(type); type = type.BaseType)
        {
            foreach (FieldInfo field in type.GetFields(AnyDeclared))
            {
                if (!field.IsInitOnly) yield return field;
            }
        }
    }

    private static void ReplaceReferences(GameObject prefab, PlayerRoleBase oldRole, PlayerRoleBase newRole)
    {
        foreach (MonoBehaviour component in prefab.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (component == null || component == oldRole || component == newRole) continue;

            for (Type type = component.GetType(); type != typeof(MonoBehaviour); type = type.BaseType)
            {
                foreach (FieldInfo field in type.GetFields(AnyDeclared))
                {
                    if (field.FieldType.IsValueType || !field.FieldType.IsInstanceOfType(newRole)) continue;
                    if (ReferenceEquals(field.GetValue(component), oldRole)) field.SetValue(component, newRole);
                }
            }
        }
    }

    /// <summary>
    /// Completes a mod's prefab: links its components to the role by type, and borrows what it lacks from the body.
    /// </summary>
    private static void FillMissing(PlayerRoleBase role, Type gameClass, PlayerRoleBase body)
    {
        foreach (FieldInfo field in GetRoleFields(gameClass))
        {
            if (!typeof(UnityEngine.Object).IsAssignableFrom(field.FieldType)) continue;
            if (field.Name == "_lastOwner") continue;
            if ((UnityEngine.Object)field.GetValue(role) != null) continue;

            UnityEngine.Object found = null;
            if (typeof(Component).IsAssignableFrom(field.FieldType))
                found = role.GetComponentInChildren(field.FieldType, true);
            if (found == null) found = FindAsset(field, body);
            if (found != null) field.SetValue(role, found);
        }
    }

    // A component of the body belongs to the body's own prefab: only assets can be borrowed.
    private static UnityEngine.Object FindAsset(FieldInfo field, PlayerRoleBase body)
    {
        if (!field.DeclaringType.IsInstanceOfType(body)) return null;

        var value = (UnityEngine.Object)field.GetValue(body);
        if (value is Component component && component != null && component.transform.IsChildOf(body.transform)) return null;
        return value;
    }

    #endregion
}

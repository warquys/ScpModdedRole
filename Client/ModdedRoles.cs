using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppPlayerRoles;
using UnityEngine;

namespace ScpModdedRole;

/// <summary>
/// The client half of the API: tells the library which role classes and prefabs this client has. The server decides which
/// roles exist; a role without a class here is shown from its sheet (body, team, name, colour).
/// </summary>
public static class ModdedRoles
{
    private static readonly Dictionary<string, Type> ClassById = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gives a prefab the name used by <see cref="ModdedRoleAttribute"/>. It must survive scene changes.
    /// </summary>
    public static void RegisterResource(string name, GameObject prefab) => RolePrefabs.Register(name, prefab);

    /// <summary>
    /// Declares a role class described by its attributes: <see cref="ModdedRoleAttribute"/> is required. Call it while the
    /// mod loads: Anomaly refuses types added once connected.
    /// </summary>
    /// <exception cref="ArgumentException">Another class has the same id, or the attributes are not usable.</exception>
    public static void Register<T>() where T : PlayerRoleBase, IModdedRole
        => Declare(typeof(T), null, null);

    /// <summary>
    /// Declares a role class under another id: the same call as on the server.
    /// </summary>
    /// <inheritdoc cref="Register{T}()"/>
    public static void Register<T>(ModdedRoleAttribute role) where T : PlayerRoleBase, IModdedRole
    {
        ArgumentNullException.ThrowIfNull(role);
        Declare(typeof(T), role, null);
    }

    /// <summary>
    /// Declares a role class under another id, with another vanilla base: the same call as on the server.
    /// </summary>
    /// <inheritdoc cref="Register{T}()"/>
    public static void Register<T>(ModdedRoleAttribute role, VanillaBaseModdedRoleAttribute vanillaBase)
        where T : PlayerRoleBase, IModdedRole
    {
        ArgumentNullException.ThrowIfNull(role);
        ArgumentNullException.ThrowIfNull(vanillaBase);
        Declare(typeof(T), role, vanillaBase);
    }

    /// <summary>
    /// Tells a class registered under several ids which role it is; <see langword="null"/> for a role of the game.
    /// </summary>
    public static string GetRoleModdedId(this PlayerRoleBase role)
    {
        if (RoleBuilder.TryGetTemplateId(role, out string id)) return id;
        return LentIds.TryGet(role.RoleTypeId, out BuiltRole builtRole) ? builtRole.Sheet.Id : null;
    }

    /// <summary>
    /// To call in the constructor of every role class.
    /// </summary>
    /// <example>
    /// <code>public Ghost(IntPtr pointer) : base(pointer) => ModdedRoles.RunGameConstructor(this);</code>
    /// </example>
    public static void RunGameConstructor(Il2CppObjectBase role) => NativeFields.RunGameConstructor(role);

    /// <summary>
    /// Finds a modded role this client has built, which happens soon after the server announces it.
    /// </summary>
    internal static bool TryFind(RoleId id, out string moddedId, out PlayerRoleBase template)
    {
        bool isFound = BuiltRoles.TryGet(id, out BuiltRole role);
        moddedId = isFound ? role.Sheet.Id : null;
        template = isFound ? role.Template : null;
        return isFound;
    }

    internal static Type FindClass(string id)
        => ClassById.TryGetValue(id, out Type type) && NativeClasses.IsKnown(type) ? type : null;

    // The server announces the resources; the vanilla base is only checked here.
    private static void Declare(Type type, ModdedRoleAttribute role, VanillaBaseModdedRoleAttribute vanillaBase)
    {
        RoleAttributes.Resolve(type, ref role, ref vanillaBase);
        string id = role.RoleModdedId;
        if (ClassById.TryGetValue(id, out Type owner) && owner != type)
            throw new ArgumentException($"Role id {id} is already used by {owner.FullName} ({owner.Assembly.GetName().Name}).");

        NativeClasses.Add(type);
        ClassById[id] = type;
    }
}

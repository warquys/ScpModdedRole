using System;
using System.Linq;
using System.Reflection;
#if CLIENT
using Il2CppPlayerRoles;
#else
using PlayerRoles;
#endif
using ScpModdedRole.Protocol;

namespace ScpModdedRole;

/// <summary>
/// Describes a role that is not one of the game's. Its resources come from <see cref="Resource"/>, and a client then
/// needs the class to show the role; or from a <see cref="VanillaBaseModdedRoleAttribute"/>, and a client without the
/// class shows a look-alike.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ModdedRoleAttribute : Attribute
{
    /// <param name="roleModdedId">
    /// The role's own id, the same on every server and client: <c>"mymod:ghost"</c>. Case does not matter.
    /// </param>
    /// <param name="resource">
    /// Prefab given to <c>ModdedRoles.RegisterResource</c>: movement, voice, visibility, model…
    /// </param>
    public ModdedRoleAttribute(string roleModdedId, string resource = null)
    {
        RoleModdedId = roleModdedId;
        Resource = resource;
    }

    public string RoleModdedId { get; }
    public string Resource { get; }
}

/// <summary>
/// Prototyping: borrows every resource of a vanilla role.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class VanillaBaseModdedRoleAttribute : Attribute
{
    public VanillaBaseModdedRoleAttribute(RoleTypeId body)
    {
        Body = body;
    }

    public RoleTypeId Body { get; }
}

/// <summary>
/// The rules of the two attributes, shared so that a mistake shows on both sides.
/// </summary>
internal static class RoleAttributes
{
    /// <summary>
    /// An id is one word of the Remote Admin, that cannot be mistaken for a role of the game.
    /// </summary>
    /// <exception cref="ArgumentException">The id is not usable.</exception>
    public static void CheckId(string id, string owner)
    {
        if (string.IsNullOrEmpty(id) || id.Length > RoleSheet.MaxId || !id.All(IsAllowedInId))
            throw new ArgumentException($"{owner}: '{id}' is not a valid id: 1 to {RoleSheet.MaxId} letters, digits, or _ - . :");

        if (int.TryParse(id, out _) || RoleId.IsReservedForVanilla(id))
            throw new ArgumentException($"{owner}: the id '{id}' would be read as a role of the game.");
    }

    /// <summary>
    /// Completes the attributes given to Register with those of the class.
    /// </summary>
    /// <exception cref="ArgumentException">They are missing or contradict each other.</exception>
    public static void Resolve(Type type, ref ModdedRoleAttribute role, ref VanillaBaseModdedRoleAttribute vanillaBase)
    {
        if (type.IsAbstract) throw new ArgumentException($"{type.Name} is abstract.");

        role ??= type.GetCustomAttribute<ModdedRoleAttribute>();
        if (role == null) throw new ArgumentException($"{type.Name} needs [ModdedRole(id)], or an id given to Register.");
        CheckId(role.RoleModdedId, type.Name);

        if (!string.IsNullOrEmpty(role.Resource))
        {
            if (vanillaBase != null)
                throw new ArgumentException($"{type.Name}: a resource and a vanilla base were both given, choose one.");
            return;
        }

        vanillaBase ??= type.GetCustomAttribute<VanillaBaseModdedRoleAttribute>();
        if (vanillaBase == null)
        {
            throw new ArgumentException(
                $"{type.Name} has no resources: give [ModdedRole] a resource, or add [VanillaBaseModdedRole(body)].");
        }
    }

    private static bool IsAllowedInId(char character)
        => char.IsLetterOrDigit(character) || character is '_' or '-' or '.' or ':';
}

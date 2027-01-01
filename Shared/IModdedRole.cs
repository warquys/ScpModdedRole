namespace ScpModdedRole;

/// <summary>
/// Marks a role that is not one of the game's, for a type test or a search by reflection. On the client, a look-alike
/// has no class of its own and is not marked: use <c>GetRoleModdedId</c>.
/// </summary>
public interface IModdedRole { }

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
#if CLIENT
using Il2Cpp;
using Il2CppPlayerRoles;
#else
using PlayerRoles;
#endif

namespace ScpModdedRole;

/// <summary>
/// Names a role, of the game or modded, in any of the three forms the code meets: the string of configurations and code,
/// the int of the network, or the RoleTypeId of the game's memory. See <c>Doc/role-ids.md</c>.
/// </summary>
/// <remarks>
/// Only the string, or the RoleTypeId of a role of the game, may be stored: <see cref="TryResolve"/> gives it. The
/// RoleTypeId of a modded role changes over time, and may differ between the server and a client.
/// </remarks>
/// <example>
/// <code>
/// ModdedRoles.Give(player, "example:ghost");
/// ModdedRoles.Give(player, "scpsl:Scientist");
/// ModdedRoles.Give(player, RoleTypeId.Scientist);
/// bool isGhost = hub.IsRole("example:ghost");
/// </code>
/// </example>
[Union]
public readonly struct RoleId : IUnion, IEquatable<RoleId>
{
    #region Properties & Variables

    /// <summary>
    /// Starts the string of every role of the game: <c>scpsl:ClassD</c>. No modded role can use it.
    /// </summary>
    public const string VanillaPrefix = "scpsl:";

    private static readonly Dictionary<RoleTypeId, string> VanillaNameByRole
        = Enum.GetValues<RoleTypeId>().Distinct().ToDictionary(role => role, role => VanillaPrefix + role);
    private static readonly Dictionary<string, RoleTypeId> VanillaRoleByName
        = VanillaNameByRole.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.OrdinalIgnoreCase);

    private readonly string _name;
    private readonly int _number;
    private readonly Content _content;

    public bool HasValue => _content != Content.Nothing;

    /// <summary>
    /// Boxes the numbers: prefer a pattern (<c>id is string name</c>) or <c>TryGetValue</c>.
    /// </summary>
    public object Value => _content switch
    {
        Content.Name => _name,
        Content.NetworkId => _number,
        Content.RoleTypeId => (RoleTypeId)_number,
        _ => null,
    };

    /// <summary>
    /// Is it a role of the game? An id lent to a modded role, or that no role has, is not.
    /// </summary>
    public bool IsVanilla => TryGetVanilla(out _);

    /// <summary>
    /// Is it a modded role known here?
    /// </summary>
    public bool IsModded => ModdedRoles.TryFind(this, out _, out _);

    #endregion

    #region Constructor & Destructor

    /// <param name="name">
    /// A <see cref="ModdedRoleAttribute.RoleModdedId"/>, or <c>scpsl:</c> and the name of a role of the game. Case does
    /// not matter.
    /// </param>
    public RoleId(string name)
    {
        _name = name;
        _number = 0;
        _content = name == null ? Content.Nothing : Content.Name;
    }

    /// <param name="networkId">
    /// The number a modded role has on the network until it is unregistered. Never the number of a RoleTypeId.
    /// </param>
    public RoleId(int networkId)
    {
        _name = null;
        _number = networkId;
        _content = Content.NetworkId;
    }

    /// <param name="roleTypeId">
    /// A role of the game, or the id lent to a modded role here and at the moment.
    /// </param>
    public RoleId(RoleTypeId roleTypeId)
    {
        _name = null;
        _number = (int)roleTypeId;
        _content = Content.RoleTypeId;
    }

    #endregion

    #region Methods

    // Compilers older than C# 15 do not convert to a union by themselves.
    public static implicit operator RoleId(string name) => new(name);
    public static implicit operator RoleId(int networkId) => new(networkId);
    public static implicit operator RoleId(RoleTypeId roleTypeId) => new(roleTypeId);

    public bool TryGetValue(out string name)
    {
        name = _name;
        return _content == Content.Name;
    }

    public bool TryGetValue(out int networkId)
    {
        networkId = _content == Content.NetworkId ? _number : 0;
        return _content == Content.NetworkId;
    }

    public bool TryGetValue(out RoleTypeId roleTypeId)
    {
        roleTypeId = _content == Content.RoleTypeId ? (RoleTypeId)_number : RoleTypeId.None;
        return _content == Content.RoleTypeId;
    }

    /// <summary>
    /// Gives the form that stays true over time: the string of a modded role, the RoleTypeId of a role of the game.
    /// </summary>
    /// <returns><see langword="false"/> if no role known here has this id.</returns>
    public bool TryResolve(out RoleId stableId)
    {
        if (ModdedRoles.TryFind(this, out string moddedId, out _))
        {
            stableId = moddedId;
            return true;
        }

        bool isVanilla = TryGetVanilla(out RoleTypeId vanillaRole);
        stableId = isVanilla ? vanillaRole : default(RoleId);
        return isVanilla;
    }

    /// <summary>
    /// The object the game copies to create the role: its team, name, colour, health…
    /// </summary>
    public bool TryGetTemplate(out PlayerRoleBase template)
    {
        if (ModdedRoles.TryFind(this, out _, out template)) return true;
        return TryGetVanilla(out RoleTypeId vanillaRole)
            && PlayerRoleLoader.AllRoles.TryGetValue(vanillaRole, out template);
    }

    /// <summary>
    /// Do both name the same role, whatever their forms?
    /// </summary>
    public bool IsSameRole(RoleId other)
        => TryResolve(out RoleId stableId) && other.TryResolve(out RoleId otherStableId) && stableId.Equals(otherStableId);

    /// <summary>
    /// Compares the forms too: use <see cref="IsSameRole"/> to compare the roles.
    /// </summary>
    public bool Equals(RoleId other)
        => _content == other._content
            && _number == other._number
            && string.Equals(_name, other._name, StringComparison.OrdinalIgnoreCase);

    public override bool Equals(object obj) => obj is RoleId other && Equals(other);

    public override int GetHashCode()
        => _content == Content.Name ? StringComparer.OrdinalIgnoreCase.GetHashCode(_name) : _number ^ ((int)_content << 16);

    /// <summary>
    /// The string to write in a configuration, or what the id contains if no role known here has it.
    /// </summary>
    public override string ToString()
    {
        RoleId id = TryResolve(out RoleId stableId) ? stableId : this;
        return id._content switch
        {
            Content.Name => id._name,
            Content.NetworkId => $"#{id._number}",
            Content.RoleTypeId => VanillaNameByRole.TryGetValue((RoleTypeId)id._number, out string vanillaName)
                ? vanillaName
                : $"RoleTypeId {id._number}",
            _ => "",
        };
    }

    /// <summary>
    /// Would it be read as a role of the game, here or by the game's own commands, which take the name alone?
    /// </summary>
    internal static bool IsReservedForVanilla(string name)
        => name.StartsWith(VanillaPrefix, StringComparison.OrdinalIgnoreCase)
            || VanillaRoleByName.ContainsKey(VanillaPrefix + name);

    private bool TryGetVanilla(out RoleTypeId role)
    {
        if (_content == Content.Name) return VanillaRoleByName.TryGetValue(_name, out role);
        return TryGetValue(out role) && VanillaNameByRole.ContainsKey(role);
    }

    #endregion

    #region Nested

    private enum Content : byte
    {
        Nothing,
        Name,
        NetworkId,
        RoleTypeId,
    }

    #endregion
}

/// <summary>
/// Questions about a role, asked the same way for a role of the game and for a modded one.
/// </summary>
public static class RoleIdExtensions
{
    /// <inheritdoc cref="RoleId.IsVanilla"/>
    public static bool IsVanilla(this RoleTypeId role) => new RoleId(role).IsVanilla;

    /// <summary>
    /// The string of a modded role, the RoleTypeId of a role of the game: it can be stored.
    /// </summary>
    public static RoleId GetRoleId(this PlayerRoleBase role)
    {
        if (role == null) return default;

        string moddedId = role.GetRoleModdedId();
        return moddedId == null ? role.RoleTypeId : moddedId;
    }

    /// <inheritdoc cref="GetRoleId(PlayerRoleBase)"/>
    public static RoleId GetRoleId(this ReferenceHub hub) => hub.roleManager.CurrentRole.GetRoleId();

    /// <summary>
    /// The string of a player's modded role; <see langword="false"/> for a role of the game.
    /// </summary>
    public static bool TryGetModdedRoleId(this ReferenceHub hub, out string id)
    {
        id = hub.roleManager.CurrentRole.GetRoleModdedId();
        return id != null;
    }

    public static bool IsRole(this ReferenceHub hub, RoleId id)
        => id.TryResolve(out RoleId stableId) && stableId.Equals(hub.GetRoleId());
}

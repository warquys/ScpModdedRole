# Role ids

A role has three ids. Each one belongs to one place; `RoleId` holds any of them, for the roles of the game and the modded
ones alike.

| Id                 | Used in                                     | Lifetime                                                           | Example                         |
| ------------------ | ------------------------------------------- | ------------------------------------------------------------------ | ------------------------------- |
| `string`           | Configurations, commands, code              | For ever, the same on every server and client                      | `example:ghost`, `scpsl:ClassD` |
| `int` (network id) | Messages between the server and the clients | From `Register` to `Unregister`                                    | `12`                            |
| `RoleTypeId`       | The game's own code and memory              | A role of the game: for ever. A modded role: **here and now only** | `ClassD`, `(RoleTypeId)60`      |

> **The RoleTypeId of a modded role is not static.** It is lent while the server runs, changes over time, and may differ
> between the server and a client. Never write it in code or in a file, never send it in your own messages, never compare one
> side's with the other's: use the string, or the network id in a message. Only the roles of the game have a fixed RoleTypeId.

## The string

The only id a mod chooses, and the only one to write in a file. For a modded role it is `ModdedRoleAttribute.RoleModdedId`:
1 to 64 letters, digits or `_ - . :`, usually `mod:role`. For a role of the game it is `scpsl:` and the name of its
RoleTypeId: `scpsl:ClassD`, `scpsl:Scp049`. Case does not matter.

A modded role cannot take an id that starts with `scpsl:`. A number or the name alone (`ClassD`) is refused too: the game's
commands would read it as one of its roles. The name alone is not a `RoleId` either: write the prefix.

## The int

A string in every role message would cost up to 65 bytes. The server gives each role a number when it is registered and tells
the clients which string it stands for, once, with the role's sheet. A role registered again gets a new number: what a
client confirmed about the old one is then worthless. It is never the number of a `RoleTypeId`: `1` is not SCP-173's.

The game's role message starts with the RoleTypeId, in one byte. A modded role writes there a value reserved for all of them,
the **carrier**, followed by its number:

| Bytes | Content                                   |
| ----- | ----------------------------------------- |
| 1     | Carrier: `127` (`sbyte.MaxValue`)         |
| 4     | Network id                                |
| 1     | RoleTypeId lent to the role at the moment |
| …     | The game's usual spawn data               |

The carrier is 127 and not 255: `RoleTypeId` is a **signed** byte, so 255 would be read as `-1`, which is `RoleTypeId.None`.

The lent id is repeated because corpses, damage and abilities carry a bare RoleTypeId in the game's own messages: both sides
must give it the same meaning, whichever message comes first.

A client that has not confirmed the role never sees the carrier: it receives a fallback role of the game. Unmodded clients
always do.

## The RoleTypeId

The game's code only knows this one, and it has 256 values. So a modded role only **borrows** one, when a player first gets
the role. On each side, `PlayerRoleLoader.AllRoles` then maps it to the role's template. The game looks everything up there, so
`id.GetTeam()`, friendly fire or corpses need no patch.

- The server chooses the lent id and announces it; the client maps it on receipt.
- 193 ids can be lent: 60 to 126 and -127 to -2. 30 to 59 are left to the game's future roles and to
  other mods.
- When none is free, the role used the longest ago **that no player has** gives its id back. Corpses and items that remember it
  are first changed to its fallback role. The limit is on the different modded roles alive at the same time, not on the
  registered ones.

### Not static, not shared

- **Over time**: the same role may come back under another RoleTypeId, and the same RoleTypeId may be another role's a few minutes
  later, or after a restart.
- **Between the server and a client**: a client that has not confirmed the role, or an unmodded one, has the RoleTypeId of the
  fallback role where the server has the lent one. Even a client that has confirmed it changes its mapping only when the
  message arrives. The library keeps both sides in step for the game's own messages; a mod must not count on it.

`roleTypeId.IsVanilla()` tells whether a RoleTypeId is a role of the game, so whether it can be kept.

## `RoleId`

A union of the three. It converts from each of them, so every method that takes a `RoleId` takes a string, an int or a
RoleTypeId:

```csharp
ModdedRoles.Give(player, "example:ghost");
ModdedRoles.Give(player, config.Role);              // "scpsl:ClassD" works too
ModdedRoles.Give(player, RoleTypeId.Scientist);

if (hub.IsRole("example:ghost")) ...
if (hub.IsRole(RoleTypeId.ClassD)) ...

RoleId id = hub.GetRoleId();                        // the string if modded, else the RoleTypeId
config.LastRole = id.ToString();                    // "example:ghost" or "scpsl:ClassD"
if (id.TryGetTemplate(out PlayerRoleBase template))
    Logger.Info($"{template.RoleName}, {template.Team}");
```

| Member                               | Answer                                                                               |
| ------------------------------------ | ------------------------------------------------------------------------------------ |
| `TryResolve(out RoleId)`             | The form that can be stored; `false` if no role known here has this id               |
| `IsSameRole(RoleId)`                 | Do both name the same role, whatever their forms? (`Equals` also compares the forms) |
| `TryGetTemplate(out PlayerRoleBase)` | Team, name, colour, health… of the role                                              |
| `IsVanilla`                          | Is it a role of the game? Also `IsVanilla()` on a RoleTypeId                         |
| `IsModded`                           | Is it a modded role known here? Both are `false` for an unknown id                   |
| `ToString()`                         | The string for a configuration                                                       |

These work the same on the server and in a client mod; a client knows a modded role once it has built it.

With C# 15, a pattern tells the form apart, and the compiler checks that none is forgotten:

```csharp
string text = id switch
{
    string name => name,
    int networkId => $"#{networkId}",
    RoleTypeId roleTypeId => roleTypeId.ToString(),
    null => "no id",                                // default(RoleId)
};
```

With an older version, `id.TryGetValue(out string name)` does the same.

### No boxing

A `union` declared with the C# 15 keyword keeps its content in an `object`: an int or a RoleTypeId would be allocated each
time. `RoleId` is written by hand instead: a `[Union]` struct implementing `IUnion`, with one field for the string and one for
the numbers. The compiler reads it with `HasValue` and `TryGetValue`, without boxing. Only `Value`, which `IUnion` requires,
boxes a number: do not use it in code that runs often.

.NET Framework 4.8 and .NET 6 lack `UnionAttribute` and `IUnion`; the `Polyfill` package adds them to both assemblies, as
internal types. A mod that uses `RoleId` does not need the package.

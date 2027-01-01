# ScpModdedRole

New roles for SCP:SL 14.2.9, added and removed while the server runs, shared by every mod.

One file, compiled into a LabAPI plugin and into a MelonLoader mod (`Example/`):

```csharp
#if CLIENT
using System;
using Il2Cpp;
using Il2CppPlayerRoles;
#else
using PlayerRoles;
#endif
using ScpModdedRole;

namespace Ghosts;

/// <summary>A human the SCPs count as theirs, and that tesla gates ignore. Compiled into the plugin and into the client mod.</summary>
[ModdedRole("example:ghost")]
[VanillaBaseModdedRole(RoleTypeId.ClassD)]
#if CLIENT
// The interop turns the game's interfaces into classes: they are listed here instead.
[GameInterfaces(typeof(ICustomNameRole), typeof(ITeslaControllerRole))]
public class Ghost : HumanRole, IModdedRole
#else
public class Ghost : HumanRole, ICustomNameRole, ITeslaControllerRole, IModdedRole
#endif
{
#if CLIENT
    public Ghost(IntPtr pointer) : base(pointer) => ModdedRoles.RunGameConstructor(this);
#endif

    public string CustomRoleName => "Ghost";
    public override float MaxHealth => 250;
    public override Team Team => Team.SCPs;
    public bool CanActivateShock => false;
    public bool IsInIdleRange(TeslaGate gate) => false;
}
```

The plugin and the mod each call `ModdedRoles.Register<Ghost>()`: the plugin in `Enable`, the mod in `OnInitializeMelon` (Anomaly refuses
types added once connected). Both assemblies must have the same version.

What only the client needs, under `#if CLIENT` (a constant defined in the client's project):
- the `Il2Cpp` prefix of the game's namespaces;
- `[GameInterfaces(...)]`: Il2CppInterop exposes the game's interfaces as classes, so C# cannot implement them;
- the constructor: without it the fields of the game's class are not initialized.

```csharp
ModdedRoles.Give<Ghost>(player);                 // or: forceclass <player> example:ghost
ModdedRoles.Give(player, "example:ghost");       // any role, by any id: "scpsl:ClassD", RoleTypeId.ClassD…
if (player.ReferenceHub.IsRole("example:ghost")) ...
ModdedRoles.Register(new RoleDefinition { Id = "example:guard", Name = "Night Guard", Body = RoleTypeId.Scientist, Team = Team.ChaosInsurgency });
ModdedRoles.Unregister("example:guard");
```

`RoleDefinition.Id` is `required`: a plugin that creates one needs `<LangVersion>11</LangVersion>` or later.

`RoleId` holds the id of any role, of the game or modded, whatever its form: see [Doc/role-ids.md](https://github.com/warquys/ScpModdedRole/blob/main/Doc/role-ids.md).

## One class, several roles

| Call | Id | Resources |
|---|---|---|
| `Register<T>()` | `[ModdedRole]` of the class, required | attributes of the class |
| `Register<T>(new ModdedRoleAttribute("example:ghost-2"))` | the argument's | the argument's, else the class's `[VanillaBaseModdedRole]` |
| `Register<T>(new ModdedRoleAttribute("example:ghost-3"), new VanillaBaseModdedRoleAttribute(RoleTypeId.Scientist))` | the argument's | the vanilla role given |

The mod makes the same calls. In the class, `this.GetRoleModdedId()` says which role it is.

## Resources

| | Resources | A client without the class sees |
|---|---|---|
| `[ModdedRole(id, "name")]` | The role's own prefab, given on each side by `ModdedRoles.RegisterResource("name", prefab)`. Loading it (asset bundle…) is up to the mod | The fallback vanilla role |
| `[ModdedRole(id)]` + `[VanillaBaseModdedRole(RoleTypeId.X)]` | Borrowed from a vanilla role, for prototypes | A look-alike: body, team, name, colour |

## How it works

Mods and configurations name a role with a string, the network with an int, the game's memory with a `RoleTypeId` lent when
needed: [Doc/role-ids.md](https://github.com/warquys/ScpModdedRole/blob/main/Doc/role-ids.md) explains the three, the role message and the limit of 193 different roles alive.

Agreement: hello → the server sends the sheets of its roles → the client builds each one and confirms it → the server shows it. A
class whose assembly version differs from the server's is not used.

`Tools/RoleIdAudit` lists every place of the game that depends on the one-byte id: run it after each game update and compare the reports.
It also explains why `RoleTypeId` is not simply turned into an int in the client's code.

## Role classes on the client

MelonLoader's own registration attribute refuses the game's role classes; `ModdedRoles.Register` adds them to the game.
What `NativeClasses` works around in Il2CppInterop 1.6.0-ci.1191 (check it after a MelonLoader update):
- the virtual table of a game class is only filled when the game first uses the class;
- the injector refuses parent methods that use a type of a renamed assembly (`Mirror`);
- the injected class is not marked as holding references, so the garbage collector frees what its fields point to.

## Known limits

- Only human roles have been tested. A role deriving from another class may need `LentIdOf`.
- A mod that compares `RoleTypeId` with its own list of vanilla roles does not know a modded one. Exiled's `RoleExtensions.GetTeam` does
  that and gets a patch here (`ExiledTeamPatches`); others may need the same.
- The `RoleTypeId` of a modded role is not static: it changes over time and may differ between the server and a client. Never store it
  or send it; use the string (`GetRoleId().ToString()`).

## Use it in a mod

The `ScpModdedRole` package (0.0.1-beta) holds the plugin's API for `net48` and the mod's for `net6.0`:

```xml
<PackageReference Include="ScpModdedRole" Version="0.0.1-beta" ExcludeAssets="runtime" />
```

`ExcludeAssets="runtime"`: `ScpModdedRole.Server.dll` and `ScpModdedRole.dll` are installed once on the server and in the game, not with
each mod. Both projects also reference the game's assemblies, as in `Example/`, and the client's defines the constant `CLIENT`.

This is a beta: the API may change between versions, and the server and its clients must run the same one.

## Build and install

`sltest install`, of [ScpSlModdedTestFramework](https://github.com/warquys/SlTestFramework/blob/main/Doc/getting-started.md), gives the
files of the server. The client mod also needs the modded game and the Anomaly SDK. Their paths go in `ScpModdedRole.user.props` (not
in git), next to `ScpModdedRole.props`:

```xml
<Project>
  <PropertyGroup>
    <AnomalyGameRoot>D:\SCP SL client</AnomalyGameRoot>   <!-- modded game, launched once with MelonLoader -->
    <AnomalySdkRoot>D:\anomaly-sdk</AnomalySdkRoot>   <!-- contains lib\net48 and lib\net6.0 -->
  </PropertyGroup>
</Project>
```

`dotnet build ScpModdedRole.slnx -c Release` (needs the .NET 11 SDK, for C# 15, and the modded game), then
`Server/bin/Release/net48/ScpModdedRole.Server.dll` goes to `LabAPI/plugins/global` and `Client/bin/Release/net6.0/ScpModdedRole.dll` to the
game's `Mods`, next to the two DLLs of each role (`Example/Server`, `Example/Client`).

| Path | Content |
|---|---|
| `Shared/` | The attributes, `RoleId`, the prefabs and the messages (both sides) |
| `Server/`, `Client/` | The LabAPI plugin and the MelonLoader mod |
| `Example/` | `Ghost`: the shared class, the plugin and the mod |
| `Tests/` | In-game tests: the server's (`Server/`, `Roles/`) and what the real game answers (`Client/`) |
| `Tools/RoleIdAudit/` | What depends on the one-byte id |
| `Package/` | The NuGet package: `dotnet pack Package -c Release` |

The code follows `Doc/code-style.md`; the build warns about what `.editorconfig` can check.

## Testing

The tests run inside a real server with [ScpSlModdedTestFramework](https://github.com/warquys/SlTestFramework). Once its server is
installed (`sltest install`):

```powershell
dotnet test Tests/Server
$env:SLTEST_CLIENT = 1; dotnet test Tests/Server   # also asks the real modded game what it sees
```

GitHub runs the first command on each push. It has no modded game: run the second one before a release.

`SCPMODDEDROLE_VERBOSE=1`: detailed log. `SCPMODDEDROLE_MAX_IDS=3`: only three lent ids, to test recycling.

## License

[MIT](https://github.com/warquys/ScpModdedRole/blob/main/LICENSE)

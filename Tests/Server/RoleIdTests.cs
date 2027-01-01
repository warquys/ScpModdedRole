using System.Threading.Tasks;
using LabApi.Features.Wrappers;
using NUnit.Framework;
using PlayerRoles;
using SlTest;
using static ScpModdedRole.Tests.RoleChecks;
using TestContext = SlTest.TestContext;

namespace ScpModdedRole.Tests;

/// <summary>
/// One id for the roles of the game and the modded ones.
/// </summary>
public class RoleIdTests
{
    /// <summary>
    /// One id for the roles of the game and the modded ones, in any form.
    /// </summary>
    [Test, InGame]
    public async Task HasOneMeaningInEveryForm()
    {
        Player player = Game.Test.Target;
        ModdedRoleInfo guard = ModdedRoles.Register(new RoleDefinition { Id = GuardId, Name = "Night Guard" });
        RoleId networkId = guard.NetworkId;
        try
        {
            Game.Test.Check(
                "a modded role is given by its network id",
                ModdedRoles.Give(player, networkId) && HasRole(player, GuardId),
                $"{player.ReferenceHub.GetRoleId()}");
            RoleId lentId = player.Role;
            RoleId roleId = player.ReferenceHub.GetRoleId();
            Game.Test.Check(
                "the three forms name the same modded role",
                lentId.IsSameRole(GuardId)
                    && networkId.IsSameRole(lentId)
                    && player.ReferenceHub.IsRole(GuardId.ToUpperInvariant())
                    && !player.ReferenceHub.IsRole(RoleTypeId.Tutorial));
            Game.Test.Check(
                "a lent id is not a role of the game",
                !player.Role.IsVanilla()
                    && !roleId.IsVanilla
                    && roleId.IsModded
                    && RoleTypeId.Scientist.IsVanilla()
                    && !((RoleTypeId)59).IsVanilla());
            Game.Test.Check(
                "what can be stored is the string",
                Describe(roleId) == $"string {GuardId}" && lentId.ToString() == GuardId,
                Describe(roleId));
            Game.Test.Check(
                "a pattern sees the form",
                Describe(networkId) == $"int {guard.NetworkId}"
                    && Describe(lentId) == $"RoleTypeId {(int)player.Role}"
                    && Describe(default) == "nothing");
            Game.Test.Check(
                "the template of a modded role",
                networkId.TryGetTemplate(out PlayerRoleBase moddedTemplate) && moddedTemplate == guard.Template);

            Game.Test.Check(
                "a role of the game is given by its name or its RoleTypeId",
                ModdedRoles.Give(player, "SCPSL:scientist")
                    && player.Role == RoleTypeId.Scientist
                    && ModdedRoles.Give(player, RoleTypeId.ClassD)
                    && player.Role == RoleTypeId.ClassD);
            roleId = player.ReferenceHub.GetRoleId();
            Game.Test.Check(
                "a role of the game is a RoleTypeId, written as its name",
                Describe(roleId) == $"RoleTypeId {(int)RoleTypeId.ClassD}"
                    && roleId.ToString() == "scpsl:ClassD"
                    && roleId.IsSameRole("scpsl:classd")
                    && roleId.IsVanilla
                    && !roleId.IsModded
                    && roleId.TryGetTemplate(out PlayerRoleBase vanillaTemplate)
                    && vanillaTemplate.RoleTypeId == RoleTypeId.ClassD);
            TestContext.Ra($"forceclass {player.PlayerId} scpsl:Scientist");
            await TestContext.WaitUntil(() => player.Role == RoleTypeId.Scientist, 3f);
            Game.Test.Check("forceclass takes the string of a role of the game", player.Role == RoleTypeId.Scientist);
            ModdedRoles.Give(player, RoleTypeId.ClassD);
            Game.Test.Check(
                "an unknown id is refused",
                !ModdedRoles.Give(player, "tests:nothing")
                    && !ModdedRoles.Give(player, "Scientist")
                    && !ModdedRoles.Give(player, int.MaxValue)
                    && !ModdedRoles.Give(player, default(RoleId))
                    && player.Role == RoleTypeId.ClassD);
        }
        finally
        {
            ModdedRoles.Unregister(GuardId);
        }

        ModdedRoles.Register(new RoleDefinition { Id = GuardId, Name = "Night Guard" });
        bool isOldNumberDead = !networkId.TryResolve(out _);
        bool isStringAlive = ModdedRoles.TryGet(GuardId, out _);
        ModdedRoles.Unregister(GuardId);
        Game.Test.Check("registered again: the string is still valid, the old number is not", isOldNumberDead && isStringAlive);
    }

    private static string Describe(RoleId id) => id switch
    {
        string name => $"string {name}",
        int networkId => $"int {networkId}",
        RoleTypeId roleTypeId => $"RoleTypeId {(int)roleTypeId}",
        null => "nothing",
    };
}

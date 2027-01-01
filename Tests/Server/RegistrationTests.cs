using System;
using System.Linq;
using System.Threading.Tasks;
using LabApi.Features.Wrappers;
using NUnit.Framework;
using PlayerRoles;
using SlTest;
using UnityEngine;
using static ScpModdedRole.Tests.RoleChecks;
using TestContext = SlTest.TestContext;

namespace ScpModdedRole.Tests;

/// <summary>
/// Roles added and removed while the server runs.
/// </summary>
public class RegistrationTests
{
    /// <summary>
    /// Roles added and removed during the round, with no class.
    /// </summary>
    [Test, InGame]
    public async Task RoleMadeOfDataIsAddedAndRemoved()
    {
        Player player = Game.Test.Target;
        try
        {
            ModdedRoleInfo guard = ModdedRoles.Register(new RoleDefinition
            {
                Id = GuardId,
                Name = "Night Guard",
                Body = RoleTypeId.Scientist,
                Team = Team.ChaosInsurgency,
                Color = Color.cyan,
                MaxHealth = 333,
            });
            // Right away: the client cannot have built it yet.
            bool isGiven = ModdedRoles.Give(player, GuardId);
            Game.Test.Check(
                "a role made of data, added now",
                isGiven
                    && player.RoleBase.RoleName == "Night Guard"
                    && player.Team == Team.ChaosInsurgency
                    && player.MaxHealth == 333
                    && player.Role.GetTeam() == Team.ChaosInsurgency,
                $"{player.RoleBase.RoleName}, {player.Team}, {player.MaxHealth}");
            await AskModded(player, guard, NoClass, "client: a role it has no class for");
            CheckIdRules(guard);

            Vector3 position = player.Position;
            player.AddItem(ItemType.Coin);
            RoleTypeId lentId = player.Role;
            ModdedRoles.Unregister(GuardId);
            await new WaitForSeconds(0.3f);
            Game.Test.Check(
                "removed: its players keep their place and items as the fallback role",
                player.Role == RoleTypeId.Scientist
                    && Vector3.Distance(position, player.Position) < 1f
                    && player.Items.Any(item => item.Type == ItemType.Coin),
                $"{player.Role}");
            Game.Test.Check(
                "removed: nothing left",
                !ModdedRoles.TryGet(GuardId, out _)
                    && !PlayerRoleLoader.AllRoles.ContainsKey(lentId)
                    && !ModdedRoles.Give(player, GuardId));
            await AskVanilla(player, RoleTypeId.Scientist, "client: the fallback role");

            ModdedRoleInfo secondLife = ModdedRoles.Register(new RoleDefinition
            {
                Id = GuardId,
                Name = "Second Life",
                Body = RoleTypeId.ClassD,
            });
            ModdedRoles.Give(player, GuardId);
            await AskModded(player, secondLife, NoClass, "client: the same id again, with another role");
            Game.Test.Check(
                "the same id again",
                player.RoleBase.RoleName == "Second Life" && player.Team == Team.ClassD);
        }
        finally
        {
            ModdedRoles.Unregister(GuardId);
        }
    }

    /// <summary>
    /// A role with its own prefab, and one class registered several times.
    /// </summary>
    [Test, InGame]
    public async Task OneClassManyRoles()
    {
        Player player = Game.Test.Target;
        Game.Test.Check("an unknown resource is refused", Throws<ArgumentException>(() => ModdedRoles.Register<OwnBody>()));
        Game.Test.Check(
            "a class without [ModdedRole] is refused",
            Throws<ArgumentException>(() => ModdedRoles.Register<Unmarked>()));
        Game.Test.Check(
            "a role without resources is refused",
            Throws<ArgumentException>(() => ModdedRoles.Register<OwnBody>(new ModdedRoleAttribute(OwnBody.UnknownId))));

        // Stands for a prefab loaded by a mod.
        RoleTypeId.Scientist.TryGetRoleTemplate(out HumanRole prefab);
        ModdedRoles.RegisterResource(OwnBody.Resource, prefab.gameObject);
        if (TestContext.RealClient(out Player client)) await Game.Test.AskResult(client, "resource", OwnBody.Resource);
        try
        {
            ModdedRoleInfo ownPrefab = ModdedRoles.Register<OwnBody>();
            bool isGiven = ModdedRoles.Give<OwnBody>(player);
            Game.Test.Check(
                "the role uses the prefab",
                isGiven && player.RoleBase is OwnBody && player.Team == Team.Scientists && player.MaxHealth == 77,
                $"{player.RoleBase.GetType().Name}, {player.Team}, {player.MaxHealth}");
            await AskModded(player, ownPrefab, nameof(OwnBody), "client: a role with its own prefab");

            ModdedRoleInfo vanillaBase = ModdedRoles.Register<OwnBody>(
                new ModdedRoleAttribute(OwnBody.VanillaId),
                new VanillaBaseModdedRoleAttribute(RoleTypeId.ClassD));
            isGiven = ModdedRoles.Give(player, OwnBody.VanillaId);
            Game.Test.Check(
                "the same class under another id, on a vanilla base",
                isGiven
                    && player.RoleBase is OwnBody
                    && player.Team == Team.ClassD
                    && player.RoleBase.RoleName == "Own Body vanilla"
                    && ownPrefab.Name == "Own Body own",
                $"{player.RoleBase.RoleName}, {player.Team}; the first is {ownPrefab.Name}");
            await AskModded(
                player,
                vanillaBase,
                nameof(OwnBody),
                "client: the same class under another id");

            ModdedRoles.Register<OwnBody>(new ModdedRoleAttribute(OwnBody.UnknownId, OwnBody.Resource));
            ModdedRoles.Give(player, OwnBody.UnknownId);
            // Nothing to wait for: the client must not confirm it.
            await new WaitForSeconds(1f);
            await AskVanilla(
                player,
                RoleTypeId.Tutorial,
                "client: without the class, a role with its own prefab is its fallback");

            ModdedRoleInfo lookAlike = ModdedRoles.Register<OwnBody>(
                new ModdedRoleAttribute(OwnBody.UnknownVanillaId),
                new VanillaBaseModdedRoleAttribute(RoleTypeId.ClassD));
            ModdedRoles.Give(player, OwnBody.UnknownVanillaId);
            await AskModded(
                player,
                lookAlike,
                NoClass,
                "client: without the class, a role on a vanilla base is a look-alike");
        }
        finally
        {
            ModdedRoles.UnregisterAll(typeof(OwnBody).Assembly);
        }
        Game.Test.Check("all removed", ModdedRoles.All.All(info => info.Type != typeof(OwnBody)));
    }

    private static void CheckIdRules(ModdedRoleInfo guard)
    {
        string[] invalidIds = [null, "", "1234", "ClassD", "scp049", "scpsl:guard", "night guard"];
        Game.Test.Check("an id is unique", IsRefused(GuardId) && IsRefused(GhostId));
        Game.Test.Check(
            "an id cannot be empty, a number, a role of the game or two words",
            invalidIds.All(IsRefused));
        Game.Test.Check("case does not matter", FindRole(GuardId.ToUpperInvariant()) == guard);
    }

    private static bool IsRefused(string id)
        => Throws<ArgumentException>(() => ModdedRoles.Register(new RoleDefinition { Id = id }));
}

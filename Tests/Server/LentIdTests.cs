using System;
using System.Linq;
using System.Threading.Tasks;
using LabApi.Features.Wrappers;
using NUnit.Framework;
using PlayerRoles;
using PlayerRoles.Ragdolls;
using SlTest;
using UnityEngine;
using static ScpModdedRole.Tests.RoleChecks;

namespace ScpModdedRole.Tests;

/// <summary>
/// The RoleTypeIds lent to the modded roles.
/// </summary>
public class LentIdTests
{
    private const int MaxLentIds = 3;
    private const int RoleChangePairs = 40;

    /// <summary>
    /// With only 3 ids, a long round goes through many roles.
    /// </summary>
    [Test, InGame]
    public async Task AreRecycled()
    {
        int previousMax = LentIds.Max;
        string[] ids = Enumerable.Range(1, 6).Select(number => $"tests:role-{number}").ToArray();
        Player first = Game.Test.Target;
        Player second = Game.Test.Plain;
        Player third = Game.Test.SpawnDummy("Third");
        Player fourth = Game.Test.SpawnDummy("Fourth");
        try
        {
            foreach (ModdedRoleInfo info in LentIds.All.Values.ToList())
                LentIds.Release(info);
            LentIds.Max = MaxLentIds;
            foreach (string id in ids)
            {
                ModdedRoles.Register(new RoleDefinition
                {
                    Id = id,
                    Name = $"Role {id.Last()}",
                    Body = RoleTypeId.ClassD,
                    Team = Team.SCPs,
                });
            }
            Game.Test.Check("a registered role uses no id", ModdedRoles.All.All(info => info.LentId == null));

            ModdedRoles.Give(first, ids[0]);
            await new WaitForSeconds(0.3f);
            RoleTypeId recycledId = first.Role;
            Pickup pickup = first.DropItem(first.AddItem(ItemType.Coin));
            Game.Test.Check("the dropped item remembers the role", pickup.Base.PreviousOwner.Role == recycledId);
            await Game.Test.Kill(first);
            BasicRagdoll corpse = Game.Test.Corpse;
            Assert.That(corpse != null, "no corpse");

            ModdedRoles.Give(second, ids[1]);
            ModdedRoles.Give(third, ids[2]);
            Game.Test.Check(
                "three ids are lent",
                LentIds.All.Count == MaxLentIds
                    && FindRole(ids[0]).LentId == recycledId
                    && corpse.Info.RoleType == recycledId);
            Game.Test.Check(
                "a fourth role takes the id of the one nobody has any more",
                ModdedRoles.Give(fourth, ids[3]) && fourth.Role == recycledId && FindRole(ids[0]).LentId == null,
                $"{(int)fourth.Role}, {(int)recycledId}");
            Game.Test.Check(
                "the old corpse and item no longer claim to be the new role",
                corpse.Info.RoleType == RoleTypeId.ClassD && pickup.Base.PreviousOwner.Role == RoleTypeId.ClassD,
                $"{corpse.Info.RoleType}, {pickup.Base.PreviousOwner.Role}");
            await AskModded(
                fourth,
                FindRole(ids[3]),
                NoClass,
                "client: the new role under the recycled id");
            await Game.Test.AskCorpse(corpse, RoleTypeId.ClassD, "client: the old corpse is still there");

            first.SetRole(RoleTypeId.ClassD);
            bool isRefused = Throws<InvalidOperationException>(() => ModdedRoles.Give(first, ids[4]));
            Game.Test.Check(
                "three different roles alive: a fourth is refused, nobody loses theirs",
                isRefused && HasRole(second, ids[1]) && HasRole(third, ids[2]) && HasRole(fourth, ids[3]));
            Game.Test.Check(
                "the same role again needs no other id",
                ModdedRoles.Give(first, ids[3]) && first.Role == fourth.Role);

            fourth.SetRole(RoleTypeId.ClassD);
            for (int i = 0; i < RoleChangePairs; i++)
            {
                ModdedRoles.Give(first, ids[1]);
                second.SetRole(RoleTypeId.ClassD);
                ModdedRoles.Give(second, ids[4 + i % 2]);
            }
            Game.Test.Check(
                "eighty role changes later",
                LentIds.All.Count <= MaxLentIds
                    && HasRole(first, ids[1])
                    && HasRole(second, ids[5])
                    && second.Role == FindRole(ids[5]).LentId);
            await AskModded(
                second,
                FindRole(ids[5]),
                NoClass,
                "client: right role after eighty changes");
        }
        finally
        {
            LentIds.Max = previousMax;
            foreach (string id in ids)
                ModdedRoles.Unregister(id);
        }
    }
}

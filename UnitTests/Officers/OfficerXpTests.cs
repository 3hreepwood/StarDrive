using System.Reflection;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Fleets;
using Ship_Game.Officers;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Officers;

/// <summary>
/// A fleet's admiral gains a share of the experience its ships earn for kills, and more when the fleet leaves a battle
/// it fought for at least ten seconds, more again for a battle in a system with one of the empire's planets. Ranks
/// follow experience, with at most as many admirals at ranks 4 and 5 as Globals allows. Ships in a fleet earn
/// experience faster by its admiral's rank, the bonus worked out when the admiral or the rank changes.
/// </summary>
[TestClass]
public class OfficerXpTests : StarDriveTest
{
    const string Warship = "Terran-Prototype";
    readonly Planet Home;

    public OfficerXpTests()
    {
        LoadStarterShips(Warship);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        Home = AddHomeWorldToEmpire(new Vector2(400_000f), Player);
        AddHomeWorldToEmpire(new Vector2(-400_000f), Enemy);
        UState.P.EnableOfficers = true;
    }

    OfficerSettings G => ResourceManager.OfficerSettings;

    // a fleet of one warship, led by the empire's first admiral
    (Fleet Fleet, Ship Ship, Officer Admiral) LedFleet(Vector2 at)
    {
        Fleet fleet = Player.CreateFleet(1, null);
        Ship ship = SpawnShip(Warship, Player, at);
        ship.Level = 5; // a kill's experience stays below its next level, so it can be read back whole
        fleet.AddShip(ship);
        fleet.Update(FixedSimTime.Zero);
        EmpireOfficers.UpdateTurn(Player);
        Assert.IsNotNull(fleet.Admiral, "setup: the fleet has the admiral");
        return (fleet, ship, fleet.Admiral);
    }

    Ship Victim() => SpawnShip(Warship, Enemy, new Vector2(-200_000f));

    [TestMethod]
    public void AFleetsAdmiralGainsAShareOfItsShipsKillExperience()
    {
        (Fleet fleet, Ship ship, Officer admiral) = LedFleet(new Vector2(0f, 900_000f));
        Ship victim = Victim();
        float worth = victim.ExperienceShipIsWorth();
        ship.AddKill(victim);
        fleet.Update(FixedSimTime.Zero);
        AssertEqual(0.01f, worth * G.AdmiralKillXpShare, admiral.Experience);
    }

    [TestMethod]
    public void AShipInAnAdmiralsFleetEarnsExperienceFasterByTheAdmiralsRank()
    {
        (Fleet fleet, Ship ship, Officer admiral) = LedFleet(new Vector2(0f, 900_000f));
        admiral.Rank = 3;
        EmpireOfficers.RefreshBonus(fleet);
        AssertEqual(0.3f, fleet.OfficerXpBonus, "+10% per rank");

        Ship victim = Victim();
        float worth = victim.ExperienceShipIsWorth();
        ship.AddKill(victim);
        AssertEqual(0.01f, worth * (1f + Player.data.ExperienceMod + 0.3f), ship.Experience, "the ship's kill is worth 30% more");
    }

    [TestMethod]
    public void AFleetThatLetsItsAdmiralGoGivesNoBonus()
    {
        (Fleet fleet, _, _) = LedFleet(new Vector2(0f, 900_000f));
        Assert.IsTrue(fleet.OfficerXpBonus > 0f, "setup");
        EmpireOfficers.Release(fleet);
        AssertEqual(0f, fleet.OfficerXpBonus);
    }

    [TestMethod]
    public void TheAdmiralGainsExperienceWhenTheFleetLeavesABattleItFoughtAWhile()
    {
        (Fleet fleet, Ship ship, Officer admiral) = LedFleet(new Vector2(0f, 900_000f));
        ship.InCombat = true;
        fleet.Update(new FixedSimTime(5f));
        ship.InCombat = false;
        fleet.Update(FixedSimTime.Zero);
        AssertEqual(0f, admiral.Experience, "five seconds of fighting is not a battle");

        ship.InCombat = true;
        fleet.Update(new FixedSimTime(11f));
        ship.InCombat = false;
        fleet.Update(FixedSimTime.Zero);
        AssertEqual(G.AdmiralBattleXp, admiral.Experience, "a battle survived");
    }

    [TestMethod]
    public void ABattleInASystemWithOurPlanetGivesMore()
    {
        (Fleet fleet, Ship ship, Officer admiral) = LedFleet(Home.Position + new Vector2(5000f, 0f));
        ship.System = Home.System; // the fleet fights in the home system
        ship.InCombat = true;
        fleet.Update(new FixedSimTime(11f));
        ship.InCombat = false;
        fleet.Update(FixedSimTime.Zero);
        AssertEqual(G.AdmiralBattleXp + G.AdmiralDefenseXp, admiral.Experience);
    }

    [TestMethod]
    public void RanksFollowTheRankFilesExperienceWithItsCapsOnTheTopRanks()
    {
        AssertEqual(8, EmpireOfficers.MaxRank, "eight ranks in the base game's rank file");
        AdmiralRank[] ranks = ResourceManager.AdmiralRanks.Ranks;
        for (int rank = 2; rank <= EmpireOfficers.MaxRank; ++rank)
            AssertEqual(ranks[rank - 1].Xp, EmpireOfficers.RankXp(rank), $"rank {rank}'s experience from the file");
        CollectionAssert.AreEqual(new[] { 0, 0, 0, 0, 0, 2, 1, 1 }, ranks.Select(r => r.Cap).ToArray(), "caps on the top three ranks");

        (Fleet first, _, Officer admiral) = LedFleet(new Vector2(0f, 900_000f));
        EmpireOfficers.AddFleetXp(first, EmpireOfficers.RankXp(2));
        AssertEqual(2, admiral.Rank, "rank 2 at its experience");
        AssertEqual(0.2f, first.OfficerXpBonus, "and the fleet's bonus rises with it");
        EmpireOfficers.AddFleetXp(first, EmpireOfficers.RankXp(5));
        AssertEqual(5, admiral.Rank, "ranks 3 to 5 have no cap");
        EmpireOfficers.AddFleetXp(first, EmpireOfficers.RankXp(8));
        AssertEqual(8, admiral.Rank, "up to the top rank, 8");
        AssertEqual(0.8f, first.OfficerXpBonus, "+10% per rank: +80% at rank 8");

        int[] expected = { 7, 6, 6, 5 }; // rank 8 holds 1, rank 7 holds 1, rank 6 holds 2
        for (int i = 0; i < expected.Length; ++i)
        {
            Fleet fleet = Player.CreateFleet(2 + i, null);
            fleet.Admiral = Player.Officers.Recruit(Player);
            EmpireOfficers.AddFleetXp(fleet, EmpireOfficers.RankXp(8));
            AssertEqual(expected[i], fleet.Admiral.Rank, $"admiral {i + 2}: the higher ranks are full");
        }
    }

    [TestMethod]
    public void AModsOwnRankFileSetsTheRankCountTheExperienceAndTheCaps()
    {
        FieldInfo file = typeof(ResourceManager).GetField("AdmiralRankFile", BindingFlags.Static | BindingFlags.NonPublic)!;
        object was = file.GetValue(null);
        try
        {
            file.SetValue(null, new AdmiralRankFile
            {
                Ranks = new[] { new AdmiralRank { NameId = 5478, Xp = 0f }, new AdmiralRank { NameId = 5479, Xp = 10f },
                                new AdmiralRank { NameId = 5480, Xp = 20f, Cap = 1 } },
            });
            AssertEqual(3, EmpireOfficers.MaxRank, "three ranks");
            AssertEqual("Rear Admiral", EmpireOfficers.RankName(3), "named by the file");
            (Fleet first, _, Officer admiral) = LedFleet(new Vector2(0f, 900_000f));
            EmpireOfficers.AddFleetXp(first, 1000f);
            AssertEqual(3, admiral.Rank, "no higher than the file's top rank");
            Fleet second = Player.CreateFleet(2, null);
            second.Admiral = Player.Officers.Recruit(Player);
            EmpireOfficers.AddFleetXp(second, 1000f);
            AssertEqual(2, second.Admiral.Rank, "the top rank's cap of 1 is full");
        }
        finally
        {
            file.SetValue(null, was);
        }
    }
}

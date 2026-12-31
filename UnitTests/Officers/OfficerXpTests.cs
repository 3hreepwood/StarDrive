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

    GamePlayGlobals G => GlobalStats.Defaults;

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
        AssertEqual(G.AdmiralBattleXp + G.AdmiralDefenceXp, admiral.Experience);
    }

    [TestMethod]
    public void RanksFollowExperienceWithAtMostAsManyAdmiralsAtTheTopRanksAsGlobalsAllows()
    {
        int cap8 = G.MaxAdmiralsRank8, cap9 = G.MaxAdmiralsRank9, cap10 = G.MaxAdmiralsRank10;
        try
        {
            G.MaxAdmiralsRank8 = 1;
            G.MaxAdmiralsRank9 = 1;
            G.MaxAdmiralsRank10 = 1;
            (Fleet first, _, Officer admiral) = LedFleet(new Vector2(0f, 900_000f));
            EmpireOfficers.AddFleetXp(first, G.AdmiralRank2Xp);
            AssertEqual(2, admiral.Rank, "rank 2 at its experience");
            AssertEqual(0.2f, first.OfficerXpBonus, "and the fleet's bonus rises with it");

            for (int rank = 2; rank <= EmpireOfficers.MaxRank; ++rank) // each rank's experience from Globals
                AssertEqual((float)typeof(GamePlayGlobals).GetField($"AdmiralRank{rank}Xp")!.GetValue(G), EmpireOfficers.RankXp(rank), $"rank {rank}");
            EmpireOfficers.AddFleetXp(first, G.AdmiralRank7Xp);
            AssertEqual(7, admiral.Rank, "ranks 3 to 7 have no cap");
            EmpireOfficers.AddFleetXp(first, G.AdmiralRank10Xp);
            AssertEqual(10, admiral.Rank, "up to rank 10");
            AssertEqual(1f, first.OfficerXpBonus, "+10% per rank: +100% at rank 10");

            Fleet second = Player.CreateFleet(2, null);
            second.Admiral = Player.Officers.Recruit(Player);
            EmpireOfficers.AddFleetXp(second, G.AdmiralRank10Xp);
            AssertEqual(9, second.Admiral.Rank, "rank 10 is full, so rank 9");

            Fleet third = Player.CreateFleet(3, null);
            third.Admiral = Player.Officers.Recruit(Player);
            EmpireOfficers.AddFleetXp(third, G.AdmiralRank10Xp);
            AssertEqual(8, third.Admiral.Rank, "with rank 9 full too, rank 8");

            Fleet fourth = Player.CreateFleet(4, null);
            fourth.Admiral = Player.Officers.Recruit(Player);
            EmpireOfficers.AddFleetXp(fourth, G.AdmiralRank10Xp);
            AssertEqual(7, fourth.Admiral.Rank, "and with rank 8 full, rank 7");
        }
        finally
        {
            G.MaxAdmiralsRank8 = cap8;
            G.MaxAdmiralsRank9 = cap9;
            G.MaxAdmiralsRank10 = cap10;
        }
    }
}

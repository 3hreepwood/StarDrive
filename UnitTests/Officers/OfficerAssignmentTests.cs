using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.AI.Tasks;
using Ship_Game.Fleets;
using Ship_Game.Officers;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Officers;

/// <summary>
/// The same rule for the player and the AI: the best free admirals go to the most important fleets (a fleet on a task
/// first, then the stronger), and a free admiral at least a rank above the admiral of a fleet takes it
/// over once that admiral has led it AdmiralSwapCooldownTurns, unless the player locked that admiral. When a flagship is
/// destroyed or captured its admiral is away AdmiralLostTurns and the next free admiral takes the fleet at once; a
/// flagship scrapped or refitted leaves its fleet first and takes no admiral with it.
/// </summary>
[TestClass]
public class OfficerAssignmentTests : StarDriveTest
{
    const string Warship = "Terran-Prototype";
    const string SmallWarship = "Corsair";

    public OfficerAssignmentTests()
    {
        LoadStarterShips(Warship, SmallWarship);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        AddHomeWorldToEmpire(new Vector2(400_000f), Player);
        AddHomeWorldToEmpire(new Vector2(-400_000f), Enemy);
        UState.P.EnableOfficers = true;
    }

    OfficerSettings G => ResourceManager.OfficerSettings;

    Fleet PlayerFleet(int key, int ships)
    {
        Fleet fleet = Player.CreateFleet(key, null);
        for (int i = 0; i < ships; ++i)
            fleet.AddShip(SpawnShip(Warship, Player, new Vector2(20_000f * key, 1000f * i)));
        fleet.Update(FixedSimTime.Zero);
        return fleet;
    }

    [TestMethod]
    public void AfterAFleetChangesTheAdmiralsAreGivenOutAtMostOnceASecond()
    {
        PlayerFleet(1, 1);
        Admirals(1, 1);
        EmpireOfficers.UpdateStep(Player, 1f); // given out: the next change waits a second
        Fleet second = PlayerFleet(2, 1);
        EmpireOfficers.UpdateStep(Player, 0.5f);
        Assert.IsNull(second.Admiral, "half a second later: not yet");
        EmpireOfficers.UpdateStep(Player, 0.6f);
        Assert.IsNotNull(second.Admiral, "a second on: the free admiral takes it");
    }

    [TestMethod]
    public void ALostFlagshipsFleetGetsTheNextAdmiralAtOnce()
    {
        Fleet fleet = PlayerFleet(1, 2);
        Admirals(1, 1);
        EmpireOfficers.UpdateStep(Player, 1f);
        Officer first = fleet.Admiral;
        Assert.IsNotNull(first, "setup");
        fleet.CommandShip.InstantKill();
        fleet.Update(FixedSimTime.Zero);
        EmpireOfficers.UpdateStep(Player, 0f); // no time has passed
        Assert.IsNotNull(fleet.Admiral, "the next admiral takes the fleet on the next step, not a second later");
        Assert.AreNotSame(first, fleet.Admiral);
    }

    [TestMethod]
    public void AnAdmiralMovesAtOnceToAClearlyMoreImportantFleetWithoutOne()
    {
        Fleet small = PlayerFleet(1, 1);
        Officer admiral = Admirals(1)[0];
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(admiral, small.Admiral, "setup");

        Fleet big = PlayerFleet(2, 3); // formed now: the admiral took the small fleet this very turn
        EmpireOfficers.UpdateStep(Player, 1f);
        Assert.AreSame(admiral, big.Admiral, "it replaces nobody, so it does not wait for the swap cooldown");
        Assert.IsNull(small.Admiral);
    }

    [TestMethod]
    public void AnAdmiralStaysForAFleetOnlySlightlyMoreImportant()
    {
        Fleet first = PlayerFleet(1, 5);
        Officer admiral = Admirals(1)[0];
        EmpireOfficers.UpdateTurn(Player);
        Fleet second = PlayerFleet(2, 6); // a fifth stronger: more important, but under AdmiralMoveImportanceMargin
        EmpireOfficers.UpdateStep(Player, 1f);
        Assert.AreSame(admiral, first.Admiral, "it does not go back and forth between fleets of about the same strength");
        Assert.IsNull(second.Admiral);
    }

    [TestMethod]
    public void ALockedAdmiralDoesNotMoveToAMoreImportantFleet()
    {
        Fleet small = PlayerFleet(1, 1);
        Officer admiral = Admirals(1)[0];
        EmpireOfficers.UpdateTurn(Player);
        EmpireOfficers.SetLocked(small, true);
        Fleet big = PlayerFleet(2, 3);
        EmpireOfficers.UpdateStep(Player, 1f);
        Assert.AreSame(admiral, small.Admiral);
        Assert.IsNull(big.Admiral);
    }

    [TestMethod]
    public void SeatedAdmiralsTradePlacesSoTheHigherRankLeadsTheMoreImportantFleet()
    {
        Fleet second = PlayerFleet(1, 2);
        Officer[] a = Admirals(3, 1);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(a[0], second.Admiral, "setup: rank 3 takes the only fleet");
        Turns(5);
        Fleet first = PlayerFleet(2, 4); // more important, and the free rank 1 takes it, five turns later
        EmpireOfficers.UpdateStep(Player, 1f);
        Assert.AreSame(a[1], first.Admiral, "setup: rank 1 leads the more important fleet");

        Turns(G.AdmiralSwapCooldownTurns - 5);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(a[1], first.Admiral, "rank 3's cooldown is over, rank 1's is not: no trade yet");
        Turns(5);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(a[0], first.Admiral, "rank 3 to the more important fleet");
        Assert.AreSame(a[1], second.Admiral, "rank 1 to the other");
    }

    [TestMethod]
    public void TheSwapCooldownCountsGameTurnsOnTheRealTurnClock()
    {
        PlayerFleet(1, 2);
        Officer admiral = Admirals(1)[0];
        UState.Paused = false; // empires take their turns only while the game runs
        UState.Events.Disabled = true; // as other full-sim tests: a random meteor shower needs an empire this universe lacks
        // the game's own sim steps, which move the star date on at each of the player's turns
        RunFullSimWhile((60.0, true), () => admiral.AssignedAt == 0f);
        float seated = UState.StarDate;
        AssertEqual(seated, admiral.AssignedAt, "seated at the turn's star date");
        AssertEqual(G.AdmiralSwapCooldownTurns, EmpireOfficers.SwapCooldownLeft(admiral, UState.StarDate), "the whole cooldown");

        for (int turn = 1; turn <= 3; ++turn)
        {
            float before = UState.StarDate;
            RunFullSimWhile((60.0, true), () => UState.StarDate == before);
            AssertEqual(G.AdmiralSwapCooldownTurns - turn, EmpireOfficers.SwapCooldownLeft(admiral, UState.StarDate), $"one less each turn ({turn})");
        }
    }

    [TestMethod]
    public void TheLargestWarshipLeadsAlsoWhenItJoinsAfterASmallerOne()
    {
        Fleet fleet = Player.CreateFleet(1, null);
        Ship small = SpawnShip(SmallWarship, Player, new Vector2(20_000f, 0f));
        fleet.AddShip(small);
        fleet.Update(FixedSimTime.Zero);
        Assert.AreSame(small, fleet.CommandShip, "setup: the only ship leads");
        Officer admiral = Admirals(1)[0];
        EmpireOfficers.UpdateTurn(Player);

        Ship big = SpawnShip(Warship, Player, new Vector2(20_000f, 2000f));
        Assert.IsTrue(big.SurfaceArea > small.SurfaceArea, "setup: a larger warship");
        fleet.AddShip(big);
        fleet.Update(FixedSimTime.Zero);
        Assert.AreSame(big, fleet.CommandShip, "the larger warship that joined leads");
        fleet.Update(FixedSimTime.Zero);
        Assert.AreSame(big, fleet.AdmiralShip, "and the admiral, out of combat, moves aboard it");
    }

    // the empire's admirals, of these ranks, all free: none is given a fleet before the others are made
    Officer[] Admirals(params int[] ranks)
    {
        Player.Officers = new EmpireOfficers();
        var all = new Officer[ranks.Length];
        for (int i = 0; i < ranks.Length; ++i)
        {
            all[i] = Player.Officers.Recruit(Player);
            all[i].Rank = ranks[i];
        }
        return all;
    }

    void Turns(int turns) => UState.StarDate += turns * 0.1f;

    [TestMethod]
    public void TheHigherRankLeadsTheMoreImportantFleet()
    {
        Fleet small = PlayerFleet(1, 1);
        Fleet big = PlayerFleet(2, 3);
        Officer[] a = Admirals(1, 3);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(a[1], big.Admiral, "rank 3 leads the strongest fleet");
        Assert.AreSame(a[0], small.Admiral, "rank 1 the other");
        AssertEqual(1, big.OfficerImportanceRank, "the debug page reads the fleet's place");
    }

    [TestMethod]
    public void AFleetOnATaskComesBeforeAStrongerOneWithout()
    {
        Fleet onTask = PlayerFleet(1, 1);
        Fleet big = PlayerFleet(2, 3);
        onTask.FleetTask = new MilitaryTask(AddDummyPlanet(new Vector2(200_000f)), Player, MilitaryTaskImportance.Normal);
        Admirals(1);
        EmpireOfficers.UpdateTurn(Player);
        Assert.IsNotNull(onTask.Admiral, "the only admiral goes to the fleet on a task");
        Assert.IsNull(big.Admiral);
    }

    [TestMethod]
    public void AFreeAdmiralOfAHigherRankTakesOverOnceTheCooldownHasPassed()
    {
        Fleet fleet = PlayerFleet(1, 2);
        Officer first = Admirals(1)[0];
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(first, fleet.Admiral, "setup");

        Officer better = Player.Officers.Recruit(Player);
        better.Rank = 3;
        Turns(G.AdmiralSwapCooldownTurns - 1);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(first, fleet.Admiral, "within the cooldown the admiral stays");

        Turns(1);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(better, fleet.Admiral, "after it, the higher rank takes over");
        AssertEqual(0.3f, fleet.OfficerXpBonus, "with its bonus");
    }

    [TestMethod]
    public void AFreeAdmiralOfTheSameRankTakesNothingOneRankAboveTakesOver()
    {
        Fleet fleet = PlayerFleet(1, 2);
        Officer first = Admirals(1)[0];
        EmpireOfficers.UpdateTurn(Player);
        Officer other = Player.Officers.Recruit(Player);
        AssertEqual(first.Rank, other.Rank, "setup: the same rank");
        Turns(G.AdmiralSwapCooldownTurns);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(first, fleet.Admiral, "the same rank takes nothing");

        other.Rank = first.Rank + 1;
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(other, fleet.Admiral, "one rank above takes over: the gap is fixed at a rank");
    }

    [TestMethod]
    public void ALockedAdmiralIsNeverMovedAutomatically()
    {
        Fleet fleet = PlayerFleet(1, 2);
        Officer first = Admirals(1)[0];
        EmpireOfficers.UpdateTurn(Player);
        EmpireOfficers.SetLocked(fleet, true);

        Officer better = Player.Officers.Recruit(Player);
        better.Rank = 5;
        Turns(G.AdmiralSwapCooldownTurns);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(first, fleet.Admiral, "a locked admiral is not swapped");

        EmpireOfficers.Release(fleet); // as a split or a merge does
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(first, fleet.Admiral, "and stays through a split or merge");

        EmpireOfficers.SetLocked(fleet, false);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(better, fleet.Admiral, "unlocked, it can be swapped");
        Assert.IsFalse(first.Locked);
    }

    [TestMethod]
    public void ADisbandedFleetLetsItsLockedAdmiralGo()
    {
        Fleet fleet = PlayerFleet(1, 2);
        Officer first = Admirals(1)[0];
        EmpireOfficers.UpdateTurn(Player);
        EmpireOfficers.SetLocked(fleet, true);
        fleet.Reset(fleeIfOutmatched: false);
        Assert.IsNull(fleet.Admiral);
        Assert.IsFalse(first.Locked, "a lock is to one fleet");
    }

    // the fleet's admiral loses its flagship by this; the second admiral is free
    (Fleet Fleet, Officer Lost, Officer Next) LoseTheFlagship(System.Action<Ship, Fleet> lose)
    {
        Fleet fleet = PlayerFleet(1, 2);
        Officer[] a = Admirals(2, 1);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(a[0], fleet.Admiral, "setup: rank 2 leads");
        Ship flagship = fleet.CommandShip;
        Assert.IsNotNull(flagship, "setup: the fleet has a flagship");
        lose(flagship, fleet);
        fleet.Update(FixedSimTime.Zero);
        EmpireOfficers.UpdateStep(Player, 1f); // the next sim step
        return (fleet, a[0], a[1]);
    }

    [TestMethod]
    public void TheAwayTimeCountsGameTurnsOnTheRealTurnClock()
    {
        Fleet fleet = PlayerFleet(1, 2);
        Officer admiral = Admirals(1)[0];
        UState.Paused = false; // empires take their turns only while the game runs
        UState.Events.Disabled = true; // as other full-sim tests: a random meteor shower needs an empire this universe lacks
        RunFullSimWhile((60.0, true), () => fleet.Admiral == null);
        fleet.CommandShip.InstantKill();
        RunFullSimWhile((60.0, true), () => admiral.AwayUntil == 0f);
        float lost = UState.StarDate;
        RecordLine lostLine = admiral.RecordCopy().Last(l => l.TextId == (int)GameText.RecFlagshipLost);
        AssertEqual(G.AdmiralLostTurns.ToString(), lostLine.Args[3], "its record tells how long it is away");

        // the game's own sim steps until it is back: AdmiralLostTurns of the player's turns, not more
        int turns = 0;
        while (admiral.AwayUntil > 0f)
        {
            float before = UState.StarDate;
            RunFullSimWhile((60.0, true), () => UState.StarDate == before);
            Assert.IsTrue(++turns <= G.AdmiralLostTurns, $"still away after {turns} turns (lost at {lost}, now {UState.StarDate})");
        }
        AssertEqual(G.AdmiralLostTurns, turns, "back after exactly AdmiralLostTurns turns");
        Assert.AreSame(admiral, fleet.Admiral, "and leads its fleet again");
    }

    [TestMethod]
    public void ADestroyedFlagshipSendsTheAdmiralAwayAndTheNextFreeOneTakesTheFleetAtOnce()
    {
        (Fleet fleet, Officer lost, Officer next) = LoseTheFlagship((ship, _) => ship.InstantKill());
        Assert.AreSame(next, fleet.Admiral, "the next free admiral takes the fleet on the next sim step");
        Assert.IsFalse(EmpireOfficers.IsAvailable(lost, UState.StarDate), "the admiral of the lost flagship is away");

        Turns(G.AdmiralLostTurns);
        Assert.IsTrue(EmpireOfficers.IsAvailable(lost, UState.StarDate), "and back after AdmiralLostTurns");
    }

    [TestMethod]
    public void AFleetWithNoFreeAdmiralGetsTheAwayOneBackOnTheStepItReturns()
    {
        Fleet fleet = PlayerFleet(1, 2);
        Officer only = Admirals(1)[0];
        EmpireOfficers.UpdateTurn(Player);
        fleet.CommandShip.InstantKill();
        fleet.Update(FixedSimTime.Zero);
        EmpireOfficers.UpdateStep(Player, 1f);
        Assert.IsNull(fleet.Admiral, "no admiral is free, so the fleet has none");

        Turns(G.AdmiralLostTurns - 1);
        EmpireOfficers.UpdateStep(Player, 1f);
        Assert.IsNull(fleet.Admiral, "the admiral is still away");
        Turns(1);
        EmpireOfficers.UpdateStep(Player, 1f);
        Assert.AreSame(only, fleet.Admiral, "back, it takes the fleet on that sim step, not a turn later");
    }

    [TestMethod]
    public void AFlagshipRemovedFromTheUniverseBeforeTheFleetsUpdateIsLostToo()
    {
        (Fleet fleet, Officer lost, _) = LoseTheFlagship((ship, _) =>
        {
            ship.InstantKill();
            ship.RemoveFromPoolAndFleet(clearOrders: false); // as the removal of a dead ship does
        });
        Assert.IsFalse(EmpireOfficers.IsAvailable(lost, UState.StarDate));
        Assert.AreNotSame(lost, fleet.Admiral);
    }

    [TestMethod]
    public void ACapturedFlagshipSendsTheAdmiralAway()
    {
        (Fleet fleet, Officer lost, Officer next) = LoseTheFlagship((ship, _) =>
        {
            ship.LoyaltyChangeFromBoarding(Enemy, addNotification: false);
            RunObjectsSim(TestSimStep);
            Assert.AreSame(Enemy, ship.Loyalty, "setup: boarded");
        });
        Assert.IsFalse(EmpireOfficers.IsAvailable(lost, UState.StarDate));
        Assert.AreSame(next, fleet.Admiral);
    }

    // the led fleet of two warships, its admiral aboard the flagship, and the other ship
    (Fleet Fleet, Officer Admiral, Ship Flagship, Ship Other) LedFleetOfTwo()
    {
        Fleet fleet = PlayerFleet(1, 2);
        Officer admiral = Admirals(2)[0];
        EmpireOfficers.UpdateTurn(Player);
        Ship flagship = fleet.CommandShip;
        Assert.AreSame(flagship, fleet.AdmiralShip, "setup: the admiral is aboard the flagship");
        return (fleet, admiral, flagship, fleet.Ships.Find(s => s != flagship));
    }

    bool Away(Officer admiral) => !EmpireOfficers.IsAvailable(admiral, UState.StarDate);

    [TestMethod]
    public void AFlagshipTumblingToItsDeathSendsTheAdmiralAway()
    {
        (Fleet fleet, Officer admiral, Ship flagship, _) = LedFleetOfTwo();
        flagship.Dying = true; // hit, tumbling, still in the universe
        fleet.Update(FixedSimTime.Zero);
        Assert.IsTrue(Away(admiral));
    }

    [TestMethod]
    public void AFlagshipThatTurnsAwayMidFightAndIsThenDestroyedStillSendsTheAdmiralAway()
    {
        (Fleet fleet, Officer admiral, Ship flagship, Ship other) = LedFleetOfTwo();
        flagship.InCombat = true;
        flagship.AI.ChangeAIState(AIState.Resupply); // can no longer lead: the fleet picks another flagship
        fleet.Update(FixedSimTime.Zero);
        fleet.Update(FixedSimTime.Zero);
        Assert.AreSame(other, fleet.CommandShip, "setup: the fleet leads from the other ship");
        Assert.AreSame(flagship, fleet.AdmiralShip, "the admiral stays aboard the ship that is fighting");

        flagship.InstantKill();
        fleet.Update(FixedSimTime.Zero);
        Assert.IsTrue(Away(admiral), "the first loss counts, though the fleet had picked another flagship");
    }

    [TestMethod]
    public void OutOfCombatTheAdmiralMovesToTheNewFlagshipAndTheOldOnesFateIsNotTheirs()
    {
        (Fleet fleet, Officer admiral, Ship flagship, Ship other) = LedFleetOfTwo();
        flagship.AI.ChangeAIState(AIState.Resupply); // leaves to resupply, not fighting
        fleet.Update(FixedSimTime.Zero);
        fleet.Update(FixedSimTime.Zero);
        Assert.AreSame(other, fleet.AdmiralShip, "the admiral moved to the new flagship");
        flagship.InstantKill();
        fleet.Update(FixedSimTime.Zero);
        Assert.IsFalse(Away(admiral));
        Assert.AreSame(admiral, fleet.Admiral);
    }

    [TestMethod]
    public void AWholeFleetDestroyedAtOnceSendsTheAdmiralAway()
    {
        (Fleet fleet, Officer admiral, Ship flagship, Ship other) = LedFleetOfTwo();
        flagship.InstantKill();
        other.InstantKill();
        EmpireOfficers.UpdateTurn(Player); // the admirals are given out before the fleet's next update
        Assert.IsTrue(Away(admiral), "not sent to the pool as a fleet with no warship left");
    }

    [TestMethod]
    public void AWholeFleetRemovedAndDisbandedAtOnceSendsTheAdmiralAway()
    {
        (Fleet fleet, Officer admiral, Ship flagship, Ship other) = LedFleetOfTwo();
        foreach (Ship ship in new[] { other, flagship })
        {
            ship.InstantKill();
            ship.RemoveFromPoolAndFleet(clearOrders: false); // as their removal from the universe does
        }
        fleet.Reset(fleeIfOutmatched: false);
        Assert.IsTrue(Away(admiral));
    }

    [TestMethod]
    public void AFlagshipThatBecomesADerelictSendsTheAdmiralAway()
    {
        // real ships, not test ships, which never roll for a derelict
        Fleet fleet = Player.CreateFleet(1, null);
        for (int i = 0; i < 2; ++i)
            fleet.AddShip(Ship.CreateShipAtPoint(UState, Warship, Player, new Vector2(20_000f, 1000f * i)));
        RunObjectsSim(TestSimStep);
        fleet.Update(FixedSimTime.Zero);
        Officer admiral = Admirals(2)[0];
        EmpireOfficers.UpdateTurn(Player);
        Ship flagship = fleet.AdmiralShip;
        Assert.IsNotNull(flagship, "setup: the admiral is aboard the flagship");
        Assert.IsTrue(flagship.CanBecomeDerelict, "setup");
        // the debug switch DebugDieAsDerelict sets, so the death leaves a drifting derelict whatever this small universe's cap
        System.Reflection.FieldInfo debug = typeof(Ship).GetField("DebugDerelict", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        debug.SetValue(flagship, System.Enum.ToObject(debug.FieldType, 1)); // Drifting
        flagship.Die(null, cleanupOnly: false);
        Assert.IsTrue(flagship.RolledADerelict, "setup: left a derelict");
        fleet.Update(FixedSimTime.Zero);
        Assert.IsTrue(Away(admiral));
        RecordLine line = admiral.RecordCopy().Last();
        AssertEqual((int)GameText.RecFlagshipLost, line.TextId, "its record tells the flagship was lost");
        StringAssert.Contains(line.Words(), Localizer.Token(GameText.FlagshipBecameDerelict));
    }

    [TestMethod]
    public void DisbandingAFleetWithNoLossFreesTheAdmiralWithoutPenalty()
    {
        (Fleet fleet, Officer admiral, _, _) = LedFleetOfTwo();
        fleet.Reset(fleeIfOutmatched: false);
        Assert.IsFalse(Away(admiral));
        AssertEqual(string.Format(Localizer.Token(GameText.RecLeftFleet), fleet.Name, Localizer.Token(GameText.ReasonFleetDisbanded)),
                    admiral.RecordCopy().Last().Words());
    }

    [TestMethod]
    public void ANewlySeatedAdmiralStartsTheFullSwapCooldown()
    {
        Fleet first = PlayerFleet(1, 2);
        Officer admiral = Admirals(2)[0];
        EmpireOfficers.UpdateTurn(Player);
        Turns(7);
        first.Reset(fleeIfOutmatched: false);
        Fleet second = PlayerFleet(2, 2);
        EmpireOfficers.UpdateStep(Player, 1f);
        Assert.AreSame(admiral, second.Admiral, "setup: the admiral takes the other fleet");
        AssertEqual(G.AdmiralSwapCooldownTurns, EmpireOfficers.SwapCooldownLeft(admiral, UState.StarDate), "the whole cooldown");
        AssertEqual(string.Format(Localizer.Token(GameText.RecTookFleet), second.Name), admiral.RecordCopy().Last().Words());
    }

    [TestMethod]
    public void TheEventLogKeepsTheLatestEvents()
    {
        (Fleet fleet, _, _, _) = LedFleetOfTwo();
        for (int i = 0; i < EmpireOfficers.MaxEvents + 5; ++i)
            EmpireOfficers.Note(Player, $"event {i}");
        string[] events = Player.Officers.RecentEvents();
        AssertEqual(EmpireOfficers.MaxEvents, events.Length);
        StringAssert.EndsWith(events[^1], $"event {EmpireOfficers.MaxEvents + 4}");
    }

    [TestMethod]
    public void AFlagshipThatLeavesTheFleetToBeScrappedTakesNoAdmiralWithIt()
    {
        (_, Officer admiral, _) = LoseTheFlagship((ship, _) =>
        {
            ship.RemoveFromPoolAndFleet(clearOrders: false); // leaves its fleet first, as scrapping does
            ship.QueueTotalRemoval(); // then is gone, with no fleet update between (scrapped with no planet to go to)
        });
        Assert.IsTrue(EmpireOfficers.IsAvailable(admiral, UState.StarDate), "the admiral was not on a lost flagship");
    }
}

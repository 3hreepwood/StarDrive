using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.AI.Tasks;
using Ship_Game.Fleets;
using Ship_Game.Officers;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Officers;

/// <summary>
/// With the Admirals rule on, every empire starts with an admiral, and once a turn its free admirals go to
/// its strongest fleets that can have them: a fleet led by a warship, and for the AI one kept between tasks. A fleet
/// split, merged or disbanded sends its officers back to the pool. With officers on, a warship leads a fleet before a
/// larger troop ship. The officers survive a save and load, and an empire that joins another hands them on.
/// </summary>
[TestClass]
public class OfficerTests : StarDriveTest
{
    const string Warship = "Terran-Prototype";
    const string TroopShip = "Proton Troopship  Mk1";
    const string BigTroopShip = "Neutron Troopship Mk1";
    const string SmallWarship = "Corsair";
    const string Carrier = "TEST_Heavy Carrier mk1";

    public OfficerTests()
    {
        LoadStarterShips(Warship, TroopShip, BigTroopShip, SmallWarship, Carrier);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        AddHomeWorldToEmpire(new Vector2(-400_000f), Enemy);
        AddHomeWorldToEmpire(new Vector2(400_000f), Player);
    }

    void OfficersOn() => UState.P.EnableOfficers = true;

    Fleet PlayerFleet(int key, params string[] designs)
    {
        Fleet fleet = Player.CreateFleet(key, null);
        for (int i = 0; i < designs.Length; ++i)
            fleet.AddShip(SpawnShip(designs[i], Player, new Vector2(1000f * key, 1000f * i)));
        fleet.Update(FixedSimTime.Zero);
        return fleet;
    }

    Fleet AIFleet(bool kept, int count)
    {
        var task = new MilitaryTask(AddDummyPlanet(new Vector2(300_000f)), Enemy, MilitaryTaskImportance.Normal);
        var ships = new Array<Ship>();
        for (int i = 0; i < count; ++i)
            ships.Add(SpawnShip(Warship, Enemy, new Vector2(-300_000f, 1000f * i)));
        typeof(MilitaryTask).GetMethod("CreateFleet", BindingFlags.Instance | BindingFlags.NonPublic, null,
                                       new[] { typeof(Array<Ship>), typeof(string) }, null)!.Invoke(task, new object[] { ships, "Test Fleet" });
        Fleet fleet = task.Fleet;
        if (kept)
            task.EndTask();
        else
            fleet.FleetTask = null; // a temporary force with its task gone counts toward no cap
        fleet.Update(FixedSimTime.Zero);
        return fleet;
    }

    [TestMethod]
    public void WithTheRuleOffNoEmpireHasOfficers()
    {
        Fleet fleet = PlayerFleet(1, Warship);
        EmpireOfficers.UpdateTurn(Player);
        EmpireOfficers.UpdateTurn(Enemy);
        Assert.IsNull(Player.Officers);
        Assert.IsNull(Enemy.Officers);
        Assert.IsNull(fleet.Admiral);
    }

    [TestMethod]
    public void EveryEmpireStartsWithOneNamedAdmiral()
    {
        OfficersOn();
        EmpireOfficers.UpdateTurn(Player);
        EmpireOfficers.UpdateTurn(Enemy);
        foreach (Empire empire in new[] { Player, Enemy })
        {
            AssertEqual(1, empire.Officers.All.Count, $"{empire.Name} has one officer");
            Assert.IsFalse(string.IsNullOrEmpty(empire.Officers.All[0].Name), "with a name");
        }
    }

    [TestMethod]
    public void TheAdmiralLeadsTheStrongestFleetLedByAWarship()
    {
        OfficersOn();
        Fleet troops = PlayerFleet(1, TroopShip, TroopShip, TroopShip);
        Assert.IsTrue(troops.Ships.All(s => !EmpireOfficers.IsWarship(s)),
                      $"setup: no warship in the fleet: {string.Join(", ", troops.Ships.Select(s => $"{s.Name} {s.DesignRole} {s.DesignRoleType}"))}");
        EmpireOfficers.UpdateTurn(Player);
        Assert.IsNull(troops.Admiral, "a fleet with no warship has no officers, though the admiral is free");

        Fleet small = PlayerFleet(2, Warship);
        Fleet big = PlayerFleet(3, Warship, Warship);
        EmpireOfficers.UpdateTurn(Player);
        Assert.IsNull(small.Admiral);
        Assert.AreSame(Player.Officers.All[0], big.Admiral, "the admiral leads the strongest fleet");
    }

    [TestMethod]
    public void AFleetOfCarriersHasOfficers()
    {
        OfficersOn();
        Fleet carriers = PlayerFleet(1, Carrier);
        Assert.AreEqual(RoleType.WarSupport, carriers.Ships[0].DesignRoleType, "setup: a carrier is war support, not a warship");
        EmpireOfficers.UpdateTurn(Player);
        Assert.IsNotNull(carriers.Admiral, "a carrier fights, so its fleet has officers");
    }

    [TestMethod]
    public void TheAILeadsAKeptFleetButNotATemporaryForce()
    {
        OfficersOn();
        Fleet temporary = AIFleet(kept: false, count: 3);
        EmpireOfficers.UpdateTurn(Enemy);
        Assert.IsNull(temporary.Admiral, "a force broken up after its task has no officers");

        Fleet kept = AIFleet(kept: true, count: 1);
        EmpireOfficers.UpdateTurn(Enemy);
        Assert.AreSame(Enemy.Officers.All[0], kept.Admiral, "a fleet kept between tasks has, though it is weaker");
    }

    [TestMethod]
    public void ADisbandedFleetsAdmiralGoesToAnotherFleet()
    {
        OfficersOn();
        Fleet first = PlayerFleet(1, Warship, Warship);
        Fleet second = PlayerFleet(2, Warship);
        EmpireOfficers.UpdateTurn(Player);
        Assert.IsNotNull(first.Admiral, "setup: the stronger fleet has the admiral");

        first.Reset(fleeIfOutmatched: false);
        Assert.IsNull(first.Admiral, "a disbanded fleet sends its admiral back to the pool");
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(Player.Officers.All[0], second.Admiral, "and the next turn it leads another fleet");
    }

    [TestMethod]
    public void ShipsMovedBetweenFleetsSendBothFleetsOfficersToThePool()
    {
        OfficersOn();
        Fleet from = PlayerFleet(1, Warship, Warship);
        Fleet to = PlayerFleet(2, Warship);
        EmpireOfficers.UpdateTurn(Player);
        Assert.IsNotNull(from.Admiral, "setup");

        typeof(Ship_Game.UniverseScreen).GetMethod("AddShipsToFleet", BindingFlags.Instance | BindingFlags.NonPublic)!
                                        .Invoke(Universe, new object[] { to, new[] { from.Ships[0] } });
        Assert.IsNull(from.Admiral, "the fleet that lost a ship to another fleet");
        Assert.IsNull(to.Admiral, "and the fleet that took it in");
    }

    // the empire's fleet update, which runs every sim step
    [TestMethod]
    public void AFleetMadeWithTheFleetKeysGetsItsAdmiralWithoutWaitingForATurn()
    {
        OfficersOn();
        EmpireOfficers.UpdateTurn(Player); // the empire's first turn, before the fleet is made
        AssertEqual(1, Player.Officers.All.Count, "setup: the first admiral, in the pool");

        Ship[] ships = { SpawnShip(Warship, Player, Vector2.Zero), SpawnShip(Warship, Player, new Vector2(0f, 1000f)) };
        var fleet = (Fleet)typeof(Ship_Game.UniverseScreen).GetMethod("CreateNewFleet", BindingFlags.Instance | BindingFlags.NonPublic,
                        null, new[] { typeof(int), typeof(System.Collections.Generic.IReadOnlyList<Ship>) }, null)!
                        .Invoke(Universe, new object[] { 1, ships });
        EmpireOfficers.UpdateStep(Player, 1f); // within a second of game time
        Assert.AreSame(Player.Officers.All[0], fleet.Admiral, "it gets the admiral within a second, not a turn later");
    }

    [TestMethod]
    public void AnOfficersNameComesFromTheNamesFileOfItsRacesShipType()
    {
        string shipType = Player.data.Traits.ShipType;
        try
        {
            Player.data.Traits.ShipType = "Cordrazine";
            Assert.AreEqual("NameGenerators/spynames_Cordrazine.txt", EmpireOfficers.NameFile(Player), "the race's spy names, as its spies have");
            Player.data.Traits.ShipType = "ZzNoNamesFile";
            Assert.AreEqual("NameGenerators/spynames_Humans.txt", EmpireOfficers.NameFile(Player), "else the base game's human spy names");
        }
        finally
        {
            Player.data.Traits.ShipType = shipType;
        }
    }

    [TestMethod]
    public void ADefeatedEmpireGetsNoNewAdmiral()
    {
        OfficersOn();
        EmpireOfficers.UpdateTurn(Enemy);
        Enemy.SetAsDefeated();
        Assert.IsNull(Enemy.Officers, "setup: its officers are gone");
        EmpireOfficers.UpdateStep(Enemy, 1f);
        EmpireOfficers.UpdateTurn(Enemy);
        Assert.IsNull(Enemy.Officers, "and its fleets' update makes it no new one");
    }

    [TestMethod]
    public void AShipJoiningFromNoFleetKeepsTheOfficers()
    {
        OfficersOn();
        Fleet fleet = PlayerFleet(1, Warship);
        EmpireOfficers.UpdateTurn(Player);
        Assert.IsNotNull(fleet.Admiral, "setup");

        typeof(Ship_Game.UniverseScreen).GetMethod("AddShipsToFleet", BindingFlags.Instance | BindingFlags.NonPublic)!
                                        .Invoke(Universe, new object[] { fleet, new[] { SpawnShip(Warship, Player, Vector2.Zero) } });
        Assert.IsNotNull(fleet.Admiral);
    }

    [TestMethod]
    public void AnAIMergeOrSplitSendsTheOfficersToThePool()
    {
        OfficersOn();
        Fleet weaker = AIFleet(kept: true, count: 1);
        Fleet stronger = AIFleet(kept: true, count: 2);
        EmpireOfficers.UpdateTurn(Enemy);
        Assert.IsNotNull(stronger.Admiral, "setup");

        typeof(Fleet).GetMethod("JoinInto", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(weaker, new object[] { stronger });
        Assert.IsNull(stronger.Admiral, "the fleet another one merged into");
    }

    [TestMethod]
    public void WithOfficersOnAWarshipLeadsTheFleetBeforeALargerTroopShip()
    {
        Fleet fleet = PlayerFleet(1, SmallWarship, BigTroopShip);
        Ship warship = fleet.Ships.First(s => s.Name == SmallWarship);
        Ship troops = fleet.Ships.First(s => s.Name == BigTroopShip);
        Assert.IsTrue(troops.SurfaceArea > warship.SurfaceArea, "setup: the troop ship is the larger");
        Assert.AreSame(troops, fleet.CommandShip, "setup: with officers off the largest ship leads");

        OfficersOn();
        fleet.Update(FixedSimTime.Zero);
        Assert.AreSame(warship, fleet.CommandShip);
    }

    [TestMethod]
    public void TheAdmiralStaysWhileTheWarshipFlagshipIsAwayResupplying()
    {
        OfficersOn();
        Fleet fleet = PlayerFleet(1, SmallWarship, BigTroopShip);
        EmpireOfficers.UpdateTurn(Player);
        Assert.IsNotNull(fleet.Admiral, "setup");

        Ship warship = fleet.Ships.First(s => s.Name == SmallWarship);
        warship.AI.State = Ship_Game.AI.AIState.Resupply;
        fleet.Update(FixedSimTime.Zero);
        Assert.AreNotSame(warship, fleet.CommandShip, "setup: the troop ship leads while the warship resupplies");
        EmpireOfficers.UpdateTurn(Player);
        Assert.IsNotNull(fleet.Admiral, "a new flagship does not take the officers away");
    }

    [TestMethod]
    public void TheOfficersSurviveASaveAndLoad()
    {
        AssertAFleetAndItsAdmiralSurviveASaveAndLoad(officersOn: true);
    }

    [TestMethod]
    public void AFleetSurvivesASaveAndLoadWithOfficersOff()
    {
        AssertAFleetAndItsAdmiralSurviveASaveAndLoad(officersOn: false);
    }

    // ships made as in play, not test ships, which a load sets up after the fleets that hold them
    void AssertAFleetAndItsAdmiralSurviveASaveAndLoad(bool officersOn)
    {
        UState.P.EnableOfficers = officersOn;
        var ships = new Ship[2];
        for (int i = 0; i < ships.Length; ++i)
            ships[i] = Ship.CreateShipAtPoint(UState, Warship, Player, new Vector2(1000f, 1000f * i));
        RunObjectsSim(TestSimStep);
        var fleet = (Fleet)typeof(Ship_Game.UniverseScreen).GetMethod("CreateNewFleet", BindingFlags.Instance | BindingFlags.NonPublic,
                        null, new[] { typeof(int), typeof(System.Collections.Generic.IReadOnlyList<Ship>) }, null)!
                        .Invoke(Universe, new object[] { 1, ships }); // as the fleet keys make it
        EmpireOfficers.UpdateTurn(Player);
        if (officersOn)
            Assert.IsNotNull(fleet.Admiral, "setup: the fleet has the admiral");
        string name = fleet.Admiral?.Name;
        UState.StarDate = 1001f; // a game past its first turn loads without a capital
        if (officersOn)
        {
            fleet.Admiral.Locked = true; // locked by the player
            fleet.Admiral.AssignedAt = 1000.5f;
            fleet.Admiral.Perks.Add("FocusedFire"); // its rank 1 perk
            Officer second = Player.Officers.Recruit(Player);
            second.AwayUntil = 1003f; // a second admiral, away after losing a flagship
            second.HeldBy = Enemy; // a prisoner of the enemy
            second.FleetsLed = 3; second.Battles = 7; second.ShipsDestroyed = 21; second.FlagshipsLost = 2; second.TimesCaptured = 1; // its record
            second.Traits.Add(new Trait { PerkId = "ShieldsUp", From = "Kirk" }); // a trait learned as a cadet
            second.TrainedUnder = "Archer"; // the admiral it served under as a cadet
            second.NemesisId = 77; second.NemesisName = "Kor"; second.NemesisEmpire = Enemy; // its nemesis
            second.NicknameText = (int)GameText.NicknameWall; second.NicknameSystem = "Vega"; second.NicknameScore = 321f; // its nickname
            Assert.IsTrue(fleet.ChooseFlagship(ships[1]), "setup: the second ship chosen as flagship");
            second.PerkChoiceSince = 1000.7f; // and asked to choose its perk
            second.Held = true; // held in the pool by the player
            second.AddRecord(new RecordLine(1000.8f, GameText.RecPerkTaken, new[] { RecordLine.Perk("FocusedFire") })); // its service record
            second.Temperament = Temperament.Methodical;
            ships[0].VeteranCrewsGiven = true;
            Cadet aboard = Player.Officers.NewCadet(Player); // a cadet on the second ship's flank, so the perks reach it
            aboard.Temperament = Temperament.Cautious;
            Assert.IsTrue(EmpireOfficers.AssignCadet(Player, aboard, fleet, fleet.FlankOf(ships[1]), byPlayer: true), "setup: the cadet boards");
            aboard.Level = 3;
            aboard.Experience = 350f;
            Cadet held = Player.Officers.NewCadet(Player);
            held.Traits.Add(new Trait { PerkId = "FocusedFire", From = "Picard" }); // a trait it learned before
            held.AddRecord(new RecordLine(1000.9f, GameText.RecCadetRank, new[] { RecordLine.CadetRank(2) }));
            held.Held = true;
            Player.Officers.CadetProgress = 0.5f;
        }

        SavedGame save = Universe.Save("UnitTest.Officers", throwOnError: true);
        Ship_Game.UniverseScreen loaded = LoadSave(save.SaveFile);
        Empire player = loaded.UState.Player;
        Fleet after = player.GetFleetOrNull(1);
        Assert.IsNotNull(after, "the fleet is there after the load");
        AssertEqual(2, after.Ships.Count, "with its ships");
        Assert.IsTrue(after.Ships.All(s => s.Fleet == after), "which know their fleet");
        Assert.AreEqual(officersOn, loaded.UState.P.EnableOfficers, "the rule is saved");
        if (!officersOn)
            return;

        AssertEqual(2, player.Officers.All.Count);
        Assert.AreEqual(name, after.Admiral?.Name, "the fleet keeps its admiral, without waiting for a turn");
        Assert.IsTrue(after.Admiral.Locked, "still locked by the player");
        AssertEqual(1000.5f, after.Admiral.AssignedAt, "with the date it took the fleet");
        AssertEqual(1003f, player.Officers.All[1].AwayUntil, "and the other admiral still away");
        AssertEqual(Enemy.Name, player.Officers.All[1].HeldBy?.Name, "a prisoner of the same empire");
        AssertEqual(ships[1].Id, after.ChosenFlagship?.Id ?? 0, "the chosen flagship is saved");
        Officer second2 = player.Officers.All[1];
        CollectionAssert.AreEqual(new[] { 3, 7, 21, 2, 1 },
                                  new[] { second2.FleetsLed, second2.Battles, second2.ShipsDestroyed, second2.FlagshipsLost, second2.TimesCaptured },
                                  "the record's numbers are saved");
        AssertEqual("ShieldsUp Kirk", string.Join(" ", second2.Traits.Select(t => $"{t.PerkId} {t.From}")), "an admiral's traits are saved");
        AssertEqual(string.Format(Localizer.Token(GameText.NicknameWall), "Vega"), second2.Nickname, "its nickname is saved");
        AssertEqual(321f, second2.NicknameScore, "with the win's score");
        AssertEqual("Archer", second2.TrainedUnder, "who it trained under is saved");
        AssertEqual($"77 Kor {Enemy.Name}", $"{second2.NemesisId} {second2.NemesisName} {second2.NemesisEmpire?.Name}", "its nemesis is saved");
        AssertEqual("FocusedFire Picard", string.Join(" ", player.Officers.Cadets.SelectMany(c => c.Traits).Select(t => $"{t.PerkId} {t.From}")),
                    "and a cadet's");
        Assert.AreSame(player.Officers.All[0], after.Admiral, "the same officer as in the pool");
        CollectionAssert.AreEqual(new[] { "FocusedFire" }, after.Admiral.Perks.ToArray(), "its perks are saved");
        AssertEqual(1000.7f, player.Officers.All[1].PerkChoiceSince, "and the other's choice waiting");
        Assert.IsTrue(player.Officers.All[1].Held, "held in the pool by the player");
        AssertEqual(Temperament.Methodical, player.Officers.All[1].Temperament, "temperaments are saved");
        AssertEqual(2, player.Officers.Cadets.Count, "the cadets are saved");
        Cadet cadet = player.Officers.Cadets[0];
        Assert.AreSame(after, cadet.Fleet, "the cadet still with its fleet");
        Assert.IsTrue(after.Ships.ContainsRef(cadet.Ship), "aboard its ship");
        AssertEqual(3, cadet.Level, "at its level");
        Assert.IsTrue(cadet.Locked, "locked by the player");
        Assert.IsTrue(player.Officers.Cadets[1].Held, "and the other held in the pool");
        AssertEqual(350f, cadet.Experience);
        AssertEqual(Temperament.Cautious, cadet.Temperament);
        Assert.IsTrue(player.Officers.Cadets[1].InPool, "and the other in the pool");
        CollectionAssert.AreEqual(new[] { "1000.9  " + string.Format(Localizer.Token(GameText.RecCadetRank), EmpireOfficers.CadetRankName(2)) },
                                  player.Officers.Cadets[1].RecordCopy().Select(l => l.Sentence()).ToArray(), "with its record");
        AssertEqual(0.5f, player.Officers.CadetProgress,
                    "the training's progress is saved");
        CollectionAssert.AreEqual(new[] { "1000.8  " + string.Format(Localizer.Token(GameText.RecPerkTaken), AdmiralPerks.Find("FocusedFire").Name) },
                                  player.Officers.All[1].RecordCopy().Select(l => l.Sentence()).ToArray(), "its service record is saved, the perk by its name");
        Assert.IsTrue(after.Admiral.RecordCopy().Any(line => line.Words() == string.Format(Localizer.Token(GameText.RecTookFleet), after.Name)),
                      "and the first admiral's");
        AssertEqual(1, after.Ships.Count(s => s.VeteranCrewsGiven), "a ship keeps that Veteran crews gave it its level");
        EmpireOfficers.UpdateStep(player, 1f);
        AssertEqual(EmpireOfficers.RankBonus(after.Admiral), after.OfficerXpBonus, "its ships' experience bonus is worked out again on the first step");
        Assert.IsTrue(after.Ships.All(s => s.OfficerBonus is { Damage: 0.1f }), "and its ships take the perks' bonus again");

        // two turns of play after the load
        for (int step = 0; step < 2 * 60 * loaded.UState.P.TurnTimer; ++step)
        {
            loaded.UState.Objects.Update(TestSimStep);
            foreach (Empire e in loaded.UState.Empires)
                e.Update(loaded.UState, TestSimStep);
        }
        AssertEqual(2, after.Ships.Count, "the fleet keeps its ships as the game runs");
        Assert.AreSame(player.Officers.All[0], after.Admiral, "and its admiral");
    }

    [TestMethod]
    public void AfterAMergeTheCappedRanksKeepTheirCapsTheLeastExperiencedSteppingDown()
    {
        OfficersOn();
        EmpireOfficers.UpdateTurn(Player);
        EmpireOfficers.UpdateTurn(Enemy);
        int top = EmpireOfficers.MaxRank;
        Assert.AreEqual(1, EmpireOfficers.RankCap(top), "setup: one holder of the top rank");
        Officer ours = Player.Officers.All[0], theirs = Enemy.Officers.All[0];
        ours.Rank = top;
        ours.Experience = 5000f;
        theirs.Rank = top;
        theirs.Experience = 4000f;
        theirs.Perks.Add("FocusedFire");

        Player.AbsorbEmpire(Enemy);
        AssertEqual(top, ours.Rank, "the more experienced keeps the top rank");
        AssertEqual(top - 1, theirs.Rank, "the other steps down to the highest rank with room");
        AssertEqual(4000f, theirs.Experience, "its experience kept");
        CollectionAssert.Contains(theirs.Perks.ToArray(), "FocusedFire", "and its perks");
        for (int rank = 2; rank <= top; ++rank)
            Assert.IsTrue(Player.Officers.All.Count(o => o.Rank == rank) <= EmpireOfficers.RankCap(rank), $"rank {rank} within its cap");
    }

    [TestMethod]
    public void AnAdmiralAboveTheTopRankIsTheTopRankOnlyWithRoom()
    {
        OfficersOn();
        EmpireOfficers.UpdateTurn(Player);
        Officer holder = Player.Officers.All[0];
        holder.Rank = EmpireOfficers.MaxRank;
        holder.Experience = 9000f;
        Officer saved = Player.Officers.Recruit(Player);
        saved.Rank = EmpireOfficers.MaxRank + 2; // saved with a longer rank list
        saved.Experience = 100f;
        EmpireOfficers.FleetChanged(Player);
        EmpireOfficers.UpdateStep(Player, 1f);
        AssertEqual(EmpireOfficers.MaxRank, holder.Rank);
        AssertEqual(EmpireOfficers.MaxRank - 1, saved.Rank, "the top rank is full: the highest rank with room");
    }

    [TestMethod]
    public void AMergeKeepsTheNemesisLinksToTheJoiningEmpiresAdmirals()
    {
        OfficersOn();
        CreateThirdMajorEmpire();
        EmpireOfficers.UpdateTurn(Player);
        EmpireOfficers.UpdateTurn(Enemy);
        EmpireOfficers.UpdateTurn(ThirdMajor);
        Officer theirs = Enemy.Officers.All[0], watcher = ThirdMajor.Officers.All[0];
        watcher.NemesisId = theirs.Id;
        watcher.NemesisEmpire = Enemy;
        watcher.NemesisName = theirs.Name;

        Player.AbsorbEmpire(Enemy);
        Assert.AreSame(Player, watcher.NemesisEmpire, "the nemesis now serves the empire it joined");
        AssertEqual(theirs.Id, watcher.NemesisId, "under its new id");
    }

    [TestMethod]
    public void PiratesAndMinorFactionsHaveNoOfficers()
    {
        OfficersOn();
        CreateAMinorFaction("Corsairs");
        Assert.IsTrue(Faction.IsFaction && Faction.WeArePirates, "setup: the pirates");
        EmpireOfficers.UpdateTurn(Faction);
        EmpireOfficers.UpdateStep(Faction, 1f);
        Assert.IsNull(Faction.Officers, "no admirals, no cadets, nothing saved for them");
        Assert.IsFalse(EmpireOfficers.Serve(Faction));
    }

    [TestMethod]
    public void AnEmpireThatJoinsAnotherHandsOnItsOfficers()
    {
        OfficersOn();
        EmpireOfficers.UpdateTurn(Player);
        EmpireOfficers.UpdateTurn(Enemy);
        Officer theirs = Enemy.Officers.All[0];

        Player.AbsorbEmpire(Enemy);
        Assert.IsTrue(Player.Officers.All.Contains(theirs), "the joining empire's admiral is in the pool");
        AssertEqual(2, Player.Officers.All.Count);
        AssertEqual(2, Player.Officers.All.Select(o => o.Id).Distinct().ToArray().Length, "with an id of its own");
    }
}

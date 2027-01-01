using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Fleets;
using Ship_Game.Officers;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Officers;

/// <summary>
/// Cadets: the capital trains one every CadetTrainingTurns, faster with the techs' and buildings' Cadet Training Bonus
/// (a mod's academy, which can be capital-only), while the cadet pool has room. One cadet per flank of a
/// fleet: the admiral's perks reach the flagship's flank and each flank with a cadet, a ship in no flank yet counting as
/// the flagship's. A cadet whose ship leaves the fleet returns to the pool; one whose ship is destroyed, captured or left
/// a derelict is lost or returns (CadetLossChance); two in one flank after a rearrange: the second moves to a free flank,
/// else to the pool. Cadets gain their flank's experience and at level 5 become admirals while there is room for one.
/// The cadets of the pool are placed automatically, the player's too; one the player placed by hand is locked there and
/// keeps its flank after a rearrange, and one the player sent to the pool is held there until returned to duty.
/// </summary>
[TestClass]
public class OfficerCadetTests : StarDriveTest
{
    const string Warship = "Terran-Prototype";
    const string SmallWarship = "Corsair";
    const string Carrier = "TEST_Heavy Carrier mk1"; // carriers go to the side flanks
    readonly Planet Home;

    public OfficerCadetTests()
    {
        LoadStarterShips(Warship, SmallWarship, Carrier);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        Home = AddHomeWorldToEmpire(new Vector2(400_000f), Player);
        AddHomeWorldToEmpire(new Vector2(-400_000f), Enemy);
        UState.P.EnableOfficers = true;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Player.Officers = new EmpireOfficers();
        Enemy.Officers = new EmpireOfficers();
    }

    OfficerSettings G => ResourceManager.OfficerSettings;
    void Turns(int turns) => UState.StarDate += turns * 0.1f;

    Notification[] Notifications => ((Array<Notification>)typeof(NotificationManager)
        .GetField("NotificationList", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Universe.NotificationManager)).ToArray();

    // a fleet of this many ships, warships, carriers and small warships in turn, arranged into its flanks, led by a
    // fresh admiral with Focused fire
    (Fleet Fleet, Officer Admiral) Arranged(Empire owner, int ships)
    {
        Fleet fleet = owner.CreateFleet(1, null);
        string[] designs = { Warship, Carrier, SmallWarship };
        for (int i = 0; i < ships; ++i)
            fleet.AddShip(SpawnShip(designs[i % 3], owner, new Vector2(20_000f, 1500f * i) * (owner == Player ? 1f : -1f)));
        fleet.AutoArrange();
        fleet.Update(FixedSimTime.Zero);
        if (!owner.isPlayer)
            typeof(Fleet).GetProperty(nameof(Fleet.Kept))!.SetValue(fleet, true);
        Officer admiral = owner.Officers.Recruit(owner);
        admiral.Perks.Add("FocusedFire"); // a perk to reach the ships with
        EmpireOfficers.UpdateTurn(owner);
        Assert.AreSame(admiral, fleet.Admiral, "setup: the admiral leads");
        return (fleet, admiral);
    }

    // the flanks of the fleet with ships, the flagship's first
    static FleetFlank[] Flanks(Fleet fleet)
        => EmpireOfficers.AllFlanks.Where(f => fleet.ShipsOf(f).Count > 0)
                                   .OrderBy(f => f == fleet.FlankOf(fleet.AdmiralShip) ? 0 : 1).ToArray();

    [TestMethod]
    public void TheCapitalTrainsACadetEveryCadetTrainingTurns()
    {
        Assert.AreSame(Home, Player.Capital, "setup: the capital");
        for (int turn = 1; turn < G.CadetTrainingTurns; ++turn)
            EmpireOfficers.UpdateTurn(Player);
        AssertEqual(0, Player.Officers.Cadets.Count, $"not before {G.CadetTrainingTurns} turns");
        AssertEqual(1, Player.Officers.TurnsToNextCadet(Player), "one turn to go");
        EmpireOfficers.UpdateTurn(Player);
        AssertEqual(1, Player.Officers.Cadets.Count, "one trained");
        Assert.IsTrue(Player.Officers.Cadets[0].InPool, "into the cadet pool");
        Assert.AreNotEqual(Temperament.None, Player.Officers.Cadets[0].Temperament);
        Assert.IsTrue(Notifications.Any(n => n.Message.Contains(Player.Officers.Cadets[0].Name)), "the player is told");
    }

    [TestMethod]
    public void TheCadetPoolLimitStopsTheTraining()
    {
        for (int i = 0; i < G.MaxCadetsInPool; ++i)
            Player.Officers.NewCadet(Player);
        for (int turn = 0; turn < G.CadetTrainingTurns * 2; ++turn)
            EmpireOfficers.UpdateTurn(Player);
        AssertEqual(G.MaxCadetsInPool, Player.Officers.Cadets.Count, "no more while the pool is full");
        AssertEqual(0, Player.Officers.TurnsToNextCadet(Player));
    }

    const string TestBuilding = "Tracking Station"; // any building: a test gives it the cadet fields, as a mod would

    // a building of the planet with the cadet bonuses a mod's academy would have
    Building PlaceCadetBuilding(Planet planet, float training, float experience, bool capitalOnly)
    {
        Building b = ResourceManager.CreateBuilding(planet, TestBuilding);
        b.CadetTrainingBonus = training;
        b.CadetExperienceBonus = experience;
        b.CapitalOnly = capitalOnly;
        planet.TilesList.First(t => t.NoBuildingOnTile).PlaceBuilding(b, planet);
        return b;
    }

    [TestMethod]
    public void TheBaseGameHasNoAcademyTheCapitalTrainsAtTheBaseRate()
    {
        Assert.IsFalse(ResourceManager.BuildingsDict.ContainsKey("Academy"), "no Academy building of ours");
        Assert.IsFalse(ResourceManager.TryGetTech("OfficerAcademy", out _), "nor its tech");
        AssertEqual(1f / G.CadetTrainingTurns, EmpireOfficers.CadetsPerTurn(Player), "the capital is the academy");
    }

    [TestMethod]
    public void AnyBuildingsCadetBonusesAddToTheRatesACapitalOnlyOneOnlyOnTheCapital()
    {
        float plain = EmpireOfficers.CadetsPerTurn(Player);
        PlaceCadetBuilding(Home, training: 1f, experience: 0.5f, capitalOnly: true);
        AssertEqual(2f * plain, EmpireOfficers.CadetsPerTurn(Player), "CadetTrainingBonus 1 doubles the training");
        AssertEqual(0.5f, EmpireOfficers.ExperienceBonus(Player), "and CadetExperienceBonus speeds the cadets' experience");

        PropertyInfo capital = typeof(Empire).GetProperty(nameof(Empire.Capital))!;
        Planet colony = AddDummyPlanetToEmpire(new Vector2(450_000f), Player);
        capital.SetValue(Player, colony); // the capital moves away
        AssertEqual(plain, EmpireOfficers.CadetsPerTurn(Player), "a capital-only one works only on the capital");
        capital.SetValue(Player, Home);

        PlaceCadetBuilding(Home, training: 0.5f, experience: 0f, capitalOnly: false);
        AssertEqual(2.5f * plain, EmpireOfficers.CadetsPerTurn(Player), "the bonuses of several buildings add up");

        MethodInfo unlock = typeof(TechEntry).GetMethod("UnlockOtherBonuses", BindingFlags.Static | BindingFlags.NonPublic)!;
        unlock.Invoke(null, new object[] { Player, new Technology.UnlockedBonus { BonusType = "Cadet Training Bonus", Bonus = 0.5f } });
        unlock.Invoke(null, new object[] { Player, new Technology.UnlockedBonus { BonusType = "Cadet Experience Bonus", Bonus = 1f } });
        AssertEqual(3f * plain, EmpireOfficers.CadetsPerTurn(Player), "a tech's Cadet Training Bonus adds to it");
        AssertEqual(1.5f, EmpireOfficers.ExperienceBonus(Player), "and its Cadet Experience Bonus");
    }

    [TestMethod]
    public void ACapitalOnlyBuildingCanBeBuiltOnlyOnTheCapital()
    {
        Building template = ResourceManager.GetBuildingTemplate(TestBuilding);
        Planet colony = AddDummyPlanetToEmpire(new Vector2(450_000f), Player);
        Player.UnlockTech("SubspaceCommunication", TechUnlockType.Normal); // unlocks the test building
        try
        {
            template.CapitalOnly = true; // as a mod's academy would be
            Home.RefreshBuildingsWeCanBuildHere();
            colony.RefreshBuildingsWeCanBuildHere();
            Assert.IsTrue(Home.GetBuildingsCanBuild().Any(b => b.Name == TestBuilding), "the capital can build it");
            Assert.IsFalse(colony.GetBuildingsCanBuild().Any(b => b.Name == TestBuilding), "another planet cannot");
        }
        finally
        {
            template.CapitalOnly = false;
        }
        colony.RefreshBuildingsWeCanBuildHere();
        Assert.IsTrue(colony.GetBuildingsCanBuild().Any(b => b.Name == TestBuilding), "setup: without the option it can");
    }

    [TestMethod]
    public void ThePerksReachTheFlagshipsFlankAndTheFlanksWithACadet()
    {
        (Fleet fleet, Officer _) = Arranged(Player, 6);
        FleetFlank[] flanks = Flanks(fleet);
        Assert.IsTrue(flanks.Length >= 2, $"setup: the fleet has {flanks.Length} flanks");
        Ship[] flagshipFlank = fleet.ShipsOf(flanks[0]).ToArray();
        Ship[] other = fleet.ShipsOf(flanks[1]).ToArray();
        Assert.IsTrue(flagshipFlank.All(s => s.OfficerBonus != null), "the flagship's flank has the perks");
        Assert.IsTrue(other.All(s => s.OfficerBonus == null), "another flank has none");

        Cadet cadet = Player.Officers.NewCadet(Player);
        Assert.IsTrue(EmpireOfficers.AssignCadet(Player, cadet, fleet, flanks[1]));
        Assert.IsTrue(other.All(s => s.OfficerBonus is { Damage: 0.1f }), "a cadet there brings them");
        Assert.AreSame(fleet, cadet.Fleet);
        AssertEqual(flanks[1], fleet.FlankOf(cadet.Ship), "aboard a ship of that flank");

        Cadet second = Player.Officers.NewCadet(Player);
        Assert.IsFalse(EmpireOfficers.AssignCadet(Player, second, fleet, flanks[1]), "one cadet per flank");
        Assert.IsTrue(EmpireOfficers.CadetToPool(Player, cadet));
        Assert.IsTrue(other.All(s => s.OfficerBonus == null), "and the perks go with it");
    }

    [TestMethod]
    public void AShipInNoFlankYetCountsAsInTheFlagshipsFlank()
    {
        (Fleet fleet, Officer _) = Arranged(Player, 4);
        Ship newcomer = fleet.Ships.First(s => s != fleet.AdmiralShip);
        foreach (string list in new[] { "CenterShips", "LeftShips", "RightShips", "ScreenShips", "RearShips" })
            ((Array<Ship>)typeof(Fleet).GetField(list, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(fleet)).RemoveRef(newcomer);
        AssertEqual(FleetFlank.None, fleet.FlankOf(newcomer), "setup: in no flank");
        fleet.OfficerBonusKey = default;
        EmpireOfficers.RefreshBonus(fleet);
        Assert.IsNotNull(newcomer.OfficerBonus, "the perks reach it, as the flagship's flank");
    }

    [TestMethod]
    public void ACadetWhoseShipLeavesTheFleetReturnsToThePool()
    {
        (Fleet fleet, Officer _) = Arranged(Player, 6);
        Cadet cadet = Player.Officers.NewCadet(Player);
        EmpireOfficers.AssignCadet(Player, cadet, fleet, Flanks(fleet)[1]);
        Ship ship = cadet.Ship;
        fleet.RemoveShip(ship, clearOrders: true);
        EmpireOfficers.UpdateStep(Player, 1f);
        Assert.IsTrue(cadet.InPool, "back in the pool");
        Assert.IsTrue(Player.Officers.Cadets.ContainsRef(cadet));
        Assert.IsTrue(Notifications.Any(n => n.Message.Contains(cadet.Name) && n.Message.Contains(ship.Name)), "told");
    }

    void LoseTheShipOf(Cadet cadet, System.Action<Ship> lose, float lossChance)
    {
        float was = G.CadetLossChance;
        G.CadetLossChance = lossChance;
        try
        {
            lose(cadet.Ship);
            EmpireOfficers.FleetChanged(Player);
            EmpireOfficers.UpdateStep(Player, 1f);
        }
        finally
        {
            G.CadetLossChance = was;
        }
    }

    [TestMethod]
    public void ACadetWhoseShipIsDestroyedOrCapturedIsLostOrReturnsByTheLossChance()
    {
        (Fleet fleet, Officer _) = Arranged(Player, 6);
        FleetFlank flank = Flanks(fleet)[1];

        Cadet survives = Player.Officers.NewCadet(Player);
        EmpireOfficers.AssignCadet(Player, survives, fleet, flank);
        LoseTheShipOf(survives, s => s.InstantKill(), lossChance: 0f);
        Assert.IsTrue(Player.Officers.Cadets.ContainsRef(survives) && survives.InPool, "destroyed, and the roll goes for it: back in the pool");

        Cadet lost = Player.Officers.NewCadet(Player);
        Assert.IsTrue(EmpireOfficers.AssignCadet(Player, lost, fleet, flank), "setup: another ship of the flank");
        LoseTheShipOf(lost, s =>
        {
            s.LoyaltyChangeFromBoarding(Enemy, addNotification: false);
            RunObjectsSim(TestSimStep); // the capture takes on the ship's update
            Assert.AreSame(Enemy, s.Loyalty, "setup: boarded");
        }, lossChance: 1f);
        Assert.IsFalse(Player.Officers.Cadets.ContainsRef(lost), "captured, and the roll goes against it: lost, as when destroyed");
    }

    [TestMethod]
    public void TwoCadetsInOneFlankAfterARearrangeSpreadOutOrTheSecondReturnsToThePool()
    {
        (Fleet fleet, Officer _) = Arranged(Player, 6);
        FleetFlank[] flanks = Flanks(fleet);
        Cadet first = Player.Officers.NewCadet(Player), second = Player.Officers.NewCadet(Player);
        EmpireOfficers.AssignCadet(Player, first, fleet, flanks[0]);
        EmpireOfficers.AssignCadet(Player, second, fleet, flanks[1]);
        second.Ship = fleet.ShipsOf(flanks[0]).First(s => s != first.Ship || fleet.ShipsOf(flanks[0]).Count == 1); // as a rearrange does
        EmpireOfficers.FleetChanged(Player);
        EmpireOfficers.UpdateStep(Player, 1f);
        FleetFlank firstFlank = fleet.FlankOf(first.Ship), secondFlank = fleet.FlankOf(second.Ship);
        Assert.IsFalse(second.InPool, "a flank was free");
        Assert.AreNotEqual(firstFlank, secondFlank, "the second moved to another flank");

        // every flank with a cadet: the extra one returns to the pool
        foreach (FleetFlank flank in flanks)
            if (Player.Officers.CadetOf(fleet, flank) == null)
                EmpireOfficers.AssignCadet(Player, Player.Officers.NewCadet(Player), fleet, flank);
        Cadet extra = Player.Officers.NewCadet(Player);
        extra.Ship = first.Ship;
        extra.Fleet = fleet;
        EmpireOfficers.FleetChanged(Player);
        EmpireOfficers.UpdateStep(Player, 1f);
        Assert.IsTrue(extra.InPool || first.InPool, "one of the two in the full fleet returned to the pool");
        Assert.IsTrue(Notifications.Any(n => n.Message.Contains(fleet.Name) && (n.Message.Contains(extra.Name) || n.Message.Contains(first.Name))));
    }

    [TestMethod]
    public void ACadetGainsItsFlanksKillAndBattleExperience()
    {
        (Fleet fleet, Officer _) = Arranged(Player, 6);
        FleetFlank[] flanks = Flanks(fleet);
        Cadet cadet = Player.Officers.NewCadet(Player);
        EmpireOfficers.AssignCadet(Player, cadet, fleet, flanks[1]);
        Ship ours = fleet.ShipsOf(flanks[1]).First();
        Ship notOurs = fleet.ShipsOf(flanks[0]).First();
        ours.OfficerXpEarned = 40f;
        notOurs.OfficerXpEarned = 1000f; // another flank's kills are not its
        fleet.Update(FixedSimTime.Zero);
        AssertEqual(40f * G.CadetKillXpShare, cadet.Experience, "its flank's kills");

        ours.InCombat = true;
        fleet.Update(new FixedSimTime(11f));
        ours.InCombat = false;
        fleet.Update(FixedSimTime.Zero);
        AssertEqual(40f * G.CadetKillXpShare + G.CadetBattleXp, cadet.Experience, "and the battle its flank fought");

        Player.data.CadetExperienceBonus = 1f;
        float before = cadet.Experience;
        EmpireOfficers.AddCadetXp(Player, cadet, 10f);
        AssertEqual(before + 10f, cadet.Experience, "a bonus gained in the turn works from the next (worked out once a turn)");
        EmpireOfficers.UpdateTurn(Player);
        before = cadet.Experience;
        EmpireOfficers.AddCadetXp(Player, cadet, 10f);
        AssertEqual(before + 20f, cadet.Experience, "faster with the Cadet Experience Bonus");
    }

    [TestMethod]
    public void AtCadetLevelFiveACadetBecomesAnAdmiralWhileThereIsRoom()
    {
        Cadet cadet = Player.Officers.NewCadet(Player);
        cadet.Temperament = Temperament.Cautious;
        cadet.AddRecord(new RecordLine(1000f, GameText.RecCadetTrained, new[] { "Home" })); // its record is kept
        while (Player.Officers.All.Count < EmpireOfficers.AdmiralLimit(Player))
            Player.Officers.Recruit(Player);
        EmpireOfficers.AddCadetXp(Player, cadet, EmpireOfficers.PromotionXp);
        AssertEqual(EmpireOfficers.CadetRankCount, cadet.Level, "the last cadet rank");
        Assert.IsTrue(EmpireOfficers.ReadyForPromotion(cadet), "ready");
        Assert.IsTrue(Player.Officers.Cadets.ContainsRef(cadet), "no room: it waits as a cadet");

        Player.Officers.All.RemoveAt(0);
        Player.Officers.PromoteCadets(Player);
        Assert.IsFalse(Player.Officers.Cadets.ContainsRef(cadet), "room: promoted (each turn)");
        Officer admiral = Player.Officers.All.First(o => o.Name == cadet.Name);
        AssertEqual(1, admiral.Rank, "a rank 1 admiral");
        AssertEqual(Temperament.Cautious, admiral.Temperament, "of the same temperament");
        Assert.IsTrue(admiral.RecordCopy().Any(l => l.TextId == (int)GameText.RecCadetTrained), "with its record");
        AssertEqual((int)GameText.RecPromotedFromCadet, admiral.RecordCopy().Last().TextId, "and its promotion");
        Assert.IsTrue(Notifications.Any(n => n.Message.Contains(cadet.Name)), "the player is told");
    }

    [TestMethod]
    public void TheXpPerksReachOnlyTheShipsOfTheFlanksTheyReach()
    {
        (Fleet fleet, Officer admiral) = Arranged(Player, 6);
        admiral.Perks.Add("AcademyMentor"); // +25% ship experience
        fleet.OfficerBonusKey = default;
        EmpireOfficers.RefreshBonus(fleet);
        FleetFlank[] flanks = Flanks(fleet);
        Ship reached = fleet.ShipsOf(flanks[0]).First(), outside = fleet.ShipsOf(flanks[1]).First();
        Ship victim = SpawnShip(Warship, Enemy, new Vector2(-200_000f));
        float Gain(Ship ship) // the experience the kill gave, the levels it crossed included
        {
            float before = ship.Experience;
            int level = ship.Level;
            ship.AddKill(victim);
            float gained = ship.Experience - before;
            for (int l = level; l < ship.Level; ++l)
                gained += ShipRole.GetExpSettings(ship).ExpPerLevel * (1 + l);
            return gained;
        }
        float worth = victim.ExperienceShipIsWorth();
        float rank = EmpireOfficers.RankBonus(admiral) + Player.data.ExperienceMod;
        AssertEqual(0.01f, worth * (1f + rank + 0.25f), Gain(reached), "the rank's bonus and Academy mentor's");
        AssertEqual(0.01f, worth * (1f + rank), Gain(outside), "only the rank's outside the perks' flanks");
    }

    [TestMethod]
    public void TheCadetRanksAreCadetToCaptainThenCommodore()
    {
        string[] names = { "Cadet", "Ensign", "Lieutenant", "Lieutenant Commander", "Commander", "Captain" };
        AssertEqual(names.Length, EmpireOfficers.CadetRankCount, "six cadet ranks in the file");
        for (int level = 1; level <= names.Length; ++level)
            AssertEqual(names[level - 1], EmpireOfficers.CadetRankName(level));
        AssertEqual("Commodore", OfficersScreen.RankName(1), "and then an admiral's first rank");

        Cadet cadet = Player.Officers.NewCadet(Player);
        AssertEqual(1, cadet.Level, "a new cadet is a Cadet");
        EmpireOfficers.AddCadetXp(Player, cadet, EmpireOfficers.CadetLevelXp(2));
        AssertEqual("Ensign", EmpireOfficers.CadetRankName(cadet.Level), "at the file's experience for Ensign");
        EmpireOfficers.AddCadetXp(Player, cadet, EmpireOfficers.CadetLevelXp(6) - cadet.Experience);
        AssertEqual("Captain", EmpireOfficers.CadetRankName(cadet.Level));
        Assert.IsFalse(EmpireOfficers.ReadyForPromotion(cadet), "a Captain is promoted only at PromotionXp");
        Assert.IsTrue(EmpireOfficers.PromotionXp > EmpireOfficers.CadetLevelXp(6));
        AssertEqual(string.Format(Localizer.Token(GameText.RecCadetRank), "Captain"), cadet.RecordCopy().Last().Words(), "its record tells its ranks");
    }

    [TestMethod]
    public void AModsOwnCadetRankListSetsTheRanksAndThePromotion()
    {
        var was = ResourceManager.CadetRankFile;
        try
        {
            ResourceManager.CadetRankFile = new CadetRankFile
            {
                PromotionXp = 50f,
                Ranks = new[] { new CadetRank { NameId = 5465, Xp = 0f }, new CadetRank { NameId = 5466, Xp = 20f } },
            };
            AssertEqual(2, EmpireOfficers.CadetRankCount, "two ranks");
            Cadet cadet = Player.Officers.NewCadet(Player);
            EmpireOfficers.AddCadetXp(Player, cadet, 20f);
            AssertEqual(2, cadet.Level, "its second rank at 20");
            EmpireOfficers.AddCadetXp(Player, cadet, 30f);
            Assert.IsFalse(Player.Officers.Cadets.ContainsRef(cadet), "an admiral at its PromotionXp");

            ResourceManager.CadetRankFile = new CadetRankFile // a promotion below the last rank's experience: the last rank first
            {
                PromotionXp = 10f,
                Ranks = new[] { new CadetRank { NameId = 5465, Xp = 0f }, new CadetRank { NameId = 5466, Xp = 20f } },
            };
            Cadet early = Player.Officers.NewCadet(Player);
            EmpireOfficers.AddCadetXp(Player, early, 15f);
            Assert.IsTrue(Player.Officers.Cadets.ContainsRef(early), "not an admiral before its last cadet rank");
        }
        finally
        {
            ResourceManager.CadetRankFile = was;
        }
    }

    [TestMethod]
    public void TheAdmiralLimitIsTheFleetsTheEmpireCanHave()
    {
        AssertEqual(Empire.LastFleetKey, EmpireOfficers.AdmiralLimit(Player), "the player's fleet keys");
        AssertEqual(System.Math.Max(1, Enemy.KeptFleetCap()), EmpireOfficers.AdmiralLimit(Enemy), "the AI's kept fleets");
    }

    [TestMethod]
    public void TheCadetsOfThePoolArePlacedAutomaticallyForTheAIAndThePlayer()
    {
        (Fleet theirs, Officer _) = Arranged(Enemy, 6);
        int flanks = Flanks(theirs).Length;
        Assert.IsTrue(flanks >= 2, "setup");
        Cadet[] aiCadets = Enumerable.Range(0, flanks).Select(_ => Enemy.Officers.NewCadet(Enemy)).ToArray();
        EmpireOfficers.UpdateTurn(Enemy);
        AssertEqual(flanks - 1, aiCadets.Count(c => !c.InPool), "the AI's cadets go to every flank the perks did not reach");
        Assert.IsTrue(aiCadets.All(c => c.InPool || theirs.FlankOf(c.Ship) != theirs.FlankOf(theirs.AdmiralShip)),
                      "none to the flagship's flank, which the perks reach already");
        Assert.IsTrue(theirs.Ships.All(s => s.OfficerBonus != null), "and they reach the whole fleet now");

        (Fleet ours, Officer _) = Arranged(Player, 6);
        Cadet playerCadet = Player.Officers.NewCadet(Player);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(ours, playerCadet.Fleet, "the player's cadet is placed the same way");
        Assert.AreNotEqual(ours.FlankOf(ours.AdmiralShip), ours.FlankOf(playerCadet.Ship), "on a flank the perks did not reach");
        Assert.IsFalse(playerCadet.Locked, "placed automatically: not locked");
    }

    [TestMethod]
    public void ACadetPlacedByHandIsLockedAndTheAutomaticPlacementWorksAroundIt()
    {
        (Fleet fleet, Officer _) = Arranged(Player, 6);
        FleetFlank[] flanks = Flanks(fleet);
        Cadet byHand = Player.Officers.NewCadet(Player);
        Assert.IsTrue(EmpireOfficers.AssignCadet(Player, byHand, fleet, flanks[0], byPlayer: true), "even the flagship's flank, by hand");
        Assert.IsTrue(byHand.Locked, "placed by hand: locked");
        Cadet auto = Player.Officers.NewCadet(Player);
        EmpireOfficers.UpdateTurn(Player);
        AssertEqual(flanks[0], fleet.FlankOf(byHand.Ship), "the locked cadet stays where the player put it");
        Assert.IsFalse(auto.InPool, "the other is placed");
        Assert.AreNotEqual(flanks[0], fleet.FlankOf(auto.Ship), "elsewhere");

        Assert.IsTrue(EmpireOfficers.SetCadetLocked(Player, byHand, false));
        Assert.IsFalse(byHand.Locked, "unlocked by the player");
        Assert.IsFalse(EmpireOfficers.SetCadetLocked(Player, Player.Officers.NewCadet(Player), true), "a cadet in the pool has no lock");
    }

    [TestMethod]
    public void ALockedCadetKeepsItsFlankAfterARearrangeAndTheOtherMoves()
    {
        (Fleet fleet, Officer _) = Arranged(Player, 6);
        FleetFlank[] flanks = Flanks(fleet);
        Cadet unlocked = Player.Officers.NewCadet(Player); // first in the list
        Cadet locked = Player.Officers.NewCadet(Player);
        EmpireOfficers.AssignCadet(Player, unlocked, fleet, flanks[0]);
        EmpireOfficers.AssignCadet(Player, locked, fleet, flanks[1], byPlayer: true);
        Ship[] lockedFlank = fleet.ShipsOf(flanks[1]).ToArray();
        unlocked.Ship = lockedFlank.First(s => s != locked.Ship || lockedFlank.Length == 1); // as a rearrange puts both in one flank
        EmpireOfficers.FleetChanged(Player);
        EmpireOfficers.UpdateStep(Player, 1f);
        AssertEqual(flanks[1], fleet.FlankOf(locked.Ship), "the locked cadet keeps its flank");
        Assert.IsTrue(unlocked.InPool || fleet.FlankOf(unlocked.Ship) != flanks[1], "the other moves on");

        fleet.RemoveShip(locked.Ship, clearOrders: true);
        EmpireOfficers.UpdateStep(Player, 1f);
        Assert.IsTrue(locked.InPool && !locked.Locked, "its ship gone from the fleet: back in the pool, the lock gone");
    }

    [TestMethod]
    public void ACadetSentToThePoolByHandIsHeldThereUntilReturnedToDuty()
    {
        (Fleet fleet, Officer _) = Arranged(Player, 6);
        Cadet cadet = Player.Officers.NewCadet(Player);
        EmpireOfficers.UpdateTurn(Player);
        Assert.IsFalse(cadet.InPool, "setup: placed");
        Assert.IsTrue(EmpireOfficers.CadetToPool(Player, cadet, byPlayer: true));
        Assert.IsTrue(cadet.Held);
        Cadet free = Player.Officers.NewCadet(Player); // after the held one in the pool
        EmpireOfficers.UpdateTurn(Player);
        Assert.IsTrue(cadet.InPool, "held: not placed again");
        Assert.IsFalse(free.InPool, "the free one beside it is");
        EmpireOfficers.CadetToPool(Player, free, byPlayer: true);
        Assert.IsTrue(EmpireOfficers.ReturnCadetToDuty(Player, cadet));
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(fleet, cadet.Fleet, "back on duty: placed again");
        Assert.IsTrue(EmpireOfficers.CadetToPool(Player, cadet, byPlayer: true));
        Assert.IsTrue(EmpireOfficers.AssignCadet(Player, cadet, fleet, Flanks(fleet)[1], byPlayer: true));
        Assert.IsFalse(cadet.Held, "placing it by hand ends the hold");
    }

    [TestMethod]
    public void TheOfficersScreenShowsCadetsAndAssignsThemToAFlank()
    {
        (Fleet fleet, Officer admiral) = Arranged(Player, 6);
        Cadet cadet = Player.Officers.NewCadet(Player);
        var screen = new OfficersScreen(Universe, opener: null, admiral);
        Game.Manager.AddScreenAndLoadContent(screen);
        try
        {
            StringAssert.Contains(screen.ShownName, EmpireOfficers.TemperamentName(admiral.Temperament), "Admiral Jones, Bold");
            screen.ShowTab(OfficersScreen.CadetsTab);
            CollectionAssert.AreEqual(new[] { cadet.Name }, screen.RosterList.AllEntries.Select(i => i.Cadet.Name).ToArray(), "the Cadets tab");
            EmpireOfficers.AddCadetXp(Player, cadet, EmpireOfficers.CadetLevelXp(2));
            screen.SelectCadet(cadet);
            AssertEqual(string.Format(Localizer.Token(GameText.OfficerRankLine), "Ensign", 2), screen.ShownRank, "Ensign, rank 2");
            FleetFlank flank = Flanks(fleet)[1];
            screen.AssignCadetTo(fleet, flank);
            Universe.InvokePendingSimThreadActions();
            AssertEqual(flank, fleet.FlankOf(cadet.Ship), "assigned from the screen");
            Assert.IsTrue(cadet.Locked, "by hand: locked");
            screen.ToggleLock();
            Universe.InvokePendingSimThreadActions();
            Assert.IsFalse(cadet.Locked, "Unlock");
            screen.TogglePool();
            Universe.InvokePendingSimThreadActions();
            Assert.IsTrue(cadet.InPool && cadet.Held, "Send to pool: held");
            screen.Update(0f);
            AssertEqual(Localizer.Token(GameText.OfficerReturnToDuty), screen.PoolButton.Text.Text);
            screen.TogglePool();
            Universe.InvokePendingSimThreadActions();
            Assert.IsFalse(cadet.Held, "Return to duty");
            string header = OfficersScreen.Header(Player);
            StringAssert.Contains(header, string.Format(Localizer.Token(GameText.OfficersCount), Player.Officers.All.Count, Empire.LastFleetKey));
            StringAssert.Contains(header, string.Format(Localizer.Token(GameText.OfficersCadetsCount), 1, G.MaxCadetsInPool), "back in the pool, to be placed");
            StringAssert.Contains(header, string.Format(Localizer.Token(GameText.OfficersTraining), G.CadetTrainingTurns), "Training: 1 cadet / 40 turns");
            PlaceCadetBuilding(Home, training: 1f, experience: 0f, capitalOnly: false);
            EmpireOfficers.UpdateTurn(Player); // the bonuses are worked out once a turn
            StringAssert.Contains(OfficersScreen.Header(Player), string.Format(Localizer.Token(GameText.OfficersTraining), G.CadetTrainingTurns / 2),
                                  "faster with a building's bonus");
        }
        finally
        {
            Game.Manager.RemoveScreen(screen);
        }
    }
}

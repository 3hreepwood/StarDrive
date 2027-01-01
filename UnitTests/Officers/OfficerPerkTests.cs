using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.AI.Tasks;
using Ship_Game.Fleets;
using Ship_Game.Gameplay;
using Ship_Game.Officers;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Officers;

/// <summary>
/// Admiral perks from Content/Officers/AdmiralPerks.xml: one perk per rank, chosen from a Tactical, a Defensive and a
/// Command perk. The AI chooses at once by its personality and the fleet's role; the player is asked, and after
/// PerkAutoPickTurns the same rule chooses for them. The perks' bonuses go to the ships of the admiral's fleet only,
/// worked out when the admiral, the fleet's ships, the rank or the perks change, and each reaches its stat.
/// </summary>
[TestClass]
public class OfficerPerkTests : StarDriveTest
{
    const string Warship = "Terran-Prototype";
    const string Carrier = "TEST_Heavy Carrier mk1";
    const string Fabricator = "Kwark support mk1"; // has an ordnance fabricator

    public OfficerPerkTests()
    {
        LoadStarterShips(Warship, Carrier, Fabricator);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        AddHomeWorldToEmpire(new Vector2(400_000f), Player);
        AddHomeWorldToEmpire(new Vector2(-400_000f), Enemy);
        UState.P.EnableOfficers = true;
    }

    OfficerSettings G => ResourceManager.OfficerSettings;

    void Turns(int turns) => UState.StarDate += turns * 0.1f;

    // the player's fleet of one warship, led by a fresh admiral of this rank
    (Fleet Fleet, Ship Ship, Officer Admiral) Led(int rank = 1)
    {
        Fleet fleet = Player.CreateFleet(1, null);
        Ship ship = SpawnShip(Warship, Player, new Vector2(20_000f, 0f));
        fleet.AddShip(ship);
        fleet.Update(FixedSimTime.Zero);
        Player.Officers = new EmpireOfficers();
        Officer admiral = Player.Officers.Recruit(Player);
        admiral.Rank = rank;
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(admiral, fleet.Admiral, "setup: the admiral leads");
        return (fleet, ship, admiral);
    }

    // the admiral has exactly these perks; the fleet's ships take them and their stats are worked out again
    static void Perks(Fleet fleet, Officer admiral, params string[] ids)
    {
        admiral.Perks.Clear();
        foreach (string id in ids)
            admiral.Perks.Add(id);
        fleet.OfficerBonusKey = default; // worked out again however many perks
        EmpireOfficers.RefreshBonus(fleet);
        foreach (Ship ship in fleet.Ships)
            ship.ShipStatusChange();
    }

    // a stat without a perk, then with it
    (float Without, float With) Measure(string perk, System.Func<Ship, float> stat)
    {
        (Fleet fleet, Ship ship, Officer admiral) = Led();
        Perks(fleet, admiral);
        float without = stat(ship);
        Perks(fleet, admiral, perk);
        return (without, stat(ship));
    }

    [TestMethod]
    public void ThePerkFileHasOnePerkOfEachBranchAtEachRankWithItsText()
    {
        AdmiralPerk[] perks = ResourceManager.AdmiralPerks;
        AssertEqual(24, perks.Length, "three perks at each of the eight ranks");
        for (int rank = 1; rank <= EmpireOfficers.MaxRank; ++rank)
            foreach (PerkBranch branch in new[] { PerkBranch.Tactical, PerkBranch.Defensive, PerkBranch.Command })
            {
                AdmiralPerk perk = AdmiralPerks.Of(rank, branch);
                Assert.IsNotNull(perk, $"a {branch} perk at rank {rank}");
                Assert.IsFalse(perk.Name == perk.Id || perk.Name.StartsWith("<"), $"{perk.Id} has a name text");
                Assert.IsTrue(perk.Description.Length > 10, $"{perk.Id} has a description text");
                Assert.IsNotNull(AdmiralPerks.BonusOf(new Officer(1, "x") { Perks = { perk.Id } }), $"{perk.Id} gives a bonus");
            }
    }

    // the perk picks follow the temperament every time, for a test, until disposed
    static System.IDisposable FollowAlways()
    {
        float was = ResourceManager.OfficerTemperaments.FollowChance;
        ResourceManager.OfficerTemperaments.FollowChance = 1f;
        return new Restore(() => ResourceManager.OfficerTemperaments.FollowChance = was);
    }

    sealed class Restore(System.Action undo) : System.IDisposable
    {
        public void Dispose() => undo();
    }

    [TestMethod]
    public void TheTemperamentWeightsComeFromThePersonalitiesAndARaceCanSetItsOwn()
    {
        Enemy.data.DiplomaticPersonality = new DTrait { Name = "Aggressive" };
        Enemy.data.EconomicPersonality = new ETrait { Name = "Generalists" };
        AssertEqual((7f, 2f, 2f), Temperaments.WeightsOf(Enemy), "aggressive 6/1/1 and generalists 1/1/1 added");
        Enemy.data.DiplomaticPersonality = new DTrait { Name = "Pacifist" };
        AssertEqual((2f, 7f, 2f), Temperaments.WeightsOf(Enemy), "pacifist: mostly Cautious");
        Enemy.data.DiplomaticPersonality = new DTrait { Name = "Cunning" };
        Enemy.data.EconomicPersonality = new ETrait { Name = "Expansionists" };
        AssertEqual((3f, 2f, 7f), Temperaments.WeightsOf(Enemy), "cunning expansionists: mostly Methodical");
        Enemy.data.DiplomaticPersonality = null;
        Enemy.data.EconomicPersonality = null;
        AssertEqual((1f, 1f, 1f), Temperaments.WeightsOf(Enemy), "no personality: the file's Default");

        Enemy.data.TemperamentBold = 5f; // a race's own, as Klingons leaning Bold
        Enemy.data.TemperamentCautious = 0f;
        Enemy.data.TemperamentMethodical = 1f;
        AssertEqual((5f, 0f, 1f), Temperaments.WeightsOf(Enemy), "the race file's weights replace the personalities'");
        int bold = 0;
        for (int i = 0; i < 600; ++i)
            if (Temperaments.Draw(Enemy) == Temperament.Bold) ++bold;
        Assert.IsTrue(bold > 440 && bold < 560, $"drawn by the weights: about 5 in 6 Bold ({bold} of 600)");
    }

    [TestMethod]
    public void APerkPickFollowsTheTemperamentMostOfTheTime()
    {
        Officer admiral = new(1, "x") { Temperament = Temperament.Cautious, Rank = 1 };
        int follows = 0, tactical = 0;
        for (int i = 0; i < 1000; ++i)
        {
            AdmiralPerk perk = AdmiralPerks.RulePick(Enemy, admiral, 1);
            if (perk.Branch == PerkBranch.Defensive) ++follows;
            if (perk.Branch == PerkBranch.Tactical) ++tactical;
        }
        float chance = Temperaments.FollowChance;
        Assert.IsTrue(System.Math.Abs(follows / 1000f - chance) < 0.06f, $"a Cautious admiral takes Defensive {follows} of 1000 (about {chance:P0})");
        Assert.IsTrue(tactical > 50 && tactical < 200, $"and the others now and then ({tactical} Tactical)");
        using (FollowAlways())
            AssertEqual(PerkBranch.Defensive, AdmiralPerks.RulePick(Enemy, admiral, 1).Branch);
        admiral.Rank = 6;
        ChosenThrough(admiral, 5);
        admiral.Perks.Add("RepelBoarders"); // rank 6's Defensive perk
        Assert.AreNotEqual(PerkBranch.Defensive, AdmiralPerks.RulePick(Enemy, admiral, 6).Branch, "the second pick of a rank: another branch");
    }

    [TestMethod]
    public void AdmiralsAndCadetsGetATemperamentWhenMadeAndOldSavesWhenLoaded()
    {
        Player.Officers = new EmpireOfficers();
        Assert.AreNotEqual(Temperament.None, Player.Officers.Recruit(Player).Temperament);
        Assert.AreNotEqual(Temperament.None, Player.Officers.NewCadet(Player).Temperament);
        Officer old = Player.Officers.Recruit(Player);
        old.Temperament = Temperament.None; // as in a save from before
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreNotEqual(Temperament.None, old.Temperament, "drawn when loaded");
    }

    [TestMethod]
    public void AnAIAdmiralChoosesItsPerkAtOnce()
    {
        using var always = FollowAlways();
        var task = new MilitaryTask(AddDummyPlanet(new Vector2(-300_000f)), Enemy, MilitaryTaskImportance.Normal);
        var ships = new Array<Ship> { SpawnShip(Warship, Enemy, new Vector2(-300_000f, 0f)) };
        typeof(MilitaryTask).GetMethod("CreateFleet", BindingFlags.Instance | BindingFlags.NonPublic, null,
                                       new[] { typeof(Array<Ship>), typeof(string) }, null)!.Invoke(task, new object[] { ships, "Test Fleet" });
        Fleet fleet = task.Fleet;
        task.EndTask();
        fleet.Update(FixedSimTime.Zero);
        Enemy.Officers = new EmpireOfficers();
        Enemy.Officers.Recruit(Enemy).Temperament = Temperament.Bold;
        EmpireOfficers.UpdateTurn(Enemy);
        Officer admiral = fleet.Admiral;
        Assert.IsNotNull(admiral, "setup");
        CollectionAssert.AreEqual(new[] { "TargetLock" }, admiral.Perks.ToArray(), "a Bold admiral's rank 1 Tactical perk");
        Assert.IsNotNull(ships[0].OfficerBonus, "and its fleet's ships have it");
    }

    [TestMethod]
    public void ThePlayerIsAskedAndAfterTheAutoPickTurnsOneIsChosenForThem()
    {
        (Fleet fleet, _, Officer admiral) = Led();
        Assert.IsTrue(admiral.PerkChoiceSince > 0f, "asked");
        AssertEqual(0, admiral.Perks.Count, "not chosen yet");
        Turns(G.PerkAutoPickTurns - 1);
        EmpireOfficers.UpdateTurn(Player);
        AssertEqual(0, admiral.Perks.Count, "still the player's to choose");
        Turns(1);
        EmpireOfficers.UpdateTurn(Player);
        AssertEqual(1, admiral.Perks.Count, "chosen for them");
        Assert.IsNotNull(AdmiralPerks.Find(admiral.Perks[0]), "by the same rule as the AI");
        AssertEqual(0f, admiral.PerkChoiceSince, "no choice waits");
    }

    [TestMethod]
    public void ThePlayerChoosesThePerkOfABranchAndANewRankBringsTheNextChoice()
    {
        (Fleet fleet, Ship ship, Officer admiral) = Led();
        Assert.IsTrue(EmpireOfficers.PickPerk(Player, admiral, PerkBranch.Command));
        CollectionAssert.AreEqual(new[] { "AcademyMentor" }, admiral.Perks.ToArray());
        Assert.IsFalse(EmpireOfficers.PickPerk(Player, admiral, PerkBranch.Tactical), "no second perk at the same rank");
        AssertEqual(EmpireOfficers.RankBonus(admiral), fleet.OfficerXpBonus, "the rank's experience bonus, for the whole fleet");
        AssertEqual(0.25f, ship.OfficerBonus.Experience, "and Academy mentor's +25% for the ships its perks reach");

        EmpireOfficers.UpdateStep(Player); // the pick's own change handled
        EmpireOfficers.AddFleetXp(fleet, EmpireOfficers.RankXp(2));
        AssertEqual(2, AdmiralPerks.NextChoiceRank(admiral), "rank 2 brings its choice");
        EmpireOfficers.UpdateStep(Player);
        Assert.IsTrue(admiral.PerkChoiceSince > 0f, "and the player is asked on the next sim step, not a turn later");
        Assert.IsTrue(EmpireOfficers.PickPerk(Player, admiral, PerkBranch.Tactical));
        AssertEqual("FocusedFire", admiral.Perks[1]);
        AssertEqual(0.10f, ship.OfficerBonus.Damage);
    }

    [TestMethod]
    public void AShipTakesItsFleetsBonusOnJoiningAndLosesItOnLeaving()
    {
        (Fleet fleet, Ship ship, Officer admiral) = Led();
        Perks(fleet, admiral, "FocusedFire");
        Assert.AreSame(fleet.OfficerBonus, ship.OfficerBonus);
        Ship joining = SpawnShip(Warship, Player, new Vector2(20_000f, 2000f));
        joining.ShipStatusChange(); // its stats worked out before it joins
        fleet.AddShip(joining);
        Assert.AreSame(fleet.OfficerBonus, joining.OfficerBonus, "a ship that joins has it at once");
        Assert.IsTrue(joining.ShipStatusChanged, "and its stats are worked out again on its next update");
        fleet.RemoveShip(joining, clearOrders: true);
        Assert.IsNull(joining.OfficerBonus, "one that leaves loses it");
        EmpireOfficers.Release(fleet);
        Assert.IsNull(ship.OfficerBonus, "and a fleet without an admiral has none");
    }

    [TestMethod]
    public void TheBonusIsWorkedOutAgainOnlyWhenTheAdmiralTheRankOrThePerksChange()
    {
        (Fleet fleet, Ship ship, Officer admiral) = Led();
        Perks(fleet, admiral, "FocusedFire");
        OfficerBonus bonus = fleet.OfficerBonus;
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(bonus, fleet.OfficerBonus, "the same record while nothing changed");
        admiral.Rank = 2;
        EmpireOfficers.RefreshBonus(fleet);
        Assert.AreNotSame(bonus, fleet.OfficerBonus, "a new rank works it out again");
    }

    [TestMethod]
    public void FocusedFireAndLastStandAddDamageToEachShot()
    {
        (Fleet fleet, Ship ship, Officer admiral) = Led();
        float Shot() => Projectile.Create(ship.Weapons[0], ship, ship.Position, Vectors.Up, null, playSound: false).DamageAmount;
        Perks(fleet, admiral);
        float plain = Shot();
        Perks(fleet, admiral, "FocusedFire");
        AssertEqual(0.01f, plain * 1.10f, Shot(), "+10%");

        Perks(fleet, admiral, "LastStand");
        AssertEqual(0.01f, plain, Shot(), "a healthy ship gets no Last stand");
    }

    [TestMethod]
    public void LastStandAddsDamageBelowHalfHealth()
    {
        (Fleet fleet, Ship ship, Officer admiral) = Led();
        Perks(fleet, admiral, "LastStand");
        AssertEqual(0f, ship.OfficerBonus.DamageFor(ship), "healthy");
        foreach (ShipModule m in ship.Modules)
            m.SetHealth(m.ActualMaxHealth * 0.3f, "test");
        ship.ShipStatusChange();
        Assert.IsTrue(ship.HealthPercent < 0.5f, $"setup: badly damaged ({ship.HealthPercent})");
        AssertEqual(0.25f, ship.OfficerBonus.DamageFor(ship), "+25% below half health");
    }

    [TestMethod]
    public void TacticalGeniusDoublesTheTacticalPerks()
    {
        (Fleet fleet, Ship ship, Officer admiral) = Led();
        Perks(fleet, admiral, "FocusedFire", "DamageControl", "TacticalGenius");
        AssertEqual(0.20f, ship.OfficerBonus.Damage, "Tactical, doubled");
        AssertEqual(0.25f, ship.OfficerBonus.Repair, "Defensive, as it is");
    }

    [TestMethod]
    public void InspiringLeaderDoublesTheRankExperienceBonus()
    {
        (Fleet fleet, _, Officer admiral) = Led(rank: 3);
        Perks(fleet, admiral, "InspiringLeader");
        AssertEqual(2f * EmpireOfficers.RankBonus(admiral), fleet.OfficerXpBonus);
    }

    [TestMethod]
    public void LongRangeTargetingAddsRange()
    {
        (Fleet fleet, Ship ship, Officer admiral) = Led();
        Weapon weapon = ship.Weapons[0];
        Perks(fleet, admiral);
        float without = weapon.ActualRange;
        Perks(fleet, admiral, "LongRange");
        AssertEqual(1f, without + 0.10f * weapon.BaseRange, weapon.ActualRange, "+10% of the base range");
        var shot = Projectile.Create(weapon, ship, ship.Position, Vectors.Up, null, playSound: false);
        Perks(fleet, admiral);
        var plainShot = Projectile.Create(weapon, ship, ship.Position, Vectors.Up, null, playSound: false);
        AssertEqual(1f, plainShot.Range + 0.10f * weapon.BaseRange, shot.Range, "and the shot flies that much farther");
    }

    [TestMethod]
    public void TargetLockCutsTheAimingError()
    {
        (float without, float with) = Measure("TargetLock", s => s.Weapons[0].BaseTargetError(0f));
        Assert.IsTrue(without > 0f, "setup: the weapon has an aiming error");
        AssertEqual(0.001f, without * 0.75f, with);
    }

    [TestMethod]
    public void RapidFireShortensTheWaitForTheNextShot()
    {
        MethodInfo prepare = typeof(Weapon).GetMethod("PrepareToFire", BindingFlags.Instance | BindingFlags.NonPublic)!;
        float Cooldown(Ship s)
        {
            Weapon w = s.Weapons[0];
            w.CooldownTimer = 0f;
            prepare.Invoke(w, null);
            return w.CooldownTimer;
        }
        (float without, float with) = Measure("RapidFire", Cooldown);
        AssertEqual(0.001f, without / 1.10f, with);
    }

    [TestMethod]
    public void DamageControlTeamsRepairFaster()
    {
        (float without, float with) = Measure("DamageControl", s => s.RepairRate);
        AssertEqual(0.01f, without * 1.25f, with);
    }

    [TestMethod]
    public void TightFormationAndRapidResponseAddSpeed()
    {
        (float stl, float stlWith) = Measure("TightFormation", s => s.MaxSTLSpeed);
        Assert.IsTrue(stlWith > stl * 1.05f, $"sub-light {stlWith} vs {stl}");
        (float ftl, float ftlWith) = Measure("RapidResponse", s => s.MaxFTLSpeed);
        Assert.IsTrue(ftlWith > ftl * 1.1f, $"warp {ftlWith} vs {ftl}");
    }

    [TestMethod]
    public void HoldTheLineStrengthensShields()
    {
        (float without, float with) = Measure("HoldTheLine", s => s.ShieldMax);
        Assert.IsTrue(without > 0f, "setup: shields");
        // +15% of the shields' own power; the flat boost of shield amplifiers is added after, as it is
        Assert.IsTrue(with > without * 1.05f && with <= without * 1.15f + 1f, $"{with} vs {without}");
    }

    [TestMethod]
    public void ShieldsUpRechargesShieldsFaster()
    {
        MethodInfo recharge = typeof(ShipModule).GetMethod("RechargeShields", BindingFlags.Instance | BindingFlags.NonPublic)!;
        float Recharged(Ship s)
        {
            ShipModule shield = s.GetShields().First();
            return (float)recharge.Invoke(shield, new object[] { 0f, 1_000_000f, new FixedSimTime(1f) })!;
        }
        (float without, float with) = Measure("ShieldsUp", Recharged);
        Assert.IsTrue(without > 0f, "setup: the shield recharges");
        AssertEqual(0.01f, without * 1.25f, with);
    }

    [TestMethod]
    public void ReinforcedHullsLetArmourTakeLessDamage()
    {
        Ship shooter = SpawnShip(Warship, Enemy, new Vector2(-20_000f, 0f));
        float Lost(Ship s)
        {
            PropertyInfo power = typeof(ShipModule).GetProperty(nameof(ShipModule.ShieldPower))!;
            foreach (ShipModule shield in s.GetShields())
                power.SetValue(shield, 0f); // the shot reaches the armour
            ShipModule armour = s.Modules.Find(m => m.ShieldPowerMax <= 0f && m.Active && m.ActualMaxHealth > 50f);
            armour.SetHealth(armour.ActualMaxHealth, "test");
            var shot = Projectile.Create(shooter.Weapons[0], shooter, shooter.Position, Vectors.Up, null, playSound: false);
            armour.Damage(shot, 20f, out _);
            return armour.ActualMaxHealth - armour.Health;
        }
        (float without, float with) = Measure("ReinforcedHulls", Lost);
        Assert.IsTrue(without > 0f, "setup: the armour takes damage");
        AssertEqual(0.05f, without / 1.15f, with);
    }

    [TestMethod]
    public void VeteranCrewsGiveEachShipOneLevelOnceInItsLife()
    {
        (Fleet fleet, Ship ship, Officer admiral) = Led();
        int level = ship.Level;
        Perks(fleet, admiral, "VeteranCrews");
        AssertEqual(level + 1, ship.Level, "a level for serving under the admiral");
        fleet.RemoveShip(ship, clearOrders: true);
        fleet.AddShip(ship);
        EmpireOfficers.RefreshBonus(fleet);
        AssertEqual(level + 1, ship.Level, "leaving and joining again gives no more");
        Assert.IsTrue(ship.VeteranCrewsGiven);
    }

    // a cadet of the pool aboard the ship's flank, so the admiral's perks reach it
    void CadetOn(Fleet fleet, Ship ship)
    {
        Cadet cadet = Player.Officers.NewCadet(Player);
        Assert.IsTrue(EmpireOfficers.AssignCadet(Player, cadet, fleet, fleet.FlankOf(ship)), "setup: a cadet on the ship's flank");
    }

    // the admiral has chosen every perk of ranks 1 to `through`: the Command one, and at a rank with two also the Defensive
    static void ChosenThrough(Officer admiral, int through)
    {
        admiral.Perks.Clear();
        for (int rank = 1; rank <= through; ++rank)
        {
            admiral.Perks.Add(AdmiralPerks.Of(rank, PerkBranch.Command).Id);
            if (AdmiralPerks.PicksAt(rank) > 1)
                admiral.Perks.Add(AdmiralPerks.Of(rank, PerkBranch.Defensive).Id);
        }
    }

    [TestMethod]
    public void TheFirstFourRanksKeepTheirPerksAndTheSpecialsAreAtTheTopRankEight()
    {
        string[] old = { "TargetLock", "ShieldsUp", "AcademyMentor", "FocusedFire", "DamageControl", "TightFormation",
                         "LongRange", "ReinforcedHulls", "VeteranCrews", "RapidFire", "HoldTheLine", "RapidResponse" };
        for (int i = 0; i < old.Length; ++i)
            AssertEqual(i / 3 + 1, AdmiralPerks.Find(old[i]).Rank, $"{old[i]} stays at its rank, so old saves line up");
        foreach (string special in new[] { "TacticalGenius", "LastStand", "InspiringLeader" })
            AssertEqual(8, AdmiralPerks.Find(special).Rank, $"{special} is a rank 8 perk");
        Assert.IsTrue(ResourceManager.AdmiralPerks.All(p => p.Rank <= EmpireOfficers.MaxRank), "no perk above the top rank");
    }

    [TestMethod]
    public void TheLastThreeRanksTakeTwoPerksAndTheOthersOne()
    {
        for (int rank = 1; rank <= EmpireOfficers.MaxRank; ++rank)
            AssertEqual(rank >= 6 ? 2 : 1, AdmiralPerks.PicksAt(rank), $"rank {rank}: two at ranks 6 to 8, the last three of eight");

        (Fleet fleet, _, Officer admiral) = Led(rank: 6);
        ChosenThrough(admiral, 5);
        AssertEqual(6, AdmiralPerks.NextChoiceRank(admiral));
        Assert.IsTrue(EmpireOfficers.PickPerk(Player, admiral, PerkBranch.Tactical));
        AssertEqual(6, AdmiralPerks.NextChoiceRank(admiral), "one more to choose at rank 6");
        Assert.IsFalse(EmpireOfficers.PickPerk(Player, admiral, PerkBranch.Tactical), "not the same perk twice");
        Assert.IsTrue(EmpireOfficers.PickPerk(Player, admiral, PerkBranch.Command));
        AssertEqual(0, AdmiralPerks.NextChoiceRank(admiral), "two chosen: rank 6 is done");
        Assert.IsFalse(EmpireOfficers.PickPerk(Player, admiral, PerkBranch.Defensive), "and no third");
        AssertEqual(0.001f, 0.25f, fleet.OfficerBonus.TurnRate, "Evasive manoeuvres, rank 6's Tactical perk");
    }

    [TestMethod]
    public void TheTwoPickRanksAreCountedFromTheEndOfAModsRankFile()
    {
        FieldInfo file = typeof(ResourceManager).GetField("AdmiralRankFile", BindingFlags.Static | BindingFlags.NonPublic)!;
        object was = file.GetValue(null);
        try
        {
            file.SetValue(null, new AdmiralRankFile
            {
                Ranks = new[] { new AdmiralRank { NameId = 5478 }, new AdmiralRank { NameId = 5479, Xp = 10f },
                                new AdmiralRank { NameId = 5480, Xp = 20f }, new AdmiralRank { NameId = 5481, Xp = 30f } },
            });
            CollectionAssert.AreEqual(new[] { 1, 2, 2, 2 }, new[] { 1, 2, 3, 4 }.Select(AdmiralPerks.PicksAt).ToArray(),
                                      "four ranks: two picks at ranks 2 to 4");
        }
        finally
        {
            file.SetValue(null, was);
        }
    }

    [TestMethod]
    public void AnOldSavesAdmiralAboveTheTopRankBecomesTheTopRankKeepingItsPerksAndExperience()
    {
        (Fleet fleet, _, Officer admiral) = Led(rank: 1);
        admiral.Rank = 10; // as in a save from the ten ranks of old
        admiral.Experience = 25000f;
        string[] perks = { "TargetLock", "FocusedFire", "TacticalGenius" };
        Perks(fleet, admiral, perks);
        EmpireOfficers.UpdateTurn(Player);
        AssertEqual(EmpireOfficers.MaxRank, admiral.Rank, "the new top rank");
        AssertEqual(25000f, admiral.Experience, "its experience kept");
        CollectionAssert.IsSubsetOf(perks, admiral.Perks.ToArray(), "and its perks");
        AssertEqual(0.001f, 0.2f, fleet.OfficerBonus.Damage, "still in effect: Focused fire, doubled by Tactical genius");
    }

    [TestMethod]
    public void TheSecondPickOfARankKeepsTheChoicesTimerAndTheAutoPickChoosesBoth()
    {
        (Fleet fleet, _, Officer admiral) = Led(rank: 8);
        ChosenThrough(admiral, 7);
        EmpireOfficers.UpdateStep(Player);
        EmpireOfficers.FleetChanged(Player);
        EmpireOfficers.UpdateStep(Player);
        float asked = admiral.PerkChoiceSince;
        Assert.IsTrue(asked > 0f, "asked");
        EmpireOfficers.PickPerk(Player, admiral, PerkBranch.Command);
        AssertEqual(asked, admiral.PerkChoiceSince, "the second pick waits on the same timer");

        Turns(G.PerkAutoPickTurns);
        EmpireOfficers.UpdateTurn(Player);
        AssertEqual(2, AdmiralPerks.TakenAt(admiral, 8), "the auto-pick takes the one left");
        AssertEqual(0f, admiral.PerkChoiceSince);

        // from none chosen, the auto-pick takes both: the temperament's, then another
        using var always = FollowAlways();
        ChosenThrough(admiral, 7);
        admiral.Temperament = Temperament.Methodical;
        admiral.PerkChoiceSince = UState.StarDate - G.PerkAutoPickTurns * 0.1f - 0.1f;
        EmpireOfficers.FleetChanged(Player);
        EmpireOfficers.UpdateStep(Player);
        AssertEqual(2, AdmiralPerks.TakenAt(admiral, 8), "both");
        Assert.IsTrue(AdmiralPerks.Has(admiral, AdmiralPerks.Of(8, PerkBranch.Command)), "a Methodical admiral's Command perk");
    }

    [TestMethod]
    public void AnAIAdmiralChoosesBothPerksOfATopRankAtOnce()
    {
        Enemy.data.DiplomaticPersonality = new DTrait { Name = "Aggressive" };
        Fleet fleet = Enemy.CreateFleet(1, null);
        fleet.AddShip(SpawnShip(Warship, Enemy, new Vector2(-300_000f, 0f)));
        typeof(Fleet).GetProperty(nameof(Fleet.Kept))!.SetValue(fleet, true); // a fleet the AI keeps between tasks
        fleet.Update(FixedSimTime.Zero);
        using var always = FollowAlways();
        Enemy.Officers = new EmpireOfficers();
        Officer admiral = Enemy.Officers.Recruit(Enemy);
        admiral.Rank = 7;
        admiral.Temperament = Temperament.Bold;
        EmpireOfficers.UpdateTurn(Enemy);
        Assert.AreSame(admiral, fleet.Admiral, "setup");
        AssertEqual(1 + 1 + 1 + 1 + 1 + 2 + 2, admiral.Perks.Count, "one perk each at ranks 1 to 5, two at 6 and 7");
        CollectionAssert.IsSubsetOf(new[] { "TargetLock", "EvasiveManoeuvres", "HeavyOrdnance" }, admiral.Perks.ToArray(),
                                    "a Bold admiral's Tactical perks, and one more at each of ranks 6 and 7");
    }

    [TestMethod]
    public void AnOldSavesRankFiveSpecialIsRankEightsAndItsAdmiralChoosesTheNewRankFivePerk()
    {
        (Fleet fleet, Ship ship, Officer admiral) = Led(rank: 5);
        Perks(fleet, admiral, "TargetLock", "FocusedFire", "LongRange", "RapidFire", "TacticalGenius"); // as an old save has them
        AssertEqual(5, AdmiralPerks.NextChoiceRank(admiral), "its rank 5 perk is the new one to choose");
        AssertEqual(0.001f, 0.20f, ship.OfficerBonus.Damage, "and it keeps its special: the Tactical perks still doubled");
        admiral.Rank = 8;
        ChosenThrough(admiral, 7);
        admiral.Perks.Add("TacticalGenius");
        AssertEqual(8, AdmiralPerks.NextChoiceRank(admiral));
        Assert.IsTrue(EmpireOfficers.PickPerk(Player, admiral, PerkBranch.Defensive));
        AssertEqual(0, AdmiralPerks.NextChoiceRank(admiral), "the special it had is one of rank 8's two");
    }

    [TestMethod]
    public void SensorSweepWidensTheSensorRange()
    {
        (float without, float with) = Measure("SensorSweep", s => s.SensorRange);
        AssertEqual(1f, without * 1.25f, with);
    }

    [TestMethod]
    public void CountermeasuresAddToTheShipsEcm()
    {
        (float without, float with) = Measure("MissileDecoys", s => s.ECMValue);
        AssertEqual(0.001f, System.Math.Min(1f, without + 0.15f), with);
    }

    [TestMethod]
    public void EvasiveManoeuvresTurnTheShipsFaster()
    {
        (float without, float with) = Measure("EvasiveManoeuvres", s => s.Stats.GetTurnRadsPerSec(s.Level));
        Assert.IsTrue(without > 0f && without * 1.25f < Ship.MaxTurnRadians, $"setup: {without}");
        AssertEqual(0.0001f, without * 1.25f, with);
    }

    [TestMethod]
    public void HeavyOrdnanceAndSupplyLinesAddOrdnanceAndItsResupply()
    {
        (float without, float with) = Measure("HeavyOrdnance", s => s.OrdinanceMax);
        Assert.IsTrue(without > 0f, "setup: the ship carries ordnance");
        AssertEqual(0.01f, without * 1.25f, with);
        (Fleet fleet, _, Officer admiral) = Led();
        Ship maker = SpawnShip(Fabricator, Player, new Vector2(20_000f, 5000f));
        fleet.AddShip(maker);
        CadetOn(fleet, maker); // its own flank, which the perks reach with a cadet
        Perks(fleet, admiral);
        float made = maker.OrdAddedPerSecond;
        Assert.IsTrue(made > 0f, "setup: the ship makes ordnance");
        Perks(fleet, admiral, "SupplyLines");
        AssertEqual(0.001f, made * 1.25f, maker.OrdAddedPerSecond, "supply lines: +25% ordnance made");
    }

    [TestMethod]
    public void QuickJumpShortensTheWarpSpool()
    {
        (float without, float with) = Measure("QuickJump", s => s.Stats.FTLSpoolTime);
        Assert.IsTrue(without > 0f, "setup");
        AssertEqual(0.001f, without * 0.75f, with);
    }

    [TestMethod]
    public void RepelBoardersMakesTheDefendersHitHarder()
    {
        (float without, float with) = Measure("RepelBoarders", s => s.BoardingDefenseFactor);
        AssertEqual(1f, without);
        AssertEqual(1.5f, with);
    }

    [TestMethod]
    public void TheMovementPerksReachTheWholeFleetWithNoCadetsTheOthersOnlyTheFlagshipsFlank()
    {
        LoadStarterShips("Corsair");
        Fleet fleet = Player.CreateFleet(1, null);
        string[] designs = { Warship, Carrier, "Corsair" }; // roles that the arrangement spreads over the flanks
        for (int i = 0; i < 6; ++i)
            fleet.AddShip(SpawnShip(designs[i % 3], Player, new Vector2(20_000f, 1500f * i)));
        fleet.AutoArrange();
        fleet.Update(FixedSimTime.Zero);
        Player.Officers = new EmpireOfficers();
        Officer admiral = Player.Officers.Recruit(Player);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(admiral, fleet.Admiral, "setup: the admiral leads");
        FleetFlank flagshipFlank = fleet.FlankOf(fleet.AdmiralShip);
        Ship outside = fleet.Ships.First(s => fleet.FlankOf(s) is var f && f != FleetFlank.None && f != flagshipFlank);
        Assert.AreEqual(0, fleet.CadetFlanks, "setup: no cadets");

        Perks(fleet, admiral);
        (float stl, float ftl, float spool) = (outside.MaxSTLSpeed, outside.MaxFTLSpeed, outside.Stats.FTLSpoolTime);
        fleet.UpdateSpeedLimit();
        (float fleetStl, float fleetFtl) = (fleet.STLSpeedLimit, fleet.FTLSpeedLimit);
        Assert.IsTrue(fleetStl > 0f && fleetFtl > 0f, $"setup: the fleet has speed limits ({fleetStl}, {fleetFtl})");

        Perks(fleet, admiral, "TightFormation", "RapidResponse", "QuickJump", "FocusedFire");
        Assert.IsTrue(outside.MaxSTLSpeed > stl * 1.05f, $"a ship outside the flagship's flank moves faster ({outside.MaxSTLSpeed} vs {stl})");
        Assert.IsTrue(outside.MaxFTLSpeed > ftl * 1.1f, "and is faster at warp");
        AssertEqual(0.001f, spool * 0.75f, outside.Stats.FTLSpoolTime, "and spools in 25% less time");
        AssertEqual(0f, outside.OfficerBonus.Damage, "the other perks do not reach it");
        AssertEqual(0.10f, fleet.AdmiralShip.OfficerBonus.Damage, "but reach the flagship's flank");
        fleet.UpdateSpeedLimit();
        Assert.IsTrue(fleet.STLSpeedLimit > fleetStl * 1.05f, $"the whole fleet moves faster ({fleet.STLSpeedLimit} vs {fleetStl})");
        Assert.IsTrue(fleet.FTLSpeedLimit > fleetFtl * 1.1f, $"and jumps faster ({fleet.FTLSpeedLimit} vs {fleetFtl})");

        Ship joining = SpawnShip(Warship, Player, new Vector2(20_000f, 12_000f));
        fleet.AddShip(joining);
        if (fleet.FlankOf(joining) is var jf && jf != FleetFlank.None && jf != flagshipFlank)
            AssertEqual(0.10f, joining.OfficerBonus?.StlSpeed ?? 0f, "a ship joining outside the reached flanks takes the movement perks");
        Assert.IsNotNull(joining.OfficerBonus, "a joining ship takes at least the movement perks");
    }

    // the module health the ship's crew repairs in one repair step, in combat or out of it
    static float Repaired(Ship ship, bool inCombat)
    {
        foreach (ShipModule m in ship.Modules)
            m.SetHealth(m.ActualMaxHealth * 0.2f, "test"); // far more damage than one step repairs
        ship.InCombat = inCombat;
        float before = ship.Modules.Sum(m => m.Health);
        typeof(Ship).GetMethod("Repair", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(ship, new object[] { new FixedSimTime(1f) });
        return ship.Modules.Sum(m => m.Health) - before;
    }

    [TestMethod]
    public void EmergencyRepairsLetShipsRepairInCombatAtAQuarterOfTheirRate()
    {
        (Fleet fleet, Ship ship, Officer admiral) = Led();
        Perks(fleet, admiral);
        AssertEqual(0f, Repaired(ship, inCombat: true), "setup: no repair in combat");
        float outOfCombat = Repaired(ship, inCombat: false);
        Assert.IsTrue(outOfCombat > 0f, "setup: it repairs out of combat");

        Perks(fleet, admiral, "EmergencyRepairs");
        AssertEqual(0.01f, outOfCombat * 0.25f, Repaired(ship, inCombat: true), "in combat, a quarter of its rate");
        AssertEqual(0.01f, outOfCombat, Repaired(ship, inCombat: false), "out of combat as before");

        Perks(fleet, admiral, "DamageControl", "EmergencyRepairs");
        AssertEqual(0.01f, outOfCombat * 1.25f, Repaired(ship, inCombat: false), "Damage control still adds 25% out of combat");
        AssertEqual(0.01f, outOfCombat * 1.25f * 0.25f, Repaired(ship, inCombat: true), "and the combat repair is a quarter of that");
    }

    [TestMethod]
    public void FocusedFireAddsDamageToABeam()
    {
        (Fleet fleet, Ship ship, Officer admiral) = Led();
        ShipModule emitter = ship.Modules.First(m => m.InstalledWeapon != null);
        Weapon laser = ResourceManager.CreateWeapon(UState, "LaserBeam", ship, emitter);
        float Beam() => new Beam(UState.CreateId(), laser, emitter.Position, emitter.Position + ship.Direction * 500f).DamageAmount;
        Perks(fleet, admiral);
        float plain = Beam();
        Assert.IsTrue(plain > 0f, "setup: the beam does damage");
        Perks(fleet, admiral, "FocusedFire");
        AssertEqual(0.01f, plain * 1.10f, Beam(), "+10%");
    }

    [TestMethod]
    public void CountermeasuresJamAMissileInFlight()
    {
        LoadStarterShips("Rocket Scout");
        (Fleet fleet, Ship target, Officer admiral) = Led();
        AdmiralPerk decoys = AdmiralPerks.Find("MissileDecoys");
        float amount = decoys.Amount;
        decoys.Amount = 1f; // a certain jam, so the test does not depend on the roll; no content gives ECM
        try
        {
            bool Jammed()
            {
                Ship launcher = SpawnShip("Rocket Scout", Enemy, target.Position + new Vector2(0f, 2500f));
                Weapon rocket = launcher.Weapons.First(w => w.Tag_Guided);
                Projectile missile = Projectile.Create(rocket, launcher, launcher.Position, -Vectors.Up, target.Modules[0], playSound: false);
                bool jammed = false;
                RunSimWhile((15, fatal: true), () => missile.Active, body: () => jammed |= missile.MissileAI.Jammed);
                launcher.InstantKill();
                return jammed;
            }
            Perks(fleet, admiral);
            AssertEqual(0f, target.ECMValue, "setup: the ship has no ECM of its own");
            Assert.IsFalse(Jammed(), "without the perk the missile keeps its lock");
            Perks(fleet, admiral, "MissileDecoys");
            Assert.IsTrue(Jammed(), "with it the missile loses its lock");
        }
        finally
        {
            decoys.Amount = amount;
        }
    }

    [TestMethod]
    public void FlightDeckDrillsReadyTheNextFighterFaster()
    {
        (Fleet fleet, _, Officer admiral) = Led();
        Ship carrier = SpawnShip(Carrier, Player, new Vector2(20_000f, 5000f));
        fleet.AddShip(carrier);
        CadetOn(fleet, carrier);
        ShipModule hangar = carrier.Carrier.AllFighterHangars.First();
        float Waited(params string[] perks)
        {
            Perks(fleet, admiral, perks);
            hangar.HangarTimer = 10f;
            hangar.Update(new FixedSimTime(1f));
            return 10f - hangar.HangarTimer;
        }
        AssertEqual(0.001f, 1f, Waited(), "setup: a second a second");
        AssertEqual(0.001f, 1.25f, Waited("FlightDeckDrills"), "+25%");
    }
}

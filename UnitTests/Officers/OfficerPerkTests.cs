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

    public OfficerPerkTests()
    {
        LoadStarterShips(Warship);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        AddHomeWorldToEmpire(new Vector2(400_000f), Player);
        AddHomeWorldToEmpire(new Vector2(-400_000f), Enemy);
        UState.P.EnableOfficers = true;
    }

    GamePlayGlobals G => GlobalStats.Defaults;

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
        AssertEqual(15, perks.Length);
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

    [TestMethod]
    public void TheAIChoosesByPersonalityThenEconomyThenTheFleetsRole()
    {
        Enemy.data.DiplomaticPersonality = new DTrait { Name = "Aggressive" };
        AssertEqual(PerkBranch.Tactical, AdmiralPerks.PreferredBranch(Enemy, null), "aggressive");
        Enemy.data.DiplomaticPersonality = new DTrait { Name = "Ruthless" };
        AssertEqual(PerkBranch.Tactical, AdmiralPerks.PreferredBranch(Enemy, null), "ruthless");
        Enemy.data.DiplomaticPersonality = new DTrait { Name = "Pacifist" };
        AssertEqual(PerkBranch.Defensive, AdmiralPerks.PreferredBranch(Enemy, null), "pacifist");
        Enemy.data.DiplomaticPersonality = new DTrait { Name = "Honorable" };
        AssertEqual(PerkBranch.Defensive, AdmiralPerks.PreferredBranch(Enemy, null), "honorable");

        Enemy.data.DiplomaticPersonality = new DTrait { Name = "Cunning" };
        Enemy.data.EconomicPersonality = new ETrait { Name = "Expansionists" };
        AssertEqual(PerkBranch.Command, AdmiralPerks.PreferredBranch(Enemy, null), "cunning expansionists build");
        Enemy.data.EconomicPersonality = new ETrait { Name = "Militarists" };
        AssertEqual(PerkBranch.Tactical, AdmiralPerks.PreferredBranch(Enemy, null), "cunning militarists");
        Enemy.data.EconomicPersonality = new ETrait { Name = "Generalists" };
        AssertEqual(PerkBranch.Defensive, AdmiralPerks.PreferredBranch(Enemy, null), "otherwise a fleet with no task defends");
    }

    [TestMethod]
    public void AnAIAdmiralChoosesItsPerkAtOnce()
    {
        Enemy.data.DiplomaticPersonality = new DTrait { Name = "Aggressive" };
        var task = new MilitaryTask(AddDummyPlanet(new Vector2(-300_000f)), Enemy, MilitaryTaskImportance.Normal);
        var ships = new Array<Ship> { SpawnShip(Warship, Enemy, new Vector2(-300_000f, 0f)) };
        typeof(MilitaryTask).GetMethod("CreateFleet", BindingFlags.Instance | BindingFlags.NonPublic, null,
                                       new[] { typeof(Array<Ship>), typeof(string) }, null)!.Invoke(task, new object[] { ships, "Test Fleet" });
        Fleet fleet = task.Fleet;
        task.EndTask();
        fleet.Update(FixedSimTime.Zero);
        EmpireOfficers.UpdateTurn(Enemy);
        Officer admiral = fleet.Admiral;
        Assert.IsNotNull(admiral, "setup");
        CollectionAssert.AreEqual(new[] { "TargetLock" }, admiral.Perks.ToArray(), "an aggressive empire's rank 1 Tactical perk");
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
        AssertEqual(AdmiralPerks.Of(1, AdmiralPerks.PreferredBranch(Player, fleet)).Id, admiral.Perks[0], "by the same rule as the AI");
        AssertEqual(0f, admiral.PerkChoiceSince, "no choice waits");
    }

    [TestMethod]
    public void ThePlayerChoosesThePerkOfABranchAndANewRankBringsTheNextChoice()
    {
        (Fleet fleet, Ship ship, Officer admiral) = Led();
        Assert.IsTrue(EmpireOfficers.PickPerk(Player, admiral, PerkBranch.Command));
        CollectionAssert.AreEqual(new[] { "AcademyMentor" }, admiral.Perks.ToArray());
        Assert.IsFalse(EmpireOfficers.PickPerk(Player, admiral, PerkBranch.Tactical), "no second perk at the same rank");
        AssertEqual(0.25f + EmpireOfficers.RankBonus(admiral), fleet.OfficerXpBonus, "Academy mentor: +25% fleet experience");

        EmpireOfficers.UpdateStep(Player); // the pick's own change handled
        EmpireOfficers.AddFleetXp(fleet, G.AdmiralRank2Xp);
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
}

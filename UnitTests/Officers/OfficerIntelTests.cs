using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Fleets;
using Ship_Game.Officers;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Officers;

/// <summary>
/// Enemy admirals as the player's spies know them (infiltration level, or the legacy agents' moles): unknown, then
/// name, rank and nickname, then perks too. Nemeses: the enemy admiral whose fleet took an admiral's flagship goes in
/// its record, is marked when the player looks at it, and the player is told when they meet again; the AI's too.
/// </summary>
[TestClass]
public class OfficerIntelTests : StarDriveTest
{
    const string Warship = "Terran-Prototype";
    readonly Planet EnemyHome;

    public OfficerIntelTests()
    {
        LoadStarterShips(Warship);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        AddHomeWorldToEmpire(new Vector2(400_000f), Player);
        EnemyHome = AddHomeWorldToEmpire(new Vector2(-400_000f), Enemy);
        UState.P.EnableOfficers = true;
        UState.P.UseLegacyEspionage = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Player.Officers = new EmpireOfficers();
        Enemy.Officers = new EmpireOfficers();
    }

    Notification[] Notifications => ((Array<Notification>)typeof(NotificationManager)
        .GetField("NotificationList", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Universe.NotificationManager)).ToArray();

    (Fleet Fleet, Officer Admiral) Led(Empire owner, float y)
    {
        Fleet fleet = owner.CreateFleet(1, null);
        for (int i = 0; i < 2; ++i)
            fleet.AddShip(SpawnShip(Warship, owner, new Vector2(20_000f * (owner == Player ? 1f : -1f), y + 1000f * i)));
        fleet.Update(FixedSimTime.Zero);
        if (!owner.isPlayer)
            typeof(Fleet).GetProperty(nameof(Fleet.Kept))!.SetValue(fleet, true);
        Officer admiral = owner.Officers.Recruit(owner);
        EmpireOfficers.UpdateTurn(owner);
        Assert.AreSame(admiral, fleet.Admiral, "setup: the admiral leads");
        return (fleet, admiral);
    }

    void Infiltration(byte level) => Player.GetEspionage(Enemy).SetInfiltrationLevelTo(level);

    [TestMethod]
    public void TheEnemyAdmiralLineShowsASmallFaceWhenItsNameIsShown()
    {
        (Fleet fleet, Officer enemy) = Led(Enemy, 0f);
        Ship ship = fleet.Ships[0];
        var label = new EnemyAdmiralLabel();
        Infiltration(1);
        Assert.IsNull(label.FaceFor(Player, ship), "unknown: no face");
        Infiltration(2);
        UState.StarDate += 1f; // a new turn: the line is made again
        SubTexture face = label.FaceFor(Player, ship);
        Assert.IsNotNull(face, "its name shown: a face");
        Assert.AreSame(OfficerPortraits.Of(Enemy, enemy.Name), face, "the admiral's, of its own race");
        EmpireOfficers.Release(fleet, evenLocked: true);
        Enemy.Officers.Version++;
        Assert.IsNull(label.FaceFor(Player, ship), "no admiral: no face");
        (Fleet mine, Officer _) = Led(Player, 5000f);
        Assert.IsNull(new EnemyAdmiralLabel().FaceFor(Player, mine.Ships[0]), "none for our own admirals' ships");
    }

    [TestMethod]
    public void TheInfiltrationLevelShowsTheEnemyAdmiralsNameThenItsPerks()
    {
        (Fleet fleet, Officer enemy) = Led(Enemy, 0f);
        Ship ship = fleet.Ships[0];
        string line(string text) => string.Format(Localizer.Token(GameText.FleetAdmiralLine), text);

        Infiltration(1);
        AssertEqual(AdmiralIntel.None, EmpireOfficers.IntelOn(Player, Enemy));
        AssertEqual(line(Localizer.Token(GameText.EnemyAdmiralUnknown)), EmpireOfficers.EnemyAdmiralText(Player, ship), "no spying: unknown");

        Infiltration(2);
        string named = EmpireOfficers.EnemyAdmiralText(Player, ship);
        StringAssert.Contains(named, enemy.FullName, "its name");
        StringAssert.Contains(named, EmpireOfficers.RankName(enemy.Rank), "and rank");
        Assert.IsFalse(named.Contains(string.Format(Localizer.Token(GameText.EnemyAdmiralPerks), "")), "not its perks yet");

        Infiltration(4);
        string perk = AdmiralPerks.Find(enemy.Perks[0]).Name;
        StringAssert.Contains(EmpireOfficers.EnemyAdmiralText(Player, ship), perk, "strong spying: its perks too");

        Assert.IsNull(EmpireOfficers.EnemyAdmiralText(Player, SpawnShip(Warship, Player, new Vector2(30_000f))), "none for our own ships");
    }

    [TestMethod]
    public void WithLegacyAgentsTheMolesOnTheirPlanetsCount()
    {
        UState.P.UseLegacyEspionage = true;
        AssertEqual(AdmiralIntel.None, EmpireOfficers.IntelOn(Player, Enemy), "no mole");
        Player.data.MoleList.Add(new Mole { PlanetId = EnemyHome.Id });
        AssertEqual(AdmiralIntel.Name, EmpireOfficers.IntelOn(Player, Enemy), "one mole: its admirals' names");
        Player.data.MoleList.Add(new Mole { PlanetId = EnemyHome.Id });
        Player.data.MoleList.Add(new Mole { PlanetId = EnemyHome.Id });
        AssertEqual(AdmiralIntel.Perks, EmpireOfficers.IntelOn(Player, Enemy), "three: their perks too");
    }

    [TestMethod]
    public void TheEnemyAdmiralWhoseFleetTookTheFlagshipIsTheNemesisAndTheyMeetAgain()
    {
        (Fleet mine, Officer admiral) = Led(Player, 0f);
        (Fleet theirs, Officer enemy) = Led(Enemy, 0f);
        Ship flagship = mine.AdmiralShip;
        flagship.SetLastDamagedBy(theirs.Ships[0]); // the last blow from the enemy admiral's fleet
        flagship.InstantKill();
        mine.Update(FixedSimTime.Zero);
        AssertEqual(enemy.Id, admiral.NemesisId, "its nemesis");
        Assert.AreSame(Enemy, admiral.NemesisEmpire);
        AssertEqual(enemy.Name, admiral.NemesisName);
        Assert.IsTrue(admiral.RecordCopy().Any(l => l.TextId == (int)GameText.RecNemesisMade && l.Words().Contains(enemy.Name)), "in its service record");

        Infiltration(2);
        StringAssert.Contains(EmpireOfficers.EnemyAdmiralText(Player, theirs.Ships[0]),
                              string.Format(Localizer.Token(GameText.EnemyAdmiralNemesis), admiral.Name), "marked when the player looks at it");

        // the admiral back with a fleet, which meets its nemesis's
        admiral.AwayUntil = 0f;
        Fleet again = Player.CreateFleet(2, null);
        Ship ship = SpawnShip(Warship, Player, new Vector2(50_000f, 0f));
        again.AddShip(ship);
        again.Update(FixedSimTime.Zero);
        again.Admiral = admiral;
        ship.AI.PotentialTargets = new[] { theirs.Ships[0] };
        ship.InCombat = true;
        again.Update(new FixedSimTime(1f)); // the battle starts
        AssertEqual(1, Notifications.Count(n => n.Message == string.Format(Localizer.Token(GameText.NemesisMetNotify), admiral.FullName, enemy.FullName, again.Name)),
                    "the player is told they meet again");
    }

    [TestMethod]
    public void TheAIKeepsItsNemesesTheSameWay()
    {
        (Fleet mine, Officer admiral) = Led(Player, 0f);
        (Fleet theirs, Officer enemy) = Led(Enemy, 0f);
        Ship flagship = theirs.AdmiralShip;
        flagship.SetLastDamagedBy(mine.Ships[0]);
        flagship.InstantKill();
        theirs.Update(FixedSimTime.Zero);
        AssertEqual(admiral.Id, enemy.NemesisId, "the AI admiral's nemesis is ours");
        Assert.AreSame(Player, enemy.NemesisEmpire);
    }
}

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
/// Earned nicknames: a big win (the enemy lost NicknameWinRatio times our loss, or we won outnumbered, or won defending
/// our system) gives the admiral a title from the system's name, by the kind of win and its temperament; a later,
/// bigger win replaces it, a smaller one does not. AI admirals earn them too.
/// </summary>
[TestClass]
public class OfficerNicknameTests : StarDriveTest
{
    const string Warship = "Terran-Prototype";
    readonly Planet Home;

    public OfficerNicknameTests()
    {
        LoadStarterShips(Warship);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        Home = AddHomeWorldToEmpire(new Vector2(400_000f), Player);
        AddHomeWorldToEmpire(new Vector2(-400_000f), Enemy);
        UState.P.EnableOfficers = true;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
    }

    Notification[] Notifications => ((Array<Notification>)typeof(NotificationManager)
        .GetField("NotificationList", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Universe.NotificationManager)).ToArray();

    (Fleet Fleet, Ship Ship, Officer Admiral) Led(Empire owner, Vector2 at)
    {
        Fleet fleet = owner.CreateFleet(1, null);
        Ship ship = SpawnShip(Warship, owner, at);
        fleet.AddShip(ship);
        fleet.Update(FixedSimTime.Zero);
        if (!owner.isPlayer)
            typeof(Fleet).GetProperty(nameof(Fleet.Kept))!.SetValue(fleet, true);
        owner.Officers = new EmpireOfficers();
        Officer admiral = owner.Officers.Recruit(owner);
        EmpireOfficers.UpdateTurn(owner);
        Assert.AreSame(admiral, fleet.Admiral, "setup: the admiral leads");
        return (fleet, ship, admiral);
    }

    static BattleResult Battle(float ourStart, float enemyStart, float enemyLost, float ourLost, bool defended = false, SolarSystem system = null)
        => new(ourStart, enemyStart, enemyLost, ourLost, defended, system);

    [TestMethod]
    public void ABigWinIsAClearWinOrAWinOutnumberedOrDefendingOurSystem()
    {
        AssertEqual(WinKind.Attack, EmpireOfficers.BigWin(Battle(100, 100, 60, 20)), "the enemy lost three times as much");
        AssertEqual(WinKind.None, EmpireOfficers.BigWin(Battle(100, 100, 30, 20)), "only one and a half times: no big win");
        AssertEqual(WinKind.Outnumbered, EmpireOfficers.BigWin(Battle(100, 200, 40, 30)), "won against twice our strength");
        AssertEqual(WinKind.Defence, EmpireOfficers.BigWin(Battle(100, 100, 40, 30, defended: true)), "won defending our system");
        AssertEqual(WinKind.None, EmpireOfficers.BigWin(Battle(100, 100, 10, 0)), "a skirmish: under a quarter of our strength");
        AssertEqual(WinKind.None, EmpireOfficers.BigWin(Battle(100, 200, 30, 40, defended: true)), "lost more than the enemy: no win");
    }

    [TestMethod]
    public void TheTitleFollowsTheKindOfWinAndTheTemperament()
    {
        AssertEqual(GameText.NicknameLion, EmpireOfficers.NicknamePattern(WinKind.Attack, Temperament.Bold));
        AssertEqual(GameText.NicknameHammer, EmpireOfficers.NicknamePattern(WinKind.Attack, Temperament.Methodical));
        AssertEqual(GameText.NicknameShield, EmpireOfficers.NicknamePattern(WinKind.Defence, Temperament.Cautious));
        AssertEqual(GameText.NicknameWall, EmpireOfficers.NicknamePattern(WinKind.Defence, Temperament.Methodical));
        AssertEqual(GameText.NicknameGhost, EmpireOfficers.NicknamePattern(WinKind.Outnumbered, Temperament.Bold));
    }

    [TestMethod]
    public void ABigWinEarnsANicknameAndOnlyABiggerOneReplacesIt()
    {
        (Fleet fleet, _, Officer admiral) = Led(Player, new Vector2(20_000f, 0f));
        admiral.Temperament = Temperament.Bold;
        SolarSystem first = Home.System;
        Assert.IsTrue(EmpireOfficers.JudgeBattle(fleet, Battle(100, 100, 60, 20, system: first)));
        AssertEqual(string.Format(Localizer.Token(GameText.NicknameLion), first.Name), admiral.Nickname, "the Lion of the system");
        AssertEqual($"{admiral.Name}, {admiral.Nickname}", admiral.FullName);
        StringAssert.Contains(admiral.Label, admiral.Nickname, "on the flagship's label");
        StringAssert.Contains(OfficersScreen.NameLine(admiral), admiral.Nickname, "on the Officers screen and the fleet screen's rows");
        Assert.IsTrue(Notifications.Any(n => n.Message.Contains(admiral.Nickname)), "the player is told");

        var other = new SolarSystem(UState, new Vector2(900_000f)) { Name = "Other" };
        Assert.IsFalse(EmpireOfficers.JudgeBattle(fleet, Battle(100, 100, 50, 10, system: other)), "a smaller win");
        StringAssert.Contains(admiral.Nickname, first.Name, "keeps its first nickname");
        Assert.IsTrue(EmpireOfficers.JudgeBattle(fleet, Battle(100, 250, 90, 40, system: other)), "a bigger win, outnumbered");
        AssertEqual(string.Format(Localizer.Token(GameText.NicknameGhost), "Other"), admiral.Nickname, "replaces it");
    }

    [TestMethod]
    public void AnAIAdmiralEarnsOneToo()
    {
        (Fleet fleet, _, Officer admiral) = Led(Enemy, new Vector2(-20_000f, 0f));
        Assert.IsTrue(EmpireOfficers.JudgeBattle(fleet, Battle(100, 100, 60, 20, system: Home.System)));
        Assert.IsNotNull(admiral.Nickname);
    }

    [TestMethod]
    public void AFleetsBattleIsMeasuredAtItsStartAndEnd()
    {
        (Fleet fleet, Ship ship, Officer admiral) = Led(Player, Home.Position + new Vector2(5000f, 0f));
        ship.System = Home.System; // defending the home system
        Ship enemy = SpawnShip(Warship, Enemy, Home.Position + new Vector2(8000f, 0f));
        ship.AI.PotentialTargets = new[] { enemy };
        ship.InCombat = true;
        fleet.Update(new FixedSimTime(11f)); // the battle starts: both sides' strength
        ship.AddKill(enemy); // our ship destroys the enemy's
        ship.InCombat = false;
        fleet.Update(FixedSimTime.Zero); // and it ends: judged
        AssertEqual(string.Format(Localizer.Token(EmpireOfficers.NicknamePattern(WinKind.Defence, admiral.Temperament)), Home.System.Name),
                    admiral.Nickname, "a win defending our system");
    }
}

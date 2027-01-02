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
/// Prisoners: when a major empire captures an admiral's flagship, the admiral is its prisoner for PrisonerTurns (one
/// more case of "away"); pirates, the Remnant and rebels take none, so their captures keep the normal away time. Once a
/// turn a prisoner may escape (PrisonerEscapeChance), and comes home when its captor is defeated or merged; the timer's
/// end brings it home as any away admiral. Prisoners count toward the rank caps but not the admiral limit.
/// </summary>
[TestClass]
public class OfficerPrisonerTests : StarDriveTest
{
    const string Warship = "Terran-Prototype";

    public OfficerPrisonerTests()
    {
        LoadStarterShips(Warship);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        AddHomeWorldToEmpire(new Vector2(400_000f), Player);
        AddHomeWorldToEmpire(new Vector2(-400_000f), Enemy);
        UState.P.EnableOfficers = true;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
    }

    OfficerSettings G => ResourceManager.OfficerSettings;
    void Turns(int turns) => UState.StarDate += turns * 0.1f;

    Notification[] Notifications => ((Array<Notification>)typeof(NotificationManager)
        .GetField("NotificationList", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Universe.NotificationManager)).ToArray();

    // the player's fleet of two warships led by a fresh admiral, whose flagship the enemy then boards and takes
    (Fleet Fleet, Officer Admiral) CaptureTheFlagship()
    {
        Fleet fleet = Player.CreateFleet(1, null);
        for (int i = 0; i < 2; ++i)
            fleet.AddShip(SpawnShip(Warship, Player, new Vector2(20_000f, 1000f * i)));
        fleet.Update(FixedSimTime.Zero);
        Player.Officers = new EmpireOfficers();
        Officer admiral = Player.Officers.Recruit(Player);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(admiral, fleet.Admiral, "setup: the admiral leads");
        Ship flagship = fleet.AdmiralShip;
        flagship.LoyaltyChangeFromBoarding(Enemy, addNotification: false);
        RunObjectsSim(TestSimStep); // the capture takes on the ship's update
        Assert.AreSame(Enemy, flagship.Loyalty, "setup: boarded");
        fleet.Update(FixedSimTime.Zero);
        EmpireOfficers.UpdateStep(Player, 1f);
        return (fleet, admiral);
    }

    [TestMethod]
    public void AnAdmiralWhoseFlagshipAMajorEmpireCapturesIsItsPrisonerForPrisonerTurns()
    {
        float before = UState.StarDate;
        (Fleet fleet, Officer admiral) = CaptureTheFlagship();
        Assert.AreSame(Enemy, admiral.HeldBy, "held by the captor");
        AssertEqual(1, admiral.TimesCaptured, "its record: captured once");
        AssertEqual(1, admiral.FlagshipsLost, "and a flagship lost");
        AssertEqual(0.001f, before + G.PrisonerTurns * 0.1f, admiral.AwayUntil, "for PrisonerTurns, not AdmiralLostTurns");
        Assert.IsFalse(EmpireOfficers.IsAvailable(admiral, UState.StarDate), "away");
        Assert.AreNotSame(admiral, fleet.Admiral, "it no longer leads the fleet");
        Assert.IsTrue(Notifications.Any(n => n.Message.Contains(admiral.Name) && n.Message.Contains(Enemy.data.Traits.Plural)), "told");
        AssertEqual(string.Format(Localizer.Token(GameText.OfficerStatusPrisoner), Enemy.data.Traits.Plural, G.PrisonerTurns),
                    OfficersScreen.StatusOf(Player, admiral, UState.StarDate, out bool away), "Prisoner of the ..., released in N turns");
        Assert.IsTrue(away, "shown in red");

        float was = G.PrisonerEscapeChance;
        G.PrisonerEscapeChance = 0f;
        try
        {
            Turns(G.PrisonerTurns - 1);
            EmpireOfficers.UpdateTurn(Player);
            Assert.AreSame(Enemy, admiral.HeldBy, "still held a turn before");
            Turns(1);
            EmpireOfficers.UpdateTurn(Player);
            Assert.IsNull(admiral.HeldBy, "the time up: free");
            Assert.IsTrue(EmpireOfficers.IsAvailable(admiral, UState.StarDate), "and back, by the admirals' return");
            AssertEqual(0f, admiral.AwayUntil);
        }
        finally
        {
            G.PrisonerEscapeChance = was;
        }
    }

    [TestMethod]
    public void PiratesTheRemnantAndRebelsTakeNoPrisonersTheAdmiralIsAwayAsUsual()
    {
        Enemy.IsFaction = true; // as pirates, the Remnant and rebels are
        try
        {
            float before = UState.StarDate;
            (_, Officer admiral) = CaptureTheFlagship();
            Assert.IsNull(admiral.HeldBy, "no prisoner");
            AssertEqual(0.001f, before + G.AdmiralLostTurns * 0.1f, admiral.AwayUntil, "the normal away time");
        }
        finally
        {
            Enemy.IsFaction = false;
        }
    }

    [TestMethod]
    public void APrisonerMayEscapeOnATurn()
    {
        (_, Officer admiral) = CaptureTheFlagship();
        float was = G.PrisonerEscapeChance;
        try
        {
            G.PrisonerEscapeChance = 0f;
            EmpireOfficers.UpdateTurn(Player);
            Assert.AreSame(Enemy, admiral.HeldBy, "no escape at a chance of 0");
            G.PrisonerEscapeChance = 1f;
            EmpireOfficers.UpdateTurn(Player);
            Assert.IsNull(admiral.HeldBy, "escaped");
            Assert.IsTrue(EmpireOfficers.IsAvailable(admiral, UState.StarDate), "and home");
            string escaped = string.Format(Localizer.Token(GameText.AdmiralEscapedNotify), admiral.Name, Enemy.data.Traits.Plural);
            Assert.IsTrue(Notifications.Any(n => n.Message == escaped), "told it escaped");
            string back = string.Format(Localizer.Token(GameText.AdmiralBackNotify), admiral.Name);
            Assert.IsFalse(Notifications.Any(n => n.Message == back), "and not told again that it is back");
        }
        finally
        {
            G.PrisonerEscapeChance = was;
        }
    }

    [TestMethod]
    public void APrisonerComesHomeWhenItsCaptorIsDefeated()
    {
        (_, Officer admiral) = CaptureTheFlagship();
        float was = G.PrisonerEscapeChance;
        G.PrisonerEscapeChance = 0f;
        try
        {
            Enemy.SetAsDefeated();
            EmpireOfficers.UpdateTurn(Player);
            Assert.IsNull(admiral.HeldBy, "its captor gone: free");
            Assert.IsTrue(EmpireOfficers.IsAvailable(admiral, UState.StarDate), "and home");
            string released = string.Format(Localizer.Token(GameText.AdmiralReleasedNotify), admiral.Name, Enemy.data.Traits.Plural);
            Assert.IsTrue(Notifications.Any(n => n.Message == released), "told");
        }
        finally
        {
            G.PrisonerEscapeChance = was;
        }
    }

    [TestMethod]
    public void APrisonerCountsTowardTheRankCapsButNotTheAdmiralLimit()
    {
        Player.Officers = new EmpireOfficers();
        Officer prisoner = Player.Officers.Recruit(Player);
        prisoner.Rank = EmpireOfficers.MaxRank; // the top rank, cap 1
        prisoner.HeldBy = Enemy;
        prisoner.AwayUntil = UState.StarDate + 5f;

        Fleet fleet = Player.CreateFleet(1, null);
        fleet.AddShip(SpawnShip(Warship, Player, new Vector2(20_000f)));
        fleet.Update(FixedSimTime.Zero);
        fleet.Admiral = Player.Officers.Recruit(Player);
        EmpireOfficers.AddFleetXp(fleet, EmpireOfficers.RankXp(EmpireOfficers.MaxRank));
        AssertEqual(EmpireOfficers.MaxRank - 1, fleet.Admiral.Rank, "the top rank's cap is held by the prisoner");

        while (Player.Officers.All.Count < EmpireOfficers.AdmiralLimit(Player))
            Player.Officers.Recruit(Player);
        Cadet cadet = Player.Officers.NewCadet(Player);
        EmpireOfficers.AddCadetXp(Player, cadet, EmpireOfficers.PromotionXp);
        Assert.IsFalse(Player.Officers.Cadets.ContainsRef(cadet), "at the limit with one held: room for a promotion");
        StringAssert.Contains(OfficersScreen.Header(Player),
                              string.Format(Localizer.Token(GameText.OfficersCount), Player.Officers.All.Count - 1, EmpireOfficers.AdmiralLimit(Player)),
                              "the header counts the admirals not held");
    }

    [TestMethod]
    public void TheTimersAreTheOfficerSettings()
    {
        int lostTurns = G.AdmiralLostTurns, prisonerTurns = G.PrisonerTurns;
        try
        {
            G.AdmiralLostTurns = 7;
            G.PrisonerTurns = 13;
            float before = UState.StarDate;
            (_, Officer held) = CaptureTheFlagship();
            AssertEqual(0.001f, before + 1.3f, held.AwayUntil, "a prisoner for the settings' PrisonerTurns");

            Enemy.IsFaction = true; // pirates, the Remnant and rebels: the injured time
            before = UState.StarDate;
            (_, Officer hurt) = CaptureTheFlagship();
            AssertEqual(0.001f, before + 0.7f, hurt.AwayUntil, "away for the settings' AdmiralLostTurns");
        }
        finally
        {
            Enemy.IsFaction = false;
            G.AdmiralLostTurns = lostTurns;
            G.PrisonerTurns = prisonerTurns;
        }
    }

    [TestMethod]
    public void InPlaytimeAnInjuredAdmiralIsAwayAboutFiveMinutesAPrisonerAboutTwenty()
    {
        float secondsPerTurn = GlobalStats.Defaults.TurnTimer; // a turn's seconds at normal speed
        AssertEqual(5f, secondsPerTurn, "setup: the game's turn is 5 seconds, 12 turns a minute");
        AssertEqual(5f, G.AdmiralLostTurns * secondsPerTurn / 60f, "injured: about 5 minutes");
        AssertEqual(20f, G.PrisonerTurns * secondsPerTurn / 60f, "captured: about 20 minutes");
        float serveItAll = (float)System.Math.Pow(1 - G.PrisonerEscapeChance, G.PrisonerTurns);
        AssertGreaterThan(serveItAll, 0.75f, "most prisoners stay the whole time: the escape chance is small");
        Assert.IsTrue(G.PrisonerEscapeChance > 0f, "but some escape");
    }
}

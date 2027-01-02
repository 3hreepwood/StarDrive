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
/// The player is told, by notifications that jump to the fleet and do not pause the game, when one of their admirals takes
/// a fleet, moves to a more important one, trades places, boards a new flagship, loses a flagship, is back, or ranks up.
/// The AI's admirals send none. The ring's label under the admiral's ship is made again only when the rank changes.
/// </summary>
[TestClass]
public class OfficerNotificationTests : StarDriveTest
{
    const string Warship = "Terran-Prototype";
    const string SmallWarship = "Corsair";

    public OfficerNotificationTests()
    {
        LoadStarterShips(Warship, SmallWarship);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        AddHomeWorldToEmpire(new Vector2(400_000f), Player);
        AddHomeWorldToEmpire(new Vector2(-400_000f), Enemy);
        UState.P.EnableOfficers = true;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
    }

    OfficerSettings G => ResourceManager.OfficerSettings;

    Notification[] Notifications => ((Array<Notification>)typeof(NotificationManager)
        .GetField("NotificationList", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Universe.NotificationManager)).ToArray();

    Fleet FleetOf(Empire owner, int key, int ships, string design = Warship)
    {
        Fleet fleet = owner.CreateFleet(key, null);
        for (int i = 0; i < ships; ++i)
            fleet.AddShip(SpawnShip(design, owner, new Vector2(20_000f * key, 1000f * i) * (owner == Player ? 1f : -1f)));
        fleet.Update(FixedSimTime.Zero);
        return fleet;
    }

    Officer[] Admirals(Empire owner, params int[] ranks)
    {
        owner.Officers = new EmpireOfficers();
        var all = new Officer[ranks.Length];
        for (int i = 0; i < ranks.Length; ++i)
        {
            all[i] = owner.Officers.Recruit(owner);
            all[i].Rank = ranks[i];
        }
        return all;
    }

    void Turns(int turns) => UState.StarDate += turns * 0.1f;

    // one of the notifications tells this, with all these words
    void AssertTold(string what, params string[] words)
    {
        bool told = System.Array.Exists(Notifications, n => System.Array.TrueForAll(words, w => n.Message.Contains(w)));
        string all = string.Join(" | ", System.Array.ConvertAll(Notifications, n => n.Message));
        Assert.IsTrue(told, $"{what}: no notification with {string.Join(", ", words)} in: {all}");
    }

    [TestMethod]
    public void TakingAFleetIsToldAndTheNotificationJumpsToTheFleetWithoutPausing()
    {
        Fleet fleet = FleetOf(Player, 1, 2);
        Officer admiral = Admirals(Player, 1)[0];
        EmpireOfficers.UpdateTurn(Player);
        string takes = string.Format(Localizer.Token(GameText.AdmiralTakesFleetNotify), admiral.Name, admiral.Rank, fleet.Name);
        Notification told = System.Array.Find(Notifications, n => n.Message == takes);
        Assert.IsNotNull(told, "taking the fleet is told");
        AssertEqual("SnapToFleet", told.Action);
        Assert.AreSame(fleet, told.ReferencedItem1, "a click jumps to the fleet");
        Assert.IsFalse(told.Pause, "it does not pause the game");
    }

    [TestMethod]
    public void TheAIsAdmiralsSendNoNotifications()
    {
        // a fleet the AI keeps between tasks, made by a military task as OfficerTests does
        var task = new MilitaryTask(AddDummyPlanet(new Vector2(-300_000f)), Enemy, MilitaryTaskImportance.Normal);
        var ships = new Array<Ship> { SpawnShip(Warship, Enemy, new Vector2(-300_000f, 0f)) };
        typeof(MilitaryTask).GetMethod("CreateFleet", BindingFlags.Instance | BindingFlags.NonPublic, null,
                                       new[] { typeof(Array<Ship>), typeof(string) }, null)!.Invoke(task, new object[] { ships, "Test Fleet" });
        Fleet fleet = task.Fleet;
        task.EndTask();
        fleet.Update(FixedSimTime.Zero);
        Admirals(Enemy, 1);
        EmpireOfficers.UpdateTurn(Enemy);
        Assert.IsNotNull(fleet.Admiral, "setup: the AI's admiral leads");
        AssertEqual(0, Notifications.Length);
    }

    [TestMethod]
    public void MovingToAMoreImportantFleetIsTold()
    {
        Fleet small = FleetOf(Player, 1, 1);
        Officer admiral = Admirals(Player, 1)[0];
        EmpireOfficers.UpdateTurn(Player);
        Fleet big = FleetOf(Player, 2, 3);
        EmpireOfficers.UpdateStep(Player, 1f);
        AssertTold("moves", admiral.Name, small.Name, big.Name);
    }

    [TestMethod]
    public void TradingPlacesIsTold()
    {
        Fleet second = FleetOf(Player, 1, 2);
        Officer[] a = Admirals(Player, 3, 1);
        EmpireOfficers.UpdateTurn(Player);
        Fleet first = FleetOf(Player, 2, 4);
        EmpireOfficers.UpdateStep(Player, 1f);
        Turns(G.AdmiralSwapCooldownTurns);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(a[0], first.Admiral, "setup: traded");
        AssertTold("trade", a[0].Name, a[1].Name, first.Name, second.Name);
    }

    [TestMethod]
    public void BoardingANewFlagshipIsTold()
    {
        Fleet fleet = FleetOf(Player, 1, 1, SmallWarship);
        Officer admiral = Admirals(Player, 1)[0];
        EmpireOfficers.UpdateTurn(Player);
        Ship big = SpawnShip(Warship, Player, new Vector2(20_000f, 3000f));
        fleet.AddShip(big);
        fleet.Update(FixedSimTime.Zero);
        fleet.Update(FixedSimTime.Zero);
        Assert.AreSame(big, fleet.AdmiralShip, "setup: aboard the larger warship");
        AssertTold("boards", admiral.Name, fleet.Name, big.Name);
    }

    [TestMethod]
    public void ALostFlagshipAndTheReturnAreTold()
    {
        Fleet fleet = FleetOf(Player, 1, 2);
        Officer admiral = Admirals(Player, 1)[0];
        EmpireOfficers.UpdateTurn(Player);
        Ship flagship = fleet.AdmiralShip;
        flagship.InstantKill();
        fleet.Update(FixedSimTime.Zero);
        AssertTold("lost", fleet.Name, flagship.Name, Localizer.Token(GameText.FlagshipDestroyed), admiral.Name,
                   G.AdmiralLostTurns.ToString());

        int before = Notifications.Length;
        Turns(G.AdmiralLostTurns);
        EmpireOfficers.UpdateStep(Player, 1f);
        Assert.IsTrue(Notifications.Length > before);
        Assert.IsTrue(System.Array.Exists(Notifications, n => n.Message == string.Format(Localizer.Token(GameText.AdmiralBackNotify), admiral.Name)),
                      "the return is told");
        AssertEqual(0f, admiral.AwayUntil, "told once: no longer away");
        EmpireOfficers.UpdateTurn(Player);
        string back = string.Format(Localizer.Token(GameText.AdmiralBackNotify), admiral.Name);
        AssertEqual(1, System.Array.FindAll(Notifications, n => n.Message == back).Length, "and only once");
    }

    [TestMethod]
    public void ANewRankIsTold()
    {
        Fleet fleet = FleetOf(Player, 1, 2);
        Officer admiral = Admirals(Player, 1)[0];
        EmpireOfficers.UpdateTurn(Player);
        EmpireOfficers.AddFleetXp(fleet, EmpireOfficers.RankXp(2));
        AssertEqual(2, admiral.Rank, "setup");
        AssertTold("rank", admiral.Name, fleet.Name, "2");
    }

    [TestMethod]
    public void APerkChoiceAndThePerkTakenAreTold()
    {
        Fleet fleet = FleetOf(Player, 1, 2);
        Officer admiral = Admirals(Player, 1)[0];
        EmpireOfficers.UpdateTurn(Player);
        AssertTold("choice", admiral.Name, "1", G.PerkAutoPickTurns.ToString());
        EmpireOfficers.PickPerk(Player, admiral, PerkBranch.Tactical);
        AdmiralPerk perk = AdmiralPerks.Of(1, PerkBranch.Tactical);
        AssertTold("taken", admiral.Name, perk.Name, perk.Description);
        Assert.IsTrue(System.Array.Exists(Player.Officers.RecentEvents(), e => e.Contains(perk.Name)), "and the event log has it, by its name");
    }

    [TestMethod]
    public void TheRingLabelIsMadeAgainOnlyWhenTheRankChanges()
    {
        Officer admiral = Admirals(Player, 1)[0];
        string label = admiral.Label;
        AssertEqual(string.Format(Localizer.Token(GameText.AdmiralLabel), admiral.Name, 1), label);
        Assert.AreSame(label, admiral.Label, "the same string while the rank stays");
        admiral.Rank = 2;
        AssertEqual(string.Format(Localizer.Token(GameText.AdmiralLabel), admiral.Name, 2), admiral.Label);
    }

    [TestMethod]
    public void TheLabelsWidthIsMeasuredWithTheLabel()
    {
        Officer admiral = Admirals(Player, 1)[0];
        float first = admiral.LabelWidth(Fonts.Arial8Bold);
        AssertGreaterThan(first, 0f, "setup: the font measures");
        AssertEqual(Fonts.Arial8Bold.TextWidth(admiral.Label), first);
        admiral.Name += " Longername"; // a longer label
        admiral.Rank = 2;
        AssertGreaterThan(admiral.LabelWidth(Fonts.Arial8Bold), first, "measured again with a new label");
        AssertEqual(Fonts.Arial10.TextWidth(admiral.Label), admiral.LabelWidth(Fonts.Arial10), "and in another font");
    }

    [TestMethod]
    public void TheRingHasOneSmallStarPerRankInARowCenteredUnderTheLabel()
    {
        for (int rank = 1; rank <= EmpireOfficers.MaxRank; ++rank)
        {
            var first = UniverseScreen.AdmiralRankStar(500f, 300f, rank, 0);
            var last = UniverseScreen.AdmiralRankStar(500f, 300f, rank, rank - 1);
            AssertEqual(500f, (first.X + last.Right) / 2f, $"rank {rank}: the row is centered under the label");
            for (int i = 0; i < rank; ++i)
            {
                var star = UniverseScreen.AdmiralRankStar(500f, 300f, rank, i);
                Assert.IsTrue(star.W == 8f && star.H == 8f && star.Y == 300f, $"rank {rank}: a small star in the row");
                if (i > 0)
                    Assert.IsTrue(star.X >= UniverseScreen.AdmiralRankStar(500f, 300f, rank, i - 1).Right, $"rank {rank}: apart");
            }
        }
    }
}

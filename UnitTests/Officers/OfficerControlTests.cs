using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Fleets;
using Ship_Game.GameScreens.FleetDesign;
using Ship_Game.Officers;
using UnitTests.UI;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Officers;

/// <summary>
/// The player's orders from the Officers screen: an admiral assigned to a fleet leads it, locked to it, and the fleet's
/// admiral goes to the pool; a locked admiral is never moved automatically; an admiral sent to the pool stays there until
/// the player assigns it or returns it to duty. Each admiral keeps its own service record, the latest 15 events. The
/// screen's perk buttons choose the perk, its tabs show who commands, who is in the pool and who is away, and a click on a
/// perk choice notification opens the screen on that admiral.
/// </summary>
[TestClass]
public class OfficerControlTests : StarDriveTest
{
    const string Warship = "Terran-Prototype";

    public OfficerControlTests()
    {
        LoadStarterShips(Warship);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        AddHomeWorldToEmpire(new Vector2(400_000f), Player);
        AddHomeWorldToEmpire(new Vector2(-400_000f), Enemy);
        UState.P.EnableOfficers = true;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
    }

    GamePlayGlobals G => GlobalStats.Defaults;

    Fleet FleetOf(Empire owner, int key, int ships)
    {
        Fleet fleet = owner.CreateFleet(key, null);
        for (int i = 0; i < ships; ++i)
            fleet.AddShip(SpawnShip(Warship, owner, new Vector2(20_000f * key, 1000f * i) * (owner == Player ? 1f : -1f)));
        fleet.Update(FixedSimTime.Zero);
        return fleet;
    }

    Officer[] Admirals(params int[] ranks)
    {
        Player.Officers = new EmpireOfficers();
        var all = new Officer[ranks.Length];
        for (int i = 0; i < ranks.Length; ++i)
        {
            all[i] = Player.Officers.Recruit(Player);
            all[i].Rank = ranks[i];
            for (int r = 1; r <= ranks[i]; ++r) // no perk choice waits, unless a test wants one
                all[i].Perks.Add(AdmiralPerks.Of(r, PerkBranch.Command).Id);
        }
        return all;
    }

    void Turns(int turns) => UState.StarDate += turns * 0.1f;

    Notification[] Notifications => ((Array<Notification>)typeof(NotificationManager)
        .GetField("NotificationList", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Universe.NotificationManager)).ToArray();

    [TestMethod]
    public void AnAssignedAdmiralLeadsTheFleetLockedAndItsAdmiralGoesToThePool()
    {
        Fleet fleet = FleetOf(Player, 1, 2);
        Officer[] a = Admirals(2, 1);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(a[0], fleet.Admiral, "setup: the higher rank leads");
        a[0].Locked = true;

        Assert.IsTrue(EmpireOfficers.AssignToFleet(Player, a[1], fleet));
        Assert.AreSame(a[1], fleet.Admiral, "the assigned admiral leads");
        Assert.IsTrue(a[1].Locked, "locked to the fleet, so it is not moved away again");
        Assert.IsNull(EmpireOfficers.FleetOf(Player, a[0]), "the fleet's admiral goes to the pool");
        Assert.IsFalse(a[0].Locked, "unlocked there");

        Turns(G.AdmiralSwapCooldownTurns + 1);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(a[1], fleet.Admiral, "the free higher rank does not take the fleet back");
    }

    [TestMethod]
    public void AnAdmiralAssignedFromAnotherFleetLeavesThatOneToTheNextFreeAdmiral()
    {
        Fleet big = FleetOf(Player, 1, 3);
        Fleet small = FleetOf(Player, 2, 2);
        Officer[] a = Admirals(2, 1);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(a[0], big.Admiral, "setup");
        Assert.AreSame(a[1], small.Admiral, "setup");

        Assert.IsTrue(EmpireOfficers.AssignToFleet(Player, a[0], small));
        Assert.AreSame(a[0], small.Admiral);
        Assert.IsNull(big.Admiral, "it left the fleet it led");
        EmpireOfficers.UpdateStep(Player);
        Assert.AreSame(a[1], big.Admiral, "which the admiral sent to the pool takes on the next sim step");
    }

    [TestMethod]
    public void AnAwayAdmiralOrAnotherEmpiresFleetCannotBeAssigned()
    {
        Fleet ours = FleetOf(Player, 1, 2);
        Fleet theirs = FleetOf(Enemy, 1, 2);
        typeof(Fleet).GetProperty(nameof(Fleet.Kept))!.SetValue(theirs, true); // a fleet the AI keeps between tasks
        Assert.IsTrue(EmpireOfficers.Qualifies(theirs), "setup: their fleet can have an admiral");
        Officer[] a = Admirals(1);
        Assert.IsFalse(EmpireOfficers.AssignToFleet(Player, a[0], theirs), "not to another empire's fleet");
        a[0].AwayUntil = UState.StarDate + 1f;
        Assert.IsFalse(EmpireOfficers.AssignToFleet(Player, a[0], ours), "not while away");
        Assert.IsNull(ours.Admiral);
    }

    [TestMethod]
    public void ALockFromTheScreenKeepsTheAdmiralAndOneInThePoolHasNoLock()
    {
        Fleet fleet = FleetOf(Player, 1, 2);
        Officer low = Admirals(1)[0];
        EmpireOfficers.UpdateTurn(Player);
        Assert.IsTrue(EmpireOfficers.SetLocked(Player, low, true));
        Assert.IsTrue(low.Locked);

        Officer high = Player.Officers.Recruit(Player);
        high.Rank = 3;
        Turns(G.AdmiralSwapCooldownTurns + 1);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(low, fleet.Admiral, "a locked admiral is not replaced by a higher free one");
        Assert.IsFalse(EmpireOfficers.SetLocked(Player, high, true), "an admiral in the pool leads no fleet to be locked to");

        Assert.IsTrue(EmpireOfficers.SetLocked(Player, low, false));
        Turns(1);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(high, fleet.Admiral, "unlocked, the higher rank takes the fleet");
    }

    [TestMethod]
    public void AnAdmiralSentToThePoolStaysThereUntilReturnedToDuty()
    {
        Fleet fleet = FleetOf(Player, 1, 2);
        Officer admiral = Admirals(1)[0];
        EmpireOfficers.UpdateTurn(Player);
        Assert.IsTrue(EmpireOfficers.SendToPool(Player, admiral));
        Assert.IsNull(fleet.Admiral, "it leaves its fleet");
        Assert.IsTrue(admiral.Held);

        EmpireOfficers.UpdateStep(Player);
        Turns(5);
        EmpireOfficers.UpdateTurn(Player);
        Assert.IsNull(fleet.Admiral, "and is not given a fleet, even the one with no admiral");

        Assert.IsTrue(EmpireOfficers.ReturnToDuty(Player, admiral));
        EmpireOfficers.UpdateStep(Player);
        Assert.AreSame(admiral, fleet.Admiral, "back on duty, it gets a fleet as free admirals do");
        Assert.IsFalse(admiral.Held);
    }

    [TestMethod]
    public void AssigningAHeldAdmiralPutsItBackOnDuty()
    {
        Fleet fleet = FleetOf(Player, 1, 2);
        Officer admiral = Admirals(1)[0];
        EmpireOfficers.SendToPool(Player, admiral);
        Assert.IsTrue(EmpireOfficers.AssignToFleet(Player, admiral, fleet));
        Assert.IsFalse(admiral.Held);
        Assert.AreSame(admiral, fleet.Admiral);
    }

    [TestMethod]
    public void EachAdmiralKeepsItsOwnServiceRecordOfTheLatestEvents()
    {
        Fleet fleet = FleetOf(Player, 1, 2);
        Officer[] a = Admirals(2, 1);
        EmpireOfficers.UpdateTurn(Player);
        StringAssert.Contains(a[0].RecordCopy().Last(), $"{a[0].Name} takes {fleet.Name}");
        AssertEqual(0, a[1].RecordCopy().Length, "the other admiral's record has nothing of it");

        EmpireOfficers.AssignToFleet(Player, a[1], fleet);
        StringAssert.Contains(a[1].RecordCopy().Last(), "assigned to", "an event about two admirals is in both records");
        StringAssert.Contains(a[0].RecordCopy().Last(), "assigned to");

        for (int i = 0; i < 20; ++i)
            EmpireOfficers.Note(Player, $"event {i}", a[0]);
        string[] record = a[0].RecordCopy();
        AssertEqual(Officer.MaxRecord, record.Length, "the latest 15 events");
        StringAssert.EndsWith(record.Last(), "event 19");
        StringAssert.StartsWith(record.Last(), $"{UState.StarDate:0.0}", "with the star date");
    }

    [TestMethod]
    public void ThePerkChoiceNotificationOpensTheOfficersScreenOnTheAdmiral()
    {
        FleetOf(Player, 1, 2);
        Officer admiral = Admirals(1)[0];
        admiral.Perks.Clear(); // its rank 1 perk to choose
        EmpireOfficers.UpdateTurn(Player);
        Notification told = Notifications.First(n => n.Action == "OfficersScreen");
        Assert.AreSame(admiral, told.ReferencedItem1);

        Universe.NotificationManager.OpenOfficers(admiral);
        AddPendingScreens(Universe.ScreenManager);
        var screen = Universe.ScreenManager.FindScreen<OfficersScreen>();
        try
        {
            Assert.IsNotNull(screen, "the click opens the Officers screen");
            Assert.AreSame(admiral, screen.Selected, "on that admiral");
        }
        finally
        {
            if (screen != null)
                Universe.ScreenManager.RemoveScreen(screen);
        }
    }

    // the screens added this frame, as the screen manager adds them on its next update
    internal static void AddPendingScreens(ScreenManager manager)
        => typeof(ScreenManager).GetMethod("AddPendingScreens", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(manager, null);

    OfficersScreen OpenScreen(Officer select)
    {
        var screen = new OfficersScreen(Universe, opener: null, select);
        Game.Manager.AddScreenAndLoadContent(screen);
        return screen;
    }

    [TestMethod]
    public void ThePerkButtonsChooseThePerkOnTheSimThread()
    {
        FleetOf(Player, 1, 2);
        Officer admiral = Admirals(1)[0];
        admiral.Perks.Clear();
        EmpireOfficers.UpdateTurn(Player); // asked to choose
        OfficersScreen screen = OpenScreen(admiral);
        try
        {
            for (int i = 0; i < 3; ++i)
            {
                Assert.IsTrue(screen.PerkButtons[i].Visible, "the three perks of the choice are buttons");
                AssertEqual(AdmiralPerks.Of(1, (PerkBranch)i).Name, screen.PerkButtons[i].Text.Text);
            }
            screen.PerkButtons[1].OnClick(screen.PerkButtons[1]);
            AssertEqual(0, admiral.Perks.Count, "the order waits for the sim thread");
            Universe.InvokePendingSimThreadActions();
            CollectionAssert.AreEqual(new[] { AdmiralPerks.Of(1, PerkBranch.Defensive).Id }, admiral.Perks.ToArray());
            screen.Update(0f);
            Assert.IsFalse(screen.PerkButtons.Any(b => b.Visible), "the choice is made, so no buttons");
        }
        finally
        {
            Game.Manager.RemoveScreen(screen);
        }
    }

    [TestMethod]
    public void TheTabsShowWhoCommandsWhoIsInThePoolAndWhoIsAway()
    {
        Fleet fleet = FleetOf(Player, 1, 2);
        Officer[] a = Admirals(3, 2, 1);
        EmpireOfficers.UpdateTurn(Player);
        a[2].AwayUntil = UState.StarDate + 0.7f;
        OfficersScreen screen = OpenScreen(null);
        try
        {
            string[] Shown(int tab)
            {
                screen.ShowTab(tab);
                return screen.RosterList.AllEntries.Select(item => item.Admiral.Name).ToArray();
            }
            CollectionAssert.AreEqual(new[] { a[0].Name, a[1].Name, a[2].Name }, Shown(0), "All, the highest rank first");
            CollectionAssert.AreEqual(new[] { a[0].Name }, Shown(1), "Commanding");
            CollectionAssert.AreEqual(new[] { a[1].Name }, Shown(2), "Pool");
            CollectionAssert.AreEqual(new[] { a[2].Name }, Shown(3), "Away");
            OfficerListItem away = screen.RosterList.AllEntries[0];
            Assert.IsTrue(away.Away, "shown in red");
            AssertEqual(string.Format(Localizer.Token(GameText.OfficerStatusAway), 7), away.Status);
            AssertEqual(string.Format(Localizer.Token(GameText.OfficerStatusFleet), fleet.Name, 2),
                        OfficersScreen.StatusOf(Player, a[0], UState.StarDate, out _));
        }
        finally
        {
            Game.Manager.RemoveScreen(screen);
        }
    }

    [TestMethod]
    public void TheScreensOrdersAssignLockAndSendToThePool()
    {
        Fleet fleet = FleetOf(Player, 1, 2);
        Officer[] a = Admirals(2, 1);
        EmpireOfficers.UpdateTurn(Player);
        OfficersScreen screen = OpenScreen(a[1]);
        try
        {
            screen.AssignTo(fleet);
            Universe.InvokePendingSimThreadActions();
            Assert.AreSame(a[1], fleet.Admiral, "Assign to fleet");

            screen.ToggleLock();
            Universe.InvokePendingSimThreadActions();
            Assert.IsFalse(a[1].Locked, "Unlock");

            screen.TogglePool();
            Universe.InvokePendingSimThreadActions();
            Assert.IsTrue(a[1].Held, "Send to pool");
            screen.Update(0f);
            AssertEqual(Localizer.Token(GameText.OfficerReturnToDuty), screen.PoolButton.Text.Text, "the button now returns it to duty");

            screen.TogglePool();
            Universe.InvokePendingSimThreadActions();
            Assert.IsFalse(a[1].Held, "Return to duty");
        }
        finally
        {
            Game.Manager.RemoveScreen(screen);
        }
    }
    [TestMethod]
    public void AtATopRankTheScreenShowsTheTwoPerksStillToChooseInTheRowsInView()
    {
        FleetOf(Player, 1, 2);
        Officer admiral = Admirals(6)[0]; // its Command perk of rank 6 chosen, one more to choose
        EmpireOfficers.UpdateTurn(Player);
        OfficersScreen screen = OpenScreen(admiral);
        try
        {
            Assert.IsTrue(screen.PerkButtons[0].Visible && screen.PerkButtons[1].Visible, "Tactical and Defensive are buttons");
            Assert.IsFalse(screen.PerkButtons[2].Visible, "the Command perk it chose is not");
            Assert.IsTrue(screen.FirstRow < 6 && screen.FirstRow + screen.RowsShown >= 6, "the rank 6 row is in view");
            screen.PerkButtons[0].OnClick(screen.PerkButtons[0]);
            Universe.InvokePendingSimThreadActions();
            screen.Update(0f);
            Assert.IsFalse(screen.PerkButtons.Any(b => b.Visible), "two chosen: rank 6 is done");
            AssertEqual(2, AdmiralPerks.TakenAt(admiral, 6));
        }
        finally
        {
            Game.Manager.RemoveScreen(screen);
        }
    }

    [TestMethod]
    public void TheEightRanksHaveTheirNames()
    {
        string[] names = { "Commodore", "Rear Admiral (lower half)", "Rear Admiral", "Vice Admiral", "Admiral",
                           "Fleet Admiral", "Grand Admiral", "Legendary Admiral" };
        AssertEqual(names.Length, EmpireOfficers.MaxRank);
        for (int rank = 1; rank <= EmpireOfficers.MaxRank; ++rank)
            AssertEqual(names[rank - 1], OfficersScreen.RankName(rank));
    }
}

/// <summary>The fleet screen's Officers button, only under the Admirals rule</summary>
[TestClass]
public class OfficersButtonTests : UIScaleTestBase
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TheFleetScreenShowsTheOfficersButtonOnlyUnderTheRule(bool officersOn)
    {
        OnScreen(1920, 1080, 1, () =>
        {
            UniverseScreen u = OpenUniverse();
            u.UState.P.EnableOfficers = officersOn;
            FleetDesignScreen fleets = Open(new FleetDesignScreen(u, u.EmpireUI));
            AssertEqual(officersOn, fleets.OfficersButton.Visible);
            if (!officersOn)
                return;
            fleets.OfficersButton.OnClick(fleets.OfficersButton); // Officers: On
            Assert.IsTrue(fleets.OfficersScreenButton.Visible, "the Officers screen button shows while Officers is on");
            fleets.OfficersScreenButton.OnClick(fleets.OfficersScreenButton);
            OfficerControlTests.AddPendingScreens(Game.Manager);
            Assert.IsNotNull(Game.Manager.FindScreen<OfficersScreen>(), "it opens the Officers screen");
        });
    }
}

/// <summary>On a small screen the ten rank rows of the perks do not all fit: they scroll, and open on the choice waiting</summary>
[TestClass]
public class OfficersScreenSmallTests : UIScaleTestBase
{
    [TestMethod]
    public void TheRankRowsScrollAndOpenOnTheChoiceWaiting()
    {
        OnScreen(1280, 720, 1, () =>
        {
            UniverseScreen u = OpenUniverse();
            u.UState.P.EnableOfficers = true;
            Empire player = u.UState.Player;
            player.Officers = new EmpireOfficers();
            Officer admiral = player.Officers.Recruit(player);
            admiral.Rank = 8;
            for (int rank = 1; rank <= 7; ++rank)
                for (int pick = 0; pick < AdmiralPerks.PicksAt(rank); ++pick)
                    admiral.Perks.Add(AdmiralPerks.Of(rank, (PerkBranch)pick).Id);
            var screen = new OfficersScreen(u, opener: null, admiral);
            Game.Manager.AddScreenAndLoadContent(screen);
            Assert.IsTrue(screen.RowsShown < EmpireOfficers.MaxRank, $"setup: not all ten rows fit ({screen.RowsShown})");
            Assert.IsTrue(screen.FirstRow > 0 && screen.FirstRow + screen.RowsShown >= 8, $"the rank 8 row is in view (from {screen.FirstRow + 1})");
        });
    }
}

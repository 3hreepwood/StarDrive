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

    OfficerSettings G => ResourceManager.OfficerSettings;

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
        EmpireOfficers.UpdateStep(Player, 1f);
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

        EmpireOfficers.UpdateStep(Player, 1f);
        Turns(5);
        EmpireOfficers.UpdateTurn(Player);
        Assert.IsNull(fleet.Admiral, "and is not given a fleet, even the one with no admiral");

        Assert.IsTrue(EmpireOfficers.ReturnToDuty(Player, admiral));
        EmpireOfficers.UpdateStep(Player, 1f);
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
    public void AServiceRecordLineIsShownInThePlayersLanguage()
    {
        Fleet fleet = FleetOf(Player, 1, 2);
        Officer a = Admirals(1)[0];
        EmpireOfficers.Record(Player, a, GameText.RecLeftFleet, fleet.Name, RecordLine.Text(GameText.ReasonFleetSplit));
        EmpireOfficers.Record(Player, a, GameText.RecPerkTaken, RecordLine.Perk("FocusedFire"));
        RecordLine left = a.RecordCopy()[^2], perk = a.RecordCopy()[^1];
        AssertEqual($"Left {fleet.Name}: the fleet was split.", left.Words(), "in English while the game is");
        AssertEqual($"Took the perk {AdmiralPerks.Find("FocusedFire").Name}.", perk.Words(), "the perk by its name, not its id");
        try
        {
            ResourceManager.LoadLanguage(Language.Russian);
            AssertEqual($"Покинул {fleet.Name}: флот разделён.", left.Words(), "the same saved line in Russian, reason and all");
            StringAssert.StartsWith(perk.Words(), "Получил навык «");
            StringAssert.Contains(perk.Words(), AdmiralPerks.Find("FocusedFire").Name, "the perk's Russian name");
        }
        finally
        {
            ResourceManager.LoadLanguage(Language.English);
        }
    }

    [TestMethod]
    public void EachAdmiralKeepsItsOwnServiceRecordOfTheLatestEvents()
    {
        Fleet fleet = FleetOf(Player, 1, 2);
        Officer[] a = Admirals(2, 1);
        EmpireOfficers.UpdateTurn(Player);
        AssertEqual(string.Format(Localizer.Token(GameText.RecTookFleet), fleet.Name), a[0].RecordCopy().Last().Words());
        AssertEqual(0, a[1].RecordCopy().Length, "the other admiral's record has nothing of it");

        EmpireOfficers.AssignToFleet(Player, a[1], fleet);
        AssertEqual(string.Format(Localizer.Token(GameText.RecAssignedByYou), fleet.Name), a[1].RecordCopy().Last().Words(),
                    "each admiral of an event has its own line");
        AssertEqual(string.Format(Localizer.Token(GameText.RecReplacedBy), fleet.Name, a[1].Name), a[0].RecordCopy().Last().Words());

        for (int i = 0; i < 20; ++i)
            EmpireOfficers.Record(Player, a[0], GameText.RecPromoted, RecordLine.Rank(1 + i % 3));
        RecordLine[] record = a[0].RecordCopy();
        AssertEqual(Officer.MaxRecord, record.Length, "the latest 15 events");
        AssertEqual(string.Format(Localizer.Token(GameText.RecPromoted), EmpireOfficers.RankName(1 + 19 % 3)), record.Last().Words());
        StringAssert.StartsWith(record.Last().Sentence(), $"{UState.StarDate:0.0}", "with the star date");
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
    OfficersScreen OpenPopup(Officer admiral)
    {
        var screen = new OfficersScreen(Universe, opener: null, admiral, perkPopup: true);
        Game.Manager.AddScreenAndLoadContent(screen);
        return screen;
    }

    [TestMethod]
    public void TheRankUpPopupShowsTheWaitingRanksPerksAsChoicesAndConfirmMakesThePick()
    {
        FleetOf(Player, 1, 2);
        Officer admiral = Admirals(1)[0];
        admiral.Perks.Clear();
        EmpireOfficers.UpdateTurn(Player); // asked to choose
        OfficersScreen screen = OpenPopup(admiral);
        try
        {
            Assert.IsTrue(screen.PerkPopup, "the popup");
            AssertEqual(Localizer.Token(GameText.OfficerPerksReach), screen.ReachLine, "the gray line on which flanks perks reach, under the perks");
            Assert.IsTrue(screen.PerkButtons.All(b => b.Visible), "the rank's three perks are the choice buttons");
            Assert.IsFalse(screen.AssignButton.Visible || screen.PoolButton.Visible, "no orders but Confirm and Later");
            Assert.IsFalse(screen.ConfirmButton.Enabled, "nothing picked yet");
            AssertEqual(string.Format(Localizer.Token(GameText.OfficerAutoPicksIn), G.PerkAutoPickTurns), screen.AutoPickLine);
            PerkBranch favored = Temperaments.BranchOf(admiral.Temperament);
            StringAssert.Contains(screen.PerkButtons[(int)favored].Tooltip.Text,
                                  string.Format(Localizer.Token(GameText.OfficerPerkFavored), EmpireOfficers.TemperamentName(admiral.Temperament)),
                                  "the perk the temperament favors is marked");

            screen.PerkButtons[1].OnClick(screen.PerkButtons[1]);
            Universe.InvokePendingSimThreadActions();
            AssertEqual(0, admiral.Perks.Count, "a click marks the pick, it does not make it");
            Assert.IsTrue(screen.ConfirmButton.Enabled);
            screen.PerkButtons[0].OnClick(screen.PerkButtons[0]);
            CollectionAssert.AreEqual(new[] { PerkBranch.Tactical }, screen.Chosen.ToArray(), "one pick: another click moves it");

            screen.ConfirmButton.OnClick(screen.ConfirmButton);
            Universe.InvokePendingSimThreadActions();
            CollectionAssert.AreEqual(new[] { AdmiralPerks.Of(1, PerkBranch.Tactical).Id }, admiral.Perks.ToArray(), "Confirm picks it");
            Assert.IsTrue(screen.IsExiting, "and closes");
        }
        finally
        {
            Game.Manager.RemoveScreen(screen);
        }
    }

    [TestMethod]
    public void LaterClosesThePopupWithoutAPick()
    {
        FleetOf(Player, 1, 2);
        Officer admiral = Admirals(1)[0];
        admiral.Perks.Clear();
        EmpireOfficers.UpdateTurn(Player);
        OfficersScreen screen = OpenPopup(admiral);
        try
        {
            screen.PerkButtons[2].OnClick(screen.PerkButtons[2]);
            screen.LaterButton.OnClick(screen.LaterButton);
            Universe.InvokePendingSimThreadActions();
            Assert.IsTrue(screen.IsExiting, "closed");
            AssertEqual(0, admiral.Perks.Count, "nothing picked");
            AssertEqual(1, AdmiralPerks.NextChoiceRank(admiral), "the choice still waits");
        }
        finally
        {
            Game.Manager.RemoveScreen(screen);
        }
    }

    [TestMethod]
    public void AtARankWithTwoPicksConfirmWaitsForBoth()
    {
        FleetOf(Player, 1, 2);
        Officer admiral = Admirals(6)[0];
        admiral.Perks.Remove(AdmiralPerks.Of(6, PerkBranch.Command).Id); // both of rank 6 to choose
        AssertEqual(2, AdmiralPerks.PicksAt(6), "setup: two picks at rank 6");
        EmpireOfficers.UpdateTurn(Player);
        OfficersScreen screen = OpenPopup(admiral);
        try
        {
            screen.PerkButtons[0].OnClick(screen.PerkButtons[0]);
            Assert.IsFalse(screen.ConfirmButton.Enabled, "one of two");
            screen.ConfirmPicks(); // as a Confirm pressed early
            Universe.InvokePendingSimThreadActions();
            Assert.IsFalse(screen.IsExiting, "Confirm does nothing with one of two");
            AssertEqual(0, AdmiralPerks.TakenAt(admiral, 6), "no pick made yet");
            screen.PerkButtons[2].OnClick(screen.PerkButtons[2]);
            Assert.IsTrue(screen.ConfirmButton.Enabled, "both");
            screen.ConfirmButton.OnClick(screen.ConfirmButton);
            Universe.InvokePendingSimThreadActions();
            AssertEqual(2, AdmiralPerks.TakenAt(admiral, 6), "both picked");
            Assert.IsTrue(AdmiralPerks.Has(admiral, AdmiralPerks.Of(6, PerkBranch.Tactical)) && AdmiralPerks.Has(admiral, AdmiralPerks.Of(6, PerkBranch.Command)));
        }
        finally
        {
            Game.Manager.RemoveScreen(screen);
        }
    }

    [TestMethod]
    public void ANotificationClickOpensThePopupWhichNeverOpensByItself()
    {
        FleetOf(Player, 1, 2);
        Officer admiral = Admirals(1)[0];
        admiral.Perks.Clear();
        EmpireOfficers.UpdateTurn(Player); // a choice waits, the player is told
        AddPendingScreens(Game.Manager);
        Assert.IsNull(Game.Manager.FindScreen<OfficersScreen>(), "it never opens by itself");

        Universe.NotificationManager.OpenOfficers(admiral); // the notification's click
        AddPendingScreens(Game.Manager);
        OfficersScreen popup = Game.Manager.FindScreen<OfficersScreen>();
        try
        {
            Assert.IsTrue(popup is { PerkPopup: true }, "the rank-up popup");
            Assert.AreSame(admiral, popup.Selected, "on that admiral");
        }
        finally
        {
            Game.Manager.RemoveScreen(popup);
        }

        admiral.Perks.Add(AdmiralPerks.Of(1, PerkBranch.Command).Id); // chosen meanwhile
        Universe.NotificationManager.OpenOfficers(admiral);
        AddPendingScreens(Game.Manager);
        OfficersScreen screen = Game.Manager.FindScreen<OfficersScreen>();
        try
        {
            Assert.IsTrue(screen is { PerkPopup: false }, "no choice left: the Officers screen instead");
        }
        finally
        {
            Game.Manager.RemoveScreen(screen);
        }
    }

    [TestMethod]
    public void TheScreenShowsTheDescriptionAndMakesItAgainOnlyWhenItsNumbersChange()
    {
        FleetOf(Player, 1, 2);
        Officer admiral = Admirals(2)[0];
        EmpireOfficers.UpdateTurn(Player);
        OfficersScreen screen = OpenScreen(admiral);
        try
        {
            string shown = screen.ShownDescription;
            StringAssert.Contains(shown.Replace("\n", " "), Localizer.Token(GameText.OfficerCommand), "its branch (Command perks)");
            screen.Refresh();
            Assert.AreSame(shown, screen.ShownDescription, "nothing changed: the same text, not made again");
            ++admiral.Battles;
            screen.Refresh();
            Assert.AreNotSame(shown, screen.ShownDescription, "a battle more: made again");
            StringAssert.Contains(screen.ShownDescription.Replace("\n", " "), string.Format(Localizer.Token(GameText.OfficerDescRecord), admiral.FleetsLed, 1, 0, 0, 0));
        }
        finally
        {
            Game.Manager.RemoveScreen(screen);
        }
    }

    [TestMethod]
    public void APromotionsNotificationOpensThePromotionPopupOnlyWhenClicked()
    {
        Fleet fleet = FleetOf(Player, 1, 3);
        Officer teacher = Admirals(1)[0];
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(teacher, fleet.Admiral, "setup: the fleet's admiral");
        Cadet cadet = Player.Officers.NewCadet(Player);
        Assert.IsTrue(EmpireOfficers.AssignCadet(Player, cadet, fleet, fleet.FlankOf(fleet.Ships[0])), "setup: the cadet serves in the fleet");
        cadet.Traits.Add(new Trait { PerkId = "FocusedFire", From = teacher.Name });
        EmpireOfficers.AddCadetXp(Player, cadet, EmpireOfficers.PromotionXp * 100f);
        Officer promoted = Player.Officers.All.FirstOrDefault(o => o.Name == cadet.Name);
        Assert.IsNotNull(promoted, "setup: promoted");
        AssertEqual(teacher.Name, promoted.TrainedUnder, "trained under its fleet's admiral");

        var list = (Array<Notification>)typeof(NotificationManager).GetField("NotificationList", BindingFlags.Instance | BindingFlags.NonPublic)!
                                                                 .GetValue(Universe.NotificationManager);
        Notification told = list.FirstOrDefault(n => n.Action == "PromotionPopup");
        Assert.IsNotNull(told, "the player is told, with a click that opens the popup");
        Assert.AreSame(promoted, told.ReferencedItem1);
        AddPendingScreens(Game.Manager);
        Assert.IsNull(Game.Manager.FindScreen<PromotionPopup>(), "it never opens by itself");

        Universe.NotificationManager.OpenPromotion(promoted); // the click
        AddPendingScreens(Game.Manager);
        PromotionPopup popup = Game.Manager.FindScreen<PromotionPopup>();
        try
        {
            Assert.IsNotNull(popup, "the click opens it");
            AssertEqual(string.Format(Localizer.Token(GameText.PromotionPopupLine), EmpireOfficers.CadetRankName(EmpireOfficers.CadetRankCount),
                                      promoted.Name, EmpireOfficers.RankName(1)), popup.Lines[0]);
            Assert.IsTrue(popup.Lines.Contains(string.Format(Localizer.Token(GameText.OfficerDescTrainedUnder), teacher.Name)), "trained under");
            Assert.IsTrue(popup.Lines.Contains(string.Format(Localizer.Token(GameText.PromotionPopupTemperament), EmpireOfficers.TemperamentName(promoted.Temperament))),
                          "its temperament");
            Assert.IsTrue(popup.Lines.Any(l => l.Contains(AdmiralPerks.Find("FocusedFire").Name)), "its traits");

            popup.ViewButton.OnClick(popup.ViewButton);
            AddPendingScreens(Game.Manager);
            Assert.IsTrue(popup.IsExiting, "it closes");
            OfficersScreen officers = Game.Manager.FindScreen<OfficersScreen>();
            Assert.AreSame(promoted, officers?.Selected, "and the Officers screen opens on the new admiral");
            Game.Manager.RemoveScreen(officers);
        }
        finally
        {
            Game.Manager.RemoveScreen(popup);
        }
    }

    [TestMethod]
    public void ARosterRowShowsTheBadgeWhileAChoiceWaits()
    {
        Officer admiral = Admirals(1)[0];
        Assert.IsFalse(new OfficerListItem(admiral, "", false).PerkWaiting, "no choice waits");
        admiral.Perks.Clear();
        Assert.IsTrue(new OfficerListItem(admiral, "", false).PerkWaiting, "a choice waits: the badge");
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
            AssertEqual(officersOn, fleets.OfficersToggle.Visible, "the Officers title box");
            if (!officersOn)
                return;
            fleets.OpenOfficers(); // as the O key does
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

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Fleets;
using Ship_Game.GameScreens.FleetDesign;
using Ship_Game.Officers;
using Ship_Game.Ships;
using Ship_Game.UI;
using UnitTests.UI;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Officers;

/// <summary>
/// The fleet screen's Officers mode: the Officers toggle (hidden without the Admirals rule) swaps the ship list for the
/// officers list and back; an admiral dropped on a ship of the fleet takes it, locked; a cadet dropped on a ship boards
/// its flank, locked, the cadet there going to the pool; drops on an empty slot, of an officer away, or of an admiral on
/// a fleet with no warship are refused; dragged back to the list, an officer goes to the pool, held there.
/// </summary>
[TestClass]
public class FleetScreenOfficersTests : UIScaleTestBase
{
    // the fleet screen on a fleet of three warships (a large one and two small ones), under the Admirals rule
    void OnFleetScreen(System.Action<UniverseScreen, FleetDesignScreen, Fleet> test, bool officersOn = true)
    {
        OnScreen(1920, 1080, 1, () =>
        {
            UniverseScreen u = OpenUniverse();
            u.UState.P.EnableOfficers = officersOn;
            LoadStarterShips("Terran-Prototype", "Corsair", "Proton Troopship  Mk1");
            Empire player = u.UState.Player;
            player.Officers = new EmpireOfficers();
            Fleet fleet = player.CreateFleet(1, null);
            string[] designs = { "Terran-Prototype", "Corsair", "Corsair" };
            for (int i = 0; i < designs.Length; ++i)
                fleet.AddShip(SpawnShip(designs[i], player, new Vector2(20_000f, 1500f * i)));
            fleet.AutoArrange();
            fleet.Update(FixedSimTime.Zero);
            FleetDesignScreen screen = Open(new FleetDesignScreen(u, u.EmpireUI));
            screen.SelectedFleet = fleet;
            test(u, screen, fleet);
        });
    }

    static FleetDataNode NodeOf(Fleet fleet, Ship ship) => fleet.DataNodes.First(n => n.Ship == ship);

    [TestMethod]
    public void TheOfficersToggleIsHiddenWithoutTheAdmiralsRule()
        => OnFleetScreen((u, screen, fleet) =>
        {
            Assert.IsFalse(screen.OfficersToggle.Visible, "no Officers title box");
            screen.SetOfficersMode(true);
            Assert.IsFalse(screen.OfficersMode, "and Officers mode cannot be on");
        }, officersOn: false);

    [TestMethod]
    public void TheToggleSwapsTheShipListForTheOfficersListAndBack()
        => OnFleetScreen((u, screen, fleet) =>
        {
            var shipList = Get<SubmenuScrollList<FleetDesignShipListItem>>(screen, "SubShips");
            Officer admiral = u.UState.Player.Officers.Recruit(u.UState.Player);
            Assert.IsTrue(shipList.Visible && !screen.OfficerList.Visible, "off by default: the screen as it was");
            Assert.IsTrue(screen.OfficersToggle.Visible, "the Officers title box");
            Assert.IsTrue(screen.OfficersToggle.X >= 250f && screen.OfficersToggle.Y < 60f, "at the top, right of Fleet Hotkeys");

            screen.OfficersToggle.Toggle(); // a click on the title box
            Assert.IsTrue(screen.OfficersMode);
            Assert.IsTrue(screen.OfficerList.Visible && !shipList.Visible, "the officers list in the ship list's place");

            Assert.AreSame(admiral, screen.OfficerList.List.AllEntries.Single().Admiral, "the Admirals tab lists the admirals");

            screen.OfficersToggle.Toggle();
            Assert.IsTrue(shipList.Visible && !screen.OfficerList.Visible, "off again: the ship list is back");
        });

    [TestMethod]
    public void AnAdmiralDroppedOnAShipTakesTheFleetLocked()
        => OnFleetScreen((u, screen, fleet) =>
        {
            Empire player = u.UState.Player;
            Officer first = player.Officers.Recruit(player);
            EmpireOfficers.UpdateTurn(player);
            Officer second = player.Officers.Recruit(player);
            screen.SetOfficersMode(true);
            Assert.IsTrue(screen.DropOn(second, NodeOf(fleet, fleet.Ships[2])), "any ship of the fleet");
            u.InvokePendingSimThreadActions();
            Assert.AreSame(second, fleet.Admiral, "it takes command");
            Assert.IsTrue(second.Locked, "locked");
            Assert.IsNull(EmpireOfficers.FleetOf(player, first), "the old admiral to the pool");
        });

    [TestMethod]
    public void ACadetDroppedOnAShipBoardsItsFlankLockedAndTheCadetThereGoesToThePool()
        => OnFleetScreen((u, screen, fleet) =>
        {
            Empire player = u.UState.Player;
            Cadet first = player.Officers.NewCadet(player), second = player.Officers.NewCadet(player);
            screen.SetOfficersMode(true);
            Ship target = fleet.Ships.First(s => fleet.FlankOf(s) != FleetFlank.None);
            FleetFlank flank = fleet.FlankOf(target);
            screen.DropOn(first, NodeOf(fleet, target));
            u.InvokePendingSimThreadActions();
            AssertEqual(flank, fleet.FlankOf(first.Ship), "aboard a ship of that flank");
            Assert.IsTrue(first.Locked, "locked");

            screen.DropOn(second, NodeOf(fleet, target));
            u.InvokePendingSimThreadActions();
            AssertEqual(flank, fleet.FlankOf(second.Ship), "the new cadet takes the flank");
            Assert.IsTrue(first.InPool, "the cadet there goes to the pool");
        });

    [TestMethod]
    public void DropsOnAnEmptySlotOfAnOfficerAwayOrOfAnAdmiralOnAFleetWithNoWarshipAreRefused()
        => OnFleetScreen((u, screen, fleet) =>
        {
            Empire player = u.UState.Player;
            Officer admiral = player.Officers.Recruit(player);
            screen.SetOfficersMode(true);
            var planned = new FleetDataNode { ShipName = "Corsair" }; // a slot with no ship yet
            fleet.DataNodes.Add(planned);
            AssertEqual(GameText.FleetDropOnAShip, screen.CannotDrop(admiral, planned), "an empty or planned slot");
            Assert.IsFalse(screen.DropOn(admiral, planned));

            admiral.AwayUntil = u.UState.StarDate + 1f;
            AssertEqual(GameText.FleetDropAway, screen.CannotDrop(admiral, NodeOf(fleet, fleet.Ships[0])), "an officer away");
            admiral.AwayUntil = 0f;

            foreach (Ship s in fleet.Ships.ToArray())
                s.InstantKill(); // no warship left alive
            fleet.Update(FixedSimTime.Zero);
            Fleet empty = player.CreateFleet(2, null);
            screen.SelectedFleet = empty;
            AssertEqual(GameText.FleetDropOnAShip, screen.CannotDrop(admiral, planned), "no ship there to lead");
            u.InvokePendingSimThreadActions();
            Assert.IsNull(EmpireOfficers.FleetOf(player, admiral), "nothing was ordered");
        });

    [TestMethod]
    public void AnAdmiralDroppedOnAFleetWithNoWarshipIsRefused()
        => OnFleetScreen((u, screen, fleet) =>
        {
            Empire player = u.UState.Player;
            Fleet troops = player.CreateFleet(2, null);
            troops.AddShip(Ship.CreateShipAtPoint(u.UState, "Proton Troopship  Mk1", player, new Vector2(30_000f, 0f)));
            troops.Update(FixedSimTime.Zero);
            Officer admiral = player.Officers.Recruit(player);
            screen.SetOfficersMode(true);
            screen.SelectedFleet = troops;
            FleetDataNode node = troops.DataNodes.First();
            AssertEqual(GameText.FleetDropNoWarship, screen.CannotDrop(admiral, node));
            Assert.IsFalse(screen.DropOn(admiral, node));
            u.InvokePendingSimThreadActions();
            Assert.IsNull(troops.Admiral, "nothing was ordered");
        });

    // the officers list laid out, so its rows have their places on the screen
    static FleetOfficerListItem[] Rows(FleetDesignScreen screen)
    {
        screen.OfficerList.PerformLayout();
        return screen.OfficerList.List.AllEntries.ToArray();
    }

    [TestMethod]
    public void ARowClickedWithoutMovingOpensTheOfficersScreenOnThatOfficerAPressAndMoveDoesNot()
        => OnFleetScreen((u, screen, fleet) =>
        {
            Empire player = u.UState.Player;
            Officer admiral = player.Officers.Recruit(player);
            screen.SetOfficersMode(true);
            FleetOfficerListItem row = Rows(screen).Single();
            Vector2 at = new Vector2(row.CenterX, row.CenterY);
            Assert.IsFalse(screen.ClickRow(row, at, at + new Vector2(40f, 0f)), "pressed and moved: a drag, not a click");
            OfficerControlTests.AddPendingScreens(Game.Manager);
            Assert.IsNull(Game.Manager.FindScreen<OfficersScreen>());
            Assert.IsTrue(screen.ClickRow(row, at, at + new Vector2(2f, 1f)), "let go where pressed: a click");
            OfficerControlTests.AddPendingScreens(Game.Manager);
            AssertEqual(admiral, Game.Manager.FindScreen<OfficersScreen>()?.Selected, "the Officers screen, on that admiral");
        });

    [TestMethod]
    public void TheGoldBadgeOnARowOpensTheRankUpPopup()
        => OnFleetScreen((u, screen, fleet) =>
        {
            Empire player = u.UState.Player;
            Officer admiral = player.Officers.Recruit(player); // rank 1 with no perk: a choice waits
            screen.SetOfficersMode(true);
            FleetOfficerListItem row = Rows(screen).Single();
            Assert.IsTrue(row.PerkWaiting, "setup: the badge shows");
            var badge = new Vector2(row.BadgeRect.CenterX, row.BadgeRect.CenterY);
            Assert.IsTrue(screen.ClickRow(row, badge, badge));
            OfficerControlTests.AddPendingScreens(Game.Manager);
            OfficersScreen popup = Game.Manager.FindScreen<OfficersScreen>();
            Assert.IsTrue(popup is { PerkPopup: true }, "the badge opens the popup");
            Assert.AreSame(admiral, popup.Selected);
        });

    [TestMethod]
    public void ACadetsRowOpensTheOfficersScreenOnTheCadetsTab()
        => OnFleetScreen((u, screen, fleet) =>
        {
            Empire player = u.UState.Player;
            Cadet cadet = player.Officers.NewCadet(player);
            screen.SetOfficersMode(true);
            screen.OfficerList.SelectedIndex = 1; // the Cadets tab
            FleetOfficerListItem row = Rows(screen).Single();
            Assert.IsTrue(screen.ClickRow(row, new Vector2(row.CenterX, row.CenterY), new Vector2(row.CenterX, row.CenterY)));
            OfficerControlTests.AddPendingScreens(Game.Manager);
            OfficersScreen officers = Game.Manager.FindScreen<OfficersScreen>();
            AssertEqual(cadet, officers?.SelectedCadet, "with the cadet selected");
            AssertEqual(OfficersScreen.CadetsTab, officers.TabIndex);
        });

    [TestMethod]
    public void AnAdmiralsRowShowsItsFleetWithoutTheShipCountAndLongTextEndsInDots()
        => OnFleetScreen((u, screen, fleet) =>
        {
            Empire player = u.UState.Player;
            Officer admiral = player.Officers.Recruit(player);
            EmpireOfficers.UpdateTurn(player);
            Assert.AreSame(admiral, fleet.Admiral, "setup");
            screen.SetOfficersMode(true);
            string status = Rows(screen).Single().StatusText;
            StringAssert.EndsWith(status, fleet.Name, "its fleet's name");
            Assert.IsFalse(status.Contains(fleet.Ships.Count.ToString() + " "), $"no ship count: {status}");

            string shortened = FleetDesignScreen.Shorten(Fonts.Arial12, new string('W', 200), 100f);
            StringAssert.EndsWith(shortened, "...");
            Assert.IsTrue(Fonts.Arial12.TextWidth(shortened) <= 100f, "it fits");
            AssertEqual("Fits", FleetDesignScreen.Shorten(Fonts.Arial12, "Fits", 100f), "short text as it is");
        });

    [TestMethod]
    public void AnOfficerDraggedBackToTheListGoesToThePoolHeld()
        => OnFleetScreen((u, screen, fleet) =>
        {
            Empire player = u.UState.Player;
            Officer admiral = player.Officers.Recruit(player);
            EmpireOfficers.UpdateTurn(player);
            Assert.AreSame(admiral, fleet.Admiral, "setup");
            Cadet cadet = player.Officers.NewCadet(player);
            EmpireOfficers.AssignCadet(player, cadet, fleet, fleet.FlankOf(fleet.Ships.First(s => fleet.FlankOf(s) != FleetFlank.None)));
            screen.SetOfficersMode(true);
            screen.DropOnList(cadet);
            screen.DropOnList(admiral);
            u.InvokePendingSimThreadActions();
            Assert.IsTrue(cadet.InPool && cadet.Held, "the cadet in the pool, held");
            Assert.IsTrue(admiral.Held && fleet.Admiral == null, "the admiral in the pool, held");
        });
}

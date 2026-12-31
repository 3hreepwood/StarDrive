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
            Assert.IsFalse(screen.OfficersButton.Visible);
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
            StringAssert.Contains(screen.OfficersButton.Text.Text, Localizer.Token(GameText.SettingOff));

            screen.OfficersButton.OnClick(screen.OfficersButton);
            Assert.IsTrue(screen.OfficersMode);
            Assert.IsTrue(screen.OfficerList.Visible && !shipList.Visible, "the officers list in the ship list's place");
            StringAssert.Contains(screen.OfficersButton.Text.Text, Localizer.Token(GameText.SettingOn));
            Assert.AreSame(admiral, screen.OfficerList.List.AllEntries.Single().Admiral, "the Admirals tab lists the admirals");

            screen.OfficersButton.OnClick(screen.OfficersButton);
            Assert.IsTrue(shipList.Visible && !screen.OfficerList.Visible, "off again: the ship list is back");
            Assert.IsFalse(screen.OfficersScreenButton.Visible);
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

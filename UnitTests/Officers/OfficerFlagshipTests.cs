using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Fleets;
using Ship_Game.GameScreens.FleetDesign;
using Ship_Game.Officers;
using Ship_Game.Ships;
using UnitTests.UI;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Officers;

/// <summary>
/// The player's chosen flagship: a warship of the fleet the player makes flagship stays it, also when a larger warship
/// joins, while it is alive, in the fleet and the player's; destroyed, captured, scrapped or gone from the fleet, the
/// choice ends and the flagship is picked automatically again; "Back to automatic" ends it too. Only warships, only
/// the player's fleets; the admiral moves aboard out of combat; the choice is saved.
/// </summary>
[TestClass]
public class OfficerFlagshipTests : StarDriveTest
{
    const string Warship = "Terran-Prototype";
    const string SmallWarship = "Corsair";
    const string TroopShip = "Proton Troopship  Mk1";

    public OfficerFlagshipTests()
    {
        LoadStarterShips(Warship, SmallWarship, TroopShip);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        AddHomeWorldToEmpire(new Vector2(400_000f), Player);
        AddHomeWorldToEmpire(new Vector2(-400_000f), Enemy);
        UState.P.EnableOfficers = true;
    }

    Ship Spawn(string design, Empire owner, float y) => SpawnShip(design, owner, new Vector2(20_000f, y) * (owner == Player ? 1f : -1f));

    // the player's fleet of a large warship and a small one, the large one its automatic flagship
    (Fleet Fleet, Ship Large, Ship Small) Fleet()
    {
        Fleet fleet = Player.CreateFleet(1, null);
        Ship large = Spawn(Warship, Player, 0f), small = Spawn(SmallWarship, Player, 1000f);
        fleet.AddShip(large);
        fleet.AddShip(small);
        fleet.Update(FixedSimTime.Zero);
        Assert.IsTrue(large.SurfaceArea > small.SurfaceArea, "setup: sizes");
        Assert.AreSame(large, fleet.CommandShip, "setup: the larger warship is the automatic flagship");
        return (fleet, large, small);
    }

    [TestMethod]
    public void AChosenFlagshipStaysWhenALargerWarshipJoins()
    {
        (Fleet fleet, Ship large, Ship small) = Fleet();
        Assert.IsTrue(fleet.ChooseFlagship(small));
        fleet.Update(FixedSimTime.Zero);
        Assert.AreSame(small, fleet.CommandShip, "the chosen one leads");
        Ship larger = Spawn(Warship, Player, 2000f);
        fleet.AddShip(larger);
        fleet.Update(FixedSimTime.Zero);
        Assert.AreSame(small, fleet.CommandShip, "a larger warship joining does not replace it");
        Assert.AreSame(small, fleet.ChosenFlagship);
    }

    [TestMethod]
    public void BackToAutomaticTheLargestWarshipLeadsAgain()
    {
        (Fleet fleet, Ship large, Ship small) = Fleet();
        fleet.ChooseFlagship(small);
        fleet.Update(FixedSimTime.Zero);
        fleet.ClearChosenFlagship();
        fleet.Update(FixedSimTime.Zero);
        Assert.IsNull(fleet.ChosenFlagship);
        Assert.AreSame(large, fleet.CommandShip, "the automatic pick again");
    }

    void AssertTheChoiceEndsWhen(System.Action<Fleet, Ship> lose, string what)
    {
        (Fleet fleet, Ship large, Ship small) = Fleet();
        fleet.ChooseFlagship(small);
        fleet.Update(FixedSimTime.Zero);
        lose(fleet, small);
        fleet.Update(FixedSimTime.Zero);
        Assert.IsNull(fleet.ChosenFlagship, $"{what}: the choice ends");
        Assert.AreSame(large, fleet.CommandShip, $"{what}: the automatic pick takes over");
    }

    [TestMethod]
    public void TheChoiceEndsWhenTheShipIsDestroyed()
        => AssertTheChoiceEndsWhen((_, s) => s.InstantKill(), "destroyed");

    [TestMethod]
    public void TheChoiceEndsWhenTheShipIsCaptured()
        => AssertTheChoiceEndsWhen((_, s) =>
        {
            s.LoyaltyChangeFromBoarding(Enemy, addNotification: false);
            RunObjectsSim(TestSimStep); // the capture takes on the ship's update
            Assert.AreSame(Enemy, s.Loyalty, "setup: boarded");
        }, "captured");

    [TestMethod]
    public void TheChoiceEndsWhenTheShipLeavesTheFleetAsWhenScrapped()
        => AssertTheChoiceEndsWhen((f, s) => f.RemoveShip(s, clearOrders: true), "left the fleet (scrapped, refit, moved)");

    [TestMethod]
    public void TheChoiceEndsAtOnceWhenTheShipLeavesTheFleet()
    {
        (Fleet fleet, Ship large, Ship small) = Fleet();
        fleet.ChooseFlagship(small);
        fleet.RemoveShip(small, clearOrders: true);
        Assert.IsNull(fleet.ChosenFlagship, "cleared as it leaves, before the next update");
    }

    [TestMethod]
    public void TheFleetsUpdateEndsAChoiceThatCannotBeTheFlagship()
    {
        (Fleet fleet, Ship large, Ship small) = Fleet();
        Fleet other = Player.CreateFleet(2, null);
        Ship elsewhere = Spawn(SmallWarship, Player, 5000f);
        other.AddShip(elsewhere);
        fleet.ChosenFlagship = elsewhere; // as a save could hold: a ship of another fleet
        fleet.Update(FixedSimTime.Zero);
        Assert.IsNull(fleet.ChosenFlagship, "the update's check ends it");
        Assert.AreSame(large, fleet.CommandShip);
    }

    [TestMethod]
    public void TheChoiceEndsWhenTheShipIsNoLongerTheOwnersEvenStillListed()
    {
        // the fleet's own check, without the removal from the fleet: a ship that became another empire's
        (Fleet fleet, Ship large, Ship small) = Fleet();
        fleet.ChooseFlagship(small);
        fleet.Update(FixedSimTime.Zero);
        Assert.IsTrue(fleet.CanBeChosenFlagship(small));
        small.InstantKill();
        Assert.IsFalse(fleet.CanBeChosenFlagship(small), "a dead ship cannot be the chosen flagship");
    }

    [TestMethod]
    public void OnlyAWarshipOfThePlayersFleetCanBeChosen()
    {
        (Fleet fleet, Ship large, Ship _) = Fleet();
        Ship troops = Spawn(TroopShip, Player, 3000f);
        fleet.AddShip(troops);
        Assert.IsFalse(fleet.ChooseFlagship(troops), "not a warship");
        Assert.IsFalse(fleet.ChooseFlagship(Spawn(Warship, Player, 4000f)), "not in the fleet");
        Assert.IsNull(fleet.ChosenFlagship);

        Fleet theirs = Enemy.CreateFleet(1, null);
        Ship theirShip = Spawn(SmallWarship, Enemy, 0f);
        theirs.AddShip(theirShip);
        Assert.IsFalse(theirs.ChooseFlagship(theirShip), "the AI never has a chosen flagship");
    }

    [TestMethod]
    public void TheAdmiralMovesAboardTheChosenFlagshipOutOfCombat()
    {
        (Fleet fleet, Ship large, Ship small) = Fleet();
        Player.Officers = new EmpireOfficers();
        Officer admiral = Player.Officers.Recruit(Player);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(large, fleet.AdmiralShip, "setup: aboard the automatic flagship");
        large.InCombat = true;
        fleet.ChooseFlagship(small);
        fleet.Update(FixedSimTime.Zero);
        Assert.AreSame(large, fleet.AdmiralShip, "in combat: it stays where it is");
        large.InCombat = false;
        fleet.Update(FixedSimTime.Zero);
        Assert.AreSame(small, fleet.AdmiralShip, "out of combat: aboard the chosen flagship");
        Assert.AreSame(admiral, fleet.Admiral);
    }
}

/// <summary>The fleet screen's Make flagship button and its flagship line, under the Admirals rule</summary>
[TestClass]
public class FleetScreenFlagshipTests : UIScaleTestBase
{
    [TestMethod]
    public void MakeFlagshipShowsOnAWarshipOfTheFleetAndBackToAutomaticOnTheChosenOne()
    {
        OnScreen(1920, 1080, 1, () =>
        {
            UniverseScreen u = OpenUniverse();
            u.UState.P.EnableOfficers = true;
            Empire player = u.UState.Player;
            LoadStarterShips("Terran-Prototype", "Corsair");
            Fleet fleet = player.CreateFleet(1, null);
            Ship large = SpawnShip("Terran-Prototype", player, new Vector2(20_000f, 0f));
            Ship small = SpawnShip("Corsair", player, new Vector2(20_000f, 1000f));
            fleet.AddShip(large);
            fleet.AddShip(small);
            fleet.Update(FixedSimTime.Zero);
            FleetDesignScreen screen = Open(new FleetDesignScreen(u, u.EmpireUI));
            screen.SelectedFleet = fleet;
            var selected = Get<Array<FleetDataNode>>(screen, "SelectedNodeList");

            StringAssert.Contains(screen.FlagshipLine(fleet), "(automatic)", "with nothing selected");
            selected.Add(fleet.DataNodes.First(n => n.Ship == small));
            screen.UpdateFlagshipButton();
            Assert.IsTrue(screen.FlagshipButton.Visible, "on a warship of the fleet");
            AssertEqual(Localizer.Token(GameText.FleetMakeFlagship), screen.FlagshipButton.Text.Text);

            screen.FlagshipButton.OnClick(screen.FlagshipButton);
            u.InvokePendingSimThreadActions();
            Assert.AreSame(small, fleet.ChosenFlagship, "made flagship");
            screen.UpdateFlagshipButton();
            AssertEqual(Localizer.Token(GameText.FleetFlagshipAutomaticButton), screen.FlagshipButton.Text.Text, "Back to automatic");
            StringAssert.Contains(screen.FlagshipLine(fleet), "(chosen)");

            screen.FlagshipButton.OnClick(screen.FlagshipButton);
            u.InvokePendingSimThreadActions();
            Assert.IsNull(fleet.ChosenFlagship, "back to automatic");

            u.UState.P.EnableOfficers = false;
            screen.UpdateFlagshipButton();
            Assert.IsFalse(screen.FlagshipButton.Visible, "hidden without the Admirals rule");
            Assert.IsNull(screen.FlagshipLine(fleet), "and no flagship line");
        });
    }
}

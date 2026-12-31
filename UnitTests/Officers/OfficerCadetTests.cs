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
/// Cadets: the capital trains one every CadetTrainingTurns, faster with the techs' and buildings' Cadet Training Bonus
/// (a mod's academy, which can be capital-only), while the cadet pool has room.
/// </summary>
[TestClass]
public class OfficerCadetTests : StarDriveTest
{
    readonly Planet Home;

    public OfficerCadetTests()
    {
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        Home = AddHomeWorldToEmpire(new Vector2(400_000f), Player);
        AddHomeWorldToEmpire(new Vector2(-400_000f), Enemy);
        UState.P.EnableOfficers = true;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Player.Officers = new EmpireOfficers();
        Enemy.Officers = new EmpireOfficers();
    }

    GamePlayGlobals G => GlobalStats.Defaults;

    Notification[] Notifications => ((Array<Notification>)typeof(NotificationManager)
        .GetField("NotificationList", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Universe.NotificationManager)).ToArray();

    [TestMethod]
    public void TheCapitalTrainsACadetEveryCadetTrainingTurns()
    {
        Assert.AreSame(Home, Player.Capital, "setup: the capital");
        for (int turn = 1; turn < G.CadetTrainingTurns; ++turn)
            EmpireOfficers.UpdateTurn(Player);
        AssertEqual(0, Player.Officers.Cadets.Count, $"not before {G.CadetTrainingTurns} turns");
        AssertEqual(1, Player.Officers.TurnsToNextCadet(Player), "one turn to go");
        EmpireOfficers.UpdateTurn(Player);
        AssertEqual(1, Player.Officers.Cadets.Count, "one trained");
        Assert.IsTrue(Notifications.Any(n => n.Message.Contains(Player.Officers.Cadets[0].Name)), "the player is told");
    }

    [TestMethod]
    public void TheCadetPoolLimitStopsTheTraining()
    {
        for (int i = 0; i < G.MaxCadetsInPool; ++i)
            Player.Officers.NewCadet(Player);
        for (int turn = 0; turn < G.CadetTrainingTurns * 2; ++turn)
            EmpireOfficers.UpdateTurn(Player);
        AssertEqual(G.MaxCadetsInPool, Player.Officers.Cadets.Count, "no more while the pool is full");
        AssertEqual(0, Player.Officers.TurnsToNextCadet(Player));
    }

    const string TestBuilding = "Tracking Station"; // any building: a test gives it the cadet fields, as a mod would

    // a building of the planet with the cadet bonuses a mod's academy would have
    Building PlaceCadetBuilding(Planet planet, float training, float experience, bool capitalOnly)
    {
        Building b = ResourceManager.CreateBuilding(planet, TestBuilding);
        b.CadetTrainingBonus = training;
        b.CadetExperienceBonus = experience;
        b.CapitalOnly = capitalOnly;
        planet.TilesList.First(t => t.NoBuildingOnTile).PlaceBuilding(b, planet);
        return b;
    }

    [TestMethod]
    public void TheBaseGameHasNoAcademyTheCapitalTrainsAtTheBaseRate()
    {
        Assert.IsFalse(ResourceManager.BuildingsDict.ContainsKey("Academy"), "no Academy building of ours");
        Assert.IsFalse(ResourceManager.TryGetTech("OfficerAcademy", out _), "nor its tech");
        AssertEqual(1f / G.CadetTrainingTurns, EmpireOfficers.CadetsPerTurn(Player), "the capital is the academy");
    }

    [TestMethod]
    public void AnyBuildingsCadetBonusesAddToTheRatesACapitalOnlyOneOnlyOnTheCapital()
    {
        float plain = EmpireOfficers.CadetsPerTurn(Player);
        PlaceCadetBuilding(Home, training: 1f, experience: 0.5f, capitalOnly: true);
        AssertEqual(2f * plain, EmpireOfficers.CadetsPerTurn(Player), "CadetTrainingBonus 1 doubles the training");
        AssertEqual(0.5f, EmpireOfficers.ExperienceBonus(Player), "and CadetExperienceBonus speeds the cadets' experience");

        PropertyInfo capital = typeof(Empire).GetProperty(nameof(Empire.Capital))!;
        Planet colony = AddDummyPlanetToEmpire(new Vector2(450_000f), Player);
        capital.SetValue(Player, colony); // the capital moves away
        AssertEqual(plain, EmpireOfficers.CadetsPerTurn(Player), "a capital-only one works only on the capital");
        capital.SetValue(Player, Home);

        PlaceCadetBuilding(Home, training: 0.5f, experience: 0f, capitalOnly: false);
        AssertEqual(2.5f * plain, EmpireOfficers.CadetsPerTurn(Player), "the bonuses of several buildings add up");

        MethodInfo unlock = typeof(TechEntry).GetMethod("UnlockOtherBonuses", BindingFlags.Static | BindingFlags.NonPublic)!;
        unlock.Invoke(null, new object[] { Player, new Technology.UnlockedBonus { BonusType = "Cadet Training Bonus", Bonus = 0.5f } });
        unlock.Invoke(null, new object[] { Player, new Technology.UnlockedBonus { BonusType = "Cadet Experience Bonus", Bonus = 1f } });
        AssertEqual(3f * plain, EmpireOfficers.CadetsPerTurn(Player), "a tech's Cadet Training Bonus adds to it");
        AssertEqual(1.5f, EmpireOfficers.ExperienceBonus(Player), "and its Cadet Experience Bonus");
    }

    [TestMethod]
    public void ACapitalOnlyBuildingCanBeBuiltOnlyOnTheCapital()
    {
        Building template = ResourceManager.GetBuildingTemplate(TestBuilding);
        Planet colony = AddDummyPlanetToEmpire(new Vector2(450_000f), Player);
        Player.UnlockTech("SubspaceCommunication", TechUnlockType.Normal); // unlocks the test building
        try
        {
            template.CapitalOnly = true; // as a mod's academy would be
            Home.RefreshBuildingsWeCanBuildHere();
            colony.RefreshBuildingsWeCanBuildHere();
            Assert.IsTrue(Home.GetBuildingsCanBuild().Any(b => b.Name == TestBuilding), "the capital can build it");
            Assert.IsFalse(colony.GetBuildingsCanBuild().Any(b => b.Name == TestBuilding), "another planet cannot");
        }
        finally
        {
            template.CapitalOnly = false;
        }
        colony.RefreshBuildingsWeCanBuildHere();
        Assert.IsTrue(colony.GetBuildingsCanBuild().Any(b => b.Name == TestBuilding), "setup: without the option it can");
    }
}

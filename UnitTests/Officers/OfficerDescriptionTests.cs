using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Fleets;
using Ship_Game.Officers;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Officers;

/// <summary>
/// An officer's description: its temperament and the branch it picked most with one or two of those perks, then its
/// record, counted as it serves: each fleet it takes, each battle its fleet leaves, each enemy ship its ships destroy,
/// each flagship lost. A cadet gets one sentence from its temperament.
/// </summary>
[TestClass]
public class OfficerDescriptionTests : StarDriveTest
{
    const string Warship = "Terran-Prototype";

    public OfficerDescriptionTests()
    {
        LoadStarterShips(Warship);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        AddHomeWorldToEmpire(new Vector2(400_000f), Player);
        AddHomeWorldToEmpire(new Vector2(-400_000f), Enemy);
        UState.P.EnableOfficers = true;
    }

    (Fleet Fleet, Officer Admiral) Led()
    {
        Fleet fleet = Player.CreateFleet(1, null);
        for (int i = 0; i < 2; ++i)
            fleet.AddShip(SpawnShip(Warship, Player, new Vector2(20_000f, 1000f * i)));
        fleet.Update(FixedSimTime.Zero);
        Player.Officers = new EmpireOfficers();
        Officer admiral = Player.Officers.Recruit(Player);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(admiral, fleet.Admiral, "setup: the admiral leads");
        return (fleet, admiral);
    }

    [TestMethod]
    public void TheRecordCountsFleetsBattlesKillsAndFlagshipsLost()
    {
        (Fleet fleet, Officer admiral) = Led();
        AssertEqual(1, admiral.FleetsLed, "it took a fleet");

        EmpireOfficers.FleetLeftBattle(fleet, defendedOurPlanet: false);
        AssertEqual(1, admiral.Battles, "a battle fought and left");

        Ship victim = SpawnShip(Warship, Enemy, new Vector2(-200_000f));
        fleet.Ships[0].AddKill(victim);
        fleet.Update(FixedSimTime.Zero);
        AssertEqual(1, admiral.ShipsDestroyed, "an enemy ship destroyed by its fleet");
        fleet.Update(FixedSimTime.Zero);
        AssertEqual(1, admiral.ShipsDestroyed, "counted once");

        fleet.AdmiralShip.InstantKill();
        fleet.Update(FixedSimTime.Zero);
        AssertEqual(1, admiral.FlagshipsLost, "its flagship lost");
        AssertEqual(0, admiral.TimesCaptured, "destroyed, not captured");
    }

    [TestMethod]
    public void TheDescriptionNamesTheTemperamentTheBranchPickedMostAndTheRecord()
    {
        Player.Officers = new EmpireOfficers();
        Officer a = Player.Officers.Recruit(Player);
        a.Temperament = Temperament.Bold;
        a.Perks.Clear();
        string none = OfficerDescription.Of(a);
        StringAssert.StartsWith(none, string.Format(Localizer.Token(GameText.OfficerDescNoPerk), Localizer.Token(GameText.OfficerDescBold)),
                                "its temperament and no perk yet");
        StringAssert.Contains(none, string.Format(Localizer.Token(GameText.OfficerDescNoRecord), 0), "and no battles yet");

        a.Perks.Add(AdmiralPerks.Of(1, PerkBranch.Defensive).Id);
        a.Perks.Add(AdmiralPerks.Of(2, PerkBranch.Tactical).Id);
        a.Perks.Add(AdmiralPerks.Of(3, PerkBranch.Defensive).Id);
        a.FleetsLed = 2; a.Battles = 5; a.ShipsDestroyed = 14; a.FlagshipsLost = 1; a.TimesCaptured = 1;
        string text = OfficerDescription.Of(a);
        StringAssert.StartsWith(text, string.Format(Localizer.Token(GameText.OfficerDescFavoursTwo), Localizer.Token(GameText.OfficerDescBold),
                                                    Localizer.Token(GameText.PerkBranchDefensive),
                                                    AdmiralPerks.Of(3, PerkBranch.Defensive).Name, AdmiralPerks.Of(1, PerkBranch.Defensive).Name),
                                "the branch picked most, its latest two perks");
        StringAssert.EndsWith(text, string.Format(Localizer.Token(GameText.OfficerDescRecord), 2, 5, 14, 1, 1), "then its record");

        a.Temperament = Temperament.Methodical; // favours Command
        a.Perks.Clear();
        a.Perks.Add(AdmiralPerks.Of(1, PerkBranch.Defensive).Id);
        a.Perks.Add(AdmiralPerks.Of(2, PerkBranch.Command).Id);
        StringAssert.Contains(OfficerDescription.Of(a), string.Format(Localizer.Token(GameText.OfficerDescFavoursOne), Localizer.Token(GameText.OfficerDescMethodical),
                                                                      Localizer.Token(GameText.OfficerCommand), AdmiralPerks.Of(2, PerkBranch.Command).Name),
                              "a tie: the temperament's branch (Methodical: Command)");
    }

    [TestMethod]
    public void ACadetGetsOneSentenceFromItsTemperament()
    {
        Player.Officers = new EmpireOfficers();
        Cadet c = Player.Officers.NewCadet(Player);
        c.Temperament = Temperament.Methodical;
        AssertEqual(Localizer.Token(GameText.CadetDescMethodical), OfficerDescription.Of(c));
    }
}

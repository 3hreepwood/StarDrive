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
/// Cadet traits: when an admiral picks a perk, each cadet serving on a flank of its fleet learns it as a trait. A trait
/// does nothing while its officer is a cadet; once promoted it works as the perk at TraitStrength (25%), reaching the
/// same ships. At most MaxTraits (5), a new one replacing the oldest; the same trait never twice; a perk and the same
/// trait both count. Veteran Crews as a trait gives +10% ship experience; Tactical Genius and Inspiring Leader as
/// traits multiply by 1.25. Traits are saved, and the AI's cadets learn them too.
/// </summary>
[TestClass]
public class OfficerTraitTests : StarDriveTest
{
    const string Warship = "Terran-Prototype";
    const string SmallWarship = "Corsair";
    const string Carrier = "TEST_Heavy Carrier mk1";

    public OfficerTraitTests()
    {
        LoadStarterShips(Warship, SmallWarship, Carrier);
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        AddHomeWorldToEmpire(new Vector2(400_000f), Player);
        AddHomeWorldToEmpire(new Vector2(-400_000f), Enemy);
        UState.P.EnableOfficers = true;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Player.Officers = new EmpireOfficers();
        Enemy.Officers = new EmpireOfficers();
    }

    OfficerSettings G => ResourceManager.OfficerSettings;

    Notification[] Notifications => ((Array<Notification>)typeof(NotificationManager)
        .GetField("NotificationList", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Universe.NotificationManager)).ToArray();

    // a fleet of six ships over several flanks, led by a fresh admiral whose rank 1 choice waits
    (Fleet Fleet, Officer Admiral) Led(Empire owner)
    {
        Fleet fleet = owner.CreateFleet(1, null);
        string[] designs = { Warship, Carrier, SmallWarship };
        for (int i = 0; i < 6; ++i)
            fleet.AddShip(SpawnShip(designs[i % 3], owner, new Vector2(20_000f, 1500f * i) * (owner == Player ? 1f : -1f)));
        fleet.AutoArrange();
        fleet.Update(FixedSimTime.Zero);
        if (!owner.isPlayer)
            typeof(Fleet).GetProperty(nameof(Fleet.Kept))!.SetValue(fleet, true);
        Officer admiral = owner.Officers.Recruit(owner);
        admiral.Perks.Clear();
        return (fleet, admiral);
    }

    // a cadet aboard a ship of a flank of the fleet
    Cadet CadetOn(Empire owner, Fleet fleet, int flankIndex = 0)
    {
        FleetFlank flank = EmpireOfficers.AllFlanks.Where(f => fleet.ShipsOf(f).Count > 0).ElementAt(flankIndex);
        Cadet cadet = owner.Officers.NewCadet(owner);
        Assert.IsTrue(EmpireOfficers.AssignCadet(owner, cadet, fleet, flank), "setup: a cadet on a flank");
        return cadet;
    }

    static string[] TraitIds(Trait[] traits) => traits.Select(t => t.PerkId).ToArray();

    // a promoted admiral holding these traits, as one made from a cadet
    static Officer WithTraits(params string[] perkIds)
    {
        var a = new Officer(999, "Taught");
        foreach (string id in perkIds)
            a.Traits.Add(new Trait { PerkId = id, From = "Kirk" });
        return a;
    }

    [TestMethod]
    public void ACadetOnAFlankLearnsThePerkItsAdmiralPicksAsATrait()
    {
        (Fleet fleet, Officer admiral) = Led(Player);
        EmpireOfficers.UpdateTurn(Player);
        Assert.AreSame(admiral, fleet.Admiral, "setup: the admiral leads");
        Cadet aboard = CadetOn(Player, fleet), second = CadetOn(Player, fleet, 1);
        Cadet pool = Player.Officers.NewCadet(Player);
        pool.Held = true; // stays in the pool
        Assert.IsTrue(EmpireOfficers.PickPerk(Player, admiral, PerkBranch.Defensive));
        string id = AdmiralPerks.Of(1, PerkBranch.Defensive).Id;
        CollectionAssert.AreEqual(new[] { id }, TraitIds(aboard.TraitsCopy()), "the cadet aboard learns it");
        AssertEqual(admiral.Name, aboard.Traits[0].From, "from its admiral");
        CollectionAssert.AreEqual(new[] { id }, TraitIds(second.TraitsCopy()), "every cadet on the fleet's flanks");
        AssertEqual(0, pool.Traits.Count, "not a cadet in the pool");
        Assert.IsTrue(aboard.RecordCopy().Any(l => l.Words() == string.Format(Localizer.Token(GameText.RecCadetLearned), AdmiralPerks.Find(id).Name, admiral.Name)),
                      "on its record, with the perk's name");
        string perk = AdmiralPerks.Of(1, PerkBranch.Defensive).Name;
        AssertEqual(1, Notifications.Count(n => n.Message.Contains(perk) && n.Message.Contains(aboard.Name) && n.Message.Contains(second.Name)),
                    "one message for the cadets who learned it at once");
    }

    [TestMethod]
    public void TheAutoPickTeachesToo()
    {
        (Fleet fleet, Officer admiral) = Led(Player);
        EmpireOfficers.UpdateTurn(Player);
        Cadet aboard = CadetOn(Player, fleet);
        UState.StarDate += (G.PerkAutoPickTurns + 1) * 0.1f;
        EmpireOfficers.UpdateTurn(Player); // the player did not choose: picked for them
        AssertEqual(1, admiral.Perks.Count, "setup: auto-picked");
        CollectionAssert.AreEqual(admiral.Perks.ToArray(), TraitIds(aboard.TraitsCopy()));
    }

    [TestMethod]
    public void TheAIsCadetsLearnTraitsToo()
    {
        (Fleet fleet, Officer admiral) = Led(Enemy);
        Cadet aboard = CadetOn(Enemy, fleet);
        EmpireOfficers.UpdateTurn(Enemy); // the AI's admiral takes the fleet and picks at once
        Assert.AreSame(admiral, fleet.Admiral, "setup: the AI admiral leads");
        AssertEqual(1, admiral.Perks.Count, "setup: it picked");
        CollectionAssert.AreEqual(admiral.Perks.ToArray(), TraitIds(aboard.TraitsCopy()), "its cadet learned it");
    }

    [TestMethod]
    public void TraitsDoNothingWhileACadetAndWorkAt25PercentOncePromoted()
    {
        (Fleet fleet, Officer admiral) = Led(Player);
        EmpireOfficers.UpdateTurn(Player);
        Cadet cadet = CadetOn(Player, fleet);
        cadet.Traits.Add(new Trait { PerkId = "FocusedFire", From = admiral.Name });
        fleet.OfficerBonusKey = default;
        EmpireOfficers.RefreshBonus(fleet);
        AssertEqual(0f, fleet.OfficerBonus?.Damage ?? 0f, "a cadet's trait gives its fleet nothing");

        while (Player.Officers.All.Count >= EmpireOfficers.AdmiralLimit(Player) - 1)
            Player.Officers.All.RemoveAt(Player.Officers.All.Count - 1); // room for one more admiral
        EmpireOfficers.AddCadetXp(Player, cadet, EmpireOfficers.PromotionXp * 100f);
        Officer promoted = Player.Officers.All.FirstOrDefault(o => o.Name == cadet.Name);
        Assert.IsNotNull(promoted, "setup: promoted");
        CollectionAssert.AreEqual(new[] { "FocusedFire" }, TraitIds(promoted.TraitsCopy()), "its traits come with it");
        AssertEqual(0.10f * G.TraitStrength, AdmiralPerks.BonusOf(promoted).Damage, "+2.5%: the perk at 25%");
    }

    [TestMethod]
    public void AtMostFiveTraitsANewOneReplacingTheOldest()
    {
        var traits = new Array<Trait>();
        string[] ids = { "TargetLock", "ShieldsUp", "AcademyMentor", "FocusedFire", "DamageControl", "TightFormation" };
        foreach (string id in ids)
            Assert.IsTrue(Trait.Learn(traits, id, "Kirk"));
        AssertEqual(G.MaxTraits, traits.Count, "five");
        CollectionAssert.AreEqual(ids.Skip(1).ToArray(), TraitIds(traits.ToArray()), "the sixth replaced the oldest");
    }

    [TestMethod]
    public void TheSameTraitFromAnotherAdmiralDoesNotStackOrTakeASlot()
    {
        var traits = new Array<Trait>();
        Assert.IsTrue(Trait.Learn(traits, "FocusedFire", "Kirk"));
        Assert.IsFalse(Trait.Learn(traits, "FocusedFire", "Picard"), "already has it");
        AssertEqual(1, traits.Count);
        AssertEqual("Kirk", traits[0].From, "kept from the first admiral");
    }

    [TestMethod]
    public void APerkAndTheSameTraitBothCount()
    {
        Officer a = WithTraits("FocusedFire");
        a.Perks.Add("FocusedFire");
        AssertEqual(0.10f + 0.10f * G.TraitStrength, AdmiralPerks.BonusOf(a).Damage, "100% + 25%");
    }

    [TestMethod]
    public void VeteranCrewsAsATraitGivesShipExperienceInsteadOfALevel()
    {
        OfficerBonus bonus = AdmiralPerks.BonusOf(WithTraits("VeteranCrews"));
        AssertEqual(0.10f, bonus.Experience, "+10% ship experience, as the perk file sets");
        AssertEqual(0, bonus.VeteranLevels, "no level");
    }

    [TestMethod]
    public void TacticalGeniusAndInspiringLeaderAsTraitsMultiplyBy125()
    {
        Officer genius = WithTraits("TacticalGenius");
        genius.Perks.Add("FocusedFire");
        AssertEqual(0.10f * 1.25f, AdmiralPerks.BonusOf(genius).Damage, "the Tactical perk x1.25");
        genius.Perks.Add("TacticalGenius");
        AssertEqual(0.10f * 2.25f, AdmiralPerks.BonusOf(genius).Damage, "the perk and the trait: x2 + x0.25");

        AssertEqual(1.25f, AdmiralPerks.BonusOf(WithTraits("InspiringLeader")).RankBonusMultiplier, "the rank experience bonus x1.25");
    }

    [TestMethod]
    public void TheTraitLineAndTheCadetsDescriptionNameTheAdmiral()
    {
        StringAssert.Contains(OfficersScreen.TraitLine(new Trait { PerkId = "FocusedFire", From = "Kirk" }), "Kirk");
        StringAssert.Contains(OfficersScreen.TraitLine(new Trait { PerkId = "FocusedFire", From = "Kirk" }), "25");
        Cadet cadet = Player.Officers.NewCadet(Player);
        Assert.IsFalse(OfficerDescription.Of(cadet).Contains(string.Format(Localizer.Token(GameText.OfficerDescTrainedUnder), "")), "no traits: no teacher");
        cadet.Traits.Add(new Trait { PerkId = "FocusedFire", From = "Kirk" });
        StringAssert.EndsWith(OfficerDescription.Of(cadet), string.Format(Localizer.Token(GameText.OfficerDescTrainedUnder), "Kirk"));
    }
}

using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.DiplomacyScreen;
using Ship_Game.Officers;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Officers;

/// <summary>
/// Trading prisoners in diplomacy (Stage B): the captor can return its prisoners to their own empire in a deal, for a
/// prisoner, a colony, a tech, an artifact or a treaty, or as a sweetener; they are worth little, one's own back a little
/// more; only between captor and owner, major empires only. The AI adds the prisoners it holds to its own offers, and
/// AI trades with AI the same way. Peace, a surrender or a federation sends every prisoner between the two home, with
/// no trust for it; a return in a trade is a gift whose trust is capped lower. The hand-over runs on the sim thread.
/// </summary>
[TestClass]
public class OfficerPrisonerTradeTests : StarDriveTest
{
    public OfficerPrisonerTradeTests()
    {
        CreateUniverseAndPlayerEmpire();
        CreateThirdMajorEmpire();
        UState.Objects.EnableParallelUpdate = false;
        AddHomeWorldToEmpire(new Vector2(400_000f), Player);
        AddHomeWorldToEmpire(new Vector2(-400_000f), Enemy);
        AddHomeWorldToEmpire(new Vector2(0f, 400_000f), ThirdMajor);
        UState.P.EnableOfficers = true;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Player.Officers = new EmpireOfficers();
        Enemy.Officers = new EmpireOfficers();
        ThirdMajor.Officers = new EmpireOfficers();
    }

    OfficerSettings G => ResourceManager.OfficerSettings;

    // an admiral of the owner the captor holds, for a few more turns
    Officer Prisoner(Empire owner, Empire captor, int rank = 1)
    {
        Officer prisoner = owner.Officers.Recruit(owner);
        prisoner.Rank = rank;
        prisoner.HeldBy = captor;
        prisoner.AwayUntil = UState.StarDate + 5f;
        return prisoner;
    }

    void AssertReturned(Officer prisoner, string what)
    {
        Assert.IsNull(prisoner.HeldBy, $"{what}: no longer held");
        Assert.IsTrue(EmpireOfficers.IsAvailable(prisoner, UState.StarDate), $"{what}: back, free for a fleet");
    }

    void AssertHeld(Officer prisoner, Empire captor, string what)
    {
        Assert.AreSame(captor, prisoner.HeldBy, $"{what}: still held");
        Assert.IsFalse(EmpireOfficers.IsAvailable(prisoner, UState.StarDate), $"{what}: still away");
    }

    // the player and the AI make a deal: what each gives, as the trade screen's Accept does
    void Deal(Offer playerGives, Offer aiGives)
        => Player.AI.AcceptOffer(playerGives, aiGives, Player, Enemy, Offer.Attitude.Respectful, 1f);

    static Offer Returning(params Officer[] prisoners)
    {
        var offer = new Offer();
        foreach (Officer p in prisoners)
            offer.PrisonersOffered.Add(p);
        return offer;
    }

    Notification[] Notifications => ((Array<Notification>)typeof(NotificationManager)
        .GetField("NotificationList", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Universe.NotificationManager)).ToArray();

    [TestMethod]
    public void APrisonerIsListedOnlyForItsCaptorAndItsOwner()
    {
        Officer ours = Prisoner(Player, Enemy);
        Officer theirs = Prisoner(Enemy, Player);
        CollectionAssert.AreEqual(new[] { ours }, EmpireOfficers.PrisonersHeld(Enemy, Player).ToArray(), "our admiral they hold");
        CollectionAssert.AreEqual(new[] { theirs }, EmpireOfficers.PrisonersHeld(Player, Enemy).ToArray(), "their admiral we hold");
        AssertEqual(0, EmpireOfficers.PrisonersHeld(ThirdMajor, Player).Count, "a third empire holds none of ours");
        AssertEqual(0, EmpireOfficers.PrisonersHeld(Player, ThirdMajor).Count, "nor we of theirs: no reselling");
        CreateRebelFaction();
        Prisoner(Player, Faction);
        AssertEqual(0, EmpireOfficers.PrisonersHeld(Faction, Player).Count, "and no trading with rebels: major empires only");

        // the trade screen: our side lists theirs we hold, their side ours they hold, under "Prisoners (N)"
        CollectionAssert.AreEqual(new[] { theirs }, PrisonerRows(Player, Enemy), "our side of the trade screen");
        CollectionAssert.AreEqual(new[] { ours }, PrisonerRows(Enemy, Player), "their side");
        AssertEqual(0, PrisonerRows(Player, ThirdMajor).Length, "with a third empire: none");
    }

    // the prisoner rows of one side of the trade screen, as built for the negotiation
    static Officer[] PrisonerRows(Empire side, Empire other)
    {
        var list = new DiplomacyOffersComponent(side, other, new Rectangle(0, 0, 300, 400), ResourceManager.Texture("UI/AcceptReject"));
        var otherList = new DiplomacyOffersComponent(other, side, new Rectangle(0, 0, 300, 400), ResourceManager.Texture("UI/AcceptReject"));
        list.StartNegotiation(otherList, new Offer(), new Offer());
        var scroll = (ScrollList<ItemToOffer>)typeof(DiplomacyOffersComponent).GetField("List", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(list);
        FieldInfo sub = typeof(ScrollListItemBase).GetField("SubEntries", BindingFlags.Instance | BindingFlags.NonPublic)!;
        string title = Localizer.Token(GameText.TradePrisoners);
        ItemToOffer header = scroll.AllEntries.FirstOrDefault(e => e.IsHeader && e.Title.StartsWith(title + " ("));
        Assert.IsNotNull(header, "the Prisoners heading is there under the Admirals rule");
        var rows = (Array<ScrollListItemBase>)sub.GetValue(header);
        return rows?.Select(r => ((ItemToOffer)r).Prisoner).ToArray() ?? System.Array.Empty<Officer>();
    }

    [TestMethod]
    public void APrisonerIsSwappedForAPrisoner()
    {
        Officer ours = Prisoner(Player, Enemy), theirs = Prisoner(Enemy, Player);
        Deal(Returning(theirs), Returning(ours));
        AssertReturned(ours, "ours");
        AssertReturned(theirs, "theirs");
        Assert.IsTrue(Player.Officers.All.ContainsRef(ours) && Enemy.Officers.All.ContainsRef(theirs), "each back to its own empire");
    }

    [TestMethod]
    public void APrisonerIsSwappedForAColonyATechAndAnArtifact()
    {
        Officer a = Prisoner(Player, Enemy), b = Prisoner(Player, Enemy), c = Prisoner(Player, Enemy);
        Planet colony = AddDummyPlanetToEmpire(new Vector2(200_000f), Player);
        Deal(new Offer { ColoniesOffered = { colony.Name } }, Returning(a));
        AssertReturned(a, "for a colony");
        Assert.AreSame(Enemy, colony.Owner, "the colony changed hands");

        string tech = ResourceManager.TechsList.First(t => !Enemy.HasUnlocked(t.UID) && t.Cost > 0).UID;
        Player.UnlockTech(tech, TechUnlockType.Normal);
        Deal(new Offer { TechnologiesOffered = { tech } }, Returning(b));
        AssertReturned(b, "for a tech");
        Assert.IsTrue(Enemy.HasUnlocked(tech), "the tech was given");

        Artifact artifact = ResourceManager.ArtifactsDict.Values.First(x => x.DiplomacyMod == 0f);
        Player.AddArtifact(artifact);
        Deal(new Offer { ArtifactsOffered = { artifact.Name } }, Returning(c));
        AssertReturned(c, "for an artifact");
        Assert.IsTrue(Enemy.data.OwnedArtifacts.Contains(artifact), "the artifact was given");
    }

    [TestMethod]
    public void APrisonerIsWorthLittleAndOnesOwnBackALittleMore()
    {
        Officer low = Prisoner(Player, Enemy, rank: 1), high = Prisoner(Player, Enemy, rank: 5);
        float artifactValue = (float)typeof(Ship_Game.AI.EmpireAI).GetProperty("ArtifactValue", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Enemy.AI)!;
        AssertEqual(G.PrisonerTradeValue + G.PrisonerTradeValuePerRank, EmpireOfficers.PrisonerValue(low, toOwner: false), "a small base and a little per rank");
        AssertGreaterThan(EmpireOfficers.PrisonerValue(high, false), EmpireOfficers.PrisonerValue(low, false), "more for a higher rank");
        AssertGreaterThan(artifactValue, EmpireOfficers.PrisonerValue(high, toOwner: true), "less than an artifact, even a rank 5 one's own back");
        AssertGreaterThan(EmpireOfficers.PrisonerValue(low, toOwner: true), EmpireOfficers.PrisonerValue(low, toOwner: false),
                          "one's own back is worth more to its owner than giving it up is to the captor");
    }

    [TestMethod]
    public void TheAIAcceptsAFairSwapOfPrisoners()
    {
        Officer ours = Prisoner(Player, Enemy), theirs = Prisoner(Enemy, Player);
        Enemy.GetRelations(Player).AtWar = Player.GetRelations(Enemy).AtWar = false;
        string answer = Enemy.AI.AnalyzeOffer(Returning(theirs), Returning(ours), Player, Offer.Attitude.Respectful);
        StringAssert.StartsWith(answer, "OfferResponse_Accept", "a swap of equal ranks is fair: their own back is worth more to them");
        AssertReturned(ours, "ours");
        AssertReturned(theirs, "theirs");
    }

    // the AI's treaty offer to another AI: the prisoner it holds goes back with the treaty it offers
    void AssertTheAIsOfferCarriesItsPrisoner(string offer, System.Func<bool> signed, params TreatyType[] before)
    {
        Officer held = Prisoner(ThirdMajor, Enemy);
        Relationship enemyToThird = Enemy.GetRelations(ThirdMajor), thirdToEnemy = ThirdMajor.GetRelations(Enemy);
        enemyToThird.AtWar = thirdToEnemy.AtWar = false;
        enemyToThird.TurnsKnown = thirdToEnemy.TurnsKnown = 1000;
        enemyToThird.turnsSinceLastContact = thirdToEnemy.turnsSinceLastContact = 1000;
        enemyToThird.Trust = thirdToEnemy.Trust = 100;
        enemyToThird.TrustUsed = thirdToEnemy.TrustUsed = 0;
        foreach (TreatyType treaty in before)
            Enemy.SignTreatyWith(ThirdMajor, treaty);

        typeof(Relationship).GetMethod(offer, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(enemyToThird, new object[] { Enemy });
        Assert.IsTrue(signed(), $"setup: the AI's {offer} was accepted");
        AssertReturned(held, $"the admiral it held went back with {offer}");
    }

    // the AI's treaty offer to another AI swaps the admiral it holds for its own the other holds
    void AssertTheAIsOfferAsksForItsAdmiral(string offer, System.Func<bool> signed, params TreatyType[] before)
    {
        Officer ours = Prisoner(Enemy, ThirdMajor);
        Officer theirs = Prisoner(ThirdMajor, Enemy); // what pays for the ask
        Relationship enemyToThird = Enemy.GetRelations(ThirdMajor), thirdToEnemy = ThirdMajor.GetRelations(Enemy);
        enemyToThird.AtWar = thirdToEnemy.AtWar = false;
        enemyToThird.TurnsKnown = thirdToEnemy.TurnsKnown = 1000;
        enemyToThird.turnsSinceLastContact = thirdToEnemy.turnsSinceLastContact = 1000;
        enemyToThird.Trust = thirdToEnemy.Trust = 100;
        enemyToThird.TrustUsed = thirdToEnemy.TrustUsed = 0;
        foreach (TreatyType treaty in before)
            Enemy.SignTreatyWith(ThirdMajor, treaty);

        typeof(Relationship).GetMethod(offer, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(enemyToThird, new object[] { Enemy });
        Assert.IsTrue(signed(), $"setup: the AI's {offer} was accepted");
        AssertReturned(ours, $"its admiral came back with {offer}");
        AssertReturned(theirs, "and the one it held went home");
    }

    [TestMethod]
    public void WithNothingToPayForItATreatyOfferDoesNotAskButPeaceAlwaysDoes()
    {
        Officer ours = Prisoner(Enemy, ThirdMajor);
        var theyGive = new Offer();
        EmpireOfficers.AskForPrisoners(theyGive, new Offer { NAPact = true }, Enemy, ThirdMajor, peace: false);
        AssertEqual(0, theyGive.PrisonersOffered.Count, "a treaty offer is not burdened with an ask it does not pay for");
        EmpireOfficers.AskForPrisoners(theyGive, new Offer { PeaceTreaty = true }, Enemy, ThirdMajor, peace: true);
        CollectionAssert.AreEqual(new[] { ours }, theyGive.PrisonersOffered.ToArray(), "a peace offer asks for them");
    }

    [TestMethod]
    public void AnAIPactOfferAsksBackItsOwnAdmirals()
        => AssertTheAIsOfferAsksForItsAdmiral("OfferNonAggression", () => Enemy.IsNAPactWith(ThirdMajor));

    [TestMethod]
    public void AnAITradeTreatyOfferAsksBackItsOwnAdmirals()
        => AssertTheAIsOfferAsksForItsAdmiral("OfferTrade", () => Enemy.IsTradeTreaty(ThirdMajor), TreatyType.NonAggression);

    [TestMethod]
    public void AnAIOpenBordersOfferAsksBackItsOwnAdmirals()
        => AssertTheAIsOfferAsksForItsAdmiral("OfferOpenBorders", () => Enemy.IsOpenBordersTreaty(ThirdMajor),
                                              TreatyType.NonAggression, TreatyType.Trade);

    [TestMethod]
    public void AnAIPactOfferCarriesThePrisonersItHoldsAsASweetener()
        => AssertTheAIsOfferCarriesItsPrisoner("OfferNonAggression", () => Enemy.IsNAPactWith(ThirdMajor));

    [TestMethod]
    public void AnAITradeTreatyOfferCarriesThePrisonersItHolds()
        => AssertTheAIsOfferCarriesItsPrisoner("OfferTrade", () => Enemy.IsTradeTreaty(ThirdMajor), TreatyType.NonAggression);

    [TestMethod]
    public void AnAIOpenBordersOfferCarriesThePrisonersItHolds()
        => AssertTheAIsOfferCarriesItsPrisoner("OfferOpenBorders", () => Enemy.IsOpenBordersTreaty(ThirdMajor),
                                              TreatyType.NonAggression, TreatyType.Trade);

    [TestMethod]
    public void AIsTradePrisonersWithEachOther()
    {
        Officer held = Prisoner(ThirdMajor, Enemy);
        Enemy.GetRelations(ThirdMajor).AtWar = ThirdMajor.GetRelations(Enemy).AtWar = false;
        Artifact artifact = ResourceManager.ArtifactsDict.Values.First(x => x.DiplomacyMod == 0f);
        ThirdMajor.AddArtifact(artifact);
        string answer = Enemy.AI.AnalyzeOffer(new Offer { ArtifactsOffered = { artifact.Name } }, Returning(held), ThirdMajor, Offer.Attitude.Respectful);
        StringAssert.StartsWith(answer, "OfferResponse_Accept", "an artifact for a prisoner is a good deal");
        AssertReturned(held, "the AI's admiral, from the other AI");
        Assert.IsTrue(Enemy.data.OwnedArtifacts.Contains(artifact), "for the artifact");
    }

    [TestMethod]
    public void PeaceSendsEveryPrisonerBetweenTheTwoHomeWithNoTrust()
    {
        Officer ours = Prisoner(Player, Enemy), theirs = Prisoner(Enemy, Player), third = Prisoner(ThirdMajor, Enemy);
        float trust = Enemy.GetRelations(Player).Trust;
        Player.SignTreatyWith(Enemy, TreatyType.Peace);
        AssertReturned(ours, "ours");
        AssertReturned(theirs, "theirs");
        AssertHeld(third, Enemy, "a third empire's, not part of that peace");
        AssertEqual(trust, Enemy.GetRelations(Player).Trust, "an automatic return earns no trust");
    }

    [TestMethod]
    public void ASurrenderSendsThePrisonersBetweenTheTwoHome()
    {
        Enemy.TestSetPersonality("Aggressive"); // an aggressive AI surrenders to an aggressive enemy, as SurrenderTests
        ThirdMajor.TestSetPersonality("Aggressive");
        AddDummyPlanetToEmpire(new Vector2(200_000f), Enemy);
        Officer theirs = Prisoner(ThirdMajor, Enemy), held = Prisoner(Enemy, ThirdMajor);
        Assert.IsTrue(Enemy.TryMergeOrSurrender(ThirdMajor), "setup: the beaten AI surrenders");
        AssertReturned(theirs, "the winner's admiral the loser held");
        AssertReturned(held, "the loser's admiral the winner held, now the winner's own");
    }

    [TestMethod]
    public void AFederationSendsThePrisonersBetweenTheTwoHome()
    {
        Officer ours = Prisoner(Player, Enemy), theirs = Prisoner(Enemy, Player);
        Player.AbsorbEmpire(Enemy); // the AI joins the player, as a federation accepted on the diplomacy screen
        AssertReturned(ours, "ours they held");
        AssertReturned(theirs, "theirs we held, ours now");
        Assert.IsTrue(Player.Officers.All.ContainsRef(theirs), "in our pool");
    }

    [TestMethod]
    public void APrisonerReturnedInATradeEarnsLessTrustThanOtherGifts()
    {
        float value = G.PrisonerTradeValue;
        UState.P.Difficulty = GameDifficulty.Normal; // a gift's trust capped at 25
        Relationship aiToPlayer = Enemy.GetRelations(Player);
        aiToPlayer.AtWar = Player.GetRelations(Enemy).AtWar = false;
        Player.data.Traits.DiplomacyMod = 0;
        try
        {
            G.PrisonerTradeValue = 100f; // worth more than any gift's trust, so only the cap limits it
            Officer theirs = Prisoner(Enemy, Player);
            aiToPlayer.Trust = 0;
            string answer = Enemy.AI.AnalyzeOffer(Returning(theirs), new Offer(), Player, Offer.Attitude.Respectful);
            AssertEqual("OfferResponse_Accept_Gift", answer, "a prisoner given back for nothing is a gift");
            AssertEqual(0.001f, G.PrisonerGiftTrustCap, aiToPlayer.Trust, "earning PrisonerGiftTrustCap trust");
            AssertReturned(theirs, "returned");

            Artifact artifact = ResourceManager.ArtifactsDict.Values.First(x => x.DiplomacyMod == 0f);
            Player.AddArtifact(artifact);
            aiToPlayer.Trust = 0;
            Enemy.AI.AnalyzeOffer(new Offer { ArtifactsOffered = { artifact.Name } }, new Offer(), Player, Offer.Attitude.Respectful);
            AssertGreaterThan(aiToPlayer.Trust, G.PrisonerGiftTrustCap, "other gifts earn more");
        }
        finally
        {
            G.PrisonerTradeValue = value;
        }
    }

    [TestMethod]
    public void APrisonerReturnedWithATreatyEarnsNoMoreThanItsCappedTrust()
    {
        float value = G.PrisonerTradeValue;
        UState.P.Difficulty = GameDifficulty.Normal;
        Relationship aiToPlayer = Enemy.GetRelations(Player);
        aiToPlayer.AtWar = Player.GetRelations(Enemy).AtWar = false;
        aiToPlayer.TurnsKnown = 1000;
        aiToPlayer.TrustUsed = 0;
        Player.data.Traits.DiplomacyMod = 0;
        Player.GetRelations(Enemy).turnsSinceLastContact = 0; // no goodwill on top of the gift's
        try
        {
            G.PrisonerTradeValue = 100f; // a gift far past any gift's trust cap
            Officer theirs = Prisoner(Enemy, Player);
            aiToPlayer.Trust = 100;
            var fromPlayer = new Offer { NAPact = true };
            fromPlayer.PrisonersOffered.Add(theirs);
            string answer = Enemy.AI.AnalyzeOffer(fromPlayer, new Offer { NAPact = true }, Player, Offer.Attitude.Respectful);
            StringAssert.StartsWith(answer, "OfferResponse_Accept", "setup: the pact with the prisoner returned is accepted");
            AssertReturned(theirs, "returned");
            Assert.IsTrue(aiToPlayer.Trust <= 100 + G.PrisonerGiftTrustCap + 0.001f,
                          $"the prisoner's part of the gift earns at most PrisonerGiftTrustCap trust, not {aiToPlayer.Trust - 100}");
        }
        finally
        {
            G.PrisonerTradeValue = value;
        }
    }

    [TestMethod]
    public void TheHandOverRunsOnTheSimThreadAndTellsBothSides()
    {
        Officer ours = Prisoner(Player, Enemy), theirs = Prisoner(Enemy, Player);
        FieldInfo simThread = typeof(UniverseScreen).GetField("SimThread", BindingFlags.Instance | BindingFlags.NonPublic)!;
        simThread.SetValue(Universe, new System.Threading.Thread(() => { })); // as on the UI thread
        try
        {
            Deal(Returning(theirs), Returning(ours));
            AssertHeld(ours, Enemy, "before the sim thread runs");
            Universe.InvokePendingSimThreadActions();
        }
        finally
        {
            simThread.SetValue(Universe, null);
        }
        AssertReturned(ours, "on the sim thread");
        AssertReturned(theirs, "on the sim thread");
        string back = string.Format(Localizer.Token(GameText.PrisonerReturnedNotify), ours.Name, Enemy.data.Traits.Plural);
        string gone = string.Format(Localizer.Token(GameText.PrisonerHandedBackNotify), theirs.Name, Enemy.data.Traits.Plural);
        Assert.IsTrue(Notifications.Any(n => n.Message == back), "the player told its admiral is back");
        Assert.IsTrue(Notifications.Any(n => n.Message == gone), "and that it returned theirs");
        Assert.IsTrue(ours.RecordCopy().Any(r => r.Words() == string.Format(Localizer.Token(GameText.RecReturnedHome), Enemy.data.Traits.Plural,
                                                                            Localizer.Token(GameText.ReasonTrade))), "a line in its service record");
    }

    [TestMethod]
    public void AReturnedAdmiralKeepsItsRankExperiencePerksAndTraits()
    {
        Officer ours = Prisoner(Player, Enemy, rank: 3);
        ours.Experience = 321f;
        ours.Perks.Add("FocusedFire");
        ours.Traits.Add(new Trait { PerkId = "FocusedFire", From = "Picard" });
        Deal(new Offer(), Returning(ours));
        AssertReturned(ours, "returned");
        Assert.IsTrue(ours.Rank == 3 && ours.Experience == 321f && ours.Perks.Contains("FocusedFire") && ours.Traits.Count == 1,
                      "with its rank, experience, perks and traits");
        EmpireOfficers.UpdateStep(Player, 1f);
        Assert.IsTrue(Player.Officers.All.ContainsRef(ours), "in its empire's pool");
    }

    [TestMethod]
    public void PrisonersHeldInASavedGameCanBeTradedAfterTheLoad()
    {
        Officer ours = Prisoner(Player, Enemy, rank: 2);
        Officer theirs = Prisoner(Enemy, Player);
        SavedGame save = Universe.Save("UnitTest.PrisonerTrade", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);
        Empire player = loaded.UState.Player;
        Empire enemy = loaded.UState.GetEmpireByName(Enemy.Name);
        Officer oursAfter = EmpireOfficers.PrisonersHeld(enemy, player).Single();
        Officer theirsAfter = EmpireOfficers.PrisonersHeld(player, enemy).Single();
        AssertEqual(ours.Name, oursAfter.Name, "still their prisoner after the load");
        AssertEqual(2, oursAfter.Rank);
        AssertEqual(theirs.Name, theirsAfter.Name, "and theirs ours");

        var playerGives = new Offer();
        playerGives.PrisonersOffered.Add(theirsAfter);
        var aiGives = new Offer();
        aiGives.PrisonersOffered.Add(oursAfter);
        player.AI.AcceptOffer(playerGives, aiGives, player, enemy, Offer.Attitude.Respectful, 1f);
        loaded.InvokePendingSimThreadActions();
        Assert.IsNull(oursAfter.HeldBy, "the swap made after the load returns ours");
        Assert.IsNull(theirsAfter.HeldBy, "and theirs");
        AssertEqual(0, EmpireOfficers.PrisonersHeld(enemy, player).Count + EmpireOfficers.PrisonersHeld(player, enemy).Count, "none held now");
    }
}

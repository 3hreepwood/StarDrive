using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Serialization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Officers;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Officers;

/// <summary>
/// Officers as event rewards: an exploration event outcome's &lt;GrantOfficer&gt; brings an admiral into the pool of the
/// empire that triggered it (past the admiral limit too), or a cadet into its cadet pool, with an optional name, rank,
/// temperament, traits and another race; only under the Admirals rule, the rest of the outcome happening either way;
/// the AI the same as the player.
/// </summary>
[TestClass]
public class OfficerGrantTests : StarDriveTest
{
    public OfficerGrantTests()
    {
        CreateUniverseAndPlayerEmpire();
        UState.Objects.EnableParallelUpdate = false;
        AddHomeWorldToEmpire(new Vector2(400_000f), Player);
        AddHomeWorldToEmpire(new Vector2(-400_000f), Enemy);
        UState.P.EnableOfficers = true;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Player.Officers = new EmpireOfficers();
        Enemy.Officers = new EmpireOfficers();
    }

    static Outcome Rescue(OfficerGrant grant) => new()
    {
        TitleText = "Escape Pod", GrantOfficer = grant,
        TroopsToSpawn = new(), FriendlyShipsToSpawn = new(), PirateShipsToSpawn = new(), RemnantShipsToSpawn = new(),
    };

    Notification[] Notifications => ((Array<Notification>)typeof(NotificationManager)
        .GetField("NotificationList", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Universe.NotificationManager)).ToArray();

    static string PerkId => ResourceManager.AdmiralPerks[0].Id;

    [TestMethod]
    public void AnEventGrantsAnAdmiralToThePool()
    {
        int before = Player.Officers.All.Count;
        Outcome outcome = Rescue(new OfficerGrant());
        outcome.CheckOutComes(null, null, Player, null);
        AssertEqual(before + 1, Player.Officers.All.Count, "an admiral joined");
        Officer joined = Player.Officers.All[^1];
        AssertEqual(joined.Name, outcome.GetGrantedOfficer(), "the event names it");
        Assert.IsTrue(joined.Name.NotEmpty(), "a name from the race's list, as usual");
        Assert.IsNull(EmpireOfficers.FleetOf(Player, joined), "in the pool");
        AssertEqual(1, joined.Rank);
        Assert.IsTrue(joined.RecordCopy().Any(r => r.EndsWith("Joined from Escape Pod")), "its record says where it came from");
        string told = string.Format(Localizer.Token(GameText.AdmiralJoinedNotify), joined.Name);
        Assert.IsTrue(Notifications.Any(n => n.Message == told), "Adm. <name> has joined your service");
    }

    [TestMethod]
    public void AnEventGrantsACadetToTheCadetPool()
    {
        int admirals = Player.Officers.All.Count, cadets = Player.Officers.Cadets.Count;
        Rescue(new OfficerGrant { Type = "Cadet" }).CheckOutComes(null, null, Player, null);
        AssertEqual(admirals, Player.Officers.All.Count, "no admiral");
        AssertEqual(cadets + 1, Player.Officers.Cadets.Count, "a cadet joined");
        Cadet joined = Player.Officers.Cadets[^1];
        Assert.IsTrue(joined.InPool, "in the cadet pool");
        Assert.IsTrue(joined.RecordCopy().Any(r => r.EndsWith("Joined from Escape Pod")));
        Assert.IsTrue(Notifications.Any(n => n.Message == string.Format(Localizer.Token(GameText.CadetJoinedNotify), joined.Name)));
    }

    [TestMethod]
    public void TheNameRankTemperamentAndTraitsAreApplied()
    {
        Rescue(new OfficerGrant { Name = "Garth", Rank = 3, Temperament = "Methodical", Traits = { PerkId, "NoSuchPerk" } })
            .CheckOutComes(null, null, Player, null);
        Officer a = Player.Officers.All[^1];
        AssertEqual("Garth", a.Name);
        AssertEqual(3, a.Rank);
        AssertEqual(EmpireOfficers.RankXp(3), a.Experience, "with the experience of its rank");
        AssertEqual(Temperament.Methodical, a.Temperament);
        CollectionAssert.AreEqual(new[] { PerkId }, a.TraitsCopy().Select(t => t.PerkId).ToArray(), "the known perk as a trait, an unknown id left out");

        Rescue(new OfficerGrant { Type = "Cadet", Name = "Wesley", Rank = 2, Temperament = "cautious", Traits = { PerkId } })
            .CheckOutComes(null, null, Player, null);
        Cadet c = Player.Officers.Cadets[^1];
        AssertEqual("Wesley", c.Name);
        AssertEqual(2, c.Level, "a cadet's rank is its cadet rank");
        AssertEqual(EmpireOfficers.CadetLevelXp(2), c.Experience);
        AssertEqual(Temperament.Cautious, c.Temperament, "the temperament in any letter case");
        AssertEqual(1, c.Traits.Count);
    }

    [TestMethod]
    public void AnOfficerOfAnotherRaceHasThatRacesNamesAndPortraits()
    {
        FileInfo names = ResourceManager.ContentInfo("NameGenerators/officernames_GrantTestRace.txt");
        Directory.CreateDirectory(names.DirectoryName!);
        File.WriteAllText(names.FullName, "Kirk");
        try
        {
            Rescue(new OfficerGrant { Race = "GrantTestRace" }).CheckOutComes(null, null, Player, null);
            Officer a = Player.Officers.All[^1];
            AssertEqual("Kirk", a.Name, "a name from that race's list");
            AssertEqual("GrantTestRace", a.Race, "its race is kept (saved)");
        }
        finally
        {
            File.Delete(names.FullName);
        }

        string theirs = Enemy.data.Traits.ShipType;
        Assert.AreNotEqual(Player.data.Traits.ShipType, theirs, "setup: two races");
        Rescue(new OfficerGrant { Name = "Kor", Race = theirs }).CheckOutComes(null, null, Player, null);
        Officer kor = Player.Officers.All[^1];
        Assert.AreSame(OfficerPortraits.RacePortrait(Enemy), OfficerPortraits.Of(Player, kor.Name, kor.Race),
                       "no picture of its own: its own race's leader, not ours");
    }

    [TestMethod]
    public void ACadetOfAnotherRaceKeepsItsRaceWhenPromoted()
    {
        string theirs = Enemy.data.Traits.ShipType;
        Rescue(new OfficerGrant { Type = "Cadet", Name = "Saavik", Race = theirs }).CheckOutComes(null, null, Player, null);
        Cadet cadet = Player.Officers.Cadets[^1];
        AssertEqual(theirs, cadet.Race);
        EmpireOfficers.AddCadetXp(Player, cadet, EmpireOfficers.PromotionXp);
        typeof(EmpireOfficers).GetMethod("PromoteCadets", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Player.Officers, new object[] { Player });
        Officer admiral = Player.Officers.All.FirstOrDefault(o => o.Name == "Saavik");
        Assert.IsNotNull(admiral, "setup: promoted");
        AssertEqual(theirs, admiral.Race, "still of its race as an admiral: its portraits stay");
    }

    [TestMethod]
    public void WithTheRuleOffNoOfficerJoinsButTheRestOfTheOutcomeHappens()
    {
        UState.P.EnableOfficers = false;
        float money = Player.Money;
        int before = Player.Officers.All.Count;
        Outcome outcome = Rescue(new OfficerGrant { Name = "Garth" });
        outcome.MoneyGranted = 100;
        outcome.CheckOutComes(null, null, Player, null);
        AssertEqual(before, Player.Officers.All.Count, "no officer without the Admirals rule");
        Assert.IsNull(outcome.GetGrantedOfficer());
        AssertEqual(money + 100, Player.Money, "the rest of the outcome still happens");
    }

    [TestMethod]
    public void TheAIGetsItTheSameWay()
    {
        int before = Enemy.Officers.All.Count;
        Rescue(new OfficerGrant { Name = "Garth" }).CheckOutComes(null, null, Enemy, null);
        AssertEqual(before + 1, Enemy.Officers.All.Count, "the AI's pool");
        AssertEqual("Garth", Enemy.Officers.All[^1].Name);
        Assert.IsFalse(Notifications.Any(n => n.Message.Contains("Garth")), "no notification for the AI's");
    }

    [TestMethod]
    public void AnAdmiralJoinsEvenAtTheAdmiralLimit()
    {
        while (Player.Officers.All.Count < EmpireOfficers.AdmiralLimit(Player))
            Player.Officers.Recruit(Player);
        int limit = Player.Officers.All.Count;
        Rescue(new OfficerGrant()).CheckOutComes(null, null, Player, null);
        AssertEqual(limit + 1, Player.Officers.All.Count, "it waits in the pool past the limit");
    }

    [TestMethod]
    public void RaisedOnTheUIThreadTheOfficerJoinsOnTheSimThread()
    {
        FieldInfo simThread = typeof(UniverseScreen).GetField("SimThread", BindingFlags.Instance | BindingFlags.NonPublic)!;
        int before = Player.Officers.All.Count;
        simThread.SetValue(Universe, new System.Threading.Thread(() => { }));
        try
        {
            Outcome outcome = Rescue(new OfficerGrant { Name = "Garth" });
            outcome.CheckOutComes(null, null, Player, null);
            AssertEqual("Garth", outcome.GetGrantedOfficer(), "named at once, for the event window");
            AssertEqual(before, Player.Officers.All.Count, "not in the lists before the sim thread runs");
            Universe.InvokePendingSimThreadActions();
        }
        finally
        {
            simThread.SetValue(Universe, null);
        }
        AssertEqual(before + 1, Player.Officers.All.Count, "joined on the sim thread");
    }

    [TestMethod]
    public void TheOutcomeBlockReadsFromEventXml()
    {
        const string xml = """
            <ExplorationEvent>
              <Name>Escape Pod</Name>
              <PotentialOutcomes>
                <Outcome>
                  <Chance>100</Chance>
                  <TitleText>Escape Pod</TitleText>
                  <DescriptionText>We rescued {Officer}.</DescriptionText>
                  <GrantOfficer>
                    <Type>Admiral</Type>
                    <Name>Garth</Name>
                    <Rank>3</Rank>
                    <Temperament>Bold</Temperament>
                    <Traits>
                      <string>FocusedFire</string>
                    </Traits>
                    <Race>fed</Race>
                  </GrantOfficer>
                </Outcome>
              </PotentialOutcomes>
            </ExplorationEvent>
            """;
        var e = (ExplorationEvent)new XmlSerializer(typeof(ExplorationEvent)).Deserialize(new StringReader(xml))!;
        OfficerGrant g = e.PotentialOutcomes[0].GrantOfficer;
        Assert.IsNotNull(g, "the block is read, as the game reads event files");
        Assert.IsTrue(g.Type == "Admiral" && g.Name == "Garth" && g.Rank == 3 && g.Temperament == "Bold" && g.Race == "fed");
        CollectionAssert.AreEqual(new[] { "FocusedFire" }, g.Traits.ToArray());
    }
}

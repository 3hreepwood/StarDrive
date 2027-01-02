using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Officers;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Officers;

/// <summary>
/// Officer names from the race's list (officernames_ShipType.txt): a real name, one with a portrait first, never one a
/// living officer of the empire has; once the list is used up, an invented one as before. Spies keep theirs.
/// </summary>
[TestClass]
public class OfficerNameTests : StarDriveTest
{
    static readonly string[] List = { "Picard", "Riker", "Janeway" };

    public OfficerNameTests()
    {
        CreateUniverseAndPlayerEmpire();
        AddHomeWorldToEmpire(new Vector2(400_000f), Player);
        UState.P.EnableOfficers = true;
        Player.Officers = new EmpireOfficers();
    }

    [TestMethod]
    public void TheListIsReadWithCommasOrOneNameALine()
    {
        CollectionAssert.AreEqual(List, EmpireOfficers.ParseNames("Picard,Riker, Janeway"), "comma separated, as spy names");
        CollectionAssert.AreEqual(List, EmpireOfficers.ParseNames("Picard\r\nRiker\r\n\r\nJaneway\r\n"), "one a line");
        CollectionAssert.AreEqual(new[] { "Picard" }, EmpireOfficers.ParseNames("Picard,Picard"), "each name once");
    }

    [TestMethod]
    public void ARealNameIsPickedAndOneWithAPortraitFirst()
    {
        for (int i = 0; i < 20; ++i)
        {
            string name = EmpireOfficers.PickListName(List, _ => false, _ => false, Player.Random);
            CollectionAssert.Contains(List, name, "a real name from the list");
            AssertEqual("Janeway", EmpireOfficers.PickListName(List, n => n == "Janeway", _ => false, Player.Random), "the one with a portrait");
        }
        string other = EmpireOfficers.PickListName(List, n => n == "Janeway", n => n == "Janeway", Player.Random);
        Assert.IsTrue(other is "Picard" or "Riker", "the portrait's name in use: another unused one");
    }

    [TestMethod]
    public void NoNameTwiceWhileUnusedOnesRemainThenAnInventedOne()
    {
        EmpireOfficers officers = Player.Officers;
        var names = new string[3];
        for (int i = 0; i < 3; ++i)
        {
            names[i] = officers.NewNameFrom(Player, List, _ => false);
            officers.Recruit(Player).Name = names[i]; // a living officer with that name
        }
        CollectionAssert.AreEquivalent(List, names, "each of the list's names once");
        string fourth = officers.NewNameFrom(Player, List, _ => false);
        Assert.IsFalse(string.IsNullOrEmpty(fourth), "a name still");
        CollectionAssert.DoesNotContain(List, fourth, "the list used up: an invented one");

        officers.All.RemoveAt(0); // an officer gone: its name is free again
        CollectionAssert.Contains(List, officers.NewNameFrom(Player, List, _ => false), "a freed name is used again");
    }

    [TestMethod]
    public void ACadetsNameCountsAsUsedToo()
    {
        EmpireOfficers officers = Player.Officers;
        officers.NewCadet(Player).Name = "Picard";
        officers.Recruit(Player).Name = "Riker";
        for (int i = 0; i < 20; ++i) // picked at random: each time the one no officer or cadet has
            AssertEqual("Janeway", officers.NewNameFrom(Player, List, _ => false), "a cadet's name is in use too");
    }

    [TestMethod]
    public void ARacesNamesAndPortraitsAreReadOnceUntilTheContentReloads()
    {
        using var mod = new TempModFolder();
        string names = mod.PathOf("NameGenerators/officernames_NameTestRace.txt");
        string picture = mod.PathOf("Textures/Officers/Portraits/NameTestRace/Kirk.png");
        System.IO.File.WriteAllText(names, "Kirk,Spock");
        System.IO.File.Copy(ResourceManager.ContentInfo("3DParticles/bubble.png").FullName, picture);
        CollectionAssert.AreEqual(new[] { "Kirk", "Spock" }, EmpireOfficers.ListNames("NameTestRace"));
        Assert.IsTrue(EmpireOfficers.HasPortrait("NameTestRace", "Kirk"));
        Assert.IsFalse(EmpireOfficers.HasPortrait("NameTestRace", "Spock"));

        System.IO.File.WriteAllText(names, "McCoy");
        System.IO.File.Delete(picture);
        CollectionAssert.AreEqual(new[] { "Kirk", "Spock" }, EmpireOfficers.ListNames("NameTestRace"), "kept: the file is not read again");
        Assert.IsTrue(EmpireOfficers.HasPortrait("NameTestRace", "Kirk"), "nor the folder looked at again");

        EmpireOfficers.ForgetNames(); // the content reloads
        CollectionAssert.AreEqual(new[] { "McCoy" }, EmpireOfficers.ListNames("NameTestRace"), "read again after a reload");
        Assert.IsFalse(EmpireOfficers.HasPortrait("NameTestRace", "Kirk"));
    }
}

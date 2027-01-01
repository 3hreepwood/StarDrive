using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using Ship_Game;
using Ship_Game.Fleets;
using Ship_Game.GameScreens.FleetDesign;
using Ship_Game.Officers;
using UnitTests.UI;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Officers;

/// <summary>
/// Officers' faces: Textures/Officers/Portraits/ShipType/Name.jpg or .png is the game's own texture, from the mod's or the game's
/// folder, read once and kept in the game's texture cache; a name without a picture gives none (the placeholder shows).
/// The fleet screen's officer rows carry their faces, and with Officers on its Fleet Hotkeys buttons show the admirals'.
/// </summary>
[TestClass]
public class OfficerPortraitTests : UIScaleTestBase
{
    const string Race = "PortraitTestRace";

    // a picture for the name, made for the test from one of the game's own images, removed afterwards
    static void WithPicture(string shipType, string name, System.Action test, bool jpg = false)
    {
        FileInfo picture = ResourceManager.ContentInfo($"Textures/Officers/Portraits/{shipType}/{name}.{(jpg ? "jpg" : "png")}");
        Directory.CreateDirectory(picture.DirectoryName!);
        string source = jpg ? "Textures/Encounters/remn3.jpg" : "3DParticles/bubble.png";
        File.Copy(ResourceManager.ContentInfo(source).FullName, picture.FullName, overwrite: true);
        try { test(); }
        finally
        {
            File.Delete(picture.FullName);
            if (shipType.StartsWith(Race)) // the test's own races: the folder and whatever a failed run left in it
                Directory.Delete(picture.DirectoryName!, recursive: true);
            else if (Directory.GetFileSystemEntries(picture.DirectoryName!).Length == 0)
                Directory.Delete(picture.DirectoryName!);
        }
    }

    [TestMethod]
    public void APictureIsTheGamesOwnTextureReadOnceAndKeptANameWithoutOneGivesNone()
        => WithPicture(Race, "Picard", () =>
        {
            string path = $"Officers/Portraits/{Race}/Picard";
            SubTexture face = OfficerPortraits.OwnPicture(Race, "Picard");
            Assert.IsNotNull(face, "the .png of that race and name");
            Assert.AreSame(face, ResourceManager.TextureOrNull(path), "the game's Textures lookup's, as any texture");
            Assert.IsTrue(EmpireOfficers.HasPortrait(Race, "Picard"), "the names' check agrees");
            File.Delete(ResourceManager.ContentInfo("Textures/" + path + ".png").FullName);
            Assert.AreSame(face, ResourceManager.TextureOrNull(path), "read once and kept, not read again");
            Assert.IsNull(OfficerPortraits.OwnPicture(Race, "Riker"), "no picture for that name");
            Assert.IsNull(OfficerPortraits.OwnPicture("OtherRace", "Picard"), "nor for that name of another race");
            Assert.IsNull(OfficerPortraits.OwnPicture(null, "Picard"), "no race");
        });

    [TestMethod]
    public void AJpgPictureIsFoundAsAPngIs()
        => WithPicture(Race + "Jpg", "Janeway", () =>
        {
            Assert.IsTrue(EmpireOfficers.HasPortrait(Race + "Jpg", "Janeway"), "the names' check finds the .jpg");
            Assert.IsNotNull(OfficerPortraits.OwnPicture(Race + "Jpg", "Janeway"), "and its face loads");
        }, jpg: true);

    [TestMethod]
    public void WithoutItsOwnPictureAnOfficerShowsItsRacesLeaderPortraitElseNone()
    {
        CreateUniverseAndPlayerEmpire();
        SubTexture race = OfficerPortraits.RacePortrait(Player);
        Assert.IsNotNull(race, "setup: the race has a leader portrait");
        Assert.AreSame(Player.data.PortraitTex, race, "the diplomacy screen's portrait");
        Assert.AreSame(race, OfficerPortraits.Of(Player, "Nobody"), "a name without a picture");
        string was = Player.data.PortraitName;
        Player.data.PortraitName = "NoSuchRace";
        try { Assert.IsNull(OfficerPortraits.Of(Player, "Nobody"), "no leader portrait either: the empty box"); }
        finally { Player.data.PortraitName = was; }
    }

    [TestMethod]
    public void WithOfficersOnTheFleetHotkeyButtonsShowTheirAdmiralsFaceElseTheFleetIcon()
    {
        OnScreen(1920, 1080, 1, () =>
        {
            UniverseScreen u = OpenUniverse();
            u.UState.P.EnableOfficers = true;
            Empire player = u.UState.Player;
            player.Officers = new EmpireOfficers();
            LoadStarterShips("Terran-Prototype");
            Fleet first = player.CreateFleet(1, null), second = player.CreateFleet(2, null);
            first.AddShip(SpawnShip("Terran-Prototype", player, new Vector2(20_000f, 0f)));
            second.AddShip(SpawnShip("Terran-Prototype", player, new Vector2(20_000f, 3000f)));
            Officer admiral = player.Officers.Recruit(player);
            EmpireOfficers.UpdateTurn(player);
            Fleet led = first.Admiral != null ? first : second, unled = led == first ? second : first;
            Assert.AreSame(admiral, led.Admiral, "setup: one fleet led");
            Assert.IsNull(unled.Admiral, "setup: one not");

            FleetDesignScreen screen = Open(new FleetDesignScreen(u, u.EmpireUI));
            FleetButtonsList list = screen.GetElements().OfType<FleetButtonsList>().Single();
            FleetButton ledButton = list.FleetButtons.Single(b => b.FleetKey == led.Key);
            FleetButton unledButton = list.FleetButtons.Single(b => b.FleetKey == unled.Key);
            Assert.IsNull(ledButton.AdmiralFace(led), "Officers off: the fleet's icon, as before");
            screen.SetOfficersMode(true);
            SubTexture face = ledButton.AdmiralFace(led);
            Assert.IsNotNull(face, "Officers on: the admiral's face");
            Assert.AreSame(OfficerPortraits.Of(player, admiral.Name), face);
            Assert.IsNull(unledButton.AdmiralFace(unled), "no admiral: its icon");
            EmpireOfficers.Release(led, evenLocked: true);
            Assert.IsNull(ledButton.AdmiralFace(led), "its admiral gone: the icon again");
            led.Admiral = admiral; // back, for the checks below
            screen.SetOfficersMode(false);
            Assert.IsNull(ledButton.AdmiralFace(led), "Officers off again: the icon");

            FleetButtonsList universeButtons = u.GetElements().OfType<FleetButtonsList>().Single();
            Assert.IsNull(universeButtons.FleetButtons.Single(b => b.FleetKey == led.Key).AdmiralFace(led),
                          "the main screen's fleet buttons are not changed");
        });
    }

    [TestMethod]
    public void TheFleetScreensOfficerRowsCarryTheirFaces()
    {
        OnScreen(1920, 1080, 1, () =>
        {
            UniverseScreen u = OpenUniverse();
            u.UState.P.EnableOfficers = true;
            Empire player = u.UState.Player;
            player.Officers = new EmpireOfficers();
            WithPicture(player.data.Traits.ShipType, "Picard", () =>
            {
                Officer picard = player.Officers.Recruit(player);
                picard.Name = "Picard";
                Officer other = player.Officers.Recruit(player);
                other.Name = "Nobody";
                FleetDesignScreen screen = Open(new FleetDesignScreen(u, u.EmpireUI));
                screen.SetOfficersMode(true);
                screen.FillOfficerList();
                FleetOfficerListItem[] rows = screen.OfficerList.List.AllEntries.ToArray();
                Assert.IsNotNull(rows.Single(r => r.Admiral == picard).Face, "Picard's row shows the face");
                Assert.AreSame(OfficerPortraits.RacePortrait(player), rows.Single(r => r.Admiral == other).Face,
                               "no picture of its own: the race's leader portrait");

                Cadet cadet = player.Officers.NewCadet(player);
                cadet.Name = "Picard";
                screen.OfficerList.SelectedIndex = 1; // the Cadets tab
                screen.FillOfficerList();
                Assert.IsNotNull(screen.OfficerList.List.AllEntries.Single(r => r.Cadet == cadet).Face, "a cadet's row too");
            });
        });
    }
}

using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xna.Framework.Graphics;
using Ship_Game;
using Ship_Game.Fleets;
using Ship_Game.GameScreens.FleetDesign;
using Ship_Game.Officers;
using UnitTests.UI;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Officers;

/// <summary>
/// Officers' faces: Officers/Portraits/ShipType/Name.jpg or .png is found by the race and the name, read once and kept;
/// a name without a picture gives none (the placeholder shows). The fleet screen's officer rows carry their faces.
/// </summary>
[TestClass]
public class OfficerPortraitTests : UIScaleTestBase
{
    const string Race = "PortraitTestRace";

    // a picture for the name, made for the test from one of the game's own images, removed afterwards
    static void WithPicture(string shipType, string name, System.Action test)
    {
        FileInfo picture = ResourceManager.ContentInfo($"Officers/Portraits/{shipType}/{name}.png");
        Directory.CreateDirectory(picture.DirectoryName!);
        File.Copy(ResourceManager.ContentInfo("3DParticles/bubble.png").FullName, picture.FullName, overwrite: true);
        OfficerPortraits.Clear();
        try { test(); }
        finally
        {
            File.Delete(picture.FullName);
            if (shipType == Race) // the test's own race: its folder and whatever a failed run left in it
                Directory.Delete(picture.DirectoryName!, recursive: true);
            else if (Directory.GetFileSystemEntries(picture.DirectoryName!).Length == 0)
                Directory.Delete(picture.DirectoryName!);
            OfficerPortraits.Clear();
        }
    }

    [TestMethod]
    public void APictureIsFoundByRaceAndNameAndKeptANameWithoutOneGivesNone()
        => WithPicture(Race, "Picard", () =>
        {
            Texture2D face = OfficerPortraits.Of(Race, "Picard");
            Assert.IsNotNull(face, "the .png of that race and name");
            Assert.IsTrue(EmpireOfficers.HasPortrait(Race, "Picard"), "the names' check agrees");
            File.Delete(ResourceManager.ContentInfo($"Officers/Portraits/{Race}/Picard.png").FullName);
            Assert.AreSame(face, OfficerPortraits.Of(Race, "Picard"), "read once and kept, not looked for again");
            Assert.IsNull(OfficerPortraits.Of(Race, "Riker"), "no picture for that name");
            File.Copy(ResourceManager.ContentInfo("3DParticles/bubble.png").FullName,
                      ResourceManager.ContentInfo($"Officers/Portraits/{Race}/Riker.png").FullName);
            Assert.IsNull(OfficerPortraits.Of(Race, "Riker"), "remembered as having none, not looked for each frame");
            File.Delete(ResourceManager.ContentInfo($"Officers/Portraits/{Race}/Riker.png").FullName);
            Assert.IsNull(OfficerPortraits.Of("OtherRace", "Picard"), "nor for that name of another race");
            Assert.IsNull(OfficerPortraits.Of((string)null, "Picard"), "no race");
        });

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
                Assert.IsNull(rows.Single(r => r.Admiral == other).Face, "no picture: the empty box with the stars");

                Cadet cadet = player.Officers.NewCadet(player);
                cadet.Name = "Picard";
                screen.OfficerList.SelectedIndex = 1; // the Cadets tab
                screen.FillOfficerList();
                Assert.IsNotNull(screen.OfficerList.List.AllEntries.Single(r => r.Cadet == cadet).Face, "a cadet's row too");
            });
        });
    }
}

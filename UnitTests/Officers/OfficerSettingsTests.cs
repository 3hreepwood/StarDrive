using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Officers;

namespace UnitTests.Officers;

/// <summary>
/// The officers' settings live in Content/Officers/OfficerSettings.yaml, read as Globals.yaml is; a mod's copy goes over
/// the game's and changes only what it lists; Globals.yaml keeps only the Admirals rule's on/off default.
/// </summary>
[TestClass]
public class OfficerSettingsTests : StarDriveTest
{
    static FieldInfo[] Settings => typeof(OfficerSettings).GetFields(BindingFlags.Instance | BindingFlags.Public);

    static FileInfo TempYaml(string name, string body)
    {
        string path = Path.Combine(Path.GetTempPath(), $"OfficerSettingsTests_{name}.yaml");
        File.WriteAllText(path, "OfficerSettings:\r\n" + body);
        return new FileInfo(path);
    }

    [TestMethod]
    public void TheSettingsAreReadFromTheOfficersFile()
    {
        FileInfo file = ResourceManager.ContentInfo(OfficerSettings.File);
        Assert.IsTrue(file.Exists, "Content/Officers/OfficerSettings.yaml is there");
        string text = File.ReadAllText(file.FullName);
        OfficerSettings loaded = OfficerSettings.Load(file, null);
        foreach (FieldInfo f in Settings)
        {
            Match m = Regex.Match(text, $@"^\s+{f.Name}:\s*([-0-9.]+)", RegexOptions.Multiline);
            Assert.IsTrue(m.Success, $"the file lists {f.Name}, so a modder sees every setting");
            AssertEqual(0.0001f, float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture),
                        System.Convert.ToSingle(f.GetValue(loaded)), $"{f.Name} is read from the file");
        }
        foreach (FieldInfo f in Settings) // and the game uses what was read
            AssertEqual(0.0001f, System.Convert.ToSingle(f.GetValue(loaded)), System.Convert.ToSingle(f.GetValue(ResourceManager.OfficerSettings)), f.Name);

        FileInfo changed = TempYaml("game", "  AdmiralLostTurns: 7\r\n");
        AssertEqual(7, OfficerSettings.Load(changed, null).AdmiralLostTurns, "a value in the file is the value used");
    }

    [TestMethod]
    public void AModsFileOverridesOnlyTheSettingsItLists()
    {
        FileInfo game = TempYaml("base", "  AdmiralLostTurns: 7\r\n  PrisonerTurns: 33\r\n");
        FileInfo mod = TempYaml("mod", "  PrisonerTurns: 99\r\n");
        OfficerSettings s = OfficerSettings.Load(game, mod);
        AssertEqual(99, s.PrisonerTurns, "the mod's value wins");
        AssertEqual(7, s.AdmiralLostTurns, "a setting the mod leaves out keeps the game's value, not the code's");
        AssertEqual(new OfficerSettings().CadetTrainingTurns, s.CadetTrainingTurns, "and one neither lists, the code's");
        AssertEqual(33, OfficerSettings.Load(game, new FileInfo(Path.Combine(Path.GetTempPath(), "no_such_mod_file.yaml"))).PrisonerTurns,
                    "no mod file: the game's");
        Assert.AreNotEqual(7, new OfficerSettings().AdmiralLostTurns, "reading a mod's file leaves later settings objects alone");
    }

    [TestMethod]
    public void GlobalsKeepsOnlyTheAdmiralsRule()
    {
        string[] globals = typeof(GamePlayGlobals).GetFields().Select(f => f.Name).ToArray();
        CollectionAssert.Contains(globals, nameof(GamePlayGlobals.EnableOfficers), "the rule's on/off default stays in Globals");
        string yaml = File.ReadAllText(ResourceManager.ContentInfo("Globals.yaml").FullName);
        StringAssert.Contains(yaml, "EnableOfficers:");
        foreach (FieldInfo f in Settings)
        {
            CollectionAssert.DoesNotContain(globals, f.Name, $"{f.Name} is no longer a Globals setting");
            Assert.IsFalse(Regex.IsMatch(yaml, $@"^\s+{f.Name}:", RegexOptions.Multiline), $"nor in Globals.yaml: {f.Name}");
        }
    }
}

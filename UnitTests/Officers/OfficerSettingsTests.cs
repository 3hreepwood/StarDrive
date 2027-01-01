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

    // each step of experience about 1.5-1.7 times the step before
    static void AssertSteadyCurve(float[] xp, string what)
    {
        for (int i = 2; i < xp.Length; ++i)
        {
            float step = xp[i] - xp[i - 1], before = xp[i - 1] - xp[i - 2];
            float ratio = step / before;
            Assert.IsTrue(ratio >= 1.45f && ratio <= 1.75f, $"{what}: step {i} is {ratio:0.00} times the one before, not about 1.5-1.7");
        }
    }

    [TestMethod]
    public void TheAdmiralAndCadetRanksRiseOnASteadyCurve()
    {
        float[] admiral = Enumerable.Range(1, EmpireOfficers.MaxRank).Select(EmpireOfficers.RankXp).ToArray();
        AssertEqual(8, admiral.Length, "eight admiral ranks");
        AssertSteadyCurve(admiral, "admiral ranks");
        // a fighting admiral earns about 0.9 a turn (AI-only games), 12 turns a minute at normal speed
        float turnsTo(int rank) => EmpireOfficers.RankXp(rank) / 0.9f;
        Assert.IsTrue(turnsTo(2) <= 120, $"rank 2 early: {turnsTo(2)} turns of fighting");
        Assert.IsTrue(turnsTo(5) >= 400 && turnsTo(5) <= 1000, $"rank 5 in mid game: {turnsTo(5)} turns");
        Assert.IsTrue(turnsTo(8) >= 2000, $"rank 8 only late: {turnsTo(8)} turns");

        float[] cadet = Enumerable.Range(1, EmpireOfficers.CadetRankCount).Select(EmpireOfficers.CadetLevelXp)
                                  .Append(EmpireOfficers.PromotionXp).ToArray();
        AssertSteadyCurve(cadet, "cadet ranks and the promotion");
    }

    [TestMethod]
    public void TheAdmiralsRuleAndTheOfficersScreenOpenTheAdmiralsCodexEntry()
    {
        Ship_Game.Codex.CodexHooks.Reload();
        foreach (GameText tip in new[] { GameText.OfficersRuleTip, GameText.OfficerAssignTip, GameText.OfficerLockTip, GameText.OfficerGoTip })
            AssertEqual("warfare_admirals", Ship_Game.Codex.CodexHooks.Find(tip), $"{tip} opens the Admirals entry");
        Assert.IsTrue(Ship_Game.Codex.CodexEntry.HookableUids(Ship_Game.Codex.CodexEntry.LoadAll()).Contains("warfare_admirals"),
                      "a visible entry with a body");

        string english = Localizer.Token("CodexWarfareAdmiralsText");
        StringAssert.Contains(english, "flagship");
        try
        {
            foreach (Language language in new[] { Language.Russian, Language.Spanish, Language.Ukrainian, Language.Portuguese })
            {
                ResourceManager.LoadLanguage(language);
                Assert.AreNotEqual(english, Localizer.Token("CodexWarfareAdmiralsText"), $"written in {language}");
                Assert.AreNotEqual("Admirals", Localizer.Token("CodexWarfareAdmirals"), $"its title in {language}");
            }
        }
        finally
        {
            ResourceManager.LoadLanguage(Language.English);
        }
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

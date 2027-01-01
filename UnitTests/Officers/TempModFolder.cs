using System;
using System.IO;
using Ship_Game;
using Ship_Game.Officers;

namespace UnitTests.Officers;

/// <summary>
/// A mod folder in the temp folder, active while the test uses it, so a test adds portraits or name lists as a mod
/// would, without writing into game/Content. Disposing it switches the mod off again and deletes the folder.
/// </summary>
public sealed class TempModFolder : IDisposable
{
    public readonly string Root;
    readonly ModEntry WasActive;

    public TempModFolder()
    {
        Root = Path.Combine(Path.GetTempPath(), "OfficerTestMod_" + Guid.NewGuid().ToString("N")).Replace('\\', '/') + "/";
        Directory.CreateDirectory(Root);
        WasActive = GlobalStats.ActiveMod;
        var settings = new GamePlayGlobals { Mod = new ModInformation { Name = "OfficerTestMod", Path = Root } };
        GlobalStats.SetActiveModNoSave(new ModEntry(settings));
        ResourceManager.InitContentDir();
        EmpireOfficers.ForgetNames();
    }

    // a file of the mod, its folders made: "Textures/Officers/Portraits/fed/Picard.png"
    public string PathOf(string relativePath)
    {
        string path = Root + relativePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    public void Dispose()
    {
        GlobalStats.SetActiveModNoSave(WasActive);
        ResourceManager.InitContentDir();
        EmpireOfficers.ForgetNames();
        try { Directory.Delete(Root, recursive: true); } catch (IOException) { } // a texture still open: the temp folder keeps it
    }
}

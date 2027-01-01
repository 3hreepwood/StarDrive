using System.IO;
using Ship_Game.Data.Serialization;
using Ship_Game.Data.Yaml;

namespace Ship_Game.Officers
{
    /// <summary>
    /// The admirals' and cadets' settings, used with the Admirals rule: Content/Officers/OfficerSettings.yaml, in the format
    /// of Globals.yaml and read as it is. A mod's Officers/OfficerSettings.yaml goes over it, as a mod's Globals.yaml goes
    /// over the game's: it starts from the game's values and changes only the settings it lists. The rule's on/off
    /// default stays in Globals.yaml (EnableOfficers). Each setting is explained in the file.
    /// </summary>
    [StarDataType]
    public sealed class OfficerSettings
    {
        public const string File = "Officers/OfficerSettings.yaml";

        // experience
        [StarData] public float AdmiralKillXpShare = 0.5f;
        [StarData] public float AdmiralBattleXp = 10f;
        [StarData] public float AdmiralDefenceXp = 15f;
        [StarData] public float AdmiralXpBonusPerRank = 0.1f;
        [StarData] public float CadetKillXpShare = 0.5f;
        [StarData] public float CadetBattleXp = 10f;

        // who leads which fleet
        [StarData] public int AdmiralSwapRankGap = 1;
        [StarData] public int AdmiralSwapCooldownTurns = 10;
        [StarData] public float AdmiralMoveImportanceMargin = 0.25f;

        // lost flagships and prisoners
        [StarData] public int AdmiralLostTurns = 60; // about 5 minutes of play at 1x (12 turns a minute)
        [StarData] public int PrisonerTurns = 240; // about 20 minutes
        [StarData] public float PrisonerEscapeChance = 0.001f; // about 4 in 5 serve the whole time

        // trading prisoners in diplomacy
        [StarData] public float PrisonerTradeValue = 5f;
        [StarData] public float PrisonerTradeValuePerRank = 2f;
        [StarData] public float PrisonerOwnValueMultiplier = 1.5f;
        [StarData] public float PrisonerGiftTrustCap = 3f;

        // perks and traits
        [StarData] public int PerkAutoPickTurns = 10;
        [StarData] public float TraitStrength = 0.25f;
        [StarData] public int MaxTraits = 5;

        // cadets
        [StarData] public int CadetTrainingTurns = 40;
        [StarData] public int MaxCadetsInPool = 4;
        [StarData] public float CadetLossChance = 0.5f;

        // nicknames
        [StarData] public float NicknameWinRatio = 2f;
        [StarData] public float NicknameOutnumberedRatio = 1.5f;
        [StarData] public float NicknameMinLoss = 0.25f;

        // what spies learn of enemy admirals
        [StarData] public int AdmiralIntelNameLevel = 2;
        [StarData] public int AdmiralIntelPerksLevel = 4;
        [StarData] public int AdmiralIntelNameMoles = 1;
        [StarData] public int AdmiralIntelPerksMoles = 3;

        // while a mod's file is read: the game's settings it starts from
        static OfficerSettings Base;

        [StarDataConstructor]
        public OfficerSettings()
        {
            if (Base != null) // as GamePlayGlobals starts a mod's Globals from the game's
                foreach (var field in typeof(OfficerSettings).GetFields())
                    if (!field.IsStatic && !field.IsLiteral)
                        field.SetValue(this, field.GetValue(Base));
        }

        // the game's file, then the mod's over it; the values above when a file is missing
        public static OfficerSettings Load(FileInfo gameFile, FileInfo modFile)
        {
            OfficerSettings settings = gameFile is { Exists: true } ? YamlParser.DeserializeOne<OfficerSettings>(gameFile) ?? new() : new();
            if (modFile is not { Exists: true })
                return settings;
            Base = settings;
            try { return YamlParser.DeserializeOne<OfficerSettings>(modFile) ?? settings; }
            finally { Base = null; }
        }
    }
}

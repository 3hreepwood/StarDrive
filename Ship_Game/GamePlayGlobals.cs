using Ship_Game.Data.Serialization;
using Ship_Game.Data.Yaml;
using System.IO;

namespace Ship_Game;

/// <summary>
/// Global gameplay settings
/// This is configurable from Content/Globals.yaml or Mods/MyMod/Globals.yaml
/// It should contain GamePlay or Mod related settings,
/// in contrast with general engine settings
/// </summary>
[StarDataType]
public class GamePlayGlobals
{
    // core game settings
    [StarData] public int MaxOpponents = 7;
    [StarData] public int DefaultNumOpponents = 5; // Default AIs to start on default settings
    [StarData] public int TurnTimer = 5; // default time in seconds for a single turn
    [StarData] public int TraitPoints = 8; // How many points each race has to spend on racial traits


    // GamePlay modifiers
    // How easy ships are to destroy. Ships which have active internal slots below this ratio, will Die()
    [StarData] public float ShipDestroyThreshold = 0.5f;
    // Percent of the deaths of military ships (corvette and above) and untethered stations that leave a derelict, with no death blast, before the caps below lower it; with salvage ops on a roll by its hull decides whether it drifts (a corvette's always does), and with them off every one drifts
    [StarData] public float DerelictChance = 25;
    // Most drifting derelicts at once, seen or not, as a multiple of the galaxy's star systems from 0.1 to 10, a value outside it used as the nearer end with a warning in the log; the cap is rounded up, at least 1. Past it a seen derelict death takes the place of the oldest drifting one not seen, or shows the normal explosion, still with no death blast. With salvage ops off the derelict chance falls with their share of it, to none at the limit
    [StarData] public float DriftingDerelictCapMultiplier = 1f;
    // Most salvageable derelicts at once, as a multiple of the galaxy's star systems from 0.1 to 10, a value outside it used as the nearer end with a warning in the log; the cap is rounded up, at least 1. With salvage ops on the derelict chance falls with their share of it, to none at the limit
    [StarData] public float SalvageableDerelictCapMultiplier = 1f;
    // Production a salvage platform strips from its derelict in a turn, while its hold has room, before the Salvage Speed research or pirates' level raise it; above 0, as a recovery works at twice it
    [StarData] public float SalvageSpeed = 12;
    // Share of what a tech has left to research that a derelict's whole production advances it by, each load paying its part
    [StarData] public float SalvageTechShare = 0.2f;
    // A recovery's work: this times the share of health the ship had lost at its death times its slots, at the production pace, times 1 minus the race's engineers; above 0. A platform works it at twice its empire's salvage speed
    [StarData] public float SalvageRecoveryWorkFactor = 1.1f;
    // Turns a salvage platform breaks into its derelict before a recovery's work starts, whatever the ship's size and the production pace; 0 or more
    [StarData] public int SalvageRecoveryBreakInTurns = 10;
    // How tougher are remnant designs in the mod. This affects starting fleet multipliers and also increases with difficulty. Vanilla is 2
    [StarData] public float RemnantDesignStrMultiplier;
    public float RemnantDesignStr => RemnantDesignStrMultiplier > 0.01f ? RemnantDesignStrMultiplier : 2f;
    [StarData] public int CostBasedOnSizeThreshold = 2500;  // Allow tuning the change up/down
    [StarData] public float HangarCombatShipCostMultiplier = 1;
    [StarData] public float ResearchStationProductionPerResearch = 2f; // Production consumed per 1 Research point
    [StarData] public float MiningStationFoodPerOneRefining = 1; // Food consumed per 1 refining point
    [StarData] public int MaxHabitatsPerPlanet = 2; // orbital habitats a planet may have, built + queued; 1 to 10, below 1 reads as 2
    // the most each bonus from all of a planet's orbital habitats together may add; 0 = no cap
    [StarData] public float MaxHabitatPopPerPlanet;      // max population, in millions like MaxPopIncrease (1000 = 1 billion)
    [StarData] public float MaxHabitatFoodPerPlanet;     // food per turn
    [StarData] public float MaxHabitatCreditsPerPlanet;  // credits per turn, before tax
    [StarData] public float MaxHabitatResearchPerPlanet; // research per turn

    // required empire pop ratio before expansion is considered
    [StarData] public float RequiredExpansionPopRatio = 0.2f;
    [StarData] public float ShipyardBonus;
    [StarData] public float CustomMineralDecay = 1;
    [StarData] public float VolcanicActivity = 1;
    // sets the default gravity well range, 0 means disabled
    [StarData] public float GravityWellRange = 8000;
    // base richness for empire capitals
    [StarData] public float StartingPlanetRichnessBonus = 1;
    [StarData] public float ShipMaintenanceMultiplier = 1;
    // How much rushing costs in percentage of production cost
    [StarData] public float RushCostPercentage = 1;
    // minimum ship warp range which is accepted as good
    [StarData] public float MinAcceptableShipWarpRange = 600000;
    // chain lightning jumps each empire may strike per second, at most a second's worth held; 0 = no cap
    [StarData] public int MaxChainHitsPerSecond = 400;
    // chain lightning vertices drawn per frame, drawing only; 0 = no cap
    [StarData] public int MaxChainVerticesDrawn = 125000;

    // multiplier of the ShipRepair of planetary buildings, giving repair per second
    [StarData] public float BaseShipyardRepair = 100;
    // share of a colony's ship repair while there is fighting near the colony
    [StarData] public float InCombatRepairModifier = 0.5f;
    // colony repair is multiplied by colony level times this
    [StarData] public float BonusRepairPerColonyLevel = 0.1f;
    // multiplier of EMP damage removed from shipyard repair when orbiting or stopped near a colony
    [StarData] public float BonusColonyEMPRecovery = 5.0f;
    // base repair rate from ship command/engineering modules per SECOND
    [StarData] public float SelfRepairMultiplier = 1f;  
    // +bonus rate based on crew level, 0.2 would be +20% increase per each crew level
    [StarData] public float BonusRepairPerCrewLevel = 0.2f;
    // Shield power multiply
    [StarData] public float ShieldPowerMultiplier = 1f;
    // Projectile Hit Points Multiplier
    [StarData] public float ProjectileHitpointsMultiplier = 1f;
    // Construction Ship Discount for Orbitals build cost
    [StarData] public float ConstructionShipOrbitalDiscount = 100f;
    // How much construction the construction module can process per turn 
    [StarData] public int ConstructionModuleBuildRate = 100;
    // How much construction Builder ships add when they reach the contructor
    [StarData] public int BuilderShipConstructionAdded = 100;
    // How much extra research the empire gets from allies
    [StarData] public float ResearchBenefitFromAlliance = 0.1f;
    // How much exotic resource storage an empire has per resource based on all planet normal storage
    [StarData] public float ExoticRatioStorage = 0.1f;

    // feature flags
    [StarData] public bool EnableECM;
    [StarData] public bool UseDestroyers;
    [StarData] public bool ReconDropDown;
    // Research costs will be increased based on map size to balance the increased capacity of larger maps
    [StarData] public bool ChangeResearchCostBasedOnSize;
    // Use short term researchable techs with no best ship
    [StarData] public bool EnableShipTechLineFocusing;
    // Disable the ship picker and use all techs that can be researched based on ship designs
    [StarData] public bool DisableShipPicker;
    // for mods that don't require remnant storyline
    [StarData] public bool DisableRemnantStory;
    // for mods that don't require pirates
    [StarData] public bool DisablePirates;
    // salvageable derelicts and salvage ships; off, the Disable Salvage Ops rule option is locked on
    [StarData] public bool EnableSalvageOps;
    // hull plates that ships lose in battle; off, the Hull Plates rule option is hidden
    [StarData] public bool EnableHullPlates;
    [StarData] public bool AIUsesPlayerDesigns = true; // Can AI use player designs? This will make the AI stronger.
    // changes how upkeep is calculated, default:false means upkeep depends on ship cost
    // setting this to true means upkeep depends on number of hull design slots
    [StarData] public bool UseUpkeepByHullSize;
    [StarData] public bool EnableRandomizedAIFleetSizes;
    [StarData] public bool EnableOfficers; // the default of the Admirals rule in a new game
    // admirals: the share of the experience a fleet's ships earn for kills that its admiral gains, the experience the
    // admiral gains when the fleet leaves a battle, and more when that battle was in a system with one of our planets
    [StarData] public float AdmiralKillXpShare = 0.5f;
    [StarData] public float AdmiralBattleXp = 10f;
    [StarData] public float AdmiralDefenceXp = 15f;
    // the admiral ranks, the experience for each and the caps on the rare top ranks are in Content/Officers/AdmiralRanks.xml
    // how much faster ships in an admiral's fleet earn experience per admiral rank (+10% at rank 1 to +80% at rank 8)
    [StarData] public float AdmiralXpBonusPerRank = 0.1f;
    // a free admiral takes a fleet from one at least this many ranks lower (at least 1)
    [StarData] public int AdmiralSwapRankGap = 1;
    // an admiral leads a fleet at least this many turns before a better one can take it over
    [StarData] public int AdmiralSwapCooldownTurns = 10;
    // an admiral whose flagship is destroyed or captured is away this many turns before taking a fleet again
    [StarData] public int AdmiralLostTurns = 20;
    // a big win earns an admiral a nickname from the system: the enemy lost at least NicknameWinRatio times the
    // strength we lost (an attack), or we won while the enemy had NicknameOutnumberedRatio times our strength, or won
    // defending a system with our planet; a win is the enemy losing more than we did, and at least NicknameMinLoss of
    // our strength at the battle's start, so a skirmish earns nothing
    [StarData] public float NicknameWinRatio = 2f;
    [StarData] public float NicknameOutnumberedRatio = 1.5f;
    [StarData] public float NicknameMinLoss = 0.25f;
    // what the player learns of an enemy fleet's admiral: with the infiltration espionage, its name, rank and nickname
    // from infiltration level AdmiralIntelNameLevel on, its perks too from AdmiralIntelPerksLevel; with the legacy agents,
    // from that many of the player's moles on the empire's planets. An ally's are always known
    [StarData] public int AdmiralIntelNameLevel = 2;
    [StarData] public int AdmiralIntelPerksLevel = 4;
    [StarData] public int AdmiralIntelNameMoles = 1;
    [StarData] public int AdmiralIntelPerksMoles = 3;
    // an admiral whose flagship a major empire captures is its prisoner this many turns, unless it escapes first (this
    // chance a turn) or the captor is defeated or merged; pirates, the Remnant and rebels take no prisoners
    [StarData] public int PrisonerTurns = 50;
    [StarData] public float PrisonerEscapeChance = 0.02f;
    [StarData] public float PrisonerTradeValue = 5f; // a prisoner's worth in a trade, small so they are easy to exchange
    [StarData] public float PrisonerTradeValuePerRank = 2f; // and this much more per rank
    [StarData] public float PrisonerOwnValueMultiplier = 1.5f; // getting one's own admiral back is worth this much more
    [StarData] public float PrisonerGiftTrustCap = 3f; // the most trust a prisoner returned in a trade earns, as a gift
    // a cadet serving on a flank of a fleet learns each perk its admiral picks as a trait, which works once it is
    // promoted, at this share of the perk (0.25 = 25%); at most MaxTraits, a new one replacing the oldest
    [StarData] public float TraitStrength = 0.25f;
    [StarData] public int MaxTraits = 5;
    // an admiral leaves its fleet for one with no admiral when that fleet is at least this much more important (0.25 = 25%)
    [StarData] public float AdmiralMoveImportanceMargin = 0.25f;
    // turns the player has to choose an admiral's perk at a new rank before one is chosen for them
    [StarData] public int PerkAutoPickTurns = 10;
    // cadets: the capital trains one every CadetTrainingTurns turns, faster with the techs' and buildings' Cadet
    // Training Bonus (a mod's academy building can add one), while fewer than MaxCadetsInPool wait in the cadet pool
    [StarData] public int CadetTrainingTurns = 40;
    [StarData] public int MaxCadetsInPool = 4;
    // the cadet ranks and the experience for each, and for becoming an admiral, are in Content/Officers/CadetRanks.xml
    // a cadet gains this share of the kill experience of the ships of its flank, and this when its flank leaves a
    // battle it fought for a while
    [StarData] public float CadetKillXpShare = 0.5f;
    [StarData] public float CadetBattleXp = 10f;
    // the chance a cadet is lost when its ship is destroyed, captured or left a derelict; otherwise it returns to the pool
    [StarData] public float CadetLossChance = 0.5f;

    // visual modifiers
    [StarData] public float SpaceportScale = 0.5f;
    [StarData] public float ExplosionVisualIncreaser = 1f;
    [StarData] public float ShipExplosionVisualIncreaser = 1f;
    [StarData] public float ModuleDamageVisualIntensity = 1f;


    // misc settings
    [StarData] public string CustomMenuMusic;
    [StarData] public bool EnableHullEditor;
    // In case an event building has defense drones and drones are not researched
    [StarData] public string DefaultEventDrone;
    [StarData] public string ResearchRootUIDToDisplay;


    // Urls for accessing auto-updater, should be changed for mods, if unused, set to ""
    [StarData] public string URL;
    [StarData] public string DownloadSite;


    // Mod information, should be null for vanilla
    [StarData] public ModInformation Mod;

    [StarDataConstructor]
    public GamePlayGlobals()
    {
        // A little bit of magic, if GlobalStats.DefaultSettings is not null,
        // then pre-initialize all fields from that
        if (GlobalStats.VanillaDefaults != null)
        {
            foreach (var field in typeof(GamePlayGlobals).GetFields())
                field.SetValue(this, field.GetValue(GlobalStats.VanillaDefaults));
            EnableSalvageOps = false; // a mod turns it on itself, once it has salvage designs
            EnableHullPlates = false; // a mod turns it on itself, once its hull models are cut into plates
        }
    }

    // Deserializes Globals.yaml
    public static GamePlayGlobals Deserialize(FileInfo globalsFile)
    {
        var settings = YamlParser.DeserializeOne<GamePlayGlobals>(globalsFile);
        if (settings.Mod != null)
        {
            string currentDir = Directory.GetCurrentDirectory();
            // "Mods/ExampleMod/"
            settings.Mod.Path = globalsFile.Directory!.FullName;
            settings.Mod.Path = settings.Mod.Path.Replace(currentDir, "").Trim('\\');
            settings.Mod.Path = settings.Mod.Path.Replace('\\', '/') + '/';
        }
        return settings;
    }
}


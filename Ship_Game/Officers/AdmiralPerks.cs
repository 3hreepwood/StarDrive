using System;
using System.Xml.Serialization;
using SDUtils;
using Ship_Game.Fleets;

namespace Ship_Game.Officers
{
    // the three branches an admiral's perks come from, one perk of each at every rank
    public enum PerkBranch
    {
        Tactical,
        Defensive,
        Command,
    }

    // one perk of Content/Officers/AdmiralPerks.xml, which a mod can replace: its text, branch, rank and effect
    public sealed class AdmiralPerk
    {
        [XmlAttribute] public string Id;
        [XmlAttribute] public int NameId;
        [XmlAttribute] public int DescId;
        [XmlAttribute] public PerkBranch Branch;
        [XmlAttribute] public int Rank;
        // a tech bonus name where one fits (Weapon_Damage, Weapon_Range, Repair Bonus, STL Speed Bonus, FTL Speed Bonus,
        // Shield Power Bonus, Module HP Bonus, Ship Experience Bonus), else one of the officer effects (Accuracy,
        // Shield Recharge, Fire Rate, Veteran Crews, Tactical Genius, Last Stand, Inspiring Leader, Combat Repair, ...)
        [XmlAttribute] public string Effect;
        [XmlAttribute] public float Amount;
        // as a cadet's trait the perk works at TraitStrength of its Amount, unless the file gives it another effect
        // here, with its own amount as it is (Veteran Crews: Ship Experience Bonus 0.10)
        [XmlAttribute] public string TraitEffect;
        [XmlAttribute] public float TraitAmount;

        public string Name => NameId > 0 ? Localizer.Token(NameId) : Id;
        public string Description => DescId > 0 ? Localizer.Token(DescId) : Effect;
        public override string ToString() => $"{Id} ({Branch} rank {Rank}: {Effect} {Amount})";
    }

    [XmlRoot("AdmiralPerks")]
    public sealed class AdmiralPerkFile
    {
        [XmlElement("Perk")] public AdmiralPerk[] Perks = Empty<AdmiralPerk>.Array;
    }

    // the perks, from the mod's file or else the game's, and the rules that choose and apply them
    public static class AdmiralPerks
    {
        public const string File = "Officers/AdmiralPerks.xml";

        static AdmiralPerk[] All => ResourceManager.AdmiralPerks;

        public static AdmiralPerk Find(string id) => All.Find(p => p.Id == id);

        // the perk of this branch at this rank, null when the file has none
        public static AdmiralPerk Of(int rank, PerkBranch branch) => All.Find(p => p.Rank == rank && p.Branch == branch);

        // how many of a rank's perks an admiral chooses: two at the last TwoPerkRanks (3) ranks of the rank file, counted
        // from the end, one below them; never more than the perk file has at that rank
        public static int PicksAt(int rank)
        {
            int picks = rank > EmpireOfficers.MaxRank - ResourceManager.AdmiralRanks.TwoPerkRanks ? 2 : 1;
            return Math.Min(picks, All.Count(p => p.Rank == rank));
        }

        // the admiral already has this perk
        public static bool Has(Officer admiral, AdmiralPerk perk) => perk != null && admiral.Perks.Contains(perk.Id);

        // how many perks of this rank the admiral has, by each perk's rank in the file; so a save from before keeps its
        // perks where they are now (the rank 5 specials of old are rank 10's)
        public static int TakenAt(Officer admiral, int rank)
        {
            int taken = 0;
            foreach (string id in admiral.Perks)
                if (Find(id) is { } perk && perk.Rank == rank)
                    ++taken;
            return taken;
        }

        // the lowest rank the admiral has reached without choosing all its perks yet, 0 when none waits
        public static int NextChoiceRank(Officer admiral)
        {
            for (int rank = 1; rank <= admiral.Rank; ++rank)
                if (TakenAt(admiral, rank) < PicksAt(rank))
                    return rank;
            return 0;
        }

        // the perk the AI takes at this rank, and the player's auto-pick: most of the time (Temperaments.FollowChance)
        // the one of the admiral's temperament's branch (Bold: Tactical, Cautious: Defensive, Methodical: Command), else
        // one of the others not taken yet, at random, so the choices look natural; null when none is left
        public static AdmiralPerk RulePick(Empire empire, Officer admiral, int rank)
        {
            var open = new Array<AdmiralPerk>();
            foreach (AdmiralPerk perk in All)
                if (perk.Rank == rank && !Has(admiral, perk))
                    open.Add(perk);
            if (open.IsEmpty)
                return null;
            PerkBranch natural = Temperaments.BranchOf(admiral.Temperament);
            AdmiralPerk follows = open.Find(p => p.Branch == natural);
            if (follows != null && (open.Count == 1 || empire.Random.Float() < Temperaments.FollowChance))
                return follows;
            if (follows != null)
                open.Remove(follows);
            return open[empire.Random.Int(0, open.Count - 1)];
        }

        // the bonuses an admiral's perks and traits give the ships of their fleet, null with no admiral or neither. A trait
        // works at TraitStrength (0.25) of its perk, or as its TraitEffect; a perk the admiral also has as a trait counts
        // both (100% + 25%). Tactical Genius and Inspiring Leader add their multiplier above 1 at that share: x2, x1.25
        public static OfficerBonus BonusOf(Officer admiral)
        {
            if (admiral == null)
                return null;
            Trait[] traits = admiral.TraitsCopy();
            if (admiral.Perks.Count == 0 && traits.Length == 0)
                return null;
            float strength = ResourceManager.OfficerSettings.TraitStrength;

            float tacticalMultiplier = 1f;
            foreach (string id in admiral.Perks)
                if (Find(id) is { Effect: "Tactical Genius" } genius)
                    tacticalMultiplier += genius.Amount - 1f;
            foreach (Trait trait in traits)
                if (Find(trait.PerkId) is { Effect: "Tactical Genius", TraitEffect: null } genius)
                    tacticalMultiplier += (genius.Amount - 1f) * strength;

            var bonus = new OfficerBonus();
            foreach (string id in admiral.Perks)
                if (Find(id) is { } perk) // a perk a mod removed: no effect
                    Add(bonus, perk, perk.Effect, perk.Amount, 1f, tacticalMultiplier);
            foreach (Trait trait in traits)
            {
                if (Find(trait.PerkId) is not { } perk)
                    continue;
                if (perk.TraitEffect.NotEmpty())
                    Add(bonus, perk, perk.TraitEffect, perk.TraitAmount, 1f, tacticalMultiplier);
                else
                    Add(bonus, perk, perk.Effect, perk.Amount, strength, tacticalMultiplier);
            }
            return bonus;
        }

        // one perk's or trait's effect, at this share of its amount
        static void Add(OfficerBonus bonus, AdmiralPerk perk, string effect, float amount, float share, float tacticalMultiplier)
        {
            float value = amount * share * (perk.Branch == PerkBranch.Tactical && effect != "Tactical Genius" ? tacticalMultiplier : 1f);
            switch (effect)
            {
                case "Weapon_Damage":         bonus.Damage         += value; break;
                case "Weapon_Range":          bonus.Range          += value; break;
                case "Accuracy":              bonus.Accuracy       += value; break;
                case "Fire Rate":             bonus.FireRate       += value; break;
                case "Repair Bonus":          bonus.Repair         += value; break;
                case "STL Speed Bonus":       bonus.StlSpeed       += value; break;
                case "FTL Speed Bonus":       bonus.FtlSpeed       += value; break;
                case "Shield Power Bonus":    bonus.ShieldPower    += value; break;
                case "Shield Recharge":       bonus.ShieldRecharge += value; break;
                case "Module HP Bonus":       bonus.Hull           += value; break;
                case "Ship Experience Bonus": bonus.Experience     += value; break;
                case "Veteran Crews":         bonus.VeteranLevels  += (int)value; break;
                case "Last Stand":            bonus.LastStand      += value; break;
                case "Sensor Range Bonus":    bonus.SensorRange    += value; break;
                case "Turn Rate":             bonus.TurnRate       += value; break;
                case "ECM":                   bonus.Ecm            += value; break;
                case "Ordnance Capacity":     bonus.OrdnanceCapacity += value; break;
                case "Ordnance Resupply":     bonus.OrdnanceResupply += value; break;
                case "Boarding Defense":      bonus.BoardingDefense  += value; break;
                case "Hangar Speed":          bonus.HangarSpeed      += value; break;
                case "FTL Spool Bonus":       bonus.FtlSpool         += value; break;
                case "Combat Repair":         bonus.CombatRepair     += value; break;
                case "Inspiring Leader":      bonus.RankBonusMultiplier += (amount - 1f) * share; break;
                case "Tactical Genius":       break; // multiplies the Tactical perks above
                default: Log.Warning($"AdmiralPerks: perk {perk.Id} has an unknown effect '{effect}'"); break;
            }
        }
    }

    // what an admiral's perks add for the ships of their fleet; each ship of the fleet points at its fleet's one record,
    // set when the admiral, the fleet's ships, the rank or the perks change, never each frame
    public sealed class OfficerBonus
    {
        public float Damage;         // +share of weapon damage
        public float Range;          // +share of weapon base range
        public float Accuracy;       // -share of aiming error
        public float FireRate;       // +share of shots per second
        public float Repair;         // +share of repair rate
        public float StlSpeed;       // +share of sub-light speed
        public float FtlSpeed;       // +share of warp speed
        public float ShieldPower;    // +share of shield strength
        public float ShieldRecharge; // +share of shield recharge
        public float Hull;           // armour takes damage as if it had this share more hit points
        public float Experience;     // +share of the experience the fleet's ships earn
        public int VeteranLevels;    // levels a ship gets once in its life when it serves under the admiral
        public float LastStand;      // +share of weapon damage while the ship is below LastStandHealth
        public float RankBonusMultiplier = 1f; // the admiral's rank experience bonus, times this
        public float SensorRange;      // +share of sensor range
        public float TurnRate;         // +share of turn rate
        public float Ecm;              // +chance that a missile aimed at the ship loses its lock (added to its ECM, at most 1)
        public float OrdnanceCapacity; // +share of ordnance capacity
        public float OrdnanceResupply; // +share of the ordnance the ship makes each second
        public float BoardingDefense;  // its defenders against boarders hit this share harder
        public float HangarSpeed;      // its hangars ready their next fighter or shuttle this share faster
        public float FtlSpool;         // -share of the time it takes to spool up its warp drive (at most all of it)
        public float CombatRepair;     // in combat, when it gets no repair of its own, it repairs at this share of its rate

        public const float LastStandHealth = 0.5f;

        // the movement perks (sub-light and warp speed, warp spool) of this record alone, null when it has none: they reach
        // every ship of the fleet, whatever its flank, since a fleet moves and jumps at the pace of its slowest ship
        public OfficerBonus MovementOnly()
            => StlSpeed == 0f && FtlSpeed == 0f && FtlSpool == 0f ? null
             : new OfficerBonus { StlSpeed = StlSpeed, FtlSpeed = FtlSpeed, FtlSpool = FtlSpool };

        // the damage share a shot of this ship gets, Last stand included while it is badly damaged
        public float DamageFor(Ships.Ship ship) => Damage + (LastStand > 0f && ship.HealthPercent < LastStandHealth ? LastStand : 0f);

        public override string ToString()
        {
            var parts = new Array<string>();
            void Add(string name, float value) { if (value != 0f) parts.Add($"{name} +{value * 100f:0}%"); }
            Add("dmg", Damage); Add("range", Range); Add("aim", Accuracy); Add("rof", FireRate); Add("repair", Repair);
            Add("stl", StlSpeed); Add("ftl", FtlSpeed); Add("shields", ShieldPower); Add("recharge", ShieldRecharge);
            Add("hull", Hull); Add("xp", Experience); Add("last stand", LastStand);
            Add("sensors", SensorRange); Add("turn", TurnRate); Add("ecm", Ecm); Add("ordnance", OrdnanceCapacity);
            Add("resupply", OrdnanceResupply); Add("boarding def", BoardingDefense); Add("hangars", HangarSpeed);
            Add("combat repair", CombatRepair);
            if (FtlSpool != 0f) parts.Add($"spool -{FtlSpool * 100f:0}%");
            if (VeteranLevels > 0) parts.Add($"veteran +{VeteranLevels} lvl");
            if (RankBonusMultiplier != 1f) parts.Add($"rank xp x{RankBonusMultiplier:0.#}");
            return parts.IsEmpty ? "none" : string.Join(", ", parts);
        }
    }
}

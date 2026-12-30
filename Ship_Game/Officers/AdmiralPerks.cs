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
        // Shield Recharge, Fire Rate, Veteran Crews, Tactical Genius, Last Stand, Inspiring Leader)
        [XmlAttribute] public string Effect;
        [XmlAttribute] public float Amount;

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

        // the ranks an admiral has reached without choosing their perk yet: one perk per rank, in order
        public static int NextChoiceRank(Officer admiral)
        {
            int rank = admiral.Perks.Count + 1;
            return rank <= admiral.Rank && All.Any(p => p.Rank == rank) ? rank : 0;
        }

        // the branch an empire's admirals choose, the same rule for the AI and for the player's auto-pick: an aggressive,
        // ruthless or xenophobic empire picks Tactical, an honorable or pacifist one Defensive; otherwise expansionists,
        // industrialists and technologists (builders) pick Command and militarists Tactical; otherwise the fleet's role
        // decides: one on a task picks Tactical, one without Defensive
        public static PerkBranch PreferredBranch(Empire empire, Fleet fleet)
        {
            switch (empire.data.DiplomaticPersonality?.TraitName ?? PersonalityType.None)
            {
                case PersonalityType.Aggressive:
                case PersonalityType.Ruthless:
                case PersonalityType.Xenophobic: return PerkBranch.Tactical;
                case PersonalityType.Honorable:
                case PersonalityType.Pacifist:   return PerkBranch.Defensive;
            }
            if (empire.IsExpansionists || empire.IsIndustrialists || empire.IsTechnologists)
                return PerkBranch.Command;
            if (empire.IsMilitarists)
                return PerkBranch.Tactical;
            return fleet?.FleetTask != null ? PerkBranch.Tactical : PerkBranch.Defensive;
        }

        // the bonuses an admiral's perks give the ships of their fleet, null with no admiral or no perk
        public static OfficerBonus BonusOf(Officer admiral)
        {
            if (admiral == null || admiral.Perks.Count == 0)
                return null;

            float tacticalMultiplier = 1f;
            foreach (string id in admiral.Perks)
                if (Find(id) is { Effect: "Tactical Genius" } genius)
                    tacticalMultiplier = genius.Amount;

            var bonus = new OfficerBonus();
            foreach (string id in admiral.Perks)
            {
                if (Find(id) is not { } perk)
                    continue; // a perk a mod removed: no effect
                float amount = perk.Amount * (perk.Branch == PerkBranch.Tactical && perk.Effect != "Tactical Genius" ? tacticalMultiplier : 1f);
                switch (perk.Effect)
                {
                    case "Weapon_Damage":         bonus.Damage         += amount; break;
                    case "Weapon_Range":          bonus.Range          += amount; break;
                    case "Accuracy":              bonus.Accuracy       += amount; break;
                    case "Fire Rate":             bonus.FireRate       += amount; break;
                    case "Repair Bonus":          bonus.Repair         += amount; break;
                    case "STL Speed Bonus":       bonus.StlSpeed       += amount; break;
                    case "FTL Speed Bonus":       bonus.FtlSpeed       += amount; break;
                    case "Shield Power Bonus":    bonus.ShieldPower    += amount; break;
                    case "Shield Recharge":       bonus.ShieldRecharge += amount; break;
                    case "Module HP Bonus":       bonus.Hull           += amount; break;
                    case "Ship Experience Bonus": bonus.Experience     += amount; break;
                    case "Veteran Crews":         bonus.VeteranLevels  += (int)amount; break;
                    case "Last Stand":            bonus.LastStand      += amount; break;
                    case "Inspiring Leader":      bonus.RankBonusMultiplier = Math.Max(bonus.RankBonusMultiplier, amount); break;
                    case "Tactical Genius":       break; // doubles the Tactical perks above
                    default: Log.Warning($"AdmiralPerks: perk {perk.Id} has an unknown effect '{perk.Effect}'"); break;
                }
            }
            return bonus;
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

        public const float LastStandHealth = 0.5f;

        // the damage share a shot of this ship gets, Last stand included while it is badly damaged
        public float DamageFor(Ships.Ship ship) => Damage + (LastStand > 0f && ship.HealthPercent < LastStandHealth ? LastStand : 0f);

        public override string ToString()
        {
            var parts = new Array<string>();
            void Add(string name, float value) { if (value != 0f) parts.Add($"{name} +{value * 100f:0}%"); }
            Add("dmg", Damage); Add("range", Range); Add("aim", Accuracy); Add("rof", FireRate); Add("repair", Repair);
            Add("stl", StlSpeed); Add("ftl", FtlSpeed); Add("shields", ShieldPower); Add("recharge", ShieldRecharge);
            Add("hull", Hull); Add("xp", Experience); Add("last stand", LastStand);
            if (VeteranLevels > 0) parts.Add($"veteran +{VeteranLevels} lvl");
            if (RankBonusMultiplier != 1f) parts.Add($"rank xp x{RankBonusMultiplier:0.#}");
            return parts.IsEmpty ? "none" : string.Join(", ", parts);
        }
    }
}

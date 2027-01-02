using System.Xml.Serialization;
using SDUtils;
using Ship_Game.Data.Serialization;
using Ship_Game.Fleets;
using Ship_Game.Ships;

namespace Ship_Game.Fleets
{
    // the flanks of a fleet's formation
    public enum FleetFlank
    {
        None,
        Center,
        Left,
        Right,
        Screen,
        Rear,
    }
}

namespace Ship_Game.Officers
{
    // the nature of an admiral or cadet, drawn when it is made: a Bold one mostly takes Tactical perks
    public enum Temperament
    {
        None,
        Bold,
        Cautious,
        Methodical,
    }

    // how often each temperament is drawn for an empire of this personality
    public sealed class TemperamentWeights
    {
        [XmlAttribute] public string Personality = "";
        [XmlAttribute] public float Bold;
        [XmlAttribute] public float Cautious;
        [XmlAttribute] public float Methodical;
    }

    [XmlRoot("Temperaments")]
    public sealed class TemperamentFile
    {
        // how often an admiral's perk pick follows its temperament
        [XmlAttribute] public float FollowChance = 0.75f;
        [XmlElement("Weights")] public TemperamentWeights[] Weights = Empty<TemperamentWeights>.Array;
    }

    // drawing a temperament and the perk branch it leads to, the same rule for the AI and for the player's auto-pick
    public static class Temperaments
    {
        public const string File = "Officers/Temperaments.xml";

        static TemperamentFile Data => ResourceManager.OfficerTemperaments;

        // how often an admiral's perk pick follows its temperament
        public static float FollowChance => Data.FollowChance;

        public static PerkBranch BranchOf(Temperament t) => t switch
        {
            Temperament.Cautious => PerkBranch.Defensive,
            Temperament.Methodical => PerkBranch.Command,
            _ => PerkBranch.Tactical,
        };

        // the empire's weights: its race's own when the race file gives them, else its personalities'
        public static (float Bold, float Cautious, float Methodical) WeightsOf(Empire empire)
        {
            EmpireData d = empire.data;
            if (d.TemperamentBold + d.TemperamentCautious + d.TemperamentMethodical > 0f)
                return (d.TemperamentBold, d.TemperamentCautious, d.TemperamentMethodical);

            float bold = 0f, cautious = 0f, methodical = 0f;
            void AddOf(string personality)
            {
                if (personality.IsEmpty())
                    return;
                foreach (TemperamentWeights w in Data.Weights)
                {
                    if (w.Personality == personality)
                    {
                        bold += w.Bold; cautious += w.Cautious; methodical += w.Methodical;
                    }
                }
            }
            AddOf(d.DiplomaticPersonality?.Name);
            AddOf(d.EconomicPersonality?.Name);
            if (bold + cautious + methodical <= 0f)
                AddOf("Default");
            if (bold + cautious + methodical <= 0f)
                return (1f, 1f, 1f);
            return (bold, cautious, methodical);
        }

        // a temperament drawn at random by the empire's weights
        public static Temperament Draw(Empire empire)
        {
            (float bold, float cautious, float methodical) = WeightsOf(empire);
            float roll = empire.Random.Float(0f, bold + cautious + methodical);
            if (roll < bold) return Temperament.Bold;
            if (roll < bold + cautious) return Temperament.Cautious;
            return Temperament.Methodical;
        }
    }

    // one cadet rank of Content/Officers/CadetRanks.xml
    public sealed class CadetRank
    {
        [XmlAttribute] public int NameId;
        [XmlAttribute] public float Xp;
        public string Name => Localizer.Token(NameId);
    }

    // the cadet ranks in order, the first at the start
    [XmlRoot("CadetRanks")]
    public sealed class CadetRankFile
    {
        [XmlAttribute] public float PromotionXp = 2100f;
        [XmlElement("Rank")] public CadetRank[] Ranks = Empty<CadetRank>.Array;
        public const string File = "Officers/CadetRanks.xml";
    }

    // a cadet of an empire: trained at its capital, in the cadet pool or aboard a ship of one of its fleets
    [StarDataType]
    public sealed class Cadet
    {
        [StarData] public int Id;
        [StarData] public string Name;
        [StarData] public int Level = 1;
        [StarData] public float Experience;
        [StarData] public Temperament Temperament;
        // another race's ShipType for an officer an event brought from that race (its portraits folder)
        [StarData] public string Race;
        [StarData] public Ship Ship; // the ship it is aboard, null in the cadet pool
        [StarData] public Fleet Fleet; // that ship's fleet when it boarded
        // the player placed it by hand: never moved by the automatic placement, and first to keep its flank after a rearrange
        [StarData] public bool Locked;
        // the player sent it to the pool by hand: it stays there until the player places it or returns it to duty
        [StarData] public bool Held;
        [StarData] public Array<RecordLine> ServiceRecord = new(); // its service record, newest last
        // the perks it learned from the admirals it served under, oldest first
        [StarData] public Array<Trait> Traits = new();
        public Trait[] TraitsCopy() => Trait.Copy(Traits);

        public Cadet()
        {
        }

        public Cadet(int id, string name, Temperament temperament)
        {
            Id = id;
            Name = name;
            Temperament = temperament;
        }

        public bool InPool => Ship == null;

        public override string ToString() => $"Cadet {Name} level {Level}";

        // an event of its service, from the sim thread
        public void AddRecord(RecordLine line)
        {
            lock (ServiceRecord)
            {
                ServiceRecord.Add(line);
                if (ServiceRecord.Count > Officer.MaxRecord)
                    ServiceRecord.RemoveAt(0);
            }
        }

        public RecordLine[] RecordCopy()
        {
            lock (ServiceRecord)
                return ServiceRecord.ToArray();
        }
    }
}

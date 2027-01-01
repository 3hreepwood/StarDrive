using SDUtils;
using Ship_Game.Data.Serialization;

namespace Ship_Game.Officers
{
    // a perk a cadet learned from an admiral it served under: the perk's id and that admiral's name; saved by name
    [StarDataType]
    public sealed class Trait
    {
        [StarData] public string PerkId;
        [StarData] public string From;

        // the officer's traits, read on the UI thread while the sim thread may add one
        public static Trait[] Copy(Array<Trait> traits)
        {
            lock (traits)
                return traits.ToArray();
        }

        // learns the perk as a trait, the oldest giving way at MaxTraits; false when it has that trait already (from
        // this admiral or another: it does not stack or take a second slot)
        public static bool Learn(Array<Trait> traits, string perkId, string from)
        {
            lock (traits)
            {
                for (int i = 0; i < traits.Count; ++i)
                    if (traits[i].PerkId == perkId)
                        return false;
                int max = System.Math.Max(1, ResourceManager.OfficerSettings.MaxTraits);
                while (traits.Count >= max)
                    traits.RemoveAt(0);
                traits.Add(new Trait { PerkId = perkId, From = from });
                return true;
            }
        }
    }

    // a named admiral of an empire: in its pool, or leading one of its fleets
    [StarDataType]
    public sealed class Officer
    {
        [StarData] public int Id;
        [StarData] public string Name;
        // another race's ShipType for an officer an event brought from that race (its portraits folder); null: its empire's
        [StarData] public string Race;
        [StarData] public int Rank = 1;
        [StarData] public float Experience;
        [StarData] public bool Locked; // the player locked it to the fleet it leads: never moved automatically
        [StarData] public float AwayUntil; // the star date it is back after losing its flagship; until then it gets no fleet
        // the major empire that captured its flagship and holds it prisoner until AwayUntil, unless it escapes or that
        // empire is gone first; null when not a prisoner (and in a save from before prisoners)
        [StarData] public Empire HeldBy;
        // an early return (escape, captor gone) told already, so "is back" is not told again; not saved
        public bool ReturnTold;
        [StarData] public float AssignedAt; // the star date it took its fleet, for the swap cooldown
        // the perk ids it chose, one per rank from rank 1; a save from before perks loads with none, and its admirals choose
        [StarData] public Array<string> Perks = new();
        // the star date the player was asked to choose this rank's perk, 0 when no choice waits; auto-picked PerkAutoPickTurns later
        [StarData] public float PerkChoiceSince;
        // the player sent it to the pool from the Officers screen: it is given no fleet until the player assigns it or
        // returns it to duty
        [StarData] public bool Held;
        // its nature, drawn when it is made (or, from a save before temperaments, when loaded): its perk picks follow it
        [StarData] public Temperament Temperament;
        // its service record: its latest events, with their star dates, newest last; a save from before has none
        [StarData] public Array<RecordLine> ServiceRecord = new(); // its service record, newest last

        // its career in numbers, for its description; saved by name, so a save from before starts them at 0
        [StarData] public int FleetsLed;      // each time it took command of a fleet
        [StarData] public int Battles;        // battles its fleet fought for a while and left
        [StarData] public int ShipsDestroyed; // enemy ships its fleet's ships destroyed under it
        [StarData] public int FlagshipsLost;  // flagships destroyed, captured or turned derelict under it
        [StarData] public int TimesCaptured;  // times a major empire took it prisoner

        // its nickname, earned by a big win: the title's text id (a pattern such as "the Lion of {0}") and the system it
        // was won in, shown in the current language; the score is the enemy strength that win destroyed, and only a
        // bigger win replaces it. Saved by name, none in a save from before
        // its nemesis: the enemy admiral whose fleet destroyed or captured its flagship (the last one to), by that
        // admiral's id and empire, and its name as it was; flavour only. Saved by name, none in a save from before
        [StarData] public int NemesisId;
        [StarData] public string NemesisName;
        [StarData] public Empire NemesisEmpire;

        // the admiral of the fleet it served in as a cadet when promoted (else the first it learned a trait from), null if none
        [StarData] public string TrainedUnder;
        [StarData] public int NicknameText;
        [StarData] public string NicknameSystem;
        [StarData] public float NicknameScore;

        public string Nickname => NicknameText != 0 && NicknameSystem.NotEmpty() ? string.Format(Localizer.Token(NicknameText), NicknameSystem) : null;
        // "Jones, the Lion of Vega", or its name alone
        public string FullName => Nickname is { } nickname ? $"{Name}, {nickname}" : Name;

        // the traits it learned as a cadet from the admirals it served under, oldest first; they work once it is an admiral
        [StarData] public Array<Trait> Traits = new();

        public const int MaxRecord = 15;

        public Trait[] TraitsCopy() => Trait.Copy(Traits);

        // an event of the admiral's service, from the sim thread; the Officers screen reads a copy on the UI thread
        public void AddRecord(RecordLine line)
        {
            lock (ServiceRecord)
            {
                ServiceRecord.Add(line);
                if (ServiceRecord.Count > MaxRecord)
                    ServiceRecord.RemoveAt(0);
            }
        }

        // a copy of its service record, newest last
        public RecordLine[] RecordCopy()
        {
            lock (ServiceRecord)
                return ServiceRecord.ToArray();
        }

        public Officer()
        {
        }

        public Officer(int id, string name)
        {
            Id = id;
            Name = name;
        }

        public override string ToString() => $"Admiral {Name} rank {Rank}";

        // "Adm. Name, nickname (rank N)" under the ring of the ship it is aboard; made again only when the rank or the
        // nickname changes, not each frame
        string LabelText;
        int LabelRank, LabelNickname;
        string LabelSystem;
        public string Label
        {
            get
            {
                if (LabelText == null || LabelRank != Rank || LabelNickname != NicknameText || LabelSystem != NicknameSystem)
                {
                    LabelRank = Rank;
                    LabelNickname = NicknameText;
                    LabelSystem = NicknameSystem;
                    LabelText = string.Format(Localizer.Token(GameText.AdmiralLabel), FullName, Rank);
                }
                return LabelText;
            }
        }

        // the label's width in this font, measured again only when the label or the font changes
        string MeasuredLabel;
        Graphics.Font MeasuredFont;
        float MeasuredWidth;
        public float LabelWidth(Graphics.Font font)
        {
            string label = Label;
            if (!ReferenceEquals(label, MeasuredLabel) || font != MeasuredFont)
            {
                MeasuredLabel = label;
                MeasuredFont = font;
                MeasuredWidth = font.TextWidth(label);
            }
            return MeasuredWidth;
        }
    }
}

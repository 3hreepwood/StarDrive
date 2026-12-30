using SDUtils;
using Ship_Game.Data.Serialization;

namespace Ship_Game.Officers
{
    // a named admiral of an empire: in its pool, or leading one of its fleets
    [StarDataType]
    public sealed class Officer
    {
        [StarData] public int Id;
        [StarData] public string Name;
        [StarData] public int Rank = 1;
        [StarData] public float Experience;
        [StarData] public bool Locked; // the player locked it to the fleet it leads: never moved automatically
        [StarData] public float AwayUntil; // the star date it is back after losing its flagship; until then it gets no fleet
        [StarData] public float AssignedAt; // the star date it took its fleet, for the swap cooldown
        // the perk ids it chose, one per rank from rank 1; a save from before perks loads with none, and its admirals choose
        [StarData] public Array<string> Perks = new();
        // the star date the player was asked to choose this rank's perk, 0 when no choice waits; auto-picked PerkAutoPickTurns later
        [StarData] public float PerkChoiceSince;

        public Officer()
        {
        }

        public Officer(int id, string name)
        {
            Id = id;
            Name = name;
        }

        public override string ToString() => $"Admiral {Name} rank {Rank}";

        // "Adm. Name (rank N)" under the ring of the ship it is aboard; made again only when the rank changes, not each frame
        string LabelText;
        int LabelRank;
        public string Label
        {
            get
            {
                if (LabelText == null || LabelRank != Rank)
                {
                    LabelRank = Rank;
                    LabelText = string.Format(Localizer.Token(GameText.AdmiralLabel), Name, Rank);
                }
                return LabelText;
            }
        }
    }
}

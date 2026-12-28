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

        public Officer()
        {
        }

        public Officer(int id, string name)
        {
            Id = id;
            Name = name;
        }

        public override string ToString() => $"Admiral {Name} rank {Rank}";
    }
}

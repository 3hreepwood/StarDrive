using Ship_Game.Data.Serialization;

namespace Ship_Game.Officers
{
    public enum OfficerRole
    {
        Admiral,
        Captain,
    }

    // a named officer of an empire: in its pool, or leading a fleet as its admiral or captain
    [StarDataType]
    public sealed class Officer
    {
        [StarData] public int Id;
        [StarData] public string Name;
        [StarData] public OfficerRole Role;
        [StarData] public int Rank = 1;
        [StarData] public float Experience;

        public Officer()
        {
        }

        public Officer(int id, string name, OfficerRole role)
        {
            Id = id;
            Name = name;
            Role = role;
        }

        public override string ToString() => $"{Role} {Name} rank {Rank}";
    }
}

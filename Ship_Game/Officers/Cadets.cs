using SDUtils;
using Ship_Game.Data.Serialization;
using Ship_Game.Fleets;
using Ship_Game.Ships;

namespace Ship_Game.Fleets
{
    // the flanks of a fleet's formation; a ship is in one of them once the fleet is arranged, None before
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
    // a cadet of an empire: trained at its capital, in the cadet pool or aboard a ship of one of its fleets, where it
    // brings the fleet admiral's perks to the ship's flank; at cadet level 5 it becomes an admiral
    [StarDataType]
    public sealed class Cadet
    {
        [StarData] public int Id;
        [StarData] public string Name;
        [StarData] public int Level = 1;
        [StarData] public float Experience;
        [StarData] public Ship Ship;   // the ship it is aboard, null in the cadet pool
        [StarData] public Fleet Fleet; // that ship's fleet when it boarded: the ship leaving it sends the cadet to the pool
        [StarData] public Array<string> Record = new(); // its service record, newest last

        public Cadet()
        {
        }

        public Cadet(int id, string name)
        {
            Id = id;
            Name = name;
        }

        public bool InPool => Ship == null;

        public override string ToString() => $"Cadet {Name} level {Level}";

        // an event of its service, from the sim thread; the Officers screen reads a copy on the UI thread
        public void AddRecord(string line)
        {
            lock (Record)
            {
                Record.Add(line);
                if (Record.Count > Officer.MaxRecord)
                    Record.RemoveAt(0);
            }
        }

        public string[] RecordCopy()
        {
            lock (Record)
                return Record.ToArray();
        }
    }
}

using SDUtils;
using Ship_Game.Data.Serialization;

namespace Ship_Game.Officers
{
    // a cadet of an empire: trained at its capital into the cadet pool
    [StarDataType]
    public sealed class Cadet
    {
        [StarData] public int Id;
        [StarData] public string Name;
        [StarData] public Array<string> Record = new(); // its service record, newest last

        public Cadet()
        {
        }

        public Cadet(int id, string name)
        {
            Id = id;
            Name = name;
        }

        public override string ToString() => $"Cadet {Name}";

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

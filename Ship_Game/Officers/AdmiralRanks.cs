using System.Xml.Serialization;
using SDUtils;

namespace Ship_Game.Officers
{
    // one admiral rank of Content/Officers/AdmiralRanks.xml, which a mod can replace: its name's text id
    public sealed class AdmiralRank
    {
        [XmlAttribute] public int NameId;
        [XmlAttribute] public float Xp;
        [XmlAttribute] public int Cap;
        public string Name => Localizer.Token(NameId);
    }

    // the admiral ranks in order, the first at the start (a promoted cadet's too)
    [XmlRoot("AdmiralRanks")]
    public sealed class AdmiralRankFile
    {
        [XmlAttribute] public int TwoPerkRanks = 3;
        [XmlElement("Rank")] public AdmiralRank[] Ranks = Empty<AdmiralRank>.Array;
        public const string File = "Officers/AdmiralRanks.xml";
    }
}

using System.Xml.Serialization;
using SDUtils;

namespace Ship_Game.Officers
{
    // one admiral rank of Content/Officers/AdmiralRanks.xml, which a mod can replace: its name's text id, the
    // experience an admiral needs for it, and how many of an empire's admirals may hold it (0: no cap)
    public sealed class AdmiralRank
    {
        [XmlAttribute] public int NameId;
        [XmlAttribute] public float Xp;
        [XmlAttribute] public int Cap;
        public string Name => Localizer.Token(NameId);
    }

    // the admiral ranks in order, the first at the start (a promoted cadet's too); an admiral chooses two perks at each
    // of the last TwoPerkRanks ranks, one below them
    [XmlRoot("AdmiralRanks")]
    public sealed class AdmiralRankFile
    {
        [XmlAttribute] public int TwoPerkRanks = 3;
        [XmlElement("Rank")] public AdmiralRank[] Ranks = Empty<AdmiralRank>.Array;
        public const string File = "Officers/AdmiralRanks.xml";
    }
}

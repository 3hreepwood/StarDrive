using System;
using Ship_Game.Data.Serialization;

namespace Ship_Game.Officers
{
    /// <summary>
    /// A line of an officer's service record: the star date, a GameText id and its arguments, saved as they are and made
    /// into a sentence in the player's language when shown. An argument made with Perk, Text, Rank, CadetRank or Flank is
    /// looked up at that time too.
    /// </summary>
    [StarDataType]
    public sealed class RecordLine
    {
        [StarData] public float StarDate;
        [StarData] public int TextId;
        [StarData] public string[] Args;

        const char Tag = '\u0001';

        public RecordLine() { }

        public RecordLine(float starDate, GameText text, string[] args)
        {
            StarDate = starDate;
            TextId = (int)text;
            Args = args;
        }

        public static string Perk(string perkId) => $"{Tag}perk:{perkId}";
        public static string Text(GameText text) => $"{Tag}text:{(int)text}";
        public static string Rank(int rank) => $"{Tag}rank:{rank}";
        public static string CadetRank(int level) => $"{Tag}cadetrank:{level}";
        public static string Flank(Fleets.FleetFlank flank) => $"{Tag}flank:{(int)flank}";
        public static string Token(string nameId) => $"{Tag}token:{nameId}";
        public static string Nickname(int textId, string system) => $"{Tag}nick:{textId}:{system}";

        // the line with its star date, as the Officers screen shows it
        public string Sentence() => $"{StarDate:0.0}  {Words()}";

        public string Words()
        {
            var args = new object[Args?.Length ?? 0];
            for (int i = 0; i < args.Length; ++i)
                args[i] = Resolve(Args[i]);
            string format = Localizer.Token((GameText)TextId);
            try { return string.Format(format, args); }
            catch (FormatException) { return format; }
        }

        static string Resolve(string arg)
        {
            if (arg == null || arg.Length == 0 || arg[0] != Tag)
                return arg ?? "";
            int colon = arg.IndexOf(':');
            string kind = arg.Substring(1, colon - 1), value = arg.Substring(colon + 1);
            int.TryParse(value, out int number);
            if (kind == "nick" && value.IndexOf(':') is int split and > 0)
                return string.Format(Localizer.Token(int.Parse(value.Substring(0, split))), value.Substring(split + 1));
            return kind switch
            {
                "token" => Localizer.Token(value),
                "perk" => AdmiralPerks.Find(value)?.Name ?? value,
                "text" => Localizer.Token((GameText)number),
                "rank" => EmpireOfficers.RankName(number),
                "cadetrank" => EmpireOfficers.CadetRankName(number),
                "flank" => EmpireOfficers.FlankName((Fleets.FleetFlank)number),
                _ => value,
            };
        }

        public override string ToString() => Sentence();
    }
}

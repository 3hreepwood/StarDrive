using System;
using SDUtils;

namespace Ship_Game.Officers
{
    /// <summary>
    /// An admiral or cadet an exploration event's outcome grants: &lt;GrantOfficer&gt; in the outcome, beside the
    /// artifacts, techs and ships an outcome grants. Every part but Type is optional.
    /// </summary>
    public sealed class OfficerGrant
    {
        public string Type = "Admiral"; // Admiral or Cadet
        public string Name; // a famous officer
        public int Rank; // its admiral rank, or its cadet rank for a cadet
        public string Temperament; // Bold, Cautious or Methodical
        public Array<string> Traits = new(); // perk ids it knows as traits, working at TraitStrength once an admiral
        public string Race; // another race's ShipType

        public bool IsCadet => string.Equals(Type, "Cadet", StringComparison.OrdinalIgnoreCase);
    }

    public sealed partial class EmpireOfficers
    {
        // an event granted an officer to the empire that triggered it, the player's or the AI's: an admiral into its pool
        public static string Grant(Empire empire, OfficerGrant grant, string fromTitle)
        {
            string from = Localizer.Token(fromTitle);
            if (grant == null || empire == null || !Serve(empire))
                return null;
            EmpireOfficers officers = Of(empire);
            string race = grant.Race.NotEmpty() ? grant.Race : null;
            string name = grant.Name.NotEmpty() ? grant.Name : officers.NewName(empire, race ?? empire.data.Traits.ShipType);
            Temperament temperament = Enum.TryParse(grant.Temperament, ignoreCase: true, out Temperament t) && t != Temperament.None
                                    ? t : Temperaments.Draw(empire);
            var record = new RecordLine(empire.Universe.StarDate, GameText.RecJoinedFrom, new[] { RecordLine.Token(fromTitle) });
            if (grant.IsCadet)
            {
                var cadet = new Cadet(0, name, temperament) { Race = race };
                cadet.Level = Math.Clamp(grant.Rank, 1, CadetRankCount);
                cadet.Experience = CadetLevelXp(cadet.Level);
                foreach (string perk in grant.Traits)
                    if (AdmiralPerks.Find(perk) != null)
                        Trait.Learn(cadet.Traits, perk, from);
                cadet.AddRecord(record);
                OnSimThread(empire, () =>
                {
                    cadet.Id = officers.NextId++;
                    officers.Cadets.Add(cadet);
                    Note(empire, $"cadet {name} joined from {from}");
                    Notify(empire, null, string.Format(Localizer.Token(GameText.CadetJoinedNotify), name));
                    officers.Changed = true; // placed on the next step
                });
            }
            else
            {
                var admiral = new Officer(0, name) { Temperament = temperament, Race = race };
                int rank = Math.Clamp(grant.Rank, 1, MaxRank);
                while (rank > 1 && !officers.RoomAtRank(rank)) // the rare top ranks keep their caps
                    --rank;
                admiral.Rank = rank;
                admiral.Experience = RankXp(rank);
                foreach (string perk in grant.Traits)
                    if (AdmiralPerks.Find(perk) != null)
                        Trait.Learn(admiral.Traits, perk, from);
                admiral.AddRecord(record);
                OnSimThread(empire, () =>
                {
                    admiral.Id = officers.NextId++;
                    officers.All.Add(admiral);
                    Note(empire, $"{name} joined from {from}");
                    Notify(empire, null, string.Format(Localizer.Token(GameText.AdmiralJoinedNotify), name));
                    officers.Changed = true; // given out on the next step
                });
            }
            return name;
        }

        // now on the sim thread, or queued to it from the UI thread
        static void OnSimThread(Empire empire, Action action)
        {
            if (empire.Universe.Screen is { IsOnSimThread: false } screen)
                screen.RunOnSimThread(action);
            else
                action();
        }
    }
}

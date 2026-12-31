using SDUtils;

namespace Ship_Game.Officers
{
    // an officer's description in two sentences, from text pieces: its temperament and the branch of the perks it picked
    // most, with one or two of their names; then its record (fleets led, battles, enemy ships destroyed, flagships lost,
    // times captured). A cadet gets one sentence, from its temperament. The Officers screen and the rank-up popup make
    // it again only when one of these changes (Key)
    public static class OfficerDescription
    {
        public static (Temperament, int, int, int, int, int, int) Key(Officer a)
            => (a.Temperament, a.Perks.Count, a.FleetsLed, a.Battles, a.ShipsDestroyed, a.FlagshipsLost, a.TimesCaptured);

        public static string Of(Officer a) => FirstSentence(a) + " " + RecordSentence(a);

        static string Commander(Temperament t) => Localizer.Token(t switch
        {
            Temperament.Bold => GameText.OfficerDescBold,
            Temperament.Cautious => GameText.OfficerDescCautious,
            Temperament.Methodical => GameText.OfficerDescMethodical,
            _ => GameText.OfficerDescCommander,
        });

        static string BranchName(PerkBranch b) => Localizer.Token(b switch
        {
            PerkBranch.Tactical => GameText.PerkBranchTactical,
            PerkBranch.Defensive => GameText.PerkBranchDefensive,
            _ => GameText.OfficerCommand,
        });

        // the branch picked most (a tie goes to the temperament's branch, else the first) and its latest one or two perks
        static string FirstSentence(Officer a)
        {
            var counts = new int[3];
            foreach (string id in a.Perks)
                if (AdmiralPerks.Find(id) is { } perk)
                    ++counts[(int)perk.Branch];
            int best = -1;
            int natural = (int)Temperaments.BranchOf(a.Temperament);
            for (int b = 0; b < 3; ++b)
                if (counts[b] > 0 && (best < 0 || counts[b] > counts[best] || counts[b] == counts[best] && b == natural))
                    best = b;
            string commander = Commander(a.Temperament);
            if (best < 0)
                return string.Format(Localizer.Token(GameText.OfficerDescNoPerk), commander);

            var names = new Array<string>();
            for (int i = a.Perks.Count - 1; i >= 0 && names.Count < 2; --i) // the latest first
                if (AdmiralPerks.Find(a.Perks[i]) is { } perk && (int)perk.Branch == best)
                    names.Add(perk.Name);
            string branch = BranchName((PerkBranch)best);
            return names.Count > 1
                ? string.Format(Localizer.Token(GameText.OfficerDescFavoursTwo), commander, branch, names[0], names[1])
                : string.Format(Localizer.Token(GameText.OfficerDescFavoursOne), commander, branch, names[0]);
        }

        static string RecordSentence(Officer a)
        {
            if (a.Battles == 0 && a.ShipsDestroyed == 0 && a.FlagshipsLost == 0 && a.TimesCaptured == 0)
                return string.Format(Localizer.Token(GameText.OfficerDescNoRecord), a.FleetsLed);
            return string.Format(Localizer.Token(GameText.OfficerDescRecord), a.FleetsLed, a.Battles, a.ShipsDestroyed, a.FlagshipsLost, a.TimesCaptured);
        }

        // its temperament, and the admirals it learned traits from: "... Trained under Adm. Jones, Adm. Smith."
        public static string Of(Cadet c)
        {
            string text = Localizer.Token(c.Temperament switch
            {
                Temperament.Bold => GameText.CadetDescBold,
                Temperament.Cautious => GameText.CadetDescCautious,
                Temperament.Methodical => GameText.CadetDescMethodical,
                _ => GameText.CadetDescPlain,
            });
            var teachers = new Array<string>();
            foreach (Trait trait in c.TraitsCopy())
                if (!teachers.Contains(trait.From))
                    teachers.Add(trait.From);
            return teachers.IsEmpty ? text : text + " " + string.Format(Localizer.Token(GameText.OfficerDescTrainedUnder), string.Join(", Adm. ", teachers));
        }
    }
}

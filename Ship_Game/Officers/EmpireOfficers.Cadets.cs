using System;
using SDUtils;
using Ship_Game.Data.Serialization;

namespace Ship_Game.Officers
{
    // cadets: the capital trains them into the cadet pool, at the base rate of Globals, faster with the techs' and the
    // buildings' Cadet Training Bonus. The same rules for the player and the AI
    public sealed partial class EmpireOfficers
    {
        [StarData] public readonly Array<Cadet> Cadets = new();
        // the progress to the next cadet, 1 = one trained; a save from before cadets starts at 0
        [StarData] float CadetProgress;

        static GamePlayGlobals G => GlobalStats.Defaults;

        // the cadets waiting in the pool
        public int CadetsInPool => Cadets.Count;

        // the techs' and the buildings' bonus to one of the cadet rates; a capital-only building counts only on the
        // capital. Once a turn, over the empire's buildings
        static float BuildingBonus(Empire empire, Func<Building, float> bonus)
        {
            float total = 0f;
            var planets = empire.GetPlanets();
            for (int i = 0; i < planets.Count; ++i)
            {
                Planet planet = planets[i];
                foreach (Building b in planet.Buildings)
                    if (!b.CapitalOnly || empire.Capital == planet)
                        total += bonus(b);
            }
            return total;
        }

        public static float TrainingBonus(Empire empire) => empire.data.CadetTrainingBonus + BuildingBonus(empire, b => b.CadetTrainingBonus);
        public static float ExperienceBonus(Empire empire) => empire.data.CadetExperienceBonus + BuildingBonus(empire, b => b.CadetExperienceBonus);

        // the share of a cadet the capital trains each turn
        public static float CadetsPerTurn(Empire empire)
            => (1f + TrainingBonus(empire)) / Math.Max(1, G.CadetTrainingTurns);

        // the turns to the next cadet, 0 when none is trained (no capital, or the pool is full)
        public int TurnsToNextCadet(Empire empire)
        {
            if (empire.Capital == null || CadetsInPool >= G.MaxCadetsInPool)
                return 0;
            return Math.Max(1, (int)Math.Ceiling((1f - 0.0001f - CadetProgress) / CadetsPerTurn(empire)));
        }

        // once a turn: the capital trains, while the pool has room; no capital, no training
        void TrainCadets(Empire empire)
        {
            if (empire.Capital == null || CadetsInPool >= G.MaxCadetsInPool)
                return;
            CadetProgress += CadetsPerTurn(empire);
            if (CadetProgress < 1f - 0.0001f) // forty 1/40ths add up to a hair under 1
                return;
            CadetProgress -= 1f;
            Cadet cadet = NewCadet(empire);
            Note(empire, $"cadet {cadet.Name} trained at {empire.Capital.Name}", cadet);
            Notify(empire, null, string.Format(Localizer.Token(GameText.CadetTrainedNotify), cadet.Name));
        }

        public Cadet NewCadet(Empire empire)
        {
            var cadet = new Cadet(NextId++, NewName(empire));
            Cadets.Add(cadet);
            return cadet;
        }

        // an event of the cadet's service, for the empire's log and its record
        static void Note(Empire empire, string text, Cadet cadet)
        {
            Note(empire, text);
            cadet.AddRecord($"{empire.Universe.StarDate:0.0}  {text}");
        }
    }
}

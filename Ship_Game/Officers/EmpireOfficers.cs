using System;
using System.Collections.Generic;
using SDUtils;
using Ship_Game.Data.Serialization;
using Ship_Game.Fleets;
using Ship_Game.Ships;

namespace Ship_Game.Officers
{
    // an empire's officers, in its pool or leading its fleets; the same rules for the player and the AI
    [StarDataType]
    public sealed class EmpireOfficers
    {
        [StarData] public readonly Array<Officer> All = new();
        [StarData] int NextId = 1;

        // a fleet was formed, changed or released officers since they were last given out; true after a load
        bool Changed = true;

        // officers lead an empire's fleets under the rule, except the Remnant's, rebels' and a defeated empire's
        public static bool Serve(Empire empire)
            => empire.Universe.P.EnableOfficers && !empire.WeAreRemnants && !empire.data.IsRebelFaction && !empire.IsDefeated;

        // once a turn: every free officer to the fleet that needs one most
        public static void UpdateTurn(Empire empire)
        {
            if (Serve(empire))
                Of(empire).Assign(empire);
        }

        // every sim step, on the sim thread: the officers are given out as soon as a fleet changes, not a turn later
        public static void UpdateStep(Empire empire)
        {
            if (Serve(empire) && Of(empire) is { Changed: true } officers)
                officers.Assign(empire);
        }

        // a fleet of the empire gained a ship or let its officers go, so they are given out again
        public static void FleetChanged(Empire empire)
        {
            if (empire?.Officers is { } officers)
                officers.Changed = true;
        }

        // the empire's officers; the first time, with its first admiral
        static EmpireOfficers Of(Empire empire)
        {
            if (empire.Officers == null)
            {
                empire.Officers = new();
                empire.Officers.Recruit(empire);
            }
            return empire.Officers;
        }

        // a new admiral in the pool
        public Officer Recruit(Empire empire)
        {
            var officer = new Officer(NextId++, NewName(empire));
            All.Add(officer);
            return officer;
        }

        // a ship that fights, and so may lead a fleet with officers: a warship, carrier, bomber or support ship
        public static bool IsWarship(Ship ship) => ship.DesignRoleType is RoleType.Warship or RoleType.WarSupport;

        // a fleet that can have officers: one with a warship, which leads it while it can, and for the AI one that stays
        // together between tasks; its flagship changing, as when it goes to resupply, does not take them away
        public static bool Qualifies(Fleet fleet)
        {
            if (!fleet.Owner.isPlayer && !fleet.CountsTowardFleetCap)
                return false;
            return fleet.Ships.Any(s => s is { Active: true } && IsWarship(s));
        }

        // the fleet's admiral goes back to the pool, as when it is split, merged or disbanded
        public static void Release(Fleet fleet)
        {
            fleet.Admiral = null;
            FleetChanged(fleet.Owner);
        }

        // the highest ranked free admirals go to the strongest fleets without one
        void Assign(Empire empire)
        {
            Changed = false;
            var leading = new HashSet<Officer>();
            var needAdmiral = new Array<Fleet>();
            foreach (Fleet fleet in empire.ActiveFleets)
            {
                if (!Qualifies(fleet))
                    fleet.Admiral = null;
                else if (fleet.Admiral != null)
                    leading.Add(fleet.Admiral);
                else
                    needAdmiral.Add(fleet);
            }
            if (needAdmiral.IsEmpty)
                return;

            Officer[] free = All.Filter(o => !leading.Contains(o));
            if (free.Length == 0)
                return;

            Array.Sort(free, (a, b) => a.Rank != b.Rank ? b.Rank.CompareTo(a.Rank) : b.Experience.CompareTo(a.Experience));
            Fleet[] strongestFirst = needAdmiral.ToArray();
            float[] strength = Array.ConvertAll(strongestFirst, f => -f.GetStrength());
            Array.Sort(strength, strongestFirst);
            for (int i = 0; i < free.Length && i < strongestFirst.Length; ++i)
                strongestFirst[i].Admiral = free[i];
        }

        // the officers of an empire that joins this one come into its pool
        public static void TakeIn(Empire empire, Empire joining)
        {
            if (joining.Officers == null || !Serve(empire))
                return;

            empire.Officers ??= new();
            foreach (Officer officer in joining.Officers.All)
            {
                officer.Id = empire.Officers.NextId++;
                empire.Officers.All.Add(officer);
            }
            foreach (Fleet fleet in joining.ActiveFleets)
                Release(fleet);
            joining.Officers = null;
        }

        // the names file of the race's ship type, mod first, as spies have theirs: its officer names, else its spy names,
        // else the base game's human spy names
        public static string NameFile(Empire empire)
        {
            string shipType = empire.data.Traits.ShipType;
            foreach (string file in new[] { $"NameGenerators/officernames_{shipType}.txt", $"NameGenerators/spynames_{shipType}.txt" })
                if (ResourceManager.GetModOrVanillaFile(file) != null)
                    return file;
            return "NameGenerators/spynames_Humans.txt";
        }

        // a name from the race's names file; another officer of the empire never has it
        string NewName(Empire empire)
        {
            MarkovNameGenerator names = ResourceManager.GetNameGenerator(NameFile(empire));
            string name = names?.NextName ?? "";
            for (int i = 0; i < 10 && name.NotEmpty() && All.Any(o => o.Name == name); ++i)
                name = names.NextName;
            return name.NotEmpty() ? name : $"{empire.data.Traits.Name} {NextId}";
        }
    }
}

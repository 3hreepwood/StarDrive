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

        // officers lead an empire's fleets under the rule, except the Remnant's and rebels'
        public static bool Serve(Empire empire)
            => empire.Universe.P.EnableOfficers && !empire.WeAreRemnants && !empire.data.IsRebelFaction;

        // once a turn: the empire's first admiral, then every free officer to the fleet that needs one most
        public static void UpdateTurn(Empire empire)
        {
            if (!Serve(empire))
                return;

            if (empire.Officers == null)
            {
                empire.Officers = new();
                empire.Officers.Recruit(empire, OfficerRole.Admiral);
            }
            empire.Officers.Assign(empire);
        }

        public Officer Recruit(Empire empire, OfficerRole role)
        {
            var officer = new Officer(NextId++, NewName(empire), role);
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

        // the fleet's officers go back to the pool, as when it is split, merged or disbanded
        public static void Release(Fleet fleet)
        {
            fleet.Admiral = null;
            fleet.Captain = null;
        }

        void Assign(Empire empire)
        {
            var leading = new HashSet<Officer>();
            var needAdmiral = new Array<Fleet>();
            var needCaptain = new Array<Fleet>();
            foreach (Fleet fleet in empire.ActiveFleets)
            {
                if (!Qualifies(fleet))
                {
                    Release(fleet);
                    continue;
                }
                if (fleet.Admiral != null) leading.Add(fleet.Admiral); else needAdmiral.Add(fleet);
                if (fleet.Captain != null) leading.Add(fleet.Captain); else needCaptain.Add(fleet);
            }

            AssignBest(OfficerRole.Admiral, leading, needAdmiral, (f, o) => f.Admiral = o);
            AssignBest(OfficerRole.Captain, leading, needCaptain, (f, o) => f.Captain = o);
        }

        // the highest ranked free officers go to the strongest fleets
        void AssignBest(OfficerRole role, HashSet<Officer> leading, Array<Fleet> fleets, Action<Fleet, Officer> assign)
        {
            if (fleets.IsEmpty)
                return;

            Officer[] free = All.Filter(o => o.Role == role && !leading.Contains(o));
            if (free.Length == 0)
                return;

            Array.Sort(free, (a, b) => a.Rank != b.Rank ? b.Rank.CompareTo(a.Rank) : b.Experience.CompareTo(a.Experience));
            Fleet[] strongestFirst = fleets.ToArray();
            float[] strength = Array.ConvertAll(strongestFirst, f => -f.GetStrength());
            Array.Sort(strength, strongestFirst);
            for (int i = 0; i < free.Length && i < strongestFirst.Length; ++i)
            {
                assign(strongestFirst[i], free[i]);
                leading.Add(free[i]);
            }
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

        // a name from the race's officer names, else its spy names; another officer of the empire never has it
        string NewName(Empire empire)
        {
            MarkovNameGenerator names = ResourceManager.GetNameGenerator($"NameGenerators/officernames_{empire.data.PortraitName}.txt")
                                     ?? ResourceManager.GetRandomNames(empire);
            string name = names?.NextName ?? "";
            for (int i = 0; i < 10 && name.NotEmpty() && All.Any(o => o.Name == name); ++i)
                name = names.NextName;
            return name.NotEmpty() ? name : $"{empire.data.Traits.Name} {NextId}";
        }
    }
}

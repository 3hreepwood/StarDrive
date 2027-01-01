using System;
using SDUtils;
using Ship_Game.Data.Serialization;
using Ship_Game.Fleets;
using Ship_Game.Ships;

namespace Ship_Game.Officers
{
    // cadets: the capital trains them into the cadet pool; one per flank of a fleet brings the fleet admiral's perks to
    // that flank; at cadet level 5 one becomes an admiral. The same rules for the player and the AI, but the AI gives
    // out its own cadets and the player's wait in the pool for the player
    public sealed partial class EmpireOfficers
    {
        [StarData] public readonly Array<Cadet> Cadets = new();
        // the progress to the next cadet, 1 = one trained; a save from before cadets starts at 0
        [StarData] internal float CadetProgress;

        // the cadet ranks of the file, Cadet to Captain in the base game; at least one
        static CadetRank[] Ranks => ResourceManager.CadetRanks.Ranks;
        public static int CadetRankCount => Math.Max(1, Ranks.Length);

        // the name of a cadet rank, 1 the first
        public static string CadetRankName(int level) => level >= 1 && level <= Ranks.Length ? Ranks[level - 1].Name : $"{level}";

        // the experience a cadet becomes a rank 1 admiral (Commodore) at, in the last cadet rank
        public static float PromotionXp => ResourceManager.CadetRanks.PromotionXp;

        public static bool ReadyForPromotion(Cadet cadet) => cadet.Level >= CadetRankCount && cadet.Experience >= PromotionXp;

        static OfficerSettings G => ResourceManager.OfficerSettings;

        // the cadets waiting in the pool
        public int CadetsInPool
        {
            get
            {
                int count = 0;
                for (int i = 0; i < Cadets.Count; ++i)
                    if (Cadets[i].InPool)
                        ++count;
                return count;
            }
        }

        // the admirals an empire may have: one per fleet it can have, the player's fleet keys or the AI's kept fleets
        public static int AdmiralLimit(Empire empire)
            => empire.isPlayer ? Empire.LastFleetKey : Math.Max(1, empire.KeptFleetCap());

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

        // the two bonuses as of the start of this turn; not saved
        float TurnTrainingBonus, TurnXpBonus;
        bool TurnBonusesKnown;

        void WorkOutTurnBonuses(Empire empire)
        {
            TurnTrainingBonus = TrainingBonus(empire);
            TurnXpBonus = ExperienceBonus(empire);
            TurnBonusesKnown = true;
        }

        float CadetXpBonus(Empire empire)
        {
            if (!TurnBonusesKnown)
                WorkOutTurnBonuses(empire);
            return TurnXpBonus;
        }

        // the share of a cadet the capital trains this turn
        public float CadetsThisTurn(Empire empire)
        {
            if (!TurnBonusesKnown)
                WorkOutTurnBonuses(empire);
            return (1f + TurnTrainingBonus) / Math.Max(1, G.CadetTrainingTurns);
        }

        // the turns to the next cadet, 0 when none is trained (no capital, or the pool is full)
        public int TurnsToNextCadet(Empire empire)
        {
            if (empire.Capital == null || CadetsInPool >= G.MaxCadetsInPool)
                return 0;
            return Math.Max(1, (int)Math.Ceiling((1f - 0.0001f - CadetProgress) / CadetsThisTurn(empire)));
        }

        // once a turn: the capital trains, while the pool has room; no capital, no training
        void TrainCadets(Empire empire)
        {
            if (empire.Capital == null || CadetsInPool >= G.MaxCadetsInPool)
                return;
            CadetProgress += CadetsThisTurn(empire);
            if (CadetProgress < 1f - 0.0001f) // forty 1/40ths add up to a hair under 1
                return;
            CadetProgress -= 1f;
            Cadet cadet = NewCadet(empire);
            Note(empire, $"cadet {cadet.Name} ({cadet.Temperament}) trained at {empire.Capital.Name}", cadet);
            Notify(empire, null, string.Format(Localizer.Token(GameText.CadetTrainedNotify), cadet.Name, TemperamentName(cadet.Temperament)));
        }

        public Cadet NewCadet(Empire empire)
        {
            var cadet = new Cadet(NextId++, NewName(empire), Temperaments.Draw(empire));
            Cadets.Add(cadet);
            return cadet;
        }

        public static string TemperamentName(Temperament t) => Localizer.Token(t switch
        {
            Temperament.Cautious => GameText.TemperamentCautious,
            Temperament.Methodical => GameText.TemperamentMethodical,
            _ => GameText.TemperamentBold,
        });

        public static string FlankName(FleetFlank flank) => Localizer.Token(flank switch
        {
            FleetFlank.Left => GameText.FlankLeft,
            FleetFlank.Right => GameText.FlankRight,
            FleetFlank.Screen => GameText.FlankScreen,
            FleetFlank.Rear => GameText.FlankRear,
            _ => GameText.FlankCenter,
        });

        // an event of the cadet's service, for the empire's log and its record
        static void Note(Empire empire, string text, Cadet cadet)
        {
            Note(empire, text);
            cadet.AddRecord($"{empire.Universe.StarDate:0.0}  {text}");
        }

        // the experience a cadet needs for a cadet rank, 1 the first
        public static float CadetLevelXp(int level) => level >= 1 && level <= Ranks.Length ? Ranks[level - 1].Xp : PromotionXp;

        // a cadet gains experience, faster with the techs' and buildings' Cadet Experience Bonus; its ranks follow, and
        // past the last one it becomes an admiral when there is room for one
        public static void AddCadetXp(Empire empire, Cadet cadet, float xp)
        {
            if (xp <= 0f || empire.Officers is not { } officers)
                return;
            cadet.Experience += xp * (1f + officers.CadetXpBonus(empire));
            while (cadet.Level < CadetRankCount && cadet.Experience >= CadetLevelXp(cadet.Level + 1))
            {
                ++cadet.Level;
                Note(empire, $"cadet {cadet.Name} becomes {CadetRankName(cadet.Level)}", cadet);
            }
            if (ReadyForPromotion(cadet))
                officers.Promote(empire, cadet);
        }

        // the cadets past their last rank become admirals while the empire has room for more
        internal void PromoteCadets(Empire empire)
        {
            for (int i = Cadets.Count - 1; i >= 0; --i)
                if (ReadyForPromotion(Cadets[i]))
                    Promote(empire, Cadets[i]);
        }

        // the cadet joins the admiral pool as a rank 1 admiral with its name, temperament, record and traits; false when the
        // empire has as many admirals as fleets it can have, its admirals held prisoner not counted
        bool Promote(Empire empire, Cadet cadet)
        {
            if (All.Count - Prisoners >= AdmiralLimit(empire) || !Cadets.ContainsRef(cadet))
                return false;
            Fleet fleet = cadet.Fleet;
            Cadets.Remove(cadet);
            var admiral = new Officer(cadet.Id, cadet.Name) { Temperament = cadet.Temperament, Race = cadet.Race };
            foreach (string line in cadet.RecordCopy())
                admiral.AddRecord(line);
            admiral.Traits.AddRange(cadet.TraitsCopy()); // its traits work from now on
            admiral.TrainedUnder = fleet?.Admiral?.Name ?? (admiral.Traits.Count > 0 ? admiral.Traits[0].From : null);
            All.Add(admiral);
            Note(empire, $"cadet {cadet.Name} promoted to admiral", admiral);
            Notify(empire, fleet, string.Format(Localizer.Token(GameText.CadetPromotedNotify), cadet.Name), promoted: admiral);
            Changed = true; // the new admiral may lead a fleet, and its old flank loses the perks
            return true;
        }

        // the flanks of the fleet with a cadet aboard, as bits; a cadet on a ship in no flank yet counts in the
        // flagship's flank
        static int CadetFlanksOf(Fleet fleet, FleetFlank flagship)
        {
            if (fleet.Owner?.Officers is not { } officers)
                return 0;
            int flanks = 0;
            foreach (Cadet cadet in officers.Cadets)
                if (cadet.Fleet == fleet && cadet.Ship?.Fleet == fleet)
                    flanks |= FlankBit(EffectiveFlank(fleet, cadet.Ship, flagship));
            return flanks;
        }

        static FleetFlank EffectiveFlank(Fleet fleet, Ship ship, FleetFlank flagship)
        {
            FleetFlank flank = fleet.FlankOf(ship);
            return flank == FleetFlank.None ? flagship : flank;
        }

        static FleetFlank FlagshipFlank(Fleet fleet) => fleet.FlankOf(fleet.AdmiralShip ?? fleet.CommandShip);

        // the cadet aboard a ship of this flank of the fleet, null when none
        public Cadet CadetOf(Fleet fleet, FleetFlank flank)
        {
            FleetFlank flagship = FlagshipFlank(fleet);
            foreach (Cadet cadet in Cadets)
                if (cadet.Fleet == fleet && cadet.Ship?.Fleet == fleet && EffectiveFlank(fleet, cadet.Ship, flagship) == flank)
                    return cadet;
            return null;
        }

        // the ship a cadet boards in a flank: its largest active ship
        static Ship BestShipOf(Fleet fleet, FleetFlank flank)
        {
            Ship best = null;
            foreach (Ship ship in fleet.ShipsOf(flank))
                if (ship is { Active: true } && ship.Fleet == fleet && (best == null || ship.SurfaceArea > best.SurfaceArea))
                    best = ship;
            return best;
        }

        // a cadet of the pool, or of another flank, boards a ship of this flank of one of the empire's fleets; one cadet
        // per flank. Placed by the player (byPlayer) it is locked there; placed automatically it is not. False when the
        // flank has no ship or has a cadet already
        public static bool AssignCadet(Empire empire, Cadet cadet, Fleet fleet, FleetFlank flank, bool byPlayer = false)
        {
            if (empire.Officers is not { } officers || !officers.Cadets.ContainsRef(cadet) || fleet?.Owner != empire
                || flank == FleetFlank.None || BestShipOf(fleet, flank) is not { } ship)
                return false;
            Cadet there = officers.CadetOf(fleet, flank);
            if (there != null && there != cadet)
                return false;
            cadet.Locked = byPlayer;
            cadet.Held = false;
            if (there == cadet)
                return true;
            Fleet from = cadet.Fleet;
            cadet.Ship = ship;
            cadet.Fleet = fleet;
            Note(empire, $"cadet {cadet.Name} to the {flank} flank of {fleet.Name}, aboard {ship.Name}{(byPlayer ? ", locked by you" : "")}", cadet);
            if (from != null && from != fleet)
                RefreshBonus(from);
            RefreshBonus(fleet);
            FleetChanged(empire);
            return true;
        }

        // the cadet leaves its ship for the cadet pool; sent by the player (byPlayer) it is held there, so the automatic
        // placement leaves it until the player places it or returns it to duty
        public static bool CadetToPool(Empire empire, Cadet cadet, string why = "sent to the pool", bool byPlayer = false)
        {
            if (empire.Officers is not { } officers || !officers.Cadets.ContainsRef(cadet) || cadet.InPool && (!byPlayer || cadet.Held))
                return false;
            Fleet fleet = cadet.Fleet;
            cadet.Ship = null;
            cadet.Fleet = null;
            cadet.Locked = false;
            cadet.Held = byPlayer;
            Note(empire, $"cadet {cadet.Name} {why} -> the cadet pool", cadet);
            if (fleet != null)
                RefreshBonus(fleet);
            FleetChanged(empire);
            return true;
        }

        // the player locks or unlocks a cadet aboard a ship; a locked one is never moved by the automatic placement
        public static bool SetCadetLocked(Empire empire, Cadet cadet, bool locked)
        {
            if (cadet.InPool || empire.Officers is not { } officers || !officers.Cadets.ContainsRef(cadet))
                return false;
            cadet.Locked = locked;
            Note(empire, $"cadet {cadet.Name} {(locked ? "locked" : "unlocked")} by you", cadet);
            return true;
        }

        // the player lets a cadet held in the pool be placed automatically again
        public static bool ReturnCadetToDuty(Empire empire, Cadet cadet)
        {
            if (!cadet.Held || empire.Officers is not { } officers || !officers.Cadets.ContainsRef(cadet))
                return false;
            cadet.Held = false;
            Note(empire, $"cadet {cadet.Name} back on duty", cadet);
            FleetChanged(empire);
            return true;
        }

        // when the fleets change: a cadet whose ship was destroyed, captured or left a derelict is lost or returns to the
        // pool (CadetLossChance); one whose ship left its fleet returns to the pool; two in one flank after a rearrange:
        // the second moves to a flank of the fleet with none, else returns to the pool
        void CheckCadets(Empire empire)
        {
            for (int i = Cadets.Count - 1; i >= 0; --i)
            {
                Cadet cadet = Cadets[i];
                if (cadet.Ship is not { } ship)
                {
                    cadet.Fleet = null; // a ship gone in a save
                    continue;
                }
                bool lost = !ship.Active || ship.IsDeadOrDying || ship.Loyalty != empire;
                if (lost)
                {
                    string how = Localizer.Token(ship.Loyalty != empire ? GameText.FlagshipCaptured
                                                 : ship.RolledADerelict ? GameText.FlagshipBecameDerelict : GameText.FlagshipDestroyed);
                    Fleet fleet = cadet.Fleet;
                    if (empire.Random.Float() < G.CadetLossChance)
                    {
                        Cadets.RemoveAt(i);
                        Note(empire, $"cadet {cadet.Name} lost: {ship.Name} {how}", cadet);
                        Notify(empire, fleet, string.Format(Localizer.Token(GameText.CadetLostNotify), cadet.Name, ship.Name, how));
                    }
                    else
                    {
                        cadet.Ship = null;
                        cadet.Fleet = null;
                        cadet.Locked = false;
                        Note(empire, $"cadet {cadet.Name} survives: {ship.Name} {how} -> the cadet pool", cadet);
                        Notify(empire, fleet, string.Format(Localizer.Token(GameText.CadetReturnedNotify), cadet.Name, ship.Name, how));
                    }
                    if (fleet != null)
                        RefreshBonus(fleet);
                }
                else if (cadet.Fleet == null || ship.Fleet != cadet.Fleet)
                {
                    Fleet fleet = cadet.Fleet;
                    cadet.Ship = null;
                    cadet.Fleet = null;
                    cadet.Locked = false;
                    Note(empire, $"cadet {cadet.Name}: {ship.Name} left {fleet?.Name ?? "its fleet"} -> the cadet pool", cadet);
                    Notify(empire, fleet, string.Format(Localizer.Token(GameText.CadetToPoolNotify), cadet.Name, ship.Name, fleet?.Name ?? ""));
                    if (fleet != null)
                        RefreshBonus(fleet);
                }
            }
            SpreadCadets(empire);
        }

        // after a rearrange, one cadet per flank: a second in a flank moves to a flank of the fleet with none, aboard its
        // largest ship, else returns to the pool
        void SpreadCadets(Empire empire)
        {
            foreach (Fleet fleet in empire.ActiveFleets)
            {
                int taken = 0;
                FleetFlank flagship = FlagshipFlank(fleet);
                Cadet[] cadets = Cadets.ToArray();
                Array.Sort(cadets, (a, b) => b.Locked.CompareTo(a.Locked)); // the player's locked cadets keep their flanks first
                foreach (Cadet cadet in cadets)
                {
                    if (cadet.Fleet != fleet || cadet.Ship == null)
                        continue;
                    int bit = FlankBit(EffectiveFlank(fleet, cadet.Ship, flagship));
                    if ((taken & bit) == 0)
                    {
                        taken |= bit;
                        continue;
                    }
                    FleetFlank free = FleetFlank.None;
                    foreach (FleetFlank flank in AllFlanks)
                    {
                        if ((taken & FlankBit(flank)) == 0 && BestShipOf(fleet, flank) != null
                            && !HasCadetElsewhere(fleet, flank, flagship))
                        {
                            free = flank;
                            break;
                        }
                    }
                    if (free != FleetFlank.None)
                    {
                        cadet.Ship = BestShipOf(fleet, free);
                        taken |= FlankBit(free);
                        Note(empire, $"cadet {cadet.Name} moves to the {free} flank of {fleet.Name}, aboard {cadet.Ship.Name}", cadet);
                        Notify(empire, fleet, string.Format(Localizer.Token(GameText.CadetMovedNotify), cadet.Name, FlankName(free), fleet.Name));
                    }
                    else
                    {
                        cadet.Ship = null;
                        cadet.Fleet = null;
                        cadet.Locked = false;
                        Note(empire, $"cadet {cadet.Name}: every flank of {fleet.Name} has a cadet -> the cadet pool", cadet);
                        Notify(empire, fleet, string.Format(Localizer.Token(GameText.CadetNoFlankNotify), cadet.Name, fleet.Name));
                    }
                    RefreshBonus(fleet);
                }
            }
        }

        // a cadet of the fleet, not yet looked at, is in that flank
        bool HasCadetElsewhere(Fleet fleet, FleetFlank flank, FleetFlank flagship)
        {
            foreach (Cadet c in Cadets)
                if (c.Fleet == fleet && c.Ship != null && EffectiveFlank(fleet, c.Ship, flagship) == flank)
                    return true;
            return false;
        }

        public static readonly FleetFlank[] AllFlanks = { FleetFlank.Center, FleetFlank.Left, FleetFlank.Right, FleetFlank.Screen, FleetFlank.Rear };

        // the cadets of the fleet gain their share of the kill experience of their flanks' ships (by FleetFlank)
        public static void AddCadetKillXp(Fleet fleet, Span<float> flankXp)
        {
            if (fleet.Owner?.Officers is not { } officers)
                return;
            for (int i = officers.Cadets.Count - 1; i >= 0 && i < officers.Cadets.Count; --i)
            {
                Cadet cadet = officers.Cadets[i];
                if (cadet.Fleet == fleet && cadet.Ship?.Fleet == fleet)
                {
                    float xp = flankXp[(int)cadet.Ship.OfficerFlank] * G.CadetKillXpShare;
                    if (xp > 0f)
                        AddCadetXp(fleet.Owner, cadet, xp);
                }
            }
        }

        // the fleet left a battle it fought for a while: the cadets of the flanks that fought in it gain CadetBattleXp
        public static void CadetFlanksLeftBattle(Fleet fleet, int flanksFought)
        {
            if (fleet.Owner?.Officers is not { } officers)
                return;
            for (int i = officers.Cadets.Count - 1; i >= 0 && i < officers.Cadets.Count; --i)
            {
                Cadet cadet = officers.Cadets[i];
                if (cadet.Fleet == fleet && cadet.Ship?.Fleet == fleet && (flanksFought & FlankBit(cadet.Ship.OfficerFlank)) != 0)
                    AddCadetXp(fleet.Owner, cadet, G.CadetBattleXp);
            }
        }

        // the cadets of the pool that the automatic placement gives out: all but those the player holds there
        int CadetsToGiveOut
        {
            get
            {
                int count = 0;
                for (int i = 0; i < Cadets.Count; ++i)
                    if (Cadets[i].InPool && !Cadets[i].Held)
                        ++count;
                return count;
            }
        }

        // the automatic placement, once a turn, the same for the player and the AI: the cadets of the pool, but for those
        // the player holds there, to the flanks the admirals' perks do not reach yet, of the fleets with an admiral, the
        // most important fleet and its largest flank first; a cadet placed by hand stays where the player put it
        void GiveOutCadets(Empire empire)
        {
            if (CadetsToGiveOut == 0)
                return;
            var fleets = new Array<Fleet>();
            foreach (Fleet fleet in empire.ActiveFleets)
                if (fleet.Admiral != null)
                    fleets.Add(fleet);
            fleets.Sort((a, b) => b.OfficerImportance.CompareTo(a.OfficerImportance));
            foreach (Fleet fleet in fleets)
            {
                RefreshBonus(fleet);
                while (CadetsToGiveOut > 0)
                {
                    FleetFlank best = FleetFlank.None;
                    int bestShips = 0;
                    foreach (FleetFlank flank in AllFlanks)
                    {
                        int ships = fleet.ShipsOf(flank).Count;
                        if ((fleet.ReachedFlanks & FlankBit(flank)) == 0 && CadetOf(fleet, flank) == null
                            && ships > bestShips && BestShipOf(fleet, flank) != null)
                        {
                            best = flank;
                            bestShips = ships;
                        }
                    }
                    if (best == FleetFlank.None)
                        break;
                    Cadet cadet = Cadets.Find(c => c.InPool && !c.Held);
                    if (!AssignCadet(empire, cadet, fleet, best))
                        break;
                }
            }
        }
    }
}

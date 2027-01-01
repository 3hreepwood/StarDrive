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
    public sealed partial class EmpireOfficers
    {
        [StarData] public readonly Array<Officer> All = new();
        [StarData] int NextId = 1;

        // a fleet was formed, changed or released officers since they were last given out; true after a load
        bool Changed = true;

        // the star date the first away admiral is back, 0 when none is away; worked out when the admirals are given out
        float NextReturn;

        // officers lead the fleets of the major empires under the rule: not pirates', minor factions', the Remnant's,
        // rebels' or a defeated empire's
        public static bool Serve(Empire empire)
            => empire.Universe.P.EnableOfficers && !empire.IsFaction && !empire.WeAreRemnants && !empire.data.IsRebelFaction
               && !empire.IsDefeated;

        // once a turn: the capital trains cadets, cadets past their last rank become admirals, the cadets of the pool are placed,
        // and every free officer goes to the fleet that needs one most
        public static void UpdateTurn(Empire empire)
        {
            if (!Serve(empire))
                return;
            EmpireOfficers officers = Of(empire);
            officers.WorkOutTurnBonuses(empire);
            officers.FreePrisoners(empire);
            officers.TrainCadets(empire);
            officers.PromoteCadets(empire);
            officers.Assign(empire);
            officers.GiveOutCadets(empire); // the player's too, but for those the player placed or holds
        }

        // every sim step, on the sim thread: the officers are given out again after a fleet changed, at most once every
        // AssignIntervalSeconds of game time, and at once when a flagship is lost or an away admiral is back
        public static void UpdateStep(Empire empire, float elapsedSeconds)
        {
            if (!Serve(empire) || Of(empire) is not { } officers)
                return;
            officers.AssignCooldown -= elapsedSeconds;
            if (officers.Changed && (officers.AssignNow || officers.AssignCooldown <= 0f)
                || officers.NextReturn > 0f && empire.Universe.StarDate >= officers.NextReturn)
                officers.Assign(empire);
        }

        const float AssignIntervalSeconds = 1f;
        float AssignCooldown;
        bool AssignNow;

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
            var officer = new Officer(NextId++, NewName(empire)) { Temperament = Temperaments.Draw(empire) };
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

        // the fleet's admiral goes back to the pool, as when it is split or merged; one the player locked to the fleet
        // stays, unless the fleet is disbanded or replaced (evenLocked)
        // why: the reason in its record (record false: none)
        public static void Release(Fleet fleet, GameText why = GameText.ReasonReleased, bool evenLocked = false, bool record = true)
        {
            if (fleet.Admiral is { Locked: true } && !evenLocked)
                return;
            if (fleet.Admiral is { } admiral && record)
                Record(fleet.Owner, admiral, GameText.RecLeftFleet, fleet.Name, RecordLine.Text(why));
            Unseat(fleet);
            RefreshBonus(fleet);
            FleetChanged(fleet.Owner);
        }

        // the ship the fleet's admiral was aboard was destroyed, left a derelict or was captured: the admiral leaves the
        // fleet, away for AdmiralLostTurns, and the next free admiral takes the fleet on the next sim step. Captured by a
        // major empire, it is that empire's prisoner for PrisonerTurns instead; pirates, the Remnant and rebels hold none
        public static void FlagshipLost(Fleet fleet, Ship flagship)
        {
            if (fleet.Admiral is not { } admiral)
                return;
            if (fleet.Owner.Officers != null)
                fleet.Owner.Officers.AssignNow = true; // the fleet gets its next admiral on the next step
            ++admiral.FlagshipsLost; // its record
            RecordNemesis(fleet, admiral, flagship);
            Empire captor = flagship.Loyalty != fleet.Owner ? flagship.Loyalty : null;
            if (captor != null && HoldsPrisoners(captor))
            {
                TakenPrisoner(fleet, flagship, admiral, captor);
                return;
            }
            int turns = ResourceManager.OfficerSettings.AdmiralLostTurns;
            admiral.AwayUntil = fleet.Owner.Universe.StarDate + TurnsToStarDate(turns);
            GameText how = flagship.Loyalty != fleet.Owner ? GameText.FlagshipCaptured
                         : flagship.RolledADerelict ? GameText.FlagshipBecameDerelict : GameText.FlagshipDestroyed;
            Record(fleet.Owner, admiral, GameText.RecFlagshipLost, fleet.Name, flagship.Name, RecordLine.Text(how), turns.ToString());
            Notify(fleet.Owner, fleet, string.Format(Localizer.Token(GameText.AdmiralFlagshipLostNotify), fleet.Name, flagship.Name,
                                                     Localizer.Token(how), admiral.Name, turns), flagshipLost: true);
            Release(fleet, evenLocked: true, record: false);
        }

        // a major empire holds the admirals whose flagships it captures; pirates, the Remnant and rebels do not
        public static bool HoldsPrisoners(Empire captor)
            => !captor.IsFaction && !captor.data.IsFaction && !captor.WeArePirates && !captor.WeAreRemnants && !captor.data.IsRebelFaction;

        // the admiral of a captured flagship: the captor's prisoner, away PrisonerTurns; it comes back, with its rank,
        // experience and perks, when the time is up, when it escapes, or when the captor is gone
        static void TakenPrisoner(Fleet fleet, Ship flagship, Officer admiral, Empire captor)
        {
            int turns = ResourceManager.OfficerSettings.PrisonerTurns;
            admiral.AwayUntil = fleet.Owner.Universe.StarDate + TurnsToStarDate(turns);
            admiral.HeldBy = captor;
            ++admiral.TimesCaptured; // its record
            Record(fleet.Owner, admiral, GameText.RecCaptured, fleet.Name, flagship.Name, captor.data.Traits.Plural, turns.ToString());
            Notify(fleet.Owner, fleet, string.Format(Localizer.Token(GameText.AdmiralCapturedNotify), fleet.Name, flagship.Name, admiral.FullName,
                                                     captor.data.Traits.Plural, turns), flagshipLost: true);
            Release(fleet, evenLocked: true, record: false);
        }

        // the admirals held prisoner come home early, once a turn: when the captor is defeated or has merged into
        // another empire, or by an escape (PrisonerEscapeChance a turn). Their AwayUntil moves to now, so the admirals'
        // return ("is back") brings them home on this step
        void FreePrisoners(Empire empire)
        {
            float starDate = empire.Universe.StarDate;
            foreach (Officer officer in All)
            {
                if (officer.HeldBy is not { } captor || IsAvailable(officer, starDate))
                    continue;
                GameText text, line;
                if (captor.IsDefeated)
                {
                    text = GameText.AdmiralReleasedNotify;
                    line = GameText.RecFreed;
                }
                else if (empire.Random.Float() < ResourceManager.OfficerSettings.PrisonerEscapeChance)
                {
                    text = GameText.AdmiralEscapedNotify;
                    line = GameText.RecEscaped;
                }
                else
                {
                    continue;
                }
                officer.AwayUntil = starDate;
                officer.ReturnTold = true;
                Record(empire, officer, line, captor.data.Traits.Plural);
                Notify(empire, null, string.Format(Localizer.Token(text), officer.Name, captor.data.Traits.Plural));
                Changed = true;
            }
        }

        // the admirals held prisoner
        public int Prisoners
        {
            get
            {
                int count = 0;
                for (int i = 0; i < All.Count; ++i)
                    if (All[i].HeldBy != null)
                        ++count;
                return count;
            }
        }

        // a notification of one of the player's admirals; none of the AI's, and none in a universe with no screen to show it
        static void Notify(Empire empire, Fleet fleet, string message, bool flagshipLost = false, Officer openOfficersOn = null,
                           Officer promoted = null)
        {
            if (empire is not { isPlayer: true } || empire.Universe.Screen?.NotificationManager is not { } notifications)
                return;
            if (promoted != null) // a click opens the promotion popup
                notifications.AddPromotionNotification(message, fleet, promoted);
            else
                notifications.AddAdmiralNotification(message, fleet, flagshipLost, openOfficersOn);
        }

        // the admiral of the fleet moved aboard its new flagship
        public static void Boarded(Fleet fleet, Ship flagship)
        {
            Record(fleet.Owner, fleet.Admiral, GameText.RecBoarded, fleet.Name, flagship.Name);
            Notify(fleet.Owner, fleet, string.Format(Localizer.Token(GameText.AdmiralBoardsNotify), fleet.Admiral.FullName, fleet.Name, flagship.Name));
        }

        // the turns before another admiral can take the fleet from this one, 0 when it can now
        public static int SwapCooldownLeft(Officer admiral, float starDate)
        {
            float left = admiral.AssignedAt + TurnsToStarDate(ResourceManager.OfficerSettings.AdmiralSwapCooldownTurns) - starDate;
            return Math.Max(0, (int)Math.Round(left * 10f));
        }

        public const int MaxEvents = 15;
        readonly Array<string> Events = new(); // the latest officer events, newest last; not saved

        // an officer event for the debug page's log, with the star date, and for the service record of each admiral it is
        // about (a, b); from the sim thread, read by the UI thread
        public static void Note(Empire empire, string text)
        {
            if (empire?.Officers is not { } officers)
                return;
            string line = $"{empire.Universe.StarDate:0.0}  {text}";
            lock (officers.Events)
            {
                officers.Events.Add(line);
                if (officers.Events.Count > MaxEvents)
                    officers.Events.RemoveAt(0);
            }
            ++officers.Version;
        }

        // a line of the officer's service record (a text id and its arguments, shown in the player's language), and of
        // the debug page's event log
        public static void Record(Empire empire, Officer officer, GameText text, params string[] args)
        {
            if (officer == null)
                return;
            var line = new RecordLine(empire.Universe.StarDate, text, args);
            officer.AddRecord(line);
            Note(empire, $"{officer.Name}: {line.Words()}");
        }

        public static void Record(Empire empire, Cadet cadet, GameText text, params string[] args)
        {
            if (cadet == null)
                return;
            var line = new RecordLine(empire.Universe.StarDate, text, args);
            cadet.AddRecord(line);
            Note(empire, $"cadet {cadet.Name}: {line.Words()}");
        }

        // goes up at each officer event, so the Officers screen shows the admirals again only when something changed
        public volatile int Version;

        // a copy of the latest events, newest last
        public string[] RecentEvents()
        {
            lock (Events)
                return Events.ToArray();
        }

        // the player locks or unlocks the admiral of a fleet; a locked admiral is never moved automatically
        public static void SetLocked(Fleet fleet, bool locked)
        {
            if (fleet.Admiral is { } admiral)
            {
                admiral.Locked = locked;
                FleetChanged(fleet.Owner);
            }
        }

        // the player's orders from the Officers screen, run on the sim thread; each tells false when it cannot be done

        // the player gives the admiral this fleet: it leaves the fleet it led, the fleet's admiral goes to the pool, and it
        // is locked to the fleet, so the automatic assignment does not move it away again; not while away, and only to a
        // fleet of the empire that can have an admiral
        public static bool AssignToFleet(Empire empire, Officer admiral, Fleet fleet)
        {
            float starDate = empire.Universe.StarDate;
            if (fleet == null || fleet.Owner != empire || !Qualifies(fleet)
                || !IsAvailable(admiral, starDate) || !empire.Officers.All.ContainsRef(admiral))
                return false;
            if (fleet.Admiral == admiral)
            {
                admiral.Locked = true;
                FleetChanged(empire);
                return true;
            }
            if (FleetOf(empire, admiral) is { } led)
            {
                Unseat(led);
                RefreshBonus(led);
            }
            Officer before = fleet.Admiral;
            Record(empire, admiral, GameText.RecAssignedByYou, fleet.Name);
            Record(empire, before, GameText.RecReplacedBy, fleet.Name, admiral.Name);
            Unseat(fleet); // the admiral it had goes to the pool unlocked
            Seat(fleet, admiral, starDate, log: false);
            admiral.Locked = true;
            admiral.Held = false;
            RefreshBonus(fleet);
            FleetChanged(empire);
            return true;
        }

        // the player locks or unlocks the admiral to the fleet it leads; false when it leads none
        public static bool SetLocked(Empire empire, Officer admiral, bool locked)
        {
            if (FleetOf(empire, admiral) is not { } fleet)
                return false;
            SetLocked(fleet, locked);
            Record(empire, admiral, locked ? GameText.RecLockedByYou : GameText.RecUnlockedByYou, fleet.Name);
            return true;
        }

        // the player sends the admiral to the pool, and it stays there, given no fleet, until the player assigns it or
        // returns it to duty
        public static bool SendToPool(Empire empire, Officer admiral)
        {
            if (admiral.Held || !empire.Officers.All.ContainsRef(admiral))
                return false;
            admiral.Held = true;
            Fleet fleet = FleetOf(empire, admiral);
            Record(empire, admiral, GameText.RecHeldByYou);
            if (fleet != null)
                Release(fleet, evenLocked: true, record: false);
            FleetChanged(empire);
            return true;
        }

        // the player lets an admiral held in the pool lead a fleet again; it gets one as other free admirals do
        public static bool ReturnToDuty(Empire empire, Officer admiral)
        {
            if (!admiral.Held)
                return false;
            admiral.Held = false;
            Record(empire, admiral, GameText.RecBackOnDuty);
            FleetChanged(empire);
            return true;
        }

        // an admiral is back from losing a flagship
        public static bool IsAvailable(Officer admiral, float starDate) => admiral.AwayUntil <= starDate;

        // a turn is a tenth of a star date
        static float TurnsToStarDate(int turns) => turns * 0.1f;

        // how much a fleet needs a good admiral, the same rule for the player and the AI: a fleet on a task (the AI's war
        // and defense fleets) before one without, then the stronger first
        public static float Importance(Fleet fleet) => fleet.GetStrength() + (fleet.FleetTask != null ? OnTaskImportance : 0f);
        const float OnTaskImportance = 1e9f; // above any fleet's strength

        // the admiral takes the fleet, aboard its flagship, and starts the full swap cooldown
        static void Seat(Fleet fleet, Officer admiral, float starDate, bool log = true)
        {
            Officer before = fleet.Admiral;
            fleet.Admiral = admiral;
            fleet.AdmiralShip = null;
            admiral.AssignedAt = starDate;
            ++admiral.FleetsLed; // its record
            admiral.Locked = false; // a lock is to one fleet
            if (log)
            {
                Record(fleet.Owner, admiral, GameText.RecTookFleet, fleet.Name);
                Record(fleet.Owner, before, GameText.RecReplacedBy, fleet.Name, admiral.Name);
                Notify(fleet.Owner, fleet, string.Format(Localizer.Token(GameText.AdmiralTakesFleetNotify), admiral.FullName, admiral.Rank, fleet.Name));
            }
            if (fleet.CommandShip is { Active: true } flagship && flagship.Fleet == fleet && !flagship.IsDeadOrDying)
                fleet.AdmiralShip = flagship; // aboard at once; a dying flagship is not boarded
        }

        static void Unseat(Fleet fleet)
        {
            if (fleet.Admiral != null)
                fleet.Admiral.Locked = false;
            fleet.Admiral = null;
            fleet.AdmiralShip = null;
        }

        // the admiral ranks of Content/Officers/AdmiralRanks.xml (a mod's if it has one), Commodore to Legendary Admiral
        // in the base game; at least one
        static AdmiralRank[] AdmiralRankList => ResourceManager.AdmiralRanks.Ranks;
        public static int MaxRank => Math.Max(1, AdmiralRankList.Length);

        // the experience an admiral needs for a rank; rank 1 at the start
        public static float RankXp(int rank) => rank >= 2 && rank <= AdmiralRankList.Length ? AdmiralRankList[rank - 1].Xp : 0f;

        // a rank's name, 1 the first
        public static string RankName(int rank) => rank >= 1 && rank <= AdmiralRankList.Length ? AdmiralRankList[rank - 1].Name : $"{rank}";

        // how many of an empire's admirals may hold a rank, int.MaxValue for no cap
        public static int RankCap(int rank) => rank >= 1 && rank <= AdmiralRankList.Length && AdmiralRankList[rank - 1].Cap > 0 ? AdmiralRankList[rank - 1].Cap : int.MaxValue;

        // how much faster the ships of a fleet earn experience for an admiral of this rank leading it
        public static float RankBonus(Officer admiral) => admiral == null ? 0f : admiral.Rank * ResourceManager.OfficerSettings.AdmiralXpBonusPerRank;

        // the fleet's experience bonus for its admiral's rank (all its ships), and the perks' bonuses for the ships of
        // the flanks they reach: the flagship's flank and each flank with a cadet, a ship in no flank yet counting as the
        // flagship's. Worked out again only when the admiral, the rank, the perks, the flanks' arrangement or the cadets
        // changed (and the first time after a load), never each frame; each ship reached points at the fleet's one record
        public static void RefreshBonus(Fleet fleet)
        {
            Officer admiral = fleet.Admiral;
            FleetFlank flagship = FlagshipFlank(fleet);
            int cadets = CadetFlanksOf(fleet, flagship);
            int reached = admiral == null ? 0 : cadets | FlankBit(flagship);
            var key = (admiral?.Id ?? 0, admiral?.Rank ?? 0, admiral?.Perks.Count ?? 0, fleet.FlanksVersion, reached | cadets << 8);
            if (fleet.OfficerBonusKey == key)
                return;
            fleet.OfficerBonusKey = key;
            fleet.CadetFlanks = cadets;
            fleet.ReachedFlanks = reached;
            OfficerBonus bonus = AdmiralPerks.BonusOf(admiral);
            fleet.OfficerBonus = bonus;
            OfficerBonus movement = bonus?.MovementOnly(); // the movement perks reach the whole fleet
            fleet.OfficerMovementBonus = movement;
            fleet.OfficerXpBonus = RankBonus(admiral) * (bonus?.RankBonusMultiplier ?? 1f);
            for (int i = 0; i < fleet.Ships.Count; ++i)
            {
                Ship ship = fleet.Ships[i];
                FleetFlank flank = fleet.FlankOf(ship);
                ship.OfficerFlank = flank;
                ApplyBonus(ship, Reaches(fleet, flank, flagship) ? bonus : movement);
            }
        }

        public static int FlankBit(FleetFlank flank) => 1 << (int)flank;

        // the admiral's perks reach this flank of the fleet: the flagship's or one with a cadet; a ship in no flank yet
        // counts as in the flagship's. Its movement perks reach every flank (OfficerBonus.MovementOnly)
        static bool Reaches(Fleet fleet, FleetFlank flank, FleetFlank flagship)
            => (fleet.ReachedFlanks & FlankBit(flank == FleetFlank.None ? flagship : flank)) != 0;

        // a ship that joins the fleet takes the perks at once when they reach its flank
        public static void JoinedFleet(Fleet fleet, Ship ship)
        {
            FleetFlank flank = fleet.FlankOf(ship);
            ship.OfficerFlank = flank;
            ApplyBonus(ship, Reaches(fleet, flank, FlagshipFlank(fleet)) ? fleet.OfficerBonus : fleet.OfficerMovementBonus);
        }

        // a ship takes its fleet's officer bonuses, or none when it leaves; its stats are worked out again on its next
        // update only when they changed. Veteran crews give a ship its levels once in its life, so leaving and joining
        // again gives no more
        public static void ApplyBonus(Ship ship, OfficerBonus bonus)
        {
            if (ship == null)
                return;
            if (ship.OfficerBonus != bonus)
            {
                ship.OfficerBonus = bonus;
                ship.ShipStatusChanged = true; // speeds, repair, shields and weapon ranges
            }
            if (bonus is { VeteranLevels: > 0 } && !ship.VeteranCrewsGiven && ship.Active)
            {
                ship.VeteranCrewsGiven = true;
                ship.AddToShipLevel(bonus.VeteranLevels);
            }
        }

        // the fleet the admiral leads, null when in the pool
        public static Fleet FleetOf(Empire empire, Officer admiral)
        {
            foreach (Fleet fleet in empire.ActiveFleets)
                if (fleet.Admiral == admiral)
                    return fleet;
            return null;
        }

        // the perk choices waiting: the AI picks at once by its personality and the fleet's role, both perks at a rank
        // with two; the player is asked once per rank, and after PerkAutoPickTurns the same rule picks what is left
        void ChoosePerks(Empire empire, Officer admiral, float starDate)
        {
            for (int rank = AdmiralPerks.NextChoiceRank(admiral); rank != 0; rank = AdmiralPerks.NextChoiceRank(admiral))
            {
                Fleet fleet = FleetOf(empire, admiral);
                if (!empire.isPlayer)
                {
                    if (!PickByRule(empire, admiral, fleet, auto: false))
                        break;
                    continue;
                }
                int turns = ResourceManager.OfficerSettings.PerkAutoPickTurns;
                if (admiral.PerkChoiceSince <= 0f)
                {
                    admiral.PerkChoiceSince = starDate;
                    int picks = AdmiralPerks.PicksAt(rank) - AdmiralPerks.TakenAt(admiral, rank);
                    Record(empire, admiral, picks > 1 ? GameText.RecPerkChoiceTwo : GameText.RecPerkChoice, rank.ToString());
                    GameText text = picks > 1 ? GameText.AdmiralPerkChoiceTwoNotify : GameText.AdmiralPerkChoiceNotify;
                    Notify(empire, fleet, string.Format(Localizer.Token(text), admiral.FullName, rank, turns) + " " + Localizer.Token(GameText.OfficerPerksReach),
                           openOfficersOn: admiral); // a click opens the Officers screen on the admiral, to choose
                    return;
                }
                if (starDate < admiral.PerkChoiceSince + TurnsToStarDate(turns))
                    return; // still the player's to choose
                if (!PickByRule(empire, admiral, fleet, auto: true))
                    break;
            }
            admiral.PerkChoiceSince = 0f;
        }

        // the AI's pick, and the player's auto-pick: by the admiral's temperament, most of the time
        static bool PickByRule(Empire empire, Officer admiral, Fleet fleet, bool auto)
        {
            int rank = AdmiralPerks.NextChoiceRank(admiral);
            return Pick(empire, admiral, AdmiralPerks.RulePick(empire, admiral, rank), rank, fleet, auto);
        }

        // the player chooses the admiral's perk of this branch for the rank waiting; false when no choice waits, or the
        // admiral has that perk already (the other pick of a rank with two)
        public static bool PickPerk(Empire empire, Officer admiral, PerkBranch branch)
        {
            int rank = AdmiralPerks.NextChoiceRank(admiral);
            if (rank == 0 || AdmiralPerks.Of(rank, branch) is not { } perk || AdmiralPerks.Has(admiral, perk))
                return false;
            Fleet fleet = FleetOf(empire, admiral);
            Pick(empire, admiral, perk, rank, fleet, auto: false);
            if (fleet != null)
                RefreshBonus(fleet);
            FleetChanged(empire); // the next choice, if one waits too
            return true;
        }

        static bool Pick(Empire empire, Officer admiral, AdmiralPerk perk, int rank, Fleet fleet, bool auto)
        {
            if (perk == null)
                return false;
            admiral.Perks.Add(perk.Id);
            if (AdmiralPerks.NextChoiceRank(admiral) != rank)
                admiral.PerkChoiceSince = 0f; // the rank's choice is made; the second pick of a rank with two keeps its timer
            Record(empire, admiral, auto ? GameText.RecPerkPicked : GameText.RecPerkTaken, RecordLine.Perk(perk.Id));
            Notify(empire, fleet, string.Format(Localizer.Token(GameText.AdmiralPerkTakenNotify), admiral.FullName, perk.Name, perk.Description));
            TeachCadets(empire, admiral, perk, fleet);
            return true;
        }

        // the cadets serving on a flank of the admiral's fleet learn its new perk as a trait, the AI's as the player's;
        // the player is told once for all who learned it
        static void TeachCadets(Empire empire, Officer admiral, AdmiralPerk perk, Fleet fleet)
        {
            if (fleet == null || empire.Officers is not { } officers)
                return;
            var learned = new Array<string>();
            foreach (Cadet cadet in officers.Cadets)
            {
                if (cadet.Fleet != fleet || cadet.InPool || !Trait.Learn(cadet.Traits, perk.Id, admiral.Name))
                    continue;
                learned.Add(cadet.Name);
                Record(empire, cadet, GameText.RecCadetLearned, RecordLine.Perk(perk.Id), admiral.Name);
            }
            if (learned.Count == 1)
                Notify(empire, fleet, string.Format(Localizer.Token(GameText.CadetLearnedTraitNotify), learned[0], perk.Name, admiral.Name));
            else if (learned.Count > 1)
                Notify(empire, fleet, string.Format(Localizer.Token(GameText.CadetsLearnedTraitNotify), string.Join(", ", learned), perk.Name, admiral.Name));
        }

        // the fleet's admiral gains this experience; the rank, and the fleet's bonus, follow
        public static void AddFleetXp(Fleet fleet, float xp)
        {
            if (fleet.Admiral is { } admiral && xp > 0f && fleet.Owner.Officers is { } officers && officers.Gain(admiral, xp))
            {
                RefreshBonus(fleet);
                Record(fleet.Owner, admiral, GameText.RecPromoted, RecordLine.Rank(admiral.Rank));
                Notify(fleet.Owner, fleet, string.Format(Localizer.Token(GameText.AdmiralPromotedNotify), admiral.FullName, fleet.Name, admiral.Rank),
                       openOfficersOn: admiral); // a click opens the rank-up popup on the admiral
                FleetChanged(fleet.Owner); // the new rank's perk choice, on the next sim step
            }
        }

        // the fleet left a battle it fought for a while, more for one in a system with one of our planets
        public static void FleetLeftBattle(Fleet fleet, bool defendedOurPlanet)
        {
            OfficerSettings g = ResourceManager.OfficerSettings;
            if (fleet.Admiral != null)
                ++fleet.Admiral.Battles; // its record
            AddFleetXp(fleet, g.AdmiralBattleXp + (defendedOurPlanet ? g.AdmiralDefenseXp : 0f));
        }

        bool Gain(Officer admiral, float xp)
        {
            admiral.Experience += xp;
            bool promoted = false;
            while (admiral.Rank < MaxRank && admiral.Experience >= RankXp(admiral.Rank + 1) && RoomAtRank(admiral.Rank + 1))
            {
                ++admiral.Rank;
                promoted = true;
            }
            return promoted;
        }

        // more admirals at a capped rank than it allows (an empire joined, or a shorter rank list): the least experienced
        // step down, a rank at a time, to the highest rank with room; their experience and perks are kept
        void KeepRankCaps(Empire empire)
        {
            for (int rank = MaxRank; rank > 1; --rank)
            {
                int cap = RankCap(rank);
                if (cap == int.MaxValue)
                    continue;
                var holders = new Array<Officer>(All.Filter(o => o.Rank == rank));
                if (holders.Count <= cap)
                    continue;
                holders.Sort(BestFirst);
                for (int i = cap; i < holders.Count; ++i)
                {
                    holders[i].Rank = rank - 1;
                    Record(empire, holders[i], GameText.RecSteppedDown, RecordLine.Rank(rank - 1));
                }
                Changed = true;
            }
        }

        // a rank with a cap in the rank file (the rare top ranks) is held by at most that many of the empire's admirals
        bool RoomAtRank(int rank)
        {
            int cap = RankCap(rank);
            int holding = 0;
            for (int i = 0; i < All.Count; ++i)
                if (All[i].Rank == rank)
                    ++holding;
            return holding < cap;
        }

        // the free admirals to the fleets that need them, then every fleet's bonus for its admiral; runs when a fleet or an
        // admiral changed, and once a turn, never every frame
        void Assign(Empire empire)
        {
            Changed = false;
            AssignNow = false;
            AssignCooldown = AssignIntervalSeconds;
            float starDate = empire.Universe.StarDate;
            NextReturn = 0f;
            foreach (Officer officer in All)
            {
                if (officer.Temperament == Temperament.None)
                    officer.Temperament = Temperaments.Draw(empire); // a save from before temperaments
                if (officer.Rank > MaxRank) // the rank list is shorter than when it was saved: the top rank, perks and experience kept
                {
                    officer.Rank = MaxRank;
                    Changed = true;
                    KeepRankCaps(empire);
                }
                if (officer.AwayUntil > 0f && IsAvailable(officer, starDate))
                {
                    officer.AwayUntil = 0f; // back: told once
                    officer.HeldBy = null; // a prisoner too: free
                    Record(empire, officer, GameText.RecBack);
                    if (!officer.ReturnTold) // an escape or release told already
                        Notify(empire, null, string.Format(Localizer.Token(GameText.AdmiralBackNotify), officer.Name));
                    officer.ReturnTold = false;
                }
                else if (!IsAvailable(officer, starDate) && (NextReturn == 0f || officer.AwayUntil < NextReturn))
                {
                    NextReturn = officer.AwayUntil;
                }
            }
            GiveOutAdmirals(empire, starDate);
            CheckCadets(empire); // after the admirals: the flagship's flank is known
            foreach (Officer officer in All)
                ChoosePerks(empire, officer, starDate);
            foreach (Fleet fleet in empire.ActiveFleets)
                RefreshBonus(fleet);
        }

        // the fleets that can have an admiral are sorted by importance; the best free admirals go to the most important
        // fleets without one, then a free admiral at least a rank (SwapRankGap) above the admiral of a more important
        // fleet takes it, unless that admiral is locked or took the fleet less than AdmiralSwapCooldownTurns ago
        // a free admiral takes over a fleet from one at least this many ranks lower (and admirals trade places at this gap)
        const int SwapRankGap = 1;

        void GiveOutAdmirals(Empire empire, float starDate)
        {
            var qualifying = new Array<Fleet>();
            var leading = new HashSet<Officer>();
            foreach (Fleet fleet in empire.ActiveFleets)
            {
                fleet.CheckAdmiralShip(); // a lost flagship sends its admiral away before its fleet is judged without a warship
                if (!Qualifies(fleet))
                {
                    if (fleet.Admiral != null)
                        Record(empire, fleet.Admiral, GameText.RecLeftFleet, fleet.Name, RecordLine.Text(GameText.ReasonNoWarship));
                    Unseat(fleet);
                    fleet.OfficerImportanceRank = 0;
                    continue;
                }
                fleet.OfficerImportance = Importance(fleet);
                qualifying.Add(fleet);
                if (fleet.Admiral != null)
                    leading.Add(fleet.Admiral);
            }
            if (qualifying.IsEmpty)
                return;

            Fleet[] byImportance = qualifying.ToArray();
            float[] keys = Array.ConvertAll(byImportance, f => -f.OfficerImportance);
            Array.Sort(keys, byImportance);
            for (int i = 0; i < byImportance.Length; ++i)
                byImportance[i].OfficerImportanceRank = i + 1;

            var free = new Array<Officer>(All.Filter(o => !leading.Contains(o) && IsAvailable(o, starDate) && !o.Held));
            free.Sort(BestFirst);
            foreach (Fleet fleet in byImportance)
            {
                if (fleet.Admiral == null && free.NotEmpty)
                {
                    Seat(fleet, free[0], starDate);
                    free.RemoveAt(0);
                }
            }

            OfficerSettings g = ResourceManager.OfficerSettings;
            const int gap = SwapRankGap; // each swap raises the seated ranks, so this ends
            float cooldown = TurnsToStarDate(g.AdmiralSwapCooldownTurns);
            for (bool swapped = true; swapped && free.NotEmpty;)
            {
                swapped = false;
                Officer best = free[0];
                foreach (Fleet fleet in byImportance)
                {
                    if (fleet.Admiral is { Locked: false } seated && best.Rank - seated.Rank >= gap
                        && starDate >= seated.AssignedAt + cooldown)
                    {
                        Seat(fleet, best, starDate);
                        free[0] = seated;
                        free.Sort(BestFirst);
                        swapped = true;
                        break;
                    }
                }
            }

            MoveToFleetsWithoutAdmiral(byImportance, starDate, g.AdmiralMoveImportanceMargin);
            TradePlaces(byImportance, starDate, gap, cooldown);
        }

        // a fleet with no admiral, and no free admiral left for it, takes the admiral of the least important fleet clearly
        // below it (by AdmiralMoveImportanceMargin, so an admiral does not go back and forth as strengths shift), at once:
        // the move replaces nobody, so it does not wait for the swap cooldown; a locked admiral stays
        static void MoveToFleetsWithoutAdmiral(Fleet[] byImportance, float starDate, float margin)
        {
            for (int i = 0; i < byImportance.Length; ++i)
            {
                Fleet target = byImportance[i];
                if (target.Admiral != null)
                    continue;
                for (int j = byImportance.Length - 1; j > i; --j)
                {
                    Fleet from = byImportance[j];
                    if (from.Admiral is { Locked: false } admiral && target.OfficerImportance >= from.OfficerImportance * (1f + margin))
                    {
                        Record(target.Owner, admiral, GameText.RecMoved, from.Name, target.Name);
                        Notify(target.Owner, target, string.Format(Localizer.Token(GameText.AdmiralMovesNotify), admiral.FullName, from.Name, target.Name));
                        Unseat(from);
                        Seat(target, admiral, starDate, log: false);
                        break;
                    }
                }
            }
        }

        // seated admirals trade places so the higher rank leads the more important fleet: a more important fleet's admiral
        // at least `gap` ranks below a less important fleet's, neither locked and both past the swap cooldown; each trade
        // moves a higher rank up the order, so this ends
        static void TradePlaces(Fleet[] byImportance, float starDate, int gap, float cooldown)
        {
            for (bool traded = true; traded;)
            {
                traded = false;
                for (int i = 0; i < byImportance.Length && !traded; ++i)
                {
                    if (byImportance[i].Admiral is not { Locked: false } lower || starDate < lower.AssignedAt + cooldown)
                        continue;
                    for (int j = i + 1; j < byImportance.Length; ++j)
                    {
                        if (byImportance[j].Admiral is { Locked: false } higher && higher.Rank - lower.Rank >= gap
                            && starDate >= higher.AssignedAt + cooldown)
                        {
                            Record(byImportance[i].Owner, higher, GameText.RecTradedPlaces, lower.Name, byImportance[i].Name);
                            Record(byImportance[i].Owner, lower, GameText.RecTradedPlaces, higher.Name, byImportance[j].Name);
                            Notify(byImportance[i].Owner, byImportance[i], string.Format(Localizer.Token(GameText.AdmiralsTradeNotify),
                                   higher.Name, lower.Name, byImportance[i].Name, byImportance[j].Name));
                            Seat(byImportance[i], higher, starDate, log: false);
                            Seat(byImportance[j], lower, starDate, log: false);
                            traded = true;
                            break;
                        }
                    }
                }
            }
        }

        // the higher rank first, then the more experienced
        static int BestFirst(Officer a, Officer b)
            => a.Rank != b.Rank ? b.Rank.CompareTo(a.Rank) : b.Experience.CompareTo(a.Experience);

        // the officers of an empire that joins this one (a surrender or a federation) come into its pool; the prisoners
        // between the two go home first, with no trust for it
        public static void TakeIn(Empire empire, Empire joining)
        {
            ReturnAll(empire, joining, GameText.ReasonEmpiresJoined);
            if (joining.Officers == null || !Serve(empire))
                return;

            empire.Officers ??= new();
            foreach (Officer officer in joining.Officers.All)
            {
                int oldId = officer.Id;
                officer.Id = empire.Officers.NextId++;
                empire.Officers.All.Add(officer);
                foreach (Empire e in empire.Universe.Empires) // other admirals' nemesis links follow it to its new empire and id
                    if (e.Officers != null)
                        foreach (Officer o in e.Officers.All)
                            if (o.NemesisEmpire == joining && o.NemesisId == oldId)
                            {
                                o.NemesisEmpire = empire;
                                o.NemesisId = officer.Id;
                            }
            }
            empire.Officers.KeepRankCaps(empire);
            foreach (Cadet cadet in joining.Officers.Cadets)
            {
                cadet.Id = empire.Officers.NextId++;
                cadet.Ship = null; // its ships change hands: into the pool
                cadet.Fleet = null;
                cadet.Locked = cadet.Held = false;
                empire.Officers.Cadets.Add(cadet);
            }
            foreach (Fleet fleet in joining.ActiveFleets)
                Release(fleet, GameText.ReasonEmpireJoined, evenLocked: true); // the joining empire is gone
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

        // a new admiral's or cadet's name: a real one from the race's officer names list (a name with a portrait first),
        // never one a living officer of the empire has; once the list is used up, one invented from the names file
        string NewName(Empire empire) => NewName(empire, empire.data.Traits.ShipType);

        // a name from that race's list (an officer an event brings from another race), used by none of the empire's officers
        string NewName(Empire empire, string shipType)
            => NewNameFrom(empire, ListNames(shipType), name => HasPortrait(shipType, name));

        // a race's officer names list and the names that have a portrait, read once and kept until the content reloads
        sealed class RaceNames
        {
            public string[] List;
            public HashSet<string> WithPortrait;
        }
        static readonly Map<string, RaceNames> NamesByRace = new();

        static RaceNames NamesOf(string shipType)
        {
            lock (NamesByRace)
            {
                if (NamesByRace.TryGetValue(shipType ?? "", out RaceNames names))
                    return names;
                names = new RaceNames { List = Empty<string>.Array, WithPortrait = new() };
                if (shipType.NotEmpty())
                {
                    if (ResourceManager.GetModOrVanillaFile($"NameGenerators/officernames_{shipType}.txt") is { } file)
                        names.List = ParseNames(System.IO.File.ReadAllText(file.FullName));
                    foreach (System.IO.FileInfo png in ResourceManager.GatherFilesUnified($"Textures/Officers/Portraits/{shipType}", "png", recursive: false))
                        names.WithPortrait.Add(png.NameNoExt());
                }
                NamesByRace[shipType ?? ""] = names;
                return names;
            }
        }

        // the content reloaded (another mod, or none): the names and portraits are read again
        public static void ForgetNames()
        {
            lock (NamesByRace)
                NamesByRace.Clear();
        }

        // the names of the race's officer names list, in order: separated by commas (as spy names are) or one a line;
        // none when the race has no list
        public static string[] ListNames(string shipType) => NamesOf(shipType).List;

        // a list's names, separated by commas or one a line, each once
        internal static string[] ParseNames(string text)
        {
            var names = new Array<string>();
            foreach (string name in text.Split(new[] { ',', '\n', '\r' }, System.StringSplitOptions.RemoveEmptyEntries))
                if (name.Trim() is { Length: > 0 } trimmed && !names.Contains(trimmed))
                    names.Add(trimmed);
            return names.ToArray();
        }

        // the officer has a portrait: Textures/Officers/Portraits/<ShipType>/<Name>.png, the mod's or the game's
        public static bool HasPortrait(string shipType, string name) => name != null && NamesOf(shipType).WithPortrait.Contains(name);

        // a name from the list no living officer of the empire has, one with a portrait first, at random among them;
        // with none left, one invented as before
        internal string NewNameFrom(Empire empire, string[] list, System.Func<string, bool> hasPortrait)
        {
            if (PickListName(list, hasPortrait, name => All.Any(o => o.Name == name) || Cadets.Any(c => c.Name == name), empire.Random) is { } picked)
                return picked;
            return InventedName(empire);
        }

        // the list's unused names with a portrait, else its unused ones; null when every name is used
        internal static string PickListName(string[] list, System.Func<string, bool> hasPortrait, System.Func<string, bool> used, Utils.RandomBase random)
        {
            var free = new Array<string>();
            foreach (string name in list)
                if (!used(name))
                    free.Add(name);
            if (free.IsEmpty)
                return null;
            var withPortrait = new Array<string>();
            foreach (string name in free)
                if (hasPortrait(name))
                    withPortrait.Add(name);
            Array<string> from = withPortrait.NotEmpty ? withPortrait : free;
            return from[random.InRange(from.Count)];
        }

        // a name invented from the race's names file, as before the lists; another officer of the empire never has it
        string InventedName(Empire empire)
        {
            MarkovNameGenerator names = ResourceManager.GetNameGenerator(NameFile(empire));
            string name = names?.NextName ?? "";
            for (int i = 0; i < 10 && name.NotEmpty() && (All.Any(o => o.Name == name) || Cadets.Any(c => c.Name == name)); ++i)
                name = names.NextName;
            return name.NotEmpty() ? name : $"{empire.data.Traits.Name} {NextId}";
        }
    }
}

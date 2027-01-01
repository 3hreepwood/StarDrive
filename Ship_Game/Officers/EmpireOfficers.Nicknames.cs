using Ship_Game.Fleets;

namespace Ship_Game.Officers
{
    // a battle an admiral's fleet fought, measured once as it started and once as it ended
    public readonly struct BattleResult
    {
        public readonly float OurStart, EnemyStart, EnemyLost, OurLost;
        public readonly bool Defended; // a system with one of our planets
        public readonly SolarSystem System;

        public BattleResult(float ourStart, float enemyStart, float enemyLost, float ourLost, bool defended, SolarSystem system)
        {
            OurStart = ourStart;
            EnemyStart = enemyStart;
            EnemyLost = enemyLost;
            OurLost = ourLost;
            Defended = defended;
            System = system;
        }
    }

    public enum WinKind { None, Attack, Defense, Outnumbered }

    // earned nicknames: a big win gives the admiral a title from the system's name, by the kind of win and its
    // temperament; it keeps its first, and only a bigger win (more enemy strength destroyed) replaces it. The AI's too
    public sealed partial class EmpireOfficers
    {
        // the kind of big win, or None: a win is the enemy losing more than we did and at least NicknameMinLoss of our
        // starting strength; outnumbered, or defending our system, it is big; else the enemy lost NicknameWinRatio times
        public static WinKind BigWin(in BattleResult r)
        {
            OfficerSettings g = ResourceManager.OfficerSettings;
            bool won = r.EnemyLost > r.OurLost && r.EnemyLost >= g.NicknameMinLoss * r.OurStart && r.EnemyLost > 0f;
            if (!won)
                return WinKind.None;
            if (r.OurStart > 0f && r.EnemyStart >= g.NicknameOutnumberedRatio * r.OurStart)
                return WinKind.Outnumbered;
            if (r.Defended)
                return WinKind.Defense;
            return r.EnemyLost >= g.NicknameWinRatio * r.OurLost ? WinKind.Attack : WinKind.None;
        }

        // the title's pattern for the kind of win and the temperament; in GameText, so it translates and a mod can change it
        public static GameText NicknamePattern(WinKind kind, Temperament temperament) => kind switch
        {
            WinKind.Outnumbered => GameText.NicknameGhost,
            WinKind.Defense => temperament switch
            {
                Temperament.Bold => GameText.NicknameBulwark,
                Temperament.Methodical => GameText.NicknameWall,
                _ => GameText.NicknameShield,
            },
            _ => temperament switch
            {
                Temperament.Cautious => GameText.NicknameBlade,
                Temperament.Methodical => GameText.NicknameHammer,
                _ => GameText.NicknameLion,
            },
        };

        // the battle the admiral's fleet just left: a big win in a system earns or replaces its nickname; true when it did
        public static bool JudgeBattle(Fleet fleet, in BattleResult r)
        {
            if (fleet.Admiral is not { } admiral || r.System == null)
                return false;
            WinKind kind = BigWin(r);
            if (kind == WinKind.None || (admiral.NicknameText != 0 && r.EnemyLost <= admiral.NicknameScore))
                return false;
            admiral.NicknameText = (int)NicknamePattern(kind, admiral.Temperament);
            admiral.NicknameSystem = r.System.Name;
            admiral.NicknameScore = r.EnemyLost;
            Note(fleet.Owner, $"{admiral.Name} earns the nickname {admiral.Nickname} ({kind} win, {r.EnemyLost:0} enemy strength destroyed)", admiral);
            Notify(fleet.Owner, fleet, string.Format(Localizer.Token(GameText.AdmiralNicknameNotify), admiral.Name, admiral.Nickname, fleet.Name));
            return true;
        }
    }
}

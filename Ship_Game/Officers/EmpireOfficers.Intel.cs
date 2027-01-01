using System.Collections.Generic;
using SDUtils;
using Ship_Game.Fleets;
using Ship_Game.Gameplay;
using Ship_Game.Ships;

namespace Ship_Game.Officers
{
    public enum AdmiralIntel { None, Name, Perks }

    // enemy admirals as the player's spies know them, and nemeses: the enemy admiral whose fleet took an admiral's
    // flagship, in its record, marked when the player looks at that admiral and told when their fleets meet again.
    // Flavour only; the AI keeps them the same way
    public sealed partial class EmpireOfficers
    {
        // how much the player knows of the empire's admirals: with the infiltration espionage its level, with the legacy
        // agents the player's moles on its planets; an ally's are known
        public static AdmiralIntel IntelOn(Empire player, Empire them)
        {
            if (them == null || them == player || player.IsAlliedWith(them))
                return AdmiralIntel.Perks;
            OfficerSettings g = ResourceManager.OfficerSettings;
            if (player.NewEspionageEnabled)
            {
                int level = player.GetEspionage(them)?.Level ?? 0;
                return level >= g.AdmiralIntelPerksLevel ? AdmiralIntel.Perks : level >= g.AdmiralIntelNameLevel ? AdmiralIntel.Name : AdmiralIntel.None;
            }
            int moles = 0;
            foreach (Mole mole in player.data.MoleList)
                if (player.Universe.GetPlanet(mole.PlanetId)?.Owner == them)
                    ++moles;
            return moles >= g.AdmiralIntelPerksMoles ? AdmiralIntel.Perks : moles >= g.AdmiralIntelNameMoles ? AdmiralIntel.Name : AdmiralIntel.None;
        }

        // the line for an enemy ship the player selected: "Admiral: unknown", its name, rank and nickname, its perks
        // too, and whether it is the nemesis of one of the player's admirals; null for the player's own or no fleet
        public static string EnemyAdmiralText(Empire player, Ship ship)
        {
            if (!player.Universe.P.EnableOfficers || ship?.Loyalty == null || ship.Loyalty == player || ship.Fleet is not { } fleet)
                return null;
            string line(string text) => string.Format(Localizer.Token(GameText.FleetAdmiralLine), text);
            AdmiralIntel intel = IntelOn(player, ship.Loyalty);
            if (intel == AdmiralIntel.None)
                return line(Localizer.Token(GameText.EnemyAdmiralUnknown));
            if (fleet.Admiral is not { } admiral)
                return line(Localizer.Token(GameText.OfficerNone));
            string text = $"{admiral.FullName}, {RankName(admiral.Rank)}";
            if (intel == AdmiralIntel.Perks && admiral.Perks.Count > 0)
            {
                var names = new Array<string>();
                foreach (string id in admiral.Perks)
                    if (AdmiralPerks.Find(id) is { } perk)
                        names.Add(perk.Name);
                text += "; " + string.Format(Localizer.Token(GameText.EnemyAdmiralPerks), string.Join(", ", names));
            }
            if (player.Officers?.All is { } mine)
                foreach (Officer o in mine)
                    if (o.NemesisId == admiral.Id && o.NemesisEmpire == ship.Loyalty)
                    {
                        text += " - " + string.Format(Localizer.Token(GameText.EnemyAdmiralNemesis), o.Name);
                        break;
                    }
            return line(text);
        }

        // the enemy ship's admiral when the player's spies know its name, as the line shows it; null when the line shows
        // none, "unknown" or "none"
        public static Officer KnownEnemyAdmiral(Empire player, Ship ship)
        {
            if (!player.Universe.P.EnableOfficers || ship?.Loyalty == null || ship.Loyalty == player || ship.Fleet?.Admiral is not { } admiral)
                return null;
            return IntelOn(player, ship.Loyalty) != AdmiralIntel.None ? admiral : null;
        }

        // the enemy ship that dealt the last blow to the flagship, by a shot, a beam or itself
        static Ship LastAttacker(Ship flagship) => flagship.LastDamagedBy switch
        {
            Ship s => s,
            Projectile p => p.Owner,
            _ => null,
        };

        // the admiral lost its flagship: the enemy admiral whose fleet's ship dealt the last blow is its nemesis, in its record
        static void RecordNemesis(Fleet fleet, Officer admiral, Ship flagship)
        {
            if (LastAttacker(flagship) is not { } attacker || attacker.Loyalty == fleet.Owner || attacker.Fleet?.Admiral is not { } enemy)
                return;
            admiral.NemesisId = enemy.Id;
            admiral.NemesisName = enemy.Name;
            admiral.NemesisEmpire = attacker.Loyalty;
            Note(fleet.Owner, $"{admiral.Name}: Adm. {enemy.Name} of the {attacker.Loyalty.data.Traits.Plural} took its flagship {flagship.Name}, and is its nemesis", admiral);
        }

        // a battle begins: the admiral's nemesis leads a fleet among the enemies, so the player is told they meet again
        public static void MetInBattle(Fleet fleet, HashSet<Ship> enemies)
        {
            if (fleet.Admiral is not { NemesisId: not 0 } admiral)
                return;
            foreach (Ship enemy in enemies)
            {
                if (enemy.Loyalty != admiral.NemesisEmpire || enemy.Fleet?.Admiral is not { } nemesis || nemesis.Id != admiral.NemesisId)
                    continue;
                Note(fleet.Owner, $"{admiral.Name} meets its nemesis Adm. {nemesis.Name} again", admiral);
                Notify(fleet.Owner, fleet, string.Format(Localizer.Token(GameText.NemesisMetNotify), admiral.FullName, nemesis.FullName, fleet.Name));
                return;
            }
        }
    }
}

using System;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics.Input;
using SDUtils;
using Ship_Game.Fleets;
using Ship_Game.Officers;
using Ship_Game.Ships;

namespace Ship_Game.Debug.Page;

// per empire: its officers, each with the fleet it leads and that fleet's flagship, or in the pool
public class OfficersDebug : DebugPage
{
    public OfficersDebug(DebugInfoScreen parent) : base(parent, DebugModes.Officers)
    {
    }

    public override void Draw(SpriteBatch batch, DrawTimes elapsed)
    {
        if (!Visible)
            return;

        int column = 0;
        if (!Universe.P.EnableOfficers)
        {
            Text.SetCursor(Parent.Win.X + 10, Parent.Win.Y + 95, Color.White);
            Text.String("Admirals is off in this game's rules");
        }
        else
        {
            foreach (Empire e in Universe.Empires)
            {
                if (!e.IsDefeated && e.Officers != null)
                    DrawEmpire(e, column++);
            }
        }
        base.Draw(batch, elapsed);
    }

    void DrawEmpire(Empire e, int column)
    {
        Text.SetCursor(Parent.Win.X + 10 + ColumnWidth * column, Parent.Win.Y + 95, e.EmpireColor);
        Officer[] officers = e.Officers.All.ToArray(); // read once: the sim thread changes it
        Fleet[] fleets = e.ActiveFleets.ToArrayList().ToArray();
        Line(e.data.Traits.Name);
        Line($"Admirals: {officers.Length}   Fleets: {fleets.Length}");

        int qualifying = fleets.Count(f => f.OfficerImportanceRank > 0);
        float now = Universe.StarDate;
        foreach (Officer officer in officers)
        {
            Fleet led = fleets.Find(f => f.Admiral == officer);
            string next = officer.Rank < EmpireOfficers.MaxRank ? $"/{EmpireOfficers.RankXp(officer.Rank + 1):0}" : " (top rank)";
            Line($"Admiral {officer.Name}");
            Line($"   rank {officer.Rank}  xp {officer.Experience:0}{next}");
            DrawPerks(e, officer, led, now);
            if (led != null)
            {
                Line($"   {led.Name} ({led.Ships.Count} ships), ships earn xp +{led.OfficerXpBonus * 100f:0}%");
                Line($"   bonuses: {led.OfficerBonus?.ToString() ?? "none"}");
                // the ship the admiral is aboard, and the fleet's flagship when it leads from another (its own fights on)
                Ship aboard = led.AdmiralShip, leader = led.CommandShip;
                Line($"   aboard {aboard?.Name ?? "none yet"}" + (leader != null && leader != aboard ? $" (fleet led by {leader.Name})" : ""));
                // why it leads this fleet: the fleet's place by importance, and whether it can be moved
                string task = led.OfficerImportance >= 1e9f ? ", on a task" : "";
                Line($"   fleet {led.OfficerImportanceRank} of {qualifying} by importance (str {led.GetStrength():0}{task})");
                int cooldown = EmpireOfficers.SwapCooldownLeft(officer, now);
                Line(officer.Locked ? "   LOCKED by the player (Insert unlocks)" : cooldown > 0 ? $"   took it {officer.AssignedAt:0.0}, can be swapped out in {cooldown} turns" : $"   took it {officer.AssignedAt:0.0}, can be swapped out");
            }
            else if (!EmpireOfficers.IsAvailable(officer, now))
            {
                Line($"   away: flagship lost, back in {(int)Math.Round((officer.AwayUntil - now) * 10f)} turns");
            }
            else if (qualifying == 0)
            {
                Line("   in the pool: no fleet to lead");
            }
            else
            {
                Line("   in the pool: every fleet has an admiral");
                Line("   it does not outrank enough to replace");
            }
        }

        // the latest officer events, newest first: all of the player's, the last few of an AI's
        string[] events = e.Officers.RecentEvents();
        int shown = Math.Min(events.Length, e.isPlayer ? EmpireOfficers.MaxEvents : 5);
        Line("");
        Line("Events:");
        for (int i = 0; i < shown; ++i)
            Line(events[events.Length - 1 - i]);
    }

    // the admiral's perks, and for the player the choice waiting: F7, F8 or F9 picks it for the selected fleet's admiral
    void DrawPerks(Empire e, Officer officer, Fleet led, float now)
    {
        string[] perks = officer.Perks.ToArray(); // read once: the sim thread changes it
        Line(perks.Length == 0 ? "   perks: none" : $"   perks: {string.Join(", ", perks)}");
        int rank = AdmiralPerks.NextChoiceRank(officer);
        if (rank == 0 || !e.isPlayer)
            return;
        int left = officer.PerkChoiceSince > 0f
            ? Math.Max(0, (int)Math.Round((officer.PerkChoiceSince + ResourceManager.OfficerSettings.PerkAutoPickTurns * 0.1f - now) * 10f))
            : ResourceManager.OfficerSettings.PerkAutoPickTurns;
        bool selected = led != null && Screen.SelectedFleet == led;
        Line($"   CHOOSE rank {rank} perk (auto in {left} turns){(selected ? ":" : ", select its fleet")}");
        if (selected)
        {
            Line($"   F7 {AdmiralPerks.Of(rank, PerkBranch.Tactical)?.Name ?? "-"}");
            Line($"   F8 {AdmiralPerks.Of(rank, PerkBranch.Defensive)?.Name ?? "-"}");
            Line($"   F9 {AdmiralPerks.Of(rank, PerkBranch.Command)?.Name ?? "-"}");
        }
    }

    // Insert: lock or unlock the admiral of the selected fleet, so it is never moved automatically. F7, F8, F9: choose
    // that admiral's Tactical, Defensive or Command perk, on the sim thread
    public override bool HandleInput(InputState input)
    {
        if (Visible && Screen.SelectedFleet is { Admiral: { } admiral } fleet)
        {
            if (input.KeyPressed(Keys.Insert))
            {
                EmpireOfficers.SetLocked(fleet, !admiral.Locked);
                return true;
            }
            PerkBranch? branch = input.KeyPressed(Keys.F7) ? PerkBranch.Tactical
                               : input.KeyPressed(Keys.F8) ? PerkBranch.Defensive
                               : input.KeyPressed(Keys.F9) ? PerkBranch.Command : null;
            if (branch != null && fleet.Owner == Player)
            {
                Screen.RunOnSimThread(() => EmpireOfficers.PickPerk(Player, admiral, branch.Value));
                return true;
            }
        }
        return base.HandleInput(input);
    }

    const int ColumnWidth = 255;

    // a line cut to the column's width, so a long name does not run into the next column
    void Line(string text)
    {
        float room = ColumnWidth - 10;
        if (Text.Font.TextWidth(text) > room)
        {
            while (text.Length > 1 && Text.Font.TextWidth(text + "...") > room)
                text = text.Substring(0, text.Length - 1);
            text += "...";
        }
        Text.String(text);
    }
}

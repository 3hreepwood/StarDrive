using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDUtils;
using Ship_Game.Fleets;
using Ship_Game.Officers;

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
            Text.String("Admirals and Captains is off in this game's rules");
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
        Line($"Officers: {officers.Length}   Fleets: {fleets.Length}");

        foreach (Officer officer in officers)
        {
            Fleet led = fleets.Find(f => f.Admiral == officer || f.Captain == officer);
            Line($"{officer.Role} {officer.Name}  rank {officer.Rank}  xp {officer.Experience:0}");
            Line(led != null ? $"   {led.Name} ({led.Ships.Count} ships), flagship {led.CommandShip?.Name ?? "none"}" : "   in the pool");
        }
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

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
        Text.SetCursor(Parent.Win.X + 10 + 255 * column, Parent.Win.Y + 95, e.EmpireColor);
        Officer[] officers = e.Officers.All.ToArray(); // read once: the sim thread changes it
        Fleet[] fleets = e.ActiveFleets.ToArrayList().ToArray();
        Text.String(e.data.Traits.Name);
        Text.String($"Officers: {officers.Length}   Fleets: {fleets.Length}");

        foreach (Officer officer in officers)
        {
            Fleet led = fleets.Find(f => f.Admiral == officer || f.Captain == officer);
            Text.String($"{officer.Role} {officer.Name}  rank {officer.Rank}  xp {officer.Experience:0}");
            Text.String(led != null ? $"   {led.Name}, flagship {led.CommandShip?.Name ?? "none"}" : "   in the pool");
        }
    }
}

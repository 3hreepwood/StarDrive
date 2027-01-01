using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game.Officers
{
    // the line above the ship panels for a selected enemy ship's admiral, as the player's spies know it; made again only
    // when the ship, the turn or either empire's officers change, not each frame
    public sealed class EnemyAdmiralLabel
    {
        Ship ForShip;
        float ForStarDate = -1f;
        int ForVersion = -1, ForTheirVersion = -1;
        string Text;

        public string TextFor(Empire player, Ship ship)
        {
            int version = player.Officers?.Version ?? 0, theirs = ship?.Loyalty?.Officers?.Version ?? 0;
            float now = player.Universe.StarDate;
            if (ship != ForShip || now != ForStarDate || version != ForVersion || theirs != ForTheirVersion)
            {
                ForShip = ship;
                ForStarDate = now;
                ForVersion = version;
                ForTheirVersion = theirs;
                Text = EmpireOfficers.EnemyAdmiralText(player, ship);
            }
            return Text;
        }

        public void Draw(SpriteBatch batch, Empire player, Ship ship, Vector2 pos)
        {
            if (TextFor(player, ship) is not { } text)
                return;
            float w = Fonts.Arial12Bold.TextWidth(text);
            batch.FillRectangle(new RectF(pos.X - 4, pos.Y - 2, w + 8, Fonts.Arial12Bold.LineSpacing + 4), new Color(0, 0, 0, 170));
            batch.DrawString(Fonts.Arial12Bold, text, pos, Color.Orange);
        }
    }
}

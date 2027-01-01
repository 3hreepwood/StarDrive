using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game.Officers
{
    // the line above the ship panels for a selected enemy ship's admiral, as the player's spies know it, with its small
    // face when its name is shown (its own picture or its race's leader portrait); made again only when the ship, the
    // turn or either empire's officers change, not each frame
    public sealed class EnemyAdmiralLabel
    {
        Ship ForShip;
        float ForStarDate = -1f;
        int ForVersion = -1, ForTheirVersion = -1;
        string Text;
        float TextWidth; // measured with the text
        SubTexture Face;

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
                TextWidth = Text != null ? Fonts.Arial12Bold.TextWidth(Text) : 0f;
                Face = EmpireOfficers.KnownEnemyAdmiral(player, ship) is { } admiral ? OfficerPortraits.Of(ship.Loyalty, admiral.Name, admiral.Race) : null;
            }
            return Text;
        }

        // the face beside the line, null when its name is not shown
        internal SubTexture FaceFor(Empire player, Ship ship)
        {
            TextFor(player, ship);
            return Face;
        }

        static float FaceSide => Fonts.Arial12Bold.LineSpacing + 2;

        public void Draw(SpriteBatch batch, Empire player, Ship ship, Vector2 pos)
        {
            if (TextFor(player, ship) is not { } text)
                return;
            float side = Face != null ? FaceSide : 0f, gap = Face != null ? 4f : 0f;
            float w = side + gap + TextWidth;
            batch.FillRectangle(new RectF(pos.X - 4, pos.Y - 2, w + 8, Fonts.Arial12Bold.LineSpacing + 4), new Color(0, 0, 0, 170));
            if (Face != null) // its head, the line's height, left of the text
                OfficerPortraits.DrawHead(batch, Face, new RectF(pos.X - 2, pos.Y - 1, side, side));
            batch.DrawString(Fonts.Arial12Bold, text, new Vector2(pos.X + side + gap, pos.Y), Color.Orange);
        }
    }
}

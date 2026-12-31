using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;
using Ship_Game.Officers;

// ReSharper disable once CheckNamespace
namespace Ship_Game
{
    // a row of the Officers screen's roster: name, rank stars, a lock when locked to its fleet, and its status; the text
    // is made when the roster is filled, which happens only when the admirals change
    public sealed class OfficerListItem : ScrollListItem<OfficerListItem>
    {
        public const int RowHeight = 40;

        public readonly Officer Admiral;
        public readonly string Status;
        public readonly bool Away;
        public bool Selected;

        public OfficerListItem(Officer admiral, string status, bool away)
        {
            Admiral = admiral;
            Status = status;
            Away = away;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            base.Draw(batch, elapsed);
            if (Selected)
                batch.FillRectangle(Rect, new Color(70, 60, 40, 120).Premultiplied());

            var cursor = new Vector2(X + 6, Y + 3);
            batch.DrawString(Fonts.Arial12Bold, Admiral.Name, cursor, Color.White);
            cursor.Y += Fonts.Arial12Bold.LineSpacing + 2;
            batch.DrawString(Fonts.Arial12, Status, cursor, Away ? Color.Red : Color.Gray);

            SubTexture star = ResourceManager.Texture("UI/icon_star");
            for (int i = 0; i < Admiral.Rank; ++i)
                batch.Draw(star, new Rectangle((int)Right - 22 - 13 * i, (int)Y + 4, 12, 11), Color.White);
            if (Admiral.Locked)
                batch.Draw(ResourceManager.Texture("NewUI/icon_lock"), new Rectangle((int)Right - 26, (int)Y + 18, 16, 15), Color.White);
        }
    }

    // a fleet in the Officers screen's list to assign the selected admiral to
    public sealed class OfficerFleetPickItem : ScrollListItem<OfficerFleetPickItem>
    {
        public readonly Fleets.Fleet Fleet;
        readonly string Text;

        public OfficerFleetPickItem(Fleets.Fleet fleet, string text)
        {
            Fleet = fleet;
            Text = text;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            base.Draw(batch, elapsed);
            batch.DrawString(Fonts.Arial12Bold, Text, new Vector2(X + 6, Y + 4), Colors.Cream);
        }
    }
}

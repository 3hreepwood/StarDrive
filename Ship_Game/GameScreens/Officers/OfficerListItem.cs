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

        public readonly Officer Admiral; // or
        public readonly Cadet Cadet;     // in the Cadets tab
        public readonly string Status;
        public readonly bool Away;
        public bool Selected;
        public readonly bool PerkWaiting; // a perk choice waits: a gold "!" badge before the name, a click on it opens the popup

        public OfficerListItem(Officer admiral, string status, bool away)
        {
            Admiral = admiral;
            Status = status;
            Away = away;
            PerkWaiting = AdmiralPerks.NextChoiceRank(admiral) != 0;
        }

        public RectF BadgeRect => new(X + 4, Y + 4, 14, 16);

        // a cadet's row: its name, its level as stars, and where it is
        public OfficerListItem(Cadet cadet, string status)
        {
            Cadet = cadet;
            Status = status;
        }

        string RowName => Admiral?.Name ?? Cadet.Name;
        int Stars => Admiral?.Rank ?? Cadet.Level;

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            base.Draw(batch, elapsed);
            if (Selected)
                batch.FillRectangle(Rect, new Color(70, 60, 40, 120).Premultiplied());

            var cursor = new Vector2(X + 6, Y + 3);
            if (PerkWaiting)
            {
                OfficersScreen.DrawPerkBadge(batch, BadgeRect);
                cursor.X += 18;
            }
            batch.DrawString(Fonts.Arial12Bold, RowName, cursor, Color.White);
            cursor.Y += Fonts.Arial12Bold.LineSpacing + 2;
            batch.DrawString(Fonts.Arial12, Status, cursor, Away ? Color.Red : Color.Gray);

            SubTexture star = ResourceManager.Texture("UI/icon_star");
            for (int i = 0; i < Stars; ++i)
                batch.Draw(star, new Rectangle((int)Right - 22 - 13 * i, (int)Y + 4, 12, 11), Color.White);
            if (Admiral is { Locked: true } || Cadet is { Locked: true })
                batch.Draw(ResourceManager.Texture("NewUI/icon_lock"), new Rectangle((int)Right - 26, (int)Y + 18, 16, 15), Color.White);
        }
    }

    // a fleet in the Officers screen's list to assign the selected admiral to
    public sealed class OfficerFleetPickItem : ScrollListItem<OfficerFleetPickItem>
    {
        public readonly Fleets.Fleet Fleet;
        public Fleets.FleetFlank Flank; // for a cadet: the flank of the fleet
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

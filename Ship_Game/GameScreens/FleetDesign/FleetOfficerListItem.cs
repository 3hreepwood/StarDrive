using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using Ship_Game.Officers;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;

// ReSharper disable once CheckNamespace
namespace Ship_Game
{
    // a row of the fleet screen's officers list (Officers on): the officer's face (its head; its race's leader portrait
    // without a picture of its own) with the rank as stars over its chin, or an empty box with the stars when both are
    // missing, and a gold "!" when a perk choice
    // waits; "Name, Temperament", the rank and status (red when away or a prisoner), and a lock when locked; its texts
    // and face are found when the list is filled, only when the officers change
    public sealed class FleetOfficerListItem : ScrollListItem<FleetOfficerListItem>
    {
        public const int RowHeight = 40;

        public readonly Officer Admiral; // or
        public readonly Cadet Cadet;
        readonly string Title, Status;
        string ShownTitle, ShownStatus; // cut to the row's width with "...", made again only when the width changes
        float ShownForWidth = -1f;
        readonly int Stars;
        readonly bool Away, Locked;
        public readonly bool PerkWaiting; // a perk choice waits: the gold "!" badge on the portrait opens the popup
        internal SubTexture Face; // the officer's picture, found as the list is filled; null without one

        RectF Portrait => new(X + 2, Y + 4, 32, 32);
        public RectF BadgeRect => OfficersScreen.BadgeOn(Portrait);

        public object Officer => (object)Admiral ?? Cadet;
        internal string StatusText => Status;

        public FleetOfficerListItem(Officer admiral, string title, string status, bool away)
        {
            Admiral = admiral;
            Title = title;
            Status = status;
            Away = away;
            Stars = admiral.Rank;
            PerkWaiting = AdmiralPerks.NextChoiceRank(admiral) != 0;
            Locked = admiral.Locked;
        }

        public FleetOfficerListItem(Cadet cadet, string title, string status)
        {
            Cadet = cadet;
            Title = title;
            Status = status;
            Stars = cadet.Level;
            Locked = cadet.Locked;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            base.Draw(batch, elapsed);
            RectF portrait = Portrait;
            batch.FillRectangle(portrait, new Color(23, 20, 14));
            bool face = OfficerPortraits.DrawHead(batch, Face, portrait);
            batch.DrawRectangle(portrait, new Color(118, 102, 67));
            SubTexture star = ResourceManager.Texture("UI/icon_star");
            int starsY = face ? (int)portrait.Bottom - 8 - 7 * ((System.Math.Min(Stars, 10) - 1) / 5) : (int)portrait.Y + 8;
            for (int i = 0; i < Stars && i < 10; ++i) // the rank as stars, two rows of five; over the chin with a face
                batch.Draw(star, new Rectangle((int)portrait.X + 2 + 6 * (i % 5), starsY + (face ? 7 : 10) * (i / 5), 6, 6), Color.White);
            if (PerkWaiting)
                OfficersScreen.DrawPerkBadge(batch, BadgeRect);

            var cursor = new Vector2(portrait.Right + 6, Y + 3);
            if (ShownForWidth != Width) // the room beside the lock icon
            {
                float room = Right - 26 - cursor.X - 4;
                ShownTitle = FleetDesignScreen.Shorten(Fonts.Arial12Bold, Title, room);
                ShownStatus = FleetDesignScreen.Shorten(Fonts.Arial12, Status, room);
                ShownForWidth = Width;
            }
            batch.DrawString(Fonts.Arial12Bold, ShownTitle, cursor, Color.White);
            cursor.Y += Fonts.Arial12Bold.LineSpacing + 2;
            batch.DrawString(Fonts.Arial12, ShownStatus, cursor, Away ? Color.Red : Color.Gray);
            if (Locked)
                batch.Draw(ResourceManager.Texture("NewUI/icon_lock"), new Rectangle((int)Right - 22, (int)Y + 12, 16, 15), Color.White);
        }
    }
}

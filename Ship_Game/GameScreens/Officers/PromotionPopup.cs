using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;
using Ship_Game.Officers;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;

// ReSharper disable once CheckNamespace
namespace Ship_Game
{
    // a small popup for a cadet of the player promoted to admiral, opened by a click on its notification, never by
    // itself; the game waits while it is open. The portrait (a placeholder until stage 7), "<old rank> <name> is
    // promoted to <new rank>", who it trained under, its traits and its temperament; OK, or View in Officers screen.
    // Its lines are made once as it opens
    public sealed class PromotionPopup : GameScreen
    {
        readonly UniverseScreen Universe;
        internal readonly Officer Admiral;
        internal readonly Array<string> Lines = new();
        internal BlueButton OkButton, ViewButton;
        Menu2 Window;
        RectF PortraitRect;

        public PromotionPopup(UniverseScreen universe, Officer admiral) : base(universe, toPause: universe)
        {
            Universe = universe;
            Admiral = admiral;
            IsPopup = true;
            TransitionOnTime = 0.25f;
            TransitionOffTime = 0.25f;
        }

        public override void LoadContent()
        {
            var rect = new Rectangle(ScreenWidth / 2 - 300, ScreenHeight / 2 - 190, 600, 380);
            Window = Add(new Menu2(rect));
            string title = Localizer.Token(GameText.PromotionPopupTitle);
            Label(new Vector2(rect.X + rect.Width / 2f - Fonts.Laserian14.TextWidth(title) / 2f, rect.Y + 24), title, Fonts.Laserian14, Colors.Cream);
            PortraitRect = new RectF(rect.X + 25, rect.Y + 70, 100, 120);

            float room = rect.Right - 25 - (PortraitRect.Right + 20);
            Lines.Add(string.Format(Localizer.Token(GameText.PromotionPopupLine), EmpireOfficers.CadetRankName(EmpireOfficers.CadetRankCount),
                                    Admiral.Name, EmpireOfficers.RankName(1)));
            if (Admiral.TrainedUnder.NotEmpty())
                Lines.Add(string.Format(Localizer.Token(GameText.OfficerDescTrainedUnder), Admiral.TrainedUnder));
            Lines.Add(string.Format(Localizer.Token(GameText.PromotionPopupTemperament), EmpireOfficers.TemperamentName(Admiral.Temperament)));
            Lines.Add(Localizer.Token(GameText.OfficerTraitsTitle) + ":");
            Trait[] traits = Admiral.TraitsCopy();
            if (traits.Length == 0)
                Lines.Add("   " + Localizer.Token(GameText.OfficerNone));
            foreach (Trait trait in traits)
                if (OfficersScreen.TraitLine(trait) is { } line)
                    Lines.Add("   " + FleetDesignScreen.Shorten(Fonts.Arial12, line, room - 20));
            for (int i = 0; i < Lines.Count; ++i)
                Lines[i] = FleetDesignScreen.Shorten(Fonts.Arial12Bold, Lines[i], room);

            OkButton = Add(new BlueButton(new Vector2(rect.X + 25, rect.Bottom - 55), GameText.Ok));
            OkButton.OnClick = _ => ExitScreen();
            ViewButton = Add(new BlueButton(new Vector2(rect.X + 225, rect.Bottom - 55), GameText.PromotionPopupView));
            ViewButton.OnClick = _ =>
            {
                ExitScreen();
                ScreenManager.AddScreen(new OfficersScreen(Universe, opener: null, select: Admiral));
            };
            base.LoadContent();
        }

        public override bool HandleInput(InputState input)
        {
            if ((input.Escaped || input.RightMouseClick) && !GlobalStats.TakingInput)
            {
                ExitScreen();
                return true;
            }
            return base.HandleInput(input);
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            ScreenManager.FadeBackBufferToBlack(TransitionAlpha * 2 / 3);
            batch.SafeBegin();
            base.Draw(batch, elapsed);
            batch.DrawRectangle(PortraitRect, new Color(118, 102, 67)); // portraits come in stage 7
            string portrait = Localizer.Token(GameText.OfficerPortrait);
            batch.DrawString(Fonts.Arial12, portrait, new Vector2(PortraitRect.CenterX - Fonts.Arial12.TextWidth(portrait) / 2f,
                                                                  PortraitRect.CenterY - Fonts.Arial12.LineSpacing / 2f), Color.Gray);
            var cursor = new Vector2(PortraitRect.Right + 20, PortraitRect.Y);
            for (int i = 0; i < Lines.Count; ++i)
            {
                batch.DrawString(i == 0 ? Fonts.Arial14Bold : Fonts.Arial12Bold, Lines[i], cursor, i == 0 ? Colors.Cream : Color.LightGray);
                cursor.Y += (i == 0 ? Fonts.Arial14Bold.LineSpacing : Fonts.Arial12Bold.LineSpacing) + 4;
            }
            batch.SafeEnd();
        }
    }
}

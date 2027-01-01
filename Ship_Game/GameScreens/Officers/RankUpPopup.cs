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
    // the rank-up popup: one admiral's details, its waiting rank's perks as the choice buttons, Confirm and Later;
    // opened by a rank-up or perk choice notification or a gold "!" badge, never by itself; the game waits while it is open
    public sealed class RankUpPopup : OfficersScreen
    {
        internal BlueButton ConfirmButton, LaterButton;
        internal readonly Array<PerkBranch> Chosen = new(); // the picks Confirm makes
        internal string AutoPickLine => AutoPickText;

        public RankUpPopup(UniverseScreen universe, GameScreen opener, Officer admiral)
            : base(universe, opener, admiral, null, perkPopup: true)
        {
        }

        // the popup on this admiral while a perk choice waits, else the Officers screen on it
        public static void Open(UniverseScreen universe, GameScreen opener, Officer admiral)
        {
            bool waiting = admiral != null && AdmiralPerks.NextChoiceRank(admiral) != 0;
            universe.ScreenManager.AddScreen(waiting ? new RankUpPopup(universe, opener, admiral)
                                                     : new OfficersScreen(universe, opener, admiral));
        }

        protected override void AddModeButtons(float buttonsY)
        {
            ConfirmButton = Add(new BlueButton(new Vector2(Details.X + 15, buttonsY), GameText.OfficerPerkConfirm));
            LaterButton = Add(new BlueButton(new Vector2(Details.X + 15 + 190, buttonsY), GameText.OfficerPerkLater));
            ConfirmButton.OnClick = _ => ConfirmPicks();
            LaterButton.OnClick = _ => ExitScreen();
        }

        protected override void AdmiralShown()
        {
            AssignButton.Visible = LockButton.Visible = PoolButton.Visible = GoButton.Visible = false;
            ConfirmButton.Enabled = PicksLeft > 0 && Chosen.Count == PicksLeft;
        }

        protected override string ChooseLine(int pending, int left, int turnsLeft)
            => left > 1 ? string.Format(Localizer.Token(GameText.OfficerPopupChooseTwo), pending, left)
                        : string.Format(Localizer.Token(GameText.OfficerPopupChoose), pending);

        // a pick no longer open (chosen meanwhile) is dropped
        protected override void PendingChoiceShown(Officer a, int pending)
        {
            for (int i = Chosen.Count - 1; i >= 0; --i)
                if (AdmiralPerks.Of(pending, Chosen[i]) is not { } open || AdmiralPerks.Has(a, open))
                    Chosen.RemoveAt(i);
        }

        // a perk button marks the pick; with one pick to make, a click on another perk moves it there
        internal override void OnPerkButton(PerkBranch branch)
        {
            if (Chosen.Contains(branch))
                Chosen.Remove(branch);
            else
            {
                if (Chosen.Count >= PicksLeft && Chosen.Count > 0)
                    Chosen.RemoveAt(0);
                Chosen.Add(branch);
            }
            ConfirmButton.Enabled = PicksLeft > 0 && Chosen.Count == PicksLeft;
        }

        // Confirm: its picks, in order, on the sim thread, then it closes
        internal void ConfirmPicks()
        {
            if (Selected is not { } a || Chosen.Count != PicksLeft || PicksLeft == 0)
                return;
            PerkBranch[] picks = Chosen.ToArray();
            Universe.RunOnSimThread(() =>
            {
                foreach (PerkBranch branch in picks)
                    EmpireOfficers.PickPerk(Player, a, branch);
            });
            ExitScreen();
        }

        SubTexture Star;

        // a gold frame on each perk picked, a star on the one the temperament favors, and the auto-pick line
        protected override void DrawOverDetails(SpriteBatch batch)
        {
            Star ??= ResourceManager.Texture("UI/icon_star");
            for (int c = 0; c < 3; ++c)
            {
                UIButton button = PerkButtons[c];
                if (!button.Visible)
                    continue;
                var r = new RectF(button.X - 2, button.Y - 2, button.Width + 4, button.Height + 4);
                if (Chosen.Contains(Branches[c]))
                {
                    batch.DrawRectangle(r, Color.Gold);
                    batch.DrawRectangle(new RectF(r.X + 1, r.Y + 1, r.W - 2, r.H - 2), Color.Gold);
                }
                if (Branches[c] == Favored)
                    batch.Draw(Star, new Rectangle((int)(button.X + button.Width - 20), (int)button.Y + 6, 14, 13), Color.Gold);
            }
            if (AutoPickText != null)
                batch.DrawString(Fonts.Arial12Bold, AutoPickText, new Vector2(LaterButton.X + LaterButton.Width + 20, LaterButton.Y + 8), Color.Orange);
        }
    }
}

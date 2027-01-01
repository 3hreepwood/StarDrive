using System;
using System.Linq;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDGraphics.Input;
using SDUtils;
using Ship_Game.Fleets;
using Ship_Game.Officers;
using Ship_Game.UI;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;

// ReSharper disable once CheckNamespace
namespace Ship_Game
{
    // the player's admirals under the Admirals rule: a roster on the left (All / Commanding / Pool / Away) with the
    // service record of the selected admiral below it, and on the right its rank, command, perks and the player's orders.
    // Opened from the fleet screen's Officers button (or O there), and by a click on a perk choice notification. The
    // orders run on the sim thread; the screen shows the admirals again only when an officer event happened or the turn
    // moved on, not each frame
    public sealed class OfficersScreen : GameScreen
    {
        public override bool HelpKeyOpensCodex => true;

        public readonly UniverseScreen Universe;
        readonly GameScreen Opener; // the fleet screen, closed too by Go to fleet
        Empire Player => Universe.Player;
        static readonly Color PanelBackground = new(23, 20, 14);

        internal Officer Selected { get; private set; }
        readonly Cadet OpenOnCadet; // opened on a cadet, from its row on the fleet screen: the Cadets tab, with it selected

        // the rank-up popup: only this admiral's details, its waiting rank's perks as the choice buttons, Confirm and
        // Later; opened by a click on a rank-up or perk choice notification or on a gold "!" badge, never by itself
        internal readonly bool PerkPopup;
        internal BlueButton ConfirmButton, LaterButton;
        internal readonly Array<PerkBranch> Chosen = new(); // the popup's picks, made by Confirm
        int PicksLeft, AutoPickTurnsLeft;
        string AutoPickText;
        internal string AutoPickLine => AutoPickText; // "Auto-picks in N turns", beside Confirm and Later
        PerkBranch Favored; // the branch the admiral's temperament favors, marked with a star
        UILabel RecordLabel;
        RectF PortraitBadge; // the gold "!" on the portrait while a perk choice waits
        internal Cadet SelectedCadet { get; private set; } // a cadet of the Cadets tab, instead of an admiral
        internal string ShownName => NameText; // "Jones, Bold"
        internal string ShownRank => RankText; // "Ensign, rank 2"
        internal int TabIndex => Roster.SelectedIndex;
        internal ScrollList<OfficerListItem> RosterList => Roster.List;

        Menu2 Window;
        SubmenuScrollList<OfficerListItem> Roster;
        UITextBox Record;
        RectF Details;
        UIPanel FleetPickPanel;
        ScrollList<OfficerFleetPickItem> FleetPick;

        internal BlueButton AssignButton, LockButton, PoolButton, GoButton;
        internal readonly UIButton[] PerkButtons = new UIButton[3];

        // what is shown, made in Refresh
        int ShownVersion = -1;
        float ShownStarDate = -1f;
        string HeaderText = "";
        string NameText, RankText, XpText, FleetText, AboardText, BonusText, ChooseText;
        internal SubTexture Face; // the selected officer's face, found as its details are made; null without one
        bool PerkChoiceWaiting; // the selected admiral has a perk to choose, as of its details
        string DescText; // the officer's description, wrapped, under its name and rank
        string TraitsTitle; // "Traits", or for a cadet "Traits (active once promoted)"
        string[] TraitLines = Empty<string>.Array; // each trait at its strength and the admiral it was learned from
        internal string[] ShownTraits => TraitLines;
        int DescTraits = -1; // the cadet's traits its description was made with
        object DescFor; // the officer and the numbers it was made from, so it is made again only when they change
        (Temperament, int, int, int, int, int, int) DescKey;
        internal string ShownDescription => DescText;
        float XpShare;
        int Stars; // the admiral's rank, or the cadet's level
        bool ShowsPerks; // an admiral's perks; a cadet has none
        readonly PerkCell[,] Cells = new PerkCell[EmpireOfficers.MaxRank, 3];
        RectF PortraitRect, XpBarRect, CommandRect, PerksRect;

        struct PerkCell
        {
            public AdmiralPerk Perk;
            public RectF Rect;
            public Color Color;
        }

        static readonly PerkBranch[] Branches = { PerkBranch.Tactical, PerkBranch.Defensive, PerkBranch.Command };

        public OfficersScreen(UniverseScreen universe, GameScreen opener, Officer select = null, Cadet selectCadet = null,
                              bool perkPopup = false)
            : base(universe, toPause: universe)
        {
            Universe = universe;
            Opener = opener;
            Selected = select;
            OpenOnCadet = selectCadet;
            PerkPopup = perkPopup && select != null;
            IsPopup = true;
            TransitionOnTime = 0.25f;
            TransitionOffTime = 0.25f;
        }

        public override void LoadContent()
        {
            int height = Math.Min(ScreenHeight - 80, PerkPopup ? 760 : 820); // the popup fits all 8 rank rows and the reach line
            int width = PerkPopup ? 860 : 1240;
            Window = Add(new Menu2(new Rectangle(ScreenWidth / 2 - width / 2, ScreenHeight / 2 - height / 2, width, height)));
            RectF w = new(Window.X, Window.Y, Window.Width, Window.Height);
            CloseButton(w.Right - 40, w.Y + 20);
            string title = Localizer.Token(PerkPopup ? GameText.OfficerPerkPopupTitle : GameText.OfficersScreenTitle);
            Label(new Vector2(w.CenterX - Fonts.Laserian14.TextWidth(title) / 2f, w.Y + 26), title, Fonts.Laserian14, Colors.Cream);

            float top = w.Y + 80;
            float bottom = w.Bottom - 20;
            var left = new RectF(w.X + 20, top, 400, (bottom - top) * 0.55f);
            LocalizedText[] tabs = { GameText.OfficersTabAll, GameText.OfficersTabCommanding, GameText.OfficersTabPool, GameText.OfficersTabAway,
                                     GameText.OfficersTabCadets };
            Roster = Add(new SubmenuScrollList<OfficerListItem>(left, tabs, OfficerListItem.RowHeight));
            Roster.SetBackground(PanelBackground);
            Roster.SelectedIndex = 0;
            Roster.OnTabChange = _ => ShowRoster();
            Roster.List.EnableItemHighlight = true;
            Roster.List.OnClick = item =>
            {
                if (item.Cadet != null) SelectCadet(item.Cadet);
                else if (item.PerkWaiting && item.BadgeRect.HitTest(Input.CursorPosition)) OpenPerkPopup(Universe, this, item.Admiral);
                else Select(item.Admiral);
            };
            Roster.Visible = !PerkPopup;

            var recordRect = new RectF(left.X, left.Bottom + 34, left.W, bottom - left.Bottom - 34);
            RecordLabel = Label(new Vector2(recordRect.X, recordRect.Y - 24), Localizer.Token(GameText.OfficerServiceRecord), Fonts.Arial14Bold, Colors.Cream);
            Record = Add(new UITextBox(recordRect));
            RecordLabel.Visible = Record.Visible = !PerkPopup;

            Details = PerkPopup ? new RectF(w.X + 20, top, w.W - 40, bottom - top) // the popup: the details alone
                                : new RectF(left.Right + 20, top, w.Right - left.Right - 40, bottom - top);
            Add(new UIPanel(Details, PanelBackground));
            Add(new DetailsText(this)); // under the buttons and the fleet list added after it
            PortraitRect = new RectF(Details.X + 15, Details.Y + 15, 100, 120);
            XpBarRect = new RectF(PortraitRect.Right + 15, PortraitRect.Y + 92, 300, 12);
            CommandRect = new RectF(Details.X + 15, PortraitRect.Bottom + 27, Details.W - 30, 110); // below the description
            float buttonsY = Details.Bottom - 45; // the perks fill the room between the command and the buttons
            float perksH = Math.Min(52 + EmpireOfficers.MaxRank * 26 + 26 + ReachLineH, buttonsY - 10 - (CommandRect.Bottom + 10));
            PerksRect = new RectF(Details.X + 15, CommandRect.Bottom + 10, Details.W - 30, perksH);
            AssignButton = Add(new BlueButton(new Vector2(Details.X + 15, buttonsY), GameText.OfficerAssign));
            LockButton = Add(new BlueButton(new Vector2(Details.X + 15 + 190, buttonsY), GameText.OfficerLock));
            PoolButton = Add(new BlueButton(new Vector2(Details.X + 15 + 380, buttonsY), GameText.OfficerSendToPool));
            GoButton = Add(new BlueButton(new Vector2(Details.X + 15 + 570, buttonsY), GameText.OfficerGoToFleet));
            AssignButton.Tooltip = GameText.OfficerAssignTip;
            LockButton.Tooltip = GameText.OfficerLockTip;
            GoButton.Tooltip = GameText.OfficerGoTip;
            AssignButton.OnClick = _ => ShowFleetPick(!FleetPickPanel.Visible);
            LockButton.OnClick = _ => ToggleLock();
            PoolButton.OnClick = _ => TogglePool();
            GoButton.OnClick = _ => GoToFleet();
            if (PerkPopup) // Confirm makes the picks, Later closes; the game waits while the popup is open
            {
                ConfirmButton = Add(new BlueButton(new Vector2(Details.X + 15, buttonsY), GameText.OfficerPerkConfirm));
                LaterButton = Add(new BlueButton(new Vector2(Details.X + 15 + 190, buttonsY), GameText.OfficerPerkLater));
                ConfirmButton.OnClick = _ => ConfirmPicks();
                LaterButton.OnClick = _ => ExitScreen();
            }

            for (int i = 0; i < 3; ++i)
            {
                PerkBranch branch = Branches[i];
                PerkButtons[i] = Add(new UIButton(ButtonStyle.Medium, ""));
                PerkButtons[i].OnClick = _ => OnPerkButton(branch);
                PerkButtons[i].Visible = false;
            }

            // the fleets to assign to, over the perks while open
            FleetPickPanel = Add(new UIPanel(new RectF(Details.X + 15, CommandRect.Y, 440, PerksRect.Bottom - CommandRect.Y), PanelBackground));
            FleetPickPanel.Visible = false;
            FleetPick = Add(new ScrollList<OfficerFleetPickItem>(new RectF(FleetPickPanel.X + 5, FleetPickPanel.Y + 28,
                                                                           FleetPickPanel.Width - 10, FleetPickPanel.Height - 33), 24));
            FleetPick.EnableItemHighlight = true;
            FleetPick.OnClick = item =>
            {
                if (SelectedCadet != null) AssignCadetTo(item.Fleet, item.Flank);
                else AssignTo(item.Fleet);
            };
            FleetPick.Visible = false;

            Refresh();
            if (OpenOnCadet != null && CadetList.ContainsRef(OpenOnCadet))
            {
                ShowTab(CadetsTab);
                SelectCadet(OpenOnCadet);
            }
            base.LoadContent();
        }

        public override void Update(float fixedDeltaTime)
        {
            // an officer event or a new turn: the admirals are shown again
            if (Player.Officers is { } officers && (officers.Version != ShownVersion || Universe.UState.StarDate != ShownStarDate))
                Refresh();
            base.Update(fixedDeltaTime);
        }

        Officer[] Admirals => Player.Officers?.All.ToArray() ?? Empty<Officer>.Array;
        Cadet[] CadetList => Player.Officers?.Cadets.ToArray() ?? Empty<Cadet>.Array;

        // the roster, the header and the selected admiral's details, from the admirals as they are now
        internal void Refresh()
        {
            EmpireOfficers officers = Player.Officers;
            ShownVersion = officers?.Version ?? 0;
            ShownStarDate = Universe.UState.StarDate;
            Officer[] all = Admirals;
            if (Selected != null && !all.ContainsRef(Selected))
                Selected = null;
            if (SelectedCadet != null && !CadetList.ContainsRef(SelectedCadet))
                SelectedCadet = null;
            if (Selected == null && SelectedCadet == null && all.Length > 0)
                Selected = all[0];
            HeaderText = Header(Player);

            ShowRoster();
            ShowDetails();
        }

        // "Admirals 3 / 20   Cadets in the pool: 1 / 4   Next cadet: in 12 turns   Training: 1 cadet / 40 turns"
        internal static string Header(Empire player)
        {
            EmpireOfficers officers = player.Officers;
            int turns = officers?.TurnsToNextCadet(player) ?? 0;
            string next = turns > 0 ? string.Format(Localizer.Token(GameText.OfficersInTurns), turns) : "-";
            return string.Format(Localizer.Token(GameText.OfficersCount), (officers?.All.Count ?? 0) - (officers?.Prisoners ?? 0), EmpireOfficers.AdmiralLimit(player)) + "     "
                 + string.Format(Localizer.Token(GameText.OfficersCadetsCount), officers?.CadetsInPool ?? 0, ResourceManager.OfficerSettings.MaxCadetsInPool) + "     "
                 + string.Format(Localizer.Token(GameText.OfficersNextCadet), next) + "     "
                 + string.Format(Localizer.Token(GameText.OfficersTraining), TurnsPerCadet(player));
        }

        // the turns the capital takes to train a cadet at its current rate, its techs' and buildings' bonuses included
        internal static int TurnsPerCadet(Empire player)
            => Math.Max(1, (int)Math.Round(1f / (player.Officers?.CadetsThisTurn(player) ?? EmpireOfficers.CadetsPerTurn(player))));

        // a cadet's place: in the cadet pool, or its fleet, flank and ship
        internal static string StatusOf(Cadet cadet)
        {
            if (cadet.InPool || cadet.Fleet == null)
                return Localizer.Token(cadet.Held ? GameText.OfficerStatusHeld : GameText.CadetStatusPool);
            FleetFlank flank = cadet.Fleet.FlankOf(cadet.Ship);
            return string.Format(Localizer.Token(GameText.CadetStatusAboard), cadet.Fleet.Name,
                                 EmpireOfficers.FlankName(flank == FleetFlank.None ? FleetFlank.Center : flank), cadet.Ship.Name);
        }

        // the status of an admiral in the roster: its fleet and ship count, in the pool, or away and back in N turns
        internal static string StatusOf(Empire player, Officer admiral, float starDate, out bool away)
        {
            away = !EmpireOfficers.IsAvailable(admiral, starDate);
            if (away && admiral.HeldBy != null)
                return string.Format(Localizer.Token(GameText.OfficerStatusPrisoner), admiral.HeldBy.data.Traits.Plural, TurnsUntil(admiral.AwayUntil, starDate));
            if (away)
                return string.Format(Localizer.Token(GameText.OfficerStatusAway), TurnsUntil(admiral.AwayUntil, starDate));
            if (EmpireOfficers.FleetOf(player, admiral) is { } fleet)
                return string.Format(Localizer.Token(GameText.OfficerStatusFleet), fleet.Name, fleet.Ships.Count);
            return Localizer.Token(admiral.Held ? GameText.OfficerStatusHeld : GameText.OfficerStatusPool);
        }

        static int TurnsUntil(float starDate, float now) => Math.Max(0, (int)Math.Round((starDate - now) * 10f));

        // the admirals of the tab: All, Commanding, Pool or Away; the highest rank first
        internal bool InTab(Officer admiral, int tab, float starDate)
        {
            bool away = !EmpireOfficers.IsAvailable(admiral, starDate);
            bool leads = EmpireOfficers.FleetOf(Player, admiral) != null;
            return tab switch
            {
                1 => leads,
                2 => !leads && !away,
                3 => away,
                _ => true,
            };
        }

        void ShowRoster()
        {
            float now = Universe.UState.StarDate;
            Officer[] all = Admirals;
            Array.Sort(all, (a, b) => a.Rank != b.Rank ? b.Rank.CompareTo(a.Rank) : string.CompareOrdinal(a.Name, b.Name));
            Roster.List.Reset();
            if (Roster.SelectedIndex == CadetsTab)
            {
                Cadet[] cadets = CadetList;
                Array.Sort(cadets, (a, b) => a.Level != b.Level ? b.Level.CompareTo(a.Level) : string.CompareOrdinal(a.Name, b.Name));
                foreach (Cadet cadet in cadets)
                    Roster.List.AddItem(new OfficerListItem(cadet, StatusOf(cadet)) { Selected = cadet == SelectedCadet });
                return;
            }
            foreach (Officer admiral in all)
            {
                if (!InTab(admiral, Roster.SelectedIndex, now))
                    continue;
                string status = StatusOf(Player, admiral, now, out bool away);
                Roster.List.AddItem(new OfficerListItem(admiral, status, away) { Selected = admiral == Selected });
            }
        }

        internal const int CadetsTab = 4;

        internal void ShowTab(int tab) => Roster.SelectedIndex = tab; // as a click on the tab

        internal void Select(Officer admiral)
        {
            Selected = admiral;
            SelectedCadet = null;
            foreach (OfficerListItem item in Roster.List.AllEntries)
                item.Selected = item.Admiral == admiral && admiral != null;
            ShowFleetPick(false);
            ShowDetails();
        }

        internal void SelectCadet(Cadet cadet)
        {
            SelectedCadet = cadet;
            Selected = null;
            foreach (OfficerListItem item in Roster.List.AllEntries)
                item.Selected = item.Cadet == cadet && cadet != null;
            ShowFleetPick(false);
            ShowDetails();
        }

        internal static string RankName(int rank) => EmpireOfficers.RankName(rank); // from the rank file

        // "Jones, Bold", or with a nickname "Jones, the Lion of Vega (Bold)"
        internal static string NameLine(Officer a)
            => a.Nickname is { } nickname ? $"{a.Name}, {nickname} ({EmpireOfficers.TemperamentName(a.Temperament)})"
                                          : $"{a.Name}, {EmpireOfficers.TemperamentName(a.Temperament)}";

        float DescriptionWidth => Details.Right - 15 - XpBarRect.X;

        // the Traits column, right of the command lines: each trait on a line, cut with "..." to fit
        void ShowTraits(Trait[] traits, bool active)
        {
            TraitsTitle = Localizer.Token(active ? GameText.OfficerTraitsTitle : GameText.CadetTraitsInactive);
            float room = CommandRect.W * 0.42f;
            if (traits.Length == 0)
            {
                TraitLines = new[] { Localizer.Token(GameText.OfficerNone) };
                return;
            }
            var lines = new Array<string>();
            foreach (Trait trait in traits)
                if (TraitLine(trait) is { } line)
                    lines.Add(FleetDesignScreen.Shorten(Fonts.Arial12, line, room));
            TraitLines = lines.ToArray();
        }

        // "Focused Fire (25% strength), learned from Adm. Jones", or a trait of its own effect: "Veteran Crews: +10% experience, ..."
        internal static string TraitLine(Trait trait)
        {
            if (AdmiralPerks.Find(trait.PerkId) is not { } perk)
                return null; // a perk a mod removed
            if (perk.TraitEffect.NotEmpty())
            {
                string effect = perk.TraitEffect == "Ship Experience Bonus" ? Localizer.Token(GameText.OfficerBonusXp) : perk.TraitEffect;
                return string.Format(Localizer.Token(GameText.OfficerTraitLineAs), perk.Name, (int)Math.Round(perk.TraitAmount * 100f), effect, trait.From);
            }
            return string.Format(Localizer.Token(GameText.OfficerTraitLine), perk.Name, (int)Math.Round(ResourceManager.OfficerSettings.TraitStrength * 100f), trait.From);
        }

        void ShowDetails()
        {
            Officer a = Selected;
            foreach (UIButton b in PerkButtons)
                b.Visible = false;
            ChooseText = null;
            Record.Clear();
            for (int r = 0; r < EmpireOfficers.MaxRank; ++r)
                for (int c = 0; c < 3; ++c)
                    Cells[r, c] = default;
            if (SelectedCadet != null)
            {
                ShowCadetDetails(SelectedCadet);
                return;
            }
            bool any = a != null;
            ShowsPerks = any;
            PerkChoiceWaiting = any && AdmiralPerks.NextChoiceRank(a) != 0;
            AssignButton.Text = GameText.OfficerAssign;
            AssignButton.Tooltip = GameText.OfficerAssignTip;
            AssignButton.Visible = LockButton.Visible = PoolButton.Visible = GoButton.Visible = any;
            if (!any)
            {
                NameText = Localizer.Token(GameText.OfficersNoAdmirals);
                RankText = XpText = FleetText = AboardText = BonusText = TraitsTitle = null;
                return;
            }

            float now = Universe.UState.StarDate;
            NameText = NameLine(a);
            Face = OfficerPortraits.Of(Player, a.Name, a.Race);
            Stars = a.Rank;
            var key = OfficerDescription.Key(a);
            if (DescFor != a || !DescKey.Equals(key))
            {
                DescFor = a;
                DescKey = key;
                DescText = Fonts.Arial12.ParseText(OfficerDescription.Of(a), DescriptionWidth);
            }
            RankText = string.Format(Localizer.Token(GameText.OfficerRankLine), RankName(a.Rank), a.Rank);
            if (a.Rank >= EmpireOfficers.MaxRank)
            {
                XpText = string.Format(Localizer.Token(GameText.OfficerXpTop), (int)a.Experience);
                XpShare = 1f;
            }
            else
            {
                float from = EmpireOfficers.RankXp(a.Rank), to = EmpireOfficers.RankXp(a.Rank + 1);
                XpText = string.Format(Localizer.Token(GameText.OfficerXp), (int)a.Experience, (int)to, a.Rank + 1);
                XpShare = to > from ? ((a.Experience - from) / (to - from)).Clamped(0f, 1f) : 0f;
            }

            Fleet fleet = EmpireOfficers.FleetOf(Player, a);
            string none = Localizer.Token(GameText.OfficerNone);
            FleetText = string.Format(Localizer.Token(GameText.OfficerFleet), StatusOf(Player, a, now, out _));
            AboardText = string.Format(Localizer.Token(GameText.OfficerAboard), fleet?.AdmiralShip?.Name ?? none);
            string bonuses = fleet != null ? BonusesOf(fleet) : none;
            BonusText = Fonts.Arial12Bold.ParseText(string.Format(Localizer.Token(GameText.OfficerBonuses), bonuses), CommandRect.W * 0.55f);
            ShowTraits(a.TraitsCopy(), active: true);

            ShowPerks(a, now);

            bool available = EmpireOfficers.IsAvailable(a, now);
            AssignButton.Enabled = available;
            LockButton.Text = a.Locked ? GameText.OfficerUnlock : GameText.OfficerLock;
            LockButton.Enabled = fleet != null;
            PoolButton.Text = a.Held ? GameText.OfficerReturnToDuty : GameText.OfficerSendToPool;
            PoolButton.Tooltip = a.Held ? GameText.OfficerReturnTip : GameText.OfficerPoolTip;
            GoButton.Enabled = fleet is { Ships.Count: > 0 };
            if (PerkPopup)
            {
                AssignButton.Visible = LockButton.Visible = PoolButton.Visible = GoButton.Visible = false;
                ConfirmButton.Enabled = PicksLeft > 0 && Chosen.Count == PicksLeft;
            }

            RecordLine[] record = a.RecordCopy();
            for (int i = record.Length - 1; i >= 0; --i) // newest first
                Record.AddLine(record[i].Sentence(), Fonts.Arial12, Color.LightGray);
        }

        // the selected cadet: its temperament, level, experience to the next level, where it is, and its orders
        void ShowCadetDetails(Cadet c)
        {
            ShowsPerks = false;
            PerkChoiceWaiting = false;
            NameText = $"{c.Name}, {EmpireOfficers.TemperamentName(c.Temperament)}";
            Face = OfficerPortraits.Of(Player, c.Name, c.Race);
            Stars = c.Level;
            Trait[] traits = c.TraitsCopy();
            if (DescFor != c || DescTraits != traits.Length)
            {
                DescFor = c;
                DescTraits = traits.Length;
                DescText = Fonts.Arial12.ParseText(OfficerDescription.Of(c), DescriptionWidth);
            }
            ShowTraits(traits, active: false);
            RankText = string.Format(Localizer.Token(GameText.OfficerRankLine), EmpireOfficers.CadetRankName(c.Level), c.Level);
            if (EmpireOfficers.ReadyForPromotion(c))
            {
                XpText = string.Format(Localizer.Token(GameText.CadetXpReady), (int)c.Experience);
                XpShare = 1f;
            }
            else
            {
                float from = EmpireOfficers.CadetLevelXp(c.Level), to = EmpireOfficers.CadetLevelXp(c.Level + 1);
                string next = c.Level < EmpireOfficers.CadetRankCount ? EmpireOfficers.CadetRankName(c.Level + 1) : RankName(1); // then Commodore
                XpText = string.Format(Localizer.Token(GameText.CadetXp), (int)c.Experience, (int)to, next);
                XpShare = to > from ? ((c.Experience - from) / (to - from)).Clamped(0f, 1f) : 0f;
            }
            FleetText = StatusOf(c);
            AboardText = "";
            BonusText = "";
            AssignButton.Text = GameText.CadetAssign;
            AssignButton.Tooltip = default;
            AssignButton.Visible = PoolButton.Visible = GoButton.Visible = LockButton.Visible = true;
            AssignButton.Enabled = true;
            LockButton.Text = c.Locked ? GameText.OfficerUnlock : GameText.OfficerLock;
            LockButton.Enabled = !c.InPool; // a cadet placed by hand is locked; the automatic placement never moves it
            PoolButton.Text = c.Held ? GameText.OfficerReturnToDuty : GameText.OfficerSendToPool;
            PoolButton.Tooltip = default;
            PoolButton.Enabled = !c.InPool || c.Held;
            GoButton.Enabled = c.Fleet is { Ships.Count: > 0 };
            RecordLine[] record = c.RecordCopy();
            for (int i = record.Length - 1; i >= 0; --i) // newest first
                Record.AddLine(record[i].Sentence(), Fonts.Arial12, Color.LightGray);
        }

        // the fleet's active bonuses, in words: its ships' experience bonus (rank and perks) and each perk's bonus
        internal static string BonusesOf(Fleet fleet)
        {
            var parts = new Array<string>();
            void Add(GameText name, float share)
            {
                if (share > 0f)
                    parts.Add(string.Format(Localizer.Token(GameText.OfficerBonusPercent), Localizer.Token(name), (int)Math.Round(share * 100f)));
            }
            Add(GameText.OfficerBonusXp, fleet.OfficerXpBonus);
            if (fleet.OfficerBonus is { } b)
            {
                Add(GameText.OfficerBonusDamage, b.Damage);
                Add(GameText.OfficerBonusRange, b.Range);
                Add(GameText.OfficerBonusAim, b.Accuracy);
                Add(GameText.OfficerBonusFireRate, b.FireRate);
                Add(GameText.OfficerBonusRepair, b.Repair);
                Add(GameText.OfficerBonusStl, b.StlSpeed);
                Add(GameText.OfficerBonusFtl, b.FtlSpeed);
                Add(GameText.OfficerBonusShields, b.ShieldPower);
                Add(GameText.OfficerBonusRecharge, b.ShieldRecharge);
                Add(GameText.OfficerBonusHull, b.Hull);
                Add(GameText.OfficerBonusLastStand, b.LastStand);
                Add(GameText.OfficerBonusSensors, b.SensorRange);
                Add(GameText.OfficerBonusTurn, b.TurnRate);
                Add(GameText.OfficerBonusEcm, b.Ecm);
                Add(GameText.OfficerBonusOrdnance, b.OrdnanceCapacity);
                Add(GameText.OfficerBonusResupply, b.OrdnanceResupply);
                Add(GameText.OfficerBonusBoarding, b.BoardingDefense);
                Add(GameText.OfficerBonusHangar, b.HangarSpeed);
                Add(GameText.OfficerBonusCombatRepair, b.CombatRepair);
                if (b.FtlSpool > 0f)
                    parts.Add(string.Format(Localizer.Token(GameText.OfficerBonusMinusPercent), Localizer.Token(GameText.OfficerBonusSpool),
                                            (int)Math.Round(b.FtlSpool * 100f)));
                if (b.VeteranLevels > 0)
                    parts.Add(string.Format(Localizer.Token(GameText.OfficerBonusVeteran), b.VeteranLevels));
            }
            return parts.IsEmpty ? Localizer.Token(GameText.OfficerNone) : string.Join(", ", parts);
        }

        // the rank rows that fit, from FirstRow; the list scrolls with the mouse wheel when not all ten fit
        internal int RowsShown => Math.Clamp((int)((PerksRect.H - 52 - 26 - ReachLineH) / 26), 1, EmpireOfficers.MaxRank);
        const float ReachLineH = 18f; // the line under the perks: which flanks they reach
        internal int FirstRow { get; private set; }

        // rank by rank, the chosen perks bright, the others dimmed, ranks not reached darker; a choice waiting shows the
        // perks still to choose as buttons, one of three below AdmiralTwoPerksFromRank, two from it on. The rows shown
        // move to the choice waiting, else to the admiral's rank
        void ShowPerks(Officer a, float now, bool scrollToRank = true)
        {
            float colW = (PerksRect.W - 60) / 3f;
            int pending = AdmiralPerks.NextChoiceRank(a);
            Favored = Temperaments.BranchOf(a.Temperament); // its perk is starred, before the buttons are made
            if (scrollToRank)
                FirstRow = Math.Clamp((pending != 0 ? pending : a.Rank) - RowsShown, 0, EmpireOfficers.MaxRank - RowsShown);
            RowsText = $"{FirstRow + 1}-{FirstRow + RowsShown} / {EmpireOfficers.MaxRank}";
            for (int r = 0; r < EmpireOfficers.MaxRank; ++r)
                for (int c = 0; c < 3; ++c)
                    Cells[r, c] = default;
            for (int row = 0; row < RowsShown; ++row)
            {
                int r = FirstRow + row;
                int rank = r + 1;
                bool done = AdmiralPerks.TakenAt(a, rank) >= AdmiralPerks.PicksAt(rank);
                for (int c = 0; c < 3; ++c)
                {
                    AdmiralPerk perk = AdmiralPerks.Of(rank, Branches[c]);
                    var rect = new RectF(PerksRect.X + 60 + c * colW, PerksRect.Y + 52 + row * 26, colW - 8, 24);
                    bool has = AdmiralPerks.Has(a, perk);
                    Color color = perk == null ? Color.Transparent
                                : has ? Color.Gold
                                : rank <= a.Rank && done ? new Color(110, 110, 110)
                                : rank == pending ? Color.White
                                : new Color(70, 70, 70);
                    Cells[r, c] = new PerkCell { Perk = perk, Rect = rect, Color = color };
                    if (rank == pending && perk != null && !has)
                    {
                        UIButton button = PerkButtons[c];
                        button.Text = perk.Name;
                        button.Tooltip = perk.Branch == Favored
                            ? perk.Description + "\n" + string.Format(Localizer.Token(GameText.OfficerPerkFavored), EmpireOfficers.TemperamentName(a.Temperament))
                            : perk.Description;
                        button.Pos = new Vector2(rect.X, rect.Y - 2);
                        button.Size = new Vector2(rect.W, 26);
                        button.Visible = true;
                    }
                }
            }
            PicksLeft = 0;
            AutoPickText = null;
            if (pending != 0)
            {
                int turnsLeft = a.PerkChoiceSince > 0f
                    ? TurnsUntil(a.PerkChoiceSince + ResourceManager.OfficerSettings.PerkAutoPickTurns * 0.1f, now)
                    : ResourceManager.OfficerSettings.PerkAutoPickTurns;
                int left = AdmiralPerks.PicksAt(pending) - AdmiralPerks.TakenAt(a, pending);
                PicksLeft = left;
                AutoPickTurnsLeft = turnsLeft;
                AutoPickText = string.Format(Localizer.Token(GameText.OfficerAutoPicksIn), turnsLeft);
                for (int i = Chosen.Count - 1; i >= 0; --i) // a pick no longer open (chosen meanwhile) is dropped
                    if (AdmiralPerks.Of(pending, Chosen[i]) is not { } open || AdmiralPerks.Has(a, open))
                        Chosen.RemoveAt(i);
                ChooseText = PerkPopup
                    ? (left > 1 ? string.Format(Localizer.Token(GameText.OfficerPopupChooseTwo), pending, left)
                                : string.Format(Localizer.Token(GameText.OfficerPopupChoose), pending))
                    : AdmiralPerks.PicksAt(pending) > 1
                    ? string.Format(Localizer.Token(GameText.OfficerChoosePerkTwo), pending, turnsLeft, left)
                    : string.Format(Localizer.Token(GameText.OfficerChoosePerk), pending, turnsLeft);
            }
        }

        // the mouse wheel over the perks shows the ranks above or below
        void ScrollPerks(int rows)
        {
            int first = Math.Clamp(FirstRow + rows, 0, EmpireOfficers.MaxRank - RowsShown);
            if (first == FirstRow || Selected == null)
                return;
            FirstRow = first;
            foreach (UIButton b in PerkButtons)
                b.Visible = false;
            ShowPerks(Selected, Universe.UState.StarDate, scrollToRank: false);
        }

        void ShowFleetPick(bool show)
        {
            if (FleetPickPanel == null)
                return;
            bool wasShown = FleetPick.Visible;
            FleetPickPanel.Visible = FleetPick.Visible = show && (Selected != null || SelectedCadet != null);
            foreach (UIButton b in PerkButtons) // the list covers the perks
                if (FleetPick.Visible) b.Visible = false;
            if (!FleetPick.Visible)
            {
                if (wasShown)
                    ShowDetails(); // the perk buttons again
                return;
            }
            FleetPick.Reset();
            if (SelectedCadet != null) // the flanks of the fleets, for a cadet
            {
                EmpireOfficers officers = Player.Officers;
                string hasCadet = Localizer.Token(GameText.CadetHasCadet), flagshipFlank = Localizer.Token(GameText.CadetFlagshipFlank);
                foreach (Fleet fleet in Player.ActiveFleets)
                {
                    FleetFlank flagship = fleet.FlankOf(fleet.AdmiralShip ?? fleet.CommandShip);
                    foreach (FleetFlank flank in EmpireOfficers.AllFlanks)
                    {
                        int ships = fleet.ShipsOf(flank).Count;
                        if (ships == 0)
                            continue;
                        string text = string.Format(Localizer.Token(GameText.CadetFlankRow), fleet.Name, EmpireOfficers.FlankName(flank), ships);
                        if (officers?.CadetOf(fleet, flank) is { } there && there != SelectedCadet)
                            text += $" - {hasCadet}";
                        if (flank == flagship && fleet.Admiral != null)
                            text += $" - {flagshipFlank}";
                        FleetPick.AddItem(new OfficerFleetPickItem(fleet, text) { Flank = flank });
                    }
                }
                return;
            }
            foreach (Fleet fleet in Player.ActiveFleets)
            {
                if (!EmpireOfficers.Qualifies(fleet))
                    continue;
                Officer seated = fleet.Admiral; // read once: the sim thread changes it
                string text = string.Format(Localizer.Token(GameText.OfficerStatusFleet), fleet.Name, fleet.Ships.Count)
                            + (seated != null ? $" - {seated.Name}" : "");
                FleetPick.AddItem(new OfficerFleetPickItem(fleet, text));
            }
        }

        // the player's orders, run on the sim thread; the screen shows the result after the officer event they make

        // a perk button: in the popup it marks the pick (Confirm makes it), on the Officers screen it picks at once
        internal void OnPerkButton(PerkBranch branch)
        {
            if (!PerkPopup)
            {
                PickPerk(branch);
                return;
            }
            if (Chosen.Contains(branch))
                Chosen.Remove(branch);
            else
            {
                if (Chosen.Count >= PicksLeft && Chosen.Count > 0)
                    Chosen.RemoveAt(0); // one pick: a click on another perk moves it there
                Chosen.Add(branch);
            }
            ConfirmButton.Enabled = PicksLeft > 0 && Chosen.Count == PicksLeft;
        }

        // the popup's Confirm: its picks, in order, then it closes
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

        // the rank-up popup on this admiral while a perk choice waits, else the Officers screen on it
        public static void OpenPerkPopup(UniverseScreen universe, GameScreen opener, Officer admiral)
        {
            bool waiting = admiral != null && AdmiralPerks.NextChoiceRank(admiral) != 0;
            universe.ScreenManager.AddScreen(new OfficersScreen(universe, opener, select: admiral, perkPopup: waiting));
        }

        // the gold "!" badge of an officer whose perk choice waits, at the top right of its portrait
        internal static RectF BadgeOn(RectF portrait) => new(portrait.Right - 9, portrait.Y - 5, 14, 16);

        // the officer's face in its frame (its own picture or its race's leader portrait), or the "Portrait" placeholder
        // when both are missing
        internal static void DrawPortrait(SpriteBatch batch, RectF box, SubTexture face)
        {
            if (!OfficerPortraits.Draw(batch, face, box))
            {
                string portrait = Localizer.Token(GameText.OfficerPortrait);
                batch.DrawString(Fonts.Arial12, portrait, new Vector2(box.CenterX - Fonts.Arial12.TextWidth(portrait) / 2f,
                                                                      box.CenterY - Fonts.Arial12.LineSpacing / 2f), Color.Gray);
            }
            batch.DrawRectangle(box, new Color(118, 102, 67));
        }

        internal static void DrawPerkBadge(SpriteBatch batch, RectF badge)
        {
            batch.FillRectangle(badge, Color.Gold);
            batch.DrawRectangle(badge, new Color(90, 70, 20));
            batch.DrawString(Fonts.Arial12Bold, "!", new Vector2(badge.CenterX - Fonts.Arial12Bold.TextWidth("!") / 2f, badge.Y), Color.Black);
        }

        internal void PickPerk(PerkBranch branch)
        {
            if (Selected is { } a)
                Universe.RunOnSimThread(() => EmpireOfficers.PickPerk(Player, a, branch));
        }

        internal void AssignTo(Fleet fleet)
        {
            ShowFleetPick(false);
            if (Selected is { } a)
                Universe.RunOnSimThread(() => EmpireOfficers.AssignToFleet(Player, a, fleet));
        }

        internal void AssignCadetTo(Fleet fleet, FleetFlank flank)
        {
            ShowFleetPick(false);
            if (SelectedCadet is { } c)
                Universe.RunOnSimThread(() => EmpireOfficers.AssignCadet(Player, c, fleet, flank, byPlayer: true));
        }

        internal void ToggleLock()
        {
            if (SelectedCadet is { } cadet)
            {
                Universe.RunOnSimThread(() => EmpireOfficers.SetCadetLocked(Player, cadet, !cadet.Locked));
                return;
            }
            if (Selected is { } a)
                Universe.RunOnSimThread(() => EmpireOfficers.SetLocked(Player, a, !a.Locked));
        }

        internal void TogglePool()
        {
            if (SelectedCadet is { } c)
            {
                if (c.Held)
                    Universe.RunOnSimThread(() => EmpireOfficers.ReturnCadetToDuty(Player, c));
                else
                    Universe.RunOnSimThread(() => EmpireOfficers.CadetToPool(Player, c, byPlayer: true));
                return;
            }
            if (Selected is not { } a)
                return;
            if (a.Held)
                Universe.RunOnSimThread(() => EmpireOfficers.ReturnToDuty(Player, a));
            else
                Universe.RunOnSimThread(() => EmpireOfficers.SendToPool(Player, a));
        }

        void GoToFleet()
        {
            Fleet fleet = SelectedCadet != null ? SelectedCadet.Fleet : Selected != null ? EmpireOfficers.FleetOf(Player, Selected) : null;
            if (fleet is not { Ships.Count: > 0 })
                return;
            ExitScreen();
            Opener?.ExitScreen();
            Universe.SnapViewFleet(fleet);
        }

        public override bool HandleInput(InputState input)
        {
            if ((input.KeyPressed(Keys.O) || input.Escaped || input.RightMouseClick) && !GlobalStats.TakingInput)
            {
                if (FleetPickPanel.Visible && !input.KeyPressed(Keys.O))
                {
                    ShowFleetPick(false);
                    return true;
                }
                ExitScreen();
                return true;
            }
            if (base.HandleInput(input))
                return true;
            if (!FleetPickPanel.Visible && PerksRect.HitTest(input.CursorPosition) && (input.ScrollIn || input.ScrollOut))
            {
                ScrollPerks(input.ScrollIn ? -1 : 1);
                return true;
            }
            // the portrait's gold badge: the rank-up popup on this admiral
            if (!PerkPopup && Selected != null && PortraitBadge.W > 0f && input.LeftMouseClick && PortraitBadge.HitTest(input.CursorPosition))
            {
                OpenPerkPopup(Universe, this, Selected);
                return true;
            }
            // a perk's description on hover
            for (int r = 0; r < EmpireOfficers.MaxRank; ++r)
                for (int c = 0; c < 3; ++c)
                    if (Cells[r, c].Perk is { } perk && Cells[r, c].Rect.HitTest(input.CursorPosition) && !FleetPickPanel.Visible)
                        ToolTip.CreateTooltip(perk.Description);
            return false;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            ScreenManager.FadeBackBufferToBlack(TransitionAlpha * 2 / 3);
            batch.SafeBegin();
            base.Draw(batch, elapsed); // the window, the roster, the record, the details, the buttons, the fleet list
            if (FleetPickPanel.Visible)
            {
                batch.DrawRectangle(FleetPickPanel.Rect, new Color(118, 102, 67));
                batch.DrawString(Fonts.Arial12Bold, Localizer.Token(FleetPick.NumEntries == 0 ? GameText.OfficerNoFleetToAssign
                                                                    : SelectedCadet != null ? GameText.CadetChooseFlank : GameText.OfficerChooseFleet),
                                 new Vector2(FleetPickPanel.X + 8, FleetPickPanel.Y + 6), Colors.Cream);
            }
            if (PerkPopup)
                DrawPopupPicks(batch);
            batch.SafeEnd();
        }

        // the popup: a gold frame on each perk picked, a star on the one the temperament favors, and the auto-pick line
        void DrawPopupPicks(SpriteBatch batch)
        {
            SubTexture star = ResourceManager.Texture("UI/icon_star");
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
                    batch.Draw(star, new Rectangle((int)(button.X + button.Width - 20), (int)button.Y + 6, 14, 13), Color.Gold);
            }
            if (AutoPickText != null)
                batch.DrawString(Fonts.Arial12Bold, AutoPickText, new Vector2(LaterButton.X + LaterButton.Width + 20, LaterButton.Y + 8), Color.Orange);
        }

        // the selected admiral's details, drawn from the texts Refresh made
        sealed class DetailsText : UIElementV2
        {
            readonly OfficersScreen Screen;
            public DetailsText(OfficersScreen screen) { Screen = screen; }
            public override bool HandleInput(InputState input) => false;
            public override void Draw(SpriteBatch batch, DrawTimes elapsed) => Screen.DrawDetails(batch);
        }

        void DrawDetails(SpriteBatch batch)
        {
            RectF w = new(Window.X, Window.Y, Window.Width, Window.Height);
            if (!PerkPopup)
                batch.DrawString(Fonts.Arial12Bold, HeaderText, new Vector2(w.CenterX - Fonts.Arial12Bold.TextWidth(HeaderText) / 2f, w.Y + 52), Color.LightGray);
            if (NameText == null)
                return;
            var pos = new Vector2(PortraitRect.Right + 15, PortraitRect.Y);
            batch.DrawString(Fonts.Arial20Bold, NameText, pos, Colors.Cream);
            if (RankText == null)
                return;

            DrawPortrait(batch, PortraitRect, Face);
            PortraitBadge = ShowsPerks && PerkChoiceWaiting ? BadgeOn(PortraitRect) : default;
            if (PortraitBadge.W > 0f)
                DrawPerkBadge(batch, PortraitBadge);

            pos.Y += Fonts.Arial20Bold.LineSpacing + 4;
            batch.DrawString(Fonts.Arial14Bold, RankText, pos, Color.White);
            pos.Y += Fonts.Arial14Bold.LineSpacing + 4;
            SubTexture star = ResourceManager.Texture("UI/icon_star");
            for (int i = 0; i < Stars; ++i)
                batch.Draw(star, new Rectangle((int)pos.X + 18 * i, (int)pos.Y, 16, 15), Color.White);
            batch.FillRectangle(XpBarRect, new Color(40, 35, 25));
            batch.FillRectangle(new RectF(XpBarRect.X, XpBarRect.Y, XpBarRect.W * XpShare, XpBarRect.H), new Color(190, 150, 60));
            batch.DrawRectangle(XpBarRect, new Color(118, 102, 67));
            batch.DrawString(Fonts.Arial12, XpText, new Vector2(XpBarRect.Right + 10, XpBarRect.Y - 2), Color.LightGray);
            if (DescText != null) // two sentences of who it is and what it did
                batch.DrawString(Fonts.Arial12, DescText, new Vector2(XpBarRect.X, XpBarRect.Bottom + 8), new Color(200, 190, 160));

            var cursor = new Vector2(CommandRect.X, CommandRect.Y);
            batch.DrawString(Fonts.Arial14Bold, Localizer.Token(GameText.OfficerCommand), cursor, Colors.Cream);
            cursor.Y += Fonts.Arial14Bold.LineSpacing + 4;
            batch.DrawString(Fonts.Arial12Bold, FleetText, cursor, Color.White);
            cursor.Y += Fonts.Arial12Bold.LineSpacing + 2;
            batch.DrawString(Fonts.Arial12Bold, AboardText, cursor, Color.White);
            cursor.Y += Fonts.Arial12Bold.LineSpacing + 2;
            batch.DrawString(Fonts.Arial12Bold, BonusText, cursor, Color.LightGray);
            if (TraitsTitle != null) // the Traits column, right of the command lines
            {
                var traitPos = new Vector2(CommandRect.X + CommandRect.W * 0.58f, CommandRect.Y);
                batch.DrawString(Fonts.Arial14Bold, TraitsTitle, traitPos, Colors.Cream);
                traitPos.Y += Fonts.Arial14Bold.LineSpacing + 4;
                foreach (string line in TraitLines)
                {
                    batch.DrawString(Fonts.Arial12, line, traitPos, Color.LightGray);
                    traitPos.Y += Fonts.Arial12.LineSpacing + 1;
                }
            }
            if (!ShowsPerks)
                return;

            batch.DrawString(Fonts.Arial14Bold, Localizer.Token(GameText.OfficerPerks), new Vector2(PerksRect.X, PerksRect.Y), Colors.Cream);
            float colW = (PerksRect.W - 60) / 3f;
            for (int c = 0; c < 3; ++c)
                batch.DrawString(Fonts.Arial12Bold, BranchNames[c], new Vector2(PerksRect.X + 60 + c * colW, PerksRect.Y + 28), Color.Gray);
            if (RowsShown < EmpireOfficers.MaxRank) // ranks 3-9 of 10: the wheel shows the others
                batch.DrawString(Fonts.Arial12, RowsText, new Vector2(PerksRect.Right - Fonts.Arial12.TextWidth(RowsText), PerksRect.Y + 3), Color.Gray);
            for (int row = 0; row < RowsShown; ++row)
            {
                int r = FirstRow + row;
                batch.DrawString(Fonts.Arial12Bold, RankStars[r], new Vector2(PerksRect.X, PerksRect.Y + 56 + row * 26), Color.Gray);
                for (int c = 0; c < 3; ++c)
                {
                    PerkCell cell = Cells[r, c];
                    if (cell.Perk == null || PerkButtons[c].Visible && PerkButtons[c].Pos.Y == cell.Rect.Y - 2)
                        continue; // none at this rank, or a button shows it
                    if (cell.Color == Color.Gold)
                        batch.FillRectangle(cell.Rect, new Color(90, 70, 20, 160).Premultiplied());
                    batch.DrawString(Fonts.Arial12Bold, cell.Perk.Name, new Vector2(cell.Rect.X + 4, cell.Rect.Y + 4), cell.Color);
                }
            }
            if (ChooseText != null)
                batch.DrawString(Fonts.Arial12Bold, ChooseText, new Vector2(PerksRect.X, PerksRect.Y + 56 + RowsShown * 26), Color.Orange);
            // the flanks the perks reach, under the choice line, on the Officers screen and the rank-up popup
            if (ReachLine is { } reach)
                batch.DrawString(Fonts.Arial12, reach, new Vector2(PerksRect.X, PerksRect.Y + 56 + RowsShown * 26 + ReachLineH), Color.Gray);
        }

        readonly string ReachText = Localizer.Token(GameText.OfficerPerksReach);
        internal string ReachLine => ShowsPerks ? ReachText : null; // under an admiral's perk grid

        // the rank numbers beside the perk rows, made once for the ranks of the file
        readonly string[] RankStars = Enumerable.Range(1, EmpireOfficers.MaxRank).Select(r => r.ToString()).ToArray();
        string RowsText = "";
        readonly string[] BranchNames = { Localizer.Token(GameText.PerkBranchTactical), Localizer.Token(GameText.PerkBranchDefensive),
                                          Localizer.Token(GameText.OfficerCommand) };
    }
}

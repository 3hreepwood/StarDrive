using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.Fleets;
using Ship_Game.Officers;
using Ship_Game.Ships;
using Ship_Game.UI;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;

namespace Ship_Game
{
    // Officers mode of the fleet screen, under the Admirals rule: the Officers toggle swaps the ship list on the right
    // for an officers list (Admirals / Cadets), and officers are dragged onto the fleet's ships or back to the list;
    // the view outlines each flank, tints those the admiral's perks reach, and marks the flagship and the cadets' ships.
    // Off, the screen is as it always was. The orders run on the sim thread, as the Officers screen's
    public sealed partial class FleetDesignScreen
    {
        internal bool OfficersMode { get; private set; }
        internal BlueButton OfficersScreenButton; // opens the Officers screen, while Officers is on
        internal SubmenuScrollList<FleetOfficerListItem> OfficerList;
        Vector2 OfficersTitlePos;

        // the officer being dragged from the list or picked up from its marker on the map, null when none
        object Dragged;
        bool DraggedFromMap;

        // the officers list is made again only when the officers change or the turn moves on
        int ShownOfficersVersion = -1;
        float ShownOfficersStarDate = -1f;

        // each ship's flank, worked out again only when the fleet's flanks change
        readonly Dictionary<Ship, FleetFlank> FlankOfShip = new();
        Fleet FlanksOfFleet;
        int FlanksOfVersion = -1;

        // the boxes of the flanks on the screen this frame, by FleetFlank, and the markers to pick up
        readonly RectF[] FlankBoxes = new RectF[6];
        readonly bool[] HasFlankBox = new bool[6];
        readonly Array<(RectF Rect, Cadet Cadet)> CadetMarkers = new();
        RectF FlagshipMarker;

        void CreateOfficerControls(RectF leftRect, RectF shipDesignsRect, RectF titleRect)
        {
            OfficersButton.Text = OfficersToggleText;
            OfficersButton.Tooltip = GameText.FleetOfficersToggleTip;
            OfficersButton.OnClick = (b) => SetOfficersMode(!OfficersMode);

            OfficersScreenButton = Add(new BlueButton(new(OfficersButton.X, OfficersButton.Y + 40), GameText.OfficersButton));
            OfficersScreenButton.Tooltip = GameText.OfficersButtonTip;
            OfficersScreenButton.OnClick = (b) => OpenOfficers();
            OfficersScreenButton.Visible = false;

            LocalizedText[] tabs = { GameText.FleetOfficersTabAdmirals, GameText.OfficersTabCadets };
            OfficerList = Add(new SubmenuScrollList<FleetOfficerListItem>(shipDesignsRect, tabs, FleetOfficerListItem.RowHeight));
            OfficerList.SetBackground(Colors.TransparentBlackFill);
            OfficerList.SelectedIndex = 0;
            OfficerList.OnTabChange = _ => FillOfficerList();
            OfficerList.List.EnableItemHighlight = true;
            OfficerList.List.OnDragOut = OnOfficerListDrag;
            OfficerList.Visible = false;

            string title = Localizer.Token(GameText.OfficersScreenTitle);
            OfficersTitlePos = new(titleRect.CenterX - Fonts.Laserian14.TextWidth(title) / 2f, titleRect.CenterY - Fonts.Laserian14.LineSpacing / 2);
        }

        LocalizedText OfficersToggleText => string.Format(Localizer.Token(GameText.FleetOfficersToggle),
                                                          Localizer.Token(OfficersMode ? GameText.SettingOn : GameText.SettingOff));

        // Officers on: the officers list in place of the ship list, ship designs not picked up; off: as before
        internal void SetOfficersMode(bool on)
        {
            OfficersMode = on && Universe.UState.P.EnableOfficers;
            OfficersButton.Text = OfficersToggleText;
            OfficersScreenButton.Visible = OfficersMode;
            OfficerList.Visible = OfficersMode;
            SubShips.Visible = !OfficersMode;
            ActiveShipDesign = null;
            Dragged = null;
            if (OfficersMode)
                FillOfficerList();
        }

        void UpdateOfficers()
        {
            if (!OfficersMode)
                return;
            if (Player.Officers is { } officers && (officers.Version != ShownOfficersVersion || Universe.UState.StarDate != ShownOfficersStarDate))
                FillOfficerList();
        }

        // every admiral or cadet, in the pool, leading, aboard, away or a prisoner; the highest rank first
        internal void FillOfficerList()
        {
            EmpireOfficers officers = Player.Officers;
            ShownOfficersVersion = officers?.Version ?? 0;
            ShownOfficersStarDate = Universe.UState.StarDate;
            OfficerList.List.Reset();
            if (officers == null)
                return;
            float now = Universe.UState.StarDate;
            if (OfficerList.SelectedIndex == 0)
            {
                Officer[] all = officers.All.ToArray();
                Array.Sort(all, (a, b) => a.Rank != b.Rank ? b.Rank.CompareTo(a.Rank) : string.CompareOrdinal(a.Name, b.Name));
                foreach (Officer a in all)
                {
                    string status = OfficersScreen.StatusOf(Player, a, now, out bool away);
                    OfficerList.List.AddItem(new FleetOfficerListItem(a, $"{a.Name}, {EmpireOfficers.TemperamentName(a.Temperament)}",
                                                                      $"{OfficersScreen.RankName(a.Rank)} - {status}", away));
                }
            }
            else
            {
                Cadet[] all = officers.Cadets.ToArray();
                Array.Sort(all, (a, b) => a.Level != b.Level ? b.Level.CompareTo(a.Level) : string.CompareOrdinal(a.Name, b.Name));
                foreach (Cadet c in all)
                    OfficerList.List.AddItem(new FleetOfficerListItem(c, $"{c.Name}, {EmpireOfficers.TemperamentName(c.Temperament)}",
                                                                      $"{EmpireOfficers.CadetRankName(c.Level)} - {OfficersScreen.StatusOf(c)}"));
            }
        }

        void OnOfficerListDrag(FleetOfficerListItem item, DragEvent evt, bool outside)
        {
            if (evt == DragEvent.Begin)
            {
                Dragged = item?.Officer;
                DraggedFromMap = false;
                return;
            }
            object officer = Dragged;
            Dragged = null;
            if (outside && officer != null)
                DropAt(officer, Input.CursorPosition);
        }

        // the flank of a ship of the selected fleet, None when in none
        FleetFlank FlankOf(Ship ship)
        {
            Fleet fleet = SelectedFleet;
            if (fleet != FlanksOfFleet || fleet.FlanksVersion != FlanksOfVersion)
            {
                FlankOfShip.Clear();
                foreach (FleetFlank flank in EmpireOfficers.AllFlanks)
                    foreach (Ship s in fleet.ShipsOf(flank))
                        if (s != null)
                            FlankOfShip[s] = flank;
                FlanksOfFleet = fleet;
                FlanksOfVersion = fleet.FlanksVersion;
            }
            return ship != null && FlankOfShip.TryGetValue(ship, out FleetFlank f) ? f : FleetFlank.None;
        }

        // the fleet's node under the cursor, null over none
        FleetDataNode NodeUnderCursor(Vector2 cursor)
        {
            UpdateClickableNodes();
            FleetDataNode best = null;
            float bestDistance = float.MaxValue;
            foreach (ClickableNode node in ClickableNodes)
            {
                float d = cursor.Distance(node.ScreenPos);
                if (d <= node.Radius && d < bestDistance)
                {
                    best = node.NodeToClick;
                    bestDistance = d;
                }
            }
            return best;
        }

        static bool IsAway(object officer, float now) => officer is Officer a && !EmpireOfficers.IsAvailable(a, now);

        // why the officer cannot be dropped on this node of the fleet, null when it can
        internal GameText? CannotDrop(object officer, FleetDataNode node)
        {
            if (IsAway(officer, Universe.UState.StarDate))
                return GameText.FleetDropAway;
            if (node?.Ship is not { Active: true } ship || node.Goal != null || ship.Fleet != SelectedFleet)
                return GameText.FleetDropOnAShip;
            if (officer is Officer && !EmpireOfficers.Qualifies(SelectedFleet))
                return GameText.FleetDropNoWarship;
            if (officer is Cadet && FlankOf(ship) == FleetFlank.None)
                return GameText.FleetDropOnAShip;
            return null;
        }

        void Refuse(GameText why)
        {
            GameAudio.NegativeClick();
            ToolTip.CreateTooltip(why);
        }

        void DropAt(object officer, Vector2 cursor) => DropOn(officer, NodeUnderCursor(cursor));

        // an admiral dropped on a ship of the fleet takes the fleet, locked (its admiral to the pool); a cadet boards that
        // ship's flank, locked, and the cadet there goes to the pool. False, with the "no" sound and why, when refused
        internal bool DropOn(object officer, FleetDataNode node)
        {
            if (CannotDrop(officer, node) is { } why)
            {
                Refuse(why);
                return false;
            }
            Fleet fleet = SelectedFleet;
            Empire player = Player;
            if (officer is Officer admiral)
            {
                Universe.RunOnSimThread(() => EmpireOfficers.AssignToFleet(player, admiral, fleet));
            }
            else if (officer is Cadet cadet)
            {
                FleetFlank flank = FlankOf(node.Ship);
                Universe.RunOnSimThread(() =>
                {
                    if (player.Officers?.CadetOf(fleet, flank) is { } there && there != cadet)
                        EmpireOfficers.CadetToPool(player, there, "replaced by hand");
                    EmpireOfficers.AssignCadet(player, cadet, fleet, flank, byPlayer: true);
                });
            }
            GameAudio.AcceptClick();
            return true;
        }

        // an officer dragged from the map back to the list: to the pool, held there
        internal void DropOnList(object officer)
        {
            Empire player = Player;
            if (officer is Officer admiral)
                Universe.RunOnSimThread(() => EmpireOfficers.SendToPool(player, admiral));
            else if (officer is Cadet cadet)
                Universe.RunOnSimThread(() => EmpireOfficers.CadetToPool(player, cadet, byPlayer: true));
            GameAudio.AcceptClick();
        }

        // the map's markers: the flagship's star (its admiral) and each cadet's chevron are picked up with the left
        // button and dropped on a ship or on the list; the right button puts it down again
        bool HandleOfficersMapInput(InputState input)
        {
            Vector2 cursor = input.CursorPosition;
            if (Dragged != null && DraggedFromMap)
            {
                if (input.RightMouseClick)
                {
                    Dragged = null;
                    return true;
                }
                if (input.LeftMouseReleased || input.LeftMouseUp)
                {
                    object officer = Dragged;
                    Dragged = null;
                    if (OfficerList.HitTest(cursor))
                        DropOnList(officer);
                    else
                        DropAt(officer, cursor);
                }
                return true;
            }
            foreach ((RectF rect, Cadet cadet) in CadetMarkers)
            {
                if (rect.HitTest(cursor))
                {
                    ToolTip.CreateTooltip($"{cadet.Name}, {EmpireOfficers.CadetRankName(cadet.Level)}");
                    if (input.LeftMouseClick)
                    {
                        Dragged = cadet;
                        DraggedFromMap = true;
                        return true;
                    }
                }
            }
            if (SelectedFleet?.Admiral is { } admiral && FlagshipMarker.W > 0 && FlagshipMarker.HitTest(cursor) && input.LeftMouseClick)
            {
                Dragged = admiral;
                DraggedFromMap = true;
                return true;
            }
            return false;
        }

        // the flank boxes, the reached flanks' tint, the flagship's star and the cadets' chevrons; one pass over the
        // fleet's ships with each ship's stored flank
        void DrawOfficerOverlay(SpriteBatch batch)
        {
            CadetMarkers.Clear();
            FlagshipMarker = default;
            Fleet fleet = SelectedFleet;
            if (fleet == null)
                return;
            for (int i = 0; i < HasFlankBox.Length; ++i)
                HasFlankBox[i] = false;

            Ship flagship = fleet.Admiral != null ? fleet.AdmiralShip ?? fleet.CommandShip : null;
            Vector2 flagshipPos = default;
            float flagshipR = 0f;
            foreach (FleetDataNode node in fleet.DataNodes)
            {
                if (node.Ship is not { Active: true } ship)
                    continue;
                (Vector2 pos, float r) = GetNodeScreenPosAndRadius(node);
                if (ship == flagship)
                {
                    flagshipPos = pos;
                    flagshipR = r;
                }
                int f = (int)FlankOf(ship);
                if (f == (int)FleetFlank.None)
                    continue;
                var box = new RectF(pos.X - r, pos.Y - r, 2 * r, 2 * r);
                if (!HasFlankBox[f])
                {
                    FlankBoxes[f] = box;
                    HasFlankBox[f] = true;
                }
                else
                {
                    RectF b = FlankBoxes[f];
                    float x1 = Math.Min(b.X, box.X), y1 = Math.Min(b.Y, box.Y);
                    float x2 = Math.Max(b.Right, box.Right), y2 = Math.Max(b.Bottom, box.Bottom);
                    FlankBoxes[f] = new RectF(x1, y1, x2 - x1, y2 - y1);
                }
            }

            // while dragging: the box under the cursor lights up, red when the drop is not allowed
            int lit = -1;
            bool litAllowed = false;
            if (Dragged != null && NodeUnderCursor(Input.CursorPosition) is { Ship: { } target } targetNode)
            {
                lit = (int)FlankOf(target);
                litAllowed = CannotDrop(Dragged, targetNode) == null;
            }

            foreach (FleetFlank flank in EmpireOfficers.AllFlanks)
            {
                int f = (int)flank;
                if (!HasFlankBox[f])
                    continue;
                RectF box = FlankBoxes[f];
                box = new RectF(box.X - 8, box.Y - 8, box.W + 16, box.H + 16);
                if ((fleet.ReachedFlanks & EmpireOfficers.FlankBit(flank)) != 0)
                    batch.FillRectangle(box, new Color(190, 150, 60, 40).Premultiplied());
                Color edge = f == lit ? (litAllowed ? Color.White : Color.Red) : new Color(118, 102, 67);
                batch.DrawRectangle(box, edge);
                string label = EmpireOfficers.FlankName(flank);
                if (label.Length > 0)
                    label = char.ToUpperInvariant(label[0]) + label.Substring(1);
                batch.DrawString(Fonts.Arial10, label, new Vector2(box.X + 4, box.Y - Fonts.Arial10.LineSpacing - 1), edge);
            }

            if (flagship != null && flagshipR > 0f)
            {
                FlagshipMarker = new RectF(flagshipPos.X - 8, flagshipPos.Y - flagshipR - 18, 16, 15);
                batch.Draw(ResourceManager.Texture("UI/icon_star"), FlagshipMarker, Color.Gold);
                string name = fleet.Admiral.Label;
                batch.DrawString(Fonts.Arial10, name, new Vector2(flagshipPos.X - Fonts.Arial10.TextWidth(name) / 2f, flagshipPos.Y + flagshipR + 2), Color.Gold);
            }

            if (Player.Officers is { } officers)
            {
                foreach (Cadet cadet in officers.Cadets)
                {
                    if (cadet.Fleet != fleet || cadet.Ship == null)
                        continue;
                    foreach (FleetDataNode node in fleet.DataNodes)
                    {
                        if (node.Ship != cadet.Ship)
                            continue;
                        (Vector2 pos, float r) = GetNodeScreenPosAndRadius(node);
                        var marker = new RectF(pos.X + r * 0.6f, pos.Y - r * 0.6f - 10, 12, 12);
                        batch.DrawString(Fonts.Arial12Bold, "v", new Vector2(marker.X + 2, marker.Y - 2), Color.Gold);
                        CadetMarkers.Add((marker, cadet));
                        break;
                    }
                }
            }

            if (Dragged != null && DraggedFromMap) // the picked-up officer follows the cursor
                batch.DrawString(Fonts.Arial12Bold, Dragged is Officer a ? a.Name : ((Cadet)Dragged).Name,
                                 Input.CursorPosition + new Vector2(12, 4), Color.Gold);
        }

        // the lines of the bottom panel while Officers is on: with nothing selected the admiral and the cadets' flanks
        internal string AdmiralLine(Fleet fleet)
            => string.Format(Localizer.Token(GameText.FleetAdmiralLine),
                             fleet.Admiral is { } a ? $"{a.Name}, {OfficersScreen.RankName(a.Rank)}" : Localizer.Token(GameText.OfficerNone));

        internal string CadetsLine(Fleet fleet)
        {
            int withCadet = 0;
            foreach (FleetFlank flank in EmpireOfficers.AllFlanks)
                if ((fleet.CadetFlanks & EmpireOfficers.FlankBit(flank)) != 0)
                    ++withCadet;
            return string.Format(Localizer.Token(GameText.FleetCadetsLine), withCadet, EmpireOfficers.AllFlanks.Length);
        }

        // with one ship selected: its flank, and its cadet if one is aboard
        internal string ShipOfficerLine(Ship ship)
        {
            FleetFlank flank = FlankOf(ship);
            string line = flank != FleetFlank.None
                ? string.Format(Localizer.Token(GameText.FleetFlankLine), EmpireOfficers.FlankName(flank)) : "";
            if (Player.Officers is { } officers)
                foreach (Cadet c in officers.Cadets)
                    if (c.Ship == ship)
                        line += "     " + string.Format(Localizer.Token(GameText.FleetCadetLine), c.Name, EmpireOfficers.CadetRankName(c.Level));
            return line;
        }
    }
}

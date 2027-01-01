using SDUtils;

namespace Ship_Game.Officers
{
    // trading prisoners in diplomacy: an admiral held by another major empire can go back to its own empire in a deal,
    // as a swap for anything the trade screen trades or as a sweetener, worth little so they are easy to exchange.
    // All the prisoners between two empires go home when they sign peace, or when one joins the other (a surrender or a
    // federation). The hand-over runs on the sim thread, as the Officers screen's orders do
    public sealed partial class EmpireOfficers
    {
        // the owner's admirals the captor holds, still held: only between two major empires, never to a third one
        public static Array<Officer> PrisonersHeld(Empire captor, Empire owner)
        {
            var held = new Array<Officer>();
            if (captor == null || owner == null || captor == owner || !HoldsPrisoners(captor) || !HoldsPrisoners(owner)
                || owner.Officers is not { } officers)
                return held;
            float starDate = owner.Universe.StarDate;
            foreach (Officer officer in officers.All)
                if (officer.HeldBy == captor && !IsAvailable(officer, starDate))
                    held.Add(officer);
            return held;
        }

        // the turns until a prisoner is released by its timer
        public static int TurnsLeft(Officer prisoner, float starDate)
            => System.Math.Max(0, (int)System.Math.Round((prisoner.AwayUntil - starDate) * 10f));

        // the captor still holds this admiral of the owner
        public static bool IsHeld(Empire captor, Empire owner, Officer prisoner)
            => prisoner != null && PrisonersHeld(captor, owner).ContainsRef(prisoner);

        // what a prisoner is worth in a trade to the captor giving it up: a small base and a little per rank; getting one's
        // own admiral back is worth PrisonerOwnValueMultiplier times that
        public static float PrisonerValue(Officer prisoner, bool toOwner)
        {
            OfficerSettings g = ResourceManager.OfficerSettings;
            float value = g.PrisonerTradeValue + g.PrisonerTradeValuePerRank * prisoner.Rank;
            return toOwner ? value * g.PrisonerOwnValueMultiplier : value;
        }

        // the worth of the prisoners a deal returns from the captor to the owner, to the owner or to the captor; each
        // one's worth in turn (for the gift's trust, capped per prisoner)
        public static float[] PrisonerValues(Empire captor, Empire owner, Array<Officer> offered, bool toOwner)
        {
            if (offered.Count == 0)
                return Empty<float>.Array;
            var values = new Array<float>();
            foreach (Officer prisoner in offered)
                if (IsHeld(captor, owner, prisoner))
                    values.Add(PrisonerValue(prisoner, toOwner));
            return values.ToArray();
        }

        // the AI's own offer to an empire carries the prisoners it holds of that empire, as a sweetener
        public static void AddPrisonersTo(Offer offer, Empire captor, Empire owner)
        {
            if (!captor.Universe.P.EnableOfficers)
                return;
            foreach (Officer prisoner in PrisonersHeld(captor, owner))
                offer.PrisonersOffered.AddUniqueRef(prisoner);
        }

        // the AI's own offer asks back its admirals the other empire holds (theyGive): always with peace, which sends them
        // home anyway; with a treaty only as far as the prisoners it returns in the offer (weGive) pay for them, so asking
        // never costs it the treaty
        public static void AskForPrisoners(Offer theyGive, Offer weGive, Empire us, Empire them, bool peace)
        {
            if (!us.Universe.P.EnableOfficers)
                return;
            float budget = peace ? float.MaxValue : PrisonerValues(us, them, weGive.PrisonersOffered, toOwner: true).Sum();
            foreach (Officer ours in PrisonersHeld(captor: them, owner: us))
            {
                float cost = PrisonerValue(ours, toOwner: false);
                if (cost > budget)
                    continue;
                budget -= cost;
                theyGive.PrisonersOffered.AddUniqueRef(ours);
            }
        }

        // a deal was accepted: the captor gives these prisoners back to their own empire, on the sim thread
        public static void HandOver(Empire captor, Empire owner, Array<Officer> offered)
        {
            if (offered.Count == 0)
                return;
            Officer[] toReturn = offered.ToArray(); // the offer may be changed by the screen meanwhile
            if (captor.Universe.Screen is { IsOnSimThread: false } screen)
            {
                screen.RunOnSimThread(() => HandOver(captor, owner, toReturn));
                return;
            }
            HandOver(captor, owner, toReturn);
        }

        static void HandOver(Empire captor, Empire owner, Officer[] toReturn)
        {
            foreach (Officer prisoner in toReturn)
                if (IsHeld(captor, owner, prisoner)) // still held: not already returned, escaped or freed
                    Return(captor, owner, prisoner, GameText.ReasonTrade);
        }

        // two empires made peace, or one joined the other: every prisoner between them goes home, with no trust for it
        public static void ReturnAll(Empire a, Empire b, GameText why)
        {
            if (a == null || b == null || a == b || !a.Universe.P.EnableOfficers)
                return;
            if (a.Universe.Screen is { IsOnSimThread: false } screen)
            {
                screen.RunOnSimThread(() => ReturnAll(a, b, why));
                return;
            }
            foreach (Officer prisoner in PrisonersHeld(a, b))
                Return(a, b, prisoner, why);
            foreach (Officer prisoner in PrisonersHeld(b, a))
                Return(b, a, prisoner, why);
        }

        // the prisoner is free: back in its empire's pool on the next step with its rank, experience, perks and traits, a
        // line in its record and a notification for both sides
        static void Return(Empire captor, Empire owner, Officer prisoner, GameText why)
        {
            prisoner.HeldBy = null;
            prisoner.AwayUntil = 0f; // available now, and not told "is back" besides (nor again after a load)
            Record(owner, prisoner, GameText.RecReturnedHome, captor.data.Traits.Plural, RecordLine.Text(why));
            Note(captor, $"the {owner.data.Traits.Plural}' admiral {prisoner.Name} went home: {Localizer.Token(why)}");
            Notify(owner, null, string.Format(Localizer.Token(GameText.PrisonerReturnedNotify), prisoner.Name, captor.data.Traits.Plural));
            Notify(captor, null, string.Format(Localizer.Token(GameText.PrisonerHandedBackNotify), prisoner.Name, owner.data.Traits.Plural));
            owner.Officers.Changed = true;
        }
    }
}

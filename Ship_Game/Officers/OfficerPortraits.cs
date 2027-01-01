using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using Color = Microsoft.Xna.Framework.Color;

namespace Ship_Game.Officers
{
    // officers' faces: Textures/Officers/Portraits/<ShipType>/<Name>.png, the mod's or the game's, textures as
    // any other: ResourceManager.TextureOrNull packs the race's folder into an atlas, reads it once and keeps it.
    // Looking one up checks the files, so the screens look up a face when they build their texts, not each frame
    public static class OfficerPortraits
    {
        // the officer's own picture, null when its name has none
        public static SubTexture OwnPicture(string shipType, string name)
            => shipType.NotEmpty() && name.NotEmpty() && EmpireOfficers.HasPortrait(shipType, name)
             ? ResourceManager.TextureOrNull($"Officers/Portraits/{shipType}/{name}") : null;

        // the officer's face: its own picture, else its race's leader portrait (the one the diplomacy screen shows);
        // null, for the empty box, when that is missing too. race: the ShipType of an officer from another race (an event
        // brought it), whose portraits folder and leader it has; null for the empire's own
        public static SubTexture Of(Empire empire, string name, string race = null)
        {
            if (race.IsEmpty())
                return OwnPicture(empire?.data?.Traits?.ShipType, name) ?? RacePortrait(empire);
            return OwnPicture(race, name) ?? LeaderOf(race) ?? RacePortrait(empire);
        }

        // the leader portrait of the race with that ShipType, null when no race has it
        static SubTexture LeaderOf(string shipType)
        {
            foreach (IEmpireData race in ResourceManager.MajorRaces)
                if (race.ShipType == shipType && race.ArchetypeName.NotEmpty()) // ArchetypeName is its PortraitName
                    return ResourceManager.TextureOrNull("Portraits/" + race.ArchetypeName);
            return null;
        }

        // the race's leader portrait, Portraits/<PortraitName> as EmpireData.PortraitTex, but null when it is missing
        public static SubTexture RacePortrait(Empire empire)
            => empire?.data?.PortraitName is { Length: > 0 } race ? ResourceManager.TextureOrNull("Portraits/" + race) : null;

        // the picture fitted into the box, keeping its shape and centered; false (nothing drawn) without one
        public static bool Draw(SpriteBatch batch, SubTexture face, RectF box)
        {
            if (face == null)
                return false;
            float scale = System.Math.Min(box.W / face.Width, box.H / face.Height);
            float w = face.Width * scale, h = face.Height * scale;
            batch.Draw(face, new RectF(box.X + (box.W - w) / 2f, box.Y + (box.H - h) / 2f, w, h), Color.White);
            return true;
        }

        // the head of the picture, its top square, filling a small square box (the list rows)
        public static bool DrawHead(SpriteBatch batch, SubTexture face, RectF box)
        {
            if (face == null)
                return false;
            int side = System.Math.Min(face.Width, face.Height);
            batch.Draw(face.Texture, new Rectangle((int)box.X, (int)box.Y, (int)box.W, (int)box.H),
                       new Rectangle(face.X + (face.Width - side) / 2, face.Y, side, side), Color.White);
            return true;
        }
    }
}

using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Color = Microsoft.Xna.Framework.Color;

namespace Ship_Game.Officers
{
    // officers' faces: Officers/Portraits/<ShipType>/<Name>.jpg or .png, the mod's or the game's. Each picture is read
    // once, when it is first drawn, and kept; a name without a picture is remembered too, so the files are not looked
    // for again each frame. Drawn on the UI thread only.
    public static class OfficerPortraits
    {
        // "<ShipType>/<Name>" -> the picture, or null when there is none
        static readonly Dictionary<string, Texture2D> Loaded = new();

        // the face of an officer of the given race, null when the name has no picture
        public static Texture2D Of(string shipType, string name)
        {
            if (shipType.IsEmpty() || name.IsEmpty())
                return null;
            string key = shipType + "/" + name;
            if (Loaded.TryGetValue(key, out Texture2D tex) && (tex == null || !tex.IsDisposed))
                return tex;
            tex = null;
            var file = ResourceManager.GetModOrVanillaFile($"Officers/Portraits/{key}.jpg")
                    ?? ResourceManager.GetModOrVanillaFile($"Officers/Portraits/{key}.png");
            if (file != null)
            {
                try { tex = ResourceManager.RootContent.LoadTexture(file); }
                catch (System.Exception e) { Log.Warning($"Officer portrait {file.FullName} could not be read: {e.Message}"); }
            }
            Loaded[key] = tex;
            return tex;
        }

        public static Texture2D Of(Empire empire, string name) => Of(empire?.data?.Traits?.ShipType, name);

        // the picture fitted into the box, keeping its shape and centred; false (nothing drawn) without one
        public static bool Draw(SpriteBatch batch, Texture2D face, RectF box)
        {
            if (face == null)
                return false;
            float scale = System.Math.Min(box.W / face.Width, box.H / face.Height);
            float w = face.Width * scale, h = face.Height * scale;
            batch.Draw(face, new RectF(box.X + (box.W - w) / 2f, box.Y + (box.H - h) / 2f, w, h), Color.White);
            return true;
        }

        // the head of the picture, its top square, filling a small square box (the list rows)
        public static bool DrawHead(SpriteBatch batch, Texture2D face, RectF box)
        {
            if (face == null)
                return false;
            int side = System.Math.Min(face.Width, face.Height);
            batch.Draw(face, new Rectangle((int)box.X, (int)box.Y, (int)box.W, (int)box.H), new Rectangle((face.Width - side) / 2, 0, side, side), Color.White);
            return true;
        }

        // forgets every picture (tests)
        internal static void Clear() => Loaded.Clear();
    }
}

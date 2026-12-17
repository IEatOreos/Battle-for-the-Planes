// Battle for the Planes - avatar borders: the decorative frame around a round portrait (Profile, the menus'
// portraits and both players on the table). Each border is Resources/Art/border/<id>.png, a 1024 x 1024
// square with the frame in the middle and a 620-pixel round opening for the portrait; the file name is the
// cosmetic's id. The list, names, tiers and unlocks are in Resources/Meta/catalog.json ("borders").
//
// A portrait of size S shows its picture through a round window of 0.8 S. The border's opening is lined up
// with that window, so the whole square is drawn at 0.8 S x 1024 / 620 (about 1.32 S), centred, and the frame
// spills a little past the portrait (most at the top). Without a border's art the old brass ring (orb_ring)
// stays, so a missing file never leaves a portrait bare.
//
// The player's borders (owned and equipped) are in the profile, apart from portraits (Profile.cs). The AI's
// border is its own setting (AiSetup.Border) and does not follow the player's.
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public static class Borders
    {
        /// <summary>The portrait's round window, as a share of the portrait's size.</summary>
        public const float WindowShare = 0.8f;
        /// <summary>The border art's square against its round opening (1024 pixels around a 620-pixel opening).</summary>
        public const float ArtPerOpening = 1024f / 620f;

        /// <summary>The side of the border's square for a portrait of size <paramref name="size"/>.</summary>
        public static float SizeFor(float size) { return size * WindowShare * ArtPerOpening; }

        public static IEnumerable<JObject> All { get { return Catalog.List("borders"); } }

        public static JObject Get(string id)
        {
            return string.IsNullOrEmpty(id) ? null : All.FirstOrDefault(b => b.Value<string>("id") == id);
        }

        public static string Name(string id) { var b = Get(id); return b != null ? b.Value<string>("name") : id; }
        public static string Tier(string id) { var b = Get(id); return b != null ? b.Value<string>("tier") ?? "" : ""; }
        public static string Unlock(string id) { var b = Get(id); return b != null ? b.Value<string>("unlock") ?? "" : ""; }

        /// <summary>Coins to buy a border in the Store, or 0 when it is not sold.</summary>
        public static int Price(string id)
        {
            var b = Get(id);
            return b != null && b.Value<string>("unlock") == "store" ? b.Value<int?>("price") ?? 0 : 0;
        }

        /// <summary>The number an earned border needs (wins or a Mastery level), or 0.</summary>
        public static int Amount(string id) { var b = Get(id); return b != null ? b.Value<int?>("amount") ?? 0 : 0; }

        public static bool Free(string id) { return Unlock(id) == "free"; }

        /// <summary>The border everyone starts with: the first free one in the catalog.</summary>
        public static string Default
        {
            get
            {
                var b = All.FirstOrDefault(x => x.Value<string>("unlock") == "free");
                return b != null ? b.Value<string>("id") : "copper-oath";
            }
        }

        /// <summary>The border's picture, or null when it has none (the portrait keeps the brass ring).</summary>
        public static Texture2D Art(string id)
        {
            return string.IsNullOrEmpty(id) ? null : ArtSlots.Texture("border/" + id);
        }

        /// <summary>How to get a border, for the lock line on pickers.</summary>
        public static string HowToUnlock(string id)
        {
            int n = Amount(id);
            switch (Unlock(id))
            {
                case "free": return "Free";
                case "store": return Price(id).ToString("N0") + " coins in the Store";
                case "wins": return "Win " + n.ToString("N0") + (n == 1 ? " match" : " matches");
                case "mastery": return "Mastery level " + n;
                default: return "Earned in game";
            }
        }

        /// <summary>The border layer for a portrait: a picture the size of the border's square, centred on the
        /// portrait, that never catches the pointer. Hidden until Show puts a border in it.</summary>
        public static RawImage Layer(Transform portrait, float size)
        {
            var img = UIKit.Rect("Border", portrait).gameObject.AddComponent<RawImage>();
            float side = SizeFor(size);
            img.rectTransform.Place(0, 0, side, side);
            img.raycastTarget = false;
            img.gameObject.SetActive(false);
            return img;
        }

        /// <summary>Puts border <paramref name="id"/> in <paramref name="layer"/> and hides the brass
        /// <paramref name="ring"/>; with no art for it, shows the ring again. True when the border is shown.</summary>
        public static bool Show(RawImage layer, Image ring, string id)
        {
            var tex = Art(id);
            if (layer != null)
            {
                layer.texture = tex;
                layer.uvRect = new Rect(0, 0, 1, 1);
                layer.gameObject.SetActive(tex != null);
            }
            if (ring != null) ring.gameObject.SetActive(tex == null);
            return tex != null;
        }
    }
}

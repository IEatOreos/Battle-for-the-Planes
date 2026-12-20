// Battle for the Planes - avatar borders: the decorative frame around a round portrait (Profile, the menus'
// portraits and both players on the table). Each border is Resources/Art/border/<id>.png, a 1024 x 1024
// square with the frame in the middle and a round opening for the portrait; the file name is the cosmetic's
// id. The list, names, tiers and unlocks are in Resources/Meta/catalog.json ("borders").
//
// A portrait of size S shows its picture through a round window of 0.8 S. The border's opening is lined up
// with that window, so the whole square is drawn at 0.8 S x 1024 / opening, centred, and the frame spills a
// little past the portrait (most at the top). The first six borders have a 620-pixel opening (about 1.32 S);
// later ones give theirs in the catalog ("opening": 640 is the art's 1.60 x the window). Without a border's
// art the old brass ring (orb_ring) stays, so a missing file never leaves a portrait bare.
//
// Unlocks: free, store (price in coins), wins (lifetime match wins), mastery (a Mastery level) and colors
// (match wins casting spells of the border's colors: "colors": "WU" counts wins where you cast white and blue
// spells; see Profile.RecordGame).
//
// The player's borders (owned and equipped) are in the profile, apart from portraits (Profile.cs). The AI's
// border is its own setting (AiSetup.Border) and does not follow the player's.
using System;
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
        /// <summary>The round opening, in pixels of the 1024 art, of a border that gives none (the first six).</summary>
        public const float DefaultOpening = 620f;
        /// <summary>The border art's square against its round opening (1024 pixels around a 620-pixel opening).</summary>
        public const float ArtPerOpening = 1024f / DefaultOpening;

        /// <summary>The side of the border's square for a portrait of size <paramref name="size"/> (a 620-pixel opening).</summary>
        public static float SizeFor(float size) { return size * WindowShare * ArtPerOpening; }

        /// <summary>The side of border <paramref name="id"/>'s square for a portrait of size <paramref name="size"/>.</summary>
        public static float SizeFor(float size, string id) { return size * WindowShare * 1024f / Opening(id); }

        /// <summary>The border's round opening in pixels of its 1024 art: the catalog's "opening", or 620.</summary>
        public static float Opening(string id)
        {
            var b = Get(id);
            float o = b != null ? b.Value<float?>("opening") ?? DefaultOpening : DefaultOpening;
            return o > 0 ? o : DefaultOpening;
        }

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

        /// <summary>The colors a "colors" border is won with, in WUBRG order ("" for other borders).</summary>
        public static string Colors(string id) { var b = Get(id); return Ordered(b != null ? b.Value<string>("colors") : null); }

        /// <summary>Colors in WUBRG order, each once, anything else left out.</summary>
        public static string Ordered(string colors)
        {
            string up = (colors ?? "").ToUpperInvariant();
            return new string("WUBRG".Where(c => up.IndexOf(c) >= 0).ToArray());
        }

        /// <summary>The profile stat that counts wins casting spells of <paramref name="colors"/>: winsWith:W for one
        /// color, winsWith:WU for white and blue, winsWith:WUBRG for all five (Profile.RecordGame keeps them).</summary>
        public static string WinsKey(string colors) { return "winsWith:" + Ordered(colors); }

        static readonly Dictionary<char, string> ColorName = new Dictionary<char, string>
        {
            { 'W', "white" }, { 'U', "blue" }, { 'B', "black" }, { 'R', "red" }, { 'G', "green" },
        };

        /// <summary>"white", "white and blue", "all five colors".</summary>
        public static string ColorWords(string colors)
        {
            var c = Ordered(colors);
            if (c.Length == 5) return "all five colors of";
            var names = c.Select(x => ColorName[x]).ToList();
            if (names.Count <= 1) return names.Count == 1 ? names[0] : "";
            return string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1];
        }

        /// <summary>How far you are toward an earned border (wins so far), or -1 for one that isn't counted.</summary>
        public static int Progress(string id)
        {
            switch (Unlock(id))
            {
                case "wins": return Profile.Stat("wins");
                case "colors": return Profile.Stat(WinsKey(Colors(id)));
                case "mastery": return Profile.Level;
                default: return -1;
            }
        }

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
                case "wins": return "Win " + n.ToString("N0") + (n == 1 ? " match" : " matches") + SoFar(id);
                case "mastery": return "Mastery level " + n;
                case "colors": return "Win " + n.ToString("N0") + (n == 1 ? " match" : " matches") + " casting " + ColorWords(Colors(id)) + " spells" + SoFar(id);
                default: return "Earned in game";
            }
        }

        /// <summary>" (3 / 10)" for a counted border not yet earned, else "".</summary>
        static string SoFar(string id)
        {
            int n = Amount(id), at = Progress(id);
            if (at < 0 || n <= 0 || Profile.OwnsBorder(id)) return "";
            return "  (" + Math.Min(at, n).ToString("N0") + " / " + n.ToString("N0") + ")";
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
        /// <paramref name="ring"/>; with no art for it, shows the ring again. True when the border is shown.
        /// The layer is laid out for a 620-pixel opening (Layer); a border with another opening is scaled to it.</summary>
        public static bool Show(RawImage layer, Image ring, string id)
        {
            var tex = Art(id);
            if (layer != null)
            {
                layer.texture = tex;
                layer.uvRect = new Rect(0, 0, 1, 1);
                layer.rectTransform.localScale = Vector3.one * (DefaultOpening / Opening(id));
                layer.gameObject.SetActive(tex != null);
            }
            if (ring != null) ring.gameObject.SetActive(tex == null);
            return tex != null;
        }
    }
}

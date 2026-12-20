// Battle for the Planes - how wildcards look: the small wildcard icon with its count (the deck editor's
// wallet), the wildcard's own card face (a pack card that turned into one), the lotus and the ownership
// diamonds. Final art goes in art slots (docs/art-slots.md, "Crafting and wildcards") and is shown as it is.
// Until then the stand-ins are white (tools/ui/make_crafting.py) and tinted here by rarity: common slate,
// uncommon silver, rare gold, mythic orange.
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public static class WildcardArt
    {
        /// <summary>The wildcard a pack card became ("C" "U" "R" "M"), or null for an ordinary card.</summary>
        public static string Of(JObject card)
        {
            string w = card != null ? card.Value<string>("wildcard") : null;
            return string.IsNullOrEmpty(w) ? null : Profile.CraftRarity(w);
        }

        /// <summary>For a wildcard, a stand-in card that names it and says what it does (for the large view);
        /// any other card comes back as it is.</summary>
        public static JObject AsCard(JObject card)
        {
            string r = Of(card);
            if (r == null) return card;
            var o = (JObject)card.DeepClone();
            o["name"] = Profile.RarityName(r) + " wildcard";
            o["typeLine"] = "Wildcard";
            o["text"] = "Craft any " + Profile.RarityName(r).ToLowerInvariant() + " card with it: in the deck editor, turn on Craft over the cards and click the one you want.\n\nIt came in place of " + card.Value<string>("name") + ".";
            o.Remove("power");
            o.Remove("toughness");
            o.Remove("loyalty");
            return o;
        }

        /// <summary>Draws a wildcard's face over a card-sized rect when the card is one. True when it drew.</summary>
        public static bool Draw(Transform face, JObject card)
        {
            string r = Of(card);
            if (r == null) return false;
            Face(face, r);
            return true;
        }

        /// <summary>The art-slot name of a rarity: common, uncommon, rare, mythic.</summary>
        static string Slot(string r) { return Profile.RarityName(r).ToLowerInvariant(); }

        /// <summary>The wildcard card face, filling the parent: the art (wildcard/rare...) or, until it exists,
        /// a dark card with the tinted stand-in face; then its name.</summary>
        public static RectTransform Face(Transform parent, string r)
        {
            var root = UIKit.Rect("Wildcard", parent).Fill();
            var own = ArtSlots.Sprite("wildcard/" + Slot(r));
            if (own == null)
            {
                var dark = UIKit.Panel("Base", root, new Color32(14, 12, 24, 255), MenuKit.Rounded);
                dark.type = Image.Type.Sliced;
                dark.raycastTarget = false;
                dark.rectTransform.Fill();
            }
            var art = UIKit.Panel("Art", root, own != null ? Color.white : Profile.RarityColor(r), own ?? Skin.Sprite("wildcard_face"));
            art.raycastTarget = false;
            art.rectTransform.Fill();
            var label = UIKit.Title("Name", root, Profile.RarityName(r).ToUpperInvariant() + "\nWILDCARD", 18, Color.white, TextAnchor.MiddleCenter);
            label.rectTransform.anchorMin = new Vector2(0.12f, 0.075f);
            label.rectTransform.anchorMax = new Vector2(0.88f, 0.23f);
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 9;
            label.resizeTextMaxSize = 30;
            label.lineSpacing = 0.9f;
            MenuKit.Shadowed(label, 1f);
            return root;
        }

        /// <summary>The wildcard icon of a rarity: its art (icon/wildcard/rare...) or the tinted stand-in.</summary>
        public static Image Icon(string name, Transform parent, string r, float size)
        {
            var own = ArtSlots.Sprite("icon/wildcard/" + Slot(r));
            return own != null ? Picture(name, parent, own, size, size) : UIKit.Icon(name, parent, "wildcard", Profile.RarityColor(r), size);
        }

        /// <summary>True when the lotus has its own (full-colour) art, which is never tinted.</summary>
        public static bool OwnLotus { get { return ArtSlots.Own("icon/lotus"); } }

        /// <summary>The lotus (wildcards): its art, or the stand-in in the given color.</summary>
        public static Image Lotus(string name, Transform parent, Color color, float size)
        {
            return OwnLotus ? Picture(name, parent, ArtSlots.Sprite("icon/lotus"), size, size) : UIKit.Icon(name, parent, "lotus", color, size);
        }

        /// <summary>One of the four ownership diamonds. state: owned, making (a copy about to be crafted) or
        /// empty. Its art (craft/diamond_owned...) or the game's gem in the given color.</summary>
        public static Image Diamond(string name, Transform parent, string state, Color color, float size)
        {
            var own = ArtSlots.Sprite("craft/diamond_" + state);
            if (own != null) return Picture(name, parent, own, size, size);
            var gem = UIKit.Panel(name, parent, color, MenuKit.Gem);
            gem.raycastTarget = false;
            gem.rectTransform.sizeDelta = new Vector2(size, size);
            return gem;
        }

        static Image Picture(string name, Transform parent, Sprite sprite, float w, float h)
        {
            var img = UIKit.Panel(name, parent, Color.white, sprite);
            img.raycastTarget = false;
            img.preserveAspect = true;
            img.rectTransform.sizeDelta = new Vector2(w, h);
            return img;
        }
    }
}

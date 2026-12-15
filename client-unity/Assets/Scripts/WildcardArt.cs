// Battle for the Planes - how wildcards look: the small wildcard icon with its count (the deck editor's
// wallet), and the wildcard's own card face (a pack card that turned into one). The art is white
// (tools/ui/make_crafting.py) and tinted here by rarity: common slate, uncommon silver, rare gold,
// mythic orange.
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

        /// <summary>The wildcard card face, filling the parent: dark card, the tinted face art, its name.</summary>
        public static RectTransform Face(Transform parent, string r)
        {
            var root = UIKit.Rect("Wildcard", parent).Fill();
            var dark = UIKit.Panel("Base", root, new Color32(14, 12, 24, 255), MenuKit.Rounded);
            dark.type = Image.Type.Sliced;
            dark.raycastTarget = false;
            dark.rectTransform.Fill();
            var art = UIKit.Panel("Art", root, Profile.RarityColor(r), Skin.Sprite("wildcard_face"));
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

        /// <summary>The wildcard icon tinted for a rarity.</summary>
        public static Image Icon(string name, Transform parent, string r, float size)
        {
            return UIKit.Icon(name, parent, "wildcard", Profile.RarityColor(r), size);
        }
    }
}

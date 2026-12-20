// Battle for the Planes - art slots: every menu picture that is not a card image is asked for by a key, such
// as "pack/wrapper", "sleeve/ember", "icon/coin" or "home/feature/mastery". The picture comes from
// Resources/Art/<key>.png when that file exists. Until then a placeholder stands in: a flat tinted panel that
// names its slot, so missing art is easy to spot and nothing in the code has to change when the real art
// arrives. docs/art-slots.md lists every key and its size at the 1920 x 1080 reference.
//
// Each widget built here keeps its parts on separate child layers, bottom to top:
//   Art   the picture (or the placeholder)
//   Fx    glows, flashes and other effects
//   Text  labels and numbers
// and the root holds the click target. Replacing the art never touches the text, effects or behaviour.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public static class ArtSlots
    {
        static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
        static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

        // Interface art that already exists (Resources/UI) and serves a slot until a dedicated picture is made.
        static readonly Dictionary<string, string> Existing = new Dictionary<string, string>
        {
            { "icon/home", "icon_home" }, { "icon/decks", "icon_decks" }, { "icon/settings", "icon_settings" },
            { "icon/about", "icon_about" }, { "icon/quit", "icon_quit" }, { "icon/play", "icon_play" },
            { "icon/close", "icon_close" }, { "icon/back", "icon_back" }, { "icon/check", "icon_check" },
            { "icon/swords", "icon_swords" }, { "icon/opponent", "icon_opponent" }, { "icon/next", "icon_next" },
            { "icon/library", "icon_library" }, { "icon/crown", "icon_crown" }, { "icon/stats", "icon_stats" },
            { "icon/seal", "icon_seal" }, { "icon/swap", "icon_swap" }, { "icon/redo", "icon_redo" },
            { "icon/hourglass", "icon_hourglass" }, { "icon/up", "icon_up" }, { "icon/down", "icon_down" },
            { "icon/search", "icon_search" }, { "icon/flag", "icon_flag" },
            { "icon/wildcard", "icon_wildcard" }, { "icon/hammer", "icon_hammer" }, { "icon/lotus", "icon_lotus" }, { "emblem", "emblem" },
            { "sleeve/default", "cardback" },
        };

        /// <summary>The picture for a key, or null while the slot has no art.</summary>
        public static Texture2D Texture(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            Texture2D t;
            if (textures.TryGetValue(key, out t)) return t;
            t = Skin.Texture("Art/" + key);
            string old;
            if (t == null && Existing.TryGetValue(key, out old)) t = Skin.Texture("UI/" + old);
            textures[key] = t;
            return t;
        }

        public static bool Has(string key) { return Texture(key) != null; }

        /// <summary>True when the key has its own picture in Resources/Art (not a stand-in from Resources/UI).
        /// Such art is final, full-colour art, so the game shows it as it is instead of tinting it.</summary>
        public static bool Own(string key) { return !string.IsNullOrEmpty(key) && Skin.Texture("Art/" + key) != null; }

        /// <summary>The picture for a key as a sprite (null while the slot has no art).</summary>
        public static Sprite Sprite(string key)
        {
            Sprite s;
            if (sprites.TryGetValue(key, out s)) return s;
            var t = Texture(key);
            s = t == null ? null : UnityEngine.Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f));
            sprites[key] = s;
            return s;
        }

        /// <summary>The first key of the list that has art (for "pack/MOM", then "pack/wrapper").</summary>
        public static string FirstWithArt(params string[] keys)
        {
            foreach (var k in keys) if (Has(k)) return k;
            return keys.Length > 0 ? keys[keys.Length - 1] : null;
        }

        /// <summary>A steady color made from a text (placeholder tints for sets and items without art).</summary>
        public static Color TintFor(string text, float s = 0.45f, float v = 0.62f)
        {
            unchecked
            {
                int h = 17;
                foreach (char c in text ?? "") h = h * 31 + c;
                return Color.HSVToRGB(((h & 0x7fffffff) % 360) / 360f, s, v);
            }
        }

        public static Color Hex(string hex, Color fallback)
        {
            Color c;
            return !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out c) ? c : fallback;
        }

        /// <summary>A sleeve's card back. A sleeve with no art of its own yet shows the game's card back in the
        /// sleeve's catalog color (its tint).</summary>
        public static Sprite SleeveSprite(string id, out Color tint)
        {
            tint = Color.white;
            var sp = Sprite("sleeve/" + (string.IsNullOrEmpty(id) ? "default" : id));
            if (sp != null) return sp;
            tint = Catalog.SleeveTint(id);
            return Sprite("sleeve/default") ?? Skin.Sprite("cardback");
        }

        public static Image Sleeve(string name, Transform parent, string id)
        {
            Color tint;
            var sp = SleeveSprite(id, out tint);
            var img = UIKit.Panel(name, parent, tint, sp);
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>An icon by key ("coin", "inbox"...). With no art yet: a small disc with the key's first letter.</summary>
        public static RectTransform Icon(string name, Transform parent, string key, Color color, float size)
        {
            var sp = Sprite("icon/" + key);
            if (sp != null)
            {
                var img = UIKit.Panel(name, parent, Own("icon/" + key) ? Color.white : color, sp);
                img.raycastTarget = false;
                img.preserveAspect = true;
                img.rectTransform.sizeDelta = new Vector2(size, size);
                return img.rectTransform;
            }
            var disc = UIKit.Panel(name, parent, new Color(color.r, color.g, color.b, 0.9f), Theme.Round);
            disc.raycastTarget = false;
            disc.rectTransform.sizeDelta = new Vector2(size, size);
            var letter = UIKit.Label("Letter", disc.transform, key.Substring(0, 1).ToUpperInvariant(), Mathf.Max(10, (int)(size * 0.55f)),
                new Color32(16, 18, 36, 255), TextAnchor.MiddleCenter, FontStyle.Bold);
            letter.rectTransform.Fill();
            return disc.rectTransform;
        }
    }

    /// <summary>One picture slot with its layers (Art, Fx, Text). Build it, place Root, add text to Text.</summary>
    public class ArtSlot
    {
        public readonly RectTransform Root, ArtLayer, Fx, TextLayer;
        public RawImage Picture { get; private set; }
        Image placeholder;
        Text placeholderLabel;
        public string Key { get; private set; }

        public ArtSlot(string name, Transform parent, string key, Color tint, string label = null, bool rounded = true)
        {
            Root = UIKit.Rect(name, parent);
            ArtLayer = UIKit.Rect("Art", Root).Fill();
            Fx = UIKit.Rect("Fx", Root).Fill();
            TextLayer = UIKit.Rect("Text", Root).Fill();
            placeholder = rounded ? MenuKit.RoundPanel("Placeholder", ArtLayer, tint) : UIKit.Panel("Placeholder", ArtLayer, tint);
            placeholder.raycastTarget = false;
            placeholder.rectTransform.Fill();
            placeholderLabel = UIKit.Label("SlotName", placeholder.transform, "", 13, new Color(1, 1, 1, 0.42f), TextAnchor.LowerRight, FontStyle.Italic);
            placeholderLabel.rectTransform.Fill(8);
            Picture = MenuKit.Art("Picture", ArtLayer);
            Picture.rectTransform.Fill();
            Set(key, tint, label);
        }

        /// <summary>Shows the art for key, or the placeholder (tint and the slot's name) when there is none yet.</summary>
        public void Set(string key, Color tint, string label = null)
        {
            Key = key;
            var tex = ArtSlots.Texture(key);
            placeholder.color = tint;
            placeholder.gameObject.SetActive(tex == null);
            placeholderLabel.text = label ?? key;
            // These PNGs match their slots exactly. The parent is still square during
            // construction, so computing a cover crop now would cut off the art.
            if (tex != null && (key.StartsWith("home/") || key.StartsWith("frame/")))
            {
                Picture.texture = tex;
                Picture.color = Color.white;
                Picture.uvRect = new Rect(0, 0, 1, 1);
            }
            else if (tex != null) MenuKit.Cover(Picture, tex);
            else Picture.color = new Color(1, 1, 1, 0);
        }

        /// <summary>Shows a picture from elsewhere (a card's art, a Forge portrait) in the Art layer.</summary>
        public void ShowTexture(Texture tex, float alpha = 1f, float focusY = 0.5f)
        {
            if (tex == null) return;
            placeholder.gameObject.SetActive(false);
            MenuKit.Cover(Picture, tex, alpha, focusY);
        }

        /// <summary>Lets the Art layer hold a Forge portrait (AiSetup.ShowAvatar fills Picture directly).</summary>
        public void HidePlaceholder() { placeholder.gameObject.SetActive(false); }

        /// <summary>Makes the whole slot clickable (a transparent target on the root).</summary>
        public Button Clickable(System.Action onClick)
        {
            var hit = Root.gameObject.GetComponent<Image>() ?? Root.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0.001f);
            var b = Root.gameObject.GetComponent<Button>() ?? Root.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => onClick());
            return b;
        }
    }
}

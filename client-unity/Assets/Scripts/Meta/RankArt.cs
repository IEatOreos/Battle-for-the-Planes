// Battle for the Planes - the pictures of ranked play, all art slots with drawn placeholders:
//
//   rank/unranked                     the Unranked emblem (a dark diamond with "!")
//   rank/<rank>_<tier>                bronze_4 ... bronze_1, silver_4 ... diamond_1: the 20 tier emblems
//   rank/mythic                       the Mythic emblem
//   rank/tile                         the square behind an emblem on the Profile page
//   rank/reward_banner                one row of the season reward list (a chevron banner)
//   rank/reward_pack, rank/reward_coins, rank/reward_style   the reward pictures in that list
//
// Until a PNG exists at Resources/Art/<key>.png, each one is drawn from plain shapes in the rank's color:
// the tier shows as pips under the diamond (one for Tier 4 up to four for Tier 1), wings from Tier 3 and a crown
// point at Tier 1. Dropping in the real art replaces the drawing and nothing else.
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public static class RankArt
    {
        static readonly Color Rim = new Color32(22, 20, 28, 255);
        static readonly Color RimLight = new Color32(74, 66, 60, 255);
        static readonly Color MythicRed = new Color32(176, 34, 28, 255);
        static readonly Color MythicFlame = new Color32(255, 186, 84, 255);
        public static readonly Color UnrankedOrange = new Color32(255, 140, 40, 255);

        /// <summary>The emblem of a ladder's current rank (rank/unranked while Unranked).</summary>
        public static RectTransform Emblem(string name, Transform parent, string ladder, float size)
        {
            return EmblemFor(name, parent, Ranked.Step(ladder), size);
        }

        /// <summary>The emblem of one step: -1 Unranked, 0 Bronze Tier 4 ... 19 Diamond Tier 1, 20 Mythic.</summary>
        public static RectTransform EmblemFor(string name, Transform parent, int step, float size)
        {
            var root = UIKit.Rect(name, parent);
            root.sizeDelta = new Vector2(size, size);
            string key = Ranked.ArtKey(step);
            var sp = ArtSlots.Sprite(key);
            if (sp != null)
            {
                var img = UIKit.Panel("Art", root, Color.white, sp);
                img.raycastTarget = false;
                img.preserveAspect = true;
                img.rectTransform.Fill();
                return root;
            }
            var art = UIKit.Rect("Placeholder", root).Fill();
            if (step < 0) DrawUnranked(art, size);
            else if (Ranked.RankOf(step) >= Ranked.MythicRank) DrawMythic(art, size);
            else DrawTier(art, size, Ranked.RankOf(step), Ranked.TierOf(step));
            return root;
        }

        static Image Diamond(string name, Transform parent, Color color, float size, float x = 0, float y = 0, float angle = 45f)
        {
            var d = UIKit.Panel(name, parent, color);
            d.raycastTarget = false;
            d.rectTransform.Place(x, y, size, size);
            d.rectTransform.localEulerAngles = new Vector3(0, 0, angle);
            return d;
        }

        static void Glow(Transform parent, Color c, float size, float alpha)
        {
            var g = UIKit.Panel("Glow", parent, new Color(c.r, c.g, c.b, alpha), Skin.Sprite("glow"));
            g.raycastTarget = false;
            g.rectTransform.Place(0, 0, size * 1.3f, size * 1.3f);
        }

        static void DrawUnranked(RectTransform art, float s)
        {
            // a dark diamond with an orange "!" over a half ring (Arena's Unranked crest)
            var ring = UIKit.Panel("Ring", art, new Color32(58, 54, 58, 255), Theme.Round);
            ring.raycastTarget = false;
            ring.rectTransform.Place(0, -s * 0.05f, s * 0.84f, s * 0.84f);
            var hole = UIKit.Panel("RingHole", art, new Color32(14, 13, 18, 255), Theme.Round);
            hole.raycastTarget = false;
            hole.rectTransform.Place(0, -s * 0.05f, s * 0.74f, s * 0.74f);
            Diamond("Rim", art, RimLight, s * 0.5f, 0, s * 0.06f);
            Diamond("Body", art, new Color32(26, 22, 24, 255), s * 0.42f, 0, s * 0.06f);
            var bang = UIKit.Title("Mark", art, "!", Mathf.Max(10, (int)(s * 0.34f)), UnrankedOrange);
            bang.raycastTarget = false;
            bang.rectTransform.Place(0, s * 0.06f, s * 0.4f, s * 0.42f);
        }

        static void DrawTier(RectTransform art, float s, int rank, int tier)
        {
            var c = Ranked.RankColor(rank);
            var dark = Color.Lerp(c, Color.black, 0.5f);
            var light = Color.Lerp(c, Color.white, 0.5f);
            if (tier <= 2) Glow(art, c, s, tier == 1 ? 0.35f : 0.2f);
            if (tier <= 3)
            {
                // wings: a dark blade either side, longer at higher tiers
                float w = s * (tier == 3 ? 0.26f : tier == 2 ? 0.3f : 0.34f);
                Diamond("WingL", art, Rim, w, -s * 0.27f, -s * 0.06f);
                Diamond("WingR", art, Rim, w, s * 0.27f, -s * 0.06f);
                Diamond("WingFillL", art, dark, w * 0.72f, -s * 0.27f, -s * 0.06f);
                Diamond("WingFillR", art, dark, w * 0.72f, s * 0.27f, -s * 0.06f);
            }
            if (tier == 1) Diamond("Crown", art, light, s * 0.16f, 0, s * 0.36f);
            Diamond("Rim", art, Rim, s * 0.56f);
            Diamond("Body", art, c, s * 0.47f);
            Diamond("Shade", art, dark, s * 0.33f);
            Diamond("Facet", art, light, s * 0.24f);
            Diamond("Core", art, new Color(1, 1, 1, 0.92f), s * 0.09f);
            // the tier as pips: Tier 4 one ... Tier 1 four
            int pips = 5 - tier;
            float gap = s * 0.11f;
            for (int i = 0; i < pips; i++)
            {
                float x = (i - (pips - 1) / 2f) * gap;
                Diamond("Pip" + i, art, Rim, s * 0.085f, x, -s * 0.41f);
                Diamond("PipFill" + i, art, light, s * 0.055f, x, -s * 0.41f);
            }
        }

        static void DrawMythic(RectTransform art, float s)
        {
            Glow(art, Ranked.RankColor(Ranked.MythicRank), s, 0.42f);
            Diamond("WingL", art, new Color32(120, 92, 60, 255), s * 0.34f, -s * 0.3f, -s * 0.08f);
            Diamond("WingR", art, new Color32(120, 92, 60, 255), s * 0.34f, s * 0.3f, -s * 0.08f);
            // flames over the top
            for (int i = -2; i <= 2; i++)
            {
                var f = UIKit.Panel("Flame" + (i + 2), art, i == 0 ? MythicFlame : Color.Lerp(MythicFlame, MythicRed, 0.4f));
                f.raycastTarget = false;
                f.rectTransform.Place(i * s * 0.09f, s * (0.2f - Mathf.Abs(i) * 0.04f), s * 0.06f, s * (0.32f - Mathf.Abs(i) * 0.06f));
            }
            Diamond("Rim", art, Rim, s * 0.64f, 0, -s * 0.02f);
            Diamond("Body", art, MythicRed, s * 0.55f, 0, -s * 0.02f);
            Diamond("Inner", art, Ranked.RankColor(Ranked.MythicRank), s * 0.4f, 0, -s * 0.02f);
            Diamond("Facet", art, MythicFlame, s * 0.22f, 0, -s * 0.02f);
            Diamond("Core", art, new Color(1, 1, 1, 0.95f), s * 0.08f, 0, -s * 0.02f);
        }

        /// <summary>The square an emblem sits in on the Profile page (art slot rank/tile).</summary>
        public static ArtSlot Tile(string name, Transform parent, float size)
        {
            var tile = new ArtSlot(name, parent, "rank/tile", new Color(1, 1, 1, 0.07f), "");
            tile.Root.sizeDelta = new Vector2(size, size);
            if (!ArtSlots.Has("rank/tile"))
            {
                var edge = MenuKit.Frame(tile.ArtLayer, 0f);
                edge.color = new Color(1, 1, 1, 0.16f);
            }
            return tile;
        }

        /// <summary>A reward's picture in the season list: a pack, a stack of coins or a card style.</summary>
        public static RectTransform RewardPicture(string name, Transform parent, string kind, float h)
        {
            string key = kind == "coins" ? "rank/reward_coins" : kind == "style" ? "rank/reward_style" : "rank/reward_pack";
            float w = kind == "coins" ? h * 0.9f : h * 0.72f;
            var root = UIKit.Rect(name, parent);
            root.sizeDelta = new Vector2(w, h);
            var sp = ArtSlots.Sprite(key);
            if (sp != null)
            {
                var img = UIKit.Panel("Art", root, Color.white, sp);
                img.raycastTarget = false;
                img.preserveAspect = true;
                img.rectTransform.Fill();
                return root;
            }
            if (kind == "coins")
            {
                for (int i = 0; i < 3; i++)
                {
                    var coin = UIKit.Panel("Coin" + i, root, i == 2 ? MetaUI.Gold : Color.Lerp(MetaUI.Gold, Color.black, 0.25f), Theme.Round);
                    coin.raycastTarget = false;
                    coin.rectTransform.Place(0, -h * 0.22f + i * h * 0.16f, w * 0.9f, h * 0.5f);
                }
                Diamond("Mark", root, new Color32(150, 104, 30, 255), h * 0.14f, 0, h * 0.1f);
            }
            else
            {
                bool style = kind == "style";
                var back = MenuKit.RoundPanel("Card", root, style ? new Color32(60, 40, 120, 255) : new Color32(236, 236, 240, 255));
                back.raycastTarget = false;
                back.rectTransform.Fill();
                var face = MenuKit.RoundPanel("Face", back.transform, style ? new Color32(110, 200, 255, 255) : new Color32(26, 26, 32, 255));
                face.raycastTarget = false;
                face.rectTransform.Fill(Mathf.Max(2, h * 0.08f));
                if (style)
                {
                    var shine = UIKit.Panel("Shine", face.transform, new Color32(200, 120, 255, 200));
                    shine.raycastTarget = false;
                    shine.rectTransform.Place(0, 0, w * 0.2f, h * 1.1f);
                    shine.rectTransform.localEulerAngles = new Vector3(0, 0, -25);
                    face.gameObject.AddComponent<RectMask2D>();
                }
                Diamond("Mark", face.transform, style ? Color.white : new Color32(236, 236, 240, 255), h * 0.2f);
            }
            return root;
        }
    }
}

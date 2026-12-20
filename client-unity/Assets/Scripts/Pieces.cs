// Battle for the Planes - board pieces. While a card is on the battlefield it is shown as a piece: a tile cut
// from the top of the real card (its own border, name bar and art), with only what matters in play on it
// (power/toughness, counters, tapped). The whole card is still one hover away, and cards in hand stay whole.
// The older framed-art pieces (below, FramedShapes) put the art crop in a brass frame:
// Each kind of permanent has its own outline so the table reads at a glance:
//   creature  wide, soft corners, the name in a strip on top     token  the same with an arched top (tiles too)
//   walker    upright with a pointed arch  land      a low tile
//   artifact  a low tile with cut corners  enchant   a tile with round ends, deep enough for the whole art (and anything else)
// The frames are drawn by tools/ui/make_pieces.py; the sizes here must match the ones there.
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Planes
{
    public enum PieceKind { Card, Creature, Token, Walker, Land, Artifact, Enchant }

    public static class Pieces
    {
        public struct Shape
        {
            /// <summary>Name of the art set: Resources/UI/piece_NAME_mask, _plate, _rim and _soft.</summary>
            public string Art;
            /// <summary>Size on the table, in layout units.</summary>
            public Vector2 Size;
            /// <summary>Height of the name plate along the bottom.</summary>
            public float Plate;
            /// <summary>Upright pieces have room for a second line (the creature type) and a number badge.</summary>
            public bool Tall;
            /// <summary>The name sits in a narrow strip along the top and the art fills the face under it, with the
            /// power/toughness at its lower right (creatures and tokens: wide, like the big online clients').</summary>
            public bool PlateTop;
            /// <summary>A card tile: the top of the real card (its own frame, name bar and art, down to just above
            /// the type line) in a thin dark bezel, so every border looks exactly as on the card.</summary>
            public bool Tile;
            /// <summary>A card tile with an arched top (creature tokens): how far the arch rises above its
            /// shoulders, in layout units. The card picture starts under the shoulders and the arch above them
            /// is filled with the card's own frame color (CardWidget.TileCrop).</summary>
            public float Arch;
        }

        /// <summary>Padding around the outline in the _soft picture (shadow and glow), in layout units.</summary>
        public const float SoftPad = 28f;

        // card tiles: creatures a little larger than the rest, both cut from the card at its own proportions:
        // inside the bezel, the card's top 55.3% (down to the bottom of the art) and 4.6% of border under it
        // (CardWidget.TileCrop, as thick as the card's border at its top and sides), 488 wide to about 293 tall
        static readonly Shape CreatureTile = new Shape { Art = "tile", Size = new Vector2(136, 114), Tile = true };
        static readonly Shape OtherTile = new Shape { Art = "tile_low", Size = new Vector2(124, 104), Tile = true };
        // a creature token: the creature tile with an arched top (make_pieces.py TOKEN_ARCH), so a token reads as
        // one at a glance; its bottom edge and stat plaque line up with the creatures beside it
        static readonly Shape TokenTile = new Shape { Art = "tile_token", Size = new Vector2(136, 114), Tile = true, Arch = 14f };

        static readonly Shape[] Shapes =
        {
            CreatureTile,   // Card (not used as a piece)
            CreatureTile,   // Creature
            TokenTile,      // Token
            OtherTile,      // Walker
            OtherTile,      // Land
            OtherTile,      // Artifact
            OtherTile,      // Enchant
        };

        /// <summary>The framed-art pieces used before the card tiles (brass frames drawn by make_pieces.py), kept
        /// so they can come back as an option.</summary>
        public static readonly Shape[] FramedShapes =
        {
            new Shape { Art = "creature", Size = new Vector2(136, 112), Plate = 24, PlateTop = true },   // Card (not used as a piece)
            new Shape { Art = "creature", Size = new Vector2(136, 112), Plate = 24, PlateTop = true },
            new Shape { Art = "token", Size = new Vector2(136, 112), Plate = 24, PlateTop = true },
            new Shape { Art = "walker", Size = new Vector2(124, 156), Plate = 44, Tall = true },
            new Shape { Art = "land", Size = new Vector2(124, 96), Plate = 24 },
            new Shape { Art = "artifact", Size = new Vector2(124, 96), Plate = 24 },
            new Shape { Art = "enchant", Size = new Vector2(124, 114), Plate = 24 },   // art window 124 x 91: the whole art crop
        };

        public static Shape Of(PieceKind kind) { return Shapes[(int)kind]; }

        /// <summary>Which piece a card on the battlefield becomes. Hidden (face-down, unknown) cards stay cards.</summary>
        public static PieceKind KindOf(JObject card)
        {
            if (card == null || card.Value<bool?>("hidden") == true) return PieceKind.Card;
            if (card.Value<bool?>("isCreature") == true)
                return card.Value<bool?>("token") == true ? PieceKind.Token : PieceKind.Creature;
            if (HasLoyalty(card)) return PieceKind.Walker;
            if (card.Value<bool?>("isLand") == true) return PieceKind.Land;
            string type = card.Value<string>("typeLine") ?? "";
            if (type.IndexOf("Artifact", System.StringComparison.OrdinalIgnoreCase) >= 0) return PieceKind.Artifact;
            return PieceKind.Enchant;
        }

        public static bool HasLoyalty(JObject card)
        {
            var l = card["loyalty"];
            return l != null && l.Type != JTokenType.Null && l.ToString().Length > 0;
        }

        /// <summary>The name as it fits on a piece: "Atraxa, Praetors' Voice" becomes "Atraxa", "Soldier Token" becomes "Soldier".</summary>
        public static string ShortName(JObject card)
        {
            string name = card.Value<string>("name") ?? "";
            if (card.Value<bool?>("token") == true && name.EndsWith(" Token")) name = name.Substring(0, name.Length - 6);
            int comma = name.IndexOf(", ", System.StringComparison.Ordinal);
            if (comma > 2) name = name.Substring(0, comma);
            return name;
        }

        /// <summary>What comes after the dash of a type line ("Legendary Creature - Angel" gives "Angel"),
        /// or the type itself when there is nothing after it.</summary>
        public static string Subtype(string typeLine)
        {
            if (string.IsNullOrEmpty(typeLine)) return "";
            int dash = typeLine.IndexOf(" - ", System.StringComparison.Ordinal);
            int len = 3;
            if (dash < 0) { dash = typeLine.IndexOf(" — ", System.StringComparison.Ordinal); }
            if (dash >= 0 && dash + len < typeLine.Length) return typeLine.Substring(dash + len).Trim();
            return typeLine.Replace("Legendary ", "").Replace("Basic ", "").Trim();
        }

        /// <summary>The colors a piece shows as gems: the card's own colors, or for a land the mana of its
        /// basic land types ("Forest Island" gives "GU"). Empty when it has none.</summary>
        public static string GemColors(JObject card)
        {
            var sb = new StringBuilder();
            string colors = (card.Value<string>("colors") ?? "").ToUpperInvariant();
            foreach (char c in "WUBRG")
                if (colors.IndexOf(c) >= 0) sb.Append(c);
            if (sb.Length == 0 && card.Value<bool?>("isLand") == true)
            {
                string type = card.Value<string>("typeLine") ?? "";
                if (type.Contains("Plains")) sb.Append('W');
                if (type.Contains("Island")) sb.Append('U');
                if (type.Contains("Swamp")) sb.Append('B');
                if (type.Contains("Mountain")) sb.Append('R');
                if (type.Contains("Forest")) sb.Append('G');
            }
            return sb.ToString();
        }

        /// <summary>The color of a piece's name plate and trim.</summary>
        public static Color PlateTint(JObject card, string gemColors)
        {
            if (gemColors.Length > 1) return new Color32(214, 176, 92, 255);                 // gold
            if (gemColors.Length == 1)
            {
                switch (gemColors[0])
                {
                    case 'W': return new Color32(238, 228, 196, 255);
                    case 'U': return new Color32(62, 118, 204, 255);
                    case 'B': return new Color32(86, 72, 104, 255);
                    case 'R': return new Color32(198, 74, 54, 255);
                    default: return new Color32(64, 142, 84, 255);
                }
            }
            if (card.Value<bool?>("isLand") == true) return new Color32(150, 128, 98, 255);    // earth
            return new Color32(158, 166, 180, 255);                                            // steel
        }

        /// <summary>Dark ink on a pale plate, pale ink on a dark one.</summary>
        public static Color InkOn(Color plate)
        {
            float lum = 0.299f * plate.r + 0.587f * plate.g + 0.114f * plate.b;
            return lum > 0.6f ? (Color)new Color32(34, 26, 18, 255) : (Color)new Color32(250, 246, 236, 255);
        }

        /// <summary>The short text of a piece's counter chip: "+3" for +1/+1 counters, "-2" for -1/-1,
        /// otherwise how many counters there are. Empty without counters.</summary>
        public static string CounterText(JObject card)
        {
            var counters = card["counters"] as JObject;
            if (counters == null) return "";
            int plus = 0, minus = 0, other = 0;
            foreach (var p in counters.Properties())
            {
                int n = (int)p.Value;
                string key = p.Name.ToUpperInvariant().Replace("/", "").Replace("+", "P").Replace("-", "M").Replace(" ", "");
                if (key == "P1P1") plus += n;
                else if (key == "M1M1") minus += n;
                else other += n;
            }
            if (plus + minus + other == 0) return "";
            if (other == 0 && minus == 0) return "+" + plus;
            if (other == 0 && plus == 0) return "−" + minus;
            return (plus + minus + other).ToString();
        }

        /// <summary>Two permanents with the same key look the same and can share a stack (shown once with
        /// a count). Only tokens and lands stack; anything fighting, or carrying an aura or equipment, stands alone.
        /// <paramref name="tapped"/> is left out of the key on purpose: the caller keeps an untapped and a
        /// tapped stack of the same permanent side by side.</summary>
        public static string StackKey(JObject card, bool isHost)
        {
            if (isHost || card.Value<bool?>("hidden") == true) return null;
            bool token = card.Value<bool?>("token") == true, land = card.Value<bool?>("isLand") == true;
            if (!token && !land) return null;
            if (card.Value<bool?>("attacking") == true || card.Value<bool?>("blocking") == true) return null;
            if (card.Value<bool?>("chosen") == true) return null;
            var counters = card["counters"];
            return string.Join("|", card.Value<string>("name"), card.Value<string>("typeLine"), card.Value<string>("colors"),
                (string)card["power"], (string)card["toughness"], (string)card["damage"],
                counters != null ? counters.ToString(Newtonsoft.Json.Formatting.None) : "",
                card.Value<bool?>("selectable") == true ? "s" : "", card.Value<bool?>("actionable") == true ? "a" : "",
                card.Value<bool?>("summoningSick") == true ? "z" : "", card.Value<bool?>("faceDown") == true ? "f" : "");
        }
    }
}

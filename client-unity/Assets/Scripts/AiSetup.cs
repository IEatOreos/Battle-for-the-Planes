// Battle for the Planes - the AI opponent you set up on the menu's AI Opponent page: its name, its portrait
// and how well it plays, kept between sessions (the deck it plays is kept by MainMenu, beside your own).
//
// Difficulty is the AI's skill, a hidden level from Novice to Master (the engine's AiSkill.java), offered here as
// Easy, Normal and Hard. Its play style (aggressive, balanced, defensive, or the way its deck wants) is a choice
// of its own, as is a personality in its place (Gambler, Control Mage, Hoarder: the engine's AiPersonality.java). The engine lists both in its "ai_options" message. Skill is never tied to rank: in ranked play every
// player, human or AI, starts the season Unranked. Portraits are Forge's own avatars: one picture in Forge's skin folder holding
// 100 x 100 squares, which the engine reads and describes, so the client only crops it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public static class AiSetup
    {
        const string PrefName = "planes.ai.name", PrefAvatar = "planes.ai.avatar", PrefProfile = "planes.ai.profile", PrefBorder = "planes.ai.border",
                     PrefStyle = "planes.ai.style";
        public const string DefaultName = "Forge AI";
        /// <summary>Portrait choices besides Forge's avatars: the art of the AI's commander, or a random avatar each game.</summary>
        public const int CommanderArt = -1, RandomAvatar = -2;
        /// <summary>A different skill level each game (the engine picks it).</summary>
        public const string RandomProfile = "Random";
        /// <summary>The skill the AI gets when nothing else is chosen: Normal.</summary>
        public const string DefaultSkill = "veteran";
        /// <summary>The play style that follows the AI's deck.</summary>
        public const string AutoStyle = "auto";

        // The difficulties the menus offer, easiest first: Easy, Normal and Hard. The engine's six levels stay
        // underneath (novice, apprentice, adept, veteran, expert, master); the ranked bots use all six (Meta/RankedBots.cs).
        static readonly string[] Offered = { "apprentice", "veteran", "master" };
        static readonly string[] Styles = { AutoStyle, "aggressive", "balanced", "defensive" };
        /// <summary>The personalities: play styles with habits of their own, chosen in place of a plain style.</summary>
        static readonly string[] Personalities = { "gambler", "control-mage", "hoarder" };
        // the six levels, with the engine's own words for them (filled from "ai_options")
        static readonly List<string> levels = new List<string> { "novice", "apprentice", "adept", "veteran", "expert", "master" };
        static readonly Dictionary<string, string> levelNames = new Dictionary<string, string>();
        static readonly List<Vector2Int> cells = new List<Vector2Int>();
        static int cellSize = 100;
        static string spritePath;
        static Texture2D sprite;
        static bool spriteTried;

        /// <summary>The avatar on the AI's seat in the game being played (-1: its commander's art).</summary>
        public static int GameAvatar = CommanderArt;

        public static void SetOptions(JObject msg)
        {
            if (msg["levels"] is JArray lv && lv.Count > 0)
            {
                levels.Clear();
                foreach (var l in lv.OfType<JObject>())
                {
                    string id = l.Value<string>("id");
                    if (string.IsNullOrEmpty(id)) continue;
                    levels.Add(id);
                    levelNames[id] = l.Value<string>("label") ?? id;
                }
            }
            cells.Clear();
            if (msg["avatars"] is JArray a)
                foreach (var xy in a.OfType<JArray>())
                    if (xy.Count >= 2) cells.Add(new Vector2Int((int)xy[0], (int)xy[1]));
            cellSize = msg.Value<int?>("avatarSize") ?? 100;
            string path = msg.Value<string>("avatarSprite");
            if (path != spritePath) { spritePath = path; sprite = null; spriteTried = false; }
        }

        // ------------------------------------------------------------------ the saved choice

        public static string Name
        {
            get { string n = PlayerPrefs.GetString(PrefName, DefaultName); return string.IsNullOrWhiteSpace(n) ? DefaultName : n.Trim(); }
            set { PlayerPrefs.SetString(PrefName, string.IsNullOrWhiteSpace(value) ? DefaultName : value.Trim()); PlayerPrefs.Save(); }
        }

        /// <summary>An index into Forge's avatars, or CommanderArt or RandomAvatar.</summary>
        public static int Avatar
        {
            get
            {
                int a = PlayerPrefs.GetInt(PrefAvatar, CommanderArt);
                return a == RandomAvatar || a == CommanderArt || (a >= 0 && (cells.Count == 0 || a < cells.Count)) ? a : CommanderArt;
            }
            set { PlayerPrefs.SetInt(PrefAvatar, value); PlayerPrefs.Save(); }
        }

        /// <summary>The AI's avatar border (Borders.cs). Its own choice, any border, apart from yours.</summary>
        public static string Border
        {
            get
            {
                string b = PlayerPrefs.GetString(PrefBorder, "");
                return Borders.Get(b) != null ? b : Borders.Default;
            }
            set { PlayerPrefs.SetString(PrefBorder, value ?? ""); PlayerPrefs.Save(); }
        }

        /// <summary>The AI's difficulty: a skill level id ("apprentice", "veteran", "master"...) or Random.</summary>
        public static string Profile
        {
            get { return Offer(Known(PlayerPrefs.GetString(PrefProfile, DefaultSkill))); }
            set { PlayerPrefs.SetString(PrefProfile, value); PlayerPrefs.Save(); }
        }

        /// <summary>The offered difficulty nearest a skill level: Novice and Apprentice are Easy, Adept and Veteran
        /// Normal, Expert and Master Hard.</summary>
        public static string Offer(string skill)
        {
            switch (skill)
            {
                case "novice": case "apprentice": return "apprentice";
                case "expert": case "master": return "master";
                case RandomProfile: return RandomProfile;
                default: return DefaultSkill;
            }
        }

        /// <summary>A saved difficulty as a skill level: a level id stays, one of Forge's old AI profiles (saved
        /// before skill levels) becomes the level it played like, anything else is Normal.</summary>
        public static string Known(string p)
        {
            if (p == RandomProfile || levels.Contains(p)) return p;
            switch (p)
            {
                case "Hard": return "expert";
                case "Hardest": return "master";
                default: return DefaultSkill;     // Default, Reckless, Cautious, Experimental
            }
        }

        /// <summary>The AI's play style: auto (plays the way its deck wants), aggressive, balanced, defensive, or a
        /// personality (gambler, control-mage, hoarder).</summary>
        public static string Style
        {
            get
            {
                string s = PlayerPrefs.GetString(PrefStyle, "");
                if (string.IsNullOrEmpty(s))
                {
                    // a choice saved before styles: Forge's Reckless and Cautious were styles
                    string old = PlayerPrefs.GetString(PrefProfile, "");
                    s = old == "Reckless" ? "aggressive" : old == "Cautious" ? "defensive" : AutoStyle;
                }
                return Styles.Contains(s) || Personalities.Contains(s) ? s : AutoStyle;
            }
            set { PlayerPrefs.SetString(PrefStyle, value); PlayerPrefs.Save(); }
        }

        /// <summary>The difficulties to offer, easiest first, with "Random" last.</summary>
        public static List<string> Profiles()
        {
            var list = Offered.Where(levels.Contains).ToList();
            if (list.Count == 0) list.Add(DefaultSkill);
            list.Add(RandomProfile);
            return list;
        }

        public static List<string> StyleChoices() { return Styles.ToList(); }

        public static List<string> PersonalityChoices() { return Personalities.ToList(); }

        public static bool IsPersonality(string style) { return Personalities.Contains(style); }

        /// <summary>"Easy", "Normal", "Hard"; the other levels by their own names (Novice, Adept, Expert).</summary>
        public static string Label(string skill)
        {
            switch (skill)
            {
                case "apprentice": return "Easy";
                case "veteran": return "Normal";
                case "master": return "Hard";
                case RandomProfile: return "Surprise me";
                case null: return "Normal";
            }
            string n;
            if (levelNames.TryGetValue(skill, out n)) return n;
            string known = Known(skill);
            return known != skill ? Label(known) : skill;
        }

        public static string Blurb(string skill)
        {
            switch (skill)
            {
                case "apprentice": return "Knows the basics. Doesn't think ahead, sometimes forgets a spell or holds back its attackers, and brings a casual deck.";
                case "veteran": return "Forge's standard AI. Plays out its options before it acts and brings a solid deck. A fair, all-round opponent.";
                case "master": return "Forge's strongest settings: it thinks furthest ahead, plays carefully and brings one of the strongest decks. Expect long turns.";
                case RandomProfile: return "A different difficulty each game. The loading screen tells you which.";
                default: return "One of the AI's skill levels.";
            }
        }

        public static string StyleLabel(string style)
        {
            switch (style)
            {
                case "aggressive": return "Aggressive";
                case "balanced": return "Balanced";
                case "defensive": return "Defensive";
                case "gambler": return "Gambler";
                case "control-mage": return "Control Mage";
                case "hoarder": return "Hoarder";
                default: return "Its deck's";
            }
        }

        public static string StyleBlurb(string style)
        {
            switch (style)
            {
                case "aggressive": return "Attacks into trades and races you.";
                case "balanced": return "Trades when it's ahead and blocks when it isn't.";
                case "defensive": return "Holds back, guards its life total and rarely trades.";
                case "gambler": return "Takes risky attacks, sometimes throws in everything, and loves coin flips and dice. Wins less often, by design.";
                case "control-mage": return "Holds counterspells and removal for your turn and keeps mana open instead of tapping out.";
                case "hoarder": return "Builds up a big board and waits, then swings with everything when the attack is big enough.";
                default: return "Plays the way its deck is built: aggressive with a fast deck, defensive with a slow one.";
            }
        }

        /// <summary>The AI's difficulty in a "game_starting" message ("opponent" or "player"): its skill, or the
        /// Forge profile an older engine sends.</summary>
        public static string LabelOf(JObject msg, string who)
        {
            if (msg == null) return Label(null);
            return Label(msg.Value<string>(who + "Skill") ?? msg.Value<string>(who + "Profile") ?? msg.Value<string>("skill") ?? msg.Value<string>("profile"));
        }

        /// <summary>The opponent for "start_game". A random portrait is picked here, so the table shows the
        /// same one the engine was told about.</summary>
        public static object ForStart()
        {
            int avatar = Avatar;
            if (avatar == RandomAvatar) avatar = cells.Count > 0 ? UnityEngine.Random.Range(0, cells.Count) : CommanderArt;
            GameAvatar = avatar;
            return new { name = Name, skill = Profile, style = Style, avatar };
        }

        // ------------------------------------------------------------------ four-player Commander

        /// <summary>The AI seats of a four-player game, in turn order after you: on your left, across, on your right.</summary>
        public const int FourSeats = 3;
        public static readonly string[] SeatPlaces = { "On your left", "Across from you", "On your right" };
        /// <summary>The names of the seats your own AI opponent (the AI Opponent page) doesn't take.</summary>
        static readonly string[] SeatNames = { "", "Vesna", "Corrin" };

        /// <summary>A seat's name: the first is your AI opponent from the AI Opponent page.</summary>
        public static string SeatName(int seat)
        {
            if (seat <= 0) return Name;
            string n = SeatNames[Mathf.Min(seat, SeatNames.Length - 1)];
            // never the same name twice at one table (the engine tells players apart by name)
            return string.Equals(n, Name, StringComparison.OrdinalIgnoreCase) ? n + " " + (seat + 1) : n;
        }

        /// <summary>A seat's difficulty (its own choice; the first seat starts from the AI Opponent page's).</summary>
        public static string SeatProfile(int seat)
        {
            return Offer(Known(PlayerPrefs.GetString("planes.four.profile" + seat, Profile)));
        }

        public static void SetSeatProfile(int seat, string profile)
        {
            PlayerPrefs.SetString("planes.four.profile" + seat, profile);
            PlayerPrefs.Save();
        }

        /// <summary>The deck a seat plays (a deck id), or null for a Commander precon that suits the seat's difficulty.</summary>
        public static string SeatDeck(int seat)
        {
            string d = PlayerPrefs.GetString("planes.four.deck" + seat, "");
            return string.IsNullOrEmpty(d) ? null : d;
        }

        public static void SetSeatDeck(int seat, string deckId)
        {
            PlayerPrefs.SetString("planes.four.deck" + seat, deckId ?? "");
            PlayerPrefs.Save();
        }

        /// <summary>A seat's portrait: the first seat's from the AI Opponent page; the others' are picked at random
        /// once and kept (or the commander's art when there are no Forge avatars).</summary>
        public static int SeatAvatar(int seat)
        {
            if (seat <= 0) return Avatar;
            int a = PlayerPrefs.GetInt("planes.four.avatar" + seat, RandomAvatar);
            if (a >= 0 && a < cells.Count) return a;
            if (cells.Count == 0) return CommanderArt;
            a = UnityEngine.Random.Range(0, cells.Count);
            PlayerPrefs.SetInt("planes.four.avatar" + seat, a);
            PlayerPrefs.Save();
            return a;
        }

        /// <summary>The three AI opponents of a four-player "start_game", in seating order.</summary>
        public static object[] ForFourPlayer()
        {
            var seats = new object[FourSeats];
            gameAvatars.Clear();
            for (int i = 0; i < FourSeats; i++)
            {
                int avatar = SeatAvatar(i);
                if (avatar == RandomAvatar) avatar = cells.Count > 0 ? UnityEngine.Random.Range(0, cells.Count) : CommanderArt;
                seats[i] = new { name = SeatName(i), skill = SeatProfile(i), style = Style, avatar, deck = SeatDeck(i) };
            }
            return seats;
        }

        /// <summary>Each AI's portrait in the game being played, by name (from game_starting's "opponents").</summary>
        static readonly Dictionary<string, int> gameAvatars = new Dictionary<string, int>();

        /// <summary>Notes the portraits of a four-player game's AIs, as the engine names them.</summary>
        public static void SetGameOpponents(JArray opponents)
        {
            gameAvatars.Clear();
            if (opponents == null) return;
            foreach (var o in opponents.OfType<JObject>())
            {
                string name = o.Value<string>("name");
                if (!string.IsNullOrEmpty(name)) gameAvatars[name] = o.Value<int?>("avatar") ?? CommanderArt;
            }
        }

        /// <summary>The portrait of the AI called <paramref name="name"/> in the game being played.</summary>
        public static int GameAvatarOf(string name)
        {
            int a;
            return name != null && gameAvatars.TryGetValue(name, out a) ? a : GameAvatar;
        }

        // ------------------------------------------------------------------ portraits

        public static int AvatarCount => cells.Count;

        /// <summary>Forge's avatar picture, read from its skin folder the first time it is needed.</summary>
        static Texture2D Sprite()
        {
            if (sprite != null || spriteTried) return sprite;
            spriteTried = true;
            try
            {
                if (!string.IsNullOrEmpty(spritePath) && File.Exists(spritePath))
                {
                    var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (t.LoadImage(File.ReadAllBytes(spritePath)))
                    {
                        t.wrapMode = TextureWrapMode.Clamp;
                        sprite = t;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("Could not read Forge's avatars: " + e.Message);
            }
            return sprite;
        }

        /// <summary>Rings this size or smaller (in 1920 x 1080 units) use the 512 x 512 copy of a portrait.</summary>
        public const float SmallPortrait = 256f;

        static int portraitLoads, trimFrame = -1;

        /// <summary>The remastered portrait for Forge avatar <paramref name="index"/>: Resources/Art/avatar/NNN.png,
        /// or its small copy (avatar/small/NNN) for a ring of <paramref name="size"/> up to SmallPortrait. Null if
        /// there is none. Portraits are not kept in a cache of our own, so the ones no page shows any more can be
        /// freed (TrimPortraits).</summary>
        public static Texture2D Portrait(int index, float size = 0f)
        {
            if (index < 0) return null;
            string n = index.ToString("D3");
            Texture2D t = null;
            if (size > 0f && size <= SmallPortrait) t = Resources.Load<Texture2D>("Art/avatar/small/" + n);
            if (t == null) t = Resources.Load<Texture2D>("Art/avatar/" + n);
            if (t != null) portraitLoads++;
            return t;
        }

        /// <summary>Called when a page is cleared: after a page that showed many portraits (the Store, a picker),
        /// asks Unity to free the ones nothing shows any more, on the next frame (once the old page is gone).</summary>
        public static void TrimPortraits()
        {
            if (portraitLoads >= 24) trimFrame = Time.frameCount + 1;
        }

        /// <summary>From the app's Update: true once when the trim asked for by TrimPortraits is due.</summary>
        public static bool TrimDue()
        {
            if (trimFrame < 0 || Time.frameCount < trimFrame) return false;
            trimFrame = -1;
            portraitLoads = 0;
            return true;
        }

        /// <summary>Shows Forge avatar number <paramref name="index"/> in img: the remastered portrait when there
        /// is one, else the square from Forge's sheet. <paramref name="size"/> is the ring's size, for picking the
        /// small copy (0: unknown, use the full one). False if there is no such avatar.</summary>
        public static bool ShowAvatar(RawImage img, int index, float size = 0f)
        {
            if (img == null || index < 0 || index >= cells.Count) return false;
            var portrait = Portrait(index, size);
            if (portrait != null)
            {
                img.texture = portrait;
                img.uvRect = new Rect(0f, 0f, 1f, 1f);
                img.color = Color.white;
                return true;
            }
            var tex = Sprite();
            if (tex == null || tex.width <= 0 || tex.height <= 0) return false;
            var c = cells[index];
            float w = tex.width, h = tex.height;
            img.texture = tex;
            // Unity counts texture rows from the bottom; the engine counts pixels from the top
            img.uvRect = new Rect(c.x / w, 1f - (c.y + cellSize) / h, cellSize / w, cellSize / h);
            img.color = Color.white;
            return true;
        }
    }

    /// <summary>A round portrait in a brass ring or an avatar border (Frame), like the ones on the table: a Forge
    /// avatar, a commander's art, or the game's emblem with a question mark for "random".</summary>
    public class AiPortrait
    {
        public readonly RectTransform Root;
        readonly RawImage art, border;
        readonly Image emblem, ring;
        readonly Text mark;

        public AiPortrait(Transform parent, float size, string name = "Portrait", Sprite fallback = null)
        {
            Root = UIKit.Rect(name, parent);
            Root.sizeDelta = new Vector2(size, size);
            var shade = UIKit.Panel("Shade", Root, new Color(0, 0, 0, 0.6f), Skin.Sprite("glow"));
            shade.rectTransform.Place(0, -size * 0.06f, size * 1.7f, size * 1.7f);
            var back = UIKit.Panel("Back", Root, MenuKit.Ink, Theme.Round);
            back.rectTransform.Fill(size * 0.08f);
            var window = UIKit.Panel("Window", Root, Color.white, Theme.Round);
            window.rectTransform.Fill(size * 0.1f);
            window.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            art = MenuKit.Art("Art", window.transform);
            art.rectTransform.Fill();
            emblem = UIKit.Panel("Emblem", window.transform, new Color(1, 1, 1, 0.85f), fallback ?? Skin.Sprite("emblem"));
            emblem.rectTransform.Fill(fallback == null ? -size * 0.12f : 0f);
            emblem.preserveAspect = true;
            mark = UIKit.Title("Mark", window.transform, "?", Mathf.RoundToInt(size * 0.46f), Theme.Brass);
            mark.rectTransform.Fill();
            MenuKit.Shadowed(mark, 1f);
            ring = UIKit.Panel("Ring", Root, Color.white, Skin.Sprite("orb_ring"));
            ring.rectTransform.Fill(-2);
            border = Borders.Layer(Root, size);
            foreach (var g in Root.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
        }

        /// <summary>Puts avatar border <paramref name="id"/> around the portrait in place of the brass ring
        /// (the ring stays when the border has no art). Yours: Profile.EquippedBorder; the AI's: AiSetup.Border.</summary>
        public AiPortrait Frame(string id)
        {
            Borders.Show(border, ring, id);
            return this;
        }

        /// <summary>Shows a portrait choice. For the commander's art, <paramref name="deck"/> is the AI's deck
        /// (from the deck list), or null when it isn't known before the game.</summary>
        public void Show(int avatar, JObject deck)
        {
            art.color = new Color(1, 1, 1, 0);
            emblem.gameObject.SetActive(true);
            mark.gameObject.SetActive(avatar == AiSetup.RandomAvatar);
            if (avatar >= 0)
            {
                if (AiSetup.ShowAvatar(art, avatar, Root.sizeDelta.x)) emblem.gameObject.SetActive(false);
            }
            else if (avatar == AiSetup.CommanderArt && deck != null)
            {
                string card = deck.Value<string>("artCard");
                if (!string.IsNullOrEmpty(card))
                {
                    emblem.gameObject.SetActive(false);
                    MenuKit.LoadArt(art, card, deck.Value<string>("artSet"), "art_crop", 1f, 0.62f, true);
                }
            }
            if (avatar == AiSetup.RandomAvatar) emblem.color = new Color(1, 1, 1, 0.35f);
            else emblem.color = new Color(1, 1, 1, 0.85f);
        }
    }
}

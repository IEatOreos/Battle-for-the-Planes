// Battle for the Planes - the AI opponent you set up on the menu's AI Opponent page: its name, its portrait
// and how well it plays, kept between sessions (the deck it plays is kept by MainMenu, beside your own).
//
// Difficulty is one of Forge's AI profiles (Forge calls them "AI personalities"); the engine lists them in
// its "ai_options" message. Portraits are Forge's own avatars: one picture in Forge's skin folder holding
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
        const string PrefName = "planes.ai.name", PrefAvatar = "planes.ai.avatar", PrefProfile = "planes.ai.profile", PrefBorder = "planes.ai.border";
        public const string DefaultName = "Forge AI";
        /// <summary>Portrait choices besides Forge's avatars: the art of the AI's commander, or a random avatar each game.</summary>
        public const int CommanderArt = -1, RandomAvatar = -2;
        /// <summary>A different Forge AI profile each game (the engine picks it).</summary>
        public const string RandomProfile = "Random";

        // easiest to hardest, then the odd one; any profile the engine has that isn't listed goes at the end
        static readonly string[] Order = { "Reckless", "Cautious", "Default", "Hard", "Hardest", "Experimental" };
        static readonly List<string> profiles = new List<string> { "Default" };
        static readonly List<Vector2Int> cells = new List<Vector2Int>();
        static int cellSize = 100;
        static string spritePath;
        static Texture2D sprite;
        static bool spriteTried;

        /// <summary>The avatar on the AI's seat in the game being played (-1: its commander's art).</summary>
        public static int GameAvatar = CommanderArt;

        public static void SetOptions(JObject msg)
        {
            if (msg["profiles"] is JArray p && p.Count > 0)
            {
                profiles.Clear();
                profiles.AddRange(p.Select(x => (string)x).Where(x => !string.IsNullOrEmpty(x)));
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

        public static string Profile
        {
            get
            {
                string p = PlayerPrefs.GetString(PrefProfile, "Default");
                return p == RandomProfile || profiles.Contains(p) ? p : "Default";
            }
            set { PlayerPrefs.SetString(PrefProfile, value); PlayerPrefs.Save(); }
        }

        /// <summary>The difficulties to offer, easiest first, with "Random" last.</summary>
        public static List<string> Profiles()
        {
            var list = Order.Where(profiles.Contains).ToList();
            list.AddRange(profiles.Where(p => !list.Contains(p)));
            list.Add(RandomProfile);
            return list;
        }

        public static string Label(string profile)
        {
            switch (profile)
            {
                case "Default": return "Normal";
                case RandomProfile: return "Surprise me";
                default: return profile;
            }
        }

        public static string Blurb(string profile)
        {
            switch (profile)
            {
                case "Reckless": return "Attacks into trades and races you. Aggressive, and the easiest to punish.";
                case "Cautious": return "Holds back, guards its life total and rarely trades. Longer, slower games.";
                case "Default": return "Forge's standard AI. A fair, all-round opponent.";
                case "Hard": return "Plays out a few lines in its head before it acts. Turns take a little longer.";
                case "Hardest": return "Thinks deepest and plays most carefully. Expect long turns.";
                case "Experimental": return "Forge's testing ground for new AI ideas. Strong at times, odd at others.";
                case RandomProfile: return "A different difficulty each game. The loading screen tells you which.";
                default: return "One of Forge's AI personalities.";
            }
        }

        /// <summary>The opponent for "start_game". A random portrait is picked here, so the table shows the
        /// same one the engine was told about.</summary>
        public static object ForStart()
        {
            int avatar = Avatar;
            if (avatar == RandomAvatar) avatar = cells.Count > 0 ? UnityEngine.Random.Range(0, cells.Count) : CommanderArt;
            GameAvatar = avatar;
            return new { name = Name, profile = Profile, avatar };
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
            string p = PlayerPrefs.GetString("planes.four.profile" + seat, Profile);
            return p == RandomProfile || profiles.Contains(p) ? p : Profile;
        }

        public static void SetSeatProfile(int seat, string profile)
        {
            PlayerPrefs.SetString("planes.four.profile" + seat, profile);
            PlayerPrefs.Save();
        }

        /// <summary>The deck a seat plays (a deck id), or null for a random Commander precon each game.</summary>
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
                seats[i] = new { name = SeatName(i), profile = SeatProfile(i), avatar, deck = SeatDeck(i) };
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

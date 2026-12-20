// Battle for the Planes - the loading screen between the menu and a game. It shows the two decks and one
// progress bar, nothing else, while the card art of both decks is fetched (so cards never appear as blank
// placeholders mid-game) and the table is set up behind it; then it fades away. Art is cached on disk
// (CardImages), so only the first game with a deck waits for downloads; after that it is a short moment.
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public class ArtPreload
    {
        /// <summary>True once the art is in: the game's messages may flow (the table is built behind the screen).</summary>
        public bool Done { get; private set; }

        GameObject panel;
        CanvasGroup group;
        RectTransform fill, glint;
        const float BarWidth = 900, BarHeight = 14;
        /// <summary>The share of the bar the downloads fill; the rest fills while the table is set up.</summary>
        const float DownloadShare = 0.88f;
        /// <summary>The screen stays at least this long, and this long after the art is in, so the table is
        /// fully laid out (and the pictures on it shown) before it fades.</summary>
        const float MinShown = 1.1f, SettleTime = 0.75f, FadeTime = 0.35f;
        /// <summary>No progress for this long: go on without the rest of the art rather than wait forever.</summary>
        const float StallTime = 25f;

        float target, shown, started, lastProgress, doneAt = -1f, fadeFrom = -1f;

        /// <summary>Starts fetching every card in the two lists (`{ name, set }` objects from game_starting)
        /// behind the loading screen on <paramref name="parent"/>.</summary>
        public static ArtPreload Begin(RectTransform parent, JArray yourCards, JArray opponentCards, string yourDeck, string opponentDeck,
                                       string opponentLine = null)
        {
            var p = new ArtPreload();
            CardImages.Learn(yourCards);
            CardImages.Learn(opponentCards);
            var cards = Cards(yourCards).Concat(Cards(opponentCards)).ToList();
            var images = CardImages.Instance;
            p.Build(parent, yourDeck, opponentDeck, opponentLine);
            if (images == null || cards.Count == 0 || images.Missing(cards) == 0)
                p.Finish();
            else
                images.Preload(cards, p.Progress, p.Finish);
            return p;
        }

        static IEnumerable<(string name, string set)> Cards(JArray a)
        {
            if (a == null) yield break;
            foreach (var t in a)
            {
                var o = t as JObject;
                if (o != null) yield return ((string)o["name"], CardImages.SetOf(o));
            }
        }

        void Build(RectTransform parent, string yourDeck, string opponentDeck, string opponentLine)
        {
            var root = UIKit.Rect("ArtPreload", parent).Fill();
            panel = root.gameObject;
            group = panel.AddComponent<CanvasGroup>();
            var block = UIKit.Panel("Block", root, new Color(0, 0, 0, 1f));     // nothing behind shows through
            block.rectTransform.Fill();
            Backdrop.Create(root, "loading", 0.50f);
            started = lastProgress = Time.unscaledTime;

            // the match: your deck against theirs
            var you = UIKit.Title("You", root, MainMenu.DisplayName(yourDeck), 46, Theme.Brass);
            float up = string.IsNullOrEmpty(opponentLine) ? 0 : 10;
            you.rectTransform.Place(0, 118 + up, 1500, 64);
            MenuKit.Shadowed(you, 0.9f);
            var vs = UIKit.Title("Versus", root, "vs", 26, Theme.TextDim);
            vs.rectTransform.Place(0, 70 + up, 400, 36);
            MenuKit.Shadowed(vs);
            var them = UIKit.Title("Them", root, MainMenu.DisplayName(opponentDeck), 46, Theme.Brass);
            them.rectTransform.Place(0, 22 + up, 1500, 64);
            MenuKit.Shadowed(them, 0.9f);
            if (!string.IsNullOrEmpty(opponentLine))
            {
                // who plays it: the AI's name and difficulty from the AI Opponent page
                var who = UIKit.Label("Who", root, opponentLine, 22, Theme.Aether);
                who.rectTransform.Place(0, -14, 1500, 30);
                MenuKit.Shadowed(who, 0.9f);
            }

            // the bar: a dark track, a glowing fill and a glint that runs along it
            var halo = UIKit.Sliced("Halo", root, "frame_glow", new Color(Theme.Aether.r, Theme.Aether.g, Theme.Aether.b, 0.22f));
            halo.rectTransform.Place(0, -78, BarWidth + 70, BarHeight + 62);
            halo.raycastTarget = false;
            var track = UIKit.Sliced("Track", root, "pill", new Color(0.03f, 0.04f, 0.10f, 0.9f));
            track.rectTransform.Place(0, -78, BarWidth + 8, BarHeight + 8);
            track.raycastTarget = false;
            var bar = UIKit.Sliced("Fill", track.transform, "pill", Theme.Aether);
            bar.raycastTarget = false;
            fill = bar.rectTransform;
            fill.anchorMin = new Vector2(0, 0.5f);
            fill.anchorMax = new Vector2(0, 0.5f);
            fill.pivot = new Vector2(0, 0.5f);
            fill.anchoredPosition = new Vector2(4, 0);
            fill.sizeDelta = new Vector2(BarHeight, BarHeight);
            var shine = UIKit.Panel("Glint", fill, new Color(1f, 1f, 1f, 0.55f), Skin.Sprite("glow"));
            shine.raycastTarget = false;
            glint = shine.rectTransform;
            glint.anchorMin = glint.anchorMax = new Vector2(0, 0.5f);
            glint.sizeDelta = new Vector2(120, BarHeight + 22);

            panel.AddComponent<Ticker>().Tick = Tick;
            MenuKit.FadeIn(root, 0.25f, 0f);
        }

        void Progress(int finished, int total)
        {
            if (Done || panel == null) return;
            float t = total == 0 ? 1f : (float)finished / total;
            if (t * DownloadShare > target) lastProgress = Time.unscaledTime;
            target = Mathf.Max(target, t * DownloadShare);
        }

        void Tick()
        {
            float now = Time.unscaledTime;
            if (!Done && now - lastProgress > StallTime) Finish();
            if (Done)
                // the table is being set up: fill the rest of the bar over the settle time
                target = Mathf.Max(target, Mathf.Lerp(DownloadShare, 1f, (now - doneAt) / SettleTime));
            shown = Mathf.MoveTowards(Mathf.Lerp(shown, target, Time.unscaledDeltaTime * 6f), target, Time.unscaledDeltaTime * 0.15f);
            float w = Mathf.Max(BarHeight, BarWidth * shown);
            fill.sizeDelta = new Vector2(w, BarHeight);
            float run = (now - started) * 0.9f % 1f;
            glint.anchoredPosition = new Vector2(Mathf.Lerp(-60f, w + 60f, run), 0);

            if (fadeFrom < 0 && Done && shown > 0.995f && now - doneAt >= SettleTime && now - started >= MinShown)
                fadeFrom = now;
            if (fadeFrom >= 0)
            {
                float f = (now - fadeFrom) / FadeTime;
                group.alpha = 1f - Mathf.Clamp01(f);
                group.blocksRaycasts = false;
                if (f >= 1f) Object.Destroy(panel);
            }
        }

        void Finish()
        {
            if (Done) return;
            Done = true;
            doneAt = Time.unscaledTime;
        }
    }
}

// Battle for the Planes - fetches the card art of both decks before a game is shown, behind a loading
// screen with a progress bar, so cards never appear as blank placeholders mid-game. Art is cached on
// disk (CardImages), so only the first game with a deck waits; after that this finishes at once.
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public class ArtPreload
    {
        public bool Done { get; private set; }

        GameObject panel;
        RectTransform fill;
        Text count;
        const float BarWidth = 760;

        /// <summary>Starts fetching every card in the two lists (`{ name, set }` objects from game_starting).
        /// Shows a loading screen on <paramref name="parent"/> only if something has to be downloaded.</summary>
        public static ArtPreload Begin(RectTransform parent, JArray yourCards, JArray opponentCards, string yourDeck, string opponentDeck)
        {
            var p = new ArtPreload();
            CardImages.Learn(yourCards);
            CardImages.Learn(opponentCards);
            var cards = Cards(yourCards).Concat(Cards(opponentCards)).ToList();
            var images = CardImages.Instance;
            if (images == null || cards.Count == 0 || images.Missing(cards) == 0)
            {
                p.Done = true;
                return p;
            }
            p.Build(parent, yourDeck, opponentDeck);
            images.Preload(cards, p.Progress, p.Finish);
            return p;
        }

        static IEnumerable<(string name, string set)> Cards(JArray a)
        {
            if (a == null) yield break;
            foreach (var t in a)
            {
                var o = t as JObject;
                if (o != null) yield return ((string)o["name"], (string)o["set"]);
            }
        }

        void Build(RectTransform parent, string yourDeck, string opponentDeck)
        {
            var root = UIKit.Rect("ArtPreload", parent).Fill();
            panel = root.gameObject;
            Backdrop.Create(root, "loading", 0.50f);

            var title = UIKit.Title("Title", root, "Gathering the cards", 54, Theme.Brass);
            title.rectTransform.Place(0, 130, 1400, 80);
            MenuKit.Shadowed(title, 0.9f);
            var decks = UIKit.Label("Decks", root, MainMenu.DisplayName(yourDeck) + "    vs    " + MainMenu.DisplayName(opponentDeck), 26, Theme.Text);
            decks.rectTransform.Place(0, 62, 1500, 40);
            MenuKit.Shadowed(decks);
            MenuKit.Divider(root, 0, 26, 520);

            var track = UIKit.Sliced("Track", root, "pill", new Color(0.04f, 0.05f, 0.12f, 0.85f));
            track.rectTransform.Place(0, -24, BarWidth + 8, 22);
            track.raycastTarget = false;
            var bar = UIKit.Sliced("Fill", track.transform, "pill", Theme.Aether);
            bar.raycastTarget = false;
            fill = bar.rectTransform;
            fill.anchorMin = new Vector2(0, 0.5f);
            fill.anchorMax = new Vector2(0, 0.5f);
            fill.pivot = new Vector2(0, 0.5f);
            fill.anchoredPosition = new Vector2(4, 0);
            fill.sizeDelta = new Vector2(14, 14);

            count = UIKit.Label("Count", root, "Downloading card art from Scryfall...", 21, Theme.Text);
            count.rectTransform.Place(0, -66, 1200, 34);
            MenuKit.Shadowed(count);
            var note = UIKit.Label("Note", root,
                "Only the first game with these decks waits for this. The art is saved for next time.", 17, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Italic);
            note.rectTransform.Place(0, -102, 1200, 30);
            MenuKit.Shadowed(note);

            var skip = MenuKit.Btn("Skip", root, "Play now", Finish, 20);
            skip.GetComponent<RectTransform>().Place(0, -180, 220, 50);
            MenuKit.FadeIn(root, 0.25f, 0f);
        }

        void Progress(int finished, int total)
        {
            if (Done || fill == null) return;
            float t = total == 0 ? 1f : (float)finished / total;
            fill.sizeDelta = new Vector2(Mathf.Max(14, BarWidth * t), 14);
            count.text = "Downloading card art from Scryfall...  " + finished + " / " + total;
        }

        void Finish()
        {
            if (Done) return;
            Done = true;
            if (panel != null) Object.Destroy(panel);
        }
    }
}

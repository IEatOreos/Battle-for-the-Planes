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

        /// <summary>Starts fetching every card in the two lists (`{ name, set }` objects from game_starting).
        /// Shows a loading screen on <paramref name="parent"/> only if something has to be downloaded.</summary>
        public static ArtPreload Begin(RectTransform parent, JArray yourCards, JArray opponentCards, string yourDeck, string opponentDeck)
        {
            var p = new ArtPreload();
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
                if (t is JObject o) yield return ((string)o["name"], (string)o["set"]);
        }

        void Build(RectTransform parent, string yourDeck, string opponentDeck)
        {
            var shade = UIKit.Panel("ArtPreload", parent, new Color(0.02f, 0.02f, 0.05f, 0.94f));
            shade.rectTransform.Fill();
            panel = shade.gameObject;

            var title = UIKit.Label("Title", shade.transform, "Gathering the cards", 46, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
            title.rectTransform.Place(0, 120, 1200, 70);
            var decks = UIKit.Label("Decks", shade.transform, (yourDeck ?? "") + "   vs   " + (opponentDeck ?? ""), 24, Theme.Text);
            decks.rectTransform.Place(0, 60, 1400, 40);

            var track = UIKit.Panel("Track", shade.transform, new Color(1, 1, 1, 0.08f));
            track.rectTransform.Place(0, 0, 760, 14);
            track.raycastTarget = false;
            var bar = UIKit.Panel("Fill", track.transform, Theme.Aether);
            bar.raycastTarget = false;
            fill = bar.rectTransform;
            fill.anchorMin = new Vector2(0, 0);
            fill.anchorMax = new Vector2(0, 1);
            fill.pivot = new Vector2(0, 0.5f);
            fill.offsetMin = fill.offsetMax = Vector2.zero;

            count = UIKit.Label("Count", shade.transform, "Downloading card art from Scryfall...", 20, Theme.TextDim);
            count.rectTransform.Place(0, -40, 1200, 34);
            var note = UIKit.Label("Note", shade.transform,
                "Only the first game with these decks waits for this; the art is saved for next time.", 17, Theme.TextDim);
            note.rectTransform.Place(0, -76, 1200, 30);

            var skip = UIKit.Button("Skip", shade.transform, "Play now", Finish, null, 18);
            skip.GetComponent<RectTransform>().Place(0, -150, 200, 44);
        }

        void Progress(int finished, int total)
        {
            if (Done || fill == null) return;
            float t = total == 0 ? 1f : (float)finished / total;
            fill.sizeDelta = new Vector2(760 * t, 0);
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

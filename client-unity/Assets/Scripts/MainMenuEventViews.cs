// Battle for the Planes - the full-screen views of the limited events (MainMenuEvents.cs opens them):
//
//   the draft      the pack in front of you, card by card. Click a card to choose it and again (or Pick) to take
//                  it; the seven other drafters (bots shown as players) pick at the same time and the packs move on. "Your picks" shows what
//                  you have so far. Hovering a card shows it large on the right.
//   the deck       your pool on the left (click a card to put it in your deck), your deck on the right (click a
//                  row to take it out), the basic lands (free, any number) under it. Auto Build has the engine
//                  build a deck from your pool; Suggest Lands fills up to 40 with lands in your colors. Done saves.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public partial class MainMenu
    {
        RectTransform draftView, buildView, eventPreview;
        bool draftBusy, draftShowPool, buildClosing;
        int draftSelected = -1;
        readonly List<Image> draftHalos = new List<Image>();
        List<string> buildMain = new List<string>();
        readonly Dictionary<string, int> buildLands = new Dictionary<string, int>();
        float buildPoolScroll = 1f, buildDeckScroll = 1f;
        ScrollRect buildPoolRect, buildDeckRect;
        static readonly string[] LandLetters = { "W", "U", "B", "R", "G" };
        static readonly string[] LandNames = { "Plains", "Island", "Swamp", "Mountain", "Forest" };

        /// <summary>The overlay was cleared: the views and the event window went with it.</summary>
        void ForgetEventViews()
        {
            draftView = buildView = eventPreview = null;
            eventWin = null;
            draftHalos.Clear();
            draftBusy = buildClosing = false;
        }

        void CloseEventViews()
        {
            if (draftView != null) UnityEngine.Object.Destroy(draftView.gameObject);
            if (buildView != null) UnityEngine.Object.Destroy(buildView.gameObject);
            draftView = buildView = eventPreview = null;
            draftHalos.Clear();
            draftBusy = buildClosing = false;
            if (eventWin != null) eventWin.gameObject.SetActive(true);
        }

        /// <summary>The lobby hides while a full-screen view is over it.</summary>
        void HideLobby()
        {
            if (eventWin != null) eventWin.gameObject.SetActive(false);
        }

        /// <summary>A card: its picture (the exact printing), with its name under it until the picture comes.</summary>
        RectTransform EventCard(Transform parent, JObject card, float w, float h, Action onClick, bool dim = false)
        {
            var face = UIKit.Panel("Card", parent, new Color32(24, 26, 44, 255), MenuKit.Rounded);
            face.type = Image.Type.Sliced;
            face.rectTransform.sizeDelta = new Vector2(w, h);
            var nameText = UIKit.Label("Name", face.transform, card.Value<string>("name"), w > 160 ? 18 : 14, Theme.Text);
            nameText.rectTransform.Fill(10);
            var pic = MenuKit.Art("Picture", face.transform);
            pic.rectTransform.Fill();
            pic.raycastTarget = false;
            MenuKit.LoadArt(pic, card.Value<string>("name"), CardImages.SetOf(card) ?? card.Value<string>("set"), "normal", dim ? 0.45f : 1f, 1f, false);
            if (onClick != null)
            {
                var b = face.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() => onClick());
            }
            MenuKit.OnHover(face, () => ShowEventPreview(card), () => HideEventPreview());
            return face.rectTransform;
        }

        void ShowEventPreview(JObject card)
        {
            if (eventPreview == null) return;
            UIKit.Clear(eventPreview);
            eventPreview.gameObject.SetActive(true);
            var pic = MenuKit.Art("Big", eventPreview);
            pic.rectTransform.Fill();
            pic.raycastTarget = false;
            MenuKit.LoadArt(pic, card.Value<string>("name"), CardImages.SetOf(card) ?? card.Value<string>("set"), "normal", 1f, 1f, true);
        }

        void HideEventPreview()
        {
            if (eventPreview != null) eventPreview.gameObject.SetActive(false);
        }

        static RectTransform ViewRoot(string name, Transform parent)
        {
            var root = UIKit.Rect(name, parent).Fill();
            var bg = UIKit.Panel("Shade", root, new Color32(6, 8, 20, 248));
            bg.rectTransform.Fill();
            return root;
        }

        // ------------------------------------------------------------------ the draft

        void OpenDraftView()
        {
            if (eventRun == null || eventRun["pack"] == null) return;
            CloseEventViews();
            draftShowPool = false;
            draftSelected = -1;
            HideLobby();
            draftView = ViewRoot("DraftView", overlay);
            BuildDraftView();
            MenuKit.FadeIn(draftView, 0.18f, 0f);
        }

        void BuildDraftView()
        {
            if (draftView == null || eventRun == null) return;
            draftBusy = false;
            draftSelected = -1;
            draftHalos.Clear();
            for (int i = draftView.childCount - 1; i >= 1; i--) UnityEngine.Object.Destroy(draftView.GetChild(i).gameObject);
            var run = eventRun;
            var pack = (run["pack"] as JArray ?? new JArray()).OfType<JObject>().ToList();
            var pool = (run["pool"] as JArray ?? new JArray()).OfType<JObject>().ToList();

            var title = UIKit.Title("Title", draftView, run.Value<string>("name"), 34, Color.white, TextAnchor.MiddleLeft);
            title.rectTransform.Place(-420, 490, 1000, 50);
            MenuKit.Shadowed(title);
            var where = UIKit.Label("Where", draftView, "Pack " + run.Value<int?>("round") + " of " + (run.Value<int?>("rounds") ?? 3)
                + "   ·   Pick " + run.Value<int?>("pick") + " of " + run.Value<int?>("picksPerRound"), 24, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Bold);
            where.rectTransform.Place(-420, 446, 1000, 34);
            var back = MenuKit.Btn("BackToEvent", draftView, "Back to event", () => { CloseEventViews(); BuildEventLobby(); }, 18);
            back.GetComponent<RectTransform>().Place(820, 480, 220, 52);
            var toggle = MenuKit.Btn("ShowPicks", draftView, draftShowPool ? "Show the pack" : "Your picks (" + pool.Count + ")", () =>
            {
                draftShowPool = !draftShowPool;
                BuildDraftView();
            }, 18);
            toggle.GetComponent<RectTransform>().Place(580, 480, 240, 52);

            // the large picture of the card under the pointer
            eventPreview = UIKit.Rect("Preview", draftView);
            eventPreview.Place(700, -30, 440, 614);
            eventPreview.gameObject.SetActive(false);

            if (draftShowPool)
            {
                BuildPoolGrid(draftView, pool, -240, -40, 1380, 880);
            }
            else
            {
                // up to 15 cards: rows of 7
                const float w = 176, h = 246, gap = 14;
                int perRow = 7;
                float left = -940 + w / 2 + 20, top = 370 - h / 2;
                for (int i = 0; i < pack.Count; i++)
                {
                    int index = i;
                    var card = pack[i];
                    var rt = EventCard(draftView, card, w, h, () => DraftClick(index));
                    rt.anchoredPosition = new Vector2(left + (i % perRow) * (w + gap), top - (i / perRow) * (h + gap));
                    var halo = MenuKit.Halo(rt, Theme.Brass, 14);
                    draftHalos.Add(halo);
                }
                var hint = UIKit.Label("Hint", draftView, "Click a card to choose it, then click it again or press Pick.", 18, Theme.TextDim, TextAnchor.MiddleLeft);
                hint.rectTransform.Place(-480, -440, 920, 30);
                var pick = MenuKit.Btn("Pick", draftView, "Pick", () => { if (draftSelected >= 0) DraftPick(draftSelected); }, 26, MenuKit.Teal, true);
                pick.GetComponent<RectTransform>().Place(250, -440, 260, 70);
            }

            // the picks by color, at the bottom
            var counts = new Dictionary<char, int>();
            foreach (var c in pool)
            {
                string colors = c.Value<string>("colors") ?? "";
                if ((c.Value<string>("typeLine") ?? "").Contains("Land") && colors.Length == 0) continue;
                char k = colors.Length == 0 ? 'C' : colors.Length > 1 ? 'M' : colors[0];
                int n; counts.TryGetValue(k, out n); counts[k] = n + 1;
            }
            var names = new Dictionary<char, string> { { 'W', "White" }, { 'U', "Blue" }, { 'B', "Black" }, { 'R', "Red" }, { 'G', "Green" }, { 'M', "Multicolor" }, { 'C', "Colorless" } };
            string summary = "Your picks: " + pool.Count + (counts.Count == 0 ? "" : "   ·   " + string.Join("   ", "WUBRGMC".Where(counts.ContainsKey).Select(k => names[k] + " " + counts[k]).ToArray()));
            var sum = UIKit.Label("Summary", draftView, summary, 18, Theme.Text, TextAnchor.MiddleLeft);
            sum.rectTransform.Place(-420, -500, 1000, 30);
        }

        void DraftClick(int index)
        {
            if (draftBusy) return;
            if (draftSelected == index) { DraftPick(index); return; }
            draftSelected = index;
            for (int i = 0; i < draftHalos.Count; i++) if (draftHalos[i] != null) draftHalos[i].gameObject.SetActive(i == index);
            DeckChosenSound();
        }

        void DraftPick(int index)
        {
            if (draftBusy || eventRun == null) return;
            draftBusy = true;
            for (int i = 0; i < draftHalos.Count; i++) if (draftHalos[i] != null && i != index) draftHalos[i].transform.parent.GetComponent<Image>().color = new Color(0.4f, 0.4f, 0.4f, 1f);
            BattleAudio.Play("Cards/Draw", BattleAudio.Ui);
            send(new { type = "limited_pick", id = eventRun.Value<string>("id"), index });
        }

        /// <summary>Cards in a scrolling grid, sorted by color then mana value; click runs onClick with the card.</summary>
        ScrollRect BuildPoolGrid(Transform parent, List<JObject> cards, float x, float y, float w, float h, Action<JObject> onClick = null, float cardW = 150)
        {
            ScrollRect scroll;
            var grid = MenuKit.ScrollGrid("Pool", parent, new Vector2(cardW, cardW * 1.4f), new Vector2(10, 12), out scroll);
            ((RectTransform)grid.parent.parent).Place(x, y, w, h);
            foreach (var c in SortCards(cards))
            {
                var card = c;
                var rt = EventCard(grid, card, cardW, cardW * 1.4f, onClick != null ? () => onClick(card) : (Action)null);
                MenuKit.PassScroll(rt, scroll);
            }
            return scroll;
        }

        static int ColorRank(JObject c)
        {
            string colors = c.Value<string>("colors") ?? "";
            bool land = (c.Value<string>("typeLine") ?? "").Contains("Land");
            if (land) return 8;
            if (colors.Length > 1) return 6;
            if (colors.Length == 0) return 7;
            return "WUBRG".IndexOf(colors[0]) + 1;
        }

        static IEnumerable<JObject> SortCards(IEnumerable<JObject> cards)
        {
            return cards.OrderBy(ColorRank).ThenBy(c => c.Value<int?>("mv") ?? 0).ThenBy(c => c.Value<string>("name"));
        }

        // ------------------------------------------------------------------ the deck

        void OpenBuildView()
        {
            if (eventRun == null || eventRun["pool"] == null || eventRun.Value<string>("stage") == "draft") return;
            CloseEventViews();
            buildMain = (eventRun["main"] as JArray ?? new JArray()).Select(k => (string)k).Where(k => k != null).ToList();
            buildLands.Clear();
            var lands = eventRun["lands"] as JObject;
            foreach (var l in LandLetters) buildLands[l] = lands != null ? lands.Value<int?>(l) ?? 0 : 0;
            buildPoolScroll = buildDeckScroll = 1f;
            HideLobby();
            buildView = ViewRoot("BuildView", overlay);
            BuildBuildView();
            MenuKit.FadeIn(buildView, 0.18f, 0f);
        }

        int BuildLandCount { get { return buildLands.Values.Sum(); } }

        void BuildBuildView()
        {
            if (buildView == null || eventRun == null) return;
            if (buildPoolRect != null) buildPoolScroll = buildPoolRect.verticalNormalizedPosition;
            if (buildDeckRect != null) buildDeckScroll = buildDeckRect.verticalNormalizedPosition;
            for (int i = buildView.childCount - 1; i >= 1; i--) UnityEngine.Object.Destroy(buildView.GetChild(i).gameObject);
            var pool = (eventRun["pool"] as JArray ?? new JArray()).OfType<JObject>().ToList();
            var byKey = new Dictionary<string, JObject>();
            foreach (var c in pool) { string k = c.Value<string>("key"); if (k != null && !byKey.ContainsKey(k)) byKey[k] = c; }
            // what's left of the pool: every copy not in the deck
            var left = new List<JObject>(pool);
            foreach (var k in buildMain)
            {
                int at = left.FindIndex(c => c.Value<string>("key") == k);
                if (at >= 0) left.RemoveAt(at);
            }
            var deckCards = buildMain.Where(byKey.ContainsKey).Select(k => byKey[k]).ToList();
            int total = deckCards.Count + BuildLandCount;

            var title = UIKit.Title("Title", buildView, "Build your deck", 34, Color.white, TextAnchor.MiddleLeft);
            title.rectTransform.Place(-560, 490, 760, 50);
            MenuKit.Shadowed(title);
            var sub = UIKit.Label("Sub", buildView, eventRun.Value<string>("name") + "   ·   at least 40 cards   ·   basic lands are free", 18, Theme.TextDim, TextAnchor.MiddleLeft);
            sub.rectTransform.Place(-560, 452, 760, 28);

            var auto = MenuKit.Btn("AutoBuild", buildView, "Auto Build", () =>
            {
                buildClosing = false;
                send(new { type = "limited_autobuild", id = eventRun.Value<string>("id") });
            }, 18);
            auto.GetComponent<RectTransform>().Place(170, 480, 190, 52);
            var lands = MenuKit.Btn("SuggestLands", buildView, "Suggest Lands", () => { SuggestLands(deckCards); BuildBuildView(); }, 18);
            lands.GetComponent<RectTransform>().Place(370, 480, 200, 52);
            var clear = MenuKit.Btn("ClearDeck", buildView, "Clear", () => { buildMain.Clear(); foreach (var l in LandLetters) buildLands[l] = 0; BuildBuildView(); }, 18);
            clear.GetComponent<RectTransform>().Place(550, 480, 140, 52);
            var done = MenuKit.Btn("Done", buildView, "Done", SaveBuild, 24, MenuKit.Teal, true);
            done.GetComponent<RectTransform>().Place(790, 480, 240, 60);

            // the pool (left)
            var poolHead = UIKit.Label("PoolHead", buildView, "YOUR POOL  ·  " + left.Count + " cards not in your deck (click to add)", 16, MetaUI.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            poolHead.rectTransform.Place(-300, 410, 1240, 26);
            buildPoolRect = BuildPoolGrid(buildView, left, -300, -60, 1260, 920, c =>
            {
                string k = c.Value<string>("key");
                if (k == null) return;
                buildMain.Add(k);
                DeckChosenSound();
                BuildBuildView();
            }, 140);

            // the deck (right)
            var count = UIKit.Label("Count", buildView, "DECK  " + total + " / 40   <size=15><color=#A0A2C0>" + deckCards.Count + " spells and other cards, " + BuildLandCount + " basic lands</color></size>",
                                    20, total >= 40 ? Theme.Aether : Theme.Ember, TextAnchor.MiddleLeft, FontStyle.Bold);
            count.supportRichText = true;
            count.rectTransform.Place(640, 410, 600, 30);
            ScrollRect deckScroll;
            var list = UIKit.ScrollList("DeckList", buildView, out deckScroll);
            ((RectTransform)list.parent.parent).Place(640, 50, 600, 680);
            buildDeckRect = deckScroll;
            foreach (var c in SortCards(deckCards))
            {
                var card = c;
                string k = card.Value<string>("key");
                var row = MenuKit.Btn("Row", list, "", () =>
                {
                    int at = buildMain.IndexOf(k);
                    if (at >= 0) buildMain.RemoveAt(at);
                    PickerBackSound();
                    BuildBuildView();
                }, 16, new Color32(26, 30, 60, 235));
                UnityEngine.Object.Destroy(row.GetComponent<HoverPop>());
                UIKit.Height(row, 34);
                var name = UIKit.Label("Name", row.transform, (card.Value<int?>("mv") ?? 0) + "   " + card.Value<string>("name"), 17, Theme.Text, TextAnchor.MiddleLeft);
                name.rectTransform.Fill(4);
                name.rectTransform.offsetMin = new Vector2(16, 0);
                Stone.Cost(row.transform, card.Value<string>("manaCost"), 270, 0, 20);
                MenuKit.OnHover(row, () => ShowEventPreview(card), () => HideEventPreview());
            }

            // basic lands: - count +
            for (int i = 0; i < LandLetters.Length; i++)
            {
                string l = LandLetters[i];
                float y = -330 - (i / 3) * 70, x = 440 + (i % 3) * 200;
                var sym = UIKit.Panel("Mana" + l, buildView, Color.white, MenuKit.Mana(l[0]));
                sym.raycastTarget = false;
                sym.rectTransform.Place(x - 64, y, 34, 34);
                var minus = MenuKit.Btn("Less" + l, buildView, "-", () => { buildLands[l] = Math.Max(0, buildLands[l] - 1); BuildBuildView(); }, 22);
                minus.GetComponent<RectTransform>().Place(x - 22, y, 40, 40);
                var n = UIKit.Label("Count" + l, buildView, buildLands[l].ToString(), 22, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                n.rectTransform.Place(x + 22, y, 40, 40);
                var plus = MenuKit.Btn("More" + l, buildView, "+", () => { buildLands[l] = Math.Min(40, buildLands[l] + 1); BuildBuildView(); }, 22);
                plus.GetComponent<RectTransform>().Place(x + 66, y, 40, 40);
            }

            eventPreview = UIKit.Rect("Preview", buildView);
            eventPreview.Place(-300, -40, 420, 586);
            eventPreview.gameObject.SetActive(false);

            Canvas.ForceUpdateCanvases();
            if (buildPoolRect != null) buildPoolRect.verticalNormalizedPosition = buildPoolScroll;
            if (buildDeckRect != null) buildDeckRect.verticalNormalizedPosition = buildDeckScroll;
        }

        /// <summary>Fills the deck to 40 with basic lands split by the colored symbols of its cards (17 when the deck
        /// has 23 cards). With no colored card, nothing changes.</summary>
        void SuggestLands(List<JObject> deckCards)
        {
            var pips = new Dictionary<string, int>();
            foreach (var c in deckCards)
                foreach (var s in Stone.Symbols(c.Value<string>("manaCost")))
                    foreach (var l in LandLetters)
                        if (s.Contains(l)) { int n; pips.TryGetValue(l, out n); pips[l] = n + 1; }
            int all = pips.Values.Sum();
            if (all == 0) { toast("Put some colored cards in your deck first.", Theme.Ember); return; }
            int want = Math.Max(0, 40 - deckCards.Count);
            var order = LandLetters.Where(pips.ContainsKey).OrderByDescending(l => pips[l]).ToList();
            foreach (var l in LandLetters) buildLands[l] = 0;
            int given = 0;
            foreach (var l in order) { int n = (int)Math.Floor(want * (double)pips[l] / all); buildLands[l] = n; given += n; }
            for (int i = 0; given < want; i++, given++) buildLands[order[i % order.Count]]++;
        }

        void SaveBuild()
        {
            if (eventRun == null) return;
            buildClosing = true;
            var lands = new JObject();
            foreach (var l in LandLetters) lands[l] = buildLands[l];
            send(new { type = "limited_deck", id = eventRun.Value<string>("id"), main = buildMain.ToArray(), lands });
        }

        /// <summary>The engine has the deck (Done or Auto Build): Done goes back to the event, Auto Build shows the deck.</summary>
        void OnBuildSaved(JObject run)
        {
            eventRun = run;
            if (buildClosing)
            {
                CloseEventViews();
                string problem = run.Value<string>("deckProblem");
                toast(problem ?? "Deck saved. Press Play when you're ready.", problem != null ? Theme.Ember : Theme.Aether);
                BuildEventLobby();
                return;
            }
            buildMain = (run["main"] as JArray ?? new JArray()).Select(k => (string)k).Where(k => k != null).ToList();
            var lands = run["lands"] as JObject;
            foreach (var l in LandLetters) buildLands[l] = lands != null ? lands.Value<int?>(l) ?? 0 : 0;
            BuildBuildView();
        }
    }
}

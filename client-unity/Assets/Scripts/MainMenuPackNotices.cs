// Battle for the Planes - the reward notes of a pack opening (Step 4.3): what a pack gives beyond its cards (an
// achievement, a group milestone, a Wildcard Track wildcard, and anything those lead to) is given and saved the
// moment the pack arrives, as always, but no longer announced over the cards. The notes of that one opening are
// kept, by the opening's tag and each note's own source id, and shown once the player is back on the Packs page and
// it has finished appearing: one summary at the lower left, up to three rows, for four seconds (120 ms fades; a cut
// with reduced motion). More rows page in place. It never takes the pointer or focus. A new opening hides it at
// once; rows it had not really shown yet wait for the next return. Changing the selected pack neither repeats nor
// restarts it. A pack whose answer comes after its opening closed (Esc) joins the same summary, with its card count;
// on another page it is said as before. Errors and refunds are never held.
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
        /// <summary>For the review tools: what the Packs page did with a pack and its notes, as it happens.</summary>
        public static Action<string> PackTrace;
        static void Trace(string s) { if (PackTrace != null) PackTrace(s); }

        sealed class HeldNotice
        {
            public string Key, Label, Amount;
            public int Tag;
            public bool Track, Wild;
            public string Source;
        }

        readonly List<HeldNotice> heldNotices = new List<HeldNotice>();
        readonly HashSet<string> noticeKeys = new HashSet<string>();      // every note ever held: none is held twice
        RectTransform noticeHolder, noticePanel;
        CanvasGroup noticeFade;
        List<HeldNotice> noticeShowing;
        float noticeAt;
        bool noticeCalm;

        const float NoticeLen = 4f, NoticeFadeLen = 0.12f, NoticeSeenAfter = 1.0f, NoticeW = 510f;
        static readonly Color NoticeGold = new Color32(255, 216, 142, 255), NoticeBlue = new Color32(185, 227, 255, 255),
            NoticeText = new Color32(255, 246, 230, 255);

        /// <summary>Keeps one opening's notes (and, for a late pack, its card count) until the next settled Packs page.</summary>
        void HoldPackNotices(int tag, string product, List<Profile.RewardNotice> notices, int lateCards)
        {
            if (lateCards > 0) Add(tag, "pack", "cards", PackName(product), "+" + lateCards + " cards", false, false);
            foreach (var n in notices)
            {
                bool track = n.Source == "track";
                var amounts = n.Rewards.OfType<JObject>().ToList();
                bool wild = amounts.Count > 0 && amounts.All(r => r.Value<string>("kind") == "wildcard");
                string amount = track ? "+" + (amounts.Count > 0 ? amounts[0].Value<int?>("n") ?? 1 : 1)
                    : string.Join("  ", amounts.Select(r => "+" + Catalog.Describe(r)));
                Add(tag, n.Source, n.Id, n.Label, amount, track, wild || track);
            }
        }

        void Add(int tag, string source, string id, string label, string amount, bool track, bool wild)
        {
            string key = tag + "|" + source + "|" + id;
            if (!noticeKeys.Add(key)) { Trace("note " + key + " already held: ignored"); return; }
            heldNotices.Add(new HeldNotice { Key = key, Tag = tag, Source = source, Label = label, Amount = amount, Track = track, Wild = wild });
            Trace("hold note " + key + ": " + label + (amount.Length > 0 ? " " + amount : ""));
        }

        /// <summary>A pack answered after its opening had closed: the one place that says so. On the Packs page (or over
        /// another opening) it joins the held summary, which never covers an opening; anywhere else, plain toasts.</summary>
        void LatePackDone(int tag, string product, int cards, List<Profile.RewardNotice> notices)
        {
            if (page == Page.Packs && pageHolder != null)
            {
                HoldPackNotices(tag, product, notices, cards);
                return;
            }
            Trace("late tag " + tag + " away from Packs: said at once");
            toast("Your " + PackName(product) + " pack is in your collection: " + cards + " cards.", Theme.Aether);
            foreach (var n in notices) toast(n.Text, n.Color);
        }

        /// <summary>The Packs page as the player sees it at rest: no opening, nothing over it, its fade-in finished.</summary>
        bool PackPageSettled
        {
            get
            {
                return page == Page.Packs && opening == null && layers != null && layers.Count == 0 && content != null
                    && content.GetComponent<FadeInEffect>() == null && pageHolder != null && pageHolder.gameObject.activeInHierarchy
                    && layer.gameObject.activeInHierarchy;
            }
        }

        /// <summary>Each frame (OnTick): runs the summary on screen, or starts it once the page has settled.</summary>
        void PackNoticeTick()
        {
            if (noticeHolder == null) return;
            if (noticeShowing != null)
            {
                if (page != Page.Packs || opening != null || !layer.gameObject.activeInHierarchy) { InterruptPackNotice(false); return; }
                float e = Time.unscaledTime - noticeAt;
                float a = noticeCalm ? 1f : Mathf.Min(Mathf.Clamp01(e / NoticeFadeLen), Mathf.Clamp01((NoticeLen - e) / NoticeFadeLen));
                noticeFade.alpha = a;
                if (e < NoticeLen) return;
                foreach (var n in noticeShowing) heldNotices.Remove(n);
                Trace("summary done after " + e.ToString("0.00") + " s: " + string.Join(", ", noticeShowing.Select(n => n.Key)));
                ClearNoticePanel();
            }
            if (heldNotices.Count == 0 || !PackPageSettled) return;
            ShowNoticePage(heldNotices.Take(3).ToList());
        }

        /// <summary>Takes the summary away now (a new opening, another page). Rows it showed for long enough count as
        /// seen; the rest wait for the next settled Packs page.</summary>
        void InterruptPackNotice(bool reopen)
        {
            if (noticeShowing == null) return;
            float e = Time.unscaledTime - noticeAt;
            bool seen = e >= (noticeCalm ? 0f : NoticeFadeLen) + NoticeSeenAfter;
            if (seen) foreach (var n in noticeShowing) heldNotices.Remove(n);
            Trace("summary hidden after " + e.ToString("0.00") + " s (" + (reopen ? "a new opening" : "left the Packs page") + "): " +
                  (seen ? "counted as seen" : "kept for the next return"));
            ClearNoticePanel();
        }

        void ClearNoticePanel()
        {
            if (noticePanel != null) UnityEngine.Object.Destroy(noticePanel.gameObject);
            noticePanel = null;
            noticeFade = null;
            noticeShowing = null;
        }

        /// <summary>One page of the summary: a heading (Achievements, Wildcard Track, or Pack rewards for a mix) and up
        /// to three rows, each its label and what it gave. Left 56, bottom 72 of the 1920 x 1080 reference.</summary>
        void ShowNoticePage(List<HeldNotice> rows)
        {
            ClearNoticePanel();
            noticeShowing = rows;
            noticeAt = Time.unscaledTime;
            noticeCalm = Settings.ReducedMotion;
            bool allTrack = rows.All(r => r.Track), allAch = rows.All(r => r.Source == "achievement");
            // the heading names what the whole held set is, so a second page keeps the first one's heading
            bool mixed = heldNotices.Select(r => r.Track ? "track" : r.Source == "achievement" ? "achievement" : r.Source).Distinct().Count() > 1;
            string heading = mixed ? "Pack rewards" : allTrack ? "Wildcard Track" : allAch ? (heldNotices.Count == 1 ? "Achievement" : "Achievements") : "Pack rewards";
            var accent = !mixed && allTrack ? NoticeBlue : NoticeGold;
            float h = 70f + 39f * rows.Count;

            noticePanel = UIKit.Rect("PackSummary", noticeHolder);
            noticePanel.anchorMin = noticePanel.anchorMax = noticePanel.pivot = Vector2.zero;
            noticePanel.anchoredPosition = new Vector2(56f, 72f);
            noticePanel.sizeDelta = new Vector2(NoticeW, h);
            noticeFade = noticePanel.gameObject.AddComponent<CanvasGroup>();
            noticeFade.blocksRaycasts = false;
            noticeFade.interactable = false;
            noticeFade.alpha = noticeCalm ? 1f : 0f;
            var back = UIKit.Panel("Back", noticePanel, new Color32(9, 13, 30, 245));
            back.raycastTarget = false;
            back.rectTransform.Fill();
            Hairline(noticePanel, "Top", new Color(1f, 1f, 1f, 0.44f), true);
            Hairline(noticePanel, "Bottom", new Color(1f, 1f, 1f, 0.27f), false);
            var bar = UIKit.Panel("Accent", noticePanel, accent);
            bar.raycastTarget = false;
            PackArtKit.TopLeft(bar.rectTransform, 0f, 0f, 3f, h);

            var diamond = UIKit.Panel("Diamond", noticePanel, accent);
            diamond.raycastTarget = false;
            PackArtKit.TopLeft(diamond.rectTransform, 30f, 16f + 19.5f - 6f, 12f, 12f);
            diamond.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            diamond.rectTransform.anchoredPosition = new Vector2(36f, -(16f + 19.5f));
            diamond.rectTransform.localEulerAngles = new Vector3(0, 0, 45f);
            diamond.rectTransform.sizeDelta = new Vector2(9f, 9f);
            var title = UIKit.Title("Heading", noticePanel, heading, 20, accent, TextAnchor.MiddleLeft);
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            PackArtKit.TopLeft(title.rectTransform, 58f, 16f, NoticeW - 84f, 39f);

            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                float y = 16f + 39f + 39f * i;
                string label = r.Track && mixed ? "Wildcard Track: " + r.Label.ToLowerInvariant() : r.Label;
                var amount = UIKit.Label("Amount" + i, noticePanel, r.Amount, 26, r.Wild ? NoticeBlue : NoticeGold, TextAnchor.MiddleRight);
                amount.font = Theme.FontBold;
                amount.horizontalOverflow = HorizontalWrapMode.Overflow;
                float aw = Mathf.Min(amount.preferredWidth, 240f);
                PackArtKit.TopLeft(amount.rectTransform, NoticeW - 26f - 240f, y, 240f, 39f);
                if (amount.preferredWidth > 240f) { amount.horizontalOverflow = HorizontalWrapMode.Wrap; amount.resizeTextForBestFit = true; amount.resizeTextMinSize = 16; amount.resizeTextMaxSize = 26; }
                var text = UIKit.Label("Row" + i, noticePanel, label, 26, NoticeText, TextAnchor.MiddleLeft);
                float lw = NoticeW - 52f - aw - (aw > 0 ? 16f : 0f);
                PackArtKit.TopLeft(text.rectTransform, 26f, y, lw, 39f);
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = 17;
                text.resizeTextMaxSize = 26;
            }
            Trace("summary shown" + (noticeCalm ? " (cut in, reduced motion)" : "") + ": \"" + heading + "\", " +
                  string.Join("; ", rows.Select(r => r.Label + (r.Amount.Length > 0 ? " " + r.Amount : ""))) +
                  (heldNotices.Count > rows.Count ? " (" + (heldNotices.Count - rows.Count) + " more on the next page)" : ""));
        }

        static void Hairline(RectTransform parent, string name, Color color, bool top)
        {
            var l = UIKit.Panel(name, parent, color);
            l.raycastTarget = false;
            var rt = l.rectTransform;
            rt.anchorMin = new Vector2(0, top ? 1 : 0);
            rt.anchorMax = new Vector2(1, top ? 1 : 0);
            rt.pivot = new Vector2(0.5f, top ? 1 : 0);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0, 1);
        }
    }
}

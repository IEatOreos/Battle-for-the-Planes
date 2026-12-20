// Battle for the Planes - the Mastery page: one free reward track of 80 levels (Catalog mastery.levels),
// ten levels to a page (each page shares its first level with the one before), and a repeatable reward past
// the last level. Every game gives XP; wins, quests and some achievements give more. A level's rewards are
// given the moment it is reached, so the track only shows them: a check for earned, a lock for later.
// The rail slides between pages and retargets from wherever it is, so fast clicks never jump.
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public partial class MainMenu
    {
        const float ColW = 150f;
        int masteryPage = -1;

        static int MasteryPages { get { return Mathf.Max(1, Mathf.CeilToInt((Catalog.MaxLevel - 1) / 10f)); } }
        static int PageOfLevel(int level) { return Mathf.Clamp((level - 1) / 10 + 1, 1, MasteryPages); }

        void BuildMastery()
        {
            int level = Profile.Level, max = Catalog.MaxLevel;
            if (masteryPage < 1) masteryPage = PageOfLevel(level);

            // header: crest, name, XP; fixed while the rail moves
            var crest = new ArtSlot("Crest", content, "mastery/crest", new Color32(40, 46, 92, 255), "");
            crest.Root.Place(-800, 330, 150, 150);
            var lv = UIKit.Title("Level", crest.TextLayer, level.ToString(), 58, Theme.Brass);
            lv.rectTransform.Fill();
            MenuKit.Shadowed(lv, 1f);
            var name = UIKit.Title("SeasonName", content, Catalog.MasteryName, 40, Theme.Text, TextAnchor.MiddleLeft);
            name.rectTransform.Place(-340, 370, 760, 56);
            MenuKit.Shadowed(name, 0.9f);
            var line = UIKit.Label("LevelLine", content, level >= max ? "Level " + max + " reached. Every " + Catalog.Eco("infinityEvery", 1000).ToString("N0") + " XP more gives the repeat reward."
                : "Level " + level + " of " + max + "  ·  " + Profile.XpIntoLevel.ToString("N0") + " / " + Profile.XpForLevel.ToString("N0") + " XP to level " + (level + 1), 21, Theme.Aether, TextAnchor.MiddleLeft);
            line.rectTransform.Place(-340, 322, 760, 30);
            var bar = MetaUI.Progress(content, "XpBar", Profile.XpIntoLevel, Profile.XpForLevel, Theme.Aether, true, 18);
            bar.Place(-440, 284, 560, 18);
            var companion = new ArtSlot("Companion", content, "mastery/companion", new Color32(30, 34, 70, 200), "");
            companion.Root.Place(140, 340, 110, 110);
            tip.Attach(companion.Clickable(() => { }), () => "Companion", () => "A spot for a Mastery companion. Coming with the final art.", null, null, Tooltip.Side.Below, 280);
            var how = UIKit.Label("HowToEarn", content, "XP: " + Catalog.Eco("xpPerGame", 50) + " every game  ·  " + Catalog.Describe(Catalog.EcoRewards("weeklyWin")) +
                " for each of your first " + Catalog.Eco("weeklyWinCount", 15) + " wins a week  ·  " + Catalog.Describe(Catalog.EcoRewards("questRewards")) + " a quest",
                18, Theme.TextDim, TextAnchor.MiddleRight, FontStyle.Italic);
            how.rectTransform.Place(500, 300, 820, 28);

            // the rail
            var view = UIKit.Rect("Rail", content);
            view.Place(75, -30, 11 * ColW, 470);
            view.gameObject.AddComponent<RectMask2D>();
            var row = UIKit.Rect("Columns", view);
            row.anchorMin = row.anchorMax = new Vector2(0, 0.5f);
            row.pivot = new Vector2(0, 0.5f);
            row.sizeDelta = new Vector2((max + 1) * ColW, 470);
            for (int l = 1; l <= max; l++) LevelColumn(row, l, level);
            InfinityColumn(row, max, level);

            var pageLabel = UIKit.Label("PageLabel", content, "", 20, Theme.Text);
            pageLabel.rectTransform.Place(75, -280, 300, 30);
            var tween = row.gameObject.AddComponent<Tween>();
            tween.Speed = 9f;
            tween.Apply = v => row.anchoredPosition = new Vector2(-v * ColW, 0);
            Button prev = null, next = null;
            Action paint = () =>
            {
                pageLabel.text = "Page " + masteryPage + " / " + MasteryPages + "   ·   levels " + (1 + 10 * (masteryPage - 1)) + " to " + Mathf.Min(max, 11 + 10 * (masteryPage - 1));
                prev.interactable = masteryPage > 1;
                next.interactable = masteryPage < MasteryPages;
                prev.GetComponent<CanvasGroup>().alpha = masteryPage > 1 ? 1f : 0.3f;
                next.GetComponent<CanvasGroup>().alpha = masteryPage < MasteryPages ? 1f : 0.3f;
            };
            Action<int> go = d =>
            {
                masteryPage = Mathf.Clamp(masteryPage + d, 1, MasteryPages); // clamp before moving
                tween.To(10 * (masteryPage - 1));
                if (tip != null) tip.Hide();
                paint();
            };
            prev = MenuKit.IconBtn("MasteryPrev", content, "back", () => go(-1), 56);
            prev.GetComponent<RectTransform>().Place(-780, -30, 56, 56);
            prev.gameObject.AddComponent<CanvasGroup>();
            next = MenuKit.IconBtn("MasteryNext", content, "next", () => go(1), 56);
            next.GetComponent<RectTransform>().Place(900, -30, 56, 56);
            next.gameObject.AddComponent<CanvasGroup>();
            tween.Snap(10 * (masteryPage - 1));
            paint();
        }

        void LevelColumn(RectTransform row, int l, int current)
        {
            var col = UIKit.Rect("Level" + l, row);
            col.anchorMin = col.anchorMax = new Vector2(0, 0.5f);
            col.anchoredPosition = new Vector2((l - 0.5f) * ColW, 0);
            col.sizeDelta = new Vector2(ColW, 470);
            bool earned = l <= current;
            var num = UIKit.Title("Number", col, l.ToString(), 24, l == current ? Theme.Brass : earned ? Theme.Text : Theme.TextDim);
            num.rectTransform.Place(0, 186, 120, 34);
            if (l == current)
            {
                var marker = UIKit.Label("CurrentLevel", col, "YOU ARE HERE", 13, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
                marker.rectTransform.Place(0, 212, 140, 18);
                var arrow = UIKit.Icon("Arrow", col, "down", Theme.Brass, 18);
                arrow.rectTransform.anchoredPosition = new Vector2(0, 160);
            }
            var rewards = Catalog.MasteryRewards(l).OfType<JObject>().ToList();
            var upper = rewards.Where(r => r.Value<string>("kind") == "coins" || r.Value<string>("kind") == "pack" || r.Value<string>("kind") == "xp").ToList();
            var lower = rewards.Except(upper).ToList();
            RewardCell(col, "Upper", 70, upper, l, earned);
            RewardCell(col, "Lower", -100, lower, l, earned);
        }

        void RewardCell(RectTransform col, string name, float y, System.Collections.Generic.List<JObject> rewards, int level, bool earned)
        {
            var cell = new ArtSlot(name, col, rewards.Count == 0 ? "mastery/cell_empty" : "mastery/cell", rewards.Count == 0 ? new Color(1, 1, 1, 0.04f) : (Color)new Color32(24, 28, 58, 235), "");
            cell.Root.Place(0, y, ColW - 16, 150);
            if (rewards.Count == 0) return;
            for (int i = 0; i < rewards.Count && i < 3; i++)
            {
                var r = rewards[i];
                bool several = rewards.Count > 1;
                float ix = (i - (Mathf.Min(rewards.Count, 3) - 1) / 2f) * 46;
                if (r.Value<string>("kind") == "sleeve")
                {
                    // a card's shape (300 x 420), side by side with the other rewards rather than over them
                    var sl = ArtSlots.Sleeve("Sleeve", cell.ArtLayer, r.Value<string>("id"));
                    sl.rectTransform.Place(ix, 12, several ? 44 : 64, several ? 62 : 90);
                }
                else if (r.Value<string>("kind") == "border" && Borders.Art(r.Value<string>("id")) != null)
                {
                    // the frame itself, around your portrait
                    var p = new AiPortrait(cell.ArtLayer, rewards.Count > 1 ? 40 : 72, "Border" + i);
                    p.Root.anchoredPosition = new Vector2(ix, 8);
                    p.Show(Profile.Data.Avatar, null);
                    p.Frame(r.Value<string>("id"));
                }
                else
                {
                    var ic = ArtSlots.Icon("Icon" + i, cell.ArtLayer, Catalog.IconKey(r), MetaUI.RewardColor(r), rewards.Count > 1 ? 40 : 56);
                    ic.anchoredPosition = new Vector2(ix, 12);
                }
            }
            string summary = rewards.Count == 1 ? Short(rewards[0]) : rewards.Count + " rewards";
            var t = UIKit.Label("Text", cell.TextLayer, summary, 15, Theme.Text);
            t.rectTransform.Place(0, -52, ColW - 20, 36);
            if (earned)
            {
                var ck = UIKit.Icon("Earned", cell.Fx, "check", Theme.Aether, 30);
                ck.rectTransform.anchorMin = ck.rectTransform.anchorMax = new Vector2(1, 1);
                ck.rectTransform.anchoredPosition = new Vector2(-18, -18);
            }
            else
            {
                var dim = UIKit.Panel("Dim", cell.Fx, new Color(0, 0, 0, 0.35f));
                dim.raycastTarget = false;
                dim.rectTransform.Fill();
                var lk = ArtSlots.Icon("Lock", cell.Fx, "lock", Theme.TextDim, 24);
                lk.anchorMin = lk.anchorMax = new Vector2(1, 1);
                lk.anchoredPosition = new Vector2(-18, -18);
            }
            var list = new JArray(rewards.Cast<JToken>().ToArray());
            var hit = cell.Clickable(() => { });
            tip.Attach(hit, () => "Level " + level, () => earned ? "Earned." : "Reach level " + level + " to earn:", () => list, null, Tooltip.Side.Above, 320);
        }

        static string Short(JObject r)
        {
            int n = r.Value<int?>("n") ?? 1;
            switch (r.Value<string>("kind"))
            {
                case "coins": return n.ToString("N0") + " coins";
                case "pack": return n + (n == 1 ? " pack" : " packs");
                case "xp": return n + " XP";
                case "sleeve": return Catalog.SleeveName(r.Value<string>("id"));
                case "title": return "Title";
                case "avatar": return "Avatar";
                default: return "";
            }
        }

        void InfinityColumn(RectTransform row, int max, int current)
        {
            var col = UIKit.Rect("Infinity", row);
            col.anchorMin = col.anchorMax = new Vector2(0, 0.5f);
            col.anchoredPosition = new Vector2((max + 0.5f) * ColW, 0);
            col.sizeDelta = new Vector2(ColW, 470);
            var tile = new ArtSlot("Tile", col, "mastery/infinity", new Color32(60, 40, 90, 235), "");
            tile.Root.Place(0, -10, ColW - 16, 380);
            var sym = UIKit.Title("Symbol", tile.TextLayer, "∞", 64, Theme.Brass);
            sym.rectTransform.Place(0, 60, 120, 80);
            var t = UIKit.Label("Text", tile.TextLayer, Catalog.Describe(Catalog.EcoRewards("infinityReward")) + "\nevery " + Catalog.Eco("infinityEvery", 1000).ToString("N0") + " XP", 15, Theme.Text);
            t.rectTransform.Place(0, -60, ColW - 24, 60);
            var hit = tile.Clickable(() => { });
            tip.Attach(hit, () => "Beyond level " + max, () => "After level " + max + ", every " + Catalog.Eco("infinityEvery", 1000).ToString("N0") + " XP gives this again, as often as you like." +
                (current >= max ? "\nEarned so far: " + Profile.Data.InfinityClaimed + " times." : ""), () => Catalog.EcoRewards("infinityReward"), null, Tooltip.Side.Left, 320);
        }
    }
}

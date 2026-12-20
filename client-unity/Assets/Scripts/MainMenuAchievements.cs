// Battle for the Planes - the Achievements page: categories down the left (Recommended first: the unfinished
// goals closest to done), and on the right the category's groups. A group's header shows how many of its
// goals are done and opens to show a milestone track (rewards for finishing so many of the group's goals)
// and the goals themselves, each with its progress and prize. Rewards are given when a goal is reached.
// Everything comes from Catalog (achievements.categories); goals count the profile's stats, which games
// (MatchTracker), packs, quests and the Store add to.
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
        string achCategory = "recommended";
        readonly HashSet<string> achOpen = new HashSet<string> { "welcome" };

        void BuildAchievements()
        {
            var cats = Achievements.Categories.ToList();
            if (!cats.Any(c => c.Value<string>("id") == achCategory)) achCategory = cats.Count > 0 ? cats[0].Value<string>("id") : "";

            // left column and the seam beside it
            var left = new ArtSlot("CategoryColumn", content, "achievements/column", new Color(0.02f, 0.03f, 0.08f, 0.82f), "", false);
            left.Root.Place(-760, 0, 400, 1008);
            var seam = UIKit.Panel("Seam", left.Fx, new Color(Theme.Aether.r, Theme.Aether.g, Theme.Aether.b, 0.6f));
            seam.raycastTarget = false;
            seam.rectTransform.anchorMin = new Vector2(1, 0);
            seam.rectTransform.anchorMax = new Vector2(1, 1);
            seam.rectTransform.sizeDelta = new Vector2(3, 0);
            seam.rectTransform.anchoredPosition = Vector2.zero;
            var total = Achievements.Groups().SelectMany(Achievements.Goals).ToList();
            var head = UIKit.Title("Heading", left.TextLayer, "Achievements", 32, Theme.Text);
            head.rectTransform.Place(0, 430, 360, 44);
            var sum = UIKit.Label("Summary", left.TextLayer, total.Count(Achievements.Done) + " of " + total.Count + " complete", 18, Theme.TextDim);
            sum.rectTransform.Place(0, 394, 360, 26);
            for (int i = 0; i < cats.Count; i++)
            {
                var c = cats[i];
                string id = c.Value<string>("id");
                bool on = id == achCategory;
                var goals = c.Value<bool?>("computed") == true ? null : Achievements.Groups(c).SelectMany(Achievements.Goals).ToList();
                string count = goals == null ? "" : "   " + goals.Count(Achievements.Done) + "/" + goals.Count;
                var b = MenuKit.Btn("Category" + id, left.TextLayer, c.Value<string>("name") + count, () => { achCategory = id; ShowPage(Page.Achievements); },
                    on ? 24 : 21, on ? (Color)new Color32(40, 46, 92, 235) : new Color(0, 0, 0, 0));
                MenuKit.Flat(b);
                var t = b.GetComponentInChildren<Text>();
                t.alignment = TextAnchor.MiddleLeft;
                t.color = on ? Theme.Brass : Theme.Text;
                t.rectTransform.offsetMin = new Vector2(24, 0);
                b.GetComponent<RectTransform>().Place(0, 320 - i * 70, 360, on ? 62 : 54);
            }

            // the right pane
            ScrollRect scroll;
            var list = UIKit.ScrollList("Groups", content, out scroll);
            var pane = (RectTransform)list.parent.parent;
            pane.Place(200, 70, 1380, 760);
            pane.GetComponent<Image>().color = new Color(0, 0, 0, 0);
            list.GetComponent<VerticalLayoutGroup>().spacing = 12;
            scroll.onValueChanged.AddListener(_ => { if (tip != null) tip.Hide(); }); // no stale tooltips while scrolling

            var cat = cats.FirstOrDefault(c => c.Value<string>("id") == achCategory);
            if (cat == null) return;
            if (cat.Value<bool?>("computed") == true)
            {
                var title = UIKit.Title("Recommended", list, "Closest to done", 26, Theme.Brass, TextAnchor.MiddleLeft);
                UIKit.Height(title, 50);
                GoalGrid(list, Achievements.Recommended(9), scroll);
                return;
            }
            foreach (var g in Achievements.Groups(cat)) GroupBlock(list, g, scroll);
        }

        void GroupBlock(RectTransform list, JObject g, ScrollRect scroll)
        {
            string id = g.Value<string>("id");
            bool open = achOpen.Contains(id);
            var goals = Achievements.Goals(g).ToList();
            int done = goals.Count(Achievements.Done);

            var header = MenuKit.RoundPanel("Group" + id, list, open ? MenuKit.CardHover : MenuKit.Card);
            UIKit.Height(header, 92);
            var hb = header.gameObject.AddComponent<Button>();
            hb.transition = Selectable.Transition.None;
            hb.onClick.AddListener(() => { if (!achOpen.Remove(id)) achOpen.Add(id); ShowPage(Page.Achievements); });
            MenuKit.PassScroll(hb, scroll);
            var circle = UIKit.Panel("Count", header.transform, done == goals.Count ? Theme.Aether : (Color)new Color32(46, 52, 96, 255), Theme.Round);
            circle.raycastTarget = false;
            circle.rectTransform.anchorMin = circle.rectTransform.anchorMax = new Vector2(0, 0.5f);
            circle.rectTransform.anchoredPosition = new Vector2(56, 0);
            circle.rectTransform.sizeDelta = new Vector2(68, 68);
            var ct = UIKit.Label("N", circle.transform, done + "/" + goals.Count, 18, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            ct.rectTransform.Fill();
            var chev = UIKit.Icon("Chevron", header.transform, open ? "down" : "next", Theme.TextDim, 26);
            chev.rectTransform.anchorMin = chev.rectTransform.anchorMax = new Vector2(1, 0.5f);
            chev.rectTransform.anchoredPosition = new Vector2(-40, 0);
            var name = UIKit.Label("Name", header.transform, g.Value<string>("name"), 24, Theme.Text, TextAnchor.UpperLeft, FontStyle.Bold);
            name.rectTransform.Fill();
            name.rectTransform.offsetMin = new Vector2(110, 0);
            name.rectTransform.offsetMax = new Vector2(-80, -14);
            var desc = UIKit.Label("Text", header.transform, g.Value<string>("text"), 17, Theme.TextDim, TextAnchor.LowerLeft);
            desc.rectTransform.Fill();
            desc.rectTransform.offsetMin = new Vector2(110, 14);
            desc.rectTransform.offsetMax = new Vector2(-80, 0);
            if (!open) return;

            // the milestone track: rewards for finishing so many goals
            var track = Achievements.Track(g).ToList();
            if (track.Count > 0)
            {
                var row = UIKit.Rect("Track" + id, list);
                UIKit.Height(row, 90);
                float w = 900;
                var bar = MetaUI.Progress(row, "Bar", done, goals.Count, Theme.Brass, false, 12);
                bar.Place(-40, -6, w, 12);
                foreach (var t in track)
                {
                    int at = t.Value<int>("at");
                    var r = t["reward"] as JObject;
                    float x = -40 - w / 2 + w * at / Mathf.Max(1, goals.Count);
                    bool got = done >= at;
                    var mark = new ArtSlot("Milestone" + at, row, "achievements/milestone", got ? Theme.Brass : (Color)new Color32(46, 52, 96, 255), "");
                    mark.Root.Place(x, -6, 56, 56);
                    var ic = ArtSlots.Icon("Icon", mark.TextLayer, Catalog.IconKey(r), got ? new Color32(30, 22, 10, 255) : MetaUI.RewardColor(r), 30);
                    ic.anchoredPosition = Vector2.zero;
                    var n = UIKit.Label("At", row, at.ToString(), 15, Theme.TextDim);
                    n.rectTransform.Place(x, 34, 40, 20);
                    var hit = mark.Clickable(() => { });
                    MenuKit.PassScroll(hit, scroll);
                    tip.Attach(hit, () => "Complete " + at + " of " + goals.Count, () => got ? "Earned." : "Your reward:", () => new JArray(r), null, Tooltip.Side.Above, 300);
                }
            }
            GoalGrid(list, goals, scroll);
        }

        void GoalGrid(RectTransform list, List<JObject> goals, ScrollRect scroll)
        {
            for (int i = 0; i < goals.Count; i += 3)
            {
                var row = UIKit.Rect("GoalRow", list);
                UIKit.Height(row, 168);
                for (int k = 0; k < 3 && i + k < goals.Count; k++)
                    GoalCard(row, goals[i + k], -450 + k * 450, scroll);   // incomplete rows stay left-aligned
            }
        }

        void GoalCard(RectTransform row, JObject goal, float x, ScrollRect scroll)
        {
            bool done = Achievements.Done(goal);
            int have = Achievements.Progress(goal), need = goal.Value<int?>("goal") ?? 1;
            var card = new ArtSlot("Goal" + goal.Value<string>("id"), row, "achievements/card", done ? new Color32(26, 64, 70, 240) : new Color32(22, 34, 72, 240), "");
            card.Root.Place(x, 0, 430, 156);
            var t = UIKit.Label("Objective", card.TextLayer, goal.Value<string>("text"), 20, Theme.Text, TextAnchor.UpperLeft, FontStyle.Bold);
            t.rectTransform.Place(-20, 38, 360, 56);
            var bar = MetaUI.Progress(card.TextLayer, "Progress", have, need, done ? Theme.Aether : Theme.Brass, true, 18);
            bar.Place(-50, -34, 300, 18);
            var r = goal["reward"] as JObject;
            if (r != null)
            {
                var ic = ArtSlots.Icon("Prize", card.TextLayer, Catalog.IconKey(r), MetaUI.RewardColor(r), 40);
                ic.anchoredPosition = new Vector2(170, -30);
            }
            if (done)
            {
                var ck = UIKit.Icon("Done", card.Fx, "check", Theme.Aether, 32);
                ck.rectTransform.anchorMin = ck.rectTransform.anchorMax = new Vector2(1, 1);
                ck.rectTransform.anchoredPosition = new Vector2(-24, -24);
            }
            var hit = card.Clickable(() => { });
            MenuKit.PassScroll(hit, scroll);
            tip.Attach(hit, () => goal.Value<string>("text"), () => (done ? "Complete." : "Progress: " + have.ToString("N0") + " / " + need.ToString("N0")) + (r != null ? "\nPrize:" : ""),
                () => r != null ? new JArray(r) : null, null, Tooltip.Side.Above, 340);
        }
    }
}

// Battle for the Planes - the screens of ranked play (the rules are in Meta/Ranked.cs, the pictures in
// Meta/RankArt.cs):
//
//   Profile    "<season> - Season Rank" with three rank tiles, Constructed, Commander and Four-Player: the emblem in
//              its square, the rank in orange under it and the ladder in white (Mythic shows its BP under the
//              emblem, where Arena shows a percentage). Clicking a tile opens the Season Rank window.
//   Season Rank window   the ladder's emblem, rank, BP bar and record on the left, and on the right either the
//              season rewards (six chevron rows, Bronze to Mythic: packs, coins and card styles) or every rank
//              and tier (Bronze to Diamond, Tier 4 to Tier 1, then Mythic). Constructed / Commander / Four-Player above.
//   Play menu  under the Ranked queues, your rank for the chosen queue; it opens the same window.
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public partial class MainMenu
    {
        string rankLadder = Ranked.Constructed;
        int rankView;           // 0 season rewards, 1 all ranks

        const float RankWinW = 1640, RankWinH = 920;

        // ------------------------------------------------------------------ the Profile page's rank tiles

        /// <summary>One rank tile: the square with the emblem, the rank and the ladder's name under it.</summary>
        void RankTile(Transform parent, string ladder, float x, float y, float size)
        {
            int step = Ranked.Step(ladder);
            var tile = RankArt.Tile("RankTile" + ladder, parent, size);
            tile.Root.anchoredPosition = new Vector2(x, y);
            var emblem = RankArt.Emblem("Emblem", tile.Fx, ladder, size * 0.86f);
            emblem.anchoredPosition = new Vector2(0, step >= Ranked.Steps ? size * 0.16f : size * 0.06f);
            if (step >= Ranked.Steps)
            {
                var pct = UIKit.Label("MythicLine", tile.TextLayer, Ranked.MythicLine(ladder), (int)(size * 0.11f), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                pct.rectTransform.Place(0, -size * 0.36f, size, size * 0.16f);
                MenuKit.Shadowed(pct, 1f);
            }
            int big = size >= 200 ? 22 : 19, small = size >= 200 ? 19 : 16;
            var rank = UIKit.Label("RankName", parent, Ranked.Title(ladder), big, RankTitleColor(step), TextAnchor.MiddleCenter, FontStyle.Bold);
            rank.rectTransform.Place(x, y - size / 2 - 22, size + 60, 30);
            MenuKit.Shadowed(rank, 0.9f);
            var label = UIKit.Label("RankLadder", parent, Ranked.LadderLabel(ladder), small, Theme.TextDim, TextAnchor.MiddleCenter);
            label.rectTransform.Place(x, y - size / 2 - 46, size + 60, 26);
            MenuKit.Shadowed(label, 0.9f);
            var b = tile.Clickable(() => OpenRankDetails(ladder));
            var pop = tile.Root.gameObject.AddComponent<HoverPop>();
            pop.Scale = 1.04f;
            if (tip != null)
                tip.Attach(b, () => Ranked.LadderLabel(ladder), () => RankSummary(ladder), null, () => "Click for the season's rewards and every rank.", Tooltip.Side.Right, 320);
        }

        /// <summary>Arena writes the rank in orange; Mythic in its own red-orange.</summary>
        static Color RankTitleColor(int step)
        {
            return step >= Ranked.Steps ? Ranked.RankColor(Ranked.MythicRank) : RankArt.UnrankedOrange;
        }

        static string RankSummary(string ladder)
        {
            var s = Ranked.State(ladder);
            if (!s.Placed) return "Unranked. Win or lose, your first ranked " + Ranked.LadderName(ladder) + " game places you in Bronze Tier 4.";
            int step = Ranked.Step(ladder);
            string where = step >= Ranked.Steps ? Ranked.MythicLine(ladder) + " past the Mythic line"
                : Ranked.BpIntoTier(ladder) + " / " + Ranked.BpPerTier + " BP toward " + Ranked.StepTitle(step + 1);
            string placing = RankedBots.YourPlacing(ladder);
            return Ranked.Title(ladder) + "  ·  " + where + "\nThis season: " + RecordLine(s) + (placing.Length > 0 ? "\n" + placing : "");
        }

        /// <summary>"5 wins, 3 losses"; Four-Player adds its places.</summary>
        static string RecordLine(RankState s)
        {
            string line = s.Wins + (s.Wins == 1 ? " win, " : " wins, ") + s.Losses + (s.Losses == 1 ? " loss" : " losses");
            return s.Places != null ? line + " (" + Ranked.PlacesLine(s.Places) + ")" : line;
        }

        // ------------------------------------------------------------------ the Season Rank window

        void OpenRankDetails(string ladder)
        {
            if (tip != null) tip.Hide();
            rankLadder = ladder ?? Ranked.Constructed;
            rankView = 0;
            BuildRankWindow(layers.Push("Ranked"));
        }

        void RefreshRankWindow() { BuildRankWindow(layers.Replace("Ranked")); }

        void BuildRankWindow(RectTransform l)
        {
            string ladder = rankLadder;
            var win = LayerWindow(l, "RankWindow", RankWinW, RankWinH, "Season Rank");
            var season = UIKit.Label("SeasonLine", win, Ranked.SeasonName + " Season  ·  ends in " + Ranked.DaysLeft + (Ranked.DaysLeft == 1 ? " day" : " days"),
                21, RankArt.UnrankedOrange, TextAnchor.MiddleRight);
            season.rectTransform.Place(RankWinW / 2 - 400, RankWinH / 2 - 46, 700, 32);

            // Constructed / Commander
            for (int i = 0; i < Ranked.Ladders.Length; i++)
            {
                string id = Ranked.Ladders[i];
                var t = MetaUI.TextTab("Ladder" + id, win, Ranked.LadderName(id), () =>
                {
                    if (rankLadder != id) LadderSwitchSound(id);
                    rankLadder = id;
                    RefreshRankWindow();
                }, id == ladder, 24);
                LadderTabSound(t, id);
                t.GetComponent<RectTransform>().Place(-620 + i * 220, 340, 210, 52);
            }
            BuildRankSummary(win, ladder);

            // Season Rewards / All Ranks
            string[] views = { "Season Rewards", "All Ranks" };
            for (int i = 0; i < views.Length; i++)
            {
                int k = i;
                var t = MetaUI.TextTab("RankView" + views[i].Replace(" ", ""), win, views[i], () => { rankView = k; RefreshRankWindow(); }, i == rankView, 24);
                t.GetComponent<RectTransform>().Place(160 + i * 260, 340, 250, 52);
            }
            if (rankView == 1) BuildRankTable(win, ladder);
            else BuildRewardList(win, ladder);
        }

        void BuildRankSummary(RectTransform win, string ladder)
        {
            var s = Ranked.State(ladder);
            int step = Ranked.Step(ladder);
            var panel = MenuKit.RoundPanel("RankSummary", win, new Color32(10, 11, 24, 220));
            panel.raycastTarget = false;
            panel.rectTransform.Place(-500, -46, 560, 740);
            var p = panel.transform;

            var emblem = RankArt.Emblem("BigEmblem", p, ladder, 270);
            emblem.anchoredPosition = new Vector2(0, 196);
            if (step >= Ranked.Steps)
            {
                var m = UIKit.Label("MythicLine", p, Ranked.MythicLine(ladder), 26, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                m.rectTransform.Place(0, 66, 400, 34);
            }
            var title = UIKit.Title("RankTitle", p, Ranked.Title(ladder), 40, RankTitleColor(step));
            title.rectTransform.Place(0, 20, 520, 54);
            MenuKit.Shadowed(title, 0.9f);
            var lad = UIKit.Label("RankLadder", p, Ranked.LadderLabel(ladder), 23, Theme.Text);
            lad.rectTransform.Place(0, -22, 520, 32);

            string barLine;
            if (!s.Placed)
            {
                var bar = MetaUI.Progress(p, "BpBar", 0, Ranked.BpPerTier, RankArt.UnrankedOrange, false, 22);
                bar.Place(0, -78, 420, 22);
                barLine = "Play a ranked game to be placed in Bronze Tier 4";
            }
            else if (step >= Ranked.Steps)
            {
                barLine = "The top rank. Every win still adds " + Ranked.BpFor(step, 1, Ranked.SeatsOf(ladder)) + " BP.";
            }
            else
            {
                var bar = MetaUI.Progress(p, "BpBar", Ranked.BpIntoTier(ladder), Ranked.BpPerTier, Ranked.RankColor(Ranked.RankOf(step)), true, 22);
                bar.Place(0, -78, 420, 22);
                barLine = "BP toward " + Ranked.StepTitle(step + 1) + "  ·  " + s.Bp.ToString("N0") + " BP this season";
            }
            var next = UIKit.Label("BpLine", p, barLine, 18, Theme.TextDim);
            next.rectTransform.Place(0, -110, 520, 28);

            var rec = UIKit.Label("SeasonRecord", p, "This season:  " + s.Wins + (s.Wins == 1 ? " win" : " wins") + "  ·  " + s.Losses + (s.Losses == 1 ? " loss" : " losses") +
                (s.Places != null ? "\n<size=16>" + Ranked.PlacesLine(s.Places) + "</size>" : ""),
                22, Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            rec.supportRichText = true;
            if (s.Places != null) rec.rectTransform.Place(0, -152, 520, 50);
            else rec.rectTransform.Place(0, -160, 520, 32);

            string at = s.Placed ? "At " + Ranked.RankName(Ranked.RankOf(step)) : "At Bronze";
            var rules = UIKit.Label("RankRules", p,
                at + ":  " + Ranked.RulesLine(ladder) + "\n" +
                Ranked.BpPerTier + " BP climbs a tier: Tier 4 up to Tier 1, then the next rank.\n" +
                "Once you reach a rank, a loss can't drop you out of it this season.\n" +
                (ladder == Ranked.FourPlayer ? "Commander free-for-alls against three players near your rank."
                    : ladder == Ranked.Commander ? "Commander decks, one on one, against players near your rank."
                    : "60-card decks, against players near your rank."),
                17, Theme.TextDim, TextAnchor.UpperCenter);
            rules.rectTransform.Place(0, -246, 520, 110);

            var play = MenuKit.Btn("PlayRanked", p, "Play " + Ranked.LadderName(ladder) + " Ranked", () => PlayRankedFrom(ladder), 24, null, true);
            play.GetComponent<RectTransform>().Place(0, -332, 360, 62);
        }

        /// <summary>The window's Play button: the Play menu, on this ladder's ranked queue.</summary>
        void PlayRankedFrom(string ladder)
        {
            while (layers.Count > 0) layers.Pop();
            var q = PlayQueues.First(x => x.Ladder == ladder);
            bladeQueue = q.Id;
            PlayerPrefs.SetString(PrefQueue, q.Id);
            PlayerPrefs.Save();
            OpenPlayBlade();
        }

        /// <summary>The six season rewards, Bronze to Mythic, as Arena's chevron rows.</summary>
        void BuildRewardList(RectTransform win, string ladder)
        {
            int mine = Ranked.Rank(ladder);
            var list = UIKit.Rect("RewardList", win);
            list.Place(300, -50, 900, 700);
            for (int r = 0; r <= Ranked.MythicRank; r++)
            {
                float y = 296 - r * 118;
                var row = UIKit.Rect("Reward" + Ranked.RankId(r), list);
                row.Place(20, y, 860, 104);
                var banner = new ArtSlot("Banner", row, "rank/reward_banner", new Color32(34, 28, 46, 240), "", false);
                banner.Root.Place(-10, 0, 800, 96);
                if (!ArtSlots.Has("rank/reward_banner"))
                {
                    // the chevron's point on the right
                    var tipShape = UIKit.Panel("Point", banner.ArtLayer, new Color32(34, 28, 46, 240));
                    tipShape.raycastTarget = false;
                    tipShape.rectTransform.Place(400, 0, 68, 68);
                    tipShape.rectTransform.localEulerAngles = new Vector3(0, 0, 45);
                    var edge = UIKit.Panel("Edge", banner.ArtLayer, new Color(1, 1, 1, 0.12f));
                    edge.raycastTarget = false;
                    edge.rectTransform.Place(0, 47, 800, 2);
                }
                bool here = r == mine;
                if (here)
                {
                    var glow = UIKit.Panel("YourRank", banner.Fx, new Color(Ranked.RankColor(r).r, Ranked.RankColor(r).g, Ranked.RankColor(r).b, 0.22f));
                    glow.raycastTarget = false;
                    glow.rectTransform.Fill();
                    var f = MenuKit.Frame(banner.Fx, 1f);
                    f.color = Ranked.RankColor(r);
                }
                var emblem = RankArt.EmblemFor("Emblem", row, Ranked.StepFor(r, 1), 112);   // each rank at its finest, Tier 1
                emblem.anchoredPosition = new Vector2(-396, 0);

                var rewards = Ranked.Rewards(r).OfType<JObject>().ToList();
                var name = UIKit.Label("Title", row, Ranked.RankName(r) + " Reward", 22, here ? Ranked.RankColor(r) : Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
                name.rectTransform.Place(-200, 28, 240, 30);
                for (int i = 0; i < rewards.Count; i++)
                {
                    var line = UIKit.Label("Line" + i, row, RewardLine(rewards[i]), 16, Theme.TextDim, TextAnchor.MiddleLeft);
                    line.rectTransform.Place(-200, 4 - i * 19, 240, 20);
                }
                if (here) MenuKit.Badge(row, "YOUR RANK", Ranked.RankColor(r), new Color32(20, 14, 10, 255), -396, -52, 104);

                // the pictures: one per pack, a stack of coins, one per card style
                float x = -40;
                foreach (var rw in rewards)
                {
                    string kind = rw.Value<string>("kind");
                    int n = kind == "coins" ? 1 : Mathf.Clamp(rw.Value<int?>("n") ?? 1, 1, 6);
                    for (int k = 0; k < n; k++)
                    {
                        var pic = RankArt.RewardPicture("Pic" + kind + k, row, kind, 66);
                        pic.anchoredPosition = new Vector2(x + pic.sizeDelta.x / 2, 0);
                        x += pic.sizeDelta.x + 5;
                    }
                    x += 8;
                }
            }
            var note = UIKit.Label("RewardNote", list, "Rewards come to your inbox when the season ends, for the rank you finish on. Card styles are kept for you until they arrive in the game.",
                16, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Italic);
            note.rectTransform.Place(0, -378, 860, 40);
        }

        /// <summary>"1 Pack", "500 Coins", "2 Card Styles": the words under a season reward's title.</summary>
        static string RewardLine(JObject r)
        {
            int n = r.Value<int?>("n") ?? 1;
            switch (r.Value<string>("kind"))
            {
                case "pack": return n + (n == 1 ? " Pack" : " Packs");
                case "coins": return n.ToString("N0") + " Coins";
                case "style": return n + (n == 1 ? " Card Style" : " Card Styles");
                default: return Catalog.Describe(r);
            }
        }

        /// <summary>Every rank and tier: Bronze to Diamond with Tier 4 to Tier 1, then Mythic.</summary>
        void BuildRankTable(RectTransform win, string ladder)
        {
            int mine = Ranked.Step(ladder);
            var table = UIKit.Rect("RankTable", win);
            table.Place(300, -50, 900, 700);
            float[] cols = { -300, -90, 90, 270, 450 };
            string[] heads = { "Rank", "Tier 4", "Tier 3", "Tier 2", "Tier 1" };
            for (int c = 0; c < heads.Length; c++)
            {
                var h = UIKit.Label("Head" + c, table, heads[c], 22, Theme.Text, c == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, FontStyle.Bold);
                h.rectTransform.Place(c == 0 ? cols[0] + 40 : cols[c], 318, c == 0 ? 200 : 170, 32);
            }
            var rule = UIKit.Panel("HeadRule", table, new Color(1, 1, 1, 0.3f));
            rule.raycastTarget = false;
            rule.rectTransform.Place(40, 296, 860, 2);
            for (int r = 0; r <= Ranked.MythicRank; r++)
            {
                float y = 236 - r * 104;
                var stripe = UIKit.Panel("Row" + Ranked.RankId(r), table, r % 2 == 0 ? new Color(1, 1, 1, 0.06f) : new Color(1, 1, 1, 0.02f));
                stripe.raycastTarget = false;
                stripe.rectTransform.Place(40, y, 860, 100);
                var n = UIKit.Label("RankName", stripe.transform, Ranked.RankName(r), 22, Ranked.RankColor(r), TextAnchor.MiddleLeft);
                n.rectTransform.Place(-300, 0, 200, 32);
                int tiers = r >= Ranked.MythicRank ? 1 : 4;
                for (int t = 0; t < tiers; t++)
                {
                    int step = r >= Ranked.MythicRank ? Ranked.Steps : Ranked.StepFor(r, 4 - t);
                    float x = cols[t + 1] - 40;
                    if (step == mine)
                    {
                        var you = MenuKit.RoundPanel("You", stripe.transform, new Color(Ranked.RankColor(r).r, Ranked.RankColor(r).g, Ranked.RankColor(r).b, 0.28f));
                        you.raycastTarget = false;
                        you.rectTransform.Place(x, 0, 150, 96);
                        MenuKit.Badge(stripe.transform, "YOU", Ranked.RankColor(r), new Color32(20, 14, 10, 255), x + 52, 34, 46);
                    }
                    var e = RankArt.EmblemFor("Tier" + (4 - t), stripe.transform, step, 88);
                    e.anchoredPosition = new Vector2(x, 0);
                }
            }
            string where = mine < 0 ? "You're Unranked this season: your first ranked game places you in Bronze Tier 4."
                : "You're " + Ranked.StepTitle(mine) + " in " + Ranked.LadderName(ladder) + ".";
            var note = UIKit.Label("TableNote", table, where, 17, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Italic);
            note.rectTransform.Place(40, -378, 860, 30);
        }

        // ------------------------------------------------------------------ the Play menu's rank strip

        /// <summary>Under the Ranked queues: your rank on the chosen queue's ladder, opening the Season Rank window.</summary>
        void BladeRankStrip(Transform side, string ladder, float y)
        {
            int step = Ranked.Step(ladder);
            var strip = MenuKit.Btn("RankStrip", side, "", () => OpenRankDetails(ladder), 16, new Color32(18, 20, 42, 255));
            MenuKit.Flat(strip);
            strip.GetComponent<RectTransform>().Place(0, y, 368, 170);
            var cap = UIKit.Label("Caption", strip.transform, Ranked.SeasonName.ToUpperInvariant() + "  ·  " + Ranked.DaysLeft + (Ranked.DaysLeft == 1 ? " DAY LEFT" : " DAYS LEFT"),
                14, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
            cap.rectTransform.Place(0, 66, 380, 22);
            var e = RankArt.Emblem("Emblem", strip.transform, ladder, 116);
            e.anchoredPosition = new Vector2(-118, -12);
            var t = UIKit.Label("RankName", strip.transform, Ranked.Title(ladder), 23, RankTitleColor(step), TextAnchor.MiddleLeft, FontStyle.Bold);
            t.rectTransform.Place(70, 30, 236, 30);
            var l = UIKit.Label("RankLadder", strip.transform, Ranked.LadderLabel(ladder), 17, Theme.Text, TextAnchor.MiddleLeft);
            l.rectTransform.Place(70, 4, 236, 24);
            if (step >= 0 && step < Ranked.Steps)
            {
                var bar = MetaUI.Progress(strip.transform, "BpBar", Ranked.BpIntoTier(ladder), Ranked.BpPerTier, Ranked.RankColor(Ranked.RankOf(step)), true, 16);
                bar.Place(70, -24, 236, 16);
            }
            string hint = step < 0 ? "Your first game places you" : step >= Ranked.Steps ? Ranked.MythicLine(ladder)
                : ladder == Ranked.FourPlayer ? "1st " + Ranked.Signed(Ranked.BpFor(step, 1, 4)) + " BP  ·  4th " + Ranked.Signed(Ranked.BpFor(step, 4, 4)) + " BP"
                : "Win +" + Ranked.BpFor(step, 1, 2) + " BP  ·  Loss −" + (-Ranked.BpFor(step, 2, 2)) + " BP";
            var h = UIKit.Label("RankHint", strip.transform, hint, 15, Theme.TextDim, TextAnchor.MiddleLeft);
            h.rectTransform.Place(70, -52, 236, 22);
        }
    }
}

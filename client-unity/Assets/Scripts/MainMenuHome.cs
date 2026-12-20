// Battle for the Planes - the Home page: a large feature that changes by itself (Mastery, packs, decks...),
// three event tiles that start a kind of game, and a row of progress tokens: today's quests, daily wins,
// weekly wins and Mastery. Hovering a token shows its details; clicking a quest offers to swap it.
// Features and events come from Catalog (home.features, home.events); their pictures are art slots
// "home/feature/<id>" and "home/event/<id>".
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
        const float FeatureSeconds = 8f;
        int featureIndex;
        float featureTimer;

        void BuildHome()
        {
            if (decks == null)
            {
                var wait = UIKit.Label("Loading", content, "Loading decks...", 28, Theme.Text);
                wait.rectTransform.Place(0, 0, 800, 60);
                return;
            }
            // Steps 1.4 and 1.5 (the framed feature, three landscape duel rows and the reward discs) when their art
            // is installed; the earlier portrait tiles and round tokens otherwise
            if (ArtSlots.Has("home/panels/feature_rim") && ArtSlots.Has("home/panels/row_rim"))
            {
                BuildFeaturePanel();
                BuildDuelRows();
            }
            else
            {
                BuildFeature();
                BuildEvents();
            }
            if (ArtSlots.Has("home/rewards/quest_face")) BuildRewards();
            else BuildTokens();
        }

        // ------------------------------------------------------------------ the feature carousel

        List<JObject> Features { get { return Catalog.List("home.features").ToList(); } }

        void BuildFeature()
        {
            var holder = UIKit.Rect("Feature", content);
            holder.Place(-249, 128, 1076, 616);
            FeatureSound(holder);
            var shadow = UIKit.Sliced("Shadow", holder, "shadow", new Color(0, 0, 0, 0.8f));
            shadow.raycastTarget = false;
            shadow.rectTransform.Fill(-30);
            var slide = UIKit.Rect("Slide", holder).Fill();
            var nav = UIKit.Rect("Nav", holder).Fill();       // chevrons and dots: their own clicks, over the slide
            var list = Features;
            if (list.Count == 0) return;
            featureIndex = Mathf.Clamp(featureIndex, 0, list.Count - 1);
            Action<int> show = null;
            var dots = new List<Image>();
            show = i =>
            {
                featureIndex = (i % list.Count + list.Count) % list.Count;
                featureTimer = 0;
                UIKit.Clear(slide);
                var f = list[featureIndex];
                string id = f.Value<string>("id");
                var art = new ArtSlot("FeatureArt" + id, slide, "home/feature/" + id, ArtSlots.TintFor(id, 0.35f, 0.42f), "home/feature/" + id + "  (1076 x 616)");
                art.Root.Fill();
                var hit = art.Clickable(() => RunAction(f.Value<string>("action")));
                var scrim = UIKit.Panel("Caption", art.Fx, new Color(0.02f, 0.02f, 0.07f, 0.92f), MenuKit.FadeUp);
                scrim.raycastTarget = false;
                scrim.rectTransform.anchorMin = Vector2.zero;
                scrim.rectTransform.anchorMax = new Vector2(1, 0);
                scrim.rectTransform.pivot = new Vector2(0.5f, 0);
                scrim.rectTransform.anchoredPosition = Vector2.zero;
                scrim.rectTransform.sizeDelta = new Vector2(0, 270);
                var title = UIKit.Title("Title", art.TextLayer, f.Value<string>("title"), 50, MenuKit.PlateText, TextAnchor.MiddleLeft);
                title.rectTransform.Place(-40, -184, 900, 70);
                MenuKit.Shadowed(title, 0.95f);
                var text = UIKit.Label("Text", art.TextLayer, f.Value<string>("text"), 22, Theme.Aether, TextAnchor.MiddleLeft);
                text.rectTransform.Place(-40, -234, 900, 34);
                MenuKit.Shadowed(text);
                HomeRim(art.Fx, "home/feature_rim");
                MenuKit.FadeIn(art.Root, 0.35f, 0f);
                for (int d = 0; d < dots.Count; d++) dots[d].color = d == featureIndex ? Theme.Brass : new Color(1, 1, 1, 0.35f);
            };
            var prev = MenuKit.IconBtn("FeaturePrev", nav, "back", () => show(featureIndex - 1), 48, new Color(0, 0, 0, 0.45f));
            prev.GetComponent<RectTransform>().Place(-500, 30, 48, 48);
            var next = MenuKit.IconBtn("FeatureNext", nav, "next", () => show(featureIndex + 1), 48, new Color(0, 0, 0, 0.45f));
            next.GetComponent<RectTransform>().Place(500, 30, 48, 48);
            for (int i = 0; i < list.Count; i++)
            {
                int k = i;
                var dot = UIKit.Panel("Dot" + i, nav, Color.white, Theme.Round);
                dot.rectTransform.Place(380 + i * 26 - (list.Count - 1) * 13, -276, 14, 14);
                var b = dot.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() => show(k));
                dots.Add(dot);
            }
            show(featureIndex);
            // the carousel moves on by itself; hovering the tokens or the top bar doesn't stop it
            pageTick = () =>
            {
                featureTimer += Time.unscaledDeltaTime;
                if (featureTimer >= FeatureSeconds) show(featureIndex + 1);
            };
        }

        static void HomeRim(Transform parent, string key)
        {
            var sprite = ArtSlots.Sprite(key);
            if (sprite == null) { MenuKit.Frame(parent); return; }
            var rim = UIKit.Panel("Frame", parent, Color.white, sprite);
            rim.raycastTarget = false;
            rim.rectTransform.Fill(-6);
        }

        // ------------------------------------------------------------------ event tiles

        void BuildEvents()
        {
            var list = Catalog.List("home.events").ToList();
            for (int i = 0; i < list.Count && i < 3; i++)
            {
                var e = list[i];
                string id = e.Value<string>("id");
                var tile = new ArtSlot("Event" + id, content, "home/event/" + id, ArtSlots.TintFor(id, 0.4f, 0.36f), "home/event/" + id);
                tile.Root.Place(380 + i * 176, 128, 164, 616);
                tile.Clickable(() => RunAction(e.Value<string>("action")));
                var scrim = UIKit.Panel("Caption", tile.Fx, new Color(0.02f, 0.02f, 0.07f, 0.9f), MenuKit.FadeUp);
                scrim.raycastTarget = false;
                scrim.rectTransform.anchorMin = Vector2.zero;
                scrim.rectTransform.anchorMax = new Vector2(1, 0);
                scrim.rectTransform.pivot = new Vector2(0.5f, 0);
                scrim.rectTransform.anchoredPosition = Vector2.zero;
                scrim.rectTransform.sizeDelta = new Vector2(0, 260);
                HomeRim(tile.Fx, "home/event_rim");
                var title = UIKit.Title("Title", tile.TextLayer, e.Value<string>("title"), 22, Theme.Brass);
                title.resizeTextForBestFit = true;
                title.resizeTextMinSize = 16;
                title.resizeTextMaxSize = 22;
                title.rectTransform.Place(0, -170, 150, 64);
                MenuKit.Shadowed(title, 1f);
                var text = UIKit.Label("Text", tile.TextLayer, e.Value<string>("text"), 17, Theme.Text);
                text.rectTransform.Place(0, -236, 150, 48);
                MenuKit.Shadowed(text);
                var open = UIKit.Label("Open", tile.TextLayer, "ALWAYS OPEN", 13, Theme.Aether, TextAnchor.MiddleCenter, FontStyle.Bold);
                open.rectTransform.Place(0, -282, 150, 20);
                var pop = tile.Root.gameObject.AddComponent<HoverPop>();
                pop.Scale = 1.02f;
                EventTileSound(tile.Root);
            }
        }

        // ------------------------------------------------------------------ progress tokens

        void BuildTokens()
        {
            var row = UIKit.Rect("Tokens", content);
            row.Place(-360, -306, 900, 150);
            var quests = Profile.Data.Quests;
            int slots = Catalog.Eco("questSlots", 3);
            for (int i = 0; i < slots; i++)
            {
                int k = i;
                var q = i < quests.Count ? quests[i] : null;
                var def = q != null ? Profile.QuestDef(q) : null;
                var tok = Token(row, "Quest" + i, "home/token/quest", -360 + i * 130, def != null ? q.Progress + "/" + def.Value<int>("goal") : "-", "quest", Theme.Aether);
                QuestSound(tok, i);
                if (def == null)
                {
                    tip.Attach(tok, () => "Quests", () => "A new quest arrives each day, up to " + slots + " at a time.");
                    continue;
                }
                tip.Attach(tok, () => def.Value<string>("text"), () => "Progress: " + q.Progress + " / " + def.Value<int>("goal"),
                    () => Catalog.EcoRewards("questRewards"),
                    () => Profile.RerollsLeft > 0 ? "Click to swap it for a different quest (" + Profile.RerollsLeft + " swap left today)." : "No more swaps today.",
                    Tooltip.Side.Above);
                tok.onClick.AddListener(() =>
                {
                    if (Profile.RerollsLeft <= 0) { toast("You've swapped a quest today already. Swaps come back tomorrow.", Theme.TextDim); return; }
                    Dialog("Swap \"" + def.Value<string>("text") + "\" for a different quest?", "Swap", () =>
                    {
                        if (Profile.Reroll(k)) toast("New quest: " + Profile.QuestDef(Profile.Data.Quests[k]).Value<string>("text"), Theme.Aether);
                        ShowPage(Page.Home);
                    }, false);
                });
            }

            var d = Profile.Data;
            int dailyMax = Catalog.Eco("dailyWinCount", 15), weeklyMax = Catalog.Eco("weeklyWinCount", 15);
            var daily = Token(row, "DailyWins", "home/token/daily", 40, d.DailyWins + "/" + dailyMax, "coin", MetaUI.Gold);
            RewardSound(daily, Sfx.DailyTick, Sfx.DailyShimmer, 0.29f);
            tip.Attach(daily, () => "Daily wins  " + d.DailyWins + " / " + dailyMax,
                () => d.DailyWins >= dailyMax ? "All of today's win rewards are earned. They come back tomorrow." : "Your next win today gives:",
                () => d.DailyWins >= dailyMax ? null : Catalog.EcoRewards(d.DailyWins == 0 ? "dailyWinFirst" : "dailyWinRest"), null, Tooltip.Side.Above);
            var weekly = Token(row, "WeeklyWins", "home/token/weekly", 170, d.WeeklyWins + "/" + weeklyMax, "xp", Theme.Aether);
            RewardSound(weekly, Sfx.WeeklyTick, Sfx.WeeklySwell, 0.233f);
            tip.Attach(weekly, () => "Weekly wins  " + d.WeeklyWins + " / " + weeklyMax,
                () => d.WeeklyWins >= weeklyMax ? "All of this week's win rewards are earned." : "Each win this week gives:",
                () => d.WeeklyWins >= weeklyMax ? null : Catalog.EcoRewards("weeklyWin"), null, Tooltip.Side.Above);

            var mastery = Token(row, "MasteryToken", "home/token/mastery", 330, "Lv " + Profile.Level, "pack", new Color32(255, 150, 90, 255));
            RewardSound(mastery, null, Sfx.Mastery, 0f);
            var bar = MetaUI.Progress(mastery.transform, "Xp", Profile.XpIntoLevel, Profile.XpForLevel, Theme.Aether, false, 8);
            bar.Place(0, -84, 110, 8);
            tip.Attach(mastery, () => Catalog.MasteryName + "  ·  level " + Profile.Level,
                () => Profile.XpIntoLevel.ToString("N0") + " / " + Profile.XpForLevel.ToString("N0") + " XP. Next level gives:",
                () => Profile.Level < Catalog.MaxLevel ? Catalog.MasteryRewards(Profile.Level + 1) : Catalog.EcoRewards("infinityReward"),
                () => "Click to see the reward track.", Tooltip.Side.Above);
            mastery.onClick.AddListener(() => ShowPage(Page.Mastery));
        }

        /// <summary>A round progress token: art slot, icon, and the count under it.</summary>
        Button Token(Transform row, string name, string key, float x, string value, string icon, Color color)
        {
            var slot = new ArtSlot(name, row, key, new Color32(20, 24, 52, 235), "");
            slot.Root.Place(x, 16, 100, 100);
            var ring = UIKit.Panel("Ring", slot.Fx, Color.white, Skin.Sprite("orb_ring"));
            ring.raycastTarget = false;
            ring.rectTransform.Fill(-4);
            var ic = ArtSlots.Icon("Icon", slot.TextLayer, icon, color, 46);
            ic.anchoredPosition = new Vector2(0, 4);
            var v = UIKit.Label("Value", slot.TextLayer, value, 19, Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            v.rectTransform.Place(0, -66, 120, 26);
            MenuKit.Shadowed(v, 1f);
            var b = slot.Clickable(() => { });
            var pop = slot.Root.gameObject.AddComponent<HoverPop>();
            pop.Scale = 1.06f;
            return b;
        }
    }
}

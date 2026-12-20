// Battle for the Planes - Home, Steps 1.4 and 1.5 (Step 1.8 integration): the framed feature with its carousel,
// the three landscape duel rows (Commander Duel, 60-card Duel, Random Duel) and the reward discs under them.
//
// Positions are the art pass's top-left 1920 x 1080 rectangles, turned into the page's centred space by
// HomeAt (the page sits under the 72-pixel tab bar, so its middle is 576 from the top).
//
// The feature keeps one click target. Its art crossfades over 350 ms, starting from whatever mixture is on
// screen; the title, text, destination and dot change together at the start. It moves on every 8 seconds of
// unscaled time, and a manual choice (a repeat tap on the current dot too) starts the 8 seconds again. A press
// that spans a change of slide does nothing. The rows' and feature's art lifts inside its frame under the
// pointer; text and click areas never move.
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
        const float FeatureFade = 0.35f;
        static readonly Color FocusAqua = new Color32(0x5C, 0xE6, 0xD6, 255);

        /// <summary>The centre of a top-left rectangle of the 1920 x 1080 art pass, in Home's own space.</summary>
        static Vector2 HomeAt(float x, float y, float w, float h) { return new Vector2(x + w / 2 - 960, 576 - y - h / 2); }

        static Text HomeText(string name, Transform parent, string text, Font font, int size, Color color, float x, float y, float w, float h,
                             TextAnchor align = TextAnchor.MiddleLeft)
        {
            var t = UIKit.Label(name, parent, text, size, color, align);
            t.font = font;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.rectTransform.Place(x, y, w, h);
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.8f);
            sh.effectDistance = new Vector2(0, -1.5f);
            return t;
        }

        /// <summary>A panel's art: a clipped frame and the layer that lifts inside it.</summary>
        static RectTransform PanelArt(RectTransform root, float w, float h)
        {
            var clip = UIKit.Rect("ArtClip", root);
            clip.Place(0, 0, w, h);
            clip.gameObject.AddComponent<RectMask2D>();
            var lift = UIKit.Rect("Lift", clip);
            lift.Place(0, 0, w, h);
            return lift;
        }

        static Image PressShade(RectTransform root, float w, float h)
        {
            var shade = UIKit.Panel("PressShade", root, new Color(0, 0, 0, 0));
            shade.raycastTarget = false;
            shade.rectTransform.Place(0, 0, w, h);
            shade.enabled = false;
            return shade;
        }

        static RawImage Painting(string name, Transform parent, string key, string tintKey, float w, float h)
        {
            var img = MenuKit.Art(name, parent);
            img.rectTransform.Place(0, 0, w, h);
            var tex = ArtSlots.Texture(key);
            if (tex != null)
            {
                img.texture = tex;
                img.color = Color.white;
                img.uvRect = new Rect(0, 0, 1, 1);
                // a picture of another shape is cropped to fit, never stretched
                float pic = (float)tex.width / tex.height, frame = w / h;
                if (Mathf.Abs(pic - frame) > 0.02f) MenuKit.Cover(img, tex);
            }
            else img.color = ArtSlots.TintFor(tintKey, 0.35f, 0.42f);      // placeholder: a flat tint
            return img;
        }

        // ------------------------------------------------------------------ the feature

        void BuildFeaturePanel()
        {
            const float W = 1076, H = 616;
            var holder = UIKit.Rect("Feature", content);
            holder.Place(-249, 128, W, H);
            var shadow = UIKit.Sliced("Shadow", holder, "shadow", new Color(0, 0, 0, 0.7f));
            shadow.raycastTarget = false;
            shadow.rectTransform.Fill(-30);
            var hit = holder.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0.001f);
            var button = holder.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            var fx = holder.gameObject.AddComponent<PanelFx>();
            fx.LightMax = 0.86f;
            fx.ShadeMax = 0.22f;
            FeatureSound(holder);

            var lift = PanelArt(holder, W, H);
            var slide = UIKit.Rect("Slide", lift);
            slide.Place(0, 0, W, H);
            fx.Lift = lift;
            MenuEase.Art("Fade", holder, "home/panels/feature_fade", Color.white, 0, 0, W, H);
            MenuEase.Art("Rim", holder, "home/panels/feature_rim", Color.white, 0, 0, W, H);
            fx.Light = MenuEase.Art("Light", holder, "home/panels/feature_light", new Color(1, 1, 1, 0), 0, 0, W, H);
            if (fx.Light != null) fx.Light.enabled = false;
            fx.Shade = PressShade(holder, W, H);
            var textLayer = UIKit.Rect("Text", holder);
            textLayer.Place(0, 0, W, H);
            // local safe boxes from the art pass, measured from the panel's top left
            var title = HomeText("Title", textLayer, "", Theme.FontTitle, 46, MenuEase.Hex("FFF4DF"), 43 + 480 - W / 2, H / 2 - 446 - 36, 960, 72);
            var body = HomeText("Text", textLayer, "", Theme.FontMedium, 23, MenuEase.Hex("EBEDEA"), 45 + 480 - W / 2, H / 2 - 522 - 19, 960, 38);
            var nav = UIKit.Rect("Nav", holder);       // arrows and dots: their own targets, over the slide
            nav.Place(0, 0, W, H);
            fx.Focus = MenuEase.FocusRing(holder, 4, 2, FocusAqua);

            var list = Features;
            if (list.Count == 0) return;
            featureIndex = Mathf.Clamp(featureIndex, 0, list.Count - 1);
            var layers = new List<RawImage>();
            var dots = new List<SwapFx>();
            float fadeT = FeatureFade;
            int pressedAt = -1;
            Action<int, bool> show = null;
            show = (i, fade) =>
            {
                featureIndex = (i % list.Count + list.Count) % list.Count;
                featureTimer = 0;
                var f = list[featureIndex];
                string id = f.Value<string>("id");
                // the new picture comes in over whatever is showing; at most three layers at a time
                var art = Painting("FeatureArt" + id, slide, "home/feature/" + id, id, W, H);
                layers.Add(art);
                while (layers.Count > 3) { UnityEngine.Object.Destroy(layers[0].gameObject); layers.RemoveAt(0); }
                fadeT = fade && !Settings.ReducedMotion ? 0f : FeatureFade;
                var c = art.color; c.a = fadeT >= FeatureFade ? c.a : 0f; art.color = c;
                title.text = f.Value<string>("title");
                body.text = f.Value<string>("text");
                for (int d = 0; d < dots.Count; d++) { dots[d].Selected = d == featureIndex; dots[d].Paint(); }
            };
            fx.OnPress = () => pressedAt = featureIndex;
            button.onClick.AddListener(() =>
            {
                bool same = pressedAt < 0 || pressedAt == featureIndex;     // a slide change during the press cancels it
                pressedAt = -1;
                if (!fx.Allow() || !same) return;
                RunAction(list[featureIndex].Value<string>("action"));
            });

            var prev = HomeControl("FeaturePrev", nav, HomeAt(173 + 14, 140 + 254, 48, 48) - new Vector2(-249, 128), 48, "home/panels/next_idle", "home/panels/next_hover", null, true);
            prev.GetComponent<Button>().onClick.AddListener(() => { if (prev.Allow()) show(featureIndex - 1, true); });
            var next = HomeControl("FeatureNext", nav, HomeAt(173 + 1014, 140 + 254, 48, 48) - new Vector2(-249, 128), 48, "home/panels/next_idle", "home/panels/next_hover", null, false);
            next.GetComponent<Button>().onClick.AddListener(() => { if (next.Allow()) show(featureIndex + 1, true); });
            for (int i = 0; i < list.Count; i++)
            {
                int k = i;
                // five 32 x 32 dots ending at x 984 of the panel, 33 apart, centred on y 577
                float x = 984 - 33 * (list.Count - 1 - i) - W / 2, y = H / 2 - 577;
                var dot = HomeControl("Dot" + i, nav, new Vector2(x, y), 32, "home/panels/dot_idle", "home/panels/dot_hover", "home/panels/dot_active", false);
                dot.GetComponent<Button>().onClick.AddListener(() => { if (dot.Allow()) show(k, k != featureIndex); });
                dots.Add(dot);
            }
            show(featureIndex, false);
            // the carousel moves on by itself; hovering the rewards or the top bar doesn't stop it
            pageTick = () =>
            {
                featureTimer += Time.unscaledDeltaTime;
                if (featureTimer >= FeatureSeconds) show(featureIndex + 1, true);
                if (fadeT >= FeatureFade || layers.Count == 0) return;
                fadeT = Mathf.Min(FeatureFade, fadeT + Time.unscaledDeltaTime);
                var top = layers[layers.Count - 1];
                var c = top.color; c.a = MenuEase.QuadOut(fadeT / FeatureFade); top.color = c;
                if (fadeT < FeatureFade) return;
                // the new picture covers the frame: the ones under it go
                while (layers.Count > 1) { UnityEngine.Object.Destroy(layers[0].gameObject); layers.RemoveAt(0); }
            };
        }

        /// <summary>A carousel arrow or dot: a clear target with its picture, which swaps on hover.</summary>
        static SwapFx HomeControl(string name, Transform parent, Vector2 at, float size, string idle, string hover, string selected, bool mirror)
        {
            var img = UIKit.Panel(name, parent, new Color(0, 0, 0, 0.001f));
            img.rectTransform.Place(at.x, at.y, size, size);
            var b = img.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            var fx = img.gameObject.AddComponent<SwapFx>();
            fx.Idle = ArtSlots.Sprite(idle);
            fx.Hover = ArtSlots.Sprite(hover);
            fx.SelectedSprite = selected != null ? ArtSlots.Sprite(selected) : null;
            var pic = UIKit.Panel("Picture", img.transform, Color.white, fx.Idle);
            pic.raycastTarget = false;
            pic.rectTransform.Fill();
            if (mirror) pic.rectTransform.localScale = new Vector3(-1, 1, 1);
            fx.Picture = pic;
            if (fx.Idle == null)
            {
                // no art: the earlier round chip with its arrow
                pic.color = new Color(0, 0, 0, 0.45f);
                pic.sprite = Theme.Round;
                if (selected == null) UIKit.Icon("Icon", pic.transform, mirror ? "back" : "next", Theme.Text, size * 0.56f).rectTransform.Place(0, 0, size * 0.56f, size * 0.56f);
            }
            return fx;
        }

        // ------------------------------------------------------------------ the duel rows

        void BuildDuelRows()
        {
            const float W = 516, H = 196;
            var list = Catalog.List("home.events").ToList();
            for (int i = 0; i < list.Count && i < 3; i++)
            {
                var e = list[i];
                string id = e.Value<string>("id");
                var root = UIKit.Rect("Event" + id, content);
                var at = HomeAt(1258, 140 + i * 210, W, H);
                root.Place(at.x, at.y, W, H);
                var shadow = UIKit.Sliced("Shadow", root, "shadow", new Color(0, 0, 0, 0.6f));
                shadow.raycastTarget = false;
                shadow.rectTransform.Fill(-22);
                var hit = root.gameObject.AddComponent<Image>();
                hit.color = new Color(0, 0, 0, 0.001f);
                var button = root.gameObject.AddComponent<Button>();
                button.transition = Selectable.Transition.None;
                var fx = root.gameObject.AddComponent<PanelFx>();
                fx.LightMax = 1f;
                fx.ShadeMax = 0.27f;

                var lift = PanelArt(root, W, H);
                fx.Lift = lift;
                string key = ArtSlots.Has("home/event/rows/" + id) ? "home/event/rows/" + id : "home/event/" + id;
                Painting("Art", lift, key, id, W, H);
                MenuEase.Art("Fade", root, id == "random" ? "home/panels/random_fade" : "home/panels/row_fade", Color.white, 0, 0, W, H);
                MenuEase.Art("Rim", root, "home/panels/row_rim", Color.white, 0, 0, W, H);
                fx.Light = MenuEase.Art("Light", root, "home/panels/row_light", new Color(1, 1, 1, 0), 0, 0, W, H);
                if (fx.Light != null) fx.Light.enabled = false;
                fx.Shade = PressShade(root, W, H);

                // the open mark, ALWAYS OPEN, the title and the rules (local boxes from the panel's top left)
                MenuEase.Art("OpenDiamond", root, "home/panels/open_diamond", Color.white, 32 - W / 2, H / 2 - 50, 12, 12);
                HomeText("Open", root, "ALWAYS OPEN", Theme.FontBold, 14, MenuEase.Hex("ACEDE6"), 45 + 89 - W / 2, H / 2 - 35 - 13, 178, 26);
                HomeText("Title", root, e.Value<string>("title"), Theme.FontTitle, 26, MenuEase.Hex("FFF4DF"), 25 + 150 - W / 2, H / 2 - 66 - 22, 300, 44);
                string rules = e.Value<string>("text") ?? "";
                bool random = id == "random";
                if (random) rules = rules.Replace(", ", ",\n");
                float rw = random ? 203 : 270;
                HomeText("Text", root, rules, Theme.FontMedium, 21, MenuEase.Hex("F5F2ED"), 27 + rw / 2 - W / 2, H / 2 - 111 - 27, rw, 54, TextAnchor.UpperLeft)
                    .lineSpacing = 0.95f;
                fx.Focus = MenuEase.FocusRing(root, 4, 2, FocusAqua);
                string action = e.Value<string>("action");
                button.onClick.AddListener(() => { if (fx.Allow()) RunAction(action); });
                EventTileSound(root);
            }
        }

        // ------------------------------------------------------------------ the reward discs

        sealed class DiscLook
        {
            public string Face, Spark, Amount, Xp, State, Count, Icon;
            public Color Ring, AmountColor, IconTint;
            public float Progress, IconY = 21, IconSize = 36;
            public bool Coin, Clock, Check, Dim;
        }

        static int RewardN(JArray rewards, string kind)
        {
            foreach (var r in rewards.OfType<JObject>())
                if (r.Value<string>("kind") == kind) return r.Value<int>("n");
            return 0;
        }

        void BuildRewards()
        {
            var row = UIKit.Rect("Tokens", content).Fill();
            var back = UIKit.Rect("Back", row).Fill();     // shades and labels under every disc
            float[] xs = { 240, 370, 500, 640, 770, 930 };
            foreach (float x in xs)
            {
                MenuEase.Art("Shade", back, "home/rewards/shade", Color.white, x - 960, 576 - 866, 352, 264);
                MenuEase.Art("CountShade", back, "home/rewards/count_shade", Color.white, x - 960, 576 - 932, 146, 44);
            }
            Action<string, float> label = (text, x) =>
            {
                MenuEase.Art("LabelShade", back, "home/rewards/label_shade", Color.white, x - 960, 576 - 793, 212, 52);
                HomeText("Label" + text, back, text, Theme.FontBold, 16, MenuEase.Hex("EFE3C6"), x - 960, 576 - 792, 110, 26, TextAnchor.MiddleCenter);
            };
            label("QUESTS", 370); label("DAILY", 640); label("WEEKLY", 770); label("MASTERY", 930);
            MenuEase.Art("Flourish", back, "home/rewards/flourish", Color.white, 255 - 960, 576 - 793, 126, 8);
            var right = MenuEase.Art("Flourish", back, "home/rewards/flourish", Color.white, 485 - 960, 576 - 793, 126, 8);
            if (right != null) right.rectTransform.localScale = new Vector3(-1, 1, 1);

            var d = Profile.Data;
            var quests = d.Quests;
            int slots = Catalog.Eco("questSlots", 3);
            var questRewards = Catalog.EcoRewards("questRewards");
            for (int i = 0; i < slots && i < 3; i++)
            {
                int k = i;
                var q = i < quests.Count ? quests[i] : null;
                var def = q != null ? Profile.QuestDef(q) : null;
                var look = new DiscLook { Face = "quest_face", Spark = "quest_spark", Ring = MenuEase.Hex("74EADE") };
                if (def == null) { look.Clock = true; look.State = "Open"; look.Count = "\u2014"; look.Dim = true; }
                else
                {
                    int goal = Mathf.Max(1, def.Value<int>("goal"));
                    look.Coin = true;
                    look.Amount = RewardN(questRewards, "coins").ToString("N0");
                    look.AmountColor = MenuEase.Hex("FFE1A0");
                    int xp = RewardN(questRewards, "xp");
                    look.Xp = xp > 0 ? "+" + xp.ToString("N0") + " XP" : null;
                    look.Count = q.Progress + " / " + goal;
                    look.Progress = Mathf.Clamp01((float)q.Progress / goal);
                }
                var disc = Disc(row, "Quest" + i, xs[i], look);
                QuestSound(disc, i);
                if (def == null)
                {
                    tip.Attach(disc, () => "Quests", () => "A new quest arrives each day, up to " + slots + " at a time.", null, null, Tooltip.Side.Above);
                    continue;
                }
                tip.Attach(disc, () => def.Value<string>("text"), () => "Progress: " + q.Progress + " / " + def.Value<int>("goal"),
                    () => Catalog.EcoRewards("questRewards"),
                    () => Profile.RerollsLeft > 0 ? "Click to swap it for a different quest (" + Profile.RerollsLeft + " swap left today)." : "No more swaps today.",
                    Tooltip.Side.Above);
                var fx = disc.GetComponent<DiscFx>();
                disc.onClick.AddListener(() =>
                {
                    if (!fx.Allow()) return;
                    if (Profile.RerollsLeft <= 0) { toast("You've swapped a quest today already. Swaps come back tomorrow.", Theme.TextDim); return; }
                    if (tip != null) tip.Hide();
                    Dialog("Swap \"" + def.Value<string>("text") + "\" for a different quest? Its progress is lost.", "Swap", () =>
                    {
                        // the slot must still hold this quest, and a swap must still be left
                        if (k >= Profile.Data.Quests.Count || Profile.Data.Quests[k] != q || Profile.RerollsLeft <= 0) { ShowPage(Page.Home); return; }
                        if (Profile.Reroll(k)) toast("New quest: " + Profile.QuestDef(Profile.Data.Quests[k]).Value<string>("text"), Theme.Aether);
                        ShowPage(Page.Home);
                    }, false);
                });
            }

            int dailyMax = Catalog.Eco("dailyWinCount", 15), weeklyMax = Catalog.Eco("weeklyWinCount", 15);
            var dl = new DiscLook { Face = "daily_face", Spark = "daily_spark", Ring = MenuEase.Hex("FFBF52"), Count = d.DailyWins + " / " + dailyMax,
                                    Progress = Mathf.Clamp01((float)d.DailyWins / Mathf.Max(1, dailyMax)) };
            if (d.DailyWins >= dailyMax) { dl.Check = true; dl.State = "Earned"; dl.Dim = true; }
            else
            {
                var next = Catalog.EcoRewards(d.DailyWins == 0 ? "dailyWinFirst" : "dailyWinRest");
                dl.Coin = true;
                dl.Amount = RewardN(next, "coins").ToString("N0");
                dl.AmountColor = MenuEase.Hex("FFE1A0");
                int xp = RewardN(next, "xp");
                dl.Xp = xp > 0 ? "+" + xp + " XP" : null;
            }
            var daily = Disc(row, "DailyWins", xs[3], dl);
            RewardSound(daily, Sfx.DailyTick, Sfx.DailyShimmer, 0.29f);
            tip.Attach(daily, () => "Daily wins  " + d.DailyWins + " / " + dailyMax,
                () => d.DailyWins >= dailyMax ? "All of today's win rewards are earned. They come back tomorrow." : "Your next win today gives:",
                () => d.DailyWins >= dailyMax ? null : Catalog.EcoRewards(d.DailyWins == 0 ? "dailyWinFirst" : "dailyWinRest"), null, Tooltip.Side.Above);

            var wl = new DiscLook { Face = "weekly_face", Spark = "weekly_spark", Ring = MenuEase.Hex("84BDFF"), Count = d.WeeklyWins + " / " + weeklyMax,
                                    Progress = Mathf.Clamp01((float)d.WeeklyWins / Mathf.Max(1, weeklyMax)) };
            if (d.WeeklyWins >= weeklyMax) { wl.Check = true; wl.State = "Earned"; wl.Dim = true; }
            else
            {
                wl.Icon = "xp"; wl.IconTint = MenuEase.Hex("B6E6FF"); wl.IconY = 18; wl.IconSize = 34;
                wl.Amount = RewardN(Catalog.EcoRewards("weeklyWin"), "xp").ToString("N0");
                wl.AmountColor = MenuEase.Hex("FFF4DF");
                wl.Xp = "XP";
            }
            var weekly = Disc(row, "WeeklyWins", xs[4], wl);
            RewardSound(weekly, Sfx.WeeklyTick, Sfx.WeeklySwell, 0.233f);
            tip.Attach(weekly, () => "Weekly wins  " + d.WeeklyWins + " / " + weeklyMax,
                () => d.WeeklyWins >= weeklyMax ? "All of this week's win rewards are earned." : "Each win this week gives:",
                () => d.WeeklyWins >= weeklyMax ? null : Catalog.EcoRewards("weeklyWin"), null, Tooltip.Side.Above);

            bool max = Profile.Level >= Catalog.MaxLevel;
            var ml = new DiscLook { Face = "mastery_face", Icon = "xp", IconTint = MenuEase.Hex("FFCF92"), IconY = 7, IconSize = 48,
                                    Count = "Lv " + Profile.Level };
            var mastery = Disc(row, "MasteryToken", xs[5], ml);
            HomeText("XpLabel", mastery.transform, max ? "MAX" : "XP", Theme.FontBold, 16, MenuEase.Hex("ACEDE6"), 0, -23, 74, 22, TextAnchor.MiddleCenter);
            MenuEase.Art("XpTrack", mastery.transform, "home/rewards/xp_track", Color.white, 0, -84, 110, 8);
            var fill = MenuEase.Art("XpFill", mastery.transform, "home/rewards/xp_fill", Color.white, 0, -84, 108, 6);
            if (fill != null)
            {
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Horizontal;
                fill.fillOrigin = 0;
                fill.fillAmount = Mathf.Clamp01((float)Profile.XpIntoLevel / Mathf.Max(1, Profile.XpForLevel));
            }
            RewardSound(mastery, null, Sfx.Mastery, 0f);
            tip.Attach(mastery, () => Catalog.MasteryName + "  ·  level " + Profile.Level,
                () => Profile.XpIntoLevel.ToString("N0") + " / " + Profile.XpForLevel.ToString("N0") + " XP. Next level gives:",
                () => Profile.Level < Catalog.MaxLevel ? Catalog.MasteryRewards(Profile.Level + 1) : Catalog.EcoRewards("infinityReward"),
                () => "Click to see the reward track.", Tooltip.Side.Above);
            var mfx = mastery.GetComponent<DiscFx>();
            mastery.onClick.AddListener(() => { if (mfx.Allow()) ShowPage(Page.Mastery); });
        }

        /// <summary>One reward disc at x (canvas, from the left; centre y 866): a 100 x 100 target with its face,
        /// progress arc, spark, icon, amounts and count. Art and text never take clicks.</summary>
        Button Disc(Transform row, string name, float x, DiscLook look)
        {
            var hit = UIKit.Panel(name, row, new Color(0, 0, 0, 0.001f));
            hit.rectTransform.Place(x - 960, 576 - 866, 100, 100);
            var b = hit.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            var fx = hit.gameObject.AddComponent<DiscFx>();
            var t = hit.transform;
            const string R = "home/rewards/";
            fx.Halo = MenuEase.Art("Halo", t, R + "halo", new Color(1, 1, 1, 0), 0, 0, 148, 148);
            if (fx.Halo != null) fx.Halo.enabled = false;
            MenuEase.Art("Face", t, R + look.Face, new Color(1, 1, 1, look.Dim ? 0.67f : 1f), 0, 0, 112, 112);
            if (look.Progress > 0f && look.Spark != null)
            {
                var ring = MenuEase.Art("Progress", t, R + "progress", look.Ring, 0, 0, 100, 100);
                if (ring != null)
                {
                    ring.type = Image.Type.Filled;
                    ring.fillMethod = Image.FillMethod.Radial360;
                    ring.fillOrigin = 2;           // the top
                    ring.fillClockwise = true;
                    ring.fillAmount = look.Progress;
                }
                float a = 2f * Mathf.PI * look.Progress;
                MenuEase.Art("Spark", t, R + look.Spark, Color.white, 45.7f * Mathf.Sin(a), 45.7f * Mathf.Cos(a), 20, 20);
            }
            if (look.Coin)
            {
                MenuEase.Art("Gold", t, R + "gold", Color.white, 0, 21, 56, 40);
                look.Icon = "coin";
                look.IconTint = MenuEase.Hex("FFCC66");
            }
            if (look.Icon != null)
            {
                var ic = ArtSlots.Icon("Icon", t, look.Icon, look.IconTint, look.IconSize);
                ic.anchoredPosition = new Vector2(0, look.IconY);
                var img = ic.GetComponent<Image>();
                if (img != null) img.color = look.IconTint;
            }
            if (look.Clock) MenuEase.Art("Clock", t, R + "clock", Color.white, 0, 6, 32, 32);
            if (look.Check) MenuEase.Art("Check", t, R + "check", Color.white, 0, 5, 40, 32);
            if (look.Amount != null)
                HomeText("Amount", t, look.Amount, Theme.FontTitle, 26, look.AmountColor, 0, -3, 80, 30, TextAnchor.MiddleCenter);
            if (look.Xp != null)
                HomeText("Xp", t, look.Xp, Theme.FontBold, 16, MenuEase.Hex("ACEDE6"), 0, -25.5f, 78, 19, TextAnchor.MiddleCenter);
            if (look.State != null)
                HomeText("State", t, look.State, Theme.FontBold, 17, MenuEase.Hex("F3F5FF"), 0, -19.5f, 76, 25, TextAnchor.MiddleCenter);
            HomeText("Value", t, look.Count, Theme.FontBold, 22, MenuEase.Hex("F3F5FF"), 0, -66, 120, 26, TextAnchor.MiddleCenter);
            fx.Press = MenuEase.Art("Press", t, R + "press", new Color(1, 1, 1, 0), 0, 0, 90, 90);
            if (fx.Press != null) fx.Press.enabled = false;
            var focus = MenuEase.Art("Focus", t, R + "focus", Color.white, 0, 0, 114, 114);
            if (focus != null) { focus.gameObject.SetActive(false); fx.Focus = focus.rectTransform; }
            return b;
        }
    }
}

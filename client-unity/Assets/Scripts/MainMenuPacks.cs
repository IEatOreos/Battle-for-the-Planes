// Battle for the Planes - the Packs page: your unopened packs as a strip with the chosen set's pack in the
// middle, and the opening.
//
// The packs float in the strip (PackIdle: a slow bob and tilt, a lean toward the cursor, a 4% grow on hover and
// a foil highlight passing every few seconds). Two Wildcard Track wheels sit at the top left.
//
// The opening (PackOpening) runs on its own clock, timed from the click, never from the animation: the chosen pack
// becomes a 3D foil pouch at once and lifts to the centre while the page dims and its shadow spreads (0.35 s);
// it squashes and swells, trembles, and its top seam lights up; at 0.75 s (or just after a slow engine answers) it
// tears down the middle, the halves peel back and the pouch recoils down as the cards rise out as a tight stack;
// they separate and fly on curved, staggered paths (each its own start, lean, speed and overshoot) to two rows of
// four, settle face down with a contact shadow and a card_land each, and the wrapper falls away (gone by 1.2 s).
// As in Arena, each card waits face down until you click it, and Reveal all turns the rest one after another from
// the left. A face-down rare or mythic already glows in its rarity's light as a hint. A turn is a real 3D turn
// with perspective, a visible edge and a travelling highlight, the back switching to the face exactly edge-on.
// Better cards make more of it: uncommons silver-blue with small motes, rares gold with golden dust, mythics
// orange-red with embers, rays and a deep sound; a clicked rare or mythic first rises and trembles for a beat. A
// wildcard's lotus lights up as it turns. The rarest card (top left) gets the grandest turn, last in Reveal all,
// and a mythic there dims the table. Continue appears once every card is face up. An orb flies to each Wildcard
// Track wheel, which fills smoothly to the saved progress and pops when it gives a wildcard. Hovering a card lifts
// it 12 px and grows it 6%; a turned one then shows large with its rules. Continue lifts, gathers and sweeps the
// cards toward Decks and the lights come back.
// Skip to end (a recorded opening: its seven automatic turns finish face up, the rarest card stays down), Reveal all
// and Continue can be pressed any number of times; Quick pack openings (Settings) run the
// same timeline at double speed; Reduced motion crossfades straight to the dealt cards, face down, turned the same way.
// Fog, dust, embers, rays, radial light and a vignette are separate layers (PackFx); sounds are cues on the clock
// (PackSounds), silent until their files exist.
//
// One opening uses up exactly one pack: it is taken when you press Open and given back only if the engine
// cannot make the pack. The cards join your collection as soon as they arrive, before the animation, so
// skipping or leaving early never loses them, and nothing the animation does touches the inventory.
// The strip, the counts and the opening go by pack product (PackProducts): usually a set's code, but a set can
// have more than one product (Aetherdrift: DFT, its Play Booster, and DFT_COLLECTOR). Each product has its own
// count, wrapper and full name; an opening asks the engine for a pack of the product's card set (a Collector
// Booster with kind "collector": special versions and two rares), and the answer (matched by its tag) uses up and
// adds to that product only.
// Art slots: "pack/<PRODUCT>" (falls back to the prepared local fronts, then "pack/wrapper"; see PackWrap.cs),
// "set/<SET>/logo", "pack/burst", "pack/foil_sheen", "pack/chamber", "card/flip_sheen", "card/edge", "card/shadow",
// "fx/*", "track/*", "wildcard/<rarity>_glow" (all listed in docs/art-slots.md; each has a stand-in).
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
        /// <summary>How many cards one pack gives (the engine's packs, not the number printed on a wrapper).</summary>
        public const int CardsPerPack = 8;

        string packSet;          // the pack product in the middle of the strip (PackProducts: usually a set code)
        PackOpening opening;
        int packTag;
        readonly Dictionary<int, string> pendingPacks = new Dictionary<int, string>(); // tag -> product asked for, not arrived yet

        /// <summary>The products you have packs of, newest set first, and a set's products in their own order.</summary>
        List<string> OwnedPackSets()
        {
            var order = Profile.Data.KnownSets;
            return Profile.Data.Packs.Where(kv => kv.Value > 0).Select(kv => kv.Key)
                .OrderBy(k => { int i = order.IndexOf(PackProducts.SetOf(k)); return i < 0 ? 9999 : i; })
                .ThenBy(k => PackProducts.Rank(k)).ToList();
        }

        /// <summary>A pack product's full name: "Aetherdrift Collector Booster", or the set's name.</summary>
        string PackName(string product)
        {
            return PackProducts.Label(product, SetName(PackProducts.SetOf(product)));
        }

        string SetName(string code)
        {
            if (string.IsNullOrEmpty(code)) return "Newest set";
            var s = packSets != null ? packSets.OfType<JObject>().FirstOrDefault(x => x.Value<string>("code") == code) : null;
            return s != null ? s.Value<string>("name") : code;
        }

        // the line under Open and the number under the middle pack
        Text packsLeft, middleCount;

        static string PacksLeftLine(string product)
        {
            return Profile.PackCount(product) + (PackProducts.HasSeveral(PackProducts.SetOf(product)) ? " of this booster  ·  " : " of this set  ·  ") + Profile.TotalPacks + " in all";
        }

        /// <summary>A pack was taken, or given back, with the strip still on screen: its counts change with the one in the
        /// top bar (Step 4.8), not only once the strip is laid out again.</summary>
        void RefreshPacksLeft()
        {
            if (packSet == null) return;
            if (packsLeft != null) packsLeft.text = PacksLeftLine(packSet);
            if (middleCount != null) middleCount.text = Profile.PackCount(packSet) > 0 ? "x" + Profile.PackCount(packSet) : "";
        }

        void BuildPacks()
        {
            RequestPackSets();
            // the two meters, upper right: collection and packs opened
            var meters = UIKit.Rect("Meters", content);
            meters.Place(760, 400, 300, 120);
            Meter(meters, "CardsMeter", -70, "Cards", Profile.UniqueCards.ToString("N0"), "Different cards in your collection. Every pack adds to it.");
            Meter(meters, "PacksMeter", 70, "Opened", Profile.Stat("packsOpened").ToString("N0"), "Packs you have opened.");
            // the two Wildcard Track wheels, upper left: every pack moves both on by one
            var track = UIKit.Rect("Track", content);
            track.Place(-760, 400, 300, 120);
            Wheel(track, "TrackU", -70, "U");
            Wheel(track, "TrackR", 70, "R");
            RefreshTrackWheels();

            var owned = OwnedPackSets();
            if (owned.Count == 0)
            {
                var none = UIKit.Title("NoPacks", content, "No packs to open", 40, Theme.Text);
                none.rectTransform.Place(0, 80, 1000, 60);
                MenuKit.Shadowed(none);
                var hint = UIKit.Label("NoPacksHint", content, "Packs come from Mastery levels, achievements, your inbox and the Store, all for coins you earn by playing.", 22, Theme.TextDim);
                hint.rectTransform.Place(0, 20, 1100, 34);
                var store = MenuKit.Btn("GoStore", content, "Visit the Store", () => { storeCategory = "packs"; ShowPage(Page.Store); }, 24, null, true);
                store.GetComponent<RectTransform>().Place(0, -70, 300, 66);
                return;
            }
            if (packSet == null || !owned.Contains(packSet)) packSet = owned[0];
            int at = owned.IndexOf(packSet);

            var strip = UIKit.Rect("Strip", content);
            strip.Place(0, 20, 1920, 640);
            for (int i = 0; i < owned.Count; i++)
            {
                int off = i - at;
                if (Mathf.Abs(off) > 3) continue;
                string set = owned[i];
                float scale = off == 0 ? 1f : Mathf.Abs(off) == 1 ? 0.66f : 0.5f;
                float x = off == 0 ? 0 : Mathf.Sign(off) * (260 + (Mathf.Abs(off) - 1) * 200);
                var pack = PackArt(strip, "Pack" + set, set, 300 * scale, 520 * scale);   // set: the product
                pack.Root.anchoredPosition = new Vector2(x, off == 0 ? 0 : -40);
                var idle = pack.Root.gameObject.AddComponent<PackIdle>();     // floating, swaying, catching the light
                idle.Hoverable = off == 0;
                idle.Silent = Settings.RecordedPackAudio;                    // the recorded centre hover replaces pack_hover
                idle.Phase = i * 1.37f;
                if (off == 0) idle.Sheen = PackSheen(pack, 300 * scale, 520 * scale);
                if (off != 0)
                {
                    if (PackFront.For(set).Shaped) pack.Picture.color = new Color(0.6f, 0.6f, 0.64f, 1f);   // darker, same outline
                    else
                    {
                        var dim = UIKit.Panel("Dim", pack.Fx, new Color(0, 0, 0, 0.35f));
                        dim.raycastTarget = false;
                        dim.rectTransform.Fill();
                    }
                    var side = pack.Clickable(() => { packSet = set; PackRowSound(); ShowPage(Page.Packs); });
                    PackHoverSound(side, false, set);
                }
                else
                {
                    var hit = pack.Clickable(() => OpenPack(set));
                    MenuKit.OnHover(hit, idle.Enter, idle.Exit);
                    PackHoverSound(hit, true, set);
                }
                var count = UIKit.Title("Count", pack.TextLayer, "x" + Profile.PackCount(set), off == 0 ? 30 : 22, Theme.Brass);
                count.rectTransform.anchorMin = count.rectTransform.anchorMax = new Vector2(0.5f, 0);
                count.rectTransform.anchoredPosition = new Vector2(0, -26);
                count.rectTransform.sizeDelta = new Vector2(200, 40);
                MenuKit.Shadowed(count, 1f);
                if (off == 0) middleCount = count;
            }
            if (at > 0)
            {
                var prev = MenuKit.IconBtn("PackPrev", content, "back", () => { packSet = owned[at - 1]; PackRowSound(); ShowPage(Page.Packs); }, 56);
                prev.GetComponent<RectTransform>().Place(-860, 20, 56, 56);
            }
            if (at < owned.Count - 1)
            {
                var next = MenuKit.IconBtn("PackNext", content, "next", () => { packSet = owned[at + 1]; PackRowSound(); ShowPage(Page.Packs); }, 56);
                next.GetComponent<RectTransform>().Place(860, 20, 56, 56);
            }

            BuildPackPlate(packSet);

            string chosen = packSet;
            var open = MenuKit.Btn("OpenPack", content, "Open", () => OpenPack(chosen), 30, null, true);
            open.GetComponent<RectTransform>().Place(0, -350, 300, 80);
            open.GetComponentInChildren<Text>().font = Theme.FontTitle;
            packsLeft = UIKit.Label("PacksLeft", content, PacksLeftLine(chosen), 19, Theme.TextDim);
            packsLeft.rectTransform.Place(0, -416, 600, 28);
            // what a pack really gives here, apart from the count printed on a wrapper
            var reward = UIKit.Label("PackReward", content, "Each pack adds up to " + CardsPerPack + " cards to your collection", 18, Theme.Brass,
                TextAnchor.MiddleCenter, FontStyle.Italic);
            reward.rectTransform.Place(0, -448, 600, 26);
        }

        /// <summary>The plate over the strip (Step 4.5): the selected product's set once, by the set's logo when there
        /// is one, else its name in Cinzel; below it, once, the product's own kind ("Play Booster") in gold. A set with
        /// one product shows its name alone, centred. A long name wraps and drops the ornaments before it shrinks, the
        /// plate growing down to hold it. Never an art key. Named "SetLogo", so the opening fades it with the controls.</summary>
        void BuildPackPlate(string product)
        {
            string set = PackProducts.SetOf(product);
            string variant = PackProducts.Variant(product);
            const float W = 640f, Inner = 600f, Top = 8f, SetLine = 46f, VariantLine = 34f;
            var plate = UIKit.Rect("SetLogo", content);
            var back = MenuKit.RoundPanel("Back", plate, new Color32(12, 13, 30, 238));
            back.raycastTarget = false;
            back.rectTransform.Fill();
            var edge = UIKit.Sliced("Edge", plate, "frame", new Color(Theme.Brass.r, Theme.Brass.g, Theme.Brass.b, 0.30f));
            edge.fillCenter = false;
            edge.raycastTarget = false;
            edge.rectTransform.Fill(-1);

            var logoTex = ArtSlots.Texture("set/" + set + "/logo");
            float H, setH;
            Text name = null;
            int lines = 1;
            if (logoTex != null)
            {
                setH = variant != null ? 58f : 86f;
                H = 110f;
            }
            else
            {
                name = UIKit.Title("SetName", plate, SetName(set), 38, new Color32(255, 249, 235, 255));
                name.horizontalOverflow = HorizontalWrapMode.Overflow;
                float wide = name.preferredWidth;
                int size = 38;
                if (wide > Inner)
                {
                    // wrap first (two lines at most), shrink only when two lines are not enough
                    name.horizontalOverflow = HorizontalWrapMode.Wrap;
                    lines = 2;
                    while (size > 22 && wide > Inner * 2f - 40f)
                    {
                        size -= 2;
                        name.fontSize = size;
                        name.horizontalOverflow = HorizontalWrapMode.Overflow;
                        wide = name.preferredWidth;
                        name.horizontalOverflow = HorizontalWrapMode.Wrap;
                    }
                }
                name.verticalOverflow = VerticalWrapMode.Overflow;
                setH = lines * SetLine * size / 38f;
                H = variant != null ? Mathf.Max(110f, Top + setH + VariantLine + 14f) : Mathf.Max(110f, setH + 24f);
            }
            plate.Place(0, 410 + 55f - H / 2f, W, H);
            float setY = variant != null ? H / 2f - Top - setH / 2f - 4f : 0f;
            if (logoTex != null)
            {
                var logo = MenuKit.Art("Logo", plate);
                logo.texture = logoTex;
                logo.color = Color.white;
                float k = Mathf.Min(Inner / logoTex.width, setH / logoTex.height);
                logo.rectTransform.Place(0, setY, logoTex.width * k, logoTex.height * k);
            }
            else
            {
                name.rectTransform.Place(0, setY, Inner, setH + 8f);
                MenuKit.Shadowed(name, 1f);
            }
            if (variant == null) return;
            float vy = -H / 2f + 14f + VariantLine / 2f;
            var v = UIKit.Label("Variant", plate, PackArtKit.Spaced(variant.ToUpperInvariant(), Theme.Font), 26, new Color32(244, 207, 138, 255));
            v.horizontalOverflow = HorizontalWrapMode.Overflow;
            v.rectTransform.Place(0, vy, Inner, VariantLine + 6f);
            MenuKit.Shadowed(v, 0.8f);
            // the fine gold rules either side, when the name has room for them
            float half = v.preferredWidth / 2f;
            if (lines == 1 && half + 16f + 90f <= Inner / 2f)
                for (int side = -1; side <= 1; side += 2)
                {
                    var rule = UIKit.Panel(side < 0 ? "RuleL" : "RuleR", plate, new Color32(189, 150, 91, 255), PackArtKit.FadeX);
                    rule.raycastTarget = false;
                    rule.rectTransform.Place(side * (half + 16f + 45f), vy, 90f, 1f);
                    rule.rectTransform.localScale = new Vector3(side < 0 ? 1f : -1f, 1f, 1f);
                }
        }

        void Meter(Transform parent, string name, float x, string label, string value, string help)
        {
            var slot = new ArtSlot(name, parent, "packs/meter", new Color32(20, 24, 52, 235), "");
            slot.Root.Place(x, 10, 96, 96);
            var ring = UIKit.Panel("Ring", slot.Fx, Color.white, Skin.Sprite("orb_ring"));
            ring.raycastTarget = false;
            ring.rectTransform.Fill(-4);
            var v = UIKit.Title("Value", slot.TextLayer, value, 22, Theme.Aether);
            v.rectTransform.Fill(8);
            var l = UIKit.Label("Label", parent, label, 15, Theme.TextDim);
            l.rectTransform.Place(x, -52, 120, 22);
            var hit = slot.Clickable(() => { });
            tip.Attach(hit, () => label, () => help, null, null, Tooltip.Side.Left, 300);
        }

        /// <summary>A Wildcard Track wheel: a ring that fills as packs are opened, the wildcard it gives in the
        /// middle, and how far along it is underneath.</summary>
        void Wheel(Transform parent, string name, float x, string r)
        {
            var root = UIKit.Rect(name, parent);
            root.Place(x, 10, 96, 96);
            var back = UIKit.Panel("Ring", root, new Color(1f, 1f, 1f, 0.16f), ArtSlots.Sprite("track/ring") ?? Skin.Sprite("orb_ring"));
            back.raycastTarget = false;
            back.rectTransform.Fill(-4);
            var fill = UIKit.Panel("Fill", root, Profile.RarityColor(r), ArtSlots.Sprite("track/ring_fill") ?? Skin.Sprite("orb_ring"));
            fill.raycastTarget = false;
            fill.rectTransform.Fill(-4);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Radial360;
            fill.fillOrigin = 2;           // from the top
            fill.fillClockwise = true;
            var icon = WildcardArt.Icon("Icon", root, r, 46);
            icon.raycastTarget = false;
            var l = UIKit.Label("Label", root, "", 15, Theme.TextDim);
            l.rectTransform.Place(0, -62, 160, 22);
            var hit = UIKit.Panel("Hit", root, new Color(0, 0, 0, 0.001f));
            hit.rectTransform.Fill();
            bool rare = r != "U";
            WheelSound(hit, r);
            tip.Attach(hit.gameObject.AddComponent<Button>(), () => "Wildcard Track",
                () => "Every pack you open moves this wheel on by one. A full wheel gives " + (rare ? "a rare wildcard (every fifth one a mythic)." : "an uncommon wildcard."),
                null, null, Tooltip.Side.Right, 300);
        }

        /// <summary>The wheels as the profile has them now (the opening animates them itself while it runs).</summary>
        void RefreshTrackWheels()
        {
            if (content == null || page != Page.Packs || (opening != null && opening.OwnsWheels)) return;
            var track = content.Find("Track");
            if (track == null) return;
            int every = Profile.TrackEvery;
            SetWheel(track.Find("TrackU"), Profile.Data.TrackUncommon, every, "U");
            SetWheel(track.Find("TrackR"), Profile.Data.TrackRare, every, Profile.NextTrackRare);
        }

        /// <summary>One wheel at so many packs of every (fractions while it fills), giving a wildcard of r.</summary>
        static void SetWheel(Transform wheel, float packs, int every, string r)
        {
            if (wheel == null) return;
            var fill = wheel.Find("Fill");
            if (fill != null)
            {
                var img = fill.GetComponent<Image>();
                img.fillAmount = Mathf.Clamp01(packs / Mathf.Max(1, every));
                img.color = Profile.RarityColor(r);
            }
            var label = wheel.Find("Label");
            if (label != null) label.GetComponent<Text>().text = Profile.RarityName(r) + "  " + Mathf.FloorToInt(packs + 0.001f) + "/" + every;
        }

        /// <summary>A highlight inside the pack's picture, which masks it to the pack's own outline.</summary>
        static RectTransform PackSheen(ArtSlot pack, float w, float h)
        {
            var pic = pack.Picture;
            if (pic == null || pic.texture == null || !pic.gameObject.activeSelf) return null;
            if (pic.gameObject.GetComponent<Mask>() == null) pic.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var sheen = UIKit.Rect("Sheen", pic.transform);
            var img = sheen.gameObject.AddComponent<RawImage>();
            img.texture = PackFx.Band("pack/foil_sheen");
            img.raycastTarget = false;
            img.color = new Color(1, 1, 1, 0);
            PackFx.Light(img);
            sheen.sizeDelta = new Vector2(w * 0.7f, h * 1.3f);
            return sheen;
        }

        /// <summary>Puts the collection and packs-opened numbers on the meters of the page underneath.</summary>
        void RefreshPackMeters()
        {
            if (content == null || page != Page.Packs) return;
            var meters = content.Find("Meters");
            if (meters == null) return;
            SetMeter(meters.Find("CardsMeter"), Profile.UniqueCards.ToString("N0"));
            SetMeter(meters.Find("PacksMeter"), Profile.Stat("packsOpened").ToString("N0"));
            RefreshTrackWheels();
        }

        static void SetMeter(Transform meter, string value)
        {
            var text = meter != null ? meter.Find("Text") : null;
            var v = text != null ? text.Find("Value") : null;
            var t = v != null ? v.GetComponent<Text>() : null;
            if (t != null) t.text = value;
        }

        /// <summary>A set's pack as the static thumbnail of the Store and the strip. The prepared and plain fronts are
        /// shown whole, with their own transparent outline: no frame, tint or mask. A set without art shows plain foil in
        /// its color, with its set code, so packs of different sets can be told apart before the art exists.</summary>
        ArtSlot PackArt(Transform parent, string name, string set, float w, float h)
        {
            var front = PackFront.For(set);
            if (front.Shaped && front.Menu != null)
            {
                var shaped = new ArtSlot(name, parent, "pack/" + set, Color.clear, "");
                shaped.Root.sizeDelta = new Vector2(w, h);
                shaped.ShowTexture(front.Menu);
                if (front.Plain)
                {
                    var code = UIKit.Title("Code", shaped.TextLayer, PackProducts.SetOf(set), Mathf.RoundToInt(w * 0.2f), new Color(1, 1, 1, 0.92f));
                    code.rectTransform.Fill(6);
                    MenuKit.Shadowed(code, 1f);
                }
                return shaped;
            }
            var slot = new ArtSlot(name, parent, ArtSlots.FirstWithArt("pack/" + set, "pack/wrapper"), ArtSlots.TintFor(set, 0.55f, 0.55f), "");
            slot.Root.sizeDelta = new Vector2(w, h);
            MenuKit.Frame(slot.Fx);
            return slot;
        }

        // ------------------------------------------------------------------ opening

        /// <summary>Opens one pack of a product (PackProducts; "" = the newest set).</summary>
        void OpenPack(string set)
        {
            if (opening != null) return;
            if (string.IsNullOrEmpty(set) && Profile.NewestSet == null)
            {
                // a pack for "the newest set" before the engine has said which set that is: ask, and wait for it
                packSetsAsked = false;
                RequestPackSets();
                toast("Finding the newest set. Try again in a moment.", Theme.TextDim);
                return;
            }
            if (string.IsNullOrEmpty(set)) set = Profile.NewestSet;
            // input is locked from the first press; a pack kept for "the newest set" counts as one of the newest
            if (!Profile.TakePack(set) && !(set == Profile.NewestSet && Profile.TakePack(""))) return;
            RefreshPacksLeft();
            if (tip != null) tip.Hide();
            packTag++;
            // the opening is accepted: its product and tag are fixed from here, and a summary still on screen goes
            InterruptPackNotice(true);
            Trace("open tag " + packTag + " " + set + ": one pack taken (" + Profile.PackCount(set) + " of it left, " + Profile.TotalPacks + " in all)");
            int tag = packTag;
            // no veil yet: the strip stays as it is while the engine answers; the opening dims it later
            var l = layers.Push("PackOpening", 0f, () =>
            {
                if (opening != null) opening.Close();
                opening = null;
                Trace("closed tag " + tag + " (" + Profile.TotalPacks + " packs left)");
                // back to the chosen product while it is still owned, else the first one left (PackStrip); the held
                // reward notes show once this page has finished appearing (PackNoticeTick)
                ShowPage(Page.Packs);
            }, false);
            opening = new PackOpening(this, l, set, packTag);
            pendingPacks[packTag] = set;
            // the engine makes packs of card sets: a Collector Booster of Aetherdrift is a Collector pack of DFT
            if (PackProducts.IsCollector(set)) send(new { type = "open_pack", set = PackProducts.SetOf(set), kind = "collector", tag = packTag });
            else send(new { type = "open_pack", set = PackProducts.SetOf(set), tag = packTag });
        }

        void OnPackOpened(JObject msg)
        {
            int tag = msg.Value<int?>("tag") ?? -1;
            string set;     // the product asked for under this tag (the engine's answer names only the card set)
            if (!pendingPacks.TryGetValue(tag, out set)) { Trace("reply tag " + tag + ": not waited for (a repeat): ignored"); return; }   // each pack is counted once
            pendingPacks.Remove(tag);
            bool watching = opening != null && opening.Tag == tag;
            var cards = msg["cards"] as JArray;
            if (cards == null || cards.Count == 0)
            {
                // errors and refunds are said at once: the pack is back, and there is nothing to celebrate later
                Profile.ReturnPack(set);
                RefreshPacksLeft();
                Trace("reply tag " + tag + ": no cards: one " + set + " pack given back (" + Profile.PackCount(set) + " of it now)" + (watching ? ", the opening closes" : ""));
                toast(msg.Value<string>("error") ?? "That pack could not be opened. It is back with your packs.", Theme.Danger);
                if (watching) layers.Pop();
                return;
            }
            var track = new TrackStep { Every = Profile.TrackEvery, U0 = Profile.Data.TrackUncommon, R0 = Profile.Data.TrackRare, RareKind = Profile.NextTrackRare };
            List<Profile.RewardNotice> notices;
            var first = Profile.AddPack(set, cards, out notices);   // saved now: the animation only shows it
            Trace("reply tag " + tag + ": " + cards.Count + " cards added and saved; " + notices.Count + " reward note(s) held" +
                  (notices.Count > 0 ? " (" + string.Join(", ", notices.Select(n => n.Source + ":" + n.Id)) + ")" : "") + (watching ? "; dealing" : "; the opening had closed"));
            track.U1 = Profile.Data.TrackUncommon;
            track.R1 = Profile.Data.TrackRare;
            if (watching) opening.Deal(cards, first, track);
            RefreshPackMeters();
            if (watching) HoldPackNotices(tag, set, notices, 0);
            else LatePackDone(tag, set, cards.Count, notices);
        }

        /// <summary>One pack's step on the Wildcard Tracks, read from the profile around AddPack (the animation
        /// only shows it): packs on each track before and after, and the rare track's wildcard before.</summary>
        struct TrackStep
        {
            public int Every, U0, U1, R0, R1;
            public string RareKind;
            public bool EarnedU { get { return U1 < U0 + 1; } }
            public bool EarnedR { get { return R1 < R0 + 1; } }
        }

        /// <summary>Runs the opening each frame and tidies it away when its overlay goes.</summary>
        class PackDriver : MonoBehaviour
        {
            public Action Tick, Gone;
            void Update() { if (Tick != null) Tick(); }
            void OnDestroy() { if (Gone != null) Gone(); }
        }

        /// <summary>One pack being opened, on its own overlay layer. Everything on screen is worked out from the
        /// opening's own clock (timeline seconds since the click), so Skip to end lands every part in its final
        /// state and a repeated or late click can never change what the pack gave.</summary>
        class PackOpening
        {
            // ---- the timeline, in seconds after the click (Quick openings run it at double speed)
            const float LiftEnd = 0.35f;
            // ---- and after the tear (u = seconds since the wrapper split)
            const float TearLen = 0.40f, RecoilEnd = 0.30f, RaysPeak = 0.10f, RaysFade = 0.55f, RingLen = 0.65f,
                RevealStagger = 0.08f, OrbTravel = 0.45f, WheelFill = 0.40f, WheelPop = 0.35f;
            // ---- the beats a recorded opening moves (UseTake); these are the earlier timing, kept for the classic
            // sounds, Quick openings and reduced motion
            float NominalTear = 0.75f, Prep = 0.37f, GlintLead = 0.45f, EjectFrom = 0.03f, EjectTo = 0.22f, SpreadFrom = 0.20f,
                Stagger = 0.035f, Travel = 0.50f, Settle = 0.15f, WrapFallFrom = 0.20f, WrapFadeFrom = 0.26f, WrapGone = 0.45f,
                TrackFrom = 1.30f;

            /// <summary>One of the three recorded openings (Marshall's capture, ClaudeMenuAndPacks.md): when each of its
            /// sounds happens, in seconds after the press, and the final reveal it ends with.</summary>
            sealed class Take
            {
                public string Folder, Code;
                public float Charge, Seam, Release, Fan, FlipA, FlipB, FlipC, SettleAt, Flash;
                public int Inspects;
                public string Path(string clip) { return "pack_obs/" + Folder + "/" + Code + "_" + clip; }
            }

            // 0: a mythic wildcard last (Star Trek), 1: a mythic (The Hobbit), 2: a rare (Spider-Man)
            static readonly Take[] Takes =
            {
                new Take { Folder = "StarTrek", Code = "P01", Charge = 0.775f, Seam = 1.340f, Release = 1.875f, Fan = 2.580f,
                           FlipA = 3.015f, FlipB = 3.265f, FlipC = 3.555f, SettleAt = 3.895f, Flash = 0.430f, Inspects = 5 },
                new Take { Folder = "Hobbit", Code = "P02", Charge = 0.770f, Seam = 1.255f, Release = 1.810f, Fan = 2.475f,
                           FlipA = 2.940f, FlipB = 3.250f, FlipC = 3.500f, SettleAt = 3.900f, Flash = 0.440f, Inspects = 3 },
                new Take { Folder = "SpiderMan", Code = "P03", Charge = 0.800f, Seam = 1.355f, Release = 1.890f, Fan = 2.585f,
                           FlipA = 2.980f, FlipB = 3.260f, FlipC = 3.610f, SettleAt = 3.930f, Flash = 0.430f, Inspects = 0 },
            };
            static readonly string[] FinalClip = { "MythicWildcard", "MythicCreature", "Rare" };
            // ---- the last card, inspection and leaving (seconds after their own start)
            const float Lift = 0.10f, Turn = 0.34f, SettleLast = 0.15f, HoverIn = 0.15f, HoverOut = 0.18f, PreviewAfter = 0.45f,
                PreviewGrow = 0.15f, SpinnerAfter = 0.25f, Calm = 0.30f, CalmTurn = 0.22f, LeaveStagger = 0.025f, LeaveLen = 0.35f;
            const float Done = 1000f;               // "long after": every timed part has finished (Skip to end)
            const float TopY = 198f, BottomY = -234f, Pitch = 300f;
            static readonly Vector2 CardSize = new Vector2(264f, 370f);
            static readonly Vector2 HeroAt = new Vector2(0f, 4f);
            const float HeroScale = 700f / 520f;
            // better cards: a beat face down after landing, a slower turn, a longer lift for the last card (by tier:
            // 0 common, 1 uncommon, 2 rare, 3 mythic)
            static readonly float[] HoldFor = { 0f, 0f, 0.18f, 0.32f }, TurnSlower = { 1f, 1f, 1.15f, 1.3f }, LastLift = { 0.10f, 0.10f, 0.24f, 0.42f };
            static readonly Color[] RarityLight =
            {
                new Color(1f, 0.97f, 0.92f), new Color(0.70f, 0.84f, 1f), new Color(1f, 0.80f, 0.34f), new Color(1f, 0.44f, 0.14f),
            };
            const float FlashLife = 0.22f, BurstLife = 1.1f, MoteRise = 420f;
            static Sprite raySprite, sheenSprite;

            public readonly string Set;       // the pack product (PackProducts.SetOf gives its card set)
            public readonly int Tag;
            readonly MainMenu menu;
            readonly RectTransform layer, root, chamberLayer, raysLayer, backLayer, shadowLayer, glowLayer, cardsLayer, foilLayer,
                sparkLayer, headingLayer, inspectLayer, buttons;
            CanvasGroup headingFade;
            readonly Image veil, spinner;
            readonly PackFront front;
            readonly PackSounds sounds;
            readonly bool calm = Settings.ReducedMotion;
            readonly float speed = Settings.QuickPacks ? 2f : 1f;
            // the recorded sounds need the real speed and the full motion; otherwise the earlier sounds play
            readonly bool recorded = Settings.RecordedPackAudio && !Settings.QuickPacks && !Settings.ReducedMotion;
            Take take;                  // the recording this opening follows (recorded only)
            int finalTake = -1;         // the take whose final reveal fits the rarest card; -1: not recorded, the earlier cues
            readonly HashSet<Card> inspected = new HashSet<Card>();
            int inspectTick;
            readonly CanvasGroup cardsFade, chamberFade;
            Image rays, core, ring, warmth, flare, pouchShadow, vignette;
            RawImage fogA, fogB;
            readonly List<Image> dust = new List<Image>(), embers = new List<Image>();
            IPackWrap wrap;
            float timeline, real, replyT = -1f, tearAt = 0.75f, revealAt = -1f, leaveAt;
            // Opening: tearing and dealing; Awaiting: the cards lie face down, each turns when clicked (or all with
            // Reveal all); Finished: every card is face up and Continue is offered
            enum Step { Waiting, Opening, Awaiting, Finished, Leaving }
            bool lastDone;                                          // the rarest card's own turn has finished
            bool LastStarted { get { return revealAt >= 0f; } }     // the rarest card's turn has been asked for
            bool LastActive { get { return LastStarted && !lastDone; } }
            Step step = Step.Waiting;
            bool closed, gone;
            string actionName;

            // the strip underneath
            RectTransform hero;
            Vector2 heroFrom = new Vector2(0f, -16f);
            float heroFromScale = 1f;
            Vector3 heroTilt;
            readonly List<RectTransform> neighbours = new List<RectTransform>();
            readonly List<CanvasGroup> neighbourFades = new List<CanvasGroup>();
            readonly List<CanvasGroup> controls = new List<CanvasGroup>();

            // the Wildcard Track wheels of the page, moved on by this pack
            TrackStep track;
            bool hasTrack;
            Image orbU, orbR;
            public bool OwnsWheels { get { return hasTrack && !closed; } }

            readonly List<Card> cards = new List<Card>();
            readonly List<Spark> sparks = new List<Spark>();
            Card hover, shown;
            float hoverSince, previewAt;
            RectTransform preview;
            CanvasGroup previewFade;
            RectTransform previewBig, previewInfo;

            class Card
            {
                public int Index, Order;
                public JObject Data;
                public bool First;
                public string Rarity, Wild;
                public int Tier;
                public bool Foil;
                public RectTransform Holder, Body, Edge;
                public GameObject Back, Face;
                public List<CardPerspective> BackSides, FaceSides;
                public RawImage FlipSheen;
                public CanvasGroup BodyFade, HolderFade;
                public Image Glow, Halo, Shadow, Lotus;
                public Color Light;
                public Vector2 Target, Overshoot, Bend;
                public float LaunchAt, TravelLen, StartTilt, FlipAt = -1f, HoldFrom, FlipLen = Turn, Angle, Height, HoverAmt;
                public bool Hidden { get { return Index == 0; } }   // the rarest card, kept for the last turn
                public bool Landed, Turned;
                public Image Flash, Burst, Sheen;
                public readonly List<Image> Bits = new List<Image>(), Motes = new List<Image>();
                public readonly List<Vector2> BitSpeed = new List<Vector2>();
                public bool Special { get { return Tier >= 2; } }
                public float SettleLen = 0.15f;
                public float LandAt { get { return LaunchAt + TravelLen + SettleLen; } }
            }

            class Spark
            {
                public Image Img;
                public float At, Life;
                public Vector2 From, Speed;
            }

            public PackOpening(MainMenu menu, RectTransform layer, string set, int tag)
            {
                this.menu = menu;
                this.layer = layer;
                Set = set;
                Tag = tag;
                front = PackFront.For(set);
                var v = layer.Find("Veil");
                veil = v != null ? v.GetComponent<Image>() : null;
                root = UIKit.Rect("Opening", layer).Fill();
                var shield = root.gameObject.AddComponent<Image>();    // clicks stay inside the opening
                shield.color = new Color(0, 0, 0, 0.001f);
                // drawn bottom to top: the chamber (fog, dust, embers), rays, the back of the pouch, shadows, card
                // glows, cards, the front of the pouch, sparks, the large card when hovering, the buttons
                chamberLayer = UIKit.Rect("Chamber", root).Fill();
                chamberFade = chamberLayer.gameObject.AddComponent<CanvasGroup>();
                raysLayer = UIKit.Rect("Rays", root).Fill();
                backLayer = UIKit.Rect("PouchBack", root).Fill();
                shadowLayer = UIKit.Rect("Shadows", root).Fill();
                glowLayer = UIKit.Rect("Glows", root).Fill();
                cardsLayer = UIKit.Rect("Cards", root).Fill();
                cardsFade = cardsLayer.gameObject.AddComponent<CanvasGroup>();
                foilLayer = UIKit.Rect("Foil", root).Fill();
                sparkLayer = UIKit.Rect("Sparks", root).Fill();
                headingLayer = UIKit.Rect("Heading", root).Fill();
                inspectLayer = UIKit.Rect("Inspect", root).Fill();
                buttons = UIKit.Rect("Buttons", root).Fill();
                FindStrip();
                BuildHeading();
                spinner = UIKit.Panel("Spinner", root, new Color(1f, 0.86f, 0.55f, 0f), Skin.Sprite("orb_ring"));
                spinner.raycastTarget = false;
                // where the cards will be (reduced motion), else under the floating pouch, clear of its picture
                if (calm) spinner.rectTransform.Place(HeroAt.x, HeroAt.y, 96, 96);
                else spinner.rectTransform.Place(HeroAt.x, HeroAt.y - 420f, 64, 64);
                sounds = new PackSounds(root.gameObject);
                if (recorded) UseTake(Takes[1], 0f);      // until the cards say which recording fits
                tearAt = NominalTear;
                var driver = root.gameObject.AddComponent<PackDriver>();
                driver.Tick = Update;
                driver.Gone = Close;

                if (!calm)
                {
                    // the pack leaves the strip at once: the 3D pouch takes its place, pose and size
                    BuildChamber();
                    BuildLight();
                    BuildSparks();
                    pouchShadow = UIKit.Panel("PouchShadow", shadowLayer, new Color(0, 0, 0, 0), Skin.Sprite("glow"));
                    pouchShadow.raycastTarget = false;
                    wrap = PackPouch3D.TryCreate(backLayer, foilLayer, front) ?? new FlatPackWrap(foilLayer, front);
                    wrap.Show(PouchAt(0f));
                    if (hero != null) hero.gameObject.SetActive(false);
                    if (!recorded) sounds.Play("pack_select", 0f);     // recorded: the deal's own press starts with the reply
                    sounds.Ambience("ambient_chamber", true);
                }
                Apply();
            }

            /// <summary>The chosen pack in the strip, its neighbours and the page's controls.</summary>
            void FindStrip()
            {
                var content = menu.content;
                var strip = content != null ? content.Find("Strip") : null;
                if (strip != null)
                {
                    foreach (Transform t in strip)
                    {
                        var rt = t as RectTransform;
                        if (rt == null || !rt.gameObject.activeSelf) continue;
                        if (rt.name == "Pack" + Set) hero = rt;
                        else
                        {
                            neighbours.Add(rt);
                            neighbourFades.Add(PackFx.Ensure<CanvasGroup>(rt.gameObject));
                        }
                    }
                }
                if (hero != null)
                {
                    // where the floating pack is drawn right now, including its idle bob, tilt and hover growth
                    heroFrom = root.InverseTransformPoint(hero.position);
                    var idle = hero.GetComponent<PackIdle>();
                    float grow = idle != null ? idle.Grow : 1f;
                    heroFromScale = hero.sizeDelta.y / PackFront.SlotH * grow;
                    if (idle != null) heroTilt = idle.Euler;
                    foreach (var p in neighbours) { var i2 = p.GetComponent<PackIdle>(); if (i2 != null) i2.enabled = false; }
                }
                if (content == null) return;
                foreach (var name in new[] { "SetLogo", "OpenPack", "PacksLeft", "PackReward", "PackPrev", "PackNext" })
                {
                    var c = content.Find(name);
                    if (c != null) controls.Add(PackFx.Ensure<CanvasGroup>(c.gameObject));
                }
            }

            /// <summary>The opened product, stationary below the Wildcard Track wheels from the lift to Continue (Step 4.2):
            /// the set in small gold capitals between fine rules and diamonds, and the product's kind below it
            /// ("Collector Booster"), over a soft navy fade. Fixed when the opening is accepted (Set), never read from the
            /// cards, the hover or what is left. Under the inspection, ignoring the pointer; it goes with the opening.</summary>
            void BuildHeading()
            {
                // 1920 x 1080 from the top left: both lines centred on x 190, the set on y 287, the kind on y 321; the
                // fade within x 52-328, y 240-376; the ink within x 76-304
                var h = UIKit.Rect("OpenedProduct", headingLayer);
                h.Place(190f - 960f, 540f - 308f, 276f, 136f);
                headingFade = h.gameObject.AddComponent<CanvasGroup>();
                headingFade.blocksRaycasts = false;
                headingFade.interactable = false;
                headingFade.alpha = 0f;
                var fade = UIKit.Panel("Fade", h, new Color32(8, 11, 31, 236), Skin.Sprite("glow"));
                fade.raycastTarget = false;
                fade.rectTransform.Fill();
                const float Ink = 228f;
                string setName = menu.SetName(PackProducts.SetOf(Set));
                string kind = PackProducts.Variant(Set);
                var gold = new Color32(240, 205, 144, 255);
                if (kind == null)
                {
                    // a set's only product: its name alone, in the larger line, centred where the pair would be
                    var only = UIKit.Label("Kind", h, setName, 30, new Color32(255, 245, 223, 255));
                    only.font = Theme.FontBold;
                    only.rectTransform.Place(0f, 0f, Ink, 80f);
                    only.resizeTextForBestFit = true;
                    only.resizeTextMinSize = 18;
                    only.resizeTextMaxSize = 30;
                    MenuKit.Shadowed(only, 1f);
                    return;
                }
                var line = UIKit.Label("Set", h, setName, 20, gold);
                line.font = PackArtKit.CinzelMedium;
                line.horizontalOverflow = HorizontalWrapMode.Overflow;
                float w = line.preferredWidth;
                float y = 308f - 287f;
                if (w + 2f * (9f + 6f + 14f) <= Ink)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var dm = UIKit.Panel(side < 0 ? "DiamondL" : "DiamondR", h, gold);
                        dm.raycastTarget = false;
                        dm.rectTransform.Place(side * (w / 2f + 9f + 3f), y, 6f, 6f);
                        dm.rectTransform.localEulerAngles = new Vector3(0, 0, 45f);
                        var rule = UIKit.Panel(side < 0 ? "RuleL" : "RuleR", h, gold, PackArtKit.FadeX);
                        rule.raycastTarget = false;
                        rule.rectTransform.Place(side * (w / 2f + 9f + 6f + 2f + 7f), y, 14f, 1f);
                        rule.rectTransform.localScale = new Vector3(side < 0 ? 1f : -1f, 1f, 1f);
                    }
                    line.rectTransform.Place(0f, y, Ink, 30f);
                }
                else
                {
                    // a long set name: no ornaments, two lines if it must, smaller only after that
                    line.horizontalOverflow = HorizontalWrapMode.Wrap;
                    line.verticalOverflow = VerticalWrapMode.Overflow;
                    line.resizeTextForBestFit = true;
                    line.resizeTextMinSize = 14;
                    line.resizeTextMaxSize = 20;
                    line.rectTransform.Place(0f, y + 6f, Ink, 42f);
                }
                MenuKit.Shadowed(line, 0.8f);
                var k = UIKit.Label("Kind", h, kind, 30, new Color32(255, 245, 223, 255));
                k.font = Theme.FontBold;
                k.rectTransform.Place(0f, 308f - 321f, Ink, 40f);
                k.horizontalOverflow = HorizontalWrapMode.Wrap;
                k.resizeTextForBestFit = true;
                k.resizeTextMinSize = 20;
                k.resizeTextMaxSize = 30;
                MenuKit.Shadowed(k, 1f);
            }

            // ------------------------------------------------------------------ the reply

            /// <summary>The cards arrived (already saved): lay them out; the tear follows the anticipation.</summary>
            public void Deal(JArray list, List<bool> first, TrackStep step0)
            {
                if (closed || step != Step.Waiting) return;
                replyT = timeline;
                var got = list.OfType<JObject>().Take(CardsPerPack).ToList();
                if (recorded && got.Count > 0)
                {
                    // the recording whose final reveal fits the rarest card (any of them when none does) sets the
                    // whole opening's clock, from the reply: its press, seam, release, fan and three flip groups
                    finalTake = FinalTakeFor(got[0]);
                    UseTake(Takes[finalTake >= 0 ? finalTake : (Tag & 0x7fffffff) % Takes.Length], replyT);
                    tearAt = replyT + take.Seam;
                }
                // early enough: the tear keeps its place; late: the anticipation runs in full after the reply
                else tearAt = replyT <= LiftEnd ? NominalTear : replyT + Prep + 0.03f;
                step = Step.Opening;
                spinner.gameObject.SetActive(false);
                track = step0;
                hasTrack = menu.content != null && menu.content.Find("Track") != null;
                Layout(got, first);
                if (hasTrack) BuildOrbs();
                if (!calm && take != null)
                {
                    // one continuous deal: press, lift, charge, seam, release, tilt, fan, the three flip groups and the
                    // settle are all in it, so none of the separate cues play. The other cards turn with its flips.
                    sounds.Play(take.Path("Deal"), replyT);
                    AutoFlips();
                    if (hasTrack) sounds.Play("wildcard_progress", tearAt + TrackFrom + OrbTravel, 0.03f);
                    SetAction("SkipToEnd", "Skip to end", SkipToEnd, false);
                }
                else if (!calm)
                {
                    sounds.Play("foil_crinkle", tearAt - Prep);
                    sounds.Play("energy_charge", tearAt - 0.2f);
                    sounds.Play("foil_tear", tearAt);
                    sounds.Play("pack_release", tearAt + 0.05f);
                    sounds.Play("card_whoosh", tearAt + SpreadFrom, 0.04f);
                    foreach (var c in cards) sounds.Play("card_land", tearAt + c.LaunchAt + c.TravelLen, 0.05f, 0.8f);
                    if (hasTrack) sounds.Play("wildcard_progress", tearAt + TrackFrom + OrbTravel, 0.03f);
                    SetAction("SkipToEnd", "Skip to end", SkipToEnd, false);
                }
                else if (hero != null) hero.gameObject.SetActive(false);
                Apply();
            }

            static string RevealCue(Card c)
            {
                return c.Tier == 3 ? "mythic_reveal" : c.Tier == 2 ? "rare_reveal" : c.Tier == 1 ? "uncommon_reveal" : null;
            }

            /// <summary>Which recorded final reveal fits a card: a mythic wildcard, any other mythic, or a rare that
            /// isn't a wildcard. Anything else (a rare wildcard, an uncommon or common last) wasn't recorded: -1.</summary>
            static int FinalTakeFor(JObject d)
            {
                string wild = WildcardArt.Of(d);
                string r = wild ?? Profile.RarityLetter(d.Value<string>("rarity"));
                if (r == "M") return wild != null ? 0 : 1;
                if (r == "R" && wild == null) return 2;
                return -1;
            }

            /// <summary>Moves the opening's beats onto a recording, its press at start: the anticipation from its
            /// charge, the tear at its seam, the cards out of the pouch at its release, flying at its fan and landing
            /// before its first flip group; the track orbs after its settle.</summary>
            void UseTake(Take k, float start)
            {
                take = k;
                NominalTear = start + k.Seam;
                Prep = k.Seam - k.Charge;
                GlintLead = Prep;
                EjectFrom = k.Release - k.Seam;
                EjectTo = EjectFrom + 0.22f;
                WrapFallFrom = EjectTo - 0.02f;
                WrapFadeFrom = WrapFallFrom + 0.06f;
                WrapGone = WrapFallFrom + 0.25f;
                SpreadFrom = k.Fan - k.Seam;
                Stagger = 0.025f;
                Travel = 0.30f;
                Settle = 0.08f;
                TrackFrom = k.SettleAt - k.Seam;
            }

            /// <summary>The recording turns the other cards in three audible groups: the first three to land, the next
            /// two, the last two (never before a card has landed). The rarest card waits for its click. A rare or mythic
            /// among them wasn't recorded, so it keeps its own reveal sound.</summary>
            void AutoFlips()
            {
                var groups = new[] { take.FlipA - take.Seam, take.FlipB - take.Seam, take.FlipC - take.Seam };
                var order = cards.Where(c => !c.Hidden).OrderBy(c => c.Order).ToList();
                for (int j = 0; j < order.Count; j++)
                {
                    var c = order[j];
                    c.FlipAt = c.HoldFrom = Mathf.Max(groups[Mathf.Min(2, j * 3 / order.Count)], c.LandAt + 0.02f);
                    if (c.Tier >= 2) sounds.Play(RevealCue(c), tearAt + c.FlipAt + c.FlipLen / 2f);
                }
            }

            /// <summary>One inspection tick for a card shown large for the first time (recorded sounds only).</summary>
            void InspectTick(Card c)
            {
                if (take == null || calm || !inspected.Add(c)) return;
                var k = take.Inspects > 0 ? take : Takes[0];
                sounds.Play(k.Path("Inspect_0" + (1 + inspectTick++ % k.Inspects)), timeline);
            }

            void Layout(List<JObject> got, List<bool> first)
            {
                int n = got.Count;
                var dice = new System.Random(Tag * 7919 + 101);
                Func<float> r = () => (float)dice.NextDouble();
                // a short pack sits in one row; otherwise two rows filled column by column (index 0 top left),
                // each row centred on its own
                for (int i = 0; i < n; i++)
                {
                    Vector2 target;
                    if (n <= 4) target = new Vector2((i - (n - 1) / 2f) * Pitch, (TopY + BottomY) / 2f);
                    else
                    {
                        int row = i % 2, col = i / 2, inRow = row == 0 ? (n + 1) / 2 : n / 2;
                        target = new Vector2((col - (inRow - 1) / 2f) * Pitch, row == 0 ? TopY : BottomY);
                    }
                    var c = MakeCard(i, got[i], i < first.Count && first[i], target);
                    c.Order = n - 1 - i;                 // dealt right to left, bottom before top, index 0 last
                    // each card its own small differences: start, speed, bend of the path, lean, how far it overshoots
                    c.LaunchAt = SpreadFrom + c.Order * Stagger + (r() - 0.5f) * 0.016f;
                    c.TravelLen = Travel * (0.92f + 0.16f * r());
                    c.SettleLen = Settle;
                    var from = StackRest(c);
                    var dir = target - from;
                    float dist = dir.magnitude;
                    var unit = dist > 1f ? dir / dist : Vector2.up;
                    c.Overshoot = unit * Mathf.Clamp(dist * 0.03f, 6f, 16f);
                    c.Bend = new Vector2(-unit.y, unit.x) * (target.x < from.x ? -1f : 1f) * (30f + 40f * r()) + new Vector2(0f, 60f + 50f * r());
                    // leftward cards lean counter-clockwise, rightward ones clockwise, and straighten as they arrive
                    c.StartTilt = (target.x < from.x - 1f ? 1f : target.x > from.x + 1f ? -1f : (r() < 0.5f ? 1f : -1f)) * (8f + 5f * r());
                    c.FlipLen = Turn * TurnSlower[c.Tier];      // every card waits face down until it is clicked
                    cards.Add(c);
                }
                // the first to fly lies on top of the stack
                foreach (var c in cards.OrderByDescending(x => x.Order)) c.Holder.SetAsLastSibling();
                // the whole group shrinks together if the screen is ever narrower than the reference
                var size = root.rect.size;
                float k = Mathf.Min(1f, Mathf.Min((size.x - 360f) / (4 * Pitch), (size.y - 140f) / (TopY - BottomY + CardSize.y)));
                if (k > 0f && k < 1f)
                    foreach (var l in new[] { cardsLayer, glowLayer, shadowLayer, sparkLayer }) l.localScale = new Vector3(k, k, 1f);
            }

            Card MakeCard(int i, JObject data, bool isFirst, Vector2 target)
            {
                var c = new Card { Index = i, Data = data, First = isFirst, Target = target };
                c.Wild = WildcardArt.Of(data);
                c.Rarity = c.Wild ?? Profile.RarityLetter(data.Value<string>("rarity"));   // a wildcard shows as its own rarity
                c.Tier = c.Rarity == "M" ? 3 : c.Rarity == "R" ? 2 : c.Rarity == "U" ? 1 : 0;
                c.Foil = data.Value<bool?>("foil") ?? false;
                c.Light = c.Hidden && c.Tier < 2 ? new Color(1f, 0.86f, 0.55f) : RarityLight[c.Tier];
                // its contact shadow on the table, under everything of the card
                c.Shadow = UIKit.Sliced("Shadow" + i, shadowLayer, "shadow", new Color(0, 0, 0, 0));
                c.Shadow.raycastTarget = false;
                var ownShadow = ArtSlots.Sprite("card/shadow");
                if (ownShadow != null) c.Shadow.sprite = ownShadow;
                c.Shadow.rectTransform.sizeDelta = CardSize + new Vector2(40, 40);
                // the glow is the card's sibling, behind it, so it lasts through the turn
                c.Glow = PackFx.Light(UIKit.Panel("Glow" + i, glowLayer, new Color(1, 1, 1, 0), Skin.Sprite("glow")));
                c.Glow.raycastTarget = false;
                c.Glow.rectTransform.sizeDelta = CardSize + new Vector2(330, 350);
                // and a bright rim hugging its edge, in the same light
                c.Halo = UIKit.Sliced("Halo" + i, glowLayer, "frame_glow", new Color(1, 1, 1, 0));
                c.Halo.raycastTarget = false;
                c.Halo.rectTransform.sizeDelta = CardSize + new Vector2(72, 72);      // its brightest line sits just outside the card
                c.Holder = UIKit.Rect("Slot" + i, cardsLayer);
                c.Holder.sizeDelta = CardSize;
                c.HolderFade = c.Holder.gameObject.AddComponent<CanvasGroup>();
                c.Body = UIKit.Rect("Card" + i, c.Holder).Fill();
                c.BodyFade = c.Body.gameObject.AddComponent<CanvasGroup>();
                var hit = c.Body.gameObject.AddComponent<Image>();
                hit.color = new Color(0, 0, 0, 0.001f);
                var back = ArtSlots.Sleeve("Back", c.Body, Profile.Data.Sleeve);
                back.rectTransform.Fill();
                c.Back = back.gameObject;

                var face = UIKit.Panel("Face", c.Body, new Color32(24, 26, 44, 255), MenuKit.Rounded);
                face.type = Image.Type.Sliced;
                face.raycastTarget = false;
                face.rectTransform.Fill();
                if (isFirst)
                {
                    // a first copy: a soft warm rim and a small "First" tab on the top edge, seen once it has turned
                    var rim = UIKit.Sliced("FirstRim", face.transform, "frame_glow", new Color(1f, 0.72f, 0.36f, 0.5f));
                    rim.raycastTarget = false;
                    rim.rectTransform.Fill(-14);
                }
                var nameText = UIKit.Label("Name", face.transform, data.Value<string>("name"), 20, Theme.Text);
                nameText.rectTransform.Fill(16);
                var pic = MenuKit.Art("Picture", face.transform);
                pic.rectTransform.Fill();
                if (!WildcardArt.Draw(face.transform, data))
                    MenuKit.LoadArt(pic, data.Value<string>("name"), CardImages.SetOf(data) ?? PackProducts.SetOf(Set), "normal", 1f, 1f, true);   // the exact version in the pack
                else
                {
                    // the wildcard's lotus lights up as it turns ("wildcard/<rarity>_glow", else a soft light where it sits)
                    var mask = ArtSlots.Sprite("wildcard/" + Profile.RarityName(c.Wild).ToLowerInvariant() + "_glow");
                    c.Lotus = PackFx.Light(UIKit.Panel("Lotus", face.transform, new Color(1, 1, 1, 0), mask ?? Skin.Sprite("glow")));
                    c.Lotus.raycastTarget = false;
                    if (mask != null) c.Lotus.rectTransform.Fill();
                    else c.Lotus.rectTransform.Place(0, 40, 200, 200);
                }
                if (isFirst)
                {
                    var tab = UIKit.Panel("First", face.transform, Theme.Brass, MenuKit.Rounded);
                    tab.type = Image.Type.Sliced;
                    tab.raycastTarget = false;
                    tab.rectTransform.anchorMin = tab.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                    tab.rectTransform.anchoredPosition = new Vector2(0, 2);
                    tab.rectTransform.sizeDelta = new Vector2(84, 24);
                    var t = UIKit.Label("Text", tab.transform, "FIRST", 14, new Color32(30, 22, 10, 255), TextAnchor.MiddleCenter, FontStyle.Bold);
                    t.rectTransform.Fill();
                }
                if (c.Foil)
                {
                    // a foil: a soft diagonal sheen sweeps across the face, kept inside it
                    face.gameObject.AddComponent<RectMask2D>();
                    c.Sheen = UIKit.Panel("Sheen", face.transform, new Color(1f, 1f, 1f, 0.5f), SheenSprite());
                    c.Sheen.raycastTarget = false;
                    c.Sheen.rectTransform.sizeDelta = new Vector2(CardSize.x * 0.9f, CardSize.y * 1.6f);
                }
                c.Face = face.gameObject;
                // the highlight that travels across the card while it turns, over both sides
                c.FlipSheen = UIKit.Rect("FlipSheen", c.Body).Fill().gameObject.AddComponent<RawImage>();
                c.FlipSheen.texture = PackFx.Band();
                c.FlipSheen.raycastTarget = false;
                c.FlipSheen.color = new Color(1, 1, 1, 0);
                PackFx.Light(c.FlipSheen);
                c.FlipSheen.gameObject.SetActive(false);
                c.BackSides = CardPerspective.Add(c.Back, c.Body);
                c.FaceSides = CardPerspective.Add(c.Face, c.Body);
                c.FaceSides.AddRange(CardPerspective.Add(c.FlipSheen.gameObject, c.Body));
                c.Face.SetActive(false);
                // the card's thin side, seen edge-on in the middle of the turn
                var edge = UIKit.Panel("Edge", c.Holder, new Color32(214, 206, 186, 255), ArtSlots.Sprite("card/edge"));
                edge.raycastTarget = false;
                c.Edge = edge.rectTransform;
                c.Edge.sizeDelta = new Vector2(0f, CardSize.y);
                edge.gameObject.SetActive(false);
                c.Holder.gameObject.SetActive(false);
                if (!calm) BuildCardLight(c);

                var b = c.Body.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                var card = c;
                b.onClick.AddListener(() => { if (card.Hidden) StartReveal(0f); else Flip(card, 0f); });
                MenuKit.OnHover(b, () =>
                {
                    Trace("pointer onto " + CardName(card));
                    hover = card;
                    hoverSince = real;
                }, () =>
                {
                    Trace("pointer off " + CardName(card));
                    if (hover == card) hover = null;
                    if (shown == card) HidePreview("the pointer left the card");
                });
                return c;
            }

            /// <summary>The light for one card's turn: a flash behind it (uncommon and up), rays behind it, a ring of
            /// sparks thrown clear of it and the motes that keep rising round it (rare and up; small motes for an
            /// uncommon). Everything stays around and behind the card so its art and rules stay readable.</summary>
            void BuildCardLight(Card c)
            {
                if (c.Tier < 1) return;
                var dice = new System.Random(Tag * 131 + c.Index * 977 + 3);
                Func<float> r = () => (float)dice.NextDouble();
                c.Flash = PackFx.Light(UIKit.Panel("Flash" + c.Index, glowLayer, new Color(1, 1, 1, 0), PackFx.Sprite("fx/flare")));
                c.Flash.raycastTarget = false;
                c.Flash.rectTransform.sizeDelta = CardSize * 1.7f;
                c.Flash.gameObject.SetActive(false);
                int motes = c.Tier == 3 ? 9 : c.Tier == 2 ? 6 : 3;
                for (int k = 0; k < motes; k++)
                {
                    // uncommon: small motes; rare: golden dust; mythic: embers
                    var m = PackFx.Light(UIKit.Panel("Mote", glowLayer, new Color(1, 1, 1, 0), PackFx.Sprite(c.Tier == 3 ? "fx/ember" : "fx/mote")));
                    m.raycastTarget = false;
                    float sz = (c.Tier == 1 ? 8f : 10f) + 10f * r();
                    m.rectTransform.sizeDelta = c.Tier == 3 ? new Vector2(sz * 0.6f, sz * 1.3f) : new Vector2(sz, sz);
                    m.gameObject.SetActive(false);
                    c.Motes.Add(m);
                }
                if (!c.Special) return;
                c.Burst = PackFx.Light(UIKit.Panel("CardRays" + c.Index, glowLayer, new Color(1, 1, 1, 0), RaySprite()));
                c.Burst.raycastTarget = false;
                c.Burst.transform.SetAsFirstSibling();          // behind every card's glow
                float size = c.Tier == 3 ? (c.Hidden ? 1250f : 980f) : 820f;
                c.Burst.rectTransform.sizeDelta = new Vector2(size, size);
                c.Burst.gameObject.SetActive(false);
                int bits = c.Tier == 3 ? (c.Hidden ? 22 : 16) : 9;
                for (int k = 0; k < bits; k++)
                {
                    var b = PackFx.Light(UIKit.Panel("CardSpark", sparkLayer, new Color(1, 1, 1, 0), PackFx.Sprite("fx/spark")));
                    b.raycastTarget = false;
                    float sz = 12f + 16f * r();
                    b.rectTransform.sizeDelta = new Vector2(sz, sz);
                    b.gameObject.SetActive(false);
                    float ang = (k + 0.6f * r()) / bits * 2f * Mathf.PI, sp = 260f + 260f * r();
                    c.Bits.Add(b);
                    c.BitSpeed.Add(new Vector2(Mathf.Cos(ang) * sp, Mathf.Sin(ang) * sp));
                }
            }

            /// <summary>A soft diagonal band of light, drawn once (the foil sheen).</summary>
            static Sprite SheenSprite()
            {
                if (sheenSprite != null) return sheenSprite;
                const int s = 128;
                var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < s; y++)
                    for (int x = 0; x < s; x++)
                    {
                        float d = ((x + 0.5f) / s - 0.5f) + 0.35f * ((y + 0.5f) / s - 0.5f);     // across the band
                        float a = Mathf.Exp(-d * d / 0.012f) * 0.8f + Mathf.Exp(-(d - 0.18f) * (d - 0.18f) / 0.002f) * 0.35f;
                        float hue = Mathf.Repeat((y + 0.5f) / s * 1.3f, 1f);                     // a faint rainbow along it
                        var col = Color.Lerp(Color.white, Color.HSVToRGB(hue, 0.45f, 1f), 0.6f);
                        tex.SetPixel(x, y, new Color(col.r, col.g, col.b, Mathf.Clamp01(a)));
                    }
                tex.Apply();
                sheenSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
                return sheenSprite;
            }

            /// <summary>The chamber behind the opening: drifting fog, dust in the air, an ember now and then, and a
            /// vignette that draws the eye to the middle. On their own layer, under every card.</summary>
            void BuildChamber()
            {
                // an optional painted room behind everything ("pack/chamber"); the page shows through without one
                var room = ArtSlots.Texture("pack/chamber");
                if (room != null)
                {
                    var bg = UIKit.Rect("Room", chamberLayer).Fill().gameObject.AddComponent<RawImage>();
                    bg.texture = room;
                    bg.raycastTarget = false;
                }
                vignette = UIKit.Panel("Vignette", chamberLayer, new Color(0, 0, 0, 0), PackFx.Sprite("fx/vignette"));
                vignette.raycastTarget = false;
                vignette.rectTransform.Place(0, 0, 2400, 1500);
                fogA = Fog("FogA", 1.0f);
                fogB = Fog("FogB", 1.6f);
                var dice = new System.Random(Tag * 37 + 5);
                for (int k = 0; k < 22; k++)
                {
                    var d = PackFx.Light(UIKit.Panel("Dust", chamberLayer, new Color(1, 1, 1, 0), PackFx.Sprite("fx/dust")));
                    d.raycastTarget = false;
                    float sz = 4f + 6f * (float)dice.NextDouble();
                    d.rectTransform.sizeDelta = new Vector2(sz, sz);
                    dust.Add(d);
                }
                for (int k = 0; k < 6; k++)
                {
                    var e = PackFx.Light(UIKit.Panel("Ember", chamberLayer, new Color(1, 1, 1, 0), PackFx.Sprite("fx/ember")));
                    e.raycastTarget = false;
                    e.rectTransform.sizeDelta = new Vector2(7, 14);
                    embers.Add(e);
                }
            }

            RawImage Fog(string name, float scale)
            {
                var f = UIKit.Rect(name, chamberLayer);
                f.Place(0, -60, 2200, 900);
                var img = f.gameObject.AddComponent<RawImage>();
                img.texture = PackFx.Fog();
                img.raycastTarget = false;
                img.color = new Color(0.55f, 0.62f, 0.8f, 0f);
                img.uvRect = new Rect(0, 0, 1.3f * scale, 0.9f * scale);
                return img;
            }

            /// <summary>The light of the opening: rays behind the stack ("pack/burst"), a soft core, a ring that
            /// spreads out from the pack, a warm glow over the room, and the flare of the last card.</summary>
            void BuildLight()
            {
                warmth = PackFx.Light(UIKit.Panel("Warmth", raysLayer, new Color(1f, 0.7f, 0.4f, 0f), Skin.Sprite("glow")));
                warmth.raycastTarget = false;
                warmth.rectTransform.Place(HeroAt.x, HeroAt.y, 2000, 1400);
                rays = PackFx.Light(UIKit.Panel("Burst", raysLayer, new Color(1f, 0.84f, 0.5f, 0f), ArtSlots.Sprite("pack/burst") ?? RaySprite()));
                rays.raycastTarget = false;
                rays.rectTransform.Place(HeroAt.x, HeroAt.y + 200, 1500, 1500);
                core = PackFx.Light(UIKit.Panel("Core", raysLayer, new Color(1f, 0.9f, 0.62f, 0f), Skin.Sprite("glow")));
                core.raycastTarget = false;
                core.rectTransform.Place(HeroAt.x, HeroAt.y + 260, 760, 760);
                ring = PackFx.Light(UIKit.Panel("Ring", raysLayer, new Color(1f, 0.9f, 0.7f, 0f), PackFx.Sprite("fx/ring")));
                ring.raycastTarget = false;
                ring.rectTransform.Place(HeroAt.x, HeroAt.y + 260, 900, 900);
                flare = PackFx.Light(UIKit.Panel("Flare", glowLayer, new Color(1f, 0.95f, 0.8f, 0f), PackFx.Sprite("fx/flare")));
                flare.raycastTarget = false;
                flare.rectTransform.sizeDelta = CardSize * 1.7f;
            }

            /// <summary>Soft gold rays from the middle, drawn once.</summary>
            static Sprite RaySprite()
            {
                if (raySprite != null) return raySprite;
                const int s = 256;
                var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var dice = new System.Random(5);
                var spokes = new float[40];
                for (int i = 0; i < spokes.Length; i++) spokes[i] = 0.35f + 0.65f * (float)dice.NextDouble();
                for (int y = 0; y < s; y++)
                    for (int x = 0; x < s; x++)
                    {
                        float dx = (x + 0.5f) / s * 2f - 1f, dy = (y + 0.5f) / s * 2f - 1f;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = (Mathf.Atan2(dy, dx) / (2f * Mathf.PI) + 0.5f) * spokes.Length;
                        int i0 = (int)a % spokes.Length, i1 = (i0 + 1) % spokes.Length;
                        float f = a - Mathf.Floor(a);
                        float ray = Mathf.Pow(Mathf.Abs(Mathf.Cos(f * Mathf.PI)), 6f) * Mathf.Lerp(spokes[i0], spokes[i1], f < 0.5f ? 0f : 1f);
                        float fall = Mathf.Clamp01(1f - r);
                        float alpha = fall * fall * (0.25f + 0.75f * ray) + Mathf.Clamp01(1f - r * 3f) * 0.6f;
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(alpha)));
                    }
                tex.Apply();
                raySprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
                return raySprite;
            }

            /// <summary>Sparks: a few from the seam as it lights, more thrown up where the top splits.</summary>
            void BuildSparks()
            {
                var dice = new System.Random(Tag * 7919 + 17);
                Func<float> r = () => (float)dice.NextDouble();
                for (int i = 0; i < 20; i++)
                {
                    bool fromSeam = i < 5;
                    var s = new Spark
                    {
                        At = fromSeam ? -0.22f + 0.04f * i : 0.01f + 0.012f * (i - 5),      // seconds from the tear
                        Life = 0.7f + 0.6f * r(),
                    };
                    float top = HeroAt.y + 520f * HeroScale * 0.405f;
                    s.From = fromSeam ? new Vector2(-120f + 240f * (i / 4f), top) : new Vector2((r() - 0.5f) * 50f, top + 20f);
                    float ang = fromSeam ? Mathf.PI * (0.3f + 0.4f * r()) : Mathf.PI * (0.12f + 0.76f * r());
                    float sp = fromSeam ? 50f + 50f * r() : 160f + 260f * r();
                    s.Speed = new Vector2(Mathf.Cos(ang) * sp, Mathf.Sin(ang) * sp);
                    s.Img = PackFx.Light(UIKit.Panel("Spark", sparkLayer, new Color(1f, 0.8f, 0.45f, 0f), PackFx.Sprite("fx/spark")));
                    s.Img.raycastTarget = false;
                    float size = 12f + 14f * r();
                    s.Img.rectTransform.sizeDelta = new Vector2(size, size);
                    s.Img.gameObject.SetActive(false);
                    sparks.Add(s);
                }
            }

            /// <summary>The two lights that fly from the opened pack to the Wildcard Track wheels.</summary>
            void BuildOrbs()
            {
                orbU = PackFx.Light(UIKit.Panel("TrackOrbU", sparkLayer, new Color(1, 1, 1, 0), PackFx.Sprite("track/orb")));
                orbR = PackFx.Light(UIKit.Panel("TrackOrbR", sparkLayer, new Color(1, 1, 1, 0), PackFx.Sprite("track/orb")));
                foreach (var o in new[] { orbU, orbR })
                {
                    o.raycastTarget = false;
                    o.rectTransform.sizeDelta = new Vector2(46, 46);
                    o.gameObject.SetActive(false);
                }
            }

            // ------------------------------------------------------------------ the controls

            void SetAction(string name, string text, Action click, bool primary)
            {
                if (actionName == name) return;
                actionName = name;
                UIKit.Clear(buttons);
                if (name == null) return;
                var b = MenuKit.Btn(name, buttons, text, () => click(), 24, null, primary);
                b.GetComponent<RectTransform>().Place(790, -440, 280, 70);
                if (name == "Continue") ContinueSound(b, take != null);
            }

            /// <summary>Finishes the deal at once: no foil, light or sparks, every card in place, and every turn already
            /// on the clock finished. A recorded opening has already scheduled its seven automatic turns, so they end face
            /// up and only the rarest card waits face down; the other openings (quick, reduced motion, no recording) leave
            /// every card face down except one already clicked. The sounds still to come are cancelled. Pressing it again
            /// does nothing.</summary>
            void SkipToEnd()
            {
                if (step != Step.Opening) return;
                timeline = tearAt + Done;
                sounds.Cancel();
                HidePreview("Skip to end");
                Apply();
            }

            /// <summary>Finishes the deal if it is still going, then turns every card still face down, one after
            /// another from the left, and the rarest card last. Pressing it again does nothing more.</summary>
            void RevealAll()
            {
                if (step == Step.Opening) SkipToEnd();
                if (step != Step.Awaiting) return;
                float wait = 0f;
                foreach (var c in cards.Where(x => !x.Hidden && x.FlipAt < 0f).OrderBy(x => x.Target.x).ThenByDescending(x => x.Target.y))
                {
                    Flip(c, wait);
                    wait += RevealStagger;
                }
                if (!LastStarted) StartReveal(wait > 0f ? wait + 0.15f : 0f);
            }

            /// <summary>One card turns, after delay seconds: a click on it, or its place in Reveal all. A rare or
            /// mythic first rises and trembles for a beat in its light. A card turns only once.</summary>
            void Flip(Card c, float delay)
            {
                if (c == null || c.Hidden || c.FlipAt >= 0f || !c.Landed || (step != Step.Opening && step != Step.Awaiting)) return;
                float now = timeline - tearAt + delay;
                c.HoldFrom = now;
                c.FlipAt = now + (calm ? 0f : HoldFor[c.Tier]);
                float at = tearAt + c.FlipAt;
                sounds.Play("card_flip", at, 0.05f);
                string cue = RevealCue(c);
                if (cue != null) sounds.Play(cue, at + c.FlipLen / 2f);
                if (c.Wild != null) sounds.Play("wildcard_reveal", at + c.FlipLen / 2f + 0.05f);
                Apply();
            }

            /// <summary>The rarest card's own turn (a click on it, or last in Reveal all), after delay seconds.</summary>
            void StartReveal(float delay)
            {
                var last = cards.FirstOrDefault(c => c.Hidden);
                if (LastStarted || last == null || !last.Landed || (step != Step.Opening && step != Step.Awaiting)) return;
                revealAt = timeline + delay;
                float lift = LastLiftOf(last);
                if (finalTake >= 0 && !calm)
                {
                    // one continuous reveal: the turn, the flash (at the middle of the turn) and the trail
                    sounds.Play(Takes[finalTake].Path(FinalClip[finalTake]), revealAt);
                    Apply();
                    return;
                }
                if (last != null)
                {
                    string cue = RevealCue(last);
                    if (cue != null) sounds.Play(cue, revealAt + lift + Turn / 2f);
                    if (last.Wild != null) sounds.Play("wildcard_reveal", revealAt + lift + Turn / 2f + 0.05f);
                }
                sounds.Play("card_flip", revealAt + lift, 0.05f);
                Apply();
            }

            /// <summary>The cards lift, gather and sweep away to the collection, then the overlay closes.</summary>
            void Continue()
            {
                if (step != Step.Finished) return;
                step = Step.Leaving;
                leaveAt = timeline;
                HidePreview("Continue");
                menu.tip.Hide();
                SetAction(null, null, null, false);
                if (take != null) ReturnSound();        // the recorded return to the strip carries the sweep
                else sounds.Play("card_collect", timeline);
                sounds.Ambience("ambient_chamber", false);
                Apply();
            }

            /// <summary>The overlay is going (Continue, Esc, a failed pack): nothing of it may linger.</summary>
            public void Close()
            {
                if (closed) return;
                closed = true;
                sounds.Cancel();
                sounds.Ambience("ambient_chamber", false);
                HidePreview("the opening closed");
                if (wrap != null) { wrap.Dispose(); wrap = null; }
            }

            // ------------------------------------------------------------------ each frame

            void Update()
            {
                if (closed) return;
                float dt = Time.unscaledDeltaTime;
                real += dt;
                timeline += dt * speed;
                sounds.Update(timeline);
                if (step == Step.Waiting && calm)
                {
                    // still waiting for the engine: a spinner where the pack will open, after a moment
                    float a = Mathf.Clamp01((timeline - SpinnerAfter) / 0.2f);
                    spinner.color = new Color(1f, 0.86f, 0.55f, 0.9f * a);
                    spinner.rectTransform.localEulerAngles = new Vector3(0, 0, -real * 300f);
                }
                Apply();
            }

            /// <summary>Puts everything where the clock says.</summary>
            void Apply()
            {
                if (closed || gone) return;
                float t = timeline;
                if (step == Step.Waiting) tearAt = Mathf.Max(NominalTear, t + Prep + 0.03f);   // the tear waits for the cards
                float u = t - tearAt;
                float intro = calm ? (replyT < 0f ? 0f : Mathf.Clamp01((t - replyT) / Calm)) : Ease(t / LiftEnd);
                float leave = step == Step.Leaving ? Mathf.Clamp01((t - leaveAt) / (calm ? 0.2f : LeaveStagger * 7f + LeaveLen)) : 0f;

                // the page: neighbours turn edge-on and fade, the controls fade, the scene dims (more for a mythic's
                // last turn, less as the cards leave)
                if (veil != null) veil.color = new Color(0.01f, 0.01f, 0.04f, (0.38f * intro + 0.3f * Spotlight()) * (1f - leave));
                for (int i = 0; i < neighbours.Count; i++)
                {
                    var nb = neighbours[i];
                    if (nb == null) continue;
                    float sideSign = nb.anchoredPosition.x < 0 ? 1f : -1f;
                    nb.localEulerAngles = new Vector3(0f, calm ? 0f : sideSign * 85f * intro, 0f);
                    neighbourFades[i].alpha = 1f - intro;
                }
                foreach (var c in controls) if (c != null) c.alpha = 1f - intro;
                // the opened product takes the plate's place as it fades; reduced motion: there from the first dealt frame
                if (headingFade != null) headingFade.alpha = (calm ? (step != Step.Waiting ? 1f : 0f) : intro) * (1f - leave);

                if (!calm && step == Step.Waiting)
                {
                    // spinner only when the engine is slow, over the waiting pack
                    float a = Mathf.Clamp01((t - NominalTear - SpinnerAfter) / 0.2f);
                    spinner.color = new Color(1f, 0.86f, 0.55f, 0.9f * a);
                    spinner.rectTransform.localEulerAngles = new Vector3(0, 0, -real * 300f);
                }
                if (calm) cardsFade.alpha = intro * (1f - leave);
                ApplyChamber(t, u, intro, leave);
                if (!calm) ApplyFoil(t, u);
                if (step != Step.Waiting)
                {
                    ApplyCards(calm ? Done : u, leave);
                    ApplyReveal();
                    ApplyTrack(calm ? Done : u);
                }
                ApplyHover();

                if (step == Step.Opening && cards.All(c => c.Landed) && (!calm || intro >= 1f))
                {
                    step = Step.Awaiting;
                    SetAction("RevealAll", "Reveal all", RevealAll, true);
                }
                if (step == Step.Awaiting && (lastDone || !cards.Any(c => c.Hidden)) && cards.All(c => c.Hidden || c.Turned))
                {
                    step = Step.Finished;
                    SetAction("Continue", "Continue", Continue, true);
                }
                if (step == Step.Leaving && leave >= 1f)
                {
                    gone = true;
                    if (take == null) BackToPacksSound();     // Continue's sweep is over: back at the strip
                    if (menu.layers.Top == layer) menu.layers.Pop();
                }
            }

            // ---- the chamber

            void ApplyChamber(float t, float u, float intro, float leave)
            {
                if (calm || vignette == null) return;
                float on = intro * (1f - leave);
                chamberFade.alpha = 1f;
                vignette.color = new Color(0f, 0f, 0.02f, 0.75f * on);
                // two layers of fog drifting at different speeds, a little brighter while the light is out
                float lit = u > 0f ? Bump(u, 0f, RaysPeak, 1.2f) : 0f;
                fogA.uvRect = new Rect(real * 0.012f, real * 0.004f, fogA.uvRect.width, fogA.uvRect.height);
                fogB.uvRect = new Rect(-real * 0.02f + 0.37f, 0.21f - real * 0.006f, fogB.uvRect.width, fogB.uvRect.height);
                fogA.color = new Color(0.55f, 0.62f, 0.8f, (0.16f + 0.08f * lit) * on);
                fogB.color = new Color(0.6f, 0.58f, 0.75f, (0.10f + 0.06f * lit) * on);
                // dust drifting through the light; it scatters a little when the pack opens
                for (int k = 0; k < dust.Count; k++)
                {
                    float seed = Mathf.Repeat(k * 0.6180339f, 1f), seed2 = Mathf.Repeat(k * 0.4142135f + 0.3f, 1f);
                    float loop = Mathf.Repeat(real * (0.018f + 0.02f * seed2) + seed, 1f);
                    float x = Mathf.Lerp(-900f, 900f, Mathf.Repeat(seed + loop * 0.35f, 1f)) + Mathf.Sin(real * 0.7f + k) * 30f;
                    float y = Mathf.Lerp(-480f, 480f, Mathf.Repeat(seed2 + loop, 1f));
                    var away = new Vector2(x, y) - HeroAt;
                    float push = lit * 60f / (1f + away.magnitude / 300f);
                    dust[k].rectTransform.anchoredPosition = new Vector2(x, y) + (away.sqrMagnitude > 1f ? away.normalized * push : Vector2.zero);
                    float twinkle = 0.5f + 0.5f * Mathf.Sin(real * (1.3f + seed) + k * 2.1f);
                    dust[k].color = new Color(1f, 0.92f, 0.8f, (0.12f + 0.22f * twinkle + 0.3f * lit) * on * Mathf.Sin(Mathf.Repeat(seed2 + loop, 1f) * Mathf.PI));
                }
                // an ember now and then: each rises on its own slow cycle, seen for part of it
                for (int k = 0; k < embers.Count; k++)
                {
                    float period = 5.5f + 1.7f * k, phase = Mathf.Repeat(real / period + k * 0.37f, 1f);
                    bool seen = phase < 0.45f;
                    float p = phase / 0.45f;
                    float x = -700f + 1400f * Mathf.Repeat(k * 0.29f + Mathf.Floor(real / period) * 0.53f, 1f) + Mathf.Sin(real * 1.4f + k) * 18f;
                    embers[k].rectTransform.anchoredPosition = new Vector2(x, -520f + 700f * p);
                    embers[k].color = new Color(1f, 0.55f, 0.2f, seen ? 0.7f * Mathf.Sin(p * Mathf.PI) * on : 0f);
                }
            }

            // ---- the pouch

            PouchPose PouchAt(float t)
            {
                float u = t - tearAt;
                // lift: up out of its place first, then over to the middle, growing as it comes closer, turning
                // square to the eye; it moves with acceleration and deceleration
                float e = Ease(t / LiftEnd);
                var mid = (heroFrom + HeroAt) * 0.5f + new Vector2(0f, 60f);
                var center = (1f - e) * (1f - e) * heroFrom + 2f * (1f - e) * e * mid + e * e * HeroAt;
                float scale = Mathf.Lerp(heroFromScale, HeroScale, e);
                float yaw = Mathf.Lerp(heroTilt.y, 0f, e), roll = 0f;
                // waiting: it floats gently in the middle
                float held = Mathf.Max(0f, t - LiftEnd);
                center.y += 3f * Mathf.Sin(held * Mathf.PI * 2f / 3.6f) * Mathf.Clamp01(held / 0.4f) * (u < 0f ? 1f : 0f);
                // anticipation: it compresses and swells as if pushed from inside, trembles, the seam lights
                float prep = (t - (tearAt - Prep)) / Prep;     // 0..1 over the last 0.37 s before the tear
                float press = u < 0f ? Bump(prep, 0f, 0.55f, 1.05f) : 0f;
                float tremble = u < 0f ? Mathf.Clamp01((prep - 0.3f) / 0.5f) : 0f;
                roll += Mathf.Sin(t * 58f) * 1.5f * tremble * (1f - 0.4f * press);
                var p = new PouchPose
                {
                    Center = center,
                    Scale = scale,
                    Yaw = yaw,
                    Roll = roll,
                    Squash = 0.02f * press,
                    Stretch = 0.03f * press,
                    Swell = 0.6f * press + 0.25f * tremble * (u < 0f ? 1f : 0f),
                    Seam = u < 0f ? Ease((prep - 0.4f) / 0.5f) : Mathf.Clamp01(1f - u / 0.08f),
                    Tear = Mathf.SmoothStep(0f, 1f, u / TearLen),
                    Backlight = u < 0f ? 0.5f * Ease((prep - 0.5f) / 0.5f) : 0.9f * Mathf.Clamp01(1f - u / 0.6f),
                    Alpha = 1f,
                    ShowBack = true,
                };
                // light travels across the foil: as it arrives, and again as it tilts toward the light
                float g = (t - (tearAt - GlintLead)) / 0.35f;
                p.GlintAt = Mathf.Lerp(-0.15f, 1.15f, g);
                p.Glint = g > 0f && g < 1f ? Mathf.Sin(g * Mathf.PI) : 0f;
                float sh = t / 0.9f;
                p.SheenAt = Mathf.Lerp(-0.6f, 1.6f, sh);
                p.Sheen = sh > 0f && sh < 1f ? Mathf.Sin(sh * Mathf.PI) : 0.25f * Bump(prep, 0.2f, 0.7f, 1.0f);
                float ru = take != null ? u - EjectFrom + 0.03f : u;     // recorded: the recoil comes with the release
                if (ru > 0f)
                {
                    // the release: it recoils downward as the cards burst upward, then settles
                    p.Center.y -= 30f * Bump(ru, 0f, 0.06f, RecoilEnd);
                    p.Roll += 2.5f * Mathf.Sin(ru * 30f) * Mathf.Clamp01(1f - ru / RecoilEnd);
                }
                if (u > WrapFallFrom)
                {
                    // the empty wrapper stays a moment under the cards, then falls away, fading, turning a little
                    float d = u - WrapFallFrom;
                    p.Center.y -= 0.5f * 5200f * d * d;
                    p.Roll -= 18f * d;
                    p.Alpha = Mathf.Clamp01(1f - (u - WrapFadeFrom) / (WrapGone - WrapFadeFrom));
                }
                return p;
            }

            void ApplyFoil(float t, float u)
            {
                if (wrap != null)
                {
                    if (u >= WrapGone) { wrap.Dispose(); wrap = null; }
                    else wrap.Show(PouchAt(t));
                }
                // the soft shadow under the pouch spreads as it lifts toward the eye, and goes with the wrapper
                if (pouchShadow != null)
                {
                    var pose = PouchAt(Mathf.Min(t, tearAt + WrapGone));
                    float on = u >= WrapGone ? 0f : Ease(t / LiftEnd) * Mathf.Clamp01(1f - (u - WrapFallFrom) / 0.2f);
                    pouchShadow.gameObject.SetActive(on > 0f);
                    pouchShadow.rectTransform.anchoredPosition = new Vector2(pose.Center.x + 18f, HeroAt.y - 520f * HeroScale * 0.5f - 24f);
                    pouchShadow.rectTransform.sizeDelta = new Vector2(380f * pose.Scale / HeroScale, 80f);
                    pouchShadow.color = new Color(0f, 0f, 0f, 0.55f * on);
                }
                // light from inside: it builds with the seam, bursts as the top splits, spreads out as a ring and
                // warms the room for a moment, then fades away
                if (rays != null)
                {
                    float a = u < -0.2f ? 0f : u < 0f ? 0.3f * (u + 0.2f) / 0.2f : u < RaysPeak ? Mathf.Lerp(0.3f, 1f, u / RaysPeak)
                        : Mathf.Clamp01(1f - (u - RaysPeak) / RaysFade);
                    rays.color = new Color(1f, 0.84f, 0.5f, 0.85f * a);
                    float shrink = u < RaysPeak ? 1.15f : Mathf.Lerp(1.15f, 0.8f, (u - RaysPeak) / RaysFade);
                    rays.rectTransform.localScale = Vector3.one * shrink;
                    rays.rectTransform.localEulerAngles = new Vector3(0, 0, t * 10f);
                    core.color = new Color(1f, 0.9f, 0.62f, 0.9f * Bump(u, -0.05f, RaysPeak, RaysPeak + RaysFade));
                    float rr = u / RingLen;
                    ring.gameObject.SetActive(rr > 0f && rr < 1f);
                    ring.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.2f, 1.7f, Throw(rr));
                    ring.color = new Color(1f, 0.9f, 0.7f, 0.6f * (1f - rr));
                    warmth.color = new Color(1f, 0.7f, 0.4f, 0.22f * Bump(u, -0.1f, 0.12f, 1.2f));
                    bool lit = a > 0f || core.color.a > 0f;
                    rays.gameObject.SetActive(lit);
                    core.gameObject.SetActive(lit);
                    warmth.gameObject.SetActive(warmth.color.a > 0f);
                }
                foreach (var s in sparks)
                {
                    float age = u - s.At;
                    bool on = age >= 0f && age < s.Life;
                    s.Img.gameObject.SetActive(on);
                    if (!on) continue;
                    var p = s.From + s.Speed * age + new Vector2(0f, -90f) * (age * age);
                    s.Img.rectTransform.anchoredPosition = p;
                    s.Img.color = new Color(1f, 0.82f, 0.5f, 0.95f * (1f - age / s.Life));
                }
            }

            // ---- the cards

            /// <summary>Where a card sits in the stack once it has burst out of the pack: the stack fans a little,
            /// the cards a few pixels apart.</summary>
            Vector2 StackRest(Card c)
            {
                float k = c.Order - (cards.Count > 0 ? cards.Count : CardsPerPack - 1) / 2f;
                return HeroAt + new Vector2(k * 3f, 250f - c.Order * 1.5f);
            }

            /// <summary>The stack's pose at u for one card: inside the pouch, bursting out, then waiting to fly.</summary>
            void StackPose(Card c, float u, out Vector2 pos, out float rot, out float scale)
            {
                var rest = StackRest(c);
                var inside = HeroAt + new Vector2(0f, -40f - c.Order * 1.5f);
                float e = (u - EjectFrom) / (EjectTo - EjectFrom);
                float fly = Throw(e);
                pos = Vector2.LerpUnclamped(inside, rest, fly);
                // the cards separate as they leave: each a little rotation of its own, growing as they rise
                float spread = Ease((e - 0.4f) / 0.6f);
                float k = c.Order - (cards.Count - 1) / 2f;
                rot = k * 0.7f * spread;
                scale = 0.8f;
                if (e >= 1f) pos += new Vector2(0f, 4f * Mathf.Sin((u - EjectTo) * 6f) * Mathf.Exp(-(u - EjectTo) * 4f));
            }

            void ApplyCards(float u, float leave)
            {
                bool inPlay = calm || u >= 0f;
                foreach (var c in cards)
                {
                    bool show = inPlay && !(step == Step.Leaving && leave >= 1f);
                    if (c.Holder.gameObject.activeSelf != show) c.Holder.gameObject.SetActive(show);
                    Vector2 pos;
                    float rot, scale, height;
                    if (calm)
                    {
                        pos = c.Target;
                        rot = 0f;
                        scale = 1f;
                        height = 0f;
                        c.Landed = true;
                    }
                    else if (u < c.LaunchAt)
                    {
                        StackPose(c, u, out pos, out rot, out scale);
                        height = 1f;
                        c.Landed = false;
                    }
                    else
                    {
                        // a curved path to just past its place, fast out of the stack and slowing as it arrives;
                        // it leans as it flies and straightens, grows to full size, then settles back
                        Vector2 from;
                        float fromRot, fromScale;
                        StackPose(c, c.LaunchAt, out from, out fromRot, out fromScale);
                        float x = (u - c.LaunchAt) / c.TravelLen, p = Throw(x);
                        var to = c.Target + c.Overshoot;
                        var ctrl = (from + to) * 0.5f + c.Bend;
                        pos = (1f - p) * (1f - p) * from + 2f * (1f - p) * p * ctrl + p * p * to;
                        rot = Mathf.Lerp(fromRot + c.StartTilt, 0f, Ease(x)) + c.StartTilt * 0.15f * Mathf.Sin(Mathf.Clamp01(x) * Mathf.PI);
                        scale = Mathf.Lerp(fromScale, 1.03f, p);
                        height = 1f - p;
                        if (x >= 1f)
                        {
                            float s = Ease((u - c.LaunchAt - c.TravelLen) / Settle);
                            pos = Vector2.Lerp(to, c.Target, s);
                            scale = Mathf.Lerp(1.03f, 1f, s);
                            rot = 0f;
                            height = 0f;
                        }
                        c.Landed = u >= c.LandAt;
                    }
                    // the turns run on the opening's clock even with reduced motion (whose cards otherwise sit still)
                    float fu = timeline - tearAt;
                    // a clicked rare or mythic: it rises a little and trembles harder as its turn comes
                    float rise = 0f;
                    if (!calm && c.Special && !c.Hidden && c.Landed && c.FlipAt >= 0f && fu >= c.HoldFrom)
                    {
                        float wait = Mathf.Clamp01((fu - c.HoldFrom) / Mathf.Max(0.01f, c.FlipAt - c.HoldFrom));
                        float after = fu - c.FlipAt - c.FlipLen;
                        rise = fu < c.FlipAt ? Ease(wait) : after < 0f ? 1f : 1f - Ease(after / Settle);
                        if (fu < c.FlipAt) rot += Mathf.Sin(fu * 44f + c.Index) * (c.Tier == 3 ? 2.2f : 1.1f) * wait * wait;
                        pos += new Vector2(0f, 10f * rise);
                    }
                    // the turn itself: a lift while it turns, the side switching exactly edge-on
                    if (c.FlipAt >= 0f)
                    {
                        float f = (fu - c.FlipAt) / (calm ? CalmTurn : c.FlipLen);
                        TurnTo(c, f);
                        float lift = calm ? 0f : Mathf.Sin(Mathf.Clamp01(f) * Mathf.PI);
                        scale *= 1f + 0.05f * lift;
                        pos += new Vector2(0f, 12f * lift);
                        height = Mathf.Max(height, 0.5f * lift);
                    }
                    else if (!c.Hidden || !LastStarted) TurnTo(c, 0f);
                    // hover: the card rises above its neighbours, grows a little and its shadow softens
                    float hv = PackFx.Ease(c.HoverAmt);
                    if (!calm)
                    {
                        pos += new Vector2(0f, 12f * hv);
                        scale *= 1f + 0.06f * hv;
                        height = Mathf.Max(height, 0.55f * hv);
                    }
                    // leaving: lift, then gather and sweep off toward the collection, one after another
                    if (step == Step.Leaving && !calm)
                    {
                        float l = (timeline - leaveAt - c.Index * LeaveStagger) / LeaveLen;
                        float up = Ease(l / 0.25f), go = Ease((l - 0.25f) / 0.75f);
                        var goal = SweepGoal();
                        pos = Vector2.Lerp(pos + new Vector2(0f, 14f * up), goal + new Vector2(c.Index * 6f, -c.Index * 4f), go);
                        scale *= Mathf.Lerp(1f + 0.05f * up, 0.3f, go);
                        rot += (c.Target.x < 0f ? 8f : -8f) * go;
                        height = Mathf.Max(height, up * (1f - go));
                        c.HolderFade.alpha = 1f - Ease((l - 0.6f) / 0.4f);
                    }
                    else if (step == Step.Leaving) c.HolderFade.alpha = 1f - leave;
                    else c.HolderFade.alpha = 1f;
                    if (!(c.Hidden && LastActive) || step == Step.Leaving)
                    {
                        c.Holder.anchoredPosition = pos;
                        c.Holder.localScale = Vector3.one * scale;
                    }
                    if (!(c.Hidden && LastActive)) c.Holder.localEulerAngles = new Vector3(0f, 0f, rot);
                    c.Height = height;
                    ApplyCardDress(c, u, leave);
                }
            }

            /// <summary>Where the cards sweep to when they leave: the Decks button (the collection), else up and left.</summary>
            Vector2 SweepGoal()
            {
                var nav = menu.layer != null ? FindDeep(menu.layer, "NavDecks") : null;
                if (nav != null) return cardsLayer.InverseTransformPoint(nav.position);
                return new Vector2(-760f, 620f);
            }

            static Transform FindDeep(Transform t, string name)
            {
                if (t.name == name) return t;
                foreach (Transform k in t) { var f = FindDeep(k, name); if (f != null) return f; }
                return null;
            }

            /// <summary>The card's shadow, glow, rim and turn light, following the card.</summary>
            void ApplyCardDress(Card c, float u, float leave)
            {
                bool shown = c.Holder.gameObject.activeSelf;
                float fade = c.HolderFade.alpha * (shown ? 1f : 0f);
                // contact shadow: tight and dark on the table, larger, softer and further off as the card rises
                float h = c.Height;
                c.Shadow.rectTransform.anchoredPosition = c.Holder.anchoredPosition + new Vector2(4f + 14f * h, -6f - 26f * h);
                c.Shadow.rectTransform.localScale = new Vector3(c.Holder.localScale.x * c.Body.localScale.x * (1f + 0.12f * h), c.Holder.localScale.y * (1f + 0.12f * h), 1f);
                c.Shadow.rectTransform.localEulerAngles = c.Holder.localEulerAngles;
                c.Shadow.color = new Color(0f, 0f, 0f, (0.55f - 0.3f * h) * fade * (u < EjectTo && !calm ? Mathf.Clamp01((u - EjectFrom) / 0.1f) : 1f));
                // the glow behind: the rarity's light round a face-down card once it lands (the hidden one, and a
                // rare or mythic waiting for its turn), then a softer pulse behind a turned rare or mythic
                float glow = 0f, pulse = Mathf.Sin(real * 2.6f + c.Index);
                if (c.Hidden && !lastDone) glow = c.Landed ? 0.75f + 0.2f * Mathf.Sin(real * 3f) : 0f;
                else if (c.Special && !c.Turned) glow = c.Landed ? Mathf.Clamp01((u - c.LandAt) / 0.2f) * (0.7f + 0.2f * pulse) : 0f;
                else if (c.Turned && c.Special) glow = calm ? 0.55f : (c.Tier == 3 ? 0.62f : 0.5f) + 0.1f * pulse;
                glow *= 1f - leave;
                var gc = c.Light;
                c.Glow.rectTransform.anchoredPosition = c.Holder.anchoredPosition;
                c.Glow.rectTransform.localEulerAngles = c.Holder.localEulerAngles;
                c.Glow.rectTransform.localScale = c.Holder.localScale;
                c.Glow.color = new Color(gc.r, gc.g, gc.b, glow * (shown ? 1f : 0f));
                // the rim: the same light hugging the edge; under the cursor a soft highlight even on a plain card
                float rim = Mathf.Max(Mathf.Clamp01(glow * 1.1f), 0.45f * PackFx.Ease(c.HoverAmt));
                c.Halo.rectTransform.anchoredPosition = c.Holder.anchoredPosition;
                c.Halo.rectTransform.localEulerAngles = c.Holder.localEulerAngles;
                c.Halo.rectTransform.localScale = Vector3.Scale(c.Holder.localScale, new Vector3(c.Body.localScale.x, 1f, 1f));   // narrows with the turn
                var hc = glow > 0f ? gc : new Color(1f, 0.95f, 0.85f);
                c.Halo.color = new Color(Mathf.Lerp(hc.r, 1f, 0.2f), Mathf.Lerp(hc.g, 1f, 0.2f), Mathf.Lerp(hc.b, 1f, 0.2f), rim * fade);
                if (c.Sheen != null)
                {
                    float sweep = Mathf.Repeat(real / 2.6f + c.Index * 0.21f, 1f);
                    c.Sheen.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-1.1f, 1.1f, sweep) * CardSize.x, 0f);
                    c.Sheen.color = new Color(1f, 1f, 1f, calm ? 0.25f : 0.5f);
                }
                ApplyCardLight(c, TurnAge(c, u), leave);
            }

            /// <summary>The 3D turn: f 0 shows the back, 1 the face. The body narrows by the cosine, each side's
            /// graphics get the perspective of the turn, the face appears exactly when the card is edge-on, the thin
            /// edge shows at that moment and a highlight travels across (calm: a crossfade).</summary>
            void TurnTo(Card c, float f)
            {
                f = Mathf.Clamp01(f);
                float angle = calm ? (f >= 0.5f ? 180f : 0f) : 180f * Ease(f);
                bool faceUp = angle >= 90f;
                if (c.Back.activeSelf == faceUp) c.Back.SetActive(!faceUp);
                if (c.Face.activeSelf != faceUp) c.Face.SetActive(faceUp);
                float cos = Mathf.Cos(angle * Mathf.Deg2Rad), sin = Mathf.Sin(angle * Mathf.Deg2Rad);
                if (calm)
                {
                    c.Body.localScale = Vector3.one;
                    c.BodyFade.alpha = Mathf.Abs(1f - 2f * f) * 0.7f + 0.3f;
                }
                else
                {
                    c.Body.localScale = new Vector3(Mathf.Max(0.02f, Mathf.Abs(cos)), 1f, 1f);
                    CardPerspective.Set(faceUp ? c.FaceSides : c.BackSides, faceUp ? angle - 180f : angle);
                }
                bool edge = !calm && Mathf.Abs(cos) < 0.3f && f > 0f && f < 1f;
                if (c.Edge.gameObject.activeSelf != edge) c.Edge.gameObject.SetActive(edge);
                if (edge) c.Edge.sizeDelta = new Vector2(Mathf.Max(1.5f, 6f * sin * (1f - Mathf.Abs(cos) / 0.3f)), CardSize.y * (1f + 0.04f * sin));
                bool sheen = !calm && f > 0f && f < 1f;
                if (c.FlipSheen.gameObject.activeSelf != sheen && (sheen || c.Wild == null)) c.FlipSheen.gameObject.SetActive(sheen);
                if (sheen)
                {
                    c.FlipSheen.uvRect = new Rect(Mathf.Lerp(0.9f, -0.9f, angle / 180f), 0f, 1f, 1f);
                    c.FlipSheen.color = new Color(1f, 1f, 1f, 0.85f * sin);
                }
                c.Angle = angle;
                if (f >= 1f) { c.Turned = true; c.Body.localScale = Vector3.one; c.BodyFade.alpha = 1f; }
                else if (f <= 0f) { c.Turned = false; if (!calm) c.Body.localScale = Vector3.one; }
            }

            /// <summary>Seconds since the middle of this card's turn (negative before it), from the same clock as
            /// everything else, so Skip to end leaves only the lasting light.</summary>
            float TurnAge(Card c, float u)
            {
                if (calm) return float.NegativeInfinity;
                if (c.Hidden)
                    return LastStarted ? timeline - revealAt - LastLiftOf(c) - Turn / 2f : float.NegativeInfinity;
                return c.FlipAt >= 0f ? u - c.FlipAt - c.FlipLen / 2f : float.NegativeInfinity;
            }

            /// <summary>The last card's lift before its turn. Recorded: so the middle of the turn (the flare) lands on
            /// the recording's flash.</summary>
            float LastLiftOf(Card c)
            {
                if (calm) return Lift;
                if (finalTake >= 0) return Mathf.Max(0.05f, Takes[finalTake].Flash - Turn / 2f);
                return LastLift[c.Tier];
            }

            /// <summary>How much the table dims for a mythic's last turn: in with its lift, out after the flash.</summary>
            float Spotlight()
            {
                if (calm || !LastStarted) return 0f;
                var c = cards.FirstOrDefault(x => x.Hidden);
                if (c == null || c.Tier < 3) return 0f;
                float r = timeline - revealAt, mid = LastLiftOf(c) + Turn / 2f;
                return Bump(r, 0f, mid, mid + 0.7f);
            }

            /// <summary>The flash, rays, sparks, motes (and a wildcard's lotus) of one card, at age seconds after the
            /// middle of its turn; they dissipate as the cards leave.</summary>
            void ApplyCardLight(Card c, float age, float leave)
            {
                var gc = c.Light;
                var at = c.Holder.anchoredPosition;
                bool shown = c.Holder.gameObject.activeSelf;
                float stayOn = 1f - leave;
                if (c.Lotus != null)
                {
                    // the lotus lights up with the turn and fades; a reflection passes over the frame
                    float l = age > -0.05f ? Bump(age, -0.05f, 0.15f, 0.9f) : 0f;
                    c.Lotus.color = new Color(Mathf.Lerp(1f, gc.r, 0.4f), Mathf.Lerp(1f, gc.g, 0.4f), Mathf.Lerp(1f, gc.b, 0.4f), 0.9f * l * stayOn);
                    float pass = (age - 0.1f) / 0.6f;
                    bool passing = pass > 0f && pass < 1f && c.Turned;
                    if (passing)
                    {
                        if (!c.FlipSheen.gameObject.activeSelf) c.FlipSheen.gameObject.SetActive(true);
                        c.FlipSheen.uvRect = new Rect(Mathf.Lerp(0.9f, -0.9f, pass), 0f, 1f, 1f);
                        c.FlipSheen.color = new Color(1f, 1f, 1f, 0.7f * Mathf.Sin(pass * Mathf.PI));
                    }
                    else if (c.Turned && c.FlipSheen.gameObject.activeSelf) c.FlipSheen.gameObject.SetActive(false);
                }
                if (c.Flash == null) return;
                // the flash: white at the edge-on moment, cooling to the rarity's colour as it spreads, behind the card
                float f = shown ? Mathf.Clamp01(1f - Mathf.Abs(age) / FlashLife) : 0f;
                if (c.Tier == 1) f *= 0.5f;
                c.Flash.gameObject.SetActive(f > 0f);
                if (f > 0f)
                {
                    float k = Mathf.Clamp01(age / FlashLife);
                    c.Flash.rectTransform.anchoredPosition = at;
                    c.Flash.rectTransform.localScale = Vector3.one * (0.85f + 0.6f * Mathf.Clamp01((age + FlashLife) / (2f * FlashLife)));
                    c.Flash.color = Color.Lerp(new Color(1f, 0.98f, 0.92f, f), new Color(gc.r, gc.g, gc.b, f), k);
                }
                // motes: once it has turned, small lights keep rising round it (embers for a mythic), drifting on
                float stay = shown && age > 0f ? Mathf.Clamp01((age - 0.25f) / 0.6f) * stayOn : 0f;
                for (int k = 0; k < c.Motes.Count; k++)
                {
                    var m = c.Motes[k];
                    m.gameObject.SetActive(stay > 0f);
                    if (stay <= 0f) continue;
                    float n = c.Motes.Count, seed = Mathf.Repeat(k * 0.618f + c.Index * 0.137f, 1f);
                    float rate = c.Tier == 3 ? 0.24f : 0.16f;
                    float loop = Mathf.Repeat(real * (rate + 0.05f * seed) + k / n, 1f);
                    float side = (seed - 0.5f) * (CardSize.x + 150f);
                    float x = side + Mathf.Sign(side) * 40f + Mathf.Sin(real * 1.3f + k) * 10f;
                    m.rectTransform.anchoredPosition = at + new Vector2(x, -CardSize.y * 0.45f + loop * MoteRise);
                    float flicker = c.Tier == 3 ? 0.75f + 0.25f * Mathf.Sin(real * 17f + k * 3f) : 1f;
                    float a = (c.Tier == 1 ? 0.45f : 0.7f) * Mathf.Sin(loop * Mathf.PI) * flicker;
                    m.color = new Color(Mathf.Lerp(1f, gc.r, 0.6f), Mathf.Lerp(1f, gc.g, 0.6f), Mathf.Lerp(1f, gc.b, 0.6f), stay * a);
                }
                if (c.Burst == null) return;
                // rays: they burst open with the turn, then a mythic keeps a faint slow crown
                float burst = age < 0f ? 0f : age < 0.12f ? age / 0.12f : Mathf.Clamp01(1f - (age - 0.12f) / BurstLife);
                float crown = c.Tier == 3 && age > 0f ? 0.22f + 0.06f * Mathf.Sin(real * 1.7f) : 0f;
                float rays = shown ? Mathf.Max(burst * (c.Tier == 3 ? 1f : 0.9f), crown) * stayOn : 0f;
                c.Burst.gameObject.SetActive(rays > 0f);
                if (rays > 0f)
                {
                    c.Burst.rectTransform.anchoredPosition = at;
                    c.Burst.rectTransform.localScale = Vector3.one * (0.75f + 0.3f * Ease(age / 0.5f));
                    c.Burst.rectTransform.localEulerAngles = new Vector3(0f, 0f, real * (c.Tier == 3 ? 9f : 14f) + c.Index * 20f);
                    c.Burst.color = new Color(gc.r, gc.g, gc.b, rays);
                }
                // sparks: a ring thrown out from the card's edge, falling a little as they fade
                for (int k = 0; k < c.Bits.Count; k++)
                {
                    float life = 0.75f + 0.04f * (k % 7);
                    bool on = shown && age >= 0f && age < life;
                    var b = c.Bits[k];
                    b.gameObject.SetActive(on);
                    if (!on) continue;
                    var v = c.BitSpeed[k];
                    var edge = v.normalized;
                    var p = at + new Vector2(edge.x * CardSize.x * 0.55f, edge.y * CardSize.y * 0.55f) + v * age * (1f - 0.35f * age) + new Vector2(0f, -160f * age * age);
                    b.rectTransform.anchoredPosition = p;
                    float a = 1f - age / life;
                    b.color = new Color(Mathf.Lerp(1f, gc.r, 0.5f), Mathf.Lerp(0.95f, gc.g, 0.6f), Mathf.Lerp(0.85f, gc.b, 0.6f), a);
                }
            }

            /// <summary>The last card: a lift (longer and trembling for a rare or mythic), the 3D turn with a flare
            /// at its middle, and settling back.</summary>
            void ApplyReveal()
            {
                if (!LastActive) return;
                var c = cards.FirstOrDefault(x => x.Hidden);
                float r = timeline - revealAt;
                float end;
                if (c == null) end = 0f;
                else if (calm)
                {
                    end = CalmTurn;
                    TurnTo(c, r / CalmTurn);
                    c.Holder.anchoredPosition = c.Target;
                }
                else
                {
                    float lift = LastLiftOf(c);
                    end = lift + Turn + SettleLast;
                    float l = r < lift ? Ease(r / lift) : r < lift + Turn ? 1f : 1f - Ease((r - lift - Turn) / SettleLast);
                    float grand = c.Tier >= 2 ? 1f : 0f;       // a rare or mythic rises higher and trembles before it turns
                    c.Holder.localScale = Vector3.one * (1f + (0.07f + 0.05f * grand) * l);
                    c.Holder.anchoredPosition = c.Target + new Vector2(0f, (14f + 14f * grand) * l);
                    c.Height = 0.7f * l;
                    float shake = r < lift ? (c.Tier == 3 ? 3f : c.Tier == 2 ? 1.6f : 0f) * (r / lift) * (r / lift) : 0f;
                    c.Holder.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(r * 46f) * shake);
                    TurnTo(c, (r - lift) / Turn);
                    if (flare != null)
                    {
                        float mid = lift + Turn / 2f;
                        float a = Mathf.Clamp01(1f - Mathf.Abs(r - mid) / 0.16f);
                        flare.gameObject.SetActive(a > 0f);
                        flare.rectTransform.anchoredPosition = c.Holder.anchoredPosition;
                        flare.rectTransform.localScale = Vector3.one * (0.8f + 0.5f * a);
                        var fc = Color.Lerp(new Color(1f, 0.95f, 0.8f), c.Light, c.Tier == 3 ? 0.45f : 0f);
                        flare.color = new Color(fc.r, fc.g, fc.b, a);
                    }
                }
                if (r < end) return;
                if (c != null)
                {
                    TurnTo(c, 1f);
                    c.Holder.localScale = Vector3.one;
                    c.Holder.localEulerAngles = Vector3.zero;
                    c.Holder.anchoredPosition = c.Target;
                }
                if (flare != null) flare.gameObject.SetActive(false);
                lastDone = true;          // Continue comes once every other card is face up too (Apply)
            }

            // ---- the Wildcard Track

            /// <summary>Two lights fly from where the pack opened to the track wheels; each wheel then fills by
            /// this pack's step (from the profile, never decided here), pops its wildcard when full, and starts
            /// again.</summary>
            void ApplyTrack(float u)
            {
                if (!hasTrack) return;
                var t = menu.content != null ? menu.content.Find("Track") : null;
                if (t == null) return;
                var wheels = new[] { t.Find("TrackU"), t.Find("TrackR") };
                for (int w = 0; w < 2; w++)
                {
                    var wheel = wheels[w];
                    if (wheel == null) continue;
                    bool rare = w == 1;
                    int from = rare ? track.R0 : track.U0, to = rare ? track.R1 : track.U1;
                    bool earned = rare ? track.EarnedR : track.EarnedU;
                    string r = rare ? track.RareKind : "U";
                    float start = TrackFrom + w * 0.08f;
                    // the orb
                    var orb = rare ? orbR : orbU;
                    float o = (u - start) / OrbTravel;
                    if (orb != null)
                    {
                        bool flying = !calm && o > 0f && o < 1f;
                        orb.gameObject.SetActive(flying);
                        if (flying)
                        {
                            Vector2 a = HeroAt + new Vector2(0f, 60f), b = sparkLayer.InverseTransformPoint(wheel.position);
                            var mid = (a + b) * 0.5f + new Vector2(0f, 160f);
                            float p = Throw(o);
                            orb.rectTransform.anchoredPosition = (1f - p) * (1f - p) * a + 2f * (1f - p) * p * mid + p * p * b;
                            var col = Profile.RarityColor(r);
                            orb.color = new Color(Mathf.Lerp(1f, col.r, 0.5f), Mathf.Lerp(1f, col.g, 0.5f), Mathf.Lerp(1f, col.b, 0.5f), Mathf.Sin(o * Mathf.PI) * 0.6f + 0.4f);
                            orb.rectTransform.localScale = Vector3.one * (0.7f + 0.5f * Mathf.Sin(o * Mathf.PI));
                        }
                    }
                    // the wheel: it fills smoothly when the orb arrives, pops when full, then starts over
                    float fill = Ease((u - start - OrbTravel) / WheelFill);
                    float packs = earned ? Mathf.Lerp(from, track.Every, fill) : Mathf.Lerp(from, to, fill);
                    float pop = earned ? (u - start - OrbTravel - WheelFill) / WheelPop : -1f;
                    if (pop >= 1f) packs = to;
                    SetWheel(wheel, packs, track.Every, pop >= 1f && rare ? Profile.NextTrackRare : r);
                    var icon = wheel.Find("Icon");
                    if (icon != null) icon.localScale = Vector3.one * (1f + 0.45f * (pop > 0f && pop < 1f ? Mathf.Sin(pop * Mathf.PI) : 0f));
                    var ring = wheel.Find("Fill");
                    if (ring != null && pop > 0f && pop < 1f) ring.GetComponent<Image>().color = Color.Lerp(Profile.RarityColor(r), Color.white, Mathf.Sin(pop * Mathf.PI) * 0.7f);
                }
            }

            // ------------------------------------------------------------------ looking closer

            bool CanInspect(Card c)
            {
                return c != null && c.Landed && c.Turned && c.Face.activeSelf && !(c.Hidden && !lastDone)
                    && step != Step.Leaving && !LastActive;
            }

            /// <summary>Hover: the card under the cursor eases up and the others ease back (a face-down card rises too,
            /// inviting the click that turns it); after a moment a turned card shows large with its rules beside it.</summary>
            void ApplyHover()
            {
                float dt = Time.unscaledDeltaTime;
                foreach (var c in cards)
                {
                    bool up = hover == c && c.Landed && step >= Step.Opening && step != Step.Leaving && !(c.Hidden && LastActive);
                    c.HoverAmt = Mathf.MoveTowards(c.HoverAmt, up ? 1f : 0f, dt / (up ? HoverIn : HoverOut));
                }
                if (hover == null || !CanInspect(hover)) { if (shown != null) HidePreview(hover == null ? "no card under the pointer" : "the pointer is on " + CardName(hover) + ", which cannot be looked at now"); return; }
                if (shown != hover && real - hoverSince >= PreviewAfter) ShowPreview(hover);
                if (preview != null)
                {
                    // it opens smoothly rather than appearing
                    float k = Ease((real - previewAt) / PreviewGrow);
                    previewFade.alpha = k;
                    foreach (var p in new[] { previewBig, previewInfo })
                        if (p != null) p.localScale = Vector3.one * (0.92f + 0.08f * k);
                }
            }

            /// <summary>The card shown large (360 x 504) beside its rules (Step 4.4): a 568-wide navy panel, top-aligned
            /// with the print, 16 apart; the two left columns look right, the two right columns left. The panel reads the
            /// card's own data: the title (wrapping) with its ordered casting cost drawn as symbols, the type, the rules in
            /// 24 px on 28 px lines with 13 px between paragraphs and their mana and tap symbols drawn, and a footer with
            /// the rarity, "First copy" for a real first copy, and the printed power and toughness or loyalty. Dense rules
            /// make it taller, within the screen. Nothing in it takes the pointer.</summary>
            void ShowPreview(Card c)
            {
                HidePreview("the pointer moved to " + CardName(c));
                shown = c;
                Trace("preview of " + CardName(c) + " opens, " + (real - hoverSince).ToString("0.000") + " s after the pointer came");
                InspectTick(c);
                const float bigW = 360f, bigH = 504f, infoW = 568f, gap = 16f, pad = 25f;
                var at = (Vector2)inspectLayer.InverseTransformPoint(c.Holder.position);
                var area = inspectLayer.rect.size;
                float halfW = area.x / 2f - 24f, top = area.y / 2f - 84f, bottom = -area.y / 2f + 24f;
                bool infoRight = c.Target.x <= 0f;
                float x = infoRight ? Mathf.Clamp(at.x, -halfW + bigW / 2f, halfW - bigW / 2f - gap - infoW)
                                    : Mathf.Clamp(at.x, -halfW + bigW / 2f + gap + infoW, halfW - bigW / 2f);
                float y = Mathf.Clamp(at.y + 30f, bottom + bigH / 2f, top - bigH / 2f);

                preview = UIKit.Rect("Preview", inspectLayer).Fill();
                previewFade = preview.gameObject.AddComponent<CanvasGroup>();
                previewFade.alpha = 0f;
                previewFade.blocksRaycasts = false;
                previewFade.interactable = false;
                previewAt = real;
                var shadow = UIKit.Sliced("Shadow", preview, "shadow", new Color(0, 0, 0, 0.7f));
                shadow.raycastTarget = false;
                shadow.rectTransform.Place(x, y - 8, bigW + 60, bigH + 60);
                var big = UIKit.Panel("Big", preview, new Color32(24, 26, 44, 255), MenuKit.Rounded);
                big.type = Image.Type.Sliced;
                big.raycastTarget = false;
                big.rectTransform.Place(x, y, bigW, bigH);
                previewBig = big.rectTransform;
                var data = WildcardArt.AsCard(c.Data);     // a wildcard describes itself
                var name = data.Value<string>("name") ?? "";
                var fallback = UIKit.Title("Name", big.transform, name, 26, Theme.Text);   // until the picture arrives, or if it never does
                fallback.rectTransform.Fill(20);
                var pic = MenuKit.Art("Picture", big.transform);
                pic.rectTransform.Fill();
                if (!WildcardArt.Draw(big.transform, c.Data))
                    MenuKit.LoadArt(pic, name, CardImages.SetOf(c.Data) ?? PackProducts.SetOf(Set), "normal", 1f, 1f, true);

                // the panel: built from its top left down, then sized to what it holds
                var info = UIKit.Rect("Info", preview);
                float ix = infoRight ? x + bigW / 2f + gap : x - bigW / 2f - gap - infoW;
                info.anchorMin = info.anchorMax = new Vector2(0.5f, 0.5f);
                info.pivot = new Vector2(0f, 1f);
                previewInfo = info;
                var ishadow = UIKit.Sliced("Shadow", info, "shadow", new Color(0, 0, 0, 0.72f));
                ishadow.raycastTarget = false;
                var back = MenuKit.RoundPanel("Back", info, new Color32(14, 16, 34, 250));
                back.raycastTarget = false;
                back.rectTransform.Fill();
                var sheen = UIKit.Panel("Light", back.transform, new Color32(30, 33, 58, 150), MenuKit.FadeUp);
                sheen.raycastTarget = false;
                sheen.rectTransform.Fill(3);
                sheen.rectTransform.localScale = new Vector3(1f, -1f, 1f);       // lighter at the top, as the study
                var edge = UIKit.Sliced("Edge", info, "frame", new Color32(167, 125, 65, 235));
                edge.fillCenter = false;
                edge.raycastTarget = false;
                edge.rectTransform.Fill(-1);
                var body = UIKit.Rect("Body", info);
                body.anchorMin = new Vector2(0, 1); body.anchorMax = new Vector2(0, 1); body.pivot = new Vector2(0, 1);
                body.anchoredPosition = Vector2.zero;
                body.sizeDelta = new Vector2(infoW, bigH);
                float inner = infoW - 2f * pad, cy = 19f;

                var titleGold = new Color32(244, 202, 125, 255);
                bool wildcard = WildcardArt.Of(c.Data) != null;      // a wildcard has no casting cost of its own
                float costW = wildcard ? 0f : PackArtKit.Cost(body, data.Value<string>("manaCost"), infoW - pad, cy + 18f, 29f);
                var title = UIKit.Label("Title", body, name, 31, titleGold, TextAnchor.UpperLeft);
                title.font = Theme.FontBold;
                title.verticalOverflow = VerticalWrapMode.Overflow;
                PackArtKit.LineHeight(title, 36f);
                float tw = inner - (costW > 0f ? costW + 12f : 0f);
                PackArtKit.TopLeft(title.rectTransform, pad, cy, tw, 36f);
                float th = Mathf.Max(36f, title.preferredHeight);
                title.rectTransform.sizeDelta = new Vector2(tw, th);
                cy += th + 4f;
                string type = data.Value<string>("typeLine") ?? "";
                var typeLine = UIKit.Label("Type", body, type, 22, new Color32(204, 212, 231, 255), TextAnchor.UpperLeft);
                typeLine.verticalOverflow = VerticalWrapMode.Overflow;
                PackArtKit.LineHeight(typeLine, 28f);
                PackArtKit.TopLeft(typeLine.rectTransform, pad, cy, inner, 28f);
                float yh = Mathf.Max(28f, typeLine.preferredHeight);
                typeLine.rectTransform.sizeDelta = new Vector2(inner, yh);
                cy += yh + 11f;
                var rule = UIKit.Panel("Rule", body, new Color32(142, 115, 77, 255));
                rule.raycastTarget = false;
                PackArtKit.TopLeft(rule.rectTransform, pad, cy, inner, 1f);
                cy += 1f;
                string rules = data.Value<string>("text") ?? "";
                int pi = 0;
                foreach (var para in rules.Replace("\r", "").Split('\n'))
                {
                    if (para.Trim().Length == 0) continue;
                    cy += 13f;
                    cy += PackArtKit.Rules(body, "Rules" + pi++, para.Trim(), pad, cy, inner, 24, 28f, new Color32(246, 244, 236, 255), 24f);
                }

                // the footer, kept clear first: rarity (a wildcard says so) and a real first copy on the left, the
                // printed stats on the right (a Vehicle's too, when the engine sends them; never guessed)
                const float footH = 30f, footBottom = 14f, footTop = 10f;
                float needed = cy + 14f + footTop + footH + footBottom;
                float h = Mathf.Min(Mathf.Max(bigH, needed), top - bottom);
                float itop = y + bigH / 2f;
                if (itop - h < bottom) itop = bottom + h;
                info.anchoredPosition = new Vector2(ix, itop);
                info.sizeDelta = new Vector2(infoW, h);
                body.sizeDelta = new Vector2(infoW, h);
                ishadow.rectTransform.anchorMin = Vector2.zero; ishadow.rectTransform.anchorMax = Vector2.one;
                ishadow.rectTransform.offsetMin = new Vector2(-26, -34); ishadow.rectTransform.offsetMax = new Vector2(26, 18);
                var footLine = UIKit.Panel("FooterRule", body, new Color32(102, 83, 56, 255));
                footLine.raycastTarget = false;
                PackArtKit.TopLeft(footLine.rectTransform, pad, h - footBottom - footH - footTop, inner, 1f);
                string foot = (wildcard ? RarityName(c.Rarity) + " wildcard" : RarityName(c.Rarity)) + (c.First ? "   \u00B7   First copy" : "");
                var footer = UIKit.Label("Footer", body, foot, 22, titleGold, TextAnchor.MiddleLeft);
                footer.font = Theme.FontBold;
                PackArtKit.TopLeft(footer.rectTransform, pad, h - footBottom - footH, inner, footH);
                string stats = null;
                if (data["power"] != null && data["toughness"] != null) stats = data.Value<string>("power") + " / " + data.Value<string>("toughness");
                else if (data["loyalty"] != null) stats = "Loyalty " + data.Value<string>("loyalty");
                if (stats != null)
                {
                    var pt = UIKit.Label("Stats", body, stats, 22, new Color32(255, 246, 221, 255), TextAnchor.MiddleRight);
                    pt.font = Theme.FontBold;
                    PackArtKit.TopLeft(pt.rectTransform, pad, h - footBottom - footH, inner, footH);
                }
            }

            static string RarityName(string r)
            {
                switch (r)
                {
                    case "M": return "Mythic rare";
                    case "R": return "Rare";
                    case "U": return "Uncommon";
                    case "C": return "Common";
                    default: return "Card";
                }
            }

            static string CardName(Card c) { return c.Data != null ? c.Data.Value<string>("name") : "a card"; }

            void HidePreview(string why)
            {
                if (shown != null) Trace("preview of " + CardName(shown) + " goes: " + why);
                shown = null;
                if (preview != null) UnityEngine.Object.Destroy(preview.gameObject);
                preview = null;
                previewFade = null;
                previewBig = previewInfo = null;
            }

            static float Ease(float x)
            {
                x = Mathf.Clamp01(x);
                return x * x * (3f - 2f * x);
            }

            static float Throw(float x) => PackFx.Throw(x);

            /// <summary>0 before a, up to 1 at peak, back to 0 at b.</summary>
            static float Bump(float t, float a, float peak, float b)
            {
                if (t <= a || t >= b) return 0f;
                return t < peak ? Ease((t - a) / (peak - a)) : 1f - Ease((t - peak) / (b - peak));
            }
        }
    }
}

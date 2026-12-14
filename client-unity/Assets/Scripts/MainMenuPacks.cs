// Battle for the Planes - the Packs page: your unopened packs as a strip with the chosen set's pack in the
// middle, and the opening: the pack grows and bursts, eight cards are dealt face down into two rows of four,
// then you turn them over one by one or all at once. New cards wear a NEW ribbon.
//
// One opening uses up exactly one pack: it is taken when you press Open and given back only if the engine
// cannot make the pack. The cards join your collection as soon as they arrive, before the animation, so
// skipping or leaving early never loses them. Art slots: "pack/<SET>" (falls back to "pack/wrapper"),
// "set/<SET>/logo", "pack/burst".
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
        string packSet;          // the set in the middle of the strip
        PackOpening opening;
        int packTag;
        readonly Dictionary<int, string> pendingPacks = new Dictionary<int, string>(); // asked for, not arrived yet

        List<string> OwnedPackSets()
        {
            var order = Profile.Data.KnownSets;
            return Profile.Data.Packs.Where(kv => kv.Value > 0).Select(kv => kv.Key)
                .OrderBy(k => { int i = order.IndexOf(k); return i < 0 ? 9999 : i; }).ToList();
        }

        string SetName(string code)
        {
            if (string.IsNullOrEmpty(code)) return "Newest set";
            var s = packSets != null ? packSets.OfType<JObject>().FirstOrDefault(x => x.Value<string>("code") == code) : null;
            return s != null ? s.Value<string>("name") : code;
        }

        void BuildPacks()
        {
            RequestPackSets();
            // the two meters, upper right: collection and packs opened
            var meters = UIKit.Rect("Meters", content);
            meters.Place(760, 400, 300, 120);
            Meter(meters, "CardsMeter", -70, "Cards", Profile.UniqueCards.ToString("N0"), "Different cards in your collection. Every pack adds to it.");
            Meter(meters, "PacksMeter", 70, "Opened", Profile.Stat("packsOpened").ToString("N0"), "Packs you have opened.");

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
                var pack = PackArt(strip, "Pack" + set, set, 300 * scale, 520 * scale);
                pack.Root.anchoredPosition = new Vector2(x, off == 0 ? 0 : -40);
                if (off != 0)
                {
                    var dim = UIKit.Panel("Dim", pack.Fx, new Color(0, 0, 0, 0.35f));
                    dim.raycastTarget = false;
                    dim.rectTransform.Fill();
                    pack.Clickable(() => { packSet = set; ShowPage(Page.Packs); });
                }
                else pack.Clickable(() => OpenPack(set));
                var count = UIKit.Title("Count", pack.TextLayer, "x" + Profile.PackCount(set), off == 0 ? 30 : 22, Theme.Brass);
                count.rectTransform.anchorMin = count.rectTransform.anchorMax = new Vector2(0.5f, 0);
                count.rectTransform.anchoredPosition = new Vector2(0, -26);
                count.rectTransform.sizeDelta = new Vector2(200, 40);
                MenuKit.Shadowed(count, 1f);
            }
            if (at > 0)
            {
                var prev = MenuKit.IconBtn("PackPrev", content, "back", () => { packSet = owned[at - 1]; ShowPage(Page.Packs); }, 56);
                prev.GetComponent<RectTransform>().Place(-860, 20, 56, 56);
            }
            if (at < owned.Count - 1)
            {
                var next = MenuKit.IconBtn("PackNext", content, "next", () => { packSet = owned[at + 1]; ShowPage(Page.Packs); }, 56);
                next.GetComponent<RectTransform>().Place(860, 20, 56, 56);
            }

            var logo = new ArtSlot("SetLogo", content, "set/" + packSet + "/logo", new Color(0, 0, 0, 0.35f), "set/" + packSet + "/logo");
            logo.Root.Place(0, 410, 640, 110);
            var ln = UIKit.Title("SetName", logo.TextLayer, SetName(packSet), 34, Theme.Text);
            ln.rectTransform.Fill(8);
            MenuKit.Shadowed(ln, 1f);

            string chosen = packSet;
            var open = MenuKit.Btn("OpenPack", content, "Open", () => OpenPack(chosen), 30, null, true);
            open.GetComponent<RectTransform>().Place(0, -350, 300, 80);
            open.GetComponentInChildren<Text>().font = Theme.FontTitle;
            var left = UIKit.Label("PacksLeft", content, Profile.PackCount(chosen) + " of this set  ·  " + Profile.TotalPacks + " in all", 19, Theme.TextDim);
            left.rectTransform.Place(0, -416, 600, 28);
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

        ArtSlot PackArt(Transform parent, string name, string set, float w, float h)
        {
            string key = ArtSlots.FirstWithArt("pack/" + set, "pack/wrapper");
            var slot = new ArtSlot(name, parent, key, ArtSlots.TintFor(set, 0.55f, 0.55f), key == "pack/wrapper" ? "pack/" + set : null);
            slot.Root.sizeDelta = new Vector2(w, h);
            if (!ArtSlots.Has(key))
            {
                // placeholder lettering, so packs of different sets can be told apart before the art exists
                var code = UIKit.Title("Code", slot.TextLayer, set, Mathf.RoundToInt(w * 0.2f), new Color(1, 1, 1, 0.9f));
                code.rectTransform.Fill(6);
                MenuKit.Shadowed(code, 1f);
            }
            MenuKit.Frame(slot.Fx);
            return slot;
        }

        // ------------------------------------------------------------------ opening

        void OpenPack(string set)
        {
            if (opening != null || !Profile.TakePack(set)) return;
            if (tip != null) tip.Hide();
            packTag++;
            var l = layers.Push("PackOpening", 0.86f, () => { opening = null; ShowPage(Page.Packs); }, false);
            opening = new PackOpening(this, l, set, packTag);
            pendingPacks[packTag] = set;
            send(new { type = "open_pack", set, tag = packTag });
        }

        void OnPackOpened(JObject msg)
        {
            int tag = msg.Value<int?>("tag") ?? -1;
            string set;
            if (!pendingPacks.TryGetValue(tag, out set)) return;   // each pack is counted once
            pendingPacks.Remove(tag);
            bool watching = opening != null && opening.Tag == tag;
            var cards = msg["cards"] as JArray;
            if (cards == null || cards.Count == 0)
            {
                Profile.ReturnPack(set);
                toast(msg.Value<string>("error") ?? "That pack could not be opened. It is back with your packs.", Theme.Danger);
                if (watching) layers.Pop();
                return;
            }
            var first = Profile.AddPack(set, cards);   // saved now: the animation only shows it
            if (watching) opening.Deal(cards, first);
            else toast("Your " + set + " pack is in your collection: " + cards.Count + " cards.", Theme.Aether);
        }

        /// <summary>One pack being opened, on its own overlay layer.</summary>
        class PackOpening
        {
            public readonly string Set;
            public readonly int Tag;
            readonly MainMenu menu;
            readonly RectTransform root, stage, buttons;
            readonly ArtSlot wrapper;
            readonly Image flash;
            readonly List<Slot> slots = new List<Slot>();
            float clock, burstAt = -1;
            bool dealt;

            class Slot
            {
                public RectTransform Root;
                public GameObject Back, Face;
                public Vector2 Target;
                public float DealAt, FlipAt = -1;
                public bool Shown;
            }

            public PackOpening(MainMenu menu, RectTransform layer, string set, int tag)
            {
                this.menu = menu;
                Set = set;
                Tag = tag;
                root = UIKit.Rect("Opening", layer).Fill();
                var shield = root.gameObject.AddComponent<Image>();    // clicks stay inside the opening
                shield.color = new Color(0, 0, 0, 0.001f);
                stage = UIKit.Rect("Stage", root).Fill();
                wrapper = menu.PackArt(stage, "Wrapper", set, 300, 520);
                wrapper.Root.anchoredPosition = new Vector2(0, 20);
                flash = UIKit.Panel("Burst", root, new Color(1f, 0.85f, 0.5f, 0f), ArtSlots.Sprite("pack/burst") ?? Skin.Sprite("glow"));
                flash.raycastTarget = false;
                flash.rectTransform.Place(0, 40, 1400, 1100);
                buttons = UIKit.Rect("Buttons", root).Fill();
                var ticker = root.gameObject.AddComponent<Ticker>();
                ticker.Tick = Update;
            }

            /// <summary>The cards arrived: burst the pack and deal them face down.</summary>
            public void Deal(JArray cards, List<bool> first)
            {
                burstAt = clock + 0.45f;
                var list = cards.OfType<JObject>().ToList();
                for (int i = 0; i < list.Count && i < 8; i++)
                {
                    var c = list[i];
                    var s = new Slot();
                    s.Root = UIKit.Rect("Card" + i, stage);
                    s.Root.sizeDelta = new Vector2(220, 308);
                    s.Root.anchoredPosition = new Vector2(0, 20);
                    s.Root.gameObject.SetActive(false);
                    s.Target = new Vector2(-375 + (i % 4) * 250, 175 - (i / 4) * 340);
                    s.DealAt = burstAt + 0.25f + i * 0.09f;
                    var back = ArtSlots.Sleeve("Back", s.Root, Profile.Data.Sleeve);
                    back.rectTransform.Fill();
                    back.raycastTarget = true;
                    s.Back = back.gameObject;
                    string rarity = Profile.RarityLetter(c.Value<string>("rarity"));
                    if (rarity == "R" || rarity == "M")
                    {
                        var glow = UIKit.Panel("RareGlow", back.transform, rarity == "M" ? new Color(1f, 0.5f, 0.2f, 0.6f) : new Color(1f, 0.8f, 0.3f, 0.5f), Skin.Sprite("glow"));
                        glow.raycastTarget = false;
                        glow.rectTransform.Fill(-40);
                        glow.transform.SetAsFirstSibling();
                    }
                    var face = UIKit.Panel("Face", s.Root, new Color32(24, 26, 44, 255), MenuKit.Rounded);
                    face.type = Image.Type.Sliced;
                    face.rectTransform.Fill();
                    var nameText = UIKit.Label("Name", face.transform, c.Value<string>("name"), 18, Theme.Text);
                    nameText.rectTransform.Fill(12);
                    var pic = MenuKit.Art("Picture", face.transform);
                    pic.rectTransform.Fill();
                    MenuKit.LoadArt(pic, c.Value<string>("name"), c.Value<string>("set") ?? Set, "normal", 1f, 1f, true);
                    if (i < first.Count && first[i])
                    {
                        var ribbon = UIKit.Panel("New", face.transform, Theme.Brass, MenuKit.Rounded);
                        ribbon.type = Image.Type.Sliced;
                        ribbon.raycastTarget = false;
                        ribbon.rectTransform.anchorMin = ribbon.rectTransform.anchorMax = new Vector2(0.5f, 0);
                        ribbon.rectTransform.anchoredPosition = new Vector2(0, 8);
                        ribbon.rectTransform.sizeDelta = new Vector2(90, 26);
                        var nt = UIKit.Label("Text", ribbon.transform, "NEW", 15, new Color32(30, 22, 10, 255), TextAnchor.MiddleCenter, FontStyle.Bold);
                        nt.rectTransform.Fill();
                    }
                    s.Face = face.gameObject;
                    s.Face.SetActive(false);
                    var b = s.Root.gameObject.AddComponent<Button>();
                    b.transition = Selectable.Transition.None;
                    var slot = s;
                    var card = c;
                    b.onClick.AddListener(() => Flip(slot));
                    MenuKit.OnHover(b, () =>
                    {
                        if (slot.Shown) menu.tip.Show(b, card.Value<string>("name"), card.Value<string>("typeLine") + "\n\n" + card.Value<string>("text"), null, null, Tooltip.Side.Right, 380);
                    }, () => menu.tip.Hide(b));
                    slots.Add(s);
                }
                SetButton("SkipToEnd", "Skip to end", SkipDeal, false);
            }

            void SetButton(string name, string text, Action click, bool primary)
            {
                UIKit.Clear(buttons);
                var b = MenuKit.Btn(name, buttons, text, () => click(), 24, null, primary);
                b.GetComponent<RectTransform>().Place(700, -430, 300, 70);
            }

            void SkipDeal()
            {
                burstAt = Mathf.Min(burstAt, clock);
                foreach (var s in slots) s.DealAt = clock - 1f;
            }

            void Flip(Slot s)
            {
                if (s.Shown || s.FlipAt >= 0 || !s.Root.gameObject.activeSelf) return;
                s.FlipAt = clock;
            }

            void RevealAll()
            {
                float t = clock;
                foreach (var s in slots.Where(x => !x.Shown && x.FlipAt < 0)) { s.FlipAt = t; t += 0.08f; }
            }

            void Continue()
            {
                if (slots.Any(s => !s.Shown)) { RevealAll(); return; } // never leaves on an unfinished reveal
                menu.tip.Hide();
                menu.layers.Pop();
            }

            void Update()
            {
                clock += Time.unscaledDeltaTime;
                // the pack: grows and sways while it waits, then bursts
                if (burstAt < 0 || clock < burstAt)
                {
                    float s = Mathf.Min(1.25f, 0.9f + clock * 0.6f);
                    wrapper.Root.localScale = Vector3.one * s;
                    wrapper.Root.localEulerAngles = new Vector3(0, 0, Mathf.Sin(clock * 3f) * 3f);
                }
                else if (wrapper.Root.gameObject.activeSelf)
                {
                    float k = (clock - burstAt) / 0.3f;
                    flash.color = new Color(1f, 0.85f, 0.5f, Mathf.Clamp01(1 - Mathf.Abs(k - 0.4f) * 2f) * 0.9f);
                    wrapper.Root.localScale = Vector3.one * (1.25f + k * 0.3f);
                    if (k >= 1f) { wrapper.Root.gameObject.SetActive(false); flash.color = new Color(1, 1, 1, 0); }
                }
                bool allDealt = slots.Count > 0;
                foreach (var s in slots)
                {
                    if (clock < s.DealAt) { allDealt = false; continue; }
                    if (!s.Root.gameObject.activeSelf) s.Root.gameObject.SetActive(true);
                    float k = Mathf.Clamp01((clock - s.DealAt) / 0.35f);
                    float e = 1 - (1 - k) * (1 - k);
                    s.Root.anchoredPosition = Vector2.Lerp(new Vector2(0, 20), s.Target, e);
                    if (k < 1) allDealt = false;
                    if (s.FlipAt >= 0 && !s.Shown)
                    {
                        float f = Mathf.Clamp01((clock - s.FlipAt) / 0.32f);
                        bool faceUp = f >= 0.5f;          // the face replaces the back edge-on
                        s.Back.SetActive(!faceUp);
                        s.Face.SetActive(faceUp);
                        s.Root.localScale = new Vector3(Mathf.Max(0.02f, Mathf.Abs(Mathf.Cos(f * Mathf.PI))), 1, 1);
                        if (f >= 1f) { s.Shown = true; s.Root.localScale = Vector3.one; }
                    }
                }
                if (allDealt && !dealt)
                {
                    dealt = true;
                    SetButton("RevealAll", "Reveal all", RevealAll, true);
                }
                if (dealt && slots.All(s => s.Shown) && buttons.Find("Continue") == null)
                    SetButton("Continue", "Continue", Continue, true);
            }
        }
    }
}

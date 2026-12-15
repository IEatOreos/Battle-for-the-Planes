// Battle for the Planes - the Packs page: your unopened packs as a strip with the chosen set's pack in the
// middle, and the opening.
//
// The opening (PackOpening, timed from the engine's reply, on the unscaled clock): the chosen pack comes forward
// as a 3D foil pouch while its neighbours turn edge-on and fade; a warm glint runs along its top seal and it tips
// toward edge-on; it splits from the top of its seam, the halves peel outward and down showing their silver
// inside, light flares behind the card stack, and the foil drops away. The stack, in your sleeve, rocks and drifts
// right, then deals out right to left into up to four columns; every card turns over in flight except the rarest
// (top left), which stays face down in gold light until you click it or Reveal all. Hovering a turned card shows
// it large with its rules beside it. Skip to end, Reveal all and Continue can be pressed any number of times.
// Reduced motion (Settings) crossfades straight to the dealt cards with the same last reveal.
//
// One opening uses up exactly one pack: it is taken when you press Open and given back only if the engine
// cannot make the pack. The cards join your collection as soon as they arrive, before the animation, so
// skipping or leaving early never loses them, and nothing the animation does touches the inventory.
// Art slots: "pack/<SET>" (falls back to the prepared local fronts, then "pack/wrapper"; see PackWrap.cs),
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
        /// <summary>How many cards one pack gives (the engine's packs, not the number printed on a wrapper).</summary>
        public const int CardsPerPack = 8;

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
                    if (PackFront.For(set).Shaped) pack.Picture.color = new Color(0.6f, 0.6f, 0.64f, 1f);   // darker, same outline
                    else
                    {
                        var dim = UIKit.Panel("Dim", pack.Fx, new Color(0, 0, 0, 0.35f));
                        dim.raycastTarget = false;
                        dim.rectTransform.Fill();
                    }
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
            // what a pack really gives here, apart from the count printed on a wrapper
            var reward = UIKit.Label("PackReward", content, "Each pack adds up to " + CardsPerPack + " cards to your collection", 18, Theme.Brass,
                TextAnchor.MiddleCenter, FontStyle.Italic);
            reward.rectTransform.Place(0, -448, 600, 26);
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

        /// <summary>Puts the collection and packs-opened numbers on the meters of the page underneath.</summary>
        void RefreshPackMeters()
        {
            if (content == null || page != Page.Packs) return;
            var meters = content.Find("Meters");
            if (meters == null) return;
            SetMeter(meters.Find("CardsMeter"), Profile.UniqueCards.ToString("N0"));
            SetMeter(meters.Find("PacksMeter"), Profile.Stat("packsOpened").ToString("N0"));
        }

        static void SetMeter(Transform meter, string value)
        {
            var text = meter != null ? meter.Find("Text") : null;
            var v = text != null ? text.Find("Value") : null;
            var t = v != null ? v.GetComponent<Text>() : null;
            if (t != null) t.text = value;
        }

        /// <summary>A set's pack as the static thumbnail of the Store and the strip. The prepared fronts are shown
        /// whole, with their own transparent outline: no frame, tint or mask.</summary>
        ArtSlot PackArt(Transform parent, string name, string set, float w, float h)
        {
            var front = PackFront.For(set);
            if (front.Shaped && front.Menu != null)
            {
                var shaped = new ArtSlot(name, parent, "pack/" + set, Color.clear, "");
                shaped.Root.sizeDelta = new Vector2(w, h);
                shaped.ShowTexture(front.Menu);
                return shaped;
            }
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
            if (opening != null || !Profile.TakePack(set)) return;     // input is locked from the first press
            if (tip != null) tip.Hide();
            packTag++;
            // no veil yet: the strip stays as it is while the engine answers; the opening dims it later
            var l = layers.Push("PackOpening", 0f, () =>
            {
                if (opening != null) opening.Close();
                opening = null;
                ShowPage(Page.Packs);       // back to the chosen set while it is still owned
            }, false);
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
            RefreshPackMeters();
            if (watching) opening.Deal(cards, first);
            else toast("Your " + set + " pack is in your collection: " + cards.Count + " cards.", Theme.Aether);
        }

        /// <summary>Runs the opening each frame and tidies it away when its overlay goes.</summary>
        class PackDriver : MonoBehaviour
        {
            public Action Tick, Gone;
            void Update() { if (Tick != null) Tick(); }
            void OnDestroy() { if (Gone != null) Gone(); }
        }

        /// <summary>One pack being opened, on its own overlay layer.</summary>
        class PackOpening
        {
            // the timeline, in seconds after the engine's reply
            const float Intro = 0.35f, GlintFrom = 0.25f, GlintTo = 0.72f, TipFrom = 0.33f, TipPeak = 0.55f, TipTo = 0.80f,
                TearFrom = 0.72f, TearTo = 1.30f, RaysPeak = 0.86f, RaysFade = 0.45f, DropFrom = 1.02f, FoilEnd = 1.52f,
                RiseFrom = 0.95f, RockFrom = 1.52f, RockTo = 1.95f, DealFrom = 1.90f, DealGap = 0.0875f, Travel = 0.40f,
                Turn = 0.32f, Lift = 0.10f, Settle = 0.15f, HoverDelay = 0.15f, SpinnerAfter = 0.25f, Calm = 0.30f, CalmTurn = 0.22f;
            const float Done = 1000f;             // "long after": every timed part has finished (Skip to end)
            const float TopY = 198f, BottomY = -234f, Pitch = 300f;
            static readonly Vector2 CardSize = new Vector2(264f, 370f);
            static readonly Vector2 HeroAt = new Vector2(0f, 4f);
            const float HeroScale = 700f / 520f;
            static Sprite raySprite;

            public readonly string Set;
            public readonly int Tag;
            readonly MainMenu menu;
            readonly RectTransform layer, root, raysLayer, backLayer, glowLayer, cardsLayer, foilLayer, sparkLayer, inspectLayer, buttons;
            readonly Image veil, spinner;
            readonly PackFront front;
            readonly PackSounds sounds;
            readonly bool calm = Settings.ReducedMotion;
            readonly CanvasGroup cardsFade;
            Image rays, core, flare;
            IPackWrap wrap;
            float clock, replyAt, revealAt;
            enum Step { Waiting, Opening, Awaiting, Revealing, Finished }
            Step step = Step.Waiting;
            bool closed, leaving;
            string actionName;

            // the strip underneath
            RectTransform hero;
            Vector2 heroFrom = new Vector2(0f, -16f);
            float heroFromScale = 1f;
            readonly List<RectTransform> neighbours = new List<RectTransform>();
            readonly List<CanvasGroup> neighbourFades = new List<CanvasGroup>();
            readonly List<CanvasGroup> controls = new List<CanvasGroup>();

            readonly List<Card> cards = new List<Card>();
            readonly List<Spark> sparks = new List<Spark>();
            Card hover, shown;
            float hoverSince;
            RectTransform preview;

            class Card
            {
                public int Index, Launch;
                public JObject Data;
                public bool First;
                public string Rarity;
                public RectTransform Holder, Body;
                public GameObject Back, Face;
                public CanvasGroup BodyFade;
                public Image Glow;
                public Color GlowColor;
                public Vector2 Target;
                public float LaunchAt, TurnAt = -1f;
                public bool Hidden { get { return Index == 0; } }   // the rarest card, kept for the last turn
                public bool Landed, Turned;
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
                // drawn bottom to top: rays, back of the pouch, card glows, cards, front of the pouch, sparks,
                // the large card when hovering, the buttons
                raysLayer = UIKit.Rect("Rays", root).Fill();
                backLayer = UIKit.Rect("PouchBack", root).Fill();
                glowLayer = UIKit.Rect("Glows", root).Fill();
                cardsLayer = UIKit.Rect("Cards", root).Fill();
                cardsFade = cardsLayer.gameObject.AddComponent<CanvasGroup>();
                foilLayer = UIKit.Rect("Foil", root).Fill();
                sparkLayer = UIKit.Rect("Sparks", root).Fill();
                inspectLayer = UIKit.Rect("Inspect", root).Fill();
                buttons = UIKit.Rect("Buttons", root).Fill();
                FindStrip();
                spinner = UIKit.Panel("Spinner", root, new Color(1f, 0.86f, 0.55f, 0f), Skin.Sprite("orb_ring"));
                spinner.raycastTarget = false;
                spinner.rectTransform.Place(heroFrom.x, heroFrom.y, 96, 96);
                sounds = new PackSounds(root.gameObject);
                var driver = root.gameObject.AddComponent<PackDriver>();
                driver.Tick = Update;
                driver.Gone = Close;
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
                            neighbourFades.Add(rt.gameObject.GetComponent<CanvasGroup>() ?? rt.gameObject.AddComponent<CanvasGroup>());
                        }
                    }
                }
                if (hero != null)
                {
                    heroFrom = root.InverseTransformPoint(hero.position);
                    heroFromScale = hero.sizeDelta.y / PackFront.SlotH;
                }
                if (content == null) return;
                foreach (var name in new[] { "SetLogo", "OpenPack", "PacksLeft", "PackReward", "PackPrev", "PackNext" })
                {
                    var c = content.Find(name);
                    if (c != null) controls.Add(c.gameObject.GetComponent<CanvasGroup>() ?? c.gameObject.AddComponent<CanvasGroup>());
                }
            }

            // ------------------------------------------------------------------ the reply

            /// <summary>The cards arrived (already saved): lay them out and start the opening.</summary>
            public void Deal(JArray list, List<bool> first)
            {
                if (closed || step != Step.Waiting) return;
                replyAt = clock;
                step = Step.Opening;
                spinner.gameObject.SetActive(false);
                var got = list.OfType<JObject>().Take(CardsPerPack).ToList();
                Layout(got, first);
                if (!calm)
                {
                    BuildLight();
                    BuildSparks();
                    wrap = PackPouch3D.TryCreate(backLayer, foilLayer, front) ?? new FlatPackWrap(foilLayer, front);
                    wrap.Show(PouchAt(0f));             // in the chosen pack's place before that one hides
                    sounds.Play("foil", replyAt + 0.30f);
                    sounds.Play("snap", replyAt + TearFrom);
                    sounds.Play("impact", replyAt + RockFrom);
                    foreach (var c in cards) sounds.Play("flick", replyAt + c.LaunchAt);
                    SetAction("SkipToEnd", "Skip to end", SkipToEnd, false);
                }
                if (hero != null) hero.gameObject.SetActive(false);
                Apply();
            }

            void Layout(List<JObject> got, List<bool> first)
            {
                int n = got.Count;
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
                    c.Launch = n - 1 - i;                // dealt right to left, bottom before top, index 0 last
                    c.LaunchAt = DealFrom + c.Launch * DealGap;
                    if (!c.Hidden) c.TurnAt = c.LaunchAt + Travel * 2f / 3f;
                    cards.Add(c);
                }
                // the whole group shrinks together if the screen is ever narrower than the reference
                var size = root.rect.size;
                float k = Mathf.Min(1f, Mathf.Min((size.x - 360f) / (4 * Pitch), (size.y - 140f) / (TopY - BottomY + CardSize.y)));
                if (k > 0f && k < 1f) { cardsLayer.localScale = glowLayer.localScale = new Vector3(k, k, 1f); }
            }

            Card MakeCard(int i, JObject data, bool isFirst, Vector2 target)
            {
                var c = new Card { Index = i, Data = data, First = isFirst, Target = target };
                c.Rarity = WildcardArt.Of(data) ?? Profile.RarityLetter(data.Value<string>("rarity"));   // a wildcard shows as its own rarity
                c.GlowColor = c.Rarity == "M" ? new Color(1f, 0.52f, 0.18f) : c.Rarity == "R" ? new Color(1f, 0.82f, 0.36f) : new Color(1f, 0.86f, 0.55f);
                // the glow is the card's sibling, behind it, so it lasts through the turn
                c.Glow = UIKit.Panel("Glow" + i, glowLayer, new Color(1, 1, 1, 0), Skin.Sprite("glow"));
                c.Glow.raycastTarget = false;
                c.Glow.rectTransform.sizeDelta = CardSize + new Vector2(170, 190);
                c.Holder = UIKit.Rect("Slot" + i, cardsLayer);
                c.Holder.sizeDelta = CardSize;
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
                    // a first copy: a warm rim and a small "First" tab on the top edge, seen once it has turned
                    var rim = UIKit.Sliced("FirstRim", face.transform, "frame_glow", new Color(1f, 0.72f, 0.36f, 0.95f));
                    rim.raycastTarget = false;
                    rim.rectTransform.Fill(-14);
                }
                var nameText = UIKit.Label("Name", face.transform, data.Value<string>("name"), 20, Theme.Text);
                nameText.rectTransform.Fill(16);
                var pic = MenuKit.Art("Picture", face.transform);
                pic.rectTransform.Fill();
                if (!WildcardArt.Draw(face.transform, data))
                    MenuKit.LoadArt(pic, data.Value<string>("name"), data.Value<string>("set") ?? Set, "normal", 1f, 1f, true);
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
                c.Face = face.gameObject;
                c.Face.SetActive(false);
                c.Holder.gameObject.SetActive(false);

                var b = c.Body.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                var card = c;
                b.onClick.AddListener(() => { if (card.Hidden) StartReveal(); });
                MenuKit.OnHover(b, () =>
                {
                    hover = card;
                    hoverSince = clock;
                }, () =>
                {
                    if (hover == card) hover = null;
                    if (shown == card) HidePreview();
                });
                return c;
            }

            /// <summary>The burst behind the stack: the "pack/burst" art, or rays drawn here, and a soft core.</summary>
            void BuildLight()
            {
                rays = UIKit.Panel("Burst", raysLayer, new Color(1f, 0.84f, 0.5f, 0f), ArtSlots.Sprite("pack/burst") ?? RaySprite());
                rays.raycastTarget = false;
                rays.rectTransform.Place(HeroAt.x, HeroAt.y + 60, 1500, 1500);
                core = UIKit.Panel("Core", raysLayer, new Color(1f, 0.9f, 0.62f, 0f), Skin.Sprite("glow"));
                core.raycastTarget = false;
                core.rectTransform.Place(HeroAt.x, HeroAt.y + 60, 760, 760);
                flare = UIKit.Panel("Flare", glowLayer, new Color(1f, 0.95f, 0.8f, 0f), Skin.Sprite("glow"));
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

            /// <summary>A few sparks: some from the glint on the top seal, more where the seam splits.</summary>
            void BuildSparks()
            {
                var dice = new System.Random(Tag * 7919 + 17);
                Func<float> r = () => (float)dice.NextDouble();
                for (int i = 0; i < 18; i++)
                {
                    bool fromGlint = i < 5;
                    var s = new Spark
                    {
                        At = fromGlint ? 0.36f + 0.06f * i : TearFrom + 0.02f + 0.017f * (i - 5),
                        Life = 0.9f + 0.7f * r(),
                    };
                    float top = HeroAt.y + 520f * HeroScale * 0.455f;
                    s.From = fromGlint ? new Vector2(-150f + 300f * (i / 4f), top) : new Vector2((r() - 0.5f) * 60f, top - 10f);
                    float ang = fromGlint ? Mathf.PI * (0.25f + 0.5f * r()) : Mathf.PI * (0.1f + 0.8f * r());
                    float speed = fromGlint ? 60f + 60f * r() : 120f + 220f * r();
                    s.Speed = new Vector2(Mathf.Cos(ang) * speed, Mathf.Sin(ang) * speed);
                    s.Img = UIKit.Panel("Spark", sparkLayer, new Color(1f, 0.8f, 0.45f, 0f), Skin.Sprite("glow"));
                    s.Img.raycastTarget = false;
                    float size = 14f + 14f * r();
                    s.Img.rectTransform.sizeDelta = new Vector2(size, size);
                    s.Img.gameObject.SetActive(false);
                    sparks.Add(s);
                }
            }

            // ------------------------------------------------------------------ the controls

            void SetAction(string name, string text, Action click, bool primary)
            {
                if (actionName == name) return;
                actionName = name;
                UIKit.Clear(buttons);
                var b = MenuKit.Btn(name, buttons, text, () => click(), 24, null, primary);
                b.GetComponent<RectTransform>().Place(790, -440, 280, 70);
            }

            /// <summary>Finishes the deal at once: no foil, light or sparks, every card in place, every card but the
            /// rarest face up. Pressing it again does nothing.</summary>
            void SkipToEnd()
            {
                if (step != Step.Opening) return;
                replyAt = clock - Done;
                sounds.Cancel();
                HidePreview();
                Apply();
            }

            /// <summary>Finishes any turns still going and turns the rarest card. Pressing it again does nothing.</summary>
            void RevealAll()
            {
                if (step == Step.Opening) SkipToEnd();
                StartReveal();
            }

            void StartReveal()
            {
                if (step != Step.Awaiting) return;
                step = Step.Revealing;
                revealAt = clock;
                var last = cards.FirstOrDefault(c => c.Hidden);
                if (last != null && (last.Rarity == "R" || last.Rarity == "M")) sounds.Play("chime", clock + Lift + Turn / 2f);
                sounds.Play("flick", clock + Lift);
                Apply();
            }

            void Continue()
            {
                if (leaving || step != Step.Finished) return;
                leaving = true;
                HidePreview();
                menu.tip.Hide();
                if (menu.layers.Top == layer) menu.layers.Pop();
            }

            /// <summary>The overlay is going (Continue, Esc, a failed pack): nothing of it may linger.</summary>
            public void Close()
            {
                if (closed) return;
                closed = true;
                sounds.Cancel();
                HidePreview();
                if (wrap != null) { wrap.Dispose(); wrap = null; }
            }

            // ------------------------------------------------------------------ each frame

            void Update()
            {
                if (closed) return;
                float dt = Time.unscaledDeltaTime;
                clock += dt;
                sounds.Update(clock);
                if (step == Step.Waiting)
                {
                    // still waiting for the engine: a spinner over the pack after a moment
                    float a = Mathf.Clamp01((clock - SpinnerAfter) / 0.2f);
                    spinner.color = new Color(1f, 0.86f, 0.55f, 0.9f * a);
                    spinner.rectTransform.localEulerAngles = new Vector3(0, 0, -clock * 300f);
                    return;
                }
                Apply();
            }

            /// <summary>Puts everything where the clock says. Every part is worked out from the time alone, so
            /// jumping the clock (Skip to end) lands each part in its finished state.</summary>
            void Apply()
            {
                if (closed || step == Step.Waiting) return;
                float t = clock - replyAt;
                float intro = calm ? Mathf.Clamp01(t / Calm) : Ease(t / Intro);

                // the strip: neighbours turn edge-on and fade, the controls fade, the scene dims a little
                if (veil != null) veil.color = new Color(0.01f, 0.01f, 0.04f, 0.35f * intro);
                for (int i = 0; i < neighbours.Count; i++)
                {
                    var nb = neighbours[i];
                    if (nb == null) continue;
                    float sideSign = nb.anchoredPosition.x < 0 ? 1f : -1f;
                    nb.localEulerAngles = new Vector3(0f, calm ? 0f : sideSign * 85f * intro, 0f);
                    neighbourFades[i].alpha = 1f - intro;
                }
                foreach (var c in controls) if (c != null) c.alpha = 1f - intro;

                if (calm)
                {
                    cardsFade.alpha = intro;
                    t = Done;          // the cards are already dealt; only the fade runs
                }
                else ApplyFoil(t);
                ApplyCards(t);
                ApplyReveal();
                ApplyHover();

                if (step == Step.Opening && cards.All(c => c.Landed && (c.Hidden || c.Turned)) && (!calm || intro >= 1f))
                {
                    step = Step.Awaiting;
                    SetAction("RevealAll", "Reveal all", RevealAll, true);
                }
            }

            PouchPose PouchAt(float t)
            {
                float e = Ease(t / Intro);
                var p = new PouchPose
                {
                    Center = Vector2.Lerp(heroFrom, HeroAt, e),
                    Scale = Mathf.Lerp(heroFromScale, HeroScale, e),
                    Yaw = 55f * Bump(t, TipFrom, TipPeak, TipTo),
                    Tear = Mathf.SmoothStep(0f, 1f, (t - TearFrom) / (TearTo - TearFrom)),
                    Backlight = 0.9f * Bump(t, 0.50f, 0.74f, 1.10f),
                    Alpha = 1f,
                    ShowBack = true,
                };
                float g = (t - GlintFrom) / (GlintTo - GlintFrom);
                p.GlintAt = Mathf.Lerp(-0.15f, 1.15f, g);
                p.Glint = g > 0f && g < 1f ? Mathf.Sin(g * Mathf.PI) : 0f;
                if (t > DropFrom)
                {
                    // the empty foil falls out of sight, turning a little as it goes
                    float d = t - DropFrom;
                    p.Center.y -= 0.5f * 9000f * d * d;
                    p.Roll = -24f * d;
                }
                return p;
            }

            void ApplyFoil(float t)
            {
                if (wrap != null)
                {
                    if (t >= FoilEnd) { wrap.Dispose(); wrap = null; }
                    else wrap.Show(PouchAt(t));
                }
                // light from behind: it builds as the pack turns, peaks as the seam splits, then fades away
                if (rays != null)
                {
                    float a = t < 0.55f ? 0f : t < TearFrom ? 0.45f * (t - 0.55f) / (TearFrom - 0.55f)
                        : t < RaysPeak ? Mathf.Lerp(0.45f, 1f, (t - TearFrom) / (RaysPeak - TearFrom))
                        : Mathf.Clamp01(1f - (t - RaysPeak) / RaysFade);
                    a = Mathf.Clamp01(a);
                    rays.color = new Color(1f, 0.84f, 0.5f, 0.85f * a);
                    float shrink = t < RaysPeak ? 1.15f : Mathf.Lerp(1.15f, 0.8f, (t - RaysPeak) / RaysFade);
                    rays.rectTransform.localScale = Vector3.one * shrink;
                    rays.rectTransform.localEulerAngles = new Vector3(0, 0, t * 10f);
                    core.color = new Color(1f, 0.9f, 0.62f, 0.9f * Bump(t, 0.60f, RaysPeak, RaysPeak + RaysFade));
                    bool lit = a > 0f || core.color.a > 0f;
                    rays.gameObject.SetActive(lit);
                    core.gameObject.SetActive(lit);
                }
                foreach (var s in sparks)
                {
                    float age = t - s.At;
                    bool on = age >= 0f && age < s.Life;
                    s.Img.gameObject.SetActive(on);
                    if (!on) continue;
                    var p = s.From + s.Speed * age + new Vector2(0f, -40f) * (age * age);
                    s.Img.rectTransform.anchoredPosition = p;
                    s.Img.color = new Color(1f, 0.82f, 0.5f, 0.95f * (1f - age / s.Life));
                }
            }

            /// <summary>The stack: it rises out of the pack, rocks (leaning left, then right) and drifts right.</summary>
            Vector2 StackAt(float t)
            {
                var p = HeroAt + new Vector2(0f, 50f * Ease((t - RiseFrom) / (RockFrom - RiseFrom)));
                p.x += CardSize.x * Ease((t - RockFrom) / (RockTo - RockFrom));
                return p;
            }

            float StackTilt(float t)
            {
                // Unity turns counter-clockwise for positive angles: 6 is the lean back, -15 the rock to the right
                if (t < RockFrom) return 0f;
                if (t < RockFrom + 0.1f) return 6f * Ease((t - RockFrom) / 0.1f);
                return Mathf.Lerp(6f, -15f, Ease((t - RockFrom - 0.1f) / (RockTo - RockFrom - 0.1f)));
            }

            void ApplyCards(float t)
            {
                bool inPlay = t >= TearFrom;
                foreach (var c in cards)
                {
                    if (c.Holder.gameObject.activeSelf != inPlay) c.Holder.gameObject.SetActive(inPlay);
                    Vector2 pos;
                    float rot;
                    if (t < c.LaunchAt)
                    {
                        // in the stack: the next to go on top, the layers close together
                        pos = StackAt(t) + new Vector2(c.Launch * 0.8f, -c.Launch * 1.4f);
                        rot = StackTilt(t);
                        c.Landed = false;
                    }
                    else
                    {
                        // a shallow arc to its place, easing out, straightening as it goes
                        float p = Mathf.Clamp01((t - c.LaunchAt) / Travel), e = 1f - (1f - p) * (1f - p);
                        var from = StackAt(c.LaunchAt) + new Vector2(c.Launch * 0.8f, -c.Launch * 1.4f);
                        var mid = (from + c.Target) * 0.5f + new Vector2(0f, 70f);
                        pos = (1f - e) * (1f - e) * from + 2f * (1f - e) * e * mid + e * e * c.Target;
                        rot = Mathf.Lerp(StackTilt(c.LaunchAt), 0f, e);
                        c.Landed = p >= 1f;
                    }
                    if (!(step == Step.Revealing && c.Hidden)) c.Holder.anchoredPosition = pos;
                    c.Holder.localEulerAngles = new Vector3(0f, 0f, rot);
                    if (c.TurnAt >= 0f && !(c.Hidden && step >= Step.Revealing)) TurnTo(c, (t - c.TurnAt) / (calm ? CalmTurn : Turn));
                    // the glow behind: gold light round the hidden card once it lands, the rarity's colour behind
                    // a rare or mythic once it has turned
                    float glow = 0f;
                    if (c.Hidden && step < Step.Finished) glow = c.Landed ? 0.75f + 0.2f * Mathf.Sin(clock * 3f) : 0f;
                    else if (c.Turned && (c.Rarity == "R" || c.Rarity == "M")) glow = 0.55f;
                    c.Glow.rectTransform.anchoredPosition = c.Holder.anchoredPosition;
                    c.Glow.rectTransform.localEulerAngles = c.Holder.localEulerAngles;
                    c.Glow.rectTransform.localScale = c.Holder.localScale;
                    var gc = c.GlowColor;
                    c.Glow.color = new Color(gc.r, gc.g, gc.b, glow * (c.Holder.gameObject.activeSelf ? 1f : 0f));
                }
            }

            /// <summary>The cosine turn: the back narrows to nothing, the face widens from it (calm: a crossfade).</summary>
            void TurnTo(Card c, float f)
            {
                f = Mathf.Clamp01(f);
                bool faceUp = f >= 0.5f;
                if (c.Back.activeSelf == faceUp) c.Back.SetActive(!faceUp);
                if (c.Face.activeSelf != faceUp) c.Face.SetActive(faceUp);
                if (calm)
                {
                    c.Body.localScale = Vector3.one;
                    c.BodyFade.alpha = Mathf.Abs(1f - 2f * f) * 0.7f + 0.3f;
                }
                else c.Body.localScale = new Vector3(Mathf.Max(0.02f, Mathf.Abs(Mathf.Cos(f * Mathf.PI))), 1f, 1f);
                if (f >= 1f) { c.Turned = true; c.Body.localScale = Vector3.one; c.BodyFade.alpha = 1f; }
            }

            /// <summary>The last card: a lift, a turn with a flare at its middle, and settling back.</summary>
            void ApplyReveal()
            {
                if (step != Step.Revealing) return;
                var c = cards.FirstOrDefault(x => x.Hidden);
                float r = clock - revealAt;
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
                    end = Lift + Turn + Settle;
                    float l = r < Lift ? Ease(r / Lift) : r < Lift + Turn ? 1f : 1f - Ease((r - Lift - Turn) / Settle);
                    c.Holder.localScale = Vector3.one * (1f + 0.07f * l);
                    c.Holder.anchoredPosition = c.Target + new Vector2(0f, 14f * l);
                    TurnTo(c, (r - Lift) / Turn);
                    if (flare != null)
                    {
                        float mid = Lift + Turn / 2f;
                        float a = Mathf.Clamp01(1f - Mathf.Abs(r - mid) / 0.16f);
                        flare.gameObject.SetActive(a > 0f);
                        flare.rectTransform.anchoredPosition = c.Holder.anchoredPosition;
                        flare.rectTransform.localScale = Vector3.one * (0.8f + 0.5f * a);
                        flare.color = new Color(1f, 0.95f, 0.8f, a);
                    }
                }
                if (r < end) return;
                if (c != null)
                {
                    TurnTo(c, 1f);
                    c.Holder.localScale = Vector3.one;
                    c.Holder.anchoredPosition = c.Target;
                }
                if (flare != null) flare.gameObject.SetActive(false);
                step = Step.Finished;
                SetAction("Continue", "Continue", Continue, true);
            }

            // ------------------------------------------------------------------ looking closer

            bool CanInspect(Card c)
            {
                return c != null && c.Landed && c.Turned && c.Face.activeSelf && !(c.Hidden && step < Step.Finished);
            }

            void ApplyHover()
            {
                if (hover == null || !CanInspect(hover)) { if (shown != null) HidePreview(); return; }
                if (shown != hover && clock - hoverSince >= HoverDelay) ShowPreview(hover);
            }

            /// <summary>The hovered card large, with its rules beside it. It never takes the mouse, and the grid
            /// under it stays where it is.</summary>
            void ShowPreview(Card c)
            {
                HidePreview();
                shown = c;
                const float bigW = 360f, bigH = 504f, infoW = 340f, gap = 16f;
                var at = (Vector2)inspectLayer.InverseTransformPoint(c.Holder.position);
                var area = inspectLayer.rect.size;
                float halfW = area.x / 2f - 24f, top = area.y / 2f - 84f, bottom = -area.y / 2f + 24f;
                bool infoRight = at.x + bigW / 2f + gap + infoW < halfW;
                float x = infoRight ? Mathf.Clamp(at.x, -halfW + bigW / 2f, halfW - bigW / 2f - gap - infoW)
                                    : Mathf.Clamp(at.x, -halfW + bigW / 2f + gap + infoW, halfW - bigW / 2f);
                float y = Mathf.Clamp(at.y + 30f, bottom + bigH / 2f, top - bigH / 2f);

                preview = UIKit.Rect("Preview", inspectLayer).Fill();
                var shadow = UIKit.Sliced("Shadow", preview, "shadow", new Color(0, 0, 0, 0.7f));
                shadow.raycastTarget = false;
                shadow.rectTransform.Place(x, y - 8, bigW + 60, bigH + 60);
                var big = UIKit.Panel("Big", preview, new Color32(24, 26, 44, 255), MenuKit.Rounded);
                big.type = Image.Type.Sliced;
                big.raycastTarget = false;
                big.rectTransform.Place(x, y, bigW, bigH);
                var data = WildcardArt.AsCard(c.Data);     // a wildcard describes itself
                var name = data.Value<string>("name");
                var fallback = UIKit.Title("Name", big.transform, name, 26, Theme.Text);   // until the picture arrives
                fallback.rectTransform.Fill(20);
                var pic = MenuKit.Art("Picture", big.transform);
                pic.rectTransform.Fill();
                if (!WildcardArt.Draw(big.transform, c.Data))
                    MenuKit.LoadArt(pic, name, c.Data.Value<string>("set") ?? Set, "normal", 1f, 1f, true);

                var info = MenuKit.RoundPanel("Info", preview, new Color32(8, 9, 22, 246));
                info.raycastTarget = false;
                float ix = infoRight ? x + bigW / 2f + gap + infoW / 2f : x - bigW / 2f - gap - infoW / 2f;
                info.rectTransform.Place(ix, y + bigH / 2f - 170f, infoW, 340f);
                var edge = UIKit.Sliced("Edge", info.transform, "frame", new Color(Theme.Brass.r, Theme.Brass.g, Theme.Brass.b, 0.55f));
                edge.fillCenter = false;
                edge.raycastTarget = false;
                edge.rectTransform.Fill(-1);
                float ty = 150f;
                var title = UIKit.Label("Title", info.transform, name, 22, Theme.Brass, TextAnchor.UpperLeft, FontStyle.Bold);
                title.rectTransform.Place(0, ty - 4, infoW - 36, 30);
                string type = data.Value<string>("typeLine") ?? "";
                var typeLine = UIKit.Label("Type", info.transform, type, 17, Theme.TextDim, TextAnchor.UpperLeft, FontStyle.Italic);
                typeLine.rectTransform.Place(0, ty - 40, infoW - 36, 24);
                string rules = data.Value<string>("text") ?? "";
                if (data["power"] != null) rules += (rules.Length > 0 ? "\n\n" : "") + data.Value<string>("power") + " / " + data.Value<string>("toughness");
                if (data["loyalty"] != null) rules += (rules.Length > 0 ? "\n\n" : "") + "Loyalty " + data.Value<string>("loyalty");
                var body = UIKit.Label("Rules", info.transform, rules, 17, Theme.Text, TextAnchor.UpperLeft);
                body.rectTransform.Place(0, ty - 60 - 100, infoW - 36, 200);
                body.resizeTextForBestFit = true;
                body.resizeTextMinSize = 12;
                body.resizeTextMaxSize = 17;
                string foot = (WildcardArt.Of(c.Data) != null ? RarityName(c.Rarity) + " wildcard" : RarityName(c.Rarity)) + (c.First ? "  ·  First copy" : "");
                var footer = UIKit.Label("Footer", info.transform, foot, 16, c.First ? new Color(1f, 0.78f, 0.45f) : Theme.Aether, TextAnchor.LowerLeft, FontStyle.Italic);
                footer.rectTransform.Place(0, -150, infoW - 36, 24);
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

            void HidePreview()
            {
                shown = null;
                if (preview != null) UnityEngine.Object.Destroy(preview.gameObject);
                preview = null;
            }

            static float Ease(float x)
            {
                x = Mathf.Clamp01(x);
                return x * x * (3f - 2f * x);
            }

            /// <summary>0 before a, up to 1 at peak, back to 0 at b.</summary>
            static float Bump(float t, float a, float peak, float b)
            {
                if (t <= a || t >= b) return 0f;
                return t < peak ? Ease((t - a) / (peak - a)) : 1f - Ease((t - peak) / (b - peak));
            }
        }
    }
}

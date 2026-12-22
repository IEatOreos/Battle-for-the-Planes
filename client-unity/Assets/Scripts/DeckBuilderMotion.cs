// Battle for the Planes - the deck editor's motion and sound (Step 3.8, from the Step 3.7 study): one response for
// each edit or purchase that really happened, and none for a refusal, a refresh or an answer seen twice.
//
// - Search: typing, a filter, a page or a mode change dims the cards on show at once and takes their actions away
//   (hover, preview, add and remove, crown, craft, paging); the latest request alone brings them back. A hint says
//   the editor is looking when the answer takes more than 150 ms. Typing and the deck's own controls keep working.
// - A collection card lights over 80 ms with one sound when the pointer really enters it (not when a card is built
//   again under a resting pointer); the preview keeps its 280 ms delay; a press sinks over 50 ms and comes back over
//   90 ms, without a sound.
// - Edits carry a number (opId) that the engine sends back with "accepted": add, remove and undo pulse the copies
//   that changed for 140 ms and play one sound, only for an accepted edit seen for the first time.
// - The table and the deck list keep their place through every rebuild, per section: the same card (by name and
//   printing) at the same height, or its nearest neighbour in the same pile when it is gone.
// - Saves answer to their own request in this editor session; a refusal or a failed write keeps its text on screen
//   (with a 120 ms accent), a success plays its 160 ms cue before the editor closes.
// Reduced motion (Settings) turns every movement into an immediate change and keeps the text and counts; the sound
// setting is separate. The cue table is DeckCues below; the clips are the menu's own (Resources/Audio/menu).
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Planes
{
    /// <summary>The deck editor's sounds (handoff Step 3.8, Audio/Unity-mix.csv): which clip, which samples of it
    /// and how loud. The volumes are the study's gains moved down together by 11.23 dB, so none passes unity.</summary>
    public static class DeckCues
    {
        public struct Cue
        {
            public readonly string Clip;
            public readonly int Begin, End;
            public readonly float Volume;
            public Cue(string clip, int begin, int end, float volume) { Clip = clip; Begin = begin; End = end; Volume = volume; }
        }

        /// <summary>One trim for all of them, after measuring them through the game's own sound setting: at the
        /// study's levels (moved down 11.23 dB) the cues sat 6 dB under the menu's hover and deck-lid sounds (top bar
        /// tab -24 dBFS peak, -41 dB RMS; a deck lid -19 / -37), so the cuts carry +6 dB in their samples (a voice can't
        /// go past unity). The loudest cue, the rare chime, then peaks at -14 dBFS. The levels between the cues are
        /// the study's.</summary>
        public const float Trim = 2f;

        public static readonly Cue FocusSearch = new Cue("59_PlayTabFocus", 0, 6240, 0.537650f);
        public static readonly Cue CardEnter = new Cue("77_CardFocus_01", 0, 6000, 1.000000f);
        public static readonly Cue AddAccepted = new Cue("36B_decks_goblins_everywhere_lift", 0, 10560, 0.208689f);
        public static readonly Cue ViewSwitch = new Cue("59_PlayTabFocus", 0, 6240, 0.603254f);
        public static readonly Cue RemoveAccepted = new Cue("37_decks_graveyard_gifts_return", 0, 12480, 0.163305f);
        public static readonly Cue UndoAccepted = new Cue("36B_decks_goblins_everywhere_lift", 0, 9600, 0.181134f);
        public static readonly Cue CraftModeOn = new Cue("80_WildcardsOpen", 0, 3360, 0.347136f);
        public static readonly Cue ReviewOpen = new Cue("78_DeckDetails", 0, 12480, 0.204880f);
        public static readonly Cue Granted = new Cue("04B_rewards_quest_1_shimmer", 0, 26400, 0.353183f);
        public static readonly Cue GrantedRare = new Cue("04B_rewards_quest_1_shimmer", 0, 26400, 0.396278f);
        public static readonly Cue Refused = new Cue("26_options_gameplay_hover", 0, 5760, 0.353183f);
        public static readonly Cue Saved = new Cue("79_HeaderGlint", 0, 7680, 0.316957f);

        public static bool Play(Cue c) { return MenuAudio.Cue(c.Clip, c.Begin, c.End, c.Volume, Trim); }

        /// <summary>The chime for a craft, by the highest rarity spent (rare and mythic a decibel brighter).</summary>
        public static Cue GrantFor(string rarity) { return rarity == "R" || rarity == "M" ? GrantedRare : Granted; }

        /// <summary>Every cue, for the checks and the mix report.</summary>
        public static IEnumerable<KeyValuePair<string, Cue>> All()
        {
            yield return new KeyValuePair<string, Cue>("FocusSearch", FocusSearch);
            yield return new KeyValuePair<string, Cue>("CardEnter", CardEnter);
            yield return new KeyValuePair<string, Cue>("AddAccepted", AddAccepted);
            yield return new KeyValuePair<string, Cue>("ViewSwitch", ViewSwitch);
            yield return new KeyValuePair<string, Cue>("RemoveAccepted", RemoveAccepted);
            yield return new KeyValuePair<string, Cue>("UndoAccepted", UndoAccepted);
            yield return new KeyValuePair<string, Cue>("CraftModeOn", CraftModeOn);
            yield return new KeyValuePair<string, Cue>("ReviewOpen", ReviewOpen);
            yield return new KeyValuePair<string, Cue>("Granted", Granted);
            yield return new KeyValuePair<string, Cue>("GrantedRare", GrantedRare);
            yield return new KeyValuePair<string, Cue>("Refused", Refused);
            yield return new KeyValuePair<string, Cue>("Saved", Saved);
        }
    }

    public partial class DeckBuilder
    {
        // ================================================================== timings (Step 3.8)

        public const float TypingPause = 0.22f, PendingHintAfter = 0.15f, SearchGiveUp = 10f;
        public const float HighlightIn = 0.08f, PreviewDelay = 0.28f, PressDown = 0.05f, PressUp = 0.09f;
        public const float PulseTime = 0.14f, GlintTime = 0.22f, AccentTime = 0.12f, ReviewOpenTime = 0.15f, ReviewCloseTime = 0.10f;
        /// <summary>After a single craft, the window's Craft button waits this long before it takes a new press, so
        /// the second click of a double-click can't spend again: a second purchase is a new, deliberate press.</summary>
        public const float CraftRearm = 0.45f;

        static bool Calm { get { return Settings.ReducedMotion; } }

        /// <summary>A component of a game object, added if it has none (Unity's missing components compare equal to
        /// null without being null, so ?? can't be used for this).</summary>
        static T Need<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }

        /// <summary>Where the pointer is (the recording tool moves a pointer of its own).</summary>
        public static Func<Vector2> PointerPosition = () => Input.mousePosition;

        /// <summary>What the editor answered with a response, for the checks: "cue:AddAccepted", "pulse:main|Name|SET",
        /// "glint:R", "accent", "notice:...". Null unless a check listens.</summary>
        public static Action<string> Trace;

        static void Say(string what) { if (Trace != null) Trace(what); }

        static void PlayCue(string name, DeckCues.Cue cue)
        {
            DeckCues.Play(cue);
            Say("cue:" + name);
        }

        /// <summary>Fades a window or a screen in, unless motion is reduced.</summary>
        static void Arrive(Component c, float seconds, float rise)
        {
            if (!Calm) MenuKit.FadeIn(c, seconds, rise);
        }

        // ================================================================== the search: stale cards wait for the latest page

        /// <summary>The cards on show belong to an older request: they are dimmed and do nothing until the latest
        /// request's page arrives.</summary>
        bool gridLocked;
        float lockedAt = -1f, dispatchedAt = -1f;
        int intent, sentIntent;
        CanvasGroup gridGroup;
        RectTransform pendingHint;
        Vector2 pointerAtBuild;

        public bool GridLocked { get { return gridLocked; } }

        /// <summary>The player asked for other cards (typed, filtered, paged, switched mode): the cards on show go
        /// stale now.</summary>
        void Invalidate()
        {
            intent++;
            if (!gridLocked) lockedAt = Time.unscaledTime;
            gridLocked = true;
            HidePreview();
            foreach (var c in cells)
                if (c.Root != null)
                {
                    c.Controls.gameObject.SetActive(false);
                    c.Crown.gameObject.SetActive(false);
                }
            pendingCellPulse.Clear();
            ApplyLock();
        }

        void Unlock()
        {
            gridLocked = false;
            lockedAt = dispatchedAt = -1f;
            ApplyLock();
        }

        void ApplyLock()
        {
            if (grid == null) return;
            if (gridGroup == null || gridGroup.gameObject != grid.gameObject) gridGroup = Need<CanvasGroup>(grid.gameObject);
            gridGroup.alpha = gridLocked ? 0.42f : 1f;
            gridGroup.blocksRaycasts = !gridLocked;
            if (prevBtn != null) prevBtn.interactable = !gridLocked && offset > 0;
            if (nextBtn != null) nextBtn.interactable = !gridLocked && offset + PageSize < total;
            if (!gridLocked && pendingHint != null) pendingHint.gameObject.SetActive(false);
        }

        void ShowPendingHint()
        {
            if (root == null) return;
            if (pendingHint == null)
            {
                var plate = Stone.Plate("Searching", root, new Color32(8, 10, 24, 236));
                plate.raycastTarget = false;
                pendingHint = plate.rectTransform;
                var t = UIKit.Label("Text", pendingHint, "Looking for cards…", 17, Stone.GoldText, TextAnchor.MiddleCenter, FontStyle.Italic);
                t.rectTransform.Fill(4);
            }
            float y = tableView ? (GridTop + SplitY) / 2f : (GridTop + GridBottom) / 2f;
            pendingHint.Place(LeftX, y, 260, 40);
            pendingHint.SetAsLastSibling();
            pendingHint.gameObject.SetActive(true);
            Say("pending");
        }

        /// <summary>Each frame: the hint after 150 ms of waiting, and a way out if the engine never answers.</summary>
        void TickSearch()
        {
            if (!gridLocked) return;
            float now = Time.unscaledTime;
            if (dispatchedAt > 0 && searchAt < 0 && now - dispatchedAt >= PendingHintAfter && (pendingHint == null || !pendingHint.gameObject.activeSelf))
                ShowPendingHint();
            if (dispatchedAt > 0 && searchAt < 0 && now - dispatchedAt >= SearchGiveUp)
            {
                Unlock();
                Notice("The card search didn't answer. Change the search to try again.", Theme.Ember);
            }
        }

        /// <summary>Whether an answer to a card search is the page the player is waiting for: the latest request,
        /// with no newer typing still waiting for its pause.</summary>
        public static bool TakesPage(int? answered, int latest, bool typingPending, int answeredIntent, int currentIntent)
        {
            return answered == latest && !typingPending && answeredIntent == currentIntent;
        }

        // ================================================================== a collection card under the pointer

        /// <summary>The card cell's own motion: the 80 ms highlight, the press (50 ms down, 90 ms back) and the
        /// hover lift. Input never waits for it; reduced motion keeps the states and drops the movement.</summary>
        public sealed class CellMotion : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IPointerEnterHandler
        {
            public Image Glow;
            public float Lift = 1.045f;
            bool over, pressed;
            float pressAt = -1f, releaseAt = -1f, glowAt = -1f, glowTarget, releasedFrom = 1f;

            public void OnPointerEnter(PointerEventData e) { over = true; }
            public void OnPointerExit(PointerEventData e) { over = false; if (pressed) Release(); }
            public void OnPointerDown(PointerEventData e) { if (e.button != PointerEventData.InputButton.Left) return; pressed = true; pressAt = Time.unscaledTime; }
            public void OnPointerUp(PointerEventData e) { if (pressed) Release(); }

            void Release()
            {
                releasedFrom = Press();
                pressed = false;
                releaseAt = Time.unscaledTime;
            }

            /// <summary>Lights the highlight toward an alpha over 80 ms (at once with reduced motion).</summary>
            public void Light(float alpha)
            {
                glowTarget = alpha;
                glowAt = Calm ? -1f : Time.unscaledTime;
                if (Glow != null) Glow.color = new Color(1, 1, 1, Calm ? alpha : 0f);
            }

            /// <summary>The highlight is being set directly (the pointer left): no fade may finish over it.</summary>
            public void StopFade() { glowAt = -1f; }

            float Press()
            {
                float now = Time.unscaledTime;
                if (pressed) return Mathf.Lerp(1f, 0.965f, Mathf.Clamp01((now - pressAt) / PressDown));
                if (releaseAt < 0) return 1f;
                float k = Mathf.Clamp01((now - releaseAt) / PressUp);
                return Mathf.Lerp(releasedFrom, 1f, 1f - (1f - k) * (1f - k));
            }

            void OnDisable()
            {
                over = pressed = false;
                pressAt = releaseAt = glowAt = -1f;
                transform.localScale = Vector3.one;
            }

            void Update()
            {
                if (glowAt >= 0 && Glow != null)
                {
                    float k = Mathf.Clamp01((Time.unscaledTime - glowAt) / HighlightIn);
                    Glow.color = new Color(1, 1, 1, glowTarget * k);
                    if (k >= 1f) glowAt = -1f;
                }
                if (Calm) { if (transform.localScale.x != 1f) transform.localScale = Vector3.one; return; }
                float lift = Mathf.Lerp(transform.localScale.x / Mathf.Max(0.5f, Press()), over ? Lift : 1f, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 18f));
                float s = lift * Press();
                transform.localScale = new Vector3(s, s, 1f);
            }
        }

        /// <summary>A real entry: the pointer moved since the cards were built (a card built again under a resting
        /// pointer gets the highlight without a sound).</summary>
        bool PointerMovedSinceBuild()
        {
            return (PointerPosition() - pointerAtBuild).sqrMagnitude > 0.25f;
        }

        // ================================================================== the answer to an edit

        /// <summary>An edit on its way to the engine: the answer with the same number says whether it took effect.</summary>
        sealed class PendingOp { public string Op, Name, Set, Section; public float At; }

        int opSeq;
        readonly Dictionary<int, PendingOp> pendingOps = new Dictionary<int, PendingOp>();
        /// <summary>Collection cards to pulse when their marks are drawn again (after the edit's refresh search).</summary>
        readonly HashSet<string> pendingCellPulse = new HashSet<string>();

        /// <summary>Copies per section, name and printing ("main|Llanowar Elves|DOM#168"), from a deck state.</summary>
        static Dictionary<string, int> CopiesByKey(JObject state)
        {
            var map = new Dictionary<string, int>();
            var secs = state != null ? state["sections"] as JObject : null;
            if (secs == null) return map;
            foreach (var p in secs.Properties())
                foreach (var e in (p.Value as JArray ?? new JArray()).OfType<JObject>())
                {
                    string k = EntryKey(p.Name, e);
                    map[k] = (map.TryGetValue(k, out var n) ? n : 0) + (e.Value<int?>("count") ?? 1);
                }
            return map;
        }

        public static string EntryKey(string section, JObject e)
        {
            return (section ?? "main") + "|" + e.Value<string>("name") + "|" + CardImages.SetOf(e);
        }

        /// <summary>The cue for an accepted edit (none for the edits the study gives no sound).</summary>
        static string CueFor(string op, out DeckCues.Cue cue)
        {
            switch (op)
            {
                case "add": case "commander": cue = DeckCues.AddAccepted; return "AddAccepted";
                case "remove": case "set": case "uncommander": cue = DeckCues.RemoveAccepted; return "RemoveAccepted";
                case "undo": case "redo": cue = DeckCues.UndoAccepted; return "UndoAccepted";
            }
            cue = default(DeckCues.Cue);
            return null;
        }

        /// <summary>An accepted edit, seen for the first time: one sound, and the copies it changed pulse.</summary>
        void Respond(PendingOp op, Dictionary<string, int> before, Dictionary<string, int> after)
        {
            DeckCues.Cue cue;
            string name = CueFor(op.Op, out cue);
            if (name == null) return;
            if (op.Op == "set")
            {
                // "take all out" is a removal; a count raised by the menu is an add
                int was = before.Where(kv => kv.Key.StartsWith((op.Section ?? "main") + "|" + op.Name + "|")).Sum(kv => kv.Value);
                int now = after.Where(kv => kv.Key.StartsWith((op.Section ?? "main") + "|" + op.Name + "|")).Sum(kv => kv.Value);
                if (now > was) { cue = DeckCues.AddAccepted; name = "AddAccepted"; }
            }
            PlayCue(name, cue);
            foreach (var kv in after)
            {
                int had;
                before.TryGetValue(kv.Key, out had);
                if (had == kv.Value) continue;
                PulseKey(kv.Key);
                string card = kv.Key.Split('|')[1];
                pendingCellPulse.Add(card);
            }
            foreach (var kv in before)
                if (!after.ContainsKey(kv.Key)) pendingCellPulse.Add(kv.Key.Split('|')[1]);
        }

        /// <summary>The copies count of an entry pulses (the deck list's row, the table's card).</summary>
        void PulseKey(string key)
        {
            Graphic g;
            if (rowCopies.TryGetValue(key, out g) && g != null) Pulse(g.transform);
            RectTransform slot;
            if (tableSlots.TryGetValue(key, out slot) && slot != null)
            {
                var badge = slot.Find("Times");
                Pulse(badge != null ? badge : slot);
            }
            Say("pulse:" + key);
        }

        static void Pulse(Transform t)
        {
            if (t == null || Calm) return;
            var p = Need<CountPulse>(t.gameObject);
            p.Begin();
        }

        /// <summary>A count growing a touch and settling again over 140 ms.</summary>
        public sealed class CountPulse : MonoBehaviour
        {
            float at = -1f;
            public void Begin() { at = Time.unscaledTime; }
            void OnDisable() { at = -1f; transform.localScale = Vector3.one; }
            void Update()
            {
                if (at < 0) return;
                float k = (Time.unscaledTime - at) / PulseTime;
                if (k >= 1f) { at = -1f; transform.localScale = Vector3.one; return; }
                float s = 1f + 0.18f * Mathf.Sin(k * Mathf.PI);
                transform.localScale = new Vector3(s, s, 1f);
            }
        }

        // ================================================================== refusals, glints and lasting notes

        /// <summary>A genuine refusal or a failed write: its text stays on screen (until something else is said),
        /// with one 120 ms accent and one sound.</summary>
        void Refusal(string text)
        {
            Notice(text, Theme.Danger, true);
            PlayCue("Refused", DeckCues.Refused);
            Say("accent");
        }

        /// <summary>A light of the rarity's color that blooms and fades over 220 ms.</summary>
        static void Glint(Graphic g, Color c)
        {
            if (g == null || Calm) return;
            var fx = Need<GlintEffect>(g.gameObject);
            fx.Begin(c);
        }

        public sealed class GlintEffect : MonoBehaviour
        {
            float at = -1f;
            Color color;
            Graphic g;
            public void Begin(Color c) { g = GetComponent<Graphic>(); color = c; at = Time.unscaledTime; Apply(0); }
            void Apply(float k)
            {
                if (g == null) return;
                float a = k <= 0.25f ? k / 0.25f : 1f - (k - 0.25f) / 0.75f;
                g.color = new Color(color.r, color.g, color.b, Mathf.Clamp01(a));
                transform.localScale = Vector3.one * (0.9f + 0.25f * k);
            }
            void OnDisable() { at = -1f; if (g != null) g.color = new Color(color.r, color.g, color.b, 0); }
            void Update()
            {
                if (at < 0) return;
                float k = (Time.unscaledTime - at) / GlintTime;
                if (k >= 1f) { at = -1f; Apply(1f); g.color = new Color(color.r, color.g, color.b, 0); transform.localScale = Vector3.one; return; }
                Apply(k);
            }
        }

        /// <summary>The 120 ms accent of a lasting note: its bar flares and settles.</summary>
        public sealed class AccentFlare : MonoBehaviour
        {
            float at = -1f;
            Vector2 size;
            Color color;
            Graphic g;
            public void Begin()
            {
                g = GetComponent<Graphic>();
                var rt = (RectTransform)transform;
                size = rt.sizeDelta;
                color = g.color;
                at = Time.unscaledTime;
            }
            void Update()
            {
                if (at < 0 || g == null) return;
                float k = (Time.unscaledTime - at) / AccentTime;
                var rt = (RectTransform)transform;
                if (k >= 1f) { at = -1f; rt.sizeDelta = size; g.color = color; return; }
                float e = Mathf.Sin(k * Mathf.PI);
                rt.sizeDelta = new Vector2(size.x * (1f + 1.5f * e), size.y * (1f + 0.3f * e));
                g.color = Color.Lerp(color, Color.white, 0.6f * e);
            }
        }

        /// <summary>Closes the editor's windows over 100 ms (at once with reduced motion): nothing is spent and
        /// nothing is granted, and nothing in the window works while it goes.</summary>
        void CloseSoftly()
        {
            if (popups == null || popups.childCount == 0 || Calm) { ClosePopups(); return; }
            HidePreview();
            Tips.Hide();
            craftLive = bulkLive = 0;
            var fading = Need<PopupFade>(popups.gameObject);
            fading.Begin(this);
            Say("cancel");
        }

        sealed class PopupFade : MonoBehaviour
        {
            DeckBuilder owner;
            float at = -1f;
            CanvasGroup group;
            public void Begin(DeckBuilder b)
            {
                owner = b;
                group = Need<CanvasGroup>(gameObject);
                group.blocksRaycasts = false;
                at = Time.unscaledTime;
            }
            void Update()
            {
                if (at < 0) return;
                float k = (Time.unscaledTime - at) / ReviewCloseTime;
                group.alpha = 1f - Mathf.Clamp01(k);
                if (k < 1f) return;
                at = -1f;
                group.alpha = 1f;
                group.blocksRaycasts = true;
                owner.ClosePopups();
            }
            public void Stop()
            {
                at = -1f;
                if (group != null) { group.alpha = 1f; group.blocksRaycasts = true; }
            }
        }

        // ================================================================== the deck list and the table keep their place

        /// <summary>Where a scrolled list of the deck was: its scroll, the card it was anchored on (the one in focus,
        /// else the first on show) and how far below the top of the view that card stood, and the card in focus.
        /// Kept per section, so the deck and the sideboard each remember their own.</summary>
        public sealed class PlaceInPiles
        {
            public float ScrollY;
            public string AnchorKey;
            public int AnchorPile = -1, AnchorIndex = -1;
            public float AnchorOffset;
            public string FocusKey;
            public int FocusPile = -1, FocusIndex = -1;
        }

        /// <summary>One card in a laid-out list: its key (section, name, printing), its pile (the table's cost
        /// column, or the list's group) and place in it, and the distance from the top of the content to its top.</summary>
        public struct Laid
        {
            public string Key;
            public int Pile, Index;
            public float Top, Height;
        }

        readonly Dictionary<string, PlaceInPiles> tablePlaces = new Dictionary<string, PlaceInPiles>();
        readonly Dictionary<string, PlaceInPiles> listPlaces = new Dictionary<string, PlaceInPiles>();
        readonly Dictionary<string, Graphic> rowCopies = new Dictionary<string, Graphic>();
        readonly Dictionary<string, RectTransform> tableSlots = new Dictionary<string, RectTransform>();
        List<Laid> tableLaid = new List<Laid>(), listLaid = new List<Laid>();
        ScrollRect tableScroll, listScroll;
        string tableShownFor, listShownFor;
        Image tableRing;

        static PlaceInPiles PlaceFor(Dictionary<string, PlaceInPiles> map, string section)
        {
            PlaceInPiles p;
            if (!map.TryGetValue(section ?? "main", out p)) map[section ?? "main"] = p = new PlaceInPiles();
            return p;
        }

        /// <summary>Notes where a list stands before it is built again: its scroll, and the card the view is
        /// anchored on (the focused one while it shows, else the first one on show).</summary>
        public static void Capture(PlaceInPiles place, List<Laid> laid, float scrollY, float viewH)
        {
            place.ScrollY = scrollY;
            Laid? anchor = null;
            if (place.FocusKey != null)
                foreach (var l in laid)
                    if (l.Key == place.FocusKey && l.Top + l.Height > scrollY && l.Top < scrollY + viewH) { anchor = l; break; }
            if (anchor == null)
                foreach (var l in laid)
                    if (l.Top + Mathf.Min(l.Height, 30f) > scrollY && (anchor == null || l.Top < anchor.Value.Top)) anchor = l;
            if (anchor == null) { place.AnchorKey = null; return; }
            place.AnchorKey = anchor.Value.Key;
            place.AnchorPile = anchor.Value.Pile;
            place.AnchorIndex = anchor.Value.Index;
            place.AnchorOffset = anchor.Value.Top - scrollY;
        }

        /// <summary>The card a key now stands for: the same card and printing, else the nearest surviving card of
        /// the same pile (-1 when the pile is gone).</summary>
        public static int Resolve(List<Laid> laid, string key, int pile, int index)
        {
            if (key == null) return -1;
            for (int i = 0; i < laid.Count; i++) if (laid[i].Key == key) return i;
            int best = -1, bestIndex = int.MaxValue;
            for (int i = 0; i < laid.Count; i++)
            {
                if (laid[i].Pile != pile) continue;
                int d = Mathf.Abs(laid[i].Index - Mathf.Min(index, int.MaxValue / 2));
                // the card that took its place, or the one just above when it was the last
                if (d < bestIndex || (d == bestIndex && laid[i].Index < laid[best].Index)) { best = i; bestIndex = d; }
            }
            return best;
        }

        /// <summary>The scroll that puts the anchored card back at its height, inside what the content allows.</summary>
        public static float Restore(PlaceInPiles place, List<Laid> laid, float contentH, float viewH)
        {
            float max = Mathf.Max(0, contentH - viewH);
            int i = Resolve(laid, place.AnchorKey, place.AnchorPile, place.AnchorIndex);
            float y = i >= 0 ? laid[i].Top - place.AnchorOffset : place.ScrollY;
            if (i >= 0)
            {
                place.AnchorKey = laid[i].Key;
                place.AnchorPile = laid[i].Pile;
                place.AnchorIndex = laid[i].Index;
            }
            return Mathf.Clamp(y, 0, max);
        }

        /// <summary>The focus follows its card, or the nearest one left in the same pile.</summary>
        public static int RestoreFocus(PlaceInPiles place, List<Laid> laid)
        {
            int i = Resolve(laid, place.FocusKey, place.FocusPile, place.FocusIndex);
            if (i < 0) { place.FocusKey = null; return -1; }
            place.FocusKey = laid[i].Key;
            place.FocusPile = laid[i].Pile;
            place.FocusIndex = laid[i].Index;
            return i;
        }

        static void SetFocus(PlaceInPiles place, Laid l)
        {
            place.FocusKey = l.Key;
            place.FocusPile = l.Pile;
            place.FocusIndex = l.Index;
        }

        void CaptureTable()
        {
            if (tableScroll == null || tableScroll.content == null || tableShownFor == null) return;
            Capture(PlaceFor(tablePlaces, tableShownFor), tableLaid, tableScroll.content.anchoredPosition.y, tableScroll.viewport.rect.height);
        }

        void CaptureList()
        {
            if (listScroll == null || listScroll.content == null || listShownFor == null) return;
            Capture(PlaceFor(listPlaces, listShownFor), listLaid, listScroll.content.anchoredPosition.y, listScroll.viewport.rect.height);
        }

        /// <summary>The table's focus ring around the card in focus (no raycasts: it never takes a click).</summary>
        void RingTable(int i)
        {
            if (tableRing != null) UnityEngine.Object.Destroy(tableRing.gameObject);
            tableRing = null;
            if (i < 0 || tableScroll == null) return;
            RectTransform slot;
            if (!tableSlots.TryGetValue(tableLaid[i].Key, out slot) || slot == null) return;
            tableRing = UIKit.Sliced("Focus", tableScroll.content, "ed_focus", Color.white);
            tableRing.raycastTarget = false;
            var rt = tableRing.rectTransform;
            rt.anchorMin = rt.anchorMax = slot.anchorMin;
            rt.pivot = slot.pivot;
            rt.anchoredPosition = slot.anchoredPosition;
            rt.sizeDelta = slot.sizeDelta + new Vector2(12, 12);
            rt.SetAsLastSibling();
        }
    }

    /// <summary>The search box's focus sound: once each time it takes the focus.</summary>
    public sealed class SearchFocusCue : MonoBehaviour, ISelectHandler, IDeselectHandler
    {
        public Action OnFocus;
        bool focused;
        public void OnSelect(BaseEventData e) { if (focused) return; focused = true; if (OnFocus != null) OnFocus(); }
        public void OnDeselect(BaseEventData e) { focused = false; }
    }
}

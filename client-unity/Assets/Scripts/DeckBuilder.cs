// Battle for the Planes - the deck editor. The card collection fills the left of the screen under a
// marble frieze that holds the search box and the filters; the deck stands on the right between two
// columns: its name and mana curve on top, the commander in an arched niche, the list below, and the
// buttons on the plinth. Every change is sent to the rules engine, which keeps the deck, applies
// Forge's deck rules and sends the whole state back (protocol 0.3: card_search, editor_open,
// editor_op, editor_save). Nothing here decides what is legal.
//
// This file: opening and closing, the frame, the collection and the deck panel.
// DeckBuilderPopups.cs: the filter drawer, menus, dialogs, statistics, printings and the table view.
// DeckBuilderCrafting.cs: the Craft button, the wildcards, craft mode and the craft windows.
// DeckBuilderMotion.cs: the Step 3.8 motion and sound, and how each answer is matched to what asked for it.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Planes
{
    public partial class DeckBuilder
    {
        // ----- the plan of the screen, in the 1920 x 1080 layout (0, 0 = middle)
        const float PanelX = 710, PanelW = 500, PanelLeft = 460;          // the deck, on the right
        const float LeftX = -250, LeftW = 1420;                           // the collection, on the left
        const float BarY = 504, GridTop = 427, GridBottom = -456, GridW = 1392;     // the Craft strip sits over GridTop
        const float ListX = 710, ListW = 458, ListBottom = -340;
        /// <summary>The deck laid out by cost (the table view) keeps one row of the collection above it, so cards
        /// can still be added while the deck is studied: SplitCols cards between GridTop and SplitY, the cost
        /// columns under it.</summary>
        const float SplitY = 120;
        const int SplitCols = 7;
        /// <summary>The deck's piles in the table view: from just under the seam to the foot of the screen.</summary>
        public const float TableTop = SplitY - 24, TableBottom = -504;
        /// <summary>The "No cards match" group, around the middle of the collection's band: its title, its line of
        /// explanation and the Clear button (each with its height).</summary>
        public const float EmptyTitleDy = 44, EmptyWhyDy = 6, EmptyButtonDy = -50;
        /// <summary>The table's "No cards in the deck yet" / "The sideboard is empty" group, around the middle of the piles.</summary>
        public const float PileEmptyTitleDy = 32, PileEmptyButtonDy = -36;

        /// <summary>The collection's band: from under the Craft strip down to the seam over the table (table view)
        /// or to the pager (the grid).</summary>
        public static float CollectionTop { get { return GridTop; } }
        public static float CollectionBottom(bool table) { return table ? SplitY : GridBottom; }

        /// <summary>Where the collection's empty message is centred: the middle of the band the collection has.</summary>
        public static float CollectionEmptyY(bool table) { return (CollectionTop + CollectionBottom(table)) / 2f; }

        /// <summary>Where the table's empty message is centred: the middle of the piles' area.</summary>
        public static float PileEmptyY() { return (TableTop + TableBottom) / 2f; }

        const string PrefSize = "planes.deckEditor.cardSize";

        readonly RectTransform layer;
        readonly Action<object> send;
        readonly Action<string, Color> toast;
        readonly Action<string> onClosed;
        string[] formats = { "Freeform", "Standard", "Pioneer", "Modern", "Legacy", "Vintage", "Pauper" };

        RectTransform root, grid, tableHolder, panel, notices, popups, tipLayer, drawer;
        Text countLabel, pageLabel, hintLabel, waitLabel;
        Button prevBtn, nextBtn, filterBtn, gridViewBtn, tableViewBtn;
        InputField searchBox;
        Ticker ticker;

        // the deck, as the engine last described it
        JObject deck;
        string savedId;
        bool opened, pasted, pasteOnOpen;
        /// <summary>Saves are numbered; Done closes the editor on the answer to its own save (closeOnSave), never
        /// on an earlier "Save now" still on its way. -1: nothing to close on.</summary>
        int saveSeq, closeOnSave = -1;
        /// <summary>This editor's number, sent with editor_open and echoed in every answer: an answer for an editor
        /// closed since is ignored.</summary>
        static int sessionSeq;
        int session;
        /// <summary>The draft's revision in the last state taken (an older state arriving late is ignored).</summary>
        int lastRevision = -1;
        /// <summary>Saves on their way, by request: each answer is acted on once, and an older answer never
        /// overwrites a newer one's news.</summary>
        sealed class SaveRequest { public string AsName; public bool Close; public int Revision; }
        readonly Dictionary<int, SaveRequest> pendingSaves = new Dictionary<int, SaveRequest>();
        int lastFailedSave = -1, lastGoodSave = -1;
        /// <summary>A save renamed the deck: (old id, new id). The menu moves the deck Play uses along with it.</summary>
        public Action<string, string> Renamed;
        string tab = "main";
        bool tableView;

        // what the collection shows
        string query = "";
        readonly HashSet<char> colors = new HashSet<char>();
        readonly HashSet<string> types = new HashSet<string>();
        readonly HashSet<int> manaValues = new HashSet<int>();
        readonly HashSet<string> rarities = new HashSet<string>();
        string setCode, setName;
        string sort = "name";
        bool descending, legalOnly = true, commandersOnly, inName = true, inType = true, inText = true;
        int offset, total, cols = 6, rows = 3, searchTag;
        /// <summary>The collection as it is shown now: the chosen card size, or one row over the deck's table.</summary>
        int Cols { get { return tableView ? SplitCols : cols; } }
        int Rows { get { return tableView ? 1 : rows; } }
        int PageSize { get { return Cols * Rows; } }
        float GridLow { get { return tableView ? SplitY : GridBottom; } }
        float searchAt = -1f, noticeUntil = -1f;
        JArray results;
        readonly List<Cell> cells = new List<Cell>();
        readonly Dictionary<char, Image> colorMarks = new Dictionary<char, Image>();
        readonly Dictionary<string, Image> typeMarks = new Dictionary<string, Image>();
        JArray allSets;

        // the large card beside the mouse
        CardFace preview;
        RectTransform previewNote, previewCrown;
        JObject previewCard;
        RectTransform previewOver;
        float previewAt = -1f;
        bool keysWork = true;

        class Cell
        {
            public RectTransform Root, Studs, Controls;
            public CardFace Face;
            public JObject Card;
            public Image Glow;
            public Text CountText;
            public Button Crown;
            public CellMotion Motion;
            public float Width, Height, EnteredAt = -1f;
        }

        public bool IsOpen { get { return root != null; } }

        public DeckBuilder(RectTransform layer, Action<object> send, Action<string, Color> toast, Action<string> onClosed)
        {
            this.layer = layer;
            this.send = send;
            this.toast = toast;
            this.onClosed = onClosed;
        }

        /// <summary>The 60-card formats the engine knows (from its welcome message).</summary>
        public void SetFormats(IEnumerable<string> list)
        {
            var f = list != null ? list.ToArray() : null;
            if (f != null && f.Length > 0) formats = f;
        }

        // ================================================================== opening and closing

        /// <summary>Opens a saved deck. A ready-made deck opens as your own copy of it.</summary>
        public void Open(string id)
        {
            Begin();
            send(new JObject { ["type"] = "editor_open", ["id"] = id, ["session"] = session });
        }

        /// <summary>Starts a new deck: kind "commander" or "constructed" (with a format); text (optional) is a pasted list.</summary>
        public void OpenNew(string kind, string format, string name, string text, bool pasteFirst = false)
        {
            Begin();
            pasteOnOpen = pasteFirst;
            pasted = !string.IsNullOrEmpty(text);           // a pasted list is worth asking about before leaving
            var m = new JObject { ["type"] = "editor_open", ["kind"] = kind, ["name"] = name, ["session"] = session };
            if (!string.IsNullOrEmpty(format)) m["format"] = format;
            if (!string.IsNullOrEmpty(text)) m["text"] = text;
            send(m);
        }

        void Begin()
        {
            if (root != null) UnityEngine.Object.Destroy(root.gameObject);
            deck = null;
            savedId = null;
            closeOnSave = -1;
            session = ++sessionSeq;
            lastRevision = -1;
            pendingSaves.Clear();
            lastFailedSave = lastGoodSave = -1;
            pendingOps.Clear();
            pendingCellPulse.Clear();
            gridLocked = false;
            lockedAt = dispatchedAt = -1f;
            gridGroup = null;
            pendingHint = null;
            tablePlaces.Clear(); listPlaces.Clear(); rowCopies.Clear(); tableSlots.Clear();
            tableLaid.Clear(); listLaid.Clear();
            tableScroll = listScroll = null;
            tableShownFor = listShownFor = null;
            tableRing = null;
            craftLive = bulkLive = 0;
            opened = false;
            pasted = false;
            pasteOnOpen = false;
            tab = "main";
            tableView = false;
            query = "";
            colors.Clear(); types.Clear(); manaValues.Clear(); rarities.Clear();
            setCode = setName = null;
            sort = "name";
            descending = false; legalOnly = true; commandersOnly = false; inName = inType = inText = true;
            offset = 0; total = 0; results = null;
            craftMode = false;
            SetSize(PlayerPrefs.GetInt(PrefSize, 1));
            BuildFrame();
        }

        void SetSize(int size)
        {
            switch (size)
            {
                case 0: cols = 5; rows = 2; break;      // large
                case 2: cols = 8; rows = 4; break;      // small
                default: cols = 6; rows = 3; break;
            }
        }

        /// <summary>Leaves the editor. id = the deck that was saved last (null if none).</summary>
        void Close()
        {
            send(new JObject { ["type"] = "editor_close" });
            Tips.Use(null);
            if (root != null) UnityEngine.Object.Destroy(root.gameObject);
            root = null;
            deck = null;
            if (onClosed != null) onClosed(savedId);
        }

        /// <summary>Messages from the engine while the editor is open. Returns true when the message was for the editor.</summary>
        /// <summary>For the checks only (null in play): sees each engine message first and may keep it, to hand it
        /// in later with Deliver (late, twice, or out of order).</summary>
        public static Func<DeckBuilder, JObject, bool> Intercept;

        /// <summary>Hands a kept message in, past Intercept.</summary>
        public bool Deliver(JObject msg)
        {
            var keep = Intercept;
            Intercept = null;
            try { return OnMessage(msg); }
            finally { Intercept = keep; }
        }

        public bool OnMessage(JObject msg)
        {
            if (root == null) return false;
            if (Intercept != null && Intercept(this, msg)) return true;
            CardImages.Learn(msg);                                              // where each card's picture is
            string type = msg.Value<string>("type");
            if ((type == "editor" || type == "editor_save_failed") && !ThisSession(msg)) return true;   // for an editor closed since
            switch (type)
            {
                case "editor":
                    OnEditor(msg);
                    return true;
                case "cards":
                    if (msg.Value<int?>("tag") == -searchTag)                   // the page after this one: fetch its pictures ahead
                    {
                        CardImages.Instance?.Prefetch(((msg["cards"] as JArray) ?? new JArray()).OfType<JObject>()
                            .Select(c => (c.Value<string>("name"), CardImages.SetOf(c))));
                        return true;
                    }
                    // an answer to an older search, or one that came while newer typing waits for its pause: the
                    // cards on show stay as they are (dimmed if they are stale)
                    if (!TakesPage(msg.Value<int?>("tag"), searchTag, searchAt > 0, sentIntent, intent)) return true;
                    results = msg["cards"] as JArray ?? new JArray();
                    total = msg.Value<int>("total");
                    offset = msg.Value<int>("offset");
                    ShowResults();
                    Unlock();
                    return true;
                case "printings":
                    ShowPrintings(msg);
                    return true;
                case "sets":
                    allSets = msg["sets"] as JArray;
                    return true;
                case "editor_text":
                    GUIUtility.systemCopyBuffer = msg.Value<string>("text") ?? "";
                    Notice("Decklist copied. Paste it anywhere with Ctrl+V.", Theme.Aether);
                    return true;
                case "editor_save_failed":
                    OnSaveFailed(msg);
                    return true;
                case "deck_error":
                case "error":
                    if (msg["opId"] != null) { pendingOps.Remove(msg.Value<int>("opId")); return true; }   // an edit the engine didn't know
                    if (gridLocked && searchAt < 0) Unlock();                    // a search that failed: the cards work again
                    closeOnSave = -1;
                    if (opened) Notice(msg.Value<string>("message"), Theme.Danger);
                    else toast(msg.Value<string>("message"), Theme.Danger);
                    if (!opened) Close();                                       // the deck could not be opened
                    return true;
            }
            return false;
        }

        /// <summary>An answer that carries an editor session belongs to this editor only if it is this one's.</summary>
        bool ThisSession(JObject msg)
        {
            var s = msg["session"];
            return s == null || s.Type == JTokenType.Null || s.Type != JTokenType.Integer || (int)s == session;
        }

        void OnEditor(JObject msg)
        {
            var d = msg["deck"] as JObject;
            if (d == null) return;
            int? revision = msg.Value<int?>("revision");
            // the answer to one of this editor's edits: acted on once, and only if the edit took effect
            PendingOp answered = null;
            int? opId = msg.Value<int?>("opId");
            if (opId != null && pendingOps.TryGetValue(opId.Value, out answered)) pendingOps.Remove(opId.Value);
            else answered = null;
            bool accepted = msg.Value<bool?>("accepted") == true;
            if (revision != null && opened && revision.Value < lastRevision)
            {
                // an older state arriving after a newer one: the deck on show stays the newer one, but what this
                // answer says is still heard, once (an edit that took effect, a save that was written)
                DeckCues.Cue lateCue = default(DeckCues.Cue);
                string lateName = answered != null && accepted ? CueFor(answered.Op, out lateCue) : null;
                if (lateName != null) PlayCue(lateName, lateCue);
                string late = msg.Value<string>("saved");
                if (late != null && !OnSaved(msg, late)) RefreshPanel();
                return;
            }
            if (revision != null) lastRevision = revision.Value;
            var before = answered != null && accepted ? CopiesByKey(deck) : null;
            bool first = !opened;
            bool hadCommander = deck != null && Commanders().Count > 0;
            deck = d;
            opened = true;
            if (first)
            {
                if (waitLabel != null) UnityEngine.Object.Destroy(waitLabel.gameObject);
                // a new Commander deck starts with choosing who leads it
                commandersOnly = IsCommander && Commanders().Count == 0 && CountOf("total") == 0;
                send(new JObject { ["type"] = "card_sets" });
            }
            else if (IsCommander && !hadCommander && Commanders().Count > 0 && commandersOnly)
            {
                commandersOnly = false;                                         // the commander is chosen: show every card again
                offset = 0;
            }

            string note = msg.Value<string>("note");
            if (!string.IsNullOrEmpty(note))
            {
                string level = msg.Value<string>("noteLevel");
                Notice(note, level == "error" ? Theme.Danger : level == "warning" ? Theme.Ember : Theme.Aether);
            }
            var warnings = msg["warnings"] as JArray;
            if (warnings != null && warnings.Count > 0) ShowNotes("Notes from the list", warnings.Select(w => (string)w).ToList());

            string saved = msg.Value<string>("saved");
            if (saved != null && OnSaved(msg, saved)) return;

            RefreshPanel();
            RefreshWallet();
            UpdateFilterMarks();
            if (tableView) BuildTable();
            if (before != null) Respond(answered, before, CopiesByKey(deck));
            if (searchAt < 0) Search();      // the collection marks what is in the deck: ask again (typing waiting for its pause asks itself)
            if (first && pasteOnOpen) ImportPopup();
        }

        /// <summary>A save's answer. Acted on once, for a request of this editor: the id and a rename move on, one
        /// 160 ms cue confirms it (before Done closes the editor; nothing waits for the sound). A late answer to an
        /// older save never hides a newer failure. Returns true when the editor closed.</summary>
        bool OnSaved(JObject msg, string saved)
        {
            int? request = msg.Value<int?>("request");
            SaveRequest asked = null;
            bool mine = request == null || pendingSaves.TryGetValue(request.Value, out asked);
            if (request != null && mine) pendingSaves.Remove(request.Value);
            if (!mine) return false;                                     // the same answer again: the state only
            savedId = saved;
            string renamedFrom = msg.Value<string>("renamedFrom");
            if (!string.IsNullOrEmpty(renamedFrom) && Renamed != null) Renamed(renamedFrom, saved);
            bool dirty = deck.Value<bool?>("dirty") == true;
            // a newer save answered already (its failure note stays, or it said "Saved" itself): this one is quiet
            bool older = request != null && (request.Value < lastFailedSave || request.Value < lastGoodSave);
            if (request != null) lastGoodSave = Mathf.Max(lastGoodSave, request.Value);
            if (ClosesOn(request, closeOnSave, dirty))
            {
                PlayCue("Saved", DeckCues.Saved);
                Close();
                return true;
            }
            if (request != null && request.Value == closeOnSave)
            {
                // Done's save answered, but the deck changed while it was on its way: stay, and Done works again
                closeOnSave = -1;
                PlayCue("Saved", DeckCues.Saved);
                Notice("Saved \"" + deck.Value<string>("name") + "\". You changed it since: press Done to save that too.", Theme.Aether);
                return false;
            }
            if (older) return false;
            PlayCue("Saved", DeckCues.Saved);
            Notice("Saved \"" + deck.Value<string>("name") + "\"", Theme.Aether);
            return false;
        }

        /// <summary>A save that failed: nothing was written and nothing was lost (the draft and its id are as they
        /// were). Its note stays, once; a pending Done is let go so that it can be pressed again.</summary>
        void OnSaveFailed(JObject msg)
        {
            int? request = msg.Value<int?>("request");
            if (request != null)
            {
                if (!pendingSaves.Remove(request.Value)) return;             // the same failure again: silent
                if (request.Value == closeOnSave) closeOnSave = -1;
                if (request.Value < lastGoodSave) return;                     // a newer save has succeeded since
                lastFailedSave = Mathf.Max(lastFailedSave, request.Value);
            }
            else closeOnSave = -1;
            Refusal(msg.Value<string>("message") ?? "Couldn't save the deck. Try again.");
        }

        /// <summary>Sends a save, numbered. asName: save a copy under that name. close: Done, leave on its answer.</summary>
        void SendSave(string asName = null, bool close = false)
        {
            saveSeq++;
            pendingSaves[saveSeq] = new SaveRequest { AsName = asName, Close = close, Revision = lastRevision };
            var m = new JObject { ["type"] = "editor_save", ["request"] = saveSeq, ["revision"] = lastRevision };
            if (asName != null) m["as"] = asName;
            if (close) closeOnSave = saveSeq;
            send(m);
        }

        /// <summary>Whether a save's answer is the one Done waits for: the same request, and the deck it reports is
        /// clean (nothing changed after that save was asked for).</summary>
        public static bool ClosesOn(int? answered, int waitingFor, bool dirty)
        {
            return waitingFor >= 0 && answered == waitingFor && !dirty;
        }

        // ================================================================== deck facts

        bool IsCommander { get { return deck != null && deck.Value<string>("kind") == "commander"; } }

        int CountOf(string what)
        {
            var c = deck != null ? deck["counts"] as JObject : null;
            return c != null ? (c.Value<int?>(what) ?? 0) : 0;
        }

        List<string> Commanders()
        {
            var a = deck != null ? deck["commanders"] as JArray : null;
            return a != null ? a.Select(c => (string)c).ToList() : new List<string>();
        }

        IEnumerable<JObject> Section(string name)
        {
            var s = deck != null ? deck["sections"] as JObject : null;
            var a = s != null ? s[name] as JArray : null;
            return a != null ? a.OfType<JObject>() : Enumerable.Empty<JObject>();
        }

        void Op(string op, JObject card = null, string section = null, Action<JObject> more = null)
        {
            int id = ++opSeq;
            pendingOps[id] = new PendingOp
            {
                Op = op, Name = card != null ? card.Value<string>("name") : null, Set = card != null ? CardImages.SetOf(card) : null,
                Section = section, At = Time.unscaledTime,
            };
            var m = new JObject { ["type"] = "editor_op", ["op"] = op, ["opId"] = id };
            if (card != null)
            {
                m["card"] = card.Value<string>("name");
                m["set"] = CardImages.SetOf(card);   // "SET#number": this exact version of the card
            }
            if (section != null) m["section"] = section;
            if (more != null) more(m);
            send(m);
        }

        /// <summary>Is there something to lose by leaving? A ready-made deck that was only looked at, a new deck
        /// nothing was put in, or one whose every change was undone again, is not worth asking about.</summary>
        bool Unsaved
        {
            get
            {
                if (deck == null || deck.Value<bool?>("dirty") != true) return false;
                return pasted || deck.Value<bool?>("canUndo") == true || !string.IsNullOrEmpty(deck.Value<string>("id"));
            }
        }

        void Add(JObject card, string section = null) { Op("add", card, section ?? tab); }

        /// <summary>Takes one copy out: from the tab that is showing if it holds one, else from the other.</summary>
        void RemoveFromDeck(JObject card)
        {
            int inMain = card.Value<int?>("inMain") ?? 0, inSide = card.Value<int?>("inSide") ?? 0;
            string from = tab == "sideboard" ? (inSide > 0 ? "sideboard" : "main") : (inMain > 0 ? "main" : "sideboard");
            if (inMain + inSide == 0)
            {
                if (card.Value<bool?>("isCommander") == true) Op("uncommander", card);
                return;
            }
            Op("remove", card, from);
        }

        // ================================================================== the frame

        void BuildFrame()
        {
            root = UIKit.Rect("DeckBuilder", layer).Fill();
            var night = UIKit.Panel("Night", root, new Color32(8, 10, 24, 255));
            night.rectTransform.Fill();
            if (Skin.Has("vignette"))
            {
                var v = UIKit.Panel("Vignette", root, new Color(1, 1, 1, 0.8f), Skin.Sprite("vignette"));
                v.raycastTarget = false;
                v.rectTransform.Fill();
            }
            var glow = UIKit.Panel("Moonlight", root, new Color(0.45f, 0.62f, 0.95f, 0.10f), Skin.Sprite("glow"));
            glow.raycastTarget = false;
            glow.rectTransform.Place(LeftX, 120, 1900, 1300);

            grid = UIKit.Rect("Collection", root).Fill();
            tableHolder = UIKit.Rect("Table", root).Fill();
            tableHolder.gameObject.SetActive(false);

            prevBtn = PageArrow("Previous", LeftX - 148, "back", () => Page(-1));
            nextBtn = PageArrow("Next", LeftX + 148, "next", () => Page(1));
            var pager = UIKit.Sliced("Pager", root, "ed_page", Color.white);
            pager.rectTransform.Place(LeftX, -493, 215, 46);
            pager.raycastTarget = false;
            pageLabel = UIKit.Title("Page", pager.transform, "", 19, Stone.GoldText, TextAnchor.MiddleCenter);
            pageLabel.rectTransform.Fill(4);
            Stone.Moulding("Rule", pager.transform, "ed_fillet", 420, 0, 436, 2);
            hintLabel = UIKit.Label("Hint", root, "", 15, new Color(0.65f, 0.66f, 0.78f, 0.75f), TextAnchor.MiddleLeft, FontStyle.Italic);
            hintLabel.rectTransform.Place(-678, -493, 435, 34);
            hintLabel.resizeTextForBestFit = true;
            hintLabel.resizeTextMinSize = 11;
            hintLabel.resizeTextMaxSize = 14;

            BuildBar();
            BuildWallet();

            // the deck's wall, and the entablature over the whole screen
            var wall = UIKit.Panel("Wall", root, Stone.Deep);
            wall.rectTransform.Place(PanelX, 0, PanelW, 1080);
            var seam = UIKit.Panel("Seam", root, new Color(0, 0, 0, 0.55f), MenuKit.FadeUp);
            seam.raycastTarget = false;
            seam.rectTransform.Place(PanelLeft - 12, -40, 992, 24);
            seam.rectTransform.localEulerAngles = new Vector3(0, 0, 90);        // a shadow the wall casts to its left
            Stone.Slab("Plinth", root, PanelX, -448, PanelW, 184, 0.62f);
            Stone.Moulding("PlinthFillet", root, "ed_fillet", PanelX, -356, PanelW, 4);
            foreach (int side in new[] { -1, 1 })
            {
                var line = UIKit.Panel("Rail", root, new Color32(182, 144, 83, 170));
                line.raycastTarget = false;
                line.rectTransform.Place(PanelX + side * 241, 0, 1, 1070);
                var corner = UIKit.Panel("Corner", root, Color.white, Skin.Sprite("ed_corner"));
                corner.raycastTarget = false;
                corner.rectTransform.Place(PanelX + side * 198, -489, 96, 96);
                corner.rectTransform.localScale = new Vector3(-side, -1, 1);
            }

            panel = UIKit.Rect("Deck", root).Fill();
            notices = UIKit.Rect("Notices", root).Fill();
            popups = UIKit.Rect("Popups", root).Fill();
            tipLayer = UIKit.Rect("Tips", root).Fill();
            Tips.Use(tipLayer);

            waitLabel = UIKit.Label("Opening", root, "Opening the deck...", 24, Theme.Text);
            waitLabel.rectTransform.Place(LeftX, 0, 800, 40);

            ticker = root.gameObject.AddComponent<Ticker>();
            ticker.Tick = Tick;
            Arrive(root, 0.20f, 0f);
        }

        /// <summary>A short message over the foot of the collection. (The app's own messages appear at the top
        /// of the screen, where they would cover the search bar.)</summary>
        /// <summary>lasting: a refusal or a failed write, whose text stays until something else is said (it gets a
        /// 120 ms accent instead of going away after a few seconds).</summary>
        void Notice(string text, Color color, bool lasting = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            Say("notice:" + text);
            if (notices == null) { toast(text, color); return; }
            UIKit.Clear(notices);
            var p = Stone.Plate("Notice", notices, new Color32(10, 12, 30, 248));
            p.raycastTarget = false;
            p.rectTransform.Place(LeftX, -458, Mathf.Clamp(84 + text.Length * 9.2f, 300, 1040), 46);
            var bar = MenuKit.RoundPanel("Accent", p.transform, color);
            bar.raycastTarget = false;
            bar.rectTransform.anchorMin = bar.rectTransform.anchorMax = new Vector2(0, 0.5f);
            bar.rectTransform.sizeDelta = new Vector2(6, 26);
            bar.rectTransform.anchoredPosition = new Vector2(16, 0);
            var t = UIKit.Label("Text", p.transform, text, 18, Theme.Text);
            t.rectTransform.Fill(6);
            t.rectTransform.offsetMin = new Vector2(30, 4);
            t.rectTransform.offsetMax = new Vector2(-18, -4);
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 13;
            t.resizeTextMaxSize = 18;
            if (lasting)
            {
                noticeUntil = -1f;
                if (!Calm) bar.gameObject.AddComponent<AccentFlare>().Begin();
            }
            else
            {
                Arrive(p, 0.16f, -8f);
                noticeUntil = Time.unscaledTime + 4.5f;
            }
        }

        Button PageArrow(string name, float x, string icon, Action onClick)
        {
            var img = UIKit.Sliced(name, root, "ed_page", Color.white);
            img.rectTransform.Place(x, -493, 62, 46);
            var b = img.gameObject.AddComponent<Button>();
            var c = b.colors;
            c.normalColor = new Color(0.92f, 0.92f, 0.92f, 1);
            c.highlightedColor = Color.white;
            c.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1);
            c.disabledColor = new Color(0.5f, 0.5f, 0.55f, 0.35f);
            b.colors = c;
            var ic = UIKit.Icon("Icon", img.transform, icon, Stone.GoldText, 26);
            ic.rectTransform.anchoredPosition = new Vector2(icon == "back" ? -2 : 2, 0);
            b.onClick.AddListener(() => onClick());
            img.gameObject.AddComponent<HoverPop>().Scale = 1.08f;
            return b;
        }

        static readonly string[] TypeNames = { "Creatures", "Planeswalkers", "Instants", "Sorceries", "Artifacts", "Enchantments", "Lands" };
        static readonly string[] TypeIcons = { "t_creature", "t_walker", "t_instant", "t_sorcery", "t_artifact", "t_enchantment", "t_land" };
        static readonly string[] ColorNames = { "White", "Blue", "Black", "Red", "Green", "Colorless", "Multicolor only" };

        void BuildBar()
        {
            Stone.Slab("Frieze", root, LeftX, BarY, LeftW, 64);
            Stone.Moulding("ToolbarRule", root, "ed_fillet", LeftX, 470, LeftW, 3);

            Stone.IconButton("Back", root, "back", -926, BarY, 46, AskLeave, "Back to your decks");

            var well = Stone.Inset("SearchWell", root, -716, BarY, 348, 46);
            searchBox = MenuKit.Input("Search", well.transform, "Search cards", 20);
            searchBox.GetComponent<Image>().color = new Color(0, 0, 0, 0.001f);
            var srt = searchBox.GetComponent<RectTransform>();
            srt.Fill(2);
            srt.offsetMin = new Vector2(32, 2);
            srt.offsetMax = new Vector2(-4, -2);
            // the text and its hint get the box's whole height (the box is thinner than MenuKit's usual inputs)
            foreach (var g in new[] { searchBox.textComponent, (Text)searchBox.placeholder })
            {
                g.rectTransform.offsetMin = new Vector2(14, 2);
                g.rectTransform.offsetMax = new Vector2(-6, -2);
            }
            searchBox.onValueChanged.AddListener(v =>
            {
                if ((v ?? "") == query) return;
                query = v ?? "";
                Invalidate();                                   // the cards on show are for the old words now
                searchAt = Time.unscaledTime + TypingPause;     // wait for a pause in the typing
            });
            searchBox.gameObject.AddComponent<SearchFocusCue>().OnFocus = () => PlayCue("FocusSearch", DeckCues.FocusSearch);
            var glass = UIKit.Icon("Glass", well.transform, "search", Theme.TextDim, 22);
            glass.raycastTarget = false;
            glass.rectTransform.Place(-148, 0, 22, 22);

            string cs = "WUBRGCM";
            colorMarks.Clear();
            for (int i = 0; i < cs.Length; i++)
            {
                char c = cs[i];
                var socket = UIKit.Panel("Color" + c, root, Stone.Socket, Theme.Round);
                socket.rectTransform.Place(-510 + i * 46, BarY, 42, 42);
                Image mark;
                if (c == 'M') mark = UIKit.Icon("Mark", socket.transform, "t_multi", Theme.Brass, 26);
                else
                {
                    mark = UIKit.Panel("Mark", socket.transform, Color.white, MenuKit.Mana(c));
                    mark.raycastTarget = false;
                    mark.rectTransform.Place(0, 0, 35, 35);
                }
                mark.rectTransform.anchoredPosition = Vector2.zero;
                colorMarks[c] = mark;
                var b = socket.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() =>
                {
                    if (!colors.Remove(c)) colors.Add(c);
                    UpdateFilterMarks();
                    NewSearch();
                });
                Tips.Attach(socket, ColorNames[i]);
            }

            typeMarks.Clear();
            for (int i = 0; i < TypeNames.Length; i++)
            {
                string t = TypeNames[i];
                var plate = Stone.Plate("Type" + t, root, Stone.Socket);
                plate.rectTransform.Place(-187 + i * 44, BarY, 42, 42);
                var ic = UIKit.Icon("Icon", plate.transform, TypeIcons[i], Theme.Brass, 26);
                ic.rectTransform.anchoredPosition = Vector2.zero;
                typeMarks[t] = plate;
                var b = plate.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() =>
                {
                    if (!types.Remove(t)) types.Add(t);
                    UpdateFilterMarks();
                    NewSearch();
                });
                Tips.Attach(plate, t);
            }

            filterBtn = Stone.TextButton("Filters", root, "Filters", 178, BarY, 128, 44, ToggleDrawer, "filter");
            gridViewBtn = Stone.IconButton("ViewCollection", root, "grid", 276, BarY, 44, () => SetTableView(false), "The card collection");
            tableViewBtn = Stone.IconButton("ViewTable", root, "table", 324, BarY, 44, () => SetTableView(true), "Your deck laid out by cost");
            var found = Stone.Plate("Results", root, Stone.Socket);
            found.rectTransform.Place(400, BarY, 86, 44);
            Stone.Trim(found.transform);
            countLabel = UIKit.Label("Found", found.transform, "", 18, Stone.GoldText, TextAnchor.MiddleCenter, FontStyle.Bold);
            countLabel.rectTransform.Fill(5);
            countLabel.resizeTextForBestFit = true;
            countLabel.resizeTextMinSize = 11;
            countLabel.resizeTextMaxSize = 18;
            Tips.Attach(found, "Cards matching the current filters");
            UpdateFilterMarks();
        }

        /// <summary>How many of the drawer's filters are in use (shown on the Filters button).</summary>
        int ExtraFilters()
        {
            int n = manaValues.Count + rarities.Count;
            if (setCode != null) n++;
            if (!legalOnly) n++;
            if (commandersOnly) n++;
            if (!(inName && inType && inText)) n++;
            return n;
        }

        void UpdateFilterMarks()
        {
            foreach (var kv in colorMarks)
            {
                if (kv.Value == null) continue;
                bool on = colors.Contains(kv.Key);
                var socket = kv.Value.transform.parent.GetComponent<Image>();
                socket.color = on ? MenuKit.TealBright : Stone.Socket;
                var col = kv.Key == 'M' ? Theme.Brass : Color.white;
                kv.Value.color = colors.Count == 0 || on ? col : new Color(col.r, col.g, col.b, 0.38f);
                kv.Value.transform.localScale = on ? Vector3.one * 1.12f : Vector3.one;
            }
            foreach (var kv in typeMarks)
            {
                if (kv.Value == null) continue;
                bool on = types.Contains(kv.Key);
                kv.Value.color = on ? MenuKit.TealBright : Stone.Socket;
                var ic = kv.Value.transform.Find("Icon").GetComponent<Image>();
                ic.color = on ? Color.white : types.Count == 0 ? Theme.Brass : new Color(Theme.Brass.r, Theme.Brass.g, Theme.Brass.b, 0.5f);
            }
            if (filterBtn != null)
            {
                int n = ExtraFilters();
                UIKit.SetButtonText(filterBtn, n > 0 ? "Filters  ·  " + n : "Filters");
                filterBtn.GetComponent<Image>().color = n > 0 || drawer != null ? MenuKit.Teal : Stone.Socket;
                filterBtn.GetComponentInChildren<Text>().color = n > 0 || drawer != null ? Color.white : Theme.Brass;
            }
            if (gridViewBtn != null)
            {
                gridViewBtn.transform.Find("Trim").GetComponent<Image>().sprite = Skin.Sprite(tableView ? "ed_trim" : "ed_active");
                tableViewBtn.transform.Find("Trim").GetComponent<Image>().sprite = Skin.Sprite(tableView ? "ed_active" : "ed_trim");
                gridViewBtn.GetComponent<Image>().color = tableView ? Stone.Socket : MenuKit.Teal;
                tableViewBtn.GetComponent<Image>().color = tableView ? MenuKit.Teal : Stone.Socket;
            }
        }

        // ================================================================== the collection

        void NewSearch()
        {
            offset = 0;
            Invalidate();
            Search();
        }

        void Search()
        {
            if (!opened) return;
            searchTag++;
            sentIntent = intent;                 // this request answers what the player asked for so far
            dispatchedAt = Time.unscaledTime;
            var m = new JObject
            {
                ["type"] = "card_search", ["tag"] = searchTag, ["q"] = query,
                ["colors"] = new string(colors.ToArray()),
                ["types"] = new JArray(types.ToArray()),
                ["mv"] = new JArray(manaValues.ToArray()),
                ["rarities"] = new JArray(rarities.ToArray()),
                ["sort"] = sort, ["desc"] = descending, ["legalOnly"] = legalOnly, ["commandersOnly"] = commandersOnly,
                ["inName"] = inName, ["inType"] = inType, ["inText"] = inText,
                ["offset"] = offset, ["limit"] = PageSize,
            };
            if (setCode != null) m["set"] = setCode;
            if (craftMode) m["unowned"] = true;          // craft mode shows the cards you don't have too
            send(m);
            lastSearch = m;
        }

        JObject lastSearch;

        /// <summary>Asks for the page after the one shown, only to fetch its pictures while this page is looked at.</summary>
        void SearchAhead()
        {
            if (lastSearch == null || offset + PageSize >= total) return;
            var m = (JObject)lastSearch.DeepClone();
            m["tag"] = -searchTag;
            m["offset"] = offset + PageSize;
            send(m);
        }

        void Page(int delta)
        {
            if (total == 0 || gridLocked) return;     // the page on show is stale: nothing to page from yet
            int size = PageSize;
            int next = Mathf.Clamp(offset + delta * size, 0, Mathf.Max(0, ((total - 1) / size) * size));
            if (next == offset) return;
            offset = next;
            Invalidate();
            Search();
        }

        void ShowResults()
        {
            int size = PageSize;
            countLabel.text = total.ToString("N0");
            int pages = Mathf.Max(1, (total + size - 1) / size);
            pageLabel.text = total == 0 ? "" : "Page " + (offset / size + 1).ToString("N0") + " of " + pages.ToString("N0");
            prevBtn.interactable = offset > 0;
            nextBtn.interactable = offset + size < total;
            bool pickLeader = IsCommander && Commanders().Count == 0 && commandersOnly;
            hintLabel.text = craftMode ? "Click a card to craft it  ·  Greyed cards are not in your collection"
                : tableView ? (total > size ? "Page " + (offset / size + 1).ToString("N0") + " of " + pages.ToString("N0") + "  ·  " : "")
                              + "Click above to add  ·  Click below to take out, right-click for more"
                : pickLeader ? "Click a card to make it your commander"
                : "Click a card to add it  ·  Right-click to take a copy out";

            // the same cards as before (the deck changed, not the page): only the marks need redrawing
            bool same = cells.Count == results.Count && cells.Count > 0;
            for (int i = 0; same && i < cells.Count; i++)
                same = cells[i].Root != null && cells[i].Card.Value<string>("name") == results[i].Value<string>("name")
                       && cells[i].Card.Value<string>("set") == results[i].Value<string>("set");
            if (same)
            {
                for (int i = 0; i < cells.Count; i++)
                {
                    cells[i].Card = (JObject)results[i];
                    Mark(cells[i]);
                    // an accepted edit's card: its marks pulse now that they show the new count
                    if (pendingCellPulse.Remove(cells[i].Card.Value<string>("name") ?? "")) { Pulse(cells[i].Studs); Pulse(cells[i].CountText.transform); }
                }
                pendingCellPulse.Clear();
                return;
            }

            UIKit.Clear(grid);
            cells.Clear();
            HidePreview();
            pendingCellPulse.Clear();
            pointerAtBuild = PointerPosition();             // cards built under a resting pointer make no sound
            if (results.Count == 0)
            {
                // in the collection's own band: the whole left side, or the one row over the deck's table, so it
                // never meets the table's own "the sideboard is empty" further down
                float cy = CollectionEmptyY(tableView);
                var none = UIKit.Label("None", grid, "No cards match.", 26, Theme.Text);
                none.rectTransform.Place(LeftX, cy + EmptyTitleDy, 800, 40);
                var why = UIKit.Label("Why", grid, legalOnly ? "Only cards this deck can use are shown. Change that under Filters, or clear the filters."
                    : "Try fewer filters or another word.", 18, Theme.TextDim);
                why.rectTransform.Place(LeftX, cy + EmptyWhyDy, 900, 30);
                var clear = MenuKit.Btn("Clear", grid, "Clear the filters", ResetFilters, 20);
                clear.GetComponent<RectTransform>().Place(LeftX, cy + EmptyButtonDy, 240, 50);
                return;
            }

            int cols = Cols;
            float gridWidth = tableView ? 1264 : GridW;
            float pitchX = gridWidth / cols, pitchY = (GridTop - GridLow) / Rows;
            float w = Mathf.Min(pitchX - 10, (pitchY - 16) * 200f / 280f), h = w * 280f / 200f;
            var faces = new List<KeyValuePair<CardFace, JObject>>();
            for (int i = 0; i < results.Count; i++)
            {
                var card = (JObject)results[i];
                float x = LeftX - gridWidth / 2 + pitchX * (i % cols + 0.5f);
                float y = GridTop - pitchY * (i / cols + 0.5f);
                var cell = BuildCell(card, x, y, w, h);
                cells.Add(cell);
                faces.Add(new KeyValuePair<CardFace, JObject>(cell.Face, card));
            }
            FetchFaces(faces);
            SearchAhead();
        }

        Cell BuildCell(JObject card, float x, float y, float w, float h)
        {
            var cell = new Cell { Card = card, Width = w, Height = h };
            cell.Root = UIKit.Rect("Card", grid).Place(x, y, w, h + 12);
            var hit = UIKit.Panel("Hit", cell.Root, new Color(0, 0, 0, 0.001f));
            hit.rectTransform.Fill();
            cell.Glow = UIKit.Sliced("Focus", cell.Root, "ed_focus", Color.white);
            cell.Glow.raycastTarget = false;
            cell.Glow.rectTransform.Place(0, -13, w + 13, h + 13);         // around the card, not the diamonds over it
            cell.Face = new CardFace("Face", cell.Root, w);
            cell.Face.Root.Place(0, -13, w, h);
            // the four diamonds over the card: the copies you own (craft mode) or have in the deck
            cell.Studs = UIKit.Rect("Studs", cell.Root).Place(0, h / 2 + 2, w, 18);

            // what appears under the mouse: take one out, the count, add one; and the crown
            cell.Controls = UIKit.Rect("Controls", cell.Root).Place(0, -13 - h / 2 + 24, w - 14, 36);
            var bar = Stone.Plate("Bar", cell.Controls, new Color32(8, 10, 24, 236));
            bar.raycastTarget = false;
            bar.rectTransform.Fill();
            Stone.IconButton("TakeOne", cell.Controls, "minus", -(w - 14) / 2 + 20, 0, 30, () => { if (!gridLocked) RemoveFromDeck(cell.Card); });
            Stone.IconButton("AddOne", cell.Controls, "plus", (w - 14) / 2 - 20, 0, 30, () => { if (!gridLocked) Add(cell.Card); });
            cell.CountText = UIKit.Label("InDeck", cell.Controls, "", 15, Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            cell.CountText.rectTransform.Place(0, 0, w - 90, 30);
            cell.Controls.gameObject.SetActive(false);
            cell.Crown = Stone.IconButton("Crown", cell.Root, "crown", -w / 2 + 24, -13 + h / 2 - 24, 36, () => { if (!gridLocked) Op("commander", cell.Card); });
            cell.Crown.gameObject.SetActive(false);
            // its tip says what pressing it will do, as the engine worked it out: lead, add a partner or replace
            var crownHot = Hot.On(cell.Crown);
            crownHot.Enter += () => Tips.Show((RectTransform)cell.Crown.transform, CrownDetail(cell.Card));
            crownHot.Exit += Tips.Hide;

            var hot = Hot.On(cell.Root);
            hot.Left = () =>
            {
                if (gridLocked) return;                          // a stale card: nothing until the latest page
                if (craftMode && cell.Card["owned"] != null) { CraftPopup(cell.Card); return; }
                bool pickLeader = IsCommander && Commanders().Count == 0 && commandersOnly;
                if (pickLeader && cell.Card.Value<bool?>("canCommand") == true) Op("commander", cell.Card);
                else Add(cell.Card);
            };
            hot.Right = () => { if (!gridLocked) RemoveFromDeck(cell.Card); };
            hot.Scroll = d => Page(d > 0 ? -1 : 1);
            hot.Enter = () =>
            {
                if (cell.Root == null || gridLocked) return;
                float now = Time.unscaledTime;
                bool real = PointerMovedSinceBuild() && now - cell.EnteredAt > 0.075f;
                cell.EnteredAt = now;
                cell.Root.SetAsLastSibling();
                cell.Controls.gameObject.SetActive(true);
                cell.Glow.gameObject.SetActive(true);
                cell.Motion.Light(1f);                           // the highlight comes up over 80 ms
                cell.Crown.gameObject.SetActive(CanCrown(cell.Card));
                QueuePreview(cell.Card, cell.Face.Root, PreviewDelay);
                if (real) PlayCue("CardEnter", DeckCues.CardEnter);
            };
            hot.Exit = () =>
            {
                if (cell.Root == null) return;
                cell.Controls.gameObject.SetActive(false);
                cell.Crown.gameObject.SetActive(false);
                cell.Motion.StopFade();
                UpdateFocus(cell);
                HidePreview();
            };
            cell.Motion = cell.Root.gameObject.AddComponent<CellMotion>();
            cell.Motion.Glow = cell.Glow;
            Mark(cell);
            return cell;
        }

        bool CanCrown(JObject card)
        {
            return IsCommander && card.Value<bool?>("canCommand") == true && card.Value<bool?>("isCommander") != true;
        }

        /// <summary>The crown's action in a word or two, from the engine's "crown" on the card: "Add partner" when
        /// the card would join the seated commander, "Replace commander" when the seated ones would move into the deck.</summary>
        public static string CrownLabel(JObject card)
        {
            switch (card != null ? card.Value<string>("crown") : null)
            {
                case "partner": return "Add partner";
                case "replace": return "Replace commander";
                default: return "Make this your commander";
            }
        }

        /// <summary>The crown's action with the leaders it affects named ("Replace commander: Ghalta, Primal Hunger
        /// moves into the deck").</summary>
        public static string CrownDetail(JObject card)
        {
            var leaders = card != null && card["leaders"] is JArray a ? a.Select(x => (string)x).Where(x => !string.IsNullOrEmpty(x)).ToList() : new List<string>();
            string names = leaders.Count == 0 ? null : leaders.Count == 1 ? leaders[0]
                : string.Join(", ", leaders.Take(leaders.Count - 1)) + " and " + leaders[leaders.Count - 1];
            switch (card != null ? card.Value<string>("crown") : null)
            {
                case "partner": return names == null ? "Add partner" : "Add partner: leads beside " + names;
                case "replace": return names == null ? "Replace commander" : "Replace commander: " + names + (leaders.Count > 1 ? " move" : " moves") + " into the deck";
                default: return "Make this your commander";
            }
        }

        static void UpdateFocus(Cell cell)
        {
            bool bright = cell.Controls.gameObject.activeSelf || cell.Card.Value<bool?>("isCommander") == true;
            bool included = (cell.Card.Value<int?>("inMain") ?? 0) + (cell.Card.Value<int?>("inSide") ?? 0) > 0;
            cell.Glow.gameObject.SetActive(bright || included);
            cell.Glow.color = bright ? Color.white : new Color(1, 1, 1, 0.42f);
        }

        /// <summary>What goes over a collection card: the copies owned (craft mode), the copies in the deck, or nothing.</summary>
        public enum StudKind { None, Deck, Owned }

        /// <summary>Copies of a card the deck holds: the 99 (or 60), the sideboard and the commander's seat, which
        /// counts once.</summary>
        public static int InDeck(JObject card)
        {
            int n = (card.Value<int?>("inMain") ?? 0) + (card.Value<int?>("inSide") ?? 0);
            return n + (card.Value<bool?>("isCommander") == true ? 1 : 0);
        }

        /// <summary>Which marks a collection card gets. In craft mode every card the collection limits (it has an
        /// "owned" count: not basic lands) shows its owned copies, even when one copy is all it may have. Out of craft
        /// mode a card allowed only once, with at most that one in the deck, needs no studs: its count says it.</summary>
        public static StudKind Studs(JObject card, bool craft)
        {
            if (craft && card["owned"] != null && card["owned"].Type != JTokenType.Null) return StudKind.Owned;
            int max = card.Value<int?>("max") ?? 4;
            return max == 1 && InDeck(card) <= 1 ? StudKind.None : StudKind.Deck;
        }

        /// <summary>Draws what the deck holds of a collection card: the studs under it, its glow, its count.</summary>
        void Mark(Cell cell)
        {
            var card = cell.Card;
            int inMain = card.Value<int?>("inMain") ?? 0, inSide = card.Value<int?>("inSide") ?? 0;
            bool leads = card.Value<bool?>("isCommander") == true;
            int have = InDeck(card);
            int max = card.Value<int?>("max") ?? 4;
            string issue = card.Value<string>("issue");
            UpdateFocus(cell);
            cell.Face.Dim(issue != null);
            cell.CountText.text = leads ? "Commander" : have == 0 ? (issue ?? "Not in the deck") : inSide > 0 && inMain > 0 ? inMain + " + " + inSide + " side"
                : inSide > 0 ? inSide + " in sideboard" : inMain + " in the deck";
            cell.CountText.color = issue != null && have == 0 ? Theme.Ember : Theme.Text;

            UIKit.Clear(cell.Studs);
            var kind = Studs(card, craftMode);
            if (kind == StudKind.Owned) { MarkCraft(cell); return; }
            if (kind == StudKind.None) return;
            if (max <= 4)
            {
                float size = 10, step = 14, x0 = -(max - 1) * step / 2;
                for (int i = 0; i < max; i++)
                {
                    Color c = i < (leads ? 1 : inMain) ? Theme.Brass : i < have ? Theme.Aether : (Color)new Color32(44, 49, 92, 255);
                    if (have > max) c = Theme.Danger;
                    var stud = UIKit.Panel("Stud", cell.Studs, c, Theme.Round);
                    stud.raycastTarget = false;
                    stud.rectTransform.Place(x0 + i * step, 0, size, size);
                }
            }
            else if (have > 0)
            {
                var t = UIKit.Label("Many", cell.Studs, "×" + have, 12, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
                t.rectTransform.Fill();
            }
        }

        void ResetFilters()
        {
            if (searchBox != null) searchBox.text = "";
            query = "";
            colors.Clear(); types.Clear(); manaValues.Clear(); rarities.Clear();
            setCode = setName = null;
            commandersOnly = false;
            legalOnly = true;
            inName = inType = inText = true;
            searchAt = -1;
            UpdateFilterMarks();
            if (drawer != null) BuildDrawer();
            NewSearch();
        }

        // ================================================================== the deck panel

        static readonly Color GoodInk = new Color32(110, 231, 203, 255), BadInk = new Color32(255, 136, 136, 255), WarnInk = new Color32(255, 194, 101, 255);

        void RefreshPanel()
        {
            if (panel == null || deck == null) return;
            CaptureList();          // the list being replaced keeps its place under its own section (not the one shown next)
            listScroll = null;
            UIKit.Clear(panel);
            Tips.Hide();

            // ---- header: the name (click to rename), the format and the count, the colors
            bool cmd = IsCommander;
            var leaders = cmd ? Section("commander").ToList() : new List<JObject>();
            HeaderArt(leaders);

            var name = UIKit.Title("DeckName", panel, deck.Value<string>("name"), 30, Stone.GoldText, TextAnchor.MiddleLeft);
            name.rectTransform.Place(ListLeft + 156, 508, 312, 52);
            name.raycastTarget = true;
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 14;
            name.resizeTextMaxSize = 30;
            Hot.On(name).Left = RenamePopup;
            Tips.Attach(name, name.text + "  •  Click to rename");
            var pencil = UIKit.Icon("Rename", panel, "pencil", Stone.GoldText, 20);
            pencil.rectTransform.anchoredPosition = new Vector2(ListLeft + 326, 508);
            pencil.raycastTarget = true;
            Hot.On(pencil).Left = RenamePopup;
            Tips.Attach(pencil, "Rename the deck");

            int main = CountOf("main"), target = CountOf("mainTarget"), whole = CountOf("target");
            bool exact = deck["counts"] != null && deck["counts"].Value<bool?>("exact") == true;
            string format = deck.Value<string>("format") ?? "";
            string kindLine = cmd ? "Commander" : format;
            var fl = UIKit.Label("Format", panel, kindLine, 19, Stone.GoldText, TextAnchor.MiddleLeft, FontStyle.Bold);
            fl.rectTransform.Place(ListLeft + 74, 473, 148, 26);
            fl.resizeTextForBestFit = true;
            fl.resizeTextMinSize = 11;
            fl.resizeTextMaxSize = 19;
            if (!cmd)
            {
                fl.raycastTarget = true;
                Hot.On(fl).Left = FormatPopup;
                Tips.Attach(fl, "Click to change the format");
            }

            Color countInk = exact ? (main == target ? GoodInk : main > target ? BadInk : Stone.GoldText) : (main >= target ? GoodInk : Stone.GoldText);
            int shown = cmd ? CountOf("total") : main;
            var count = UIKit.Title("DeckCount", panel, shown + "<size=16><color=#B8C9DD>  / " + whole + "</color></size>", 26, countInk, TextAnchor.MiddleRight);
            count.supportRichText = true;
            count.rectTransform.Place(ListRight - 59, 508, 118, 40);

            string gems = cmd ? (deck.Value<string>("identity") ?? "") : PipColors();
            if (cmd && gems.Length == 0) gems = "C";
            int index = 0;
            foreach (char c in gems)
            {
                if ("WUBRGC".IndexOf(c) < 0) continue;
                var pip = UIKit.Panel("Identity" + c, panel, Color.white, Stone.Mana(c));
                pip.raycastTarget = false;
                pip.rectTransform.Place(ListLeft + Mathf.Min(148, fl.preferredWidth) + 22 + 25 * index++, 473, 21, 21);
            }
            if (cmd) BuildNiche(leaders);
            else
            {
                string artName = deck.Value<string>("artCard");
                HeaderLabel("ArtBox", "DECK ART", string.IsNullOrEmpty(artName) ? "No art selected" : artName, MidY);
            }
            Curve(ListRight - CurveW / 2, MidY, CurveW, MidH, true);

            // ---- tabs
            Tab("DECK", "main", main, ListLeft + 95);
            int sideMax = CountOf("sideMax");
            if (sideMax > 0) Tab("SIDEBOARD", "sideboard", CountOf("sideboard"), ListLeft + 291);
            var statsButton = MenuKit.Btn("Stats", panel, "Stats", StatsPopup, 18);
            statsButton.GetComponent<RectTransform>().Place(ListRight - 33, TabY, 66, 39);

            // ---- the list
            BuildList(ListTop);

            // ---- the plinth: is the deck ready, the tools, and Done
            var problems = deck["problems"] as JArray;
            // cards you don't own yet are a problem too, though the rules alone would allow the deck
            bool legal = deck.Value<bool?>("legal") == true && (problems == null || problems.Count == 0);
            string status; Color ink;
            if (legal) { status = "Ready to play"; ink = GoodInk; }
            else if (problems != null && problems.Count > 0)
            {
                status = (string)problems[0] + (problems.Count > 1 ? "   (+" + (problems.Count - 1) + " more)" : "");
                ink = BadInk;
            }
            else { status = "Not ready to play yet"; ink = WarnInk; }
            var mark = UIKit.Icon("StatusIcon", panel, legal ? "seal" : "warn", ink, 20);
            mark.rectTransform.Place(ListLeft + 10, StatusY, 20, 20);
            int missing = MissingCount();
            float stW = (Unsaved ? ListW - 128 : ListW - 36) - (missing > 0 ? 106 : 0);
            var st = UIKit.Label("Status", panel, status, 16, ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            st.rectTransform.Place(ListLeft + 28 + stW / 2, StatusY, stW, 26);
            st.resizeTextForBestFit = true;
            st.resizeTextMinSize = 12;
            st.resizeTextMaxSize = 16;
            if (!legal && problems != null && problems.Count > 0)
            {
                st.raycastTarget = true;
                Hot.On(st).Left = () => ShowNotes("What the deck still needs", problems.Select(p => (string)p).ToList());
                Tips.Attach(st, "Click to see everything");
            }
            if (Unsaved)
                MenuKit.Badge(panel, "NOT SAVED", new Color32(150, 84, 14, 255), Color.white, ListRight - 46, StatusY, 92);
            if (missing > 0) CraftMissingButton(ListRight - 50 - (Unsaved ? 98 : 0), StatusY, missing);

            // six tools in a row, each with its name under the icon
            float toolW = (ListW - 5 * 6) / 6f;
            Func<int, float> toolX = i => ListLeft + toolW / 2 + i * (toolW + 6);
            var undo = Stone.ToolButton("Undo", panel, "undo", "Undo", toolX(0), ToolsY, toolW, 54, () => Op("undo"), "Undo  (Ctrl+Z)");
            undo.interactable = deck.Value<bool?>("canUndo") == true;
            var redo = Stone.ToolButton("Redo", panel, "redo", "Redo", toolX(1), ToolsY, toolW, 54, () => Op("redo"), "Redo  (Ctrl+Y)");
            redo.interactable = deck.Value<bool?>("canRedo") == true;
            foreach (var tool in new[] { undo, redo })
                if (!tool.interactable)
                    foreach (var g in tool.GetComponentsInChildren<Graphic>())
                        if (g.gameObject != tool.gameObject) g.color = new Color(g.color.r, g.color.g, g.color.b, 0.4f);
            Stone.ToolButton("Lands", panel, "land", "Lands", toolX(2), ToolsY, toolW, 54, () => Op("lands"), "Add basic lands in your spells' colors");
            Stone.ToolButton("Import", panel, "import", "Import", toolX(3), ToolsY, toolW, 54, ImportPopup, "Paste a decklist");
            Stone.ToolButton("Export", panel, "export", "Export", toolX(4), ToolsY, toolW, 54, () => send(new JObject { ["type"] = "editor_text" }), "Copy the decklist");
            Stone.ToolButton("More", panel, "more", "More", toolX(5), ToolsY, toolW, 54, MoreMenu, "More");

            // Done: the designer's starlit plate, as wide as the list (art, then the label on its own layer)
            var done = MenuKit.Btn("Done", panel, "DONE", Done, 30, Color.white, true);
            var doneImage = done.GetComponent<Image>();
            doneImage.type = Image.Type.Simple;
            doneImage.sprite = Skin.Sprite(Skin.Has("ed_done_wide") ? "ed_done_wide" : "ed_done");
            var doneText = done.GetComponentInChildren<Text>();
            doneText.color = Stone.GoldText;
            doneText.font = Theme.FontTitle;
            done.GetComponent<RectTransform>().Place(PanelX, DoneY, Skin.Has("ed_done_wide") ? ListW : 200, 72);
        }

        // ----- the deck panel's plan, top to bottom (the list's left and right edges are ListLeft and ListRight)
        const float ListLeft = ListX - ListW / 2, ListRight = ListX + ListW / 2;
        const float MidY = 399, MidH = 96, LabelW = 220, CurveW = ListW - LabelW - 8;
        const float TabY = 322, ListTop = 296;
        const float StatusY = -376, ToolsY = -422, DoneY = -497;

        /// <summary>The mana curve: a small colonnade, one column per mana value (7 = seven or more). With numbers,
        /// each column carries its count above it and its mana value below. Click for the deck's statistics.</summary>
        void Curve(float x, float y, float w, float h, bool numbers)
        {
            var stats = deck["stats"] as JObject;
            var curve = stats != null ? stats["curve"] as JArray : null;
            int tallest = 1;
            if (curve != null) foreach (var n in curve) tallest = Mathf.Max(tallest, (int)n);
            var hit = Stone.Inset("Curve", panel, x, y, w, h);
            Hot.On(hit).Left = StatsPopup;
            Tips.Attach(hit, "Mana curve  ·  click for the deck's statistics");
            float slot = (w - 16) / 8f, colW = Mathf.Min(16, slot * 0.62f);
            float floor = y - h / 2 + (numbers ? 26 : 7), room = h - (numbers ? 50 : 14);
            for (int i = 0; i < 8; i++)
            {
                int n = curve != null && i < curve.Count ? (int)curve[i] : 0;
                float cx = x - w / 2 + 8 + slot * (i + 0.5f);
                float hgt = 6 + (room - 6) * n / tallest;
                var col = UIKit.Sliced("Col" + i, panel, "ed_curvecol", n > 0 ? Color.white : new Color(1, 1, 1, 0.30f));
                col.raycastTarget = false;
                col.rectTransform.Place(cx, floor + hgt / 2, colW, hgt);
                if (!numbers) continue;
                var num = UIKit.Label("N" + i, panel, n.ToString(), 14, n > 0 ? Stone.GoldText : Stone.InkDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                num.raycastTarget = false;
                num.rectTransform.Place(cx, floor + hgt + 9, slot + 4, 18);
                var lab = UIKit.Label("V" + i, panel, i == 7 ? "7+" : i.ToString(), 13, Stone.InkDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                lab.raycastTarget = false;
                lab.rectTransform.Place(cx, y - h / 2 + 13, slot + 4, 16);
            }
        }

        // Keep the illustration independent of hit targets and text. Two partners share the banner.
        void HeaderArt(List<JObject> leaders)
        {
            int slices = leaders.Count > 1 ? 2 : 1;
            float width = PanelW / slices;
            for (int i = 0; i < slices; i++)
            {
                JObject leader = leaders.Count == 0 ? null : leaders[i];
                string card = leader != null ? leader.Value<string>("name") : deck.Value<string>("artCard");
                string set = leader != null ? CardImages.SetOf(leader) : deck.Value<string>("artSet");
                var banner = UIKit.Rect("Banner", panel).Place(PanelLeft + width * (i + 0.5f), 444, width, 192);
                banner.gameObject.AddComponent<RectMask2D>();
                Stone.Mist(banner, leader != null ? leader.Value<string>("colors") : PipColors(), card ?? deck.Value<string>("name"));
                var art = MenuKit.Art("Art", banner);
                art.rectTransform.Fill();
                art.raycastTarget = false;
                MenuKit.LoadArt(art, card, set, "art_crop", 1f, 0.65f, true);
                var shade = UIKit.Panel("Shade", banner, new Color32(4, 11, 24, 124));
                shade.raycastTarget = false;
                shade.rectTransform.Fill();
                var fade = UIKit.Panel("Fade", banner, new Color32(7, 14, 25, 195), MenuKit.FadeUp);
                fade.raycastTarget = false;
                fade.rectTransform.Fill();
            }
            var rule = UIKit.Panel("Rule", panel, new Color32(231, 193, 126, 100));
            rule.raycastTarget = false;
            rule.rectTransform.Place(ListX, 451, ListW, 1);
        }

        RectTransform HeaderLabel(string id, string caption, string title, float y)
        {
            var hit = UIKit.Panel(id, panel, new Color(0, 0, 0, 0.001f));
            hit.rectTransform.Place(ListLeft + LabelW / 2, y, LabelW, MidH);
            var cap = UIKit.Label("Caption", hit.transform, caption, 16, Stone.GoldText, TextAnchor.MiddleLeft, FontStyle.Bold);
            cap.rectTransform.Place(0, 22, LabelW, 22);
            var nm = UIKit.Label("Name", hit.transform, title, 23, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            nm.rectTransform.Place(0, -11, LabelW, 44);
            nm.resizeTextForBestFit = true;
            nm.resizeTextMinSize = 12;
            nm.resizeTextMaxSize = 23;
            return hit.rectTransform;
        }

        string PipColors()
        {
            var stats = deck["stats"] as JObject;
            var pips = stats != null ? stats["pips"] as JObject : null;
            string s = "";
            if (pips != null) foreach (char c in "WUBRG") if ((pips.Value<int?>(c.ToString()) ?? 0) > 0) s += c;
            return s;
        }

        void Tab(string label, string id, int count, float x)
        {
            bool on = tab == id;
            var plate = Stone.Plate("Tab" + id, panel, on ? (Color)new Color32(23, 80, 123, 255) : Stone.ChipOff);
            plate.rectTransform.Place(x, TabY, 190, 39);
            var t = UIKit.Label("Label", plate.transform, label + "   " + count, 19, on ? Stone.GoldText : Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Fill();
            var b = plate.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() =>
            {
                if (tab == id) return;
                tab = id;               // each section comes back to its own place
                RefreshPanel();
                if (tableView) BuildTable();
            });
        }

        /// <summary>The commander in an arch at the left of the picture row; two partners share the whole row.</summary>
        void BuildNiche(List<JObject> leaders)
        {
            if (leaders.Count == 0)
            {
                var empty = HeaderLabel("NoCommander", "COMMANDER", "Choose a commander", MidY);
                var find = empty.gameObject.AddComponent<Button>();
                find.transition = Selectable.Transition.None;
                find.onClick.AddListener(() => { commandersOnly = true; SetTableView(false); UpdateFilterMarks(); NewSearch(); });
                Tips.Attach(empty, "Show the cards that can lead a deck");
                return;
            }
            bool two = leaders.Count > 1;
            for (int i = 0; i < Mathf.Min(2, leaders.Count); i++)
            {
                var c = leaders[i];
                RectTransform box;
                if (!two)
                {
                    box = HeaderLabel("Commander", "COMMANDER", c.Value<string>("name"), MidY);
                    string cost = c.Value<string>("manaCost");
                    int symbols = Stone.Symbols(cost).Count;
                    if (symbols > 0) Stone.Cost(box, cost, LabelW / 2, 22, Mathf.Min(14f, 105f / symbols - 1f));
                }
                else
                {
                    var hit = UIKit.Panel("Commander", panel, new Color32(6, 11, 19, 100));
                    box = hit.rectTransform.Place(ListLeft + LabelW / 2, MidY + (i == 0 ? 24 : -24), LabelW, 46);
                    var nm = UIKit.Label("Name", box, c.Value<string>("name"), 19, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
                    nm.rectTransform.Fill(3);
                    nm.resizeTextForBestFit = true;
                    nm.resizeTextMinSize = 12;
                    nm.resizeTextMaxSize = 19;
                }
                var hot = Hot.On(box);
                hot.Enter = () => QueuePreview(c, box, 0f);
                hot.Exit = HidePreview;
                hot.Left = () => RowMenu(c, box);
                hot.Right = hot.Left;
            }
        }

        void BuildList(float top)
        {
            float height = top - ListBottom;
            var well = UIKit.Panel("List", panel, new Color(0, 0, 0, 0.001f));
            well.rectTransform.Place(ListX, (top + ListBottom) / 2, ListW, height);
            var scroll = well.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.scrollSensitivity = 36;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            var viewport = UIKit.Rect("Viewport", well.transform).Fill();
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = UIKit.Rect("Content", viewport);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            scroll.viewport = viewport;
            scroll.content = content;

            var entries = Section(tab).ToList();
            float y = 4;
            listLaid = new List<Laid>();
            foreach (var key in rowCopies.Keys.Where(k => k.StartsWith(tab + "|")).ToList()) rowCopies.Remove(key);
            if (entries.Count == 0)
            {
                string msg = tab == "sideboard" ? "The sideboard is empty.\n<size=15><color=#A0A2C0>With this tab open, cards you click go here.</color></size>"
                    : "No cards yet.\n<size=15><color=#A0A2C0>Click cards on the left to add them.</color></size>";
                var t = UIKit.Label("Empty", content, msg, 19, Theme.Text);
                t.supportRichText = true;
                t.rectTransform.PlaceTop(0, 60, ListW - 20, 70);
                y = 140;
            }
            string group = null;
            int groupNo = -1, inGroup = 0;
            foreach (var e in entries)
            {
                string g = e.Value<string>("group");
                if (g != group)
                {
                    group = g;
                    groupNo++;
                    inGroup = 0;
                    int n = entries.Where(o => o.Value<string>("group") == g).Sum(o => o.Value<int>("count"));
                    var hd = UIKit.Label("Group", content, Stone.GroupName(g) + "   <color=#A0A2C0>" + n + "</color>", 16, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Bold);
                    hd.supportRichText = true;
                    hd.rectTransform.PlaceTop(-ListW / 2 + 110, y, 200, 22);
                    var rule = UIKit.Panel("Rule", content, new Color(Theme.Brass.r, Theme.Brass.g, Theme.Brass.b, 0.30f));
                    rule.raycastTarget = false;
                    rule.rectTransform.PlaceTop(85, y + 10.5f, ListW - 190, 1);
                    y += 31;
                }
                var laid = new Laid { Key = EntryKey(tab, e), Pile = groupNo, Index = inGroup++, Top = y, Height = 36 };
                listLaid.Add(laid);
                Row(content, e, y, laid);
                y += 39;
            }
            content.sizeDelta = new Vector2(0, y + 6);
            // the same card at the same height as before the rebuild (or its neighbour in the group), per section
            var place = PlaceFor(listPlaces, tab);
            content.anchoredPosition = new Vector2(0, Restore(place, listLaid, y + 6, height));
            listScroll = scroll;
            listShownFor = tab;
        }

        static readonly Color RowSlate = new Color32(23, 39, 57, 255), RowSlateHot = new Color32(36, 54, 78, 255);

        void Row(RectTransform content, JObject e, float y, Laid laid)
        {
            string colorsOf = e.Value<string>("colors") ?? "";
            bool land = e.Value<string>("group") == "Lands";
            string issue = e.Value<string>("issue");
            Color stripe = Color.Lerp(Stone.RowColor(colorsOf, land), Color.white, 0.30f);
            var row = UIKit.Rect("Row", content);
            row.PlaceTop(0, y, ListW - 8, 36);

            // art: the slate plate and the color stripe; text: copies, name, cost; the plate takes the clicks
            float pw = ListW - 8;
            var plate = Stone.Plate("Plate", row, RowSlate);
            plate.rectTransform.Place(0, 0, pw, 36);
            var divider = UIKit.Panel("Divider", plate.transform, new Color32(193, 215, 230, 55));
            divider.raycastTarget = false;
            divider.rectTransform.Place(-pw / 2 + 50, 0, 1, 24);
            var edge = UIKit.Panel("Colors", plate.transform, stripe);
            edge.raycastTarget = false;
            edge.rectTransform.Place(-pw / 2 + 4, 0, 3, 34);
            var nt = UIKit.Label("Copies", plate.transform, e.Value<int>("count") + "x", 20, Stone.GoldText, TextAnchor.MiddleCenter, FontStyle.Bold);
            nt.rectTransform.Place(-pw / 2 + 27, 0, 44, 30);
            float costW = Stone.Cost(plate.transform, e.Value<string>("manaCost"), pw / 2 - 6, 0, 20);
            float left = -pw / 2 + 61;
            if (issue != null)
            {
                var warn = UIKit.Icon("Warn", plate.transform, "warn", Theme.Danger, 16);
                warn.rectTransform.Place(left + 8, 0, 16, 16);
                left += 22;
            }
            float tw = pw / 2 - 8 - costW - left;
            var nm = UIKit.Label("Name", plate.transform, e.Value<string>("name"), 21, issue != null ? (Color)new Color32(255, 196, 190, 255) : new Color32(236, 240, 248, 255), TextAnchor.MiddleLeft, FontStyle.Bold);
            nm.rectTransform.Place(left + tw / 2, 0, tw, 34);
            nm.resizeTextForBestFit = true;
            nm.resizeTextMinSize = 11;
            nm.resizeTextMaxSize = 21;
            rowCopies[laid.Key] = nt;

            var hot = Hot.On(plate);
            var place = PlaceFor(listPlaces, tab);
            hot.Left = () => { SetFocus(place, laid); Op("remove", e, e.Value<string>("section")); };
            hot.Right = () => { SetFocus(place, laid); RowMenu(e, plate.rectTransform); };
            hot.Enter = () =>
            {
                if (plate == null) return;
                SetFocus(place, laid);
                plate.color = RowSlateHot;
                QueuePreview(e, plate.rectTransform, 0f);
            };
            hot.Exit = () =>
            {
                if (plate != null) plate.color = RowSlate;
                HidePreview();
            };
        }

        // ================================================================== the large card beside the mouse

        void QueuePreview(JObject card, RectTransform over, float delay)
        {
            previewCard = card;
            previewOver = over;
            previewAt = Time.unscaledTime + delay;
            if (delay <= 0) ShowPreview();
        }

        void ShowPreview()
        {
            previewAt = -1f;
            if (previewCard == null || previewOver == null || tipLayer == null) return;
            if (preview == null || preview.Root == null)
            {
                preview = new CardFace("Preview", tipLayer, 340);
                var sh = UIKit.Sliced("Shadow", preview.Root, "shadow", new Color(0, 0, 0, 0.9f));
                sh.raycastTarget = false;
                sh.rectTransform.Fill(-40);
                sh.transform.SetAsFirstSibling();
                var note = Stone.Plate("Note", tipLayer, new Color32(60, 16, 22, 246));
                note.raycastTarget = false;
                previewNote = note.rectTransform;
                var nt = UIKit.Label("Text", previewNote, "", 16, new Color32(255, 214, 208, 255), TextAnchor.MiddleCenter, FontStyle.Bold);
                nt.rectTransform.Fill(4);
            }
            preview.Show(previewCard, true);
            Vector3 p = tipLayer.InverseTransformPoint(previewOver.position);
            float half = previewOver.rect.width / 2;
            float x;
            if (p.x > PanelLeft) x = PanelLeft - 190;                              // beside the deck panel
            else x = p.x < LeftX ? p.x + half + 190 : p.x - half - 190;           // on the roomier side of the card
            float y = Mathf.Clamp(p.y, -276, 192);                               // clear of the search bar
            preview.Root.Place(x, y, 340, 476);
            preview.Root.gameObject.SetActive(true);
            preview.Root.SetAsLastSibling();
            // what the crown would do, over the card, where the issue note under it can't collide
            if (previewCrown == null)
            {
                var plate = Stone.Plate("CrownNote", tipLayer, new Color32(8, 10, 24, 246));
                plate.raycastTarget = false;
                previewCrown = plate.rectTransform;
                var ct = UIKit.Label("Text", previewCrown, "", 15, Stone.GoldText, TextAnchor.MiddleCenter, FontStyle.Bold);
                ct.rectTransform.Fill(4);
                ct.resizeTextForBestFit = true;
                ct.resizeTextMinSize = 11;
                ct.resizeTextMaxSize = 15;
            }
            bool crowns = CanCrown(previewCard) && previewCard.Value<string>("crown") != null && previewCard.Value<string>("crown") != "lead";
            previewCrown.gameObject.SetActive(crowns);
            if (crowns)
            {
                previewCrown.Place(x, y + 258, 340, 30);
                previewCrown.GetComponentInChildren<Text>().text = CrownDetail(previewCard);
                previewCrown.SetAsLastSibling();
            }
            string issue = previewCard.Value<string>("issue");
            previewNote.gameObject.SetActive(issue != null);
            if (issue != null)
            {
                previewNote.Place(x, y - 258, 340, 30);
                previewNote.GetComponentInChildren<Text>().text = issue;
                previewNote.SetAsLastSibling();
            }
        }

        void HidePreview()
        {
            previewAt = -1f;
            previewCard = null;
            if (preview != null && preview.Root != null) preview.Root.gameObject.SetActive(false);
            if (previewNote != null) previewNote.gameObject.SetActive(false);
            if (previewCrown != null) previewCrown.gameObject.SetActive(false);
        }

        // ================================================================== heartbeat: typing pause, keys

        void Tick()
        {
            if (searchAt > 0 && Time.unscaledTime >= searchAt)
            {
                searchAt = -1f;
                NewSearch();
            }
            if (previewAt > 0 && Time.unscaledTime >= previewAt) ShowPreview();
            TickSearch();
            if (noticeUntil > 0 && Time.unscaledTime >= noticeUntil)
            {
                noticeUntil = -1f;
                if (notices != null) UIKit.Clear(notices);
            }
            if (!keysWork || !opened) return;
            try
            {
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    if (popups.childCount > 0 || drawer != null) ClosePopups();
                    else AskLeave();
                    return;
                }
                var sel = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                if (sel != null && sel.GetComponent<InputField>() != null) return;     // typing: keys belong to the text box
                if (popups.childCount > 0) return;
                if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.PageDown)) Page(1);
                else if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.PageUp)) Page(-1);
                bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                if (ctrl && Input.GetKeyDown(KeyCode.Z)) Op("undo");
                else if (ctrl && Input.GetKeyDown(KeyCode.Y)) Op("redo");
            }
            catch (InvalidOperationException)
            {
                keysWork = false;        // the project reads input another way: the buttons still do everything
            }
        }
    }

    public static class DeckBuilderLayout
    {
        /// <summary>Places a rect in a scrolling list: x from the middle, top = distance from the top of the list.</summary>
        public static RectTransform PlaceTop(this RectTransform rt, float x, float top, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, -top - h / 2);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }
    }
}

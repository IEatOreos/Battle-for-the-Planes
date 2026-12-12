// Battle for the Planes - the game table. Rebuilt from every "state" message the engine sends:
// cards are matched by id, so they glide from zone to zone instead of popping.
//
// Layout (1920x1080 reference, 0,0 = screen center):
//   left column  : player panels (life, counts, mana) and command zones
//   middle       : opponent lands / opponent creatures / phase tracker / your creatures / your lands / your hand
//   right column : menu button, stack, game log, prompt with the OK / Cancel buttons
// The menu button (or Esc) opens the pause menu: resume, battlefield, settings, concede.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Planes
{
    public class Board
    {
        readonly EngineConnection engine;
        readonly RectTransform layer, overlay, cardsLayer, shadowsLayer;
        readonly Action<string, Color> toast;
        readonly Dictionary<int, CardWidget> widgets = new Dictionary<int, CardWidget>();
        readonly Dictionary<int, PlayerHud> huds = new Dictionary<int, PlayerHud>();
        readonly List<string> log = new List<string>();

        Text turnText, promptText, logText, stackEmpty;
        readonly Text[] phaseLabels = new Text[PhaseNames.Length];
        Image phaseMarker, promptHalo;
        Button okButton, cancelButton, passButton;
        RectTransform stackList, logPanel;
        RectTransform previewPanel;
        RawImage previewArt;
        Text previewText;
        GameObject dialog, pause;
        readonly Decisions decisions;
        JObject state;
        int youId = -1;

        static readonly Vector2 FieldSize = new Vector2(110, 154);
        static readonly Vector2 LandSize = new Vector2(92, 129);
        static readonly Vector2 HandSize = new Vector2(150, 210);
        // how high each zone's cards sit above the table, in metres
        const float HandLift = 1f, CombatLift = 0.2f;
        const float FieldCenterX = -60, FieldWidth = 1220;
        static readonly string[] PhaseNames = { "Untap", "Upkeep", "Draw", "Main 1", "Combat", "Main 2", "End" };
        static readonly Color Glass = new Color(1, 1, 1, 0.93f);

        public Board(RectTransform layer, RectTransform overlay, EngineConnection engine, Action<string, Color> toast = null)
        {
            this.layer = layer;
            this.overlay = overlay;
            this.engine = engine;
            this.toast = toast ?? ((text, color) => { });
            BuildStatic();
            // cards lie on the table in perspective (see TableView); the panels stay flat on screen
            cardsLayer = TableView.CreateCardCanvas(layer, out shadowsLayer);
            BuildPreview();
            decisions = new Decisions(overlay, engine, ShowPreview, CardFromRef);
            // lives on a child of the game layer, so it goes away with the game
            UIKit.Rect("Keys", layer).gameObject.AddComponent<KeyWatcher>().OnEscape = TogglePause;
        }

        // ------------------------------------------------------------------ static parts

        void BuildStatic()
        {
            // ---- phase tracker: turn and player on the left, the steps of the turn on the right
            var strip = MenuKit.RoundPanel("PhaseStrip", layer, new Color(0.03f, 0.04f, 0.10f, 0.72f));
            strip.rectTransform.Place(FieldCenterX, 75, FieldWidth, 40);
            strip.raycastTarget = false;
            turnText = UIKit.Label("Turn", strip.transform, "", 19, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Bold);
            turnText.rectTransform.Place(-FieldWidth / 2 + 22 + 190, 0, 380, 34);
            phaseMarker = MenuKit.RoundPanel("Marker", strip.transform, Theme.Aether);
            phaseMarker.raycastTarget = false;
            phaseMarker.rectTransform.Place(0, -15, 70, 4);
            for (int i = 0; i < PhaseNames.Length; i++)
            {
                phaseLabels[i] = UIKit.Label("Phase" + i, strip.transform, PhaseNames[i], 17, Theme.TextDim);
                phaseLabels[i].rectTransform.Place(PhaseX(i), 1, 116, 30);
            }

            // ---- right column
            var menuBtn = MenuKit.IconBtn("Menu", layer, "pause", TogglePause, 46);
            menuBtn.GetComponent<RectTransform>().Place(922, 510, 46, 46);
            var menuHint = UIKit.Label("MenuHint", layer, "Menu  (Esc)", 15, Theme.Text, TextAnchor.MiddleRight);
            menuHint.rectTransform.Place(820, 510, 140, 24);
            MenuKit.Shadowed(menuHint);

            var stackPanel = MenuKit.Window("StackPanel", layer, 0.93f);
            stackPanel.Place(780, 320, 330, 316);
            var stackTitle = UIKit.Label("StackTitle", stackPanel, "THE STACK", 16, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
            stackTitle.rectTransform.Place(0, 134, 300, 24);
            ScrollRect unused;
            stackList = UIKit.ScrollList("StackList", stackPanel, out unused);
            ((RectTransform)stackList.parent.parent).Place(0, -14, 302, 262);
            stackEmpty = UIKit.Label("Empty", stackPanel, "Nothing is waiting to resolve.", 15, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Italic);
            stackEmpty.rectTransform.Place(0, -14, 280, 60);

            logPanel = MenuKit.Window("LogPanel", layer, 0.90f);
            logPanel.Place(780, 60, 330, 184);
            logText = UIKit.Label("Log", logPanel, "", 15, Theme.TextDim, TextAnchor.LowerLeft);
            logText.supportRichText = true;
            logText.rectTransform.Place(0, 0, 296, 156);
            logPanel.gameObject.SetActive(Settings.ShowLog);

            var prompt = MenuKit.Window("Prompt", layer, 0.96f);
            prompt.Place(780, -250, 330, 400);
            promptHalo = MenuKit.Halo(prompt, new Color(Theme.Aether.r, Theme.Aether.g, Theme.Aether.b, 0.8f), 22);
            promptHalo.gameObject.AddComponent<Throb>();
            promptText = UIKit.Label("PromptText", prompt, "", 19, Theme.Text, TextAnchor.UpperLeft);
            promptText.rectTransform.Place(0, 78, 290, 210);
            okButton = MenuKit.Btn("OK", prompt, "OK", () => engine.Send(new { type = "action", action = "ok" }), 26, null, true);
            okButton.GetComponent<RectTransform>().Place(0, -72, 290, 62);
            cancelButton = MenuKit.Btn("Cancel", prompt, "Cancel", () => engine.Send(new { type = "action", action = "cancel" }), 21);
            cancelButton.GetComponent<RectTransform>().Place(0, -132, 290, 46);
            passButton = MenuKit.Btn("PassTurn", prompt, "Pass until my turn", () =>
                engine.Send(new { type = "action", action = "pass_until_end_of_turn" }), 17, (Color)new Color32(64, 46, 104, 255));
            passButton.GetComponent<RectTransform>().Place(0, -176, 290, 32);
        }

        static float PhaseX(int i) { return -150 + i * 116; }

        static int PhaseIndex(string p)
        {
            switch (p)
            {
                case "UNTAP": return 0;
                case "UPKEEP": return 1;
                case "DRAW": return 2;
                case "MAIN1": return 3;
                case "MAIN2": return 5;
                case "END_OF_TURN":
                case "CLEANUP": return 6;
                default: return p != null && p.StartsWith("COMBAT") ? 4 : -1;
            }
        }

        static string CombatStep(string p)
        {
            switch (p)
            {
                case "COMBAT_DECLARE_ATTACKERS": return "Attackers";
                case "COMBAT_DECLARE_BLOCKERS": return "Blockers";
                case "COMBAT_FIRST_STRIKE_DAMAGE": return "First strike";
                case "COMBAT_DAMAGE": return "Damage";
                case "COMBAT_END": return "Combat ends";
                default: return "Combat";
            }
        }

        void BuildPreview()
        {
            previewPanel = MenuKit.Window("Preview", overlay);
            previewPanel.Place(-640, 60, 388, 650);
            foreach (var g in previewPanel.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            previewArt = UIKit.Rect("Art", previewPanel).gameObject.AddComponent<RawImage>();
            previewArt.rectTransform.Place(0, 62, 352, 491);
            previewArt.raycastTarget = false;
            previewText = UIKit.Label("Text", previewPanel, "", 18, Theme.Text, TextAnchor.UpperLeft);
            previewText.rectTransform.Place(0, 62, 344, 490);
            previewText.supportRichText = true;
            previewPanel.gameObject.SetActive(false);
        }

        void ShowPreview(JObject card)
        {
            if (card == null || card.Value<bool?>("hidden") == true)
            {
                previewPanel.gameObject.SetActive(false);
                return;
            }
            previewPanel.gameObject.SetActive(true);
            string name = card.Value<string>("name");
            string text = "<b><size=24>" + name + "</size></b>   " + CardWidget.FormatCost(card.Value<string>("manaCost")) +
                          "\n<color=#DEB868>" + card.Value<string>("typeLine") + "</color>\n\n" + card.Value<string>("oracleText");
            if (card.Value<bool?>("isCreature") == true)
                text += "\n\n<b>" + card.Value<int>("power") + " / " + card.Value<int>("toughness") + "</b>";
            var counters = card["counters"] as JObject;
            if (counters != null && counters.Count > 0)
                text += "\nCounters: " + string.Join(", ", counters.Properties().Select(p => p.Name + " x" + p.Value));
            previewText.text = text;
            previewText.enabled = true;
            previewArt.enabled = false;
            previewText.rectTransform.Place(0, 62, 344, 490);
            if (CardImages.Instance == null) return;
            CardImages.Instance.Request(name, card.Value<string>("setCode"), tex =>
            {
                if (previewPanel == null || !previewPanel.gameObject.activeSelf) return;
                previewArt.texture = tex;
                previewArt.enabled = true;
                previewText.rectTransform.Place(0, -256, 344, 110);
                previewText.text = card.Value<string>("oracleText");
            });
        }

        // ------------------------------------------------------------------ state

        public void ApplyState(JObject msg)
        {
            state = msg;
            var game = (JObject)msg["game"];
            youId = game.Value<int?>("youId") ?? -1;
            var players = (JArray)game["players"];
            var you = players.FirstOrDefault(p => p.Value<bool>("isYou")) as JObject;
            var opp = players.FirstOrDefault(p => !p.Value<bool>("isYou")) as JObject;

            // phase tracker
            var active = players.FirstOrDefault(p => p.Value<int>("id") == game.Value<int?>("activePlayerId"));
            string who = active != null ? active.Value<string>("name") : "";
            turnText.text = "Turn " + game.Value<int>("turn") + (string.IsNullOrEmpty(who) ? "" : "   ·   " + who);
            string phase = game.Value<string>("phase");
            int step = PhaseIndex(phase);
            for (int i = 0; i < phaseLabels.Length; i++)
            {
                bool on = i == step;
                phaseLabels[i].text = i == 4 && on ? CombatStep(phase) : PhaseNames[i];
                phaseLabels[i].color = on ? Theme.Text : Theme.TextDim;
                phaseLabels[i].font = on ? Theme.FontBold : Theme.Font;
            }
            phaseMarker.gameObject.SetActive(step >= 0);
            if (step >= 0) phaseMarker.rectTransform.anchoredPosition = new Vector2(PhaseX(step), -15);

            // prompt + buttons
            var prompt = (JObject)msg["prompt"];
            promptText.text = CleanPrompt(prompt.Value<string>("message"));
            ApplyButton(okButton, (JObject)prompt["ok"]);
            ApplyButton(cancelButton, (JObject)prompt["cancel"]);
            bool yourMove = prompt["ok"].Value<bool>("enabled");
            passButton.interactable = yourMove;
            promptHalo.gameObject.SetActive(yourMove);
            decisions.UpdateTray(prompt);

            var seen = new HashSet<int>();
            if (opp != null) LayoutPlayer(opp, false, seen);
            if (you != null) LayoutPlayer(you, true, seen);

            foreach (var id in widgets.Keys.Where(k => !seen.Contains(k)).ToList())
            {
                Object.Destroy(widgets[id].gameObject);
                widgets.Remove(id);
            }
            foreach (var w in widgets.Values.OrderBy(w => w.TargetOrder)) w.transform.SetAsLastSibling();

            BuildStack((JArray)game["stack"]);
        }

        static void ApplyButton(Button b, JObject info)
        {
            UIKit.SetButtonText(b, info.Value<string>("label"));
            b.interactable = info.Value<bool>("enabled");
        }

        static string CleanPrompt(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            // Forge's priority prompt repeats the turn/phase that the tracker already shows.
            if (s.StartsWith("Priority:")) return "Your move.\nPlay a card, or press OK to pass.";
            return s;
        }

        void LayoutPlayer(JObject p, bool isYou, HashSet<int> seen)
        {
            int id = p.Value<int>("id");
            PlayerHud hud;
            if (!huds.TryGetValue(id, out hud))
            {
                hud = new PlayerHud(layer, p, isYou, engine, ShowZone);
                huds[id] = hud;
            }
            hud.Apply(p);

            var zones = (JObject)p["zones"];
            var field = zones["Battlefield"].Cast<JObject>().ToList();
            var lands = field.Where(c => c.Value<bool?>("isLand") == true).ToList();
            var others = field.Where(c => c.Value<bool?>("isLand") != true).ToList();
            float sign = isYou ? -1 : 1;

            Row(lands, isYou ? -235 : 395, LandSize, FieldWidth, FieldCenterX, 10, seen);
            Row(others, isYou ? -60 : 215, FieldSize, FieldWidth, FieldCenterX, 20, seen, sign);
            var hand = zones["Hand"].Cast<JObject>().ToList();
            // your hand is held up toward you, above the near edge of the table
            if (isYou) Row(hand, -418, HandSize * 0.94f, 1100, -90, 40, seen, 0, HandLift);
            else Row(hand, 505, new Vector2(56, 78), 500, FieldCenterX, 40, seen);
            var command = zones["Command"].Cast<JObject>().ToList();
            Row(command, isYou ? -160 : 130, new Vector2(92, 129), 220, -830, 30, seen);
        }

        void Row(List<JObject> cards, float y, Vector2 size, float width, float centerX, int order,
                 HashSet<int> seen, float attackDir = 0, float lift = 0)
        {
            int n = cards.Count;
            if (n == 0) return;
            float step = n == 1 ? 0 : Mathf.Min(size.x + 12, (width - size.x) / (n - 1));
            float start = centerX - step * (n - 1) / 2f;
            for (int i = 0; i < n; i++)
            {
                var c = cards[i];
                int id = c.Value<int>("id");
                seen.Add(id);
                CardWidget w;
                if (!widgets.TryGetValue(id, out w))
                {
                    w = CardWidget.Create(cardsLayer, id, shadowsLayer);
                    w.Clicked = OnCardClicked;
                    w.Hovered = (cw, on) => ShowPreview(on ? cw.Data : null);
                    widgets[id] = w;
                }
                w.Apply(c);
                float yy = y, ll = lift;
                // creatures in combat step toward the middle of the table and rise a little off it
                if (attackDir != 0 && (c.Value<bool?>("attacking") == true || c.Value<bool?>("blocking") == true))
                {
                    yy += -attackDir * 40;
                    ll += CombatLift;
                }
                w.TargetPos = new Vector2(start + step * i, yy);
                w.TargetSize = size;
                w.TargetRotation = c.Value<bool?>("tapped") == true ? -90 : 0;
                w.TargetOrder = order * 1000 + i;
                w.TargetLift = ll;
                w.HoverLift = lift > 0 ? 0.3f : 0.12f;
            }
        }

        void OnCardClicked(CardWidget w)
        {
            if (dialog != null || pause != null) return;
            engine.Send(new { type = "action", action = "select_card", cardId = w.Id });
        }

        void BuildStack(JArray stack)
        {
            UIKit.Clear(stackList);
            stackEmpty.gameObject.SetActive(stack == null || stack.Count == 0);
            if (stack == null) return;
            foreach (JObject si in stack)
            {
                int sid = si.Value<int>("id");
                bool selectable = si.Value<bool?>("selectable") == true;
                var b = MenuKit.Flat(MenuKit.Btn("StackItem", stackList, si.Value<string>("text"), () =>
                {
                    if (selectable) engine.Send(new { type = "action", action = "select_stack_item", stackId = sid });
                }, 14, selectable ? (Color)new Color32(132, 88, 30, 255) : Theme.PanelLight));
                var t = b.GetComponentInChildren<Text>();
                t.alignment = TextAnchor.MiddleLeft;
                t.font = Theme.Font;
                t.rectTransform.offsetMin = new Vector2(12, 4);
                UIKit.Height(b, 70);
                var src = si["sourceCard"] as JObject;
                var hover = b.gameObject.AddComponent<HoverRelay>();
                hover.OnHover = on => ShowPreview(on ? src : null);
            }
        }

        // ------------------------------------------------------------------ events (animation hooks)

        public void OnEvent(JObject ev)
        {
            string kind = ev.Value<string>("kind");
            var data = ev["data"] as JObject;
            if (data == null) return;
            string line = null;
            switch (kind)
            {
                case "TurnBegan":
                    line = "<color=#DEB868>Turn " + data.Value<int>("turnNumber") + ": " + RefName(data["turnOwner"]) + "</color>";
                    break;
                case "LandPlayed":
                    line = RefName(data["player"]) + " plays " + RefName(data["land"]);
                    break;
                case "SpellAbilityCast":
                    line = "Cast: " + Shorten(RefName(data["si"]), 60);
                    break;
                case "PlayerLivesChanged":
                {
                    var player = data["player"];
                    int pid = player != null && player.Type != JTokenType.Null ? player.Value<int>("id") : -1;
                    int delta = data.Value<int>("newLives") - data.Value<int>("oldLives");
                    PlayerHud hud;
                    if (huds.TryGetValue(pid, out hud)) hud.Pulse(delta);
                    line = RefName(data["player"]) + (delta >= 0 ? " gains " : " loses ") + Mathf.Abs(delta) + " life";
                    break;
                }
                case "CardDamaged":
                {
                    var card = data["card"];
                    int cid = card != null && card.Type != JTokenType.Null ? card.Value<int>("id") : -1;
                    CardWidget w;
                    if (widgets.TryGetValue(cid, out w)) w.gameObject.AddComponent<Flash>().Color = Theme.Danger;
                    break;
                }
                case "CardSacrificed":
                    line = RefName(data["card"]) + " is sacrificed";
                    break;
            }
            if (line == null) return;
            log.Add(line);
            if (log.Count > 7) log.RemoveAt(0);
            logText.text = string.Join("\n", log);
        }

        static string RefName(JToken r) { return r == null || r.Type == JTokenType.Null ? "?" : r.Value<string>("name"); }

        static string Shorten(string s, int n) { return s == null ? "" : s.Length <= n ? s : s.Substring(0, n - 1) + "…"; }

        // ------------------------------------------------------------------ zone viewer

        void ShowZone(JObject player, string zone)
        {
            if (player == null) return;
            var zones = player["zones"] as JObject;
            var cards = zones != null ? zones[zone] as JArray : null;
            var d = Dialog(player.Value<string>("name") + "  ·  " + zone + "  (" + (cards != null ? cards.Count : 0) + ")");
            ScrollRect unused;
            var list = UIKit.ScrollList("List", d, out unused);
            ((RectTransform)list.parent.parent).Place(0, -10, 820, 480);
            if (cards == null || cards.Count == 0)
            {
                var none = UIKit.Label("None", d, "No cards here.", 20, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Italic);
                none.rectTransform.Place(0, -10, 600, 40);
            }
            if (cards != null)
                foreach (JObject c in cards)
                {
                    var card = c;
                    var b = MenuKit.Flat(MenuKit.Btn("Card", list, c.Value<string>("name") ?? "Hidden card", null, 20, (Color)new Color32(36, 42, 78, 240)));
                    var t = b.GetComponentInChildren<Text>();
                    t.alignment = TextAnchor.MiddleLeft;
                    t.font = Theme.Font;
                    t.rectTransform.offsetMin = new Vector2(18, 4);
                    UIKit.Height(b, 44);
                    var hover = b.gameObject.AddComponent<HoverRelay>();
                    hover.OnHover = on => ShowPreview(on ? card : null);
                }
            var close = MenuKit.Btn("Close", d, "Close", CloseDialog, 22);
            close.GetComponent<RectTransform>().Place(0, -296, 240, 54);
        }

        // ------------------------------------------------------------------ requests (questions from the engine)

        public void ShowRequest(JObject req) { decisions.Show(req); }

        /// <summary>Drops any open question and the pause menu (the game is over).</summary>
        public void ClearDecisions()
        {
            decisions.Reset();
            ClosePause();
            CloseDialog();
        }

        RectTransform Dialog(string title)
        {
            CloseDialog();
            var shade = MenuKit.Veil(overlay, CloseDialog, 0.55f);
            shade.name = "Dialog";
            shade.transform.SetAsFirstSibling(); // keep the card preview above the dialog
            var box = MenuKit.Window("Box", shade.transform);
            box.Place(140, 0, 900, 700);
            MenuKit.FadeIn(box, 0.16f, 8f);
            var t = UIKit.Title("Title", box, title, 26, Theme.Brass);
            t.rectTransform.Place(0, 296, 820, 50);
            dialog = shade.gameObject;
            return box;
        }

        void CloseDialog()
        {
            if (dialog != null) Object.Destroy(dialog);
            dialog = null;
            if (previewPanel != null) previewPanel.gameObject.SetActive(false);
        }

        JObject CardFromRef(JObject opt)
        {
            if (opt == null) return null;
            CardWidget w;
            if (opt.Value<string>("kind") == "card" && widgets.TryGetValue(opt.Value<int>("id"), out w)) return w.Data;
            if (opt.Value<string>("kind") == "card")
                return new JObject { ["name"] = opt.Value<string>("name"), ["hidden"] = false };
            return null;
        }

        // ------------------------------------------------------------------ pause menu

        void TogglePause()
        {
            if (pause != null) ClosePause();
            else OpenPause();
        }

        void ClosePause()
        {
            if (pause != null) Object.Destroy(pause);
            pause = null;
            // settings may have changed while the menu was open
            if (logPanel != null) logPanel.gameObject.SetActive(Settings.ShowLog);
        }

        /// <summary>Starts a pause screen: the veil that holds it (clicking outside goes back to the game).</summary>
        RectTransform PauseRoot(Action onVeilClick)
        {
            if (pause != null) Object.Destroy(pause);
            var veil = MenuKit.Veil(overlay, onVeilClick, 0.66f);
            veil.name = "Pause";
            pause = veil.gameObject;
            if (previewPanel != null) previewPanel.gameObject.SetActive(false);
            return veil.rectTransform;
        }

        void OpenPause()
        {
            var root = PauseRoot(ClosePause);
            var win = MenuKit.Window("PauseMenu", root);
            win.Place(0, 10, 520, 640);
            MenuKit.FadeIn(win, 0.16f, 8f);
            var title = UIKit.Title("Title", win, "Game menu", 34, Theme.Brass);
            title.rectTransform.Place(0, 250, 440, 50);
            MenuKit.Divider(win, 0, 208, 420);
            var note = UIKit.Label("Note", win, "The game waits for you while this is open.", 16, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Italic);
            note.rectTransform.Place(0, 178, 440, 24);

            var resume = MenuKit.Btn("Resume", win, "Resume", ClosePause, 26, null, true);
            resume.GetComponent<RectTransform>().Place(0, 100, 400, 76);
            var field = MenuKit.Btn("Battlefield", win, "Change battlefield", OpenPauseBattlefields, 22);
            field.GetComponent<RectTransform>().Place(0, 14, 400, 60);
            var settings = MenuKit.Btn("Settings", win, "Settings", OpenPauseSettings, 22);
            settings.GetComponent<RectTransform>().Place(0, -58, 400, 60);
            var concede = MenuKit.Btn("Concede", win, "Concede this game", AskConcede, 22, (Color)new Color32(150, 46, 58, 255));
            concede.GetComponent<RectTransform>().Place(0, -160, 400, 60);
            var hint = UIKit.Label("Hint", win, "Battlefield:  " + Playmats.Current.Name, 16, Theme.TextDim);
            hint.rectTransform.Place(0, -250, 440, 24);
        }

        void OpenPauseBattlefields()
        {
            var root = PauseRoot(OpenPause);
            var win = MenuKit.Window("Battlefields", root);
            win.Place(0, 0, 1500, 900);
            MenuKit.FadeIn(win, 0.16f, 8f);
            MenuKit.Heading(win, "Choose a battlefield", -690, 386, 900, 40);
            MenuKit.Divider(win, 0, 340, 1400);
            var blurb = UIKit.Label("Blurb", win, "", 22, Theme.Text);
            blurb.supportRichText = true;
            blurb.rectTransform.Place(0, -262, 1300, 60);
            Action show = () =>
            {
                blurb.text = "<b>" + Playmats.Current.Name + "</b>\n" + Playmats.Current.Blurb;
                // cards take on the new board's light
                if (state != null) ApplyState(state);
            };
            var gallery = SettingsView.Gallery(win, 4, 320, show);
            gallery.anchoredPosition = new Vector2(0, 70);
            blurb.text = "<b>" + Playmats.Current.Name + "</b>\n" + Playmats.Current.Blurb;
            var done = MenuKit.Btn("Done", win, "Done", OpenPause, 26, null, true);
            done.GetComponent<RectTransform>().Place(0, -364, 320, 76);
        }

        void OpenPauseSettings()
        {
            var root = PauseRoot(OpenPause);
            var win = MenuKit.Window("Settings", root);
            win.Place(0, 0, 1780, 1000);
            MenuKit.FadeIn(win, 0.16f, 8f);
            MenuKit.Heading(win, "Settings", -830, 440, 600, 38);
            var body = UIKit.Rect("Body", win);
            body.Place(0, 10, 1660, 800);
            SettingsView.Build(body, toast, OpenPauseSettings, OpenPauseBattlefields, true);
            var done = MenuKit.Btn("Done", win, "Done", OpenPause, 24, null, true);
            done.GetComponent<RectTransform>().Place(700, -438, 260, 62);
        }

        void AskConcede()
        {
            if (!Settings.ConfirmConcede) { Concede(); return; }
            var root = PauseRoot(OpenPause);
            var win = MenuKit.Window("ConcedeDialog", root);
            win.Place(0, 0, 680, 340);
            MenuKit.FadeIn(win, 0.14f, 8f);
            var t = UIKit.Label("Text", win, "Concede this game?\n<size=20><color=#A0A2C0>It will count as a loss on your record.</color></size>", 28, Theme.Text);
            t.supportRichText = true;
            t.rectTransform.Place(0, 56, 600, 140);
            var yes = MenuKit.Btn("Yes", win, "Concede", Concede, 22, (Color)new Color32(168, 52, 64, 255));
            yes.GetComponent<RectTransform>().Place(-140, -96, 240, 62);
            var no = MenuKit.Btn("No", win, "Keep playing", ClosePause, 22, null, true);
            no.GetComponent<RectTransform>().Place(140, -96, 240, 62);
        }

        void Concede()
        {
            ClosePause();
            engine.Send(new { type = "action", action = "concede" });
        }
    }

    /// <summary>Player panel: name, life orb (click it to target that player), counts, mana pool, graveyard and exile.</summary>
    public class PlayerHud
    {
        readonly Image orb, orbGlow, ring;
        readonly Text life, library, hand;
        readonly RectTransform manaRow;
        readonly Button graveBtn, exileBtn;
        readonly int playerId;
        readonly Color ringIdle;
        JObject data;
        string manaShown;

        public PlayerHud(RectTransform parent, JObject p, bool isYou, EngineConnection engine,
                         Action<JObject, string> showZone)
        {
            playerId = p.Value<int>("id");
            float y = isYou ? -330 : 330;
            var accent = isYou ? Theme.Aether : Theme.Ember;
            var panel = MenuKit.Window(isYou ? "YouHud" : "OppHud", parent, 0.95f);
            panel.Place(-830, y, 250, 208);

            var name = UIKit.Title("Name", panel, p.Value<string>("name"), 19, accent);
            name.rectTransform.Place(0, 80, 220, 28);
            name.horizontalOverflow = HorizontalWrapMode.Overflow;

            orbGlow = UIKit.Panel("OrbGlow", panel, new Color(Theme.Ember.r, Theme.Ember.g, Theme.Ember.b, 0.95f), Skin.Sprite("glow"));
            orbGlow.raycastTarget = false;
            orbGlow.rectTransform.Place(-62, 10, 190, 190);
            orbGlow.gameObject.AddComponent<Throb>();
            orbGlow.gameObject.SetActive(false);
            orb = UIKit.Panel("LifeOrb", panel, isYou ? (Color)new Color32(52, 190, 178, 255) : (Color)new Color32(226, 104, 78, 255), Skin.Sprite("orb"));
            orb.rectTransform.Place(-62, 10, 92, 92);
            ring = UIKit.Panel("Ring", orb.transform, Color.white, Skin.Sprite("orb_ring"));
            ring.raycastTarget = false;
            ring.rectTransform.Fill(-9);
            ringIdle = new Color(0.82f, 0.82f, 0.82f, 1f);
            var btn = orb.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => engine.Send(new { type = "action", action = "select_player", playerId }));
            life = UIKit.Title("Life", orb.transform, "40", 38, Color.white);
            life.rectTransform.Fill(-10);
            var lifeShadow = life.gameObject.AddComponent<Outline>();
            lifeShadow.effectColor = new Color(0, 0, 0, 0.75f);
            lifeShadow.effectDistance = new Vector2(1.5f, -1.5f);

            library = Count(panel, "library", 34);
            hand = Count(panel, "hand", -2);

            manaRow = UIKit.Rect("Mana", panel);
            manaRow.Place(0, -48, 230, 26);

            graveBtn = ZoneButton(panel, "graveyard", -60, () => showZone(data, "Graveyard"));
            exileBtn = ZoneButton(panel, "exile", 60, () => showZone(data, "Exile"));
        }

        static Text Count(Transform panel, string icon, float y)
        {
            var ic = UIKit.Icon("Icon" + icon, panel, icon, Theme.TextDim, 24);
            ic.rectTransform.Place(18, y, 24, 24);
            var t = UIKit.Label("Count" + icon, panel, "", 17, Theme.Text, TextAnchor.MiddleLeft);
            t.rectTransform.Place(76, y, 84, 26);
            return t;
        }

        static Button ZoneButton(Transform panel, string icon, float x, Action onClick)
        {
            var b = MenuKit.Btn("Zone" + icon, panel, "", onClick, 15, (Color)new Color32(40, 46, 88, 255));
            b.GetComponent<RectTransform>().Place(x, -80, 112, 30);
            var t = b.GetComponentInChildren<Text>();
            t.rectTransform.offsetMin = new Vector2(30, 0);
            var ic = UIKit.Icon("Icon", b.transform, icon, Theme.Text, 20);
            ic.rectTransform.Place(-40, 0, 20, 20);
            return b;
        }

        public void Apply(JObject p)
        {
            data = p;
            life.text = p.Value<int>("life").ToString();
            var z = (JObject)p["zoneSizes"];
            library.text = "Library  " + z.Value<int>("library");
            hand.text = "Hand  " + z.Value<int>("hand");
            UIKit.SetButtonText(graveBtn, "Grave  " + z.Value<int>("graveyard"));
            UIKit.SetButtonText(exileBtn, "Exile  " + z.Value<int>("exile"));

            // mana pool: one gem per color that holds mana, with its amount
            var pool = (JObject)p["manaPool"];
            var parts = pool.Properties().Where(pr => (int)pr.Value > 0).ToList();
            string key = string.Join(",", parts.Select(pr => pr.Name + (int)pr.Value));
            if (key != manaShown)
            {
                manaShown = key;
                UIKit.Clear(manaRow);
                float w = parts.Count * 54, x = -w / 2 + 12;
                foreach (var pr in parts)
                {
                    var gem = UIKit.Panel("Gem", manaRow, MenuKit.GemColor(ManaLetter(pr.Name)), MenuKit.Gem);
                    gem.raycastTarget = false;
                    gem.rectTransform.Place(x, 0, 22, 22);
                    var n = UIKit.Label("N", manaRow, ((int)pr.Value).ToString(), 17, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
                    n.rectTransform.Place(x + 28, 0, 28, 24);
                    x += 54;
                }
            }

            orbGlow.gameObject.SetActive(p.Value<bool?>("selectable") == true);
            bool priority = p.Value<bool?>("hasPriority") == true;
            orb.transform.localScale = Vector3.one * (priority ? 1.07f : 1f);
            ring.color = priority ? Color.white : ringIdle;
        }

        /// <summary>The engine names mana by letter or by word; both give the gem's color.</summary>
        static char ManaLetter(string name)
        {
            if (string.IsNullOrEmpty(name)) return 'C';
            switch (name.ToLowerInvariant())
            {
                case "white": return 'W';
                case "blue": return 'U';
                case "black": return 'B';
                case "red": return 'R';
                case "green": return 'G';
                case "colorless": return 'C';
                default: return char.ToUpperInvariant(name[0]);
            }
        }

        public void Pulse(int delta)
        {
            orb.gameObject.AddComponent<Flash>().Color = delta < 0 ? Theme.Danger : Color.white;
        }
    }

    /// <summary>Briefly tints an image (damage, life change).</summary>
    public class Flash : MonoBehaviour
    {
        public Color Color = Color.red;
        Image img;
        Color original;
        float t;

        void Start()
        {
            img = GetComponent<Image>();
            if (img == null) { Destroy(this); return; }
            original = img.color;
        }

        void Update()
        {
            if (img == null) return;
            t += Time.deltaTime;
            float k = Mathf.Sin(Mathf.Clamp01(t / 0.5f) * Mathf.PI);
            img.color = Color.Lerp(original, Color, k);
            if (t >= 0.5f)
            {
                img.color = original;
                Destroy(this);
            }
        }
    }

    /// <summary>Makes a glow breathe slowly (its alpha rises and falls) to draw the eye.</summary>
    public class Throb : MonoBehaviour
    {
        public float Low = 0.45f, Speed = 3.2f;
        Graphic g;
        float full;

        void Awake()
        {
            g = GetComponent<Graphic>();
            if (g != null) full = g.color.a;
        }

        void Update()
        {
            if (g == null) return;
            var c = g.color;
            c.a = full * Mathf.Lerp(Low, 1f, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * Speed));
            g.color = c;
        }
    }

    /// <summary>Calls back when Esc is pressed (opens and closes the pause menu).</summary>
    public class KeyWatcher : MonoBehaviour
    {
        public Action OnEscape;

        void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (OnEscape != null && Input.GetKeyDown(KeyCode.Escape)) OnEscape();
#endif
        }
    }

    /// <summary>Forwards pointer enter/exit to a callback (used for card previews in lists).</summary>
    public class HoverRelay : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        public Action<bool> OnHover;
        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e) { if (OnHover != null) OnHover(true); }
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e) { if (OnHover != null) OnHover(false); }
    }
}

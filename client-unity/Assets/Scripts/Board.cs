// Battle for the Planes - the game table. Rebuilt from every "state" message the engine sends:
// cards are matched by id, so they glide from zone to zone instead of popping.
//
// Layout (1920x1080 reference, 0,0 = screen center):
//   left column  : player panels (life, counts, mana) and command zones
//   middle       : opponent lands / opponent creatures / phase strip / your creatures / your lands / your hand
//   right column : stack, game log, prompt with the OK / Cancel buttons
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public class Board
    {
        readonly EngineConnection engine;
        readonly RectTransform layer, overlay, cardsLayer, shadowsLayer;
        readonly Dictionary<int, CardWidget> widgets = new Dictionary<int, CardWidget>();
        readonly Dictionary<int, PlayerHud> huds = new Dictionary<int, PlayerHud>();
        readonly List<string> log = new List<string>();

        Text phaseText, promptText, logText;
        Button okButton, cancelButton, passButton;
        RectTransform stackList;
        Image previewPanel;
        RawImage previewArt;
        Text previewText;
        GameObject dialog;
        JObject state;
        int youId = -1;

        static readonly Vector2 FieldSize = new Vector2(110, 154);
        static readonly Vector2 LandSize = new Vector2(92, 129);
        static readonly Vector2 HandSize = new Vector2(150, 210);
        // how high each zone's cards sit above the table, in metres
        const float HandLift = 1f, CombatLift = 0.2f;
        const float FieldCenterX = -60, FieldWidth = 1220;

        public Board(RectTransform layer, RectTransform overlay, EngineConnection engine)
        {
            this.layer = layer;
            this.overlay = overlay;
            this.engine = engine;
            BuildStatic();
            // cards lie on the table in perspective (see TableView); the panels stay flat on screen
            cardsLayer = TableView.CreateCardCanvas(layer, out shadowsLayer);
            BuildPreview();
        }

        // ------------------------------------------------------------------ static parts

        void BuildStatic()
        {
            var strip = UIKit.Panel("PhaseStrip", layer, new Color(0, 0, 0, 0.35f));
            strip.rectTransform.Place(FieldCenterX, 75, FieldWidth, 34);
            strip.raycastTarget = false;
            phaseText = UIKit.Label("Phase", strip.transform, "", 20, Theme.Brass);
            phaseText.rectTransform.Fill();

            // right column
            var stackPanel = UIKit.Panel("StackPanel", layer, Theme.Panel);
            stackPanel.rectTransform.Place(780, 340, 330, 360);
            var stackTitle = UIKit.Label("StackTitle", stackPanel.transform, "THE STACK", 18, Theme.Brass, TextAnchor.UpperCenter, FontStyle.Bold);
            stackTitle.rectTransform.Fill(8);
            stackList = UIKit.ScrollList("StackList", stackPanel.transform, out _);
            ((RectTransform)stackList.parent.parent).Fill(8);
            ((RectTransform)stackList.parent.parent).offsetMax = new Vector2(-8, -36);

            var logPanel = UIKit.Panel("LogPanel", layer, Theme.Panel);
            logPanel.rectTransform.Place(780, 60, 330, 180);
            logPanel.raycastTarget = false;
            logText = UIKit.Label("Log", logPanel.transform, "", 15, Theme.TextDim, TextAnchor.LowerLeft);
            logText.rectTransform.Fill(10);

            var prompt = UIKit.Panel("Prompt", layer, Theme.Panel);
            prompt.rectTransform.Place(780, -250, 330, 400);
            prompt.gameObject.AddComponent<Outline>().effectColor = new Color(Theme.Aether.r, Theme.Aether.g, Theme.Aether.b, 0.5f);
            promptText = UIKit.Label("PromptText", prompt.transform, "", 19, Theme.Text, TextAnchor.UpperLeft);
            promptText.rectTransform.Place(0, 80, 300, 220);
            okButton = UIKit.Button("OK", prompt.transform, "OK", () => engine.Send(new { type = "action", action = "ok" }),
                (Color)new Color32(30, 110, 100, 255), 26);
            okButton.GetComponent<RectTransform>().Place(0, -80, 290, 58);
            cancelButton = UIKit.Button("Cancel", prompt.transform, "Cancel", () => engine.Send(new { type = "action", action = "cancel" }),
                null, 22);
            cancelButton.GetComponent<RectTransform>().Place(0, -142, 290, 48);
            passButton = UIKit.Button("PassTurn", prompt.transform, "Pass until my turn", () =>
                engine.Send(new { type = "action", action = "pass_until_end_of_turn" }), (Color)new Color32(60, 40, 90, 255), 18);
            passButton.GetComponent<RectTransform>().Place(0, -186, 290, 32);

            var concede = UIKit.Button("Concede", layer, "Concede", () => engine.Send(new { type = "action", action = "concede" }),
                (Color)new Color32(70, 20, 30, 230), 14);
            concede.GetComponent<RectTransform>().Place(890, 520, 120, 30);
        }

        void BuildPreview()
        {
            previewPanel = UIKit.Panel("Preview", overlay, new Color(0.03f, 0.03f, 0.08f, 0.96f));
            previewPanel.rectTransform.Place(-640, 60, 380, 640);
            previewPanel.raycastTarget = false;
            previewArt = UIKit.Rect("Art", previewPanel.transform).gameObject.AddComponent<RawImage>();
            previewArt.rectTransform.Place(0, 70, 360, 502);
            previewArt.raycastTarget = false;
            previewText = UIKit.Label("Text", previewPanel.transform, "", 18, Theme.Text, TextAnchor.UpperLeft);
            previewText.rectTransform.Place(0, 70, 350, 490);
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
                          "\n<color=#D6B062>" + card.Value<string>("typeLine") + "</color>\n\n" + card.Value<string>("oracleText");
            if (card.Value<bool?>("isCreature") == true)
                text += "\n\n<b>" + card.Value<int>("power") + " / " + card.Value<int>("toughness") + "</b>";
            var counters = card["counters"] as JObject;
            if (counters != null && counters.Count > 0)
                text += "\nCounters: " + string.Join(", ", counters.Properties().Select(p => p.Name + " x" + p.Value));
            previewText.text = text;
            previewText.enabled = true;
            previewArt.enabled = false;
            previewText.rectTransform.Place(0, 70, 350, 490);
            CardImages.Instance.Request(name, card.Value<string>("setCode"), tex =>
            {
                if (!previewPanel.gameObject.activeSelf) return;
                previewArt.texture = tex;
                previewArt.enabled = true;
                previewText.rectTransform.Place(0, -270, 350, 90);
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

            // phase strip
            var active = players.FirstOrDefault(p => p.Value<int>("id") == game.Value<int?>("activePlayerId"));
            phaseText.text = "Turn " + game.Value<int>("turn") + "  •  " + (active?.Value<string>("name") ?? "") +
                             "  •  " + PhaseName(game.Value<string>("phase"));

            // prompt + buttons
            var prompt = (JObject)msg["prompt"];
            promptText.text = CleanPrompt(prompt.Value<string>("message"));
            ApplyButton(okButton, (JObject)prompt["ok"]);
            ApplyButton(cancelButton, (JObject)prompt["cancel"]);
            passButton.interactable = prompt["ok"].Value<bool>("enabled");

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
            // Forge's priority prompt repeats the turn/phase that the strip already shows.
            if (s.StartsWith("Priority:")) return "Your move.\nPlay a card, or press OK to pass.";
            return s;
        }

        static string PhaseName(string p)
        {
            switch (p)
            {
                case "UNTAP": return "Untap";
                case "UPKEEP": return "Upkeep";
                case "DRAW": return "Draw";
                case "MAIN1": return "Main 1";
                case "COMBAT_BEGIN": return "Beginning of combat";
                case "COMBAT_DECLARE_ATTACKERS": return "Attackers";
                case "COMBAT_DECLARE_BLOCKERS": return "Blockers";
                case "COMBAT_FIRST_STRIKE_DAMAGE": return "First strike damage";
                case "COMBAT_DAMAGE": return "Combat damage";
                case "COMBAT_END": return "End of combat";
                case "MAIN2": return "Main 2";
                case "END_OF_TURN": return "End step";
                case "CLEANUP": return "Cleanup";
                default: return p ?? "";
            }
        }

        void LayoutPlayer(JObject p, bool isYou, HashSet<int> seen)
        {
            int id = p.Value<int>("id");
            if (!huds.TryGetValue(id, out var hud))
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
                if (!widgets.TryGetValue(id, out var w))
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
            if (dialog != null) return;
            engine.Send(new { type = "action", action = "select_card", cardId = w.Id });
        }

        void BuildStack(JArray stack)
        {
            UIKit.Clear(stackList);
            if (stack == null) return;
            foreach (JObject si in stack)
            {
                int sid = si.Value<int>("id");
                bool selectable = si.Value<bool?>("selectable") == true;
                var b = UIKit.Button("StackItem", stackList, si.Value<string>("text"), () =>
                {
                    if (selectable) engine.Send(new { type = "action", action = "select_stack_item", stackId = sid });
                }, selectable ? (Color)new Color32(120, 80, 30, 255) : Theme.PanelLight, 14);
                b.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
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
                    line = "<color=#D6B062>Turn " + data.Value<int>("turnNumber") + ": " + RefName(data["turnOwner"]) + "</color>";
                    break;
                case "LandPlayed":
                    line = RefName(data["player"]) + " plays " + RefName(data["land"]);
                    break;
                case "SpellAbilityCast":
                    line = "Cast: " + Shorten(RefName(data["si"]), 60);
                    break;
                case "PlayerLivesChanged":
                {
                    int pid = data["player"]?.Value<int>("id") ?? -1;
                    int delta = data.Value<int>("newLives") - data.Value<int>("oldLives");
                    if (huds.TryGetValue(pid, out var hud)) hud.Pulse(delta);
                    line = RefName(data["player"]) + (delta >= 0 ? " gains " : " loses ") + Mathf.Abs(delta) + " life";
                    break;
                }
                case "CardDamaged":
                {
                    int cid = data["card"]?.Value<int>("id") ?? -1;
                    if (widgets.TryGetValue(cid, out var w)) w.gameObject.AddComponent<Flash>().Color = Theme.Danger;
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

        static string RefName(JToken r) => r == null || r.Type == JTokenType.Null ? "?" : r.Value<string>("name");

        static string Shorten(string s, int n) => s == null ? "" : s.Length <= n ? s : s.Substring(0, n - 1) + "…";

        // ------------------------------------------------------------------ zone viewer

        void ShowZone(JObject player, string zone)
        {
            var cards = player["zones"]?[zone] as JArray;
            var d = Dialog(player.Value<string>("name") + " - " + zone + " (" + (cards?.Count ?? 0) + ")");
            var list = UIKit.ScrollList("List", d.transform, out _);
            ((RectTransform)list.parent.parent).Place(0, -10, 820, 480);
            if (cards != null)
                foreach (JObject c in cards)
                {
                    var b = UIKit.Button("Card", list, c.Value<string>("name") ?? "Hidden card", null, null, 20);
                    UIKit.Height(b, 44);
                    var hover = b.gameObject.AddComponent<HoverRelay>();
                    hover.OnHover = on => ShowPreview(on ? c : null);
                }
            var close = UIKit.Button("Close", d.transform, "Close", CloseDialog, null, 22);
            close.GetComponent<RectTransform>().Place(0, -300, 240, 54);
        }

        // ------------------------------------------------------------------ requests (questions from the engine)

        public void ShowRequest(JObject req)
        {
            string kind = req.Value<string>("kind");
            int requestId = req.Value<int>("requestId");
            switch (kind)
            {
                case "choose": ShowChoose(req, requestId); break;
                case "order": ShowOrder(req, requestId); break;
                case "confirm": ShowConfirm(req, requestId); break;
                case "text": ShowText(req, requestId); break;
                default:
                    Answer(requestId, new { type = "answer", requestId, choices = new int[0] });
                    break;
            }
        }

        void Answer(int requestId, object answer)
        {
            CloseDialog();
            previewPanel.gameObject.SetActive(false);
            engine.Send(answer);
        }

        GameObject Dialog(string title)
        {
            CloseDialog();
            var shade = UIKit.Panel("Dialog", overlay, new Color(0, 0, 0, 0.55f));
            shade.rectTransform.Fill();
            shade.transform.SetAsFirstSibling(); // keep the card preview above the dialog
            var box = UIKit.Panel("Box", shade.transform, Theme.Panel);
            box.rectTransform.Place(140, 0, 900, 700);
            box.gameObject.AddComponent<Outline>().effectColor = Theme.Brass;
            var t = UIKit.Label("Title", box.transform, title, 24, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Place(0, 300, 860, 80);
            dialog = shade.gameObject;
            return box.gameObject;
        }

        void CloseDialog()
        {
            if (dialog != null) Object.Destroy(dialog);
            dialog = null;
        }

        JObject CardFromRef(JObject opt)
        {
            if (opt.Value<string>("kind") == "card" && widgets.TryGetValue(opt.Value<int>("id"), out var w)) return w.Data;
            if (opt.Value<string>("kind") == "card")
                return new JObject { ["name"] = opt.Value<string>("name"), ["hidden"] = false };
            return null;
        }

        void ShowChoose(JObject req, int requestId)
        {
            var options = (JArray)req["options"];
            int min = req.Value<int>("min"), max = req.Value<int>("max");
            bool revealOnly = req.Value<bool?>("revealOnly") == true;
            bool multi = max > 1 || (min != max && max != 1);
            var picked = new List<int>();

            var box = Dialog(req.Value<string>("title"));
            var list = UIKit.ScrollList("Options", box.transform, out _);
            ((RectTransform)list.parent.parent).Place(0, -10, 820, 480);
            Button confirm = null;
            void Refresh()
            {
                if (confirm != null)
                    confirm.interactable = revealOnly || (picked.Count >= Mathf.Max(0, min) && (max < 0 || picked.Count <= max));
            }
            foreach (JObject opt in options)
            {
                int index = opt.Value<int>("index");
                Button b = null;
                b = UIKit.Button("Option", list, opt.Value<string>("name"), () =>
                {
                    if (revealOnly) return;
                    if (!multi)
                    {
                        Answer(requestId, new { type = "answer", requestId, choices = new[] { index } });
                        return;
                    }
                    if (picked.Contains(index)) picked.Remove(index); else picked.Add(index);
                    b.GetComponent<Image>().color = picked.Contains(index) ? (Color)new Color32(30, 110, 100, 255) : Theme.PanelLight;
                    Refresh();
                }, null, 20);
                UIKit.Height(b, 48);
                var card = CardFromRef(opt);
                if (card != null) b.gameObject.AddComponent<HoverRelay>().OnHover = on => ShowPreview(on ? card : null);
            }
            if (revealOnly || multi)
            {
                confirm = UIKit.Button("Confirm", box.transform, revealOnly ? "OK" : "Confirm", () =>
                    Answer(requestId, new { type = "answer", requestId, choices = picked.ToArray() }),
                    (Color)new Color32(30, 110, 100, 255), 24);
                confirm.GetComponent<RectTransform>().Place(-130, -300, 240, 56);
            }
            if (!revealOnly && min <= 0)
            {
                var none = UIKit.Button("None", box.transform, multi ? "Choose none" : "Skip", () =>
                    Answer(requestId, new { type = "answer", requestId, choices = new int[0] }), null, 22);
                none.GetComponent<RectTransform>().Place(multi ? 130 : 0, -300, 240, 56);
            }
            Refresh();
        }

        void ShowOrder(JObject req, int requestId)
        {
            var options = (JArray)req["options"];
            int min = req.Value<int>("min"), max = req.Value<int>("max");
            var order = new List<int>();
            var box = Dialog(req.Value<string>("title") + "\n<size=18>" + req.Value<string>("caption") + "  (click in order; first = top / first)</size>");
            box.GetComponentInChildren<Text>().supportRichText = true;
            var list = UIKit.ScrollList("Options", box.transform, out _);
            ((RectTransform)list.parent.parent).Place(0, -10, 820, 480);
            Button confirm = UIKit.Button("Confirm", box.transform, "Confirm", () =>
                Answer(requestId, new { type = "answer", requestId, choices = order.ToArray() }),
                (Color)new Color32(30, 110, 100, 255), 24);
            confirm.GetComponent<RectTransform>().Place(-130, -300, 240, 56);
            var buttons = new List<Button>();
            void Refresh()
            {
                confirm.interactable = order.Count >= Mathf.Min(min, options.Count) && order.Count <= Mathf.Max(max, 0);
                for (int i = 0; i < buttons.Count; i++)
                {
                    int pos = order.IndexOf(i);
                    string name = options[i].Value<string>("name");
                    UIKit.SetButtonText(buttons[i], pos >= 0 ? (pos + 1) + ".  " + name : name);
                }
            }
            for (int i = 0; i < options.Count; i++)
            {
                int index = i;
                var b = UIKit.Button("Option", list, "", () =>
                {
                    if (order.Contains(index)) order.Remove(index); else order.Add(index);
                    Refresh();
                }, null, 20);
                UIKit.Height(b, 48);
                buttons.Add(b);
                var card = CardFromRef((JObject)options[i]);
                if (card != null) b.gameObject.AddComponent<HoverRelay>().OnHover = on => ShowPreview(on ? card : null);
            }
            var reset = UIKit.Button("Reset", box.transform, "Reset", () => { order.Clear(); Refresh(); }, null, 22);
            reset.GetComponent<RectTransform>().Place(130, -300, 240, 56);
            Refresh();
        }

        void ShowConfirm(JObject req, int requestId)
        {
            var labels = (JArray)req["labels"];
            var box = Dialog(req.Value<string>("title"));
            var card = req["card"] as JObject;
            if (card != null && card.Type != JTokenType.Null)
            {
                var c = CardFromRef(card);
                if (c != null) ShowPreview(c);
            }
            var yes = UIKit.Button("Yes", box.transform, labels[0].ToString(), () =>
                Answer(requestId, new { type = "answer", requestId, value = true }), (Color)new Color32(30, 110, 100, 255), 26);
            yes.GetComponent<RectTransform>().Place(-150, -40, 260, 70);
            var no = UIKit.Button("No", box.transform, labels[1].ToString(), () =>
                Answer(requestId, new { type = "answer", requestId, value = false }), null, 26);
            no.GetComponent<RectTransform>().Place(150, -40, 260, 70);
        }

        void ShowText(JObject req, int requestId)
        {
            var box = Dialog(req.Value<string>("title") + "\n<size=18>" + req.Value<string>("message") + "</size>");
            box.GetComponentInChildren<Text>().supportRichText = true;
            var fieldBg = UIKit.Panel("Field", box.transform, Color.white);
            fieldBg.rectTransform.Place(0, 0, 500, 60);
            var input = fieldBg.gameObject.AddComponent<InputField>();
            var text = UIKit.Label("Text", fieldBg.transform, "", 26, Color.black, TextAnchor.MiddleLeft);
            text.rectTransform.Fill(10);
            text.supportRichText = false;
            input.textComponent = text;
            input.text = req.Value<string>("initial") ?? "";
            if (req.Value<bool?>("numeric") == true) input.contentType = InputField.ContentType.IntegerNumber;
            var ok = UIKit.Button("OK", box.transform, "OK", () =>
                Answer(requestId, new { type = "answer", requestId, value = input.text }), (Color)new Color32(30, 110, 100, 255), 24);
            ok.GetComponent<RectTransform>().Place(0, -120, 240, 56);
        }
    }

    /// <summary>Player panel: name, life orb (click it to target that player), counts, mana pool.</summary>
    public class PlayerHud
    {
        readonly Image orb;
        readonly Outline orbGlow;
        readonly Text life, info, mana;
        readonly int playerId;
        JObject data;

        public PlayerHud(RectTransform parent, JObject p, bool isYou, EngineConnection engine,
                         System.Action<JObject, string> showZone)
        {
            playerId = p.Value<int>("id");
            float y = isYou ? -330 : 330;
            var panel = UIKit.Panel(isYou ? "YouHud" : "OppHud", parent, Theme.Panel);
            panel.rectTransform.Place(-830, y, 250, 200);
            panel.gameObject.AddComponent<Outline>().effectColor = isYou ? Theme.Aether : Theme.Ember;

            var name = UIKit.Label("Name", panel.transform, p.Value<string>("name"), 22, Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            name.rectTransform.Place(0, 78, 240, 32);

            orb = UIKit.Panel("LifeOrb", panel.transform, isYou ? (Color)new Color32(30, 90, 90, 255) : (Color)new Color32(110, 50, 40, 255), Theme.Round);
            orb.rectTransform.Place(-60, 5, 100, 100);
            orbGlow = orb.gameObject.AddComponent<Outline>();
            orbGlow.effectDistance = new Vector2(4, -4);
            orbGlow.effectColor = Theme.Ember;
            orbGlow.enabled = false;
            var btn = orb.gameObject.AddComponent<Button>();
            btn.onClick.AddListener(() => engine.Send(new { type = "action", action = "select_player", playerId }));
            life = UIKit.Label("Life", orb.transform, "40", 40, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            life.rectTransform.Fill();

            info = UIKit.Label("Info", panel.transform, "", 15, Theme.TextDim, TextAnchor.MiddleLeft);
            info.rectTransform.Place(60, 5, 120, 100);
            mana = UIKit.Label("Mana", panel.transform, "", 16, Theme.Brass);
            mana.rectTransform.Place(0, -60, 240, 26);

            var grave = UIKit.Button("Graveyard", panel.transform, "Graveyard", () => showZone(data, "Graveyard"), null, 14);
            grave.GetComponent<RectTransform>().Place(-60, -85, 110, 24);
            var exile = UIKit.Button("Exile", panel.transform, "Exile", () => showZone(data, "Exile"), null, 14);
            exile.GetComponent<RectTransform>().Place(60, -85, 110, 24);
        }

        public void Apply(JObject p)
        {
            data = p;
            life.text = p.Value<int>("life").ToString();
            var z = (JObject)p["zoneSizes"];
            info.text = "Library " + z.Value<int>("library") + "\nHand " + z.Value<int>("hand") +
                        "\nGraveyard " + z.Value<int>("graveyard") + "\nExile " + z.Value<int>("exile");
            var pool = (JObject)p["manaPool"];
            var parts = pool.Properties().Where(pr => (int)pr.Value > 0).Select(pr => pr.Name + "×" + pr.Value);
            mana.text = string.Join("  ", parts);
            orbGlow.enabled = p.Value<bool?>("selectable") == true;
            if (p.Value<bool?>("hasPriority") == true) orb.transform.localScale = Vector3.one * 1.06f;
            else orb.transform.localScale = Vector3.one;
        }

        public void Pulse(int delta)
        {
            orb.gameObject.AddComponent<Flash>().Color = delta < 0 ? Theme.Danger : Theme.Aether;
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

    /// <summary>Forwards pointer enter/exit to a callback (used for card previews in lists).</summary>
    public class HoverRelay : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        public System.Action<bool> OnHover;
        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e) => OnHover?.Invoke(true);
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e) => OnHover?.Invoke(false);
    }
}

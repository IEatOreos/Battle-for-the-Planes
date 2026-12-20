// Battle for the Planes - every question the rules engine can ask the player.
//
// Forge asks through a handful of "request" kinds (see protocol/README.md). Each one gets a screen,
// built from a few reusable pieces:
//   Card picker   - a grid of card images with a search box (search your library, graveyard, reveal...)
//   Choice list   - text choices with a search box (modes, abilities, creature types, card names, players)
//   Color choice  - big color gems
//   Ordering      - two lists: "not chosen" and "chosen, in order", with arrows (scry, surveil, triggers...)
//   Number picker - X values and "how many"
//   Divide        - split an amount among targets (combat damage with trample, "divide 4 damage"...)
//   Yes / No      - optional costs, "you may", the commander going to the command zone
//   Text          - free text
//   Fallback      - anything unknown still gets a dialog; nothing can leave the game stuck
// Every screen has "Let the game decide" (answers {"auto": true}) and "Look at the table", which hides
// the question so you can study the board; a button brings it back.
//
// The zone tray (cards in a graveyard, exile or library that the current prompt wants clicked) is also
// here: see UpdateTray.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public class Decisions
    {
        readonly RectTransform overlay;
        readonly EngineConnection engine;
        readonly Action<JObject> preview;
        readonly Func<JObject, JObject> resolveCard;

        GameObject dialog, returnPill, tray;
        int openId = -1;
        readonly Queue<JObject> waiting = new Queue<JObject>();

        static readonly Color Picked = new Color32(30, 120, 108, 255);
        static readonly Color Row = new Color32(36, 42, 78, 240);
        static readonly Vector2 Tile = new Vector2(150, 210);

        public Decisions(RectTransform overlay, EngineConnection engine, Action<JObject> preview,
                         Func<JObject, JObject> resolveCard)
        {
            this.overlay = overlay;
            this.engine = engine;
            this.preview = preview;
            this.resolveCard = resolveCard;
        }

        public bool IsOpen { get { return openId >= 0; } }

        // ------------------------------------------------------------------ entry point

        public void Show(JObject req)
        {
            if (IsOpen) { waiting.Enqueue(req); return; }
            Open(req);
        }

        void Open(JObject req)
        {
            openId = req.Value<int>("requestId");
            try
            {
                string kind = req.Value<string>("kind");
                string style = req.Value<string>("style") ?? "";
                switch (kind)
                {
                    case "choose":
                        if (style == "cards") CardPicker(req);
                        else if (style == "colors") ColorChoice(req);
                        else ChoiceList(req);
                        break;
                    case "order": Ordering(req); break;
                    case "number": NumberPicker(req); break;
                    case "assign": Divide(req); break;
                    case "confirm": Confirm(req); break;
                    case "text": TextInput(req); break;
                    default: Fallback(req); break;
                }
            }
            catch (Exception ex)
            {
                // a screen that fails to build must never leave the engine waiting
                Debug.LogException(ex);
                Fallback(req);
            }
        }

        void Send(JObject answer)
        {
            answer["type"] = "answer";
            answer["requestId"] = openId;
            Close();
            engine.Send(answer);
            if (waiting.Count > 0) Open(waiting.Dequeue());
        }

        void SendChoices(IEnumerable<int> choices) => Send(new JObject { ["choices"] = new JArray(choices) });
        void SendValue(JToken value) => Send(new JObject { ["value"] = value });
        void SendAuto() => Send(new JObject { ["auto"] = true });

        void Close()
        {
            if (dialog != null) UnityEngine.Object.Destroy(dialog);
            if (returnPill != null) UnityEngine.Object.Destroy(returnPill);
            dialog = null;
            returnPill = null;
            openId = -1;
            preview(null);
        }

        /// <summary>The game ended or the board was torn down: drop everything without answering.</summary>
        public void Reset()
        {
            waiting.Clear();
            Close();
            if (tray != null) UnityEngine.Object.Destroy(tray);
            tray = null;
        }

        // ------------------------------------------------------------------ shared frame

        class Frame
        {
            public RectTransform Box, Body;
            public Text Title, Status;
            public RectTransform Footer;
        }

        Frame MakeFrame(JObject req, string subtitle, float width = 1040, float height = 760)
        {
            Close();
            openId = req.Value<int>("requestId");
            var shade = UIKit.Panel("Decision", overlay, new Color(0.01f, 0.01f, 0.04f, 0.62f));
            shade.rectTransform.Fill();
            shade.transform.SetAsFirstSibling(); // the card preview stays on top
            dialog = shade.gameObject;

            var box = MenuKit.Window("Box", shade.transform);
            box.Place(170, 0, width, height);
            MenuKit.FadeIn(box, 0.16f, 8f);

            var f = new Frame { Box = box };
            float left = -width / 2 + 30;
            var src = req["sourceCard"] as JObject;
            float titleX = 0, titleW = width - 60;
            if (src != null && src.Value<bool?>("hidden") != true && !string.IsNullOrEmpty(src.Value<string>("name")))
            {
                var t = CardTile(box, src, new Vector2(72, 100), null);
                t.rectTransform.Place(left + 36, height / 2 - 70, 72, 100);
                titleX = 50;
                titleW = width - 160;
            }
            f.Title = UIKit.Title("Title", box, Clean(req.Value<string>("title")), 26, Theme.Brass);
            f.Title.rectTransform.Place(titleX, height / 2 - 52, titleW, 64);
            f.Title.resizeTextForBestFit = true;
            f.Title.resizeTextMinSize = 16;
            f.Title.resizeTextMaxSize = 26;
            f.Status = UIKit.Label("Subtitle", box, subtitle ?? "", 18, Theme.TextDim);
            f.Status.rectTransform.Place(titleX, height / 2 - 100, titleW, 30);
            f.Status.supportRichText = true;

            f.Body = UIKit.Rect("Body", box);
            f.Body.Place(0, -10, width - 50, height - 260);

            f.Footer = UIKit.Rect("Footer", box);
            f.Footer.Place(0, -height / 2 + 68, width - 50, 64);

            // small helpers on the bottom left / right corners
            var auto = MenuKit.Btn("Auto", box, "Let the game decide", SendAuto, 15, new Color32(34, 38, 74, 255));
            auto.GetComponent<RectTransform>().Place(-width / 2 + 128, -height / 2 + 28, 200, 28);
            var look = MenuKit.Btn("Look", box, "Look at the table", Hide, 15, new Color32(34, 38, 74, 255));
            look.GetComponent<RectTransform>().Place(width / 2 - 128, -height / 2 + 28, 200, 28);
            return f;
        }

        /// <summary>Hides the question so the board can be studied; a pill brings it back.</summary>
        void Hide()
        {
            if (dialog == null) return;
            dialog.SetActive(false);
            preview(null);
            var pill = MenuKit.Btn("ReturnToQuestion", overlay, "Back to the question", () =>
            {
                if (returnPill != null) UnityEngine.Object.Destroy(returnPill);
                returnPill = null;
                if (dialog != null) dialog.SetActive(true);
            }, 22, null, true);
            pill.GetComponent<RectTransform>().Place(0, 470, 360, 60);
            returnPill = pill.gameObject;
        }

        Button FooterButton(Frame f, string text, Action onClick, float x, float w = 240, bool primary = false)
        {
            var b = MenuKit.Btn(text, f.Footer, text, onClick, 22, null, primary);
            b.GetComponent<RectTransform>().Place(x, 0, w, 56);
            return b;
        }

        InputField SearchBox(Frame f, Action<string> onChange, float y)
        {
            var box = MenuKit.Input("Search", f.Box, "Type to search...", 20);
            box.GetComponent<RectTransform>().Place(0, y, 520, 44);
            box.onValueChanged.AddListener(s => onChange(s ?? ""));
            return box;
        }

        static string Clean(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("\r", "").Trim();

        static bool Matches(JObject opt, string query)
        {
            if (string.IsNullOrEmpty(query)) return true;
            query = query.Trim().ToLowerInvariant();
            var card = opt["card"] as JObject;
            string hay = (opt.Value<string>("name") ?? "") + " " +
                         (card == null ? "" : card.Value<string>("typeLine") + " " + card.Value<string>("oracleText"));
            return hay.ToLowerInvariant().Contains(query);
        }

        JObject CardOf(JObject opt)
        {
            var card = opt["card"] as JObject;
            if (card != null) return card;
            if (!string.IsNullOrEmpty(opt.Value<string>("cardName")))
                return new JObject { ["name"] = opt.Value<string>("cardName"), ["hidden"] = false };
            return opt.Value<string>("kind") == "card" ? resolveCard(opt) : null;
        }

        /// <summary>A card image (or its name until the image arrives). Hover shows the big preview.</summary>
        Image CardTile(Transform parent, JObject card, Vector2 size, Action onClick)
        {
            bool hidden = card == null || card.Value<bool?>("hidden") == true;
            var bg = UIKit.Panel("Tile", parent, hidden ? Color.white : (Color)new Color32(30, 30, 44, 255),
                hidden ? Theme.CardBack : null);
            bg.rectTransform.sizeDelta = size;
            if (!hidden)
            {
                var name = UIKit.Label("Name", bg.transform, card.Value<string>("name"), 14, Theme.Text);
                name.rectTransform.Fill(6);
                var art = UIKit.Rect("Art", bg.transform).gameObject.AddComponent<RawImage>();
                art.rectTransform.Fill(2);
                art.raycastTarget = false;
                art.enabled = false;
                if (CardImages.Instance != null)
                    CardImages.Instance.Request(card.Value<string>("name"), CardImages.SetOf(card, "setCode"), tex =>
                    {
                        if (art == null) return;
                        art.texture = tex;
                        art.enabled = true;
                    });
                var hover = bg.gameObject.AddComponent<HoverRelay>();
                hover.OnHover = on => preview(on ? card : null);
            }
            if (onClick != null)
            {
                var b = bg.gameObject.AddComponent<Button>();
                b.onClick.AddListener(() => onClick());
            }
            return bg;
        }

        // ------------------------------------------------------------------ card picker

        void CardPicker(JObject req)
        {
            var options = ((JArray)req["options"]).Cast<JObject>().ToList();
            bool revealOnly = req.Value<bool?>("revealOnly") == true;
            int min = Math.Max(0, req.Value<int>("min"));
            int max = req.Value<int>("max");
            if (max < 0 || max > options.Count) max = options.Count;
            var picked = new List<int>();
            string query = "";

            string need = revealOnly ? options.Count + " card" + (options.Count == 1 ? "" : "s")
                : min == max ? "Choose " + max : max == 0 ? "" : "Choose " + (min == 0 ? "up to " + max : min + " to " + max);

            var f = MakeFrame(req, need);
            Action refresh = null, rebuild = null;
            bool search = options.Count > 8;
            ScrollRect scroll;
            var grid = MenuKit.ScrollGrid("Cards", f.Body, Tile, new Vector2(18, 18), out scroll);
            grid.parent.parent.GetComponent<RectTransform>().Fill();
            if (search) f.Body.offsetMax -= new Vector2(0, 40);

            Button confirm = null;
            if (revealOnly)
                FooterButton(f, "OK", () => SendChoices(new int[0]), 0, 240, true);
            else
            {
                confirm = FooterButton(f, "Confirm", () => SendChoices(picked), min == 0 ? -140 : 0, 240, true);
                if (min == 0) FooterButton(f, "Choose none", () => SendChoices(new int[0]), 140);
            }
            if (search) SearchBox(f, q => { query = q; rebuild(); }, f.Box.sizeDelta.y / 2 - 140);

            refresh = () =>
            {
                if (confirm != null) confirm.interactable = picked.Count >= min && picked.Count <= max;
                if (!revealOnly && max > 0)
                    f.Status.text = need + "   <color=#5CE6D6>" + picked.Count + " chosen</color>";
            };

            rebuild = () =>
            {
                UIKit.Clear(grid);
                int shown = 0;
                foreach (var opt in options)
                {
                    if (!Matches(opt, query)) continue;
                    if (++shown > 300) break;
                    int index = opt.Value<int>("index");
                    var card = CardOf(opt) ?? new JObject { ["name"] = opt.Value<string>("name"), ["hidden"] = false };
                    Image tile = null;
                    tile = CardTile(grid, card, Tile, revealOnly ? (Action)null : () =>
                    {
                        if (picked.Contains(index)) picked.Remove(index);
                        else
                        {
                            if (max == 1) picked.Clear();
                            if (picked.Count < max) picked.Add(index);
                        }
                        rebuild();
                    });
                    MenuKit.PassScroll(tile, scroll);
                    int pos = picked.IndexOf(index);
                    if (pos >= 0)
                    {
                        MenuKit.Halo(tile.transform, Theme.Aether, 23).gameObject.SetActive(true);
                        var badge = UIKit.Panel("Badge", tile.transform, Picked, Theme.Round);
                        badge.rectTransform.Place(Tile.x / 2 - 22, Tile.y / 2 - 22, 38, 38);
                        badge.raycastTarget = false;
                        UIKit.Label("N", badge.transform, (pos + 1).ToString(), 20, Color.white,
                            TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Fill();
                    }
                }
                refresh();
            };
            rebuild();
        }

        // ------------------------------------------------------------------ choice list

        void ChoiceList(JObject req)
        {
            var options = ((JArray)req["options"]).Cast<JObject>().ToList();
            bool revealOnly = req.Value<bool?>("revealOnly") == true;
            int min = Math.Max(0, req.Value<int>("min"));
            int max = req.Value<int>("max");
            if (max < 0 || max > options.Count) max = options.Count;
            bool single = max == 1;
            var picked = new List<int>();
            string query = "";
            const int Cap = 150;

            string need = revealOnly ? "" : single ? (min == 0 ? "Choose one, or skip" : "Choose one")
                : min == max ? "Choose " + max : "Choose " + (min == 0 ? "up to " + max : min + " to " + max);
            var f = MakeFrame(req, need, 900);
            Action rebuild = null;
            bool search = options.Count > 12;
            ScrollRect scroll;
            var list = UIKit.ScrollList("Options", f.Body, out scroll);
            ((RectTransform)list.parent.parent).Fill();
            if (search) f.Body.offsetMax -= new Vector2(0, 40);

            Button confirm = null;
            if (revealOnly) FooterButton(f, "OK", () => SendChoices(new int[0]), 0, 240, true);
            else if (!single) confirm = FooterButton(f, "Confirm", () => SendChoices(picked), min == 0 ? -140 : 0, 240, true);
            if (!revealOnly && min == 0)
                FooterButton(f, single ? "Skip" : "Choose none", () => SendChoices(new int[0]), single ? 0 : 140);
            if (search) SearchBox(f, q => { query = q; rebuild(); }, f.Box.sizeDelta.y / 2 - 140);

            rebuild = () =>
            {
                UIKit.Clear(list);
                var matching = options.Where(o => Matches(o, query)).ToList();
                foreach (var opt in matching.Take(Cap))
                {
                    int index = opt.Value<int>("index");
                    bool on = picked.Contains(index);
                    string label = opt.Value<string>("name") ?? "?";
                    var b = MenuKit.Btn("Option", list, (on ? "•  " : "") + label, revealOnly ? (Action)null : () =>
                    {
                        if (single) { SendChoices(new[] { index }); return; }
                        if (picked.Contains(index)) picked.Remove(index);
                        else if (picked.Count < max) picked.Add(index);
                        rebuild();
                    }, 20, on ? Picked : Row);
                    UnityEngine.Object.Destroy(b.GetComponent<HoverPop>());
                    var t = b.GetComponentInChildren<Text>();
                    t.alignment = TextAnchor.MiddleLeft;
                    t.rectTransform.offsetMin = new Vector2(18, 4);
                    UIKit.Height(b, label.Length > 70 ? 76 : 50);
                    MenuKit.PassScroll(b, scroll);
                    var card = CardOf(opt);
                    if (card != null) b.gameObject.AddComponent<HoverRelay>().OnHover = h => preview(h ? card : null);
                }
                if (matching.Count > Cap)
                {
                    var more = UIKit.Label("More", list, (matching.Count - Cap) + " more... type to narrow the list", 18,
                        Theme.TextDim);
                    UIKit.Height(more, 40);
                }
                if (confirm != null) confirm.interactable = picked.Count >= min && picked.Count <= max;
            };
            rebuild();
        }

        // ------------------------------------------------------------------ colors

        void ColorChoice(JObject req)
        {
            var options = ((JArray)req["options"]).Cast<JObject>().ToList();
            int min = Math.Max(0, req.Value<int>("min"));
            int max = req.Value<int>("max");
            if (max < 0 || max > options.Count) max = options.Count;
            bool single = max == 1;
            var picked = new List<int>();
            var f = MakeFrame(req, single ? "Choose a color" : "Choose " + (min == max ? max.ToString() : "up to " + max) + " colors", 900, 520);
            float size = 120, gap = 30, total = options.Count * size + (options.Count - 1) * gap;
            Button confirm = null;
            var gems = new List<Image>();
            for (int i = 0; i < options.Count; i++)
            {
                var opt = options[i];
                int index = opt.Value<int>("index");
                string sym = opt.Value<string>("symbol") ?? "C";
                var g = UIKit.Panel("Gem", f.Body, Color.white, MenuKit.Mana(string.IsNullOrEmpty(sym) ? 'C' : sym[0]));
                g.rectTransform.Place(-total / 2 + size / 2 + i * (size + gap), 30, size, size);
                gems.Add(g);
                var lbl = UIKit.Label("Name", f.Body, opt.Value<string>("name"), 20, Theme.Text);
                lbl.rectTransform.Place(-total / 2 + size / 2 + i * (size + gap), -55, size + 20, 30);
                var b = g.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                g.gameObject.AddComponent<HoverPop>().Scale = 1.08f;
                b.onClick.AddListener(() =>
                {
                    if (single) { SendChoices(new[] { index }); return; }
                    if (picked.Contains(index)) picked.Remove(index);
                    else if (picked.Count < max) picked.Add(index);
                    for (int k = 0; k < gems.Count; k++)
                    {
                        // chosen gems grow, the rest fade back
                        bool on = picked.Contains(options[k].Value<int>("index"));
                        gems[k].transform.localScale = Vector3.one * (on ? 1.16f : 1f);
                        var gc = gems[k].color;
                        gc.a = picked.Count == 0 || on ? 1f : 0.4f;
                        gems[k].color = gc;
                    }
                    confirm.interactable = picked.Count >= min && picked.Count <= max;
                });
            }
            if (!single)
            {
                confirm = FooterButton(f, "Confirm", () => SendChoices(picked), 0, 240, true);
                confirm.interactable = min == 0;
            }
            else if (min == 0) FooterButton(f, "Skip", () => SendChoices(new int[0]), 0);
        }

        // ------------------------------------------------------------------ ordering

        /// <summary>Two lists: what is not chosen (left) and what is chosen, in order (right).
        /// When everything must be chosen, only the ordered list is shown.</summary>
        void Ordering(JObject req)
        {
            var options = ((JArray)req["options"]).Cast<JObject>().ToList();
            int n = options.Count;
            int min = Mathf.Clamp(req.Value<int?>("min") ?? n, 0, n);
            int max = Mathf.Clamp(req.Value<int?>("max") ?? n, min, n);
            var chosen = new List<int>();
            var pre = req["preselected"] as JArray;
            if (pre != null) chosen.AddRange(pre.Select(t => (int)t).Where(i => i >= 0 && i < n));
            bool allRequired = min == n;
            if (allRequired) foreach (var o in options) if (!chosen.Contains(o.Value<int>("index"))) chosen.Add(o.Value<int>("index"));
            string caption = Clean(req.Value<string>("caption"));
            string firstLabel = string.IsNullOrEmpty(caption) ? "first" : caption.ToLowerInvariant();

            string need = allRequired ? "Use the arrows to put them in order. The top of the list is " + firstLabel + "."
                : (min == max ? "Choose " + max : "Choose " + (min == 0 ? "up to " + max : min + " to " + max)) +
                  ", then put them in order (top = " + firstLabel + ").";
            var f = MakeFrame(req, need);
            Action rebuild = null;
            float w = f.Body.sizeDelta.x;

            RectTransform left = null, right;
            ScrollRect leftScroll = null, rightScroll;
            if (!allRequired)
            {
                var lt = UIKit.Label("NotChosenTitle", f.Body, "Not chosen", 20, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                lt.rectTransform.Place(-w / 4, f.Body.sizeDelta.y / 2 - 14, w / 2 - 20, 28);
                left = UIKit.ScrollList("NotChosen", f.Body, out leftScroll);
                ((RectTransform)left.parent.parent).Place(-w / 4, -18, w / 2 - 20, f.Body.sizeDelta.y - 40);
            }
            var rtl = UIKit.Label("ChosenTitle", f.Body, allRequired ? "" : "Chosen, in order", 20, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
            rtl.rectTransform.Place(allRequired ? 0 : w / 4, f.Body.sizeDelta.y / 2 - 14, w / 2 - 20, 28);
            right = UIKit.ScrollList("Chosen", f.Body, out rightScroll);
            ((RectTransform)right.parent.parent).Place(allRequired ? 0 : w / 4, -18, allRequired ? w * 0.7f : w / 2 - 20,
                f.Body.sizeDelta.y - 40);

            Button confirm = FooterButton(f, "Confirm", () => SendChoices(chosen), -140, 240, true);
            FooterButton(f, "Reset", () =>
            {
                chosen.Clear();
                if (allRequired) chosen.AddRange(options.Select(o => o.Value<int>("index")));
                rebuild();
            }, 140);

            Func<RectTransform, ScrollRect, JObject, string, Action, RectTransform> rowWith = (parent, scroll, opt, prefix, onClick) =>
            {
                var row = MenuKit.RoundPanel("Row", parent, Row);
                UIKit.Height(row, 64);
                MenuKit.PassScroll(row, scroll);
                var card = CardOf(opt);
                float textLeft = 14;
                if (card != null)
                {
                    var thumb = CardTile(row.transform, card, new Vector2(40, 56), null);
                    thumb.rectTransform.anchorMin = thumb.rectTransform.anchorMax = new Vector2(0, 0.5f);
                    thumb.rectTransform.anchoredPosition = new Vector2(30, 0);
                    textLeft = 60;
                    row.gameObject.AddComponent<HoverRelay>().OnHover = h => preview(h ? card : null);
                }
                var label = UIKit.Label("Name", row.transform, prefix + (opt.Value<string>("name") ?? "?"), 18, Theme.Text, TextAnchor.MiddleLeft);
                label.rectTransform.Fill();
                label.rectTransform.offsetMin = new Vector2(textLeft, 2);
                label.rectTransform.offsetMax = new Vector2(-110, -2);
                if (onClick != null)
                {
                    var b = row.gameObject.AddComponent<Button>();
                    b.onClick.AddListener(() => onClick());
                }
                return (RectTransform)row.transform;
            };

            Action<RectTransform, string, float, Action> arrow = (row, icon, x, onClick) =>
            {
                var b = MenuKit.IconBtn("Arrow", row, icon, onClick, 44);
                var rt = b.GetComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = new Vector2(1, 0.5f);
                rt.sizeDelta = new Vector2(44, 44);
                rt.anchoredPosition = new Vector2(x, 0);
            };

            rebuild = () =>
            {
                if (left != null) UIKit.Clear(left);
                UIKit.Clear(right);
                if (left != null)
                    foreach (var opt in options)
                    {
                        int index = opt.Value<int>("index");
                        if (chosen.Contains(index)) continue;
                        rowWith(left, leftScroll, opt, "", () =>
                        {
                            if (chosen.Count < max) { chosen.Add(index); rebuild(); }
                        });
                    }
                for (int p = 0; p < chosen.Count; p++)
                {
                    int pos = p;
                    var opt = options.First(o => o.Value<int>("index") == chosen[pos]);
                    var row = rowWith(right, rightScroll, opt, (pos + 1) + ".  ", allRequired ? (Action)null : () =>
                    {
                        chosen.RemoveAt(pos);
                        rebuild();
                    });
                    if (pos > 0) arrow(row, "up", -78, () => { int tmp = chosen[pos - 1]; chosen[pos - 1] = chosen[pos]; chosen[pos] = tmp; rebuild(); });
                    if (pos < chosen.Count - 1) arrow(row, "down", -28, () => { int tmp = chosen[pos + 1]; chosen[pos + 1] = chosen[pos]; chosen[pos] = tmp; rebuild(); });
                }
                confirm.interactable = chosen.Count >= min && chosen.Count <= max;
            };
            rebuild();
        }

        // ------------------------------------------------------------------ numbers

        void NumberPicker(JObject req)
        {
            int min = req.Value<int?>("min") ?? 0;
            int? maxOrNull = req.Value<int?>("max");
            int max = maxOrNull ?? int.MaxValue;
            int value = Mathf.Clamp(req.Value<int?>("initial") ?? min, min, max);
            var f = MakeFrame(req, maxOrNull.HasValue ? "From " + min + " to " + max : "At least " + min, 760, 520);

            var field = MenuKit.Input("Value", f.Body, "", 48);
            field.GetComponent<RectTransform>().Place(0, 50, 220, 90);
            field.textComponent.alignment = TextAnchor.MiddleCenter;
            field.contentType = InputField.ContentType.IntegerNumber;
            Slider slider = null;

            Action<int, bool> set = (v, fromField) =>
            {
                value = Mathf.Clamp(v, min, max);
                if (!fromField) field.SetTextWithoutNotify(value.ToString());
                if (slider != null) slider.SetValueWithoutNotify(value);
            };
            field.onValueChanged.AddListener(s => { int v; if (int.TryParse(s, out v)) set(v, true); });
            field.onEndEdit.AddListener(s => set(value, false));

            Action<string, int, float> step = (text, delta, x) =>
            {
                var b = MenuKit.Btn("Step", f.Body, text, () => set(value + delta, false), 26);
                b.GetComponent<RectTransform>().Place(x, 50, 80, 80);
            };
            step("−", -1, -170);
            step("+", 1, 170);
            step("−5", -5, -260);
            step("+5", 5, 260);

            if (maxOrNull.HasValue && max - min <= 1000)
            {
                var bg = UIKit.Rect("Slider", f.Body);
                bg.Place(0, -60, 560, 30);
                slider = bg.gameObject.AddComponent<Slider>();
                var track = MenuKit.RoundPanel("Track", bg, new Color32(46, 50, 84, 255));
                track.rectTransform.Place(0, 0, 560, 10);
                var area = UIKit.Rect("HandleArea", bg).Fill();
                var handle = UIKit.Panel("Handle", area, Theme.Aether, Theme.Round);
                handle.rectTransform.sizeDelta = new Vector2(30, 30);
                slider.handleRect = handle.rectTransform;
                slider.targetGraphic = handle;
                slider.wholeNumbers = true;
                slider.minValue = min;
                slider.maxValue = max;
                slider.onValueChanged.AddListener(v => set((int)v, false));
                var lo = UIKit.Label("Min", f.Body, min.ToString(), 18, Theme.TextDim);
                lo.rectTransform.Place(-310, -60, 60, 30);
                var hi = UIKit.Label("Max", f.Body, max.ToString(), 18, Theme.TextDim);
                hi.rectTransform.Place(310, -60, 60, 30);
            }
            set(value, false);
            FooterButton(f, "Confirm", () => SendValue(value), -140, 240, true);
            FooterButton(f, "Cancel", () => SendValue(JValue.CreateNull()), 140);
        }

        // ------------------------------------------------------------------ dividing an amount

        void Divide(JObject req)
        {
            var targets = ((JArray)req["targets"]).Cast<JObject>().ToList();
            int amount = req.Value<int>("amount");
            bool combat = req.Value<bool?>("combat") == true;
            if (combat && req["sourceCard"] is JObject && targets.Count > 0) { CombatDamage(req, targets, amount); return; }
            bool atLeastOne = req.Value<bool?>("atLeastOne") == true;
            bool lethalFirst = req.Value<bool?>("lethalFirst") != false;
            string label = req.Value<string>("label") ?? "";
            var values = new int[targets.Count];
            if (atLeastOne) for (int i = 0; i < values.Length && i < amount; i++) values[i] = 1;

            var f = MakeFrame(req, "", 960);
            ScrollRect scroll;
            var list = UIKit.ScrollList("Targets", f.Body, out scroll);
            ((RectTransform)list.parent.parent).Fill();
            Button confirm = FooterButton(f, "Confirm", () => Send(new JObject { ["amounts"] = new JArray(values) }), 0, 240, true);
            if (req.Value<bool?>("maySkip") == true)
            {
                confirm.GetComponent<RectTransform>().anchoredPosition = new Vector2(-140, 0);
                FooterButton(f, "Decide later", () => Send(new JObject { ["skip"] = true }), 140);
            }
            var valueTexts = new List<Text>();

            Func<int, int> cap = i => Math.Min(targets[i].Value<int?>("max") ?? amount, amount);
            Func<int> remaining = () => amount - values.Sum();
            Func<bool> lethalToAll = () =>
            {
                for (int i = 0; i < targets.Count; i++)
                    if (targets[i].Value<bool?>("defender") != true && values[i] < targets[i].Value<int?>("lethal").GetValueOrDefault()) return false;
                return true;
            };

            Action refresh = () =>
            {
                for (int i = 0; i < values.Length; i++) valueTexts[i].text = values[i].ToString();
                int left = remaining();
                bool valid = left == 0;
                string why = left > 0 ? left + " " + label + " left to assign" : left < 0 ? "Too much assigned" : "All " + label + " assigned";
                if (combat && lethalFirst)
                {
                    int d = targets.FindIndex(t => t.Value<bool?>("defender") == true);
                    if (d >= 0 && values[d] > 0 && !lethalToAll())
                    {
                        valid = false;
                        why = "Each blocker needs lethal damage before the rest can trample over";
                    }
                }
                if (atLeastOne && values.Any(v => v < 1)) { valid = false; why = "Each one needs at least 1"; }
                f.Status.text = (valid ? "<color=#5CE6D6>" : "<color=#FF9646>") + why + "</color>";
                confirm.interactable = valid;
            };

            for (int i = 0; i < targets.Count; i++)
            {
                int k = i;
                var t = targets[i];
                var row = MenuKit.RoundPanel("Row", list, Row);
                UIKit.Height(row, 84);
                MenuKit.PassScroll(row, scroll);
                var card = t["card"] as JObject ?? CardOf(t);
                float textLeft = 20;
                if (card != null)
                {
                    var thumb = CardTile(row.transform, card, new Vector2(52, 72), null);
                    thumb.rectTransform.anchorMin = thumb.rectTransform.anchorMax = new Vector2(0, 0.5f);
                    thumb.rectTransform.anchoredPosition = new Vector2(40, 0);
                    textLeft = 80;
                }
                else if (!string.IsNullOrEmpty(t.Value<string>("symbol")))
                {
                    var gem = UIKit.Panel("Gem", row.transform, Color.white, MenuKit.Mana(t.Value<string>("symbol")[0]));
                    gem.rectTransform.anchorMin = gem.rectTransform.anchorMax = new Vector2(0, 0.5f);
                    gem.rectTransform.anchoredPosition = new Vector2(40, 0);
                    gem.rectTransform.sizeDelta = new Vector2(46, 46);
                    textLeft = 80;
                }
                string name = t.Value<string>("name") ?? "?";
                if (t.Value<bool?>("defender") == true) name += "  (trample)";
                if (t["lethal"] != null && t.Value<bool?>("defender") != true) name += "\n<size=15><color=#A0A2C0>lethal: " + t.Value<int>("lethal") + "</color></size>";
                var nl = UIKit.Label("Name", row.transform, name, 20, Theme.Text, TextAnchor.MiddleLeft);
                nl.supportRichText = true;
                nl.rectTransform.Fill();
                nl.rectTransform.offsetMin = new Vector2(textLeft, 4);
                nl.rectTransform.offsetMax = new Vector2(-330, -4);

                Action<string, float, Action> ctl = (text, x, a) =>
                {
                    var b = MenuKit.Btn("Ctl", row.transform, text, a, 22);
                    var rt = b.GetComponent<RectTransform>();
                    rt.anchorMin = rt.anchorMax = new Vector2(1, 0.5f);
                    rt.sizeDelta = new Vector2(text.Length > 2 ? 70 : 52, 52);
                    rt.anchoredPosition = new Vector2(x, 0);
                };
                ctl("−", -290, () => { values[k] = Math.Max(atLeastOne ? 1 : 0, values[k] - 1); refresh(); });
                var vt = UIKit.Label("Value", row.transform, "0", 30, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
                vt.rectTransform.anchorMin = vt.rectTransform.anchorMax = new Vector2(1, 0.5f);
                vt.rectTransform.sizeDelta = new Vector2(70, 52);
                vt.rectTransform.anchoredPosition = new Vector2(-220, 0);
                valueTexts.Add(vt);
                ctl("+", -150, () => { if (remaining() > 0 && values[k] < cap(k)) values[k]++; refresh(); });
                ctl("All", -70, () =>
                {
                    int lethal = t.Value<int?>("lethal").GetValueOrDefault();
                    int want = combat && lethal > 0 && t.Value<bool?>("defender") != true ? Math.Max(values[k], lethal) : values[k] + remaining();
                    values[k] = Mathf.Clamp(Math.Min(want, values[k] + remaining()), 0, cap(k));
                    refresh();
                });
            }
            refresh();
        }

        /// <summary>The usual split of combat damage: lethal damage to each blocker in the engine's order, the
        /// rest to the last blocker, or with trample to the player or planeswalker (BridgeGuiGame.autoCombatDamage
        /// does the same). Returns one amount per target, in the request's order.</summary>
        public static int[] AutoCombatSplit(IList<JObject> targets, int amount)
        {
            var values = new int[targets.Count];
            int left = amount;
            int defender = -1, lastBlocker = -1;
            for (int i = 0; i < targets.Count; i++)
                if (targets[i].Value<bool?>("defender") == true) defender = i; else lastBlocker = i;
            for (int i = 0; i < targets.Count; i++)
            {
                if (i == defender) continue;
                int lethal = Math.Max(0, targets[i].Value<int?>("lethal").GetValueOrDefault());
                int give = i == lastBlocker && defender < 0 ? left : Math.Min(left, lethal);
                values[i] = give;
                left -= give;
            }
            if (left > 0) values[defender >= 0 ? defender : Math.Max(0, lastBlocker)] += left;
            return values;
        }

        /// <summary>Assigning an attacker's combat damage among its blockers, laid out like the table: the attacker
        /// large on the left, its blockers side by side in the order the damage goes (First ... Last), each with
        /// its amount under it, and the player behind them when it tramples. It opens with the usual split already
        /// in (lethal damage to each blocker in turn), so Done alone is the common answer; any change turns the
        /// automatic split off, and switching it back on restores it. Amounts go back in the request's own order.</summary>
        void CombatDamage(JObject req, List<JObject> targets, int amount)
        {
            bool atLeastOne = req.Value<bool?>("atLeastOne") == true;
            bool lethalFirst = req.Value<bool?>("lethalFirst") != false;
            var attacker = (JObject)req["sourceCard"];
            var values = AutoCombatSplit(targets, amount);
            bool auto = true;
            int blockers = targets.Count(t => t.Value<bool?>("defender") != true);

            float width = Mathf.Clamp(560 + targets.Count * 210, 1000, 1500);
            var f = MakeFrame(req, "", width, 760);
            f.Title.text = "Assign Damage";
            Button confirm = FooterButton(f, "Done", () => Send(new JObject { ["amounts"] = new JArray(values) }), 0, 240, true);
            if (req.Value<bool?>("maySkip") == true)
            {
                confirm.GetComponent<RectTransform>().anchoredPosition = new Vector2(-140, 0);
                FooterButton(f, "Decide later", () => Send(new JObject { ["skip"] = true }), 140);
            }

            // the attacker, large on the left, with the damage it deals
            float bodyW = width - 50, left = -bodyW / 2;
            var big = CardTile(f.Body, attacker, new Vector2(230, 322), null);
            big.rectTransform.Place(left + 135, 10, 230, 322);
            var deals = UIKit.Label("Deals", f.Body, amount + " damage", 24, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
            deals.rectTransform.Place(left + 135, -186, 230, 36);
            var arrow = UIKit.Label("Arrow", f.Body, "›", 64, Theme.TextDim, TextAnchor.MiddleCenter);
            arrow.rectTransform.Place(left + 282, 10, 40, 80);

            var valueTexts = new Text[targets.Count];
            Button autoBtn = null;
            Action refresh = () =>
            {
                for (int i = 0; i < values.Length; i++) valueTexts[i].text = values[i].ToString();
                int leftOver = amount - values.Sum();
                bool valid = leftOver == 0;
                string why = leftOver > 0 ? leftOver + " damage left to assign" : leftOver < 0 ? "Too much damage assigned" : "All damage assigned";
                int d = targets.FindIndex(t => t.Value<bool?>("defender") == true);
                if (lethalFirst && d >= 0 && values[d] > 0)
                    for (int i = 0; i < targets.Count; i++)
                        if (i != d && values[i] < targets[i].Value<int?>("lethal").GetValueOrDefault())
                        {
                            valid = false;
                            why = "Each blocker needs lethal damage before the rest can trample over";
                        }
                if (atLeastOne && values.Any(v => v < 1)) { valid = false; why = "Each one needs at least 1"; }
                f.Status.text = (valid ? "<color=#5CE6D6>" : "<color=#FF9646>") + why + "</color>";
                confirm.interactable = valid;
                UIKit.SetButtonText(autoBtn, "Auto-assign damage: " + (auto ? "On" : "Off"));
            };
            autoBtn = MenuKit.Btn("AutoAssign", f.Body, "", () =>
            {
                auto = !auto;
                if (auto) values = AutoCombatSplit(targets, amount);
                refresh();
            }, 18, new Color32(34, 38, 74, 255));
            autoBtn.GetComponent<RectTransform>().Place(left + 135, -238, 260, 40);

            // the blockers (and the player, with trample) in the order the damage goes
            float slot = 200, x0 = left + 330 + slot / 2;
            for (int i = 0; i < targets.Count; i++)
            {
                int k = i;
                var t = targets[i];
                bool defender = t.Value<bool?>("defender") == true;
                float x = x0 + i * slot;
                string order = defender ? "Trample" : blockers == 1 ? "" : i == 0 ? "First" : k == blockers - 1 ? "Last" : (i + 1).ToString();
                var tag = UIKit.Label("Order", f.Body, order, 18, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                tag.rectTransform.Place(x, 196, slot - 10, 28);
                var card = t["card"] as JObject ?? CardOf(t);
                if (card != null && !defender)
                {
                    var tile = CardTile(f.Body, card, new Vector2(160, 224), null);
                    tile.rectTransform.Place(x, 60, 160, 224);
                }
                else
                {
                    var plate = MenuKit.RoundPanel("Player", f.Body, Row);
                    plate.rectTransform.Place(x, 60, 160, 224);
                    var pn = UIKit.Label("Name", plate.transform, t.Value<string>("name") ?? "Defender", 20, Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
                    pn.rectTransform.Fill(10);
                }
                int lethal = t.Value<int?>("lethal").GetValueOrDefault();
                if (!defender && t["lethal"] != null)
                {
                    var lt = UIKit.Label("Lethal", f.Body, "lethal " + lethal, 15, Theme.TextDim, TextAnchor.MiddleCenter);
                    lt.rectTransform.Place(x, -66, slot - 10, 22);
                }
                var vt = UIKit.Label("Value", f.Body, "0", 40, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
                vt.rectTransform.Place(x, -116, 70, 56);
                valueTexts[i] = vt;
                Func<int> cap = () => Math.Min(t.Value<int?>("max") ?? amount, amount);
                var minus = MenuKit.Btn("Less", f.Body, "−", () =>
                {
                    values[k] = Math.Max(atLeastOne ? 1 : 0, values[k] - 1);
                    auto = false;
                    refresh();
                }, 24);
                minus.GetComponent<RectTransform>().Place(x - 64, -116, 48, 48);
                var plus = MenuKit.Btn("More", f.Body, "+", () =>
                {
                    if (values.Sum() < amount && values[k] < cap()) values[k]++;
                    auto = false;
                    refresh();
                }, 24);
                plus.GetComponent<RectTransform>().Place(x + 64, -116, 48, 48);
            }
            refresh();
        }

        // ------------------------------------------------------------------ yes / no

        void Confirm(JObject req)
        {
            var labels = req["labels"] as JArray;
            string yes = labels != null && labels.Count > 0 ? labels[0].ToString() : "Yes";
            string no = labels != null && labels.Count > 1 ? labels[1].ToString() : "No";
            var card = req["card"] as JObject;
            JObject full = card == null ? null : (card["card"] as JObject ?? CardOf(card));
            if (full == null) full = req["sourceCard"] as JObject;
            var f = MakeFrame(req, "", 900, full != null ? 600 : 420);
            if (full != null)
            {
                var tile = CardTile(f.Body, full, new Vector2(180, 252), null);
                tile.rectTransform.Place(0, 10, 180, 252);
                preview(full);
            }
            bool defaultYes = req.Value<bool?>("defaultYes") != false;
            FooterButton(f, yes, () => SendValue(true), -150, 260, defaultYes);
            FooterButton(f, no, () => SendValue(false), 150, 260, !defaultYes);
        }

        // ------------------------------------------------------------------ text

        void TextInput(JObject req)
        {
            var f = MakeFrame(req, Clean(req.Value<string>("message")), 820, 440);
            var field = MenuKit.Input("Text", f.Body, "", 26);
            field.GetComponent<RectTransform>().Place(0, 0, 560, 64);
            field.text = req.Value<string>("initial") ?? "";
            if (req.Value<bool?>("numeric") == true) field.contentType = InputField.ContentType.IntegerNumber;
            FooterButton(f, "OK", () => SendValue(field.text), -140, 240, true);
            FooterButton(f, "Cancel", () => SendValue(JValue.CreateNull()), 140);
        }

        // ------------------------------------------------------------------ fallback

        /// <summary>A question this client does not know yet: show what we can, and always offer a way out.</summary>
        void Fallback(JObject req)
        {
            var f = MakeFrame(req, "(this kind of question has no special screen yet)", 900);
            var options = req["options"] as JArray;
            ScrollRect scroll;
            var list = UIKit.ScrollList("Options", f.Body, out scroll);
            ((RectTransform)list.parent.parent).Fill();
            if (options != null)
                foreach (var tok in options)
                {
                    var opt = tok as JObject;
                    if (opt == null) continue;
                    int index = opt.Value<int?>("index") ?? 0;
                    var b = MenuKit.Btn("Option", list, opt.Value<string>("name") ?? opt.ToString(), () => SendChoices(new[] { index }), 20, Row);
                    UIKit.Height(b, 50);
                    MenuKit.PassScroll(b, scroll);
                }
            FooterButton(f, "Let the game decide", SendAuto, 0, 320, true);
        }

        // ------------------------------------------------------------------ zone tray

        /// <summary>Shows the cards the current prompt wants clicked that are not on the table
        /// (graveyards, exile, libraries, the opponent's hand). Clicking one sends select_card.</summary>
        public void UpdateTray(JObject prompt)
        {
            var cards = prompt != null ? prompt["pickable"] as JArray : null;
            int max = prompt != null ? (prompt.Value<int?>("selectMax") ?? 0) : 0;
            if (tray != null) UnityEngine.Object.Destroy(tray);
            tray = null;
            if (cards == null || cards.Count == 0 || max <= 0) return;

            var panel = MenuKit.RoundPanel("ZoneTray", overlay, new Color32(16, 19, 40, 245));
            panel.transform.SetAsFirstSibling();
            float w = Mathf.Min(1180, 60 + cards.Count * 134);
            panel.rectTransform.Place(-60, 250, Mathf.Max(w, 520), 290);
            var edge = MenuKit.Frame(panel.transform, 1f);
            edge.color = Theme.Ember;
            tray = panel.gameObject;

            var zones = cards.Select(c => c.Value<string>("zone")).Where(z => z != null).Distinct().Select(ZoneName);
            var title = UIKit.Label("Title", panel.transform, "Choose from " + string.Join(" / ", zones) +
                "  (" + Clean(prompt.Value<string>("message")) + ")", 18, Theme.Ember);
            title.rectTransform.Place(0, 120, Mathf.Max(w, 520) - 30, 36);

            var row = UIKit.Rect("Row", panel.transform);
            row.Place(0, -18, Mathf.Max(w, 520) - 30, 220);
            var scroll = row.gameObject.AddComponent<ScrollRect>();
            scroll.vertical = false;
            scroll.scrollSensitivity = 40;
            var viewport = UIKit.Rect("Viewport", row).Fill();
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = UIKit.Rect("Content", viewport);
            content.anchorMin = new Vector2(0, 0);
            content.anchorMax = new Vector2(0, 1);
            content.pivot = new Vector2(0, 0.5f);
            content.sizeDelta = new Vector2(cards.Count * 134 + 10, 0);
            content.anchoredPosition = Vector2.zero;
            scroll.viewport = viewport;
            scroll.content = content;
            int i = 0;
            foreach (JObject c in cards)
            {
                int id = c.Value<int>("id");
                var tile = CardTile(content, c, new Vector2(124, 174), () =>
                    engine.Send(new { type = "action", action = "select_card", cardId = id }));
                tile.rectTransform.anchorMin = tile.rectTransform.anchorMax = new Vector2(0, 0.5f);
                tile.rectTransform.anchoredPosition = new Vector2(72 + i * 134, 0);
                if (c.Value<bool?>("chosen") == true)
                    MenuKit.Halo(tile.transform, Theme.Aether, 23).gameObject.SetActive(true);
                i++;
            }
        }

        static string ZoneName(string zone)
        {
            switch (zone)
            {
                case "Graveyard": return "a graveyard";
                case "Exile": return "exile";
                case "Library": return "a library";
                case "Hand": return "a hand";
                case "Command": return "the command zone";
                case "Stack": return "the stack";
                default: return zone;
            }
        }
    }
}

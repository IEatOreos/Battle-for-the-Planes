// Battle for the Planes - the two players on the table: a round portrait in a brass ring with the life
// total on a plate beneath it, the opponent's at the top of the table and yours at the bottom, between the
// battlefield and your hand. The portrait is the player's commander's art. Click it to pick that player
// (a target, or the player to attack). It glows when it can be picked, burns with a red ring while
// creatures attack it, and shakes, flashes and throws sparks when it is hit, with the damage floating up.
// The life on the plate can be held back for a moment, so it drops when the blow lands, not before.
// The AI's portrait can instead be one of Forge's avatars, picked on the menu's AI Opponent page.
// Each player's ring can be an avatar border (Borders.cs): yours from your Profile, the AI's from its page.
// The border only replaces the brass ring: the threat ring, the glows and the life plate stay above it.
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public class PlayerAvatar
    {
        public const float Size = 112f;
        public readonly RectTransform Root;
        readonly RectTransform body, plate;
        readonly RawImage art, border;
        readonly Image emblem, ring, pickGlow, threat, threatRing, flash, priorityGlow;
        readonly Text life;
        readonly RectTransform fx;
        readonly int playerId;
        string artKey;
        bool fixedPortrait;    // a Forge avatar: the commander's art doesn't replace it
        int shown = int.MinValue, target;
        float holdUntil;
        /// <summary>Glows as pickable whatever the engine says (an opponent you could switch your attack to).</summary>
        public bool ForcePick;
        /// <summary>Out of the game (more than two players: the others play on).</summary>
        public bool Out { get; private set; }
        readonly RectTransform cmdChip, outMark;
        readonly Text cmdText, cmdDetail;
        readonly Image turnGlow;
        /// <summary>Blows on their way (an attacker in mid-swing): the life waits for them.</summary>
        public int PendingHits;
        public float LastHit = -10f;
        /// <summary>When the last blow on its way is due to land (Time.time), for the end of a lost game.</summary>
        public float ContactDue = -10f;
        /// <summary>Called once each time the last blow on its way has landed (the life on the plate is settled).</summary>
        public Action Settled;
        /// <summary>OUT waits for the life on the plate: both show together once the last blow has landed.</summary>
        bool outWanted, outFinal;
        /// <summary>The life the game has announced since the last state (null: the state's own).</summary>
        int? announced;
        /// <summary>OUT is on the portrait now.</summary>
        public bool OutShown { get { return outMark.gameObject.activeSelf; } }
        /// <summary>Called when OUT comes up on the portrait (the copy by the name follows it).</summary>
        public Action OutCameUp;
        // the turn's sweep round the portrait (see SweepTurn)
        Image sweep;
        float sweepAt = -10f;

        /// <summary>The portrait (arrows that point at the player end here; attackers swing at it).</summary>
        public RectTransform Portrait { get { return body; } }

        public PlayerAvatar(RectTransform parent, RectTransform fxLayer, JObject p, bool isYou, Vector2 at,
                            EngineConnection engine, Action<int, bool> hovered)
        {
            playerId = p.Value<int>("id");
            fx = fxLayer;
            Root = UIKit.Rect(isYou ? "YouAvatar" : "OppAvatar", parent);
            Root.Place(at.x, at.y, Size, Size);

            // a dark pool under it so it reads on any board
            var shade = UIKit.Panel("Shade", Root, new Color(0, 0, 0, 0.75f), Skin.Sprite("glow"));
            shade.rectTransform.Place(0, -14, Size * 2.1f, Size * 2.1f);
            threat = UIKit.Panel("Threat", Root, new Color(1f, 0.22f, 0.12f, 0.95f), Skin.Sprite("glow"));
            threat.rectTransform.Place(0, 0, Size * 2.3f, Size * 2.3f);
            threat.gameObject.AddComponent<Throb>().Speed = 5f;
            pickGlow = UIKit.Panel("Pick", Root, new Color(Theme.Ember.r, Theme.Ember.g, Theme.Ember.b, 0.95f), Skin.Sprite("glow"));
            pickGlow.rectTransform.Place(0, 0, Size * 2.0f, Size * 2.0f);
            pickGlow.gameObject.AddComponent<Throb>();
            priorityGlow = UIKit.Panel("Turn", Root, new Color(Theme.Brass.r, Theme.Brass.g, Theme.Brass.b, 0.5f), Skin.Sprite("glow"));
            priorityGlow.rectTransform.Place(0, 0, Size * 1.7f, Size * 1.7f);

            body = UIKit.Rect("Body", Root);
            body.Place(0, 0, Size, Size);
            var back = UIKit.Panel("Back", body, MenuKit.Ink, Theme.Round);
            back.rectTransform.Fill(Size * 0.08f);
            // the portrait, cut to a circle
            var window = UIKit.Panel("Window", body, Color.white, Theme.Round);
            window.rectTransform.Fill(Size * 0.1f);
            window.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            art = UIKit.Rect("Art", window.transform).gameObject.AddComponent<RawImage>();
            art.rectTransform.Fill();
            art.color = new Color(1, 1, 1, 0);
            emblem = UIKit.Panel("Emblem", window.transform, new Color(1, 1, 1, 0.9f), Skin.Sprite("emblem"));
            emblem.rectTransform.Fill(-Size * 0.12f);
            flash = UIKit.Panel("Flash", window.transform, new Color(1, 0.2f, 0.1f, 0), Theme.Round);
            flash.rectTransform.Fill();
            ring = UIKit.Panel("Ring", body, Color.white, Skin.Sprite("orb_ring"));
            ring.rectTransform.Fill(-2);
            border = Borders.Layer(body, Size);     // in the ring's place, under the threat ring and the plate
            threatRing = UIKit.Panel("ThreatRing", body, new Color(1f, 0.32f, 0.2f, 0.9f), Skin.Sprite("orb_ring"));
            threatRing.rectTransform.Fill(-12);
            threatRing.gameObject.AddComponent<Spin>().DegreesPerSecond = isYou ? -50f : 50f;

            // the life total on a brass-rimmed plate that overlaps the bottom of the ring
            plate = UIKit.Rect("Plate", Root);
            plate.Place(0, -Size / 2f + 2, 84, 46);
            UIKit.Panel("Badge", plate, Color.white, Skin.Sprite("piece_badge")).rectTransform.Fill();
            life = UIKit.Title("Life", plate, "40", 26, Color.white);
            life.rectTransform.Fill(2);
            life.rectTransform.offsetMin = new Vector2(2, 3);
            var o = life.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0, 0, 0, 0.85f);
            o.effectDistance = new Vector2(1.4f, -1.4f);

            // whose turn it is (more than two players): a steady gold ring under the portrait
            turnGlow = UIKit.Panel("TurnRing", Root, new Color(Theme.Brass.r, Theme.Brass.g, Theme.Brass.b, 0.9f), Skin.Sprite("orb_ring"));
            turnGlow.rectTransform.Place(0, 0, Size + 26, Size + 26);
            turnGlow.transform.SetSiblingIndex(body.GetSiblingIndex());
            turnGlow.gameObject.SetActive(false);

            // commander damage taken (Commander: 21 from one commander and you are out), beside the life plate
            cmdChip = UIKit.Rect("CommanderDamage", Root);
            cmdChip.Place(Size / 2f + 16, -Size / 2f + 2, 74, 30);
            UIKit.Sliced("Back", cmdChip, "pill", new Color32(40, 14, 18, 235)).rectTransform.Fill();
            cmdText = UIKit.Label("N", cmdChip, "", 15, new Color32(255, 196, 160, 255), TextAnchor.MiddleCenter, FontStyle.Bold);
            cmdText.rectTransform.Fill();
            cmdText.supportRichText = true;
            cmdChip.gameObject.SetActive(false);
            // the whole list, under the portrait while the pointer is on it
            cmdDetail = UIKit.Label("CommanderDamageList", Root, "", 15, Theme.Text, TextAnchor.UpperCenter);
            cmdDetail.rectTransform.Place(0, -Size / 2f - 70, 320, 90);
            cmdDetail.supportRichText = true;
            MenuKit.Shadowed(cmdDetail, 0.95f);
            cmdDetail.gameObject.SetActive(false);

            // out of the game: the portrait greys and a mark lies across it
            outMark = UIKit.Rect("Out", Root);
            outMark.Place(0, 0, Size * 1.05f, 34);
            UIKit.Sliced("Band", outMark, "pill", new Color32(20, 20, 26, 235)).rectTransform.Fill();
            var outText = UIKit.Title("Text", outMark, "OUT", 20, new Color32(200, 200, 210, 255));
            outText.rectTransform.Fill();
            outMark.localEulerAngles = new Vector3(0, 0, 18);
            outMark.gameObject.SetActive(false);

            foreach (var g in Root.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            back.raycastTarget = true;     // the portrait catches the pointer
            var btn = back.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => engine.Send(new { type = "action", action = "select_player", playerId }));
            back.gameObject.AddComponent<HoverRelay>().OnHover = on =>
            {
                cmdDetail.gameObject.SetActive(on && cmdDetail.text.Length > 0);
                if (hovered != null) hovered(playerId, on);
            };

            threat.gameObject.SetActive(false);
            threatRing.gameObject.SetActive(false);
            pickGlow.gameObject.SetActive(false);
            Root.gameObject.AddComponent<Ticker>().Tick = Tick;
        }

        /// <summary>Shows a player: life, whether they can be picked or have priority, and their commander's art.</summary>
        public void Apply(JObject p)
        {
            target = p.Value<int>("life");
            announced = null;
            if (shown == int.MinValue) { shown = target; life.text = shown.ToString(); }
            Out = outFinal || p.Value<bool?>("hasLost") == true;
            pickGlow.gameObject.SetActive(!Out && (p.Value<bool?>("selectable") == true || p.Value<bool?>("chosen") == true || ForcePick));
            // a player knocked out by blows still landing: OUT comes up with the settled life, not before it
            outWanted = Out;
            if (!Out) outMark.gameObject.SetActive(false);
            else if (PendingHits <= 0 && Time.time >= holdUntil && shown == target && !outMark.gameObject.activeSelf)
            {
                outMark.gameObject.SetActive(true);
                if (OutCameUp != null) OutCameUp();
            }
            art.color = Out && OutShown ? new Color(0.35f, 0.35f, 0.38f, art.color.a) : new Color(1, 1, 1, art.color.a);
            CommanderDamage(p["commanderDamage"] as JArray);
            pickGlow.color = p.Value<bool?>("chosen") == true ? new Color(1, 1, 1, pickGlow.color.a) : new Color(Theme.Ember.r, Theme.Ember.g, Theme.Ember.b, pickGlow.color.a);
            bool priority = p.Value<bool?>("hasPriority") == true;
            priorityGlow.gameObject.SetActive(priority);
            ring.color = priority ? Color.white : new Color(0.8f, 0.8f, 0.8f, 1f);
            border.color = ring.color;

            var commander = fixedPortrait ? null : Commander(p);
            if (commander != null && CardImages.Instance != null)
            {
                string name = commander.Value<string>("name"), set = CardImages.SetOf(commander, "setCode");
                string key = name + "|" + set;
                if (key != artKey && !string.IsNullOrEmpty(name))
                {
                    artKey = key;
                    CardImages.Instance.Request(name, set, tex =>
                    {
                        if (art == null || artKey != key) return;
                        MenuKit.Cover(art, tex, 1f, 0.62f);
                        emblem.gameObject.SetActive(false);
                    }, "art_crop");
                }
            }
        }

        /// <summary>Shows whose turn it is (more than two players at the table).</summary>
        public void SetTurn(bool on)
        {
            if (turnGlow.gameObject.activeSelf != on) turnGlow.gameObject.SetActive(on && !Out);
        }

        /// <summary>The most combat damage one commander has dealt this player, on a chip beside the life (red from
        /// 15 on: 21 puts them out), and every commander's on hover.</summary>
        void CommanderDamage(JArray list)
        {
            int most = 0;
            var lines = new System.Collections.Generic.List<string>();
            if (list != null)
                foreach (var d in list.OfType<JObject>())
                {
                    int n = d.Value<int?>("amount") ?? 0;
                    if (n <= 0) continue;
                    most = Mathf.Max(most, n);
                    lines.Add(d.Value<string>("name") + ":  <b>" + n + "</b> of 21");
                }
            cmdChip.gameObject.SetActive(most > 0 && !Out);
            cmdText.text = "CMD " + (most >= 15 ? "<color=#FF6A5A>" + most + "</color>" : most.ToString());
            cmdDetail.text = lines.Count == 0 ? "" : "<color=#DEB868><size=13>COMMANDER DAMAGE</size></color>\n" + string.Join("\n", lines);
        }

        /// <summary>The player's commander, wherever it is (command zone, battlefield, graveyard...).</summary>
        static JObject Commander(JObject p)
        {
            var ids = p["commanderIds"] as JArray;
            var zones = p["zones"] as JObject;
            if (ids == null || ids.Count == 0 || zones == null) return null;
            int id = (int)ids[0];
            foreach (var z in zones.Properties())
                foreach (var c in (z.Value as JArray ?? new JArray()).OfType<JObject>())
                    if (c.Value<int>("id") == id && c.Value<bool?>("hidden") != true) return c;
            return null;
        }

        /// <summary>Shows Forge avatar number <paramref name="index"/> instead of the commander's art (a negative index: keep the art).</summary>
        public void UseForgeAvatar(int index)
        {
            if (index < 0 || !AiSetup.ShowAvatar(art, index)) return;
            fixedPortrait = true;
            emblem.gameObject.SetActive(false);
        }

        /// <summary>Puts avatar border <paramref name="id"/> in place of the brass ring (kept when it has no art).</summary>
        public void SetBorder(string id) { Borders.Show(border, ring, id); }

        public void SetThreat(bool on)
        {
            if (threat.gameObject.activeSelf == on) return;
            threat.gameObject.SetActive(on);
            threatRing.gameObject.SetActive(on);
        }

        /// <summary>The game says their life is this now; the state that carries it follows.</summary>
        public void Announce(int newLife) { announced = newLife; }

        /// <summary>The game is over for them (the result says so, ahead of the last state): OUT comes up with the settled life.</summary>
        public void MarkOut()
        {
            Out = outWanted = outFinal = true;
            if (announced != null) target = announced.Value;
        }

        /// <summary>The life on the plate, and OUT, show the game's word now (the blows have all landed at once).</summary>
        public void SettleNow()
        {
            if (announced != null) target = announced.Value;
            PendingHits = 0;
            holdUntil = 0;
            Tick();
        }

        /// <summary>Keeps the old life on the plate for a moment (an attacker is about to land its blow).</summary>
        public void HoldLife(float seconds) { holdUntil = Mathf.Max(holdUntil, Time.time + seconds); }

        /// <summary>The player takes a blow: shake, a red flash in the portrait, a burst of fire and sparks,
        /// and the damage floating up beside it. The life on the plate catches up now.</summary>
        public void Hit(int amount)
        {
            LastHit = Time.time;
            if (PendingHits > 0) PendingHits--;
            if (PendingHits == 0) holdUntil = 0;
            // the plate counts down blow by blow (never past where it is going to end), and settles with the last (9.12)
            if (announced != null) target = announced.Value;
            if (amount > 0 && shown != int.MinValue && shown - amount >= target) ShowLife(shown - amount);
            if (!Settings.ReducedMotion) Shake.On(body, 9f + Mathf.Min(amount, 10));
            flash.color = new Color(1, 0.2f, 0.1f, 0.75f);
            var at = Center();
            BattleFx.Blast(fx, at, new Color(1f, 0.45f, 0.15f, 0.95f), Size * 1.6f);
            BattleFx.Sparks(fx, at, new Color(1f, 0.7f, 0.3f, 1f), 14);
            if (amount <= 0) return;
            // blows close together: each number has a place of its own beside the portrait
            numberSlot = Time.time - numberAt < 0.7f ? (numberSlot + 1) % NumberSlots.Length : 0;
            numberAt = Time.time;
            BattleFx.FloatNumber(fx, at + new Vector2(Size * 0.85f, 10) + NumberSlots[numberSlot], "-" + amount, BattleFx.Hurt, 58);
        }

        static readonly Vector2[] NumberSlots = { Vector2.zero, new Vector2(84, -8), new Vector2(8, -58), new Vector2(92, -66), new Vector2(168, -16), new Vector2(176, -74) };
        int numberSlot;
        float numberAt = -10f;

        void ShowLife(int now)
        {
            bool lost = now < shown;
            shown = now;
            life.text = shown.ToString();
            plate.localScale = Vector3.one * (Settings.ReducedMotion ? 1.12f : 1.35f);
            life.color = lost ? BattleFx.Hurt : BattleFx.Healed;
        }

        /// <summary>The player gains life: a green glow and the amount floating up.</summary>
        public void Heal(int amount)
        {
            var at = Center();
            BattleFx.Blast(fx, at, new Color(0.45f, 1f, 0.6f, 0.7f), Size * 1.4f, 0.6f);
            if (amount > 0) BattleFx.FloatNumber(fx, at + new Vector2(Size * 0.85f, 10), "+" + amount, BattleFx.Healed, 50);
        }

        /// <summary>Where the portrait is, in the effects layer's units.</summary>
        public Vector2 Center()
        {
            if (fx == null) return Root.anchoredPosition;
            return (Vector2)fx.InverseTransformPoint(body.TransformPoint(body.rect.center));
        }

        /// <summary>Whose turn it is changed to this player: one short sweep of light round the portrait (about half a
        /// second), so the eye finds the new player. Reduced motion: the ring just glows and fades.</summary>
        public void SweepTurn()
        {
            if (sweep == null)
            {
                sweep = UIKit.Panel("TurnSweep", Root, new Color(Theme.Brass.r, Theme.Brass.g, Theme.Brass.b, 0f), Skin.Sprite("orb_ring"));
                sweep.raycastTarget = false;
                sweep.rectTransform.Place(0, 0, Size + 30, Size + 30);
                sweep.transform.SetSiblingIndex(body.GetSiblingIndex() + 1);
            }
            sweepAt = Time.time;
        }

        void TickSweep()
        {
            if (sweep == null) return;
            float t = Time.time - sweepAt, len = 0.55f;
            if (t < 0f || t > len) { if (sweep.color.a > 0f) sweep.color = new Color(sweep.color.r, sweep.color.g, sweep.color.b, 0f); return; }
            float u = t / len;
            float a = Mathf.Sin(u * Mathf.PI);
            bool reduced = Settings.ReducedMotion;
            sweep.color = new Color(1f, 0.86f, 0.5f, a * 0.95f);
            sweep.rectTransform.localScale = Vector3.one * (reduced ? 1.02f : 1f + 0.22f * u);
            sweep.rectTransform.localEulerAngles = new Vector3(0, 0, reduced ? 0f : -200f * u);
        }

        void Tick()
        {
            TickSweep();
            if (flash.color.a > 0)
            {
                var c = flash.color;
                c.a = Mathf.Max(0, c.a - Time.deltaTime * 2.2f);
                flash.color = c;
            }
            // a blow that never landed (its attacker vanished) must not freeze the plate
            if (PendingHits > 0 && Time.time > holdUntil + 1.5f) PendingHits = 0;
            if (shown != target && Time.time >= holdUntil && PendingHits <= 0)
                ShowLife(target);
            if (PendingHits <= 0 && Time.time >= holdUntil && shown == target)
            {
                if (outWanted && !outMark.gameObject.activeSelf)
                {
                    outMark.gameObject.SetActive(true);
                    art.color = new Color(0.35f, 0.35f, 0.38f, art.color.a);
                    if (OutCameUp != null) OutCameUp();
                }
                if (Settled != null) { var s = Settled; Settled = null; s(); }
            }
            if (plate.localScale.x > 1.001f)
            {
                float s = Mathf.Lerp(plate.localScale.x, 1f, 1f - Mathf.Exp(-Time.deltaTime * 9f));
                plate.localScale = Vector3.one * s;
                if (s < 1.02f) life.color = Color.white;
            }
        }
    }
}

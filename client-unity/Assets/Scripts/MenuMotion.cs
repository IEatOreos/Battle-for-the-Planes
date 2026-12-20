// Battle for the Planes - the menu's pressed-and-lit controls from the Step 1.2 to 1.6 art passes (Step 1.8
// integration): the compact tab bar, the Home feature and duel rows, the reward discs and the two Play faces.
//
// Every one of them is a PressFx: one owner for hover, keyboard focus and the press of a single target. A press
// arms on the primary button; leaving the target disarms that gesture for good, so a release after coming back
// is no click (Allow() says so to the button's click handler). Losing window focus or the control going away
// clears the press too. Keyboard focus lights a control like hover does, but a pointer press that selects a
// button does not count as keyboard focus.
//
// The lights ease with unscaled time from the value on screen, so a reversal never jumps. Reduced motion snaps.
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Planes
{
    public static class MenuEase
    {
        public static float QuadOut(float u) { u = Mathf.Clamp01(u); return 1f - (1f - u) * (1f - u); }
        public static float CubicOut(float u) { u = Mathf.Clamp01(u); float v = 1f - u; return 1f - v * v * v; }

        /// <summary>One frame of an exponential ease that covers 95% of the way in duration seconds.</summary>
        public static float Toward(float current, float target, float duration)
        {
            if (Settings.ReducedMotion || duration <= 0f) return target;
            float k = 1f - Mathf.Exp(-3f * Time.unscaledDeltaTime / duration);
            float v = current + (target - current) * k;
            return Mathf.Abs(target - v) < 0.002f ? target : v;
        }

        public static Color Hex(string rrggbb, float alpha = 1f)
        {
            Color c;
            if (!ColorUtility.TryParseHtmlString("#" + rrggbb, out c)) c = Color.white;
            c.a = alpha;
            return c;
        }

        /// <summary>A picture from the art folder as a plain, non-clicking image (null when the art is missing).</summary>
        public static Image Art(string name, Transform parent, string key, Color tint, float x, float y, float w, float h)
        {
            var sprite = ArtSlots.Sprite(key);
            if (sprite == null) return null;
            var img = UIKit.Panel(name, parent, tint, sprite);
            img.raycastTarget = false;
            img.rectTransform.Place(x, y, w, h);
            return img;
        }

        /// <summary>A thin keyboard-focus outline inside its parent: four edges, hidden until shown.</summary>
        public static RectTransform FocusRing(Transform parent, float inset, float thickness, Color color)
        {
            var ring = UIKit.Rect("FocusRing", parent).Fill(inset);
            for (int i = 0; i < 4; i++)
            {
                var e = UIKit.Panel("Edge" + i, ring, color);
                e.raycastTarget = false;
                var rt = e.rectTransform;
                bool vertical = i >= 2;
                rt.anchorMin = new Vector2(i == 3 ? 1 : 0, i == 1 ? 1 : 0);
                rt.anchorMax = new Vector2(i == 2 ? 0 : 1, i == 0 ? 0 : 1);
                rt.pivot = new Vector2(i == 3 ? 1 : 0, i == 1 ? 1 : 0);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = vertical ? new Vector2(thickness, 0) : new Vector2(0, thickness);
            }
            ring.gameObject.SetActive(false);
            return ring;
        }
    }

    /// <summary>Hover, keyboard focus and a press that can be cancelled, for one target. Subclasses draw it.</summary>
    public abstract class PressFx : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler,
                                    IPointerUpHandler, ISelectHandler, IDeselectHandler
    {
        protected enum Why { Enter, Leave, Down, Cancel, Release }

        protected bool over, focused, armed;
        bool cancelled;
        int cancelledFrame = -1;

        /// <summary>Runs when a press arms this target (the feature notes which slide it began on).</summary>
        public Action OnPress;

        /// <summary>Under the pointer or holding the keyboard focus.</summary>
        public bool Hot { get { return over || focused; } }
        public bool KeyboardFocus { get { return focused; } }
        /// <summary>Pressed and still on the target.</summary>
        public bool Held { get { return armed && over; } }

        public void OnPointerEnter(PointerEventData e)
        {
            if (over) return;
            over = true;
            Changed(Why.Enter);
        }

        public void OnPointerExit(PointerEventData e)
        {
            if (!over) return;
            over = false;
            if (armed) Cancel();
            else Changed(Why.Leave);
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (e != null && e.button != PointerEventData.InputButton.Left) return;
            if (!Accepts()) return;
            armed = true;
            cancelled = false;
            Changed(Why.Down);
            if (OnPress != null) OnPress();
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e != null && e.button != PointerEventData.InputButton.Left) return;
            if (cancelled) cancelledFrame = Time.frameCount;    // the click Unity may still send this frame is void
            if (!armed) return;
            armed = false;
            Changed(Why.Release);
        }

        // a pointer press selects the button too: only keyboard or controller selection lights the focus outline
        public void OnSelect(BaseEventData e)
        {
            if (e is PointerEventData || focused) return;
            focused = true;
            Changed(Why.Enter);
        }

        public void OnDeselect(BaseEventData e)
        {
            if (!focused) return;
            focused = false;
            Changed(Why.Leave);
        }

        void Cancel()
        {
            armed = false;
            cancelled = true;
            cancelledFrame = Time.frameCount;
            Changed(Why.Cancel);
        }

        void OnApplicationFocus(bool has)
        {
            if (has) return;
            if (armed) Cancel();
            if (over) { over = false; Changed(Why.Leave); }
        }

        protected virtual void OnDisable()
        {
            if (armed) { armed = false; cancelled = true; cancelledFrame = Time.frameCount; }
            over = focused = false;
            Snap();
        }

        /// <summary>Whether the click ending this gesture may run: not after a drag off the target, lost focus or a
        /// press that was refused. A keyboard submit is always allowed.</summary>
        public bool Allow()
        {
            bool ok = !(cancelled && cancelledFrame == Time.frameCount);
            cancelled = false;
            return ok;
        }

        /// <summary>False while the control is moving or covered (the Play menu in transit): a pointer press then
        /// doesn't arm, so its release is no click either.</summary>
        protected virtual bool Accepts() { return true; }

        protected abstract void Changed(Why why);
        /// <summary>Jumps every light to its resting value (disable, reduced motion).</summary>
        protected abstract void Snap();
    }

    /// <summary>A tab of the compact bar (Option B): cool light on hover and focus, warm light and the one
    /// amber rule on the selected page, a black shade while pressed. Glyph and label tints follow the state.</summary>
    public class NavTabFx : PressFx
    {
        public Image Warm, Cool, Shade, Rule, Glyph;
        public Text Label;
        public bool Home;

        struct Look { public Color glyph, label; public float cool, warm, shade; }

        static readonly Color GlyphIdle = MenuEase.Hex("DCE2F2"), LabelIdle = MenuEase.Hex("C8CFDF"),
            GlyphOn = MenuEase.Hex("FFDC92"), LabelOn = MenuEase.Hex("FFEDC9"),
            GlyphDown = MenuEase.Hex("A9AABC"), LabelDown = MenuEase.Hex("A2A9BC");

        bool selected, started;
        Look cur, from, to;
        float t, duration;
        bool cubic;

        Look Target()
        {
            var l = new Look();
            if (armed && over)
            {
                l.glyph = GlyphDown; l.label = LabelDown;
                l.cool = 0; l.shade = 85f / 255f; l.warm = selected ? 116f / 255f : 0f;
                return l;
            }
            l.shade = 0;
            if (selected)
            {
                l.glyph = GlyphOn; l.label = LabelOn; l.warm = 116f / 255f; l.cool = Hot ? 32f / 255f : 0f;
            }
            else if (Hot)
            {
                l.glyph = Color.white; l.label = Color.white; l.cool = 80f / 255f; l.warm = 0;
            }
            else
            {
                l.glyph = GlyphIdle; l.label = LabelIdle; l.cool = 0; l.warm = 0;
            }
            if (Home) l.glyph = Color.white;      // the compass keeps its own colours except while pressed
            return l;
        }

        void Go(float seconds, bool cubicCurve)
        {
            if (!started) { started = true; cur = Target(); Apply(); return; }
            from = cur;
            to = Target();
            t = 0;
            duration = Settings.ReducedMotion ? 0f : seconds;
            cubic = cubicCurve;
            if (duration <= 0f) { cur = to; Apply(); }
        }

        protected override void Changed(Why why)
        {
            switch (why)
            {
                case Why.Enter: Go(0.065f, true); break;
                case Why.Leave: Go(0.155f, false); break;
                case Why.Down: Go(0.048f, false); break;
                default: Go(0.100f, false); break;     // cancel, drag off, release on the same page
            }
        }

        /// <summary>UpdateNav: this tab owns the page or gives it up. The rule moves at once; the lights ease.</summary>
        public void SetSelected(bool on)
        {
            if (started && on == selected) return;
            bool first = !started;
            selected = on;
            if (Rule != null) Rule.gameObject.SetActive(on);
            if (first) { Go(0, false); return; }
            if (on) { cur.warm = 0f; Go(0.130f, true); }
            else { cur.warm = 0f; Go(0.100f, false); }      // the old warm light and rule are given up together
        }

        protected override void Snap()
        {
            if (!started) return;
            cur = to = Target();
            duration = 0;
            Apply();
        }

        void Update()
        {
            if (duration <= 0f || t >= duration) return;
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / duration);
            float e = cubic ? MenuEase.CubicOut(u) : MenuEase.QuadOut(u);
            cur.glyph = Color.Lerp(from.glyph, to.glyph, e);
            cur.label = Color.Lerp(from.label, to.label, e);
            cur.cool = Mathf.Lerp(from.cool, to.cool, e);
            cur.warm = Mathf.Lerp(from.warm, to.warm, e);
            cur.shade = Mathf.Lerp(from.shade, to.shade, e);
            Apply();
        }

        void Apply()
        {
            if (Glyph != null) Glyph.color = cur.glyph;
            if (Label != null) Label.color = cur.label;
            SetAlpha(Cool, cur.cool);
            SetAlpha(Warm, cur.warm);
            SetAlpha(Shade, cur.shade);
        }

        static void SetAlpha(Image img, float a)
        {
            if (img == null) return;
            var c = img.color;
            c.a = a;
            img.color = c;
            bool show = a > 0.001f;
            if (img.enabled != show) img.enabled = show;
        }
    }

    /// <summary>A header utility (wildcards, coins, packs, level, inbox, options): a soft light under the pointer.</summary>
    public class UtilityFx : PressFx
    {
        public Image Light;
        float h;

        protected override void Changed(Why why) { }
        protected override void Snap() { h = Hot ? 1 : 0; Apply(); }

        void Update()
        {
            float target = Hot && !(armed && over) ? 1f : 0f;
            float v = MenuEase.Toward(h, target, target > h ? 0.065f : 0.155f);
            if (v == h) return;
            h = v;
            Apply();
        }

        void Apply()
        {
            if (Light == null) return;
            Light.color = new Color(1, 1, 1, h);
            Light.enabled = h > 0.001f;
        }
    }

    /// <summary>A Home panel (the feature or a duel row): the art lifts inside its frame and the brass light comes
    /// up under the pointer; a dark shade while pressed. Geometry, text and the click target never move.</summary>
    public class PanelFx : PressFx
    {
        public RectTransform Lift;
        public Image Light, Shade;
        public RectTransform Focus;
        public float LightMax = 1f, ShadeMax = 0.27f;
        float h, p;

        protected override void Changed(Why why) { if (Focus != null) Focus.gameObject.SetActive(focused); }
        protected override void Snap() { h = Hot ? 1 : 0; p = 0; Apply(); }

        void Update()
        {
            float hv = MenuEase.Toward(h, Hot ? 1f : 0f, Hot ? 0.105f : 0.155f);
            float pv = MenuEase.Toward(p, Held ? 1f : 0f, Held ? 0.048f : 0.100f);
            if (hv == h && pv == p) return;
            h = hv; p = pv;
            Apply();
        }

        void Apply()
        {
            if (Lift != null)
            {
                float s = Settings.ReducedMotion ? 1f : 1f + 0.02f * h - 0.012f * p;
                Lift.localScale = new Vector3(s, s, 1f);
            }
            if (Light != null) { Light.color = new Color(1, 1, 1, LightMax * h); Light.enabled = h > 0.001f; }
            if (Shade != null) { Shade.color = new Color(0, 0, 0, ShadeMax * p); Shade.enabled = p > 0.001f; }
        }
    }

    /// <summary>A small Home control (carousel arrow or dot): its hover picture, and 91% while pressed.</summary>
    public class SwapFx : PressFx
    {
        public Image Picture;
        public Sprite Idle, Hover;
        public bool Selected;
        public Sprite SelectedSprite;
        float p;

        protected override void Changed(Why why) { Paint(); }
        protected override void Snap() { p = 0; Paint(); transform.localScale = Vector3.one; }

        public void Paint()
        {
            if (Picture == null) return;
            var s = Selected && SelectedSprite != null ? SelectedSprite : Hot && Hover != null ? Hover : Idle;
            if (s != null && Picture.sprite != s) Picture.sprite = s;
        }

        void Update()
        {
            float v = MenuEase.Toward(p, Held ? 1f : 0f, Held ? 0.048f : 0.100f);
            if (v == p) return;
            p = v;
            float s = 1f - 0.09f * p;
            transform.localScale = new Vector3(s, s, 1f);
        }
    }

    /// <summary>A reward disc: the halo comes up under the pointer or focus, a press darkens the face.</summary>
    public class DiscFx : PressFx
    {
        public Image Halo, Press;
        public RectTransform Focus;
        float h, p;

        protected override void Changed(Why why) { if (Focus != null) Focus.gameObject.SetActive(focused); }
        protected override void Snap() { h = Hot ? 1 : 0; p = 0; Apply(); }

        void Update()
        {
            float hv = MenuEase.Toward(h, Hot ? 1f : 0f, Hot ? 0.065f : 0.155f);
            float pv = MenuEase.Toward(p, Held ? 1f : 0f, Held ? 0.048f : 0.100f);
            if (hv == h && pv == p) return;
            h = hv; p = pv;
            Apply();
        }

        void Apply()
        {
            if (Halo != null) { Halo.color = new Color(1, 1, 1, h); Halo.enabled = h > 0.001f; }
            if (Press != null) { Press.color = new Color(1, 1, 1, p); Press.enabled = p > 0.001f; }
        }
    }

    /// <summary>The illuminated Play face (Step 1.6, B), on Home and in the Play menu: the aura, the face group
    /// (face, hover light, press darkening and the PLAY lettering, which sink together), and the keyboard outline.</summary>
    public class PlayFaceFx : PressFx
    {
        public Image Aura, Light, Press, Focus;
        public RectTransform FaceGroup;
        /// <summary>The Play menu says when its controls may take a press (not while it moves).</summary>
        public Func<bool> Ready;
        float h, p;

        protected override bool Accepts() { return Ready == null || Ready(); }
        protected override void Changed(Why why) { if (Focus != null) Focus.enabled = focused; }
        protected override void Snap() { h = Hot ? 1 : 0; p = 0; Apply(); }

        void Start() { Apply(); }

        void Update()
        {
            float hv = MenuEase.Toward(h, Hot ? 1f : 0f, Hot ? 0.065f : 0.155f);
            float pv = MenuEase.Toward(p, Held ? 1f : 0f, Held ? 0.048f : 0.100f);
            if (hv == h && pv == p) return;
            h = hv; p = pv;
            Apply();
        }

        void Apply()
        {
            if (Aura != null) Aura.color = new Color(1, 1, 1, 0.86f - 0.38f * p);
            if (Light != null) { Light.color = new Color(1, 1, 1, h * (1f - p)); Light.enabled = h * (1f - p) > 0.001f; }
            if (Press != null) { Press.color = new Color(1, 1, 1, p); Press.enabled = p > 0.001f; }
            if (FaceGroup != null)
            {
                float s = 1f - 0.024f * p;
                FaceGroup.localScale = new Vector3(s, s, 1f);
                FaceGroup.anchoredPosition = new Vector2(0, -2f * p);
            }
        }
    }

    /// <summary>Calls OnDestroyed when its object goes away (the Play menu's persistent root).</summary>
    public class DestroyNotice : MonoBehaviour
    {
        public Action OnDestroyed;
        void OnDestroy() { if (OnDestroyed != null) OnDestroyed(); }
    }
}

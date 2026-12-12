// Battle for the Planes - the turn's phases above the Next button: five antique-gold emblems (beginning,
// first main, combat, second main, end: diamond, card, crossed swords, card, diamond). The phase the game
// is in lights up in neon blue: its dark inside fills with light, a glow breathes around it, and it
// pops up a little as the game moves into it.
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public class PhaseTrack
    {
        /// <summary>The emblem art in Resources/UI: phase_X (the emblem), phase_X_lit (its inside, white, to be
        /// tinted) and phase_X_glow (a soft halo, white). All three of a shape are the same size, with
        /// <see cref="Pad"/> source pixels of room around the art for the glow.</summary>
        static readonly string[] Shapes = { "diamond", "card", "swords", "card", "diamond" };
        const float Pad = 44f;
        /// <summary>Screen units per source pixel: a card emblem stands about 32 high.</summary>
        const float PixelScale = 0.134f;
        const float Gap = 9f;
        public static readonly Color Neon = new Color32(56, 178, 255, 255), NeonFill = new Color32(160, 232, 255, 255);

        readonly RectTransform[] holders = new RectTransform[5];
        readonly Image[] glows = new Image[5], lits = new Image[5], bases = new Image[5];
        readonly float[] level = new float[5];
        int current = -1;
        float poppedAt = -10f;

        /// <summary>Builds the row, centred on <paramref name="at"/> in <paramref name="parent"/>.</summary>
        public PhaseTrack(RectTransform parent, Vector2 at)
        {
            var row = UIKit.Rect("Phases", parent);
            row.anchoredPosition = at;
            row.sizeDelta = Vector2.zero;
            // sizes first, to centre the row on the art (the glow room does not count)
            var size = new Vector2[5];
            float total = 0;
            for (int i = 0; i < 5; i++)
            {
                var sp = Skin.Sprite("phase_" + Shapes[i]);
                var tex = sp != null ? sp.texture : null;
                size[i] = tex != null ? new Vector2(tex.width, tex.height) * PixelScale : new Vector2(24, 24);
                total += size[i].x - 2 * Pad * PixelScale + (i > 0 ? Gap : 0);
            }
            float x = -total / 2;
            for (int i = 0; i < 5; i++)
            {
                float art = size[i].x - 2 * Pad * PixelScale;
                var h = UIKit.Rect("Phase" + i, row);
                h.Place(x + art / 2, 0, size[i].x, size[i].y);
                holders[i] = h;
                glows[i] = Layer(h, "phase_" + Shapes[i] + "_glow", Neon);
                // the glow reaches a little further than its picture
                glows[i].rectTransform.Fill(-size[i].y * 0.12f);
                bases[i] = Layer(h, "phase_" + Shapes[i], Color.white);
                lits[i] = Layer(h, "phase_" + Shapes[i] + "_lit", NeonFill);
                x += art + Gap;
            }
            foreach (var g in row.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            row.gameObject.AddComponent<Ticker>().Tick = Animate;
            Animate();
        }

        static Image Layer(RectTransform holder, string sprite, Color color)
        {
            var img = UIKit.Panel(sprite, holder, color, Skin.Sprite(sprite));
            img.preserveAspect = true;
            img.rectTransform.Fill();
            return img;
        }

        /// <summary>Which emblem a step of the turn lights (PhaseNames: untap, upkeep, draw, main 1, combat, main 2, end).</summary>
        public static int SlotOf(int step)
        {
            if (step < 0) return -1;
            if (step <= 2) return 0;
            return Mathf.Min(step - 2, 4);
        }

        /// <summary>Lights the emblem of this slot (0 to 4; -1 lights none).</summary>
        public void Show(int slot)
        {
            if (slot == current) return;
            current = slot;
            poppedAt = Time.unscaledTime;
        }

        void Animate()
        {
            float now = Time.unscaledTime, dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            float since = now - poppedAt;
            // the pop: up quickly, then settling back with a little give
            float pop = since < 0f ? 0f : Mathf.Sin(Mathf.Clamp01(since / 0.16f) * Mathf.PI / 2f) * Mathf.Exp(-since * 5.5f);
            float breathe = 0.5f + 0.5f * Mathf.Sin(now * 2.6f);
            for (int i = 0; i < 5; i++)
            {
                if (holders[i] == null) return;
                float target = i == current ? 1f : 0f;
                level[i] = Mathf.MoveTowards(level[i], target, dt * (target > level[i] ? 7f : 3.5f));
                float l = level[i];
                bool on = i == current;
                float flash = on ? pop : 0f;
                glows[i].color = new Color(Neon.r, Neon.g, Neon.b, Mathf.Clamp01(l * (0.62f + 0.3f * breathe) + flash * 0.6f));
                lits[i].color = new Color(NeonFill.r, NeonFill.g, NeonFill.b, Mathf.Clamp01(l * (0.86f + 0.14f * breathe) + flash * 0.3f));
                // unlit emblems sit back a little; the lit one stands forward
                bases[i].color = Color.Lerp(new Color(0.78f, 0.76f, 0.72f, 0.92f), Color.white, l);
                holders[i].localScale = Vector3.one * (1f + 0.08f * l + 0.3f * flash);
            }
        }
    }
}

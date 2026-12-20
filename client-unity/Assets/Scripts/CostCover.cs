// Battle for the Planes - hiding a card's mana cost on its board tile.
//
// A tile shows the top of the real card picture (Scryfall's 'normal' size, 488 x 680), and the tile leaves the
// mana cost out, like the big online clients' board. This finds the cost in the card's own name bar and paints
// it over with the bar's own colour, shading and grain, so the bar reads as one clean bar.
//
// It is a line-for-line copy of tools/ui/cost_cover2.py, which was tuned on 33 real card pictures of many
// frames (white, blue, black, red, green, gold, hybrid, artifact, planeswalker, showcase, Universes Beyond,
// Secret Lair, old border) and must give the same result pixel for pixel. Anything it does not recognise with
// confidence (old frames with no bar, odd frames, a name running into the cost) gives no cover, and the card
// keeps its symbols. Plain C#, no Unity types, so it can be checked outside the game.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Planes
{
    public static class CostCover
    {
        public const int W = 488, H = 680;
        const double NEAR = 60, PITCH = 24.5, PITCH_WIDE = 28.5, SPECKLED = 3.5, GRAINY = 6;

        /// <summary>The cover: the rectangle (pixels of the 488 x 680 picture, y from the top, ends exclusive) and
        /// its pixels, RGB, row by row from the top.</summary>
        public sealed class Result
        {
            public int X0, X1, Y0, Y1;
            public byte[] Rgb;
        }

        /// <summary>How many mana symbols a cost has ("{2}{G/U}{G/U}" gives 3), and how many of them are hybrid or
        /// Phyrexian (a '/' inside the braces: drawn larger).</summary>
        public static void Count(string cost, out int n, out int wide)
        {
            n = 0; wide = 0;
            if (string.IsNullOrEmpty(cost)) return;
            bool open = false, slash = false;
            foreach (char c in cost)
            {
                if (c == '{') { open = true; slash = false; n++; }
                else if (c == '/' && open) slash = true;
                else if (c == '}') { if (open && slash) wide++; open = false; }
            }
        }

        /// <summary>Finds the cost in a card picture (RGB, 488 x 680, rows from the top) and makes its cover, or
        /// null: keep the symbols.</summary>
        public static Result Make(byte[] rgb, int n, int wide)
        {
            if (rgb == null || rgb.Length != W * H * 3) return null;
            var img = new Img(rgb);
            int x0, x1, y0, y1;
            try
            {
                if (!FindCost(img, n, wide, out x0, out x1, out y0, out y1)) return null;
                return new Result { X0 = x0, X1 = x1, Y0 = y0, Y1 = y1, Rgb = Fill(img, x0, x1, y0, y1) };
            }
            catch (IndexOutOfRangeException) { return null; }
            catch (ArgumentException) { return null; }
        }

        // ------------------------------------------------------------------ the picture

        sealed class Img
        {
            readonly byte[] p;
            public Img(byte[] rgb) { p = rgb; }
            public int C(int y, int x, int ch)
            {
                if (y < 0 || y >= H || x < 0 || x >= W) throw new IndexOutOfRangeException();
                return p[(y * W + x) * 3 + ch];
            }
            public int Lum(int y, int x) { return (C(y, x, 0) + C(y, x, 1) + C(y, x, 2)) / 3; }
        }

        /// <summary>numpy's median: the middle value, or the mean of the two middle values.</summary>
        static double Median(List<double> v)
        {
            if (v.Count == 0) throw new ArgumentException("empty");
            v.Sort();
            int m = v.Count / 2;
            return v.Count % 2 == 1 ? v[m] : (v[m - 1] + v[m]) / 2.0;
        }

        static double[] Median3(List<int[]> px)
        {
            var r = new double[3];
            for (int ch = 0; ch < 3; ch++) r[ch] = Median(px.Select(q => (double)q[ch]).ToList());
            return r;
        }

        static int[] Px(Img a, int y, int x) { return new[] { a.C(y, x, 0), a.C(y, x, 1), a.C(y, x, 2) }; }

        static double Dist(int[] q, double[] r) { return Math.Abs(q[0] - r[0]) + Math.Abs(q[1] - r[1]) + Math.Abs(q[2] - r[2]); }

        /// <summary>Python's round(): halves go to the even neighbour.</summary>
        static int Round(double v) { return (int)Math.Round(v, MidpointRounding.ToEven); }

        /// <summary>Bar colour of row y: median of the pixels around the row's most common brightness (+-20).</summary>
        static double[] RowRef(Img a, int y, int x0, int x1, out double share)
        {
            var hist = new int[256];
            var lums = new int[x1 - x0];
            for (int x = x0; x < x1; x++) { lums[x - x0] = a.Lum(y, x); hist[lums[x - x0]]++; }
            int peak = 0, best = -1;
            for (int i = 0; i < 256; i++)
            {
                int s = 0;
                for (int j = i - 20; j <= i + 20; j++) if (j >= 0 && j < 256) s += hist[j];
                if (s > best) { best = s; peak = i; }
            }
            var sel = new List<int[]>();
            for (int x = x0; x < x1; x++) if (Math.Abs(lums[x - x0] - peak) <= 20) sel.Add(Px(a, y, x));
            share = (double)sel.Count / (x1 - x0);
            return Median3(sel);
        }

        // ------------------------------------------------------------------ finding the cost

        static bool FindCost(Img a, int n, int wide, out int rx0, out int rx1, out int ry0, out int ry1)
        {
            rx0 = rx1 = ry0 = ry1 = 0;
            if (n <= 0) return false;

            // 1. the bar's inside
            int xa = (int)(0.06 * W), xb = (int)(0.94 * W);
            double[][] refs = null;
            Func<int, double[], int, int> grow = (y, rf, step) =>
            {
                while (12 <= y + step && y + step <= 100)
                {
                    var ok = new List<int[]>();
                    for (int x = xa; x < xb; x++)
                    {
                        var q = Px(a, y + step, x);
                        if (Dist(q, rf) < 75) ok.Add(q);
                    }
                    if ((double)ok.Count / (xb - xa) < 0.3) break;
                    var nw = Median3(ok);
                    if (Math.Abs(nw[0] - rf[0]) + Math.Abs(nw[1] - rf[1]) + Math.Abs(nw[2] - rf[2]) >= 75) break;
                    y += step; rf = nw; refs[y] = nw;
                }
                return y;
            };
            int bestT = 0, bestB = 0; double[][] bestRefs = null;
            var tried = new HashSet<int>();
            foreach (int y in Enumerable.Range(28, 44).OrderBy(v => Math.Abs(v - 50)))
            {
                double share;
                var rf = RowRef(a, y, xa, xb, out share);
                if (share < 0.6 || (rf[0] + rf[1] + rf[2]) / 3.0 < 45 || tried.Contains(y)) continue;
                refs = new double[H][];
                for (int i = 0; i < H; i++) refs[i] = new double[3];
                refs[y] = rf;
                int t = grow(y, rf, -1), b = grow(y, rf, 1);
                for (int i = t; i <= b; i++) tried.Add(i);
                if (26 <= b - t + 1 && b - t + 1 <= 44 && (bestRefs == null || b - t > bestB - bestT))
                { bestT = t; bestB = b; bestRefs = refs; }
            }
            if (bestRefs == null) return false;
            int top = bestT, bot = bestB;
            var R_ = bestRefs;
            var rlum = new double[H];
            for (int i = 0; i < H; i++) rlum[i] = (R_[i][0] + R_[i][1] + R_[i][2]) / 3.0;
            Func<int, int, bool> near = (y, x) => Dist(Px(a, y, x), R_[y]) < NEAR;
            Func<int, int, bool> dark = (y, x) => a.Lum(y, x) < Math.Min(90, 0.45 * rlum[y]);

            // 2. the rounded right end
            int yy = top + 1, xx = (int)(0.80 * W);
            while (xx < W - 4 && !dark(yy, xx)) xx++;
            if (xx >= (int)(0.985 * W)) return false;
            var outl = new SortedDictionary<int, int> { { yy, xx } };
            for (int y = top + 2; y < bot; y++)
            {
                int p = outl[y - 1];
                bool found = false;
                foreach (int dx in new[] { 0, 1, -1, 2, -2 })
                    if (dark(y, p + dx)) { outl[y] = p + dx; found = true; break; }
                if (!found) return false;
            }
            var capin = new Dictionary<int, int>();
            foreach (var kv in outl)
            {
                int x = kv.Value, k = 0;
                while (k < 5 && dark(kv.Key, x - 1)) { x--; k++; }
                capin[kv.Key] = x - 1;
            }
            int mid = (top + bot) / 2;
            if (!(outl[mid] >= outl[top + 1] + 2 && outl.Values.Max() - outl.Values.Min() <= 14)) return false;

            // 3. the symbols' right edge
            var core = Enumerable.Range(mid - 10, 21).ToArray();
            Func<int, int> colbusy = x => core.Count(y => !near(y, x));
            Func<int, int> coldark = x => core.Count(y => dark(y, x));
            var edges = new List<int>();
            foreach (int y in core)
            {
                int x = capin[y] - 2;
                while (x > (int)(0.55 * W) && !dark(y, x)) x--;
                edges.Add(x);
            }
            edges.Sort();
            int Rd = edges[edges.Count - 3];
            int capmin = core.Min(y => capin[y]);

            // 4. the first symbol's left edge
            double width = (n - wide) * PITCH + wide * PITCH_WIDE;
            int Lexp = Round(Rd + 1 - width);
            int Ld = Rd, gap = 0, cx = Rd;
            while (cx >= Lexp - 10)
            {
                if (coldark(cx) >= 1) { Ld = cx; gap = 0; }
                else
                {
                    gap++;
                    if (gap > 6 && cx <= Lexp + PITCH / 2) break;
                }
                cx--;
            }
            int Rb = Rd;
            while (Rb + 1 <= Math.Min(capmin - 3, Rd + 5) && colbusy(Rb + 1) >= 4) Rb++;
            int R = Math.Max(Rb, Math.Min(capmin - 3, Round(Ld + width - 1)));
            int L = Ld;
            while (L > Ld - 3 && colbusy(L - 1) >= 3) L--;
            if (!(width - 10 <= Rd - Ld + 1 && width - 6 <= R - Ld + 1 && R - Ld + 1 <= width + 5) || gap <= 6) return false;

            Func<int, int> capAt = y => capin[Math.Min(Math.Max(y, top + 1), bot - 1)];
            Func<int, int> spanEnd = y => Math.Min(R, capAt(y) - 2);
            Func<int, int> rowbusy = y => { int c = 0; for (int x = Ld; x <= spanEnd(y); x++) if (!near(y, x)) c++; return c; };
            var sy = new List<int>();
            for (int y = top; y <= bot; y++)
            {
                int c = 0;
                for (int x = Ld; x <= spanEnd(y); x++) if (dark(y, x)) c++;
                if (c >= 2) sy.Add(y);
            }
            if (sy.Count == 0) return false;
            int sy0 = sy.Min(), sy1 = sy.Max(), d0 = sy0, d1 = sy1;
            while (sy0 - 1 > Math.Max(top, d0 - 5) && rowbusy(sy0 - 1) >= 4) sy0--;
            while (sy1 + 1 < Math.Min(bot, d1 + 3) && rowbusy(sy1 + 1) >= 4) sy1++;

            // 5. the rectangle
            int y0 = Math.Max(top, sy0 - 1), y1 = Math.Min(bot, sy1 + 1);
            int x0 = L - 2;
            int capLow = int.MaxValue;
            for (int y = y0; y <= y1; y++) capLow = Math.Min(capLow, capAt(y));
            int x1 = Math.Min(R + 2, capLow - 1);
            if (x1 < R - 1) return false;
            foreach (int y in core)
                for (int x = x0 - 3; x < x0; x++)
                    if (dark(y, x) || a.Lum(y, x) > rlum[y] + 70) return false;
            rx0 = x0; rx1 = x1 + 1; ry0 = y0; ry1 = y1 + 1;
            return true;
        }

        // ------------------------------------------------------------------ painting it over

        static List<int[]> PlainPx(Img a, int ra, int rb, int xa, int xb, double[] like, double tol)
        {
            var r = new List<int[]>();
            for (int y = ra; y < rb; y++)
                for (int x = xa; x < xb; x++)
                {
                    var q = Px(a, y, x);
                    if (Dist(q, like) < tol) r.Add(q);
                }
            return r;
        }

        static double[] PlainMedian(Img a, int ra, int rb, int xa, int xb, double[] like, double tol)
        {
            var ok = PlainPx(a, ra, rb, xa, xb, like, tol);
            return ok.Count >= 4 ? Median3(ok) : null;
        }

        static byte[] Fill(Img a, int x0, int x1, int y0, int y1)
        {
            double share;
            // side colours
            var probe = PlainPx(a, y0, y1, x0 - 4, x0, RowRef(a, (y0 + y1) / 2, Math.Max(0, x0 - 40), x0, out share), 2 * NEAR);
            double grain = 0;
            if (probe.Count > 0)
            {
                var lum = probe.Select(q => (q[0] + q[1] + q[2]) / 3.0).ToList();
                double m = Median(new List<double>(lum));
                grain = Median(lum.Select(v => Math.Abs(v - m)).ToList());
            }
            int sw = grain >= GRAINY ? 12 : 4;
            int N = y1 - y0;
            var left = new double[N][];
            for (int k = 0; k < N; k++)
            {
                int y = y0 + k;
                var rf = RowRef(a, y, Math.Max(0, x0 - 40), x0, out share);
                var cl = PlainMedian(a, y - 2, y + 3, x0 - sw, x0, rf, NEAR);
                left[k] = cl ?? rf;
            }
            Func<int, int, double[], double[]> delta = (ra, rb, like) =>
            {
                var l = PlainMedian(a, ra, rb, x0 - sw, x0, like, NEAR);
                var r = PlainMedian(a, ra, rb, x1 - 4, x1, like, NEAR);
                return l == null || r == null ? new double[3] : new[] { r[0] - l[0], r[1] - l[1], r[2] - l[2] };
            };
            var dt = delta(y0 - 3, y0, left[0]);
            var db = delta(y1, y1 + 3, left[N - 1]);
            var right = new double[N][];
            for (int k = 0; k < N; k++)
            {
                double s = N == 1 ? 0 : (double)k / (N - 1);
                right[k] = new double[3];
                for (int ch = 0; ch < 3; ch++) right[k][ch] = left[k][ch] + dt[ch] * (1 - s) + db[ch] * s;
            }

            // the blend, row by row
            int w = x1 - x0;
            var rows = new double[N, w, 3];
            for (int k = 0; k < N; k++)
                for (int i = 0; i < w; i++)
                {
                    double t = (i + 0.5) / w;
                    for (int ch = 0; ch < 3; ch++) rows[k, i, ch] = left[k][ch] * (1 - t) + right[k][ch] * t;
                }

            // the bar's own grain, on a speckled bar
            if (grain >= SPECKLED)
            {
                var rl = left.Select(c => (c[0] + c[1] + c[2]) / 3).ToArray();
                Func<int, bool> letterFree = x =>
                {
                    for (int k = 0; k < N; k++)
                    {
                        var q = Px(a, y0 + k, x);
                        double l = (q[0] + q[1] + q[2]) / 3.0;
                        if (!(l > 0.45 * rl[k] && l < rl[k] + 70)) return false;
                    }
                    return true;
                };
                int sx = x0;
                while (sx > x0 - 16 && letterFree(sx - 1)) sx--;
                int sw2 = x0 - sx;
                if (sw2 >= 6)
                {
                    int period = 2 * sw2 - 2;
                    for (int k = 0; k < N; k++)
                    {
                        int y = y0 + k;
                        var res = new double[sw2][];
                        for (int j = 0; j < sw2; j++)
                        {
                            int x = sx + j;
                            var block = new List<int[]>();
                            for (int by = y - 1; by < y + 2; by++)
                                for (int bx = Math.Max(sx, x - 2); bx < Math.Min(x0, x + 3); bx++) block.Add(Px(a, by, bx));
                            var med = Median3(block);
                            var q = Px(a, y, x);
                            res[j] = new[] { q[0] - med[0], q[1] - med[1], q[2] - med[2] };
                        }
                        int off = (k * 7 + k * k * 3) % period;
                        for (int i = 0; i < w; i++)
                        {
                            int p = (i + off) % period;
                            int idx = x0 - sx - 1 - (p < sw2 ? p : period - p);
                            for (int ch = 0; ch < 3; ch++) rows[k, i, ch] = rows[k, i, ch] + res[idx][ch];
                        }
                    }
                }
            }

            var outp = new byte[N * w * 3];
            for (int k = 0; k < N; k++)
                for (int i = 0; i < w; i++)
                    for (int ch = 0; ch < 3; ch++)
                        outp[(k * w + i) * 3 + ch] = (byte)Math.Max(0, Math.Min(255, Round(rows[k, i, ch])));
            return outp;
        }
    }
}

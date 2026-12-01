using UnityEngine;

namespace Rago
{
    /// <summary>
    /// (3.79) What a FOLDED vest and a ROLLED-UP backpack look like. They used to be the vest squashed flat with two black
    /// bands round it, and a plain tube with two rings. Now:
    ///   VEST - folded in half with the fold rounded along the bottom, the side panels (cummerbund) tucked in at the ends,
    ///          the front panel with its webbing rows and a name patch facing out, the shoulder straps folded over the top
    ///          with their buckles, two compression straps round it with side-release buckles, and a grab handle on top.
    ///   PACK - rolled up tight: the rolled layers show as a spiral on each end, the edge of the last wrap runs along the
    ///          roll, two compression straps with buckles and loose tails, the shoulder straps tucked along the back, a
    ///          haul loop on top and a patch on the front.
    /// No game logic here (only MB and colours), so they can be rendered outside the game to check how they look.
    /// Vest submeshes: 0 shell, 1 fittings, 2 cloth, 3 visor (ArmorBuilder.Materials). Pack: 0 cloth, 1 strap, 2 fittings
    /// (ArmorBuilder.BagMats).
    /// </summary>
    public static class FoldModels
    {
        static Color Lin(Color c) => new Color(Mathf.Pow(Mathf.Clamp01(c.r), 2.2f), Mathf.Pow(Mathf.Clamp01(c.g), 2.2f), Mathf.Pow(Mathf.Clamp01(c.b), 2.2f), 1f);
        static Color Mul(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, 1f);
        static readonly Color Black = new Color(0.05f, 0.05f, 0.055f), Webbing = new Color(0.17f, 0.17f, 0.16f);

        /// <summary>The size of a folded vest (W, H, T) given its open model's size: never bigger than the old squashed one,
        /// so it fits in every bag it fitted in before.</summary>
        public static Vector3 VestSize(Vector3 open, int style)
        {
            Vector3 old = Vector3.Scale(open, new Vector3(0.6f, 0.48f, 0.62f));
            float w = Mathf.Clamp(Mathf.Min(old.x - 0.024f, 0.28f), 0.16f, 0.3f);
            float h = Mathf.Clamp(Mathf.Min(old.y - 0.04f, 0.2f), 0.13f, 0.22f);
            float t = Mathf.Clamp(Mathf.Min(old.z - 0.02f, 0.085f + 0.01f * Mathf.Min(style, 3)), 0.06f, 0.13f);
            return new Vector3(w, h, t);
        }
        /// <summary>The box a folded vest of body size s takes up (with its straps and handle), centred on the item.</summary>
        public static Bounds VestBounds(Vector3 s) => new Bounds(new Vector3(0, 0.01f, 0), new Vector3(s.x + 0.024f, s.y + 0.04f, s.z + 0.02f));

        /// <summary>A folded vest, centred on (0, 0, 0), its front towards +z. s = (width, height, thickness) of the body.</summary>
        public static MB Vest(Color colour, Color trimColour, int style, Vector3 s)
        {
            var mb = new MB(4);
            Color c = Lin(colour), c2 = Mul(c, 0.84f), c3 = Mul(c, 0.7f), seam = Mul(c, 0.5f), t = Lin(trimColour);
            Color web = Lin(Webbing), blk = Lin(Black);
            float W = s.x, H = s.y, T = s.z;
            float yc = -H / 2f + T / 2f;            // the fold: a rounded edge along the bottom
            float top = H / 2f, mid = (yc + top) / 2f;
            // the body: the vest folded in half - two soft, padded layers (back and front) with a groove where they meet
            // round the top and the ends, joined by the rounded fold along the bottom
            float L = T / 2f, soft = Mathf.Min(0.024f, L * 0.45f);
            mb.Sub(2).Box(new Vector3(0, mid, -L / 2f), new Vector3(W, top - yc, L), c2, soft, 2);
            mb.Sub(2).Box(new Vector3(0, mid - 0.002f, L / 2f), new Vector3(W - 0.008f, top - yc - 0.004f, L), c2, soft, 2);
            mb.Sub(2).Box(new Vector3(0, mid, 0), new Vector3(W - 0.03f, top - yc - 0.02f, 0.02f), Mul(c2, 0.45f), 0f);   // the shadow in the groove
            mb.Sub(2).Cyl(new Vector3(-W / 2f + soft * 0.6f, yc, 0), new Vector3(W / 2f - soft * 0.6f, yc, 0), T / 2f, T / 2f, 22, c2, true);
            foreach (float sx in new[] { -1f, 1f })   // the fold's ends, rounded off like the rest of it
                mb.Sub(2).Sphere(new Vector3(sx * (W / 2f - soft * 0.6f), yc, 0), new Vector3(soft * 0.6f, T / 2f, T / 2f), 12, c2);
            // the front panel facing out, a little proud of the body
            float fz = T / 2f;
            mb.Sub(2).Box(new Vector3(0, mid + 0.006f, fz - 0.002f), new Vector3(W - 0.018f, top - yc - 0.02f, 0.01f), c, 0.004f, 2);
            float py = top - 0.057f;   // the name patch, just under the shoulder straps' buckles
            if (style >= 1)
            {
                // MOLLE webbing rows with their tacking (as many as fit under the patch)
                for (int i = 0; i < 3; i++)
                {
                    float y = yc + 0.016f + i * 0.022f;
                    if (i > 0 && y + 0.006f > py - 0.021f) break;
                    mb.Sub(2).Box(new Vector3(0, y, fz + 0.005f), new Vector3(W - 0.06f, 0.012f, 0.004f), Mul(c2, 0.85f), 0.001f);
                    for (float x = -(W - 0.06f) / 2f + 0.01f; x < (W - 0.06f) / 2f; x += 0.034f)
                        mb.Sub(2).Box(new Vector3(x, y, fz + 0.0075f), new Vector3(0.002f, 0.013f, 0.002f), seam, 0f);
                }
            }
            else
                for (int i = 0; i < 3; i++)   // a soft vest: quilted stitch lines
                    mb.Sub(2).Box(new Vector3(0, yc + 0.012f + i * 0.03f, fz + 0.0035f), new Vector3(W - 0.04f, 0.002f, 0.002f), seam, 0f);
            // the name patch (the vest's trim colour) with its velcro border
            mb.Sub(2).Box(new Vector3(0, py, fz + 0.0045f), new Vector3(0.094f, 0.034f, 0.002f), seam, 0.001f);
            mb.Sub(2).Box(new Vector3(0, py, fz + 0.0058f), new Vector3(0.084f, 0.025f, 0.002f), t, 0.001f);
            // the side panels (cummerbund) folded in: their ends peek out of the groove at each end, velcro side out
            foreach (float sx in new[] { -1f, 1f })
            {
                mb.Sub(2).Box(new Vector3(sx * (W / 2f - 0.004f), mid + 0.01f, 0), new Vector3(0.018f, (top - yc) * 0.55f, 0.022f), c3, 0.006f, 2);
                mb.Sub(2).Box(new Vector3(sx * (W / 2f + 0.0052f), mid + 0.01f, 0), new Vector3(0.002f, (top - yc) * 0.45f, 0.014f), seam, 0f);
            }
            // the shoulder straps folded over the top: down the back, over, and a little way down the front to a buckle
            foreach (float sx in new[] { -1f, 1f })
            {
                float x = sx * 0.056f;
                mb.Sub(2).Box(new Vector3(x, top - 0.04f, -fz - 0.006f), new Vector3(0.048f, 0.08f, 0.012f), c2, 0.005f, 2);
                mb.Sub(2).Box(new Vector3(x, top + 0.006f, 0), new Vector3(0.048f, 0.012f, T + 0.012f), c2, 0.005f, 2);
                mb.Sub(2).Box(new Vector3(x, top - 0.017f, fz + 0.006f), new Vector3(0.048f, 0.034f, 0.012f), c2, 0.005f, 2);
                mb.Sub(2).Box(new Vector3(x, top + 0.0125f, 0), new Vector3(0.036f, 0.002f, T), seam, 0f);   // padding stitch
                mb.Sub(1).Box(new Vector3(x, top - 0.03f, fz + 0.014f), new Vector3(0.036f, 0.02f, 0.008f), blk, 0.003f);
            }
            // two compression straps round the bundle, each with a side-release buckle on the front and a loose tail
            float R = fz + 0.009f;
            foreach (float sx in new[] { -1f, 1f })
            {
                float x = sx * W * 0.36f;
                mb.Sub(2).Box(new Vector3(x, mid, R), new Vector3(0.024f, top - yc, 0.003f), web, 0f);
                mb.Sub(2).Box(new Vector3(x, mid, -R), new Vector3(0.024f, top - yc, 0.003f), web, 0f);
                mb.Sub(2).Box(new Vector3(x, top + 0.004f, 0), new Vector3(0.024f, 0.003f, 2f * R), web, 0f);
                mb.Sub(2).Tube(new Vector3(x - 0.012f, yc, 0), new Vector3(x + 0.012f, yc, 0), R + 0.0015f, R - 0.0015f, 18, web);
                float by = mid + 0.012f;
                mb.Sub(1).Box(new Vector3(x, by + 0.012f, R + 0.005f), new Vector3(0.034f, 0.026f, 0.009f), blk, 0.003f);    // the buckle's female half
                mb.Sub(1).Box(new Vector3(x, by - 0.008f, R + 0.004f), new Vector3(0.03f, 0.016f, 0.007f), blk, 0.003f);     // the male half
                mb.Sub(1).Box(new Vector3(x, by + 0.002f, R + 0.0095f), new Vector3(0.012f, 0.008f, 0.002f), Mul(blk, 2.5f), 0f);   // release tab
                mb.Sub(2).Box(new Vector3(x + sx * 0.004f, by - 0.035f, R + 0.006f), new Vector3(0.024f, 0.04f, 0.003f), web, 0f, 1, Quaternion.Euler(-8f, 0, sx * 6f));   // tail
            }
            // the vest's drag handle: a webbing loop lying on the back, near the top
            float bz = -fz - 0.004f, hy = top - 0.05f;
            mb.Sub(2).Capsule(new Vector3(-0.016f, hy + 0.008f, bz - 0.006f), new Vector3(0.016f, hy + 0.008f, bz - 0.006f), 0.0065f, 8, web);
            foreach (float sx in new[] { -1f, 1f })
                mb.Sub(2).Capsule(new Vector3(sx * 0.021f, hy - 0.012f, bz + 0.002f), new Vector3(sx * 0.016f, hy + 0.008f, bz - 0.006f), 0.0065f, 8, web);
            return mb;
        }

        /// <summary>A rolled-up pack lying along x, its bottom on y = 0 (centre (0, r, 0)), its front towards +z.</summary>
        public static MB Roll(Color colour, float len, float r)
        {
            var mb = new MB(3);
            Color c = Lin(colour), c2 = Mul(c, 0.8f), deep = Mul(c, 0.32f), strap = Lin(new Color(0.13f, 0.13f, 0.12f)), blk = Lin(Black);
            Color patch = Lin(Color.Lerp(colour, new Color(0.85f, 0.82f, 0.72f), 0.45f));
            float hl = len / 2f;
            Vector3 X(float x) => new Vector3(x, r, 0);
            Vector3 Dir(float ang) => new Vector3(0, Mathf.Sin(ang), Mathf.Cos(ang));   // 0 = front (+z), 90 deg = top
            // the roll, a little softer at the ends
            mb.Sub(0).Cyl(X(-hl), X(-hl + 0.016f), r * 0.92f, r, 22, c, false);
            mb.Sub(0).Cyl(X(-hl + 0.016f), X(hl - 0.016f), r, r, 22, c, false);
            mb.Sub(0).Cyl(X(hl - 0.016f), X(hl), r, r * 0.92f, 22, c, false);
            // the ends: the rolled layers seen end-on, a dark spiral winding out to the edge of the last wrap
            const float turns = 2.6f, lip = 60f * Mathf.Deg2Rad;
            float th0 = lip - turns * Mathf.PI * 2f;
            foreach (float s in new[] { -1f, 1f })
            {
                float ex = s * hl;
                mb.Sub(0).Cyl(X(ex - s * 0.0005f), X(ex + s * 0.0008f), r * 0.92f, r * 0.92f, 22, c2, true);
                mb.Sub(0).Cyl(X(ex), X(ex + s * 0.0016f), r * 0.1f, r * 0.1f, 10, deep, true);   // the hollow in the middle
                int n = Mathf.RoundToInt(turns * 20f);
                Vector3 prev = Vector3.zero;
                for (int i = 0; i <= n; i++)
                {
                    float th = th0 + (lip - th0) * i / n;
                    float rho = r * 0.92f * (0.1f + 0.9f * i / n);
                    var p = X(ex + s * 0.0017f) + Dir(th) * rho;
                    if (i > 0) mb.Sub(0).Cyl(prev, p, 0.0022f, 0.0022f, 4, deep, false);
                    prev = p;
                }
            }
            // the edge of the outermost wrap, running the length of the roll
            {
                var d = Dir(lip);
                var q = Quaternion.LookRotation(Vector3.right, d);
                mb.Sub(0).Box(X(0) + d * (r + 0.0015f) + Vector3.Cross(Vector3.right, d) * -0.006f, new Vector3(0.014f, 0.004f, len - 0.01f), c2, 0.0015f, 1, q);
            }
            // compression straps, each with a buckle on the front-top and a loose tail
            foreach (float sx in new[] { -1f, 1f })
            {
                float x = sx * len * 0.3f;
                mb.Sub(1).Tube(X(x - 0.011f), X(x + 0.011f), r + 0.0045f, r - 0.002f, 24, strap);
                float ba = 35f * Mathf.Deg2Rad;
                var d = Dir(ba);
                var q = Quaternion.LookRotation(Vector3.right, d);   // local z: along the roll, y: out from it, x: round it
                mb.Sub(2).Box(X(x) + d * (r + 0.009f), new Vector3(0.042f, 0.01f, 0.03f), blk, 0.003f, 1, q);
                mb.Sub(2).Box(X(x) + d * (r + 0.0145f), new Vector3(0.012f, 0.002f, 0.024f), Mul(blk, 2.5f), 0f, 1, q);   // release tab
                var tail = Dir(ba - 22f * Mathf.Deg2Rad);
                mb.Sub(1).Box(X(x) + tail * (r + 0.007f), new Vector3(0.036f, 0.003f, 0.022f), strap, 0f, 1, Quaternion.LookRotation(Vector3.right, tail) * Quaternion.Euler(0, 0, -10f));
            }
            // the shoulder straps, tucked flat along the back: padded, with a stitched edge
            foreach (float a in new[] { 196f, 226f })
            {
                var d = Dir(a * Mathf.Deg2Rad);
                var q = Quaternion.LookRotation(Vector3.right, d);
                mb.Sub(1).Box(X(0) + d * (r + 0.004f), new Vector3(0.044f, 0.008f, len * 0.8f), Mul(strap, 1.5f), 0.003f, 2, q);
                mb.Sub(1).Box(X(0) + d * (r + 0.0085f), new Vector3(0.03f, 0.001f, len * 0.76f), Mul(strap, 0.7f), 0f, 1, q);
            }
            // a haul loop on top and a patch on the front
            Vector3 tp = new Vector3(0, 2f * r, 0);
            mb.Sub(1).Capsule(tp + new Vector3(-0.017f, 0.024f, 0), tp + new Vector3(0.017f, 0.024f, 0), 0.0055f, 8, strap);
            foreach (float sx in new[] { -1f, 1f })
            {
                mb.Sub(1).Capsule(tp + new Vector3(sx * 0.024f, 0.001f, 0), tp + new Vector3(sx * 0.017f, 0.024f, 0), 0.0055f, 8, strap);
                mb.Sub(1).Box(tp + new Vector3(sx * 0.024f, 0.001f, 0), new Vector3(0.014f, 0.003f, 0.02f), strap, 0f);
            }
            mb.Sub(0).Box(new Vector3(0, r, r + 0.0012f), new Vector3(0.05f, 0.032f, 0.003f), patch, 0.001f);
            mb.Sub(0).Box(new Vector3(0, r, r + 0.0028f), new Vector3(0.034f, 0.003f, 0.001f), Mul(patch, 0.4f), 0f);
            return mb;
        }
    }

    /// <summary>
    /// (3.79) The quick squash-and-pop when a vest or a backpack folds up or opens out: the old shape squashes down, then
    /// the new one pops out with a little bounce. Only the looks - the colliders and the size change straight away.
    /// </summary>
    public class FoldTween : MonoBehaviour
    {
        Transform[] _from, _to;
        Vector3[] _fromPos, _toPos;
        Vector3 _squash;
        float _t = -1f;
        bool _swapped;
        const float Squash = 0.09f, Pop = 0.17f;

        /// <summary>Play it on `host`: `from` is what was showing, `to` what shows now (already switched on/off by the caller).</summary>
        public static void Play(Component host, Transform[] from, Transform[] to, Vector3 squash)
        {
            if (host == null) return;
            var ft = host.GetComponent<FoldTween>();
            if (ft == null) ft = host.gameObject.AddComponent<FoldTween>();
            ft.Finish();
            ft._from = from; ft._to = to; ft._squash = squash; ft._t = 0f; ft._swapped = false;
            ft._fromPos = new Vector3[from.Length]; ft._toPos = new Vector3[to.Length];
            for (int i = 0; i < from.Length; i++) if (from[i] != null) { ft._fromPos[i] = from[i].localPosition; from[i].gameObject.SetActive(true); }
            for (int i = 0; i < to.Length; i++) if (to[i] != null) { ft._toPos[i] = to[i].localPosition; to[i].gameObject.SetActive(false); }
            ft.enabled = true;
        }

        /// <summary>Jump to the end (folding again mid-way, being put away...).</summary>
        public static void Stop(Component host) { var ft = host != null ? host.GetComponent<FoldTween>() : null; if (ft != null) ft.Finish(); }

        static void Set(Transform[] ts, Vector3[] basePos, Vector3 s)
        {
            for (int i = 0; i < ts.Length; i++)
                if (ts[i] != null) { ts[i].localScale = s; ts[i].localPosition = Vector3.Scale(basePos[i], s); }
        }

        void Update()
        {
            if (_t < 0f) { enabled = false; return; }
            _t += Time.deltaTime;
            if (_t < Squash)
            {
                float k = _t / Squash;
                Set(_from, _fromPos, Vector3.Lerp(Vector3.one, _squash, k * k));
                return;
            }
            if (!_swapped)
            {
                _swapped = true;
                Set(_from, _fromPos, Vector3.one);
                foreach (var f in _from) if (f != null) f.gameObject.SetActive(false);
                foreach (var t in _to) if (t != null) t.gameObject.SetActive(true);
            }
            float p = Mathf.Clamp01((_t - Squash) / Pop);
            // ease out with a small overshoot
            float o = p - 1f, e = 1f + 2.2f * o * o * o + 1.2f * o * o;
            Set(_to, _toPos, Vector3.LerpUnclamped(new Vector3(0.6f, 0.6f, 0.6f), Vector3.one, e));
            if (p >= 1f) Finish();
        }

        void Finish()
        {
            if (_t < 0f) return;
            _t = -1f;
            if (_from != null) { Set(_from, _fromPos, Vector3.one); foreach (var f in _from) if (f != null) f.gameObject.SetActive(false); }
            if (_to != null) { Set(_to, _toPos, Vector3.one); foreach (var t in _to) if (t != null) t.gameObject.SetActive(true); }
            enabled = false;
        }
    }
}

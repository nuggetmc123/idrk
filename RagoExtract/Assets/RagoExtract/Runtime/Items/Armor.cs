using UnityEngine;

namespace Rago
{
    /// <summary>
    /// Builds armor and backpack meshes. Helmets are built in head-bone space, vests and packs in chest-bone space,
    /// so the same mesh is used for the worn version (parented to the bone) and the loot item (centred).
    /// </summary>
    public static class ArmorBuilder
    {
        static Material Shell => Mats.Lit("armor_shell", Color.white, 0.12f, 0.42f, Mats.Noise, null, 0.35f, 0.35f);
        static Material Fit => Mats.Lit("armor_fit", Color.white, 0.6f, 0.45f, Mats.Metal, null, 0.25f, 0.3f);
        static Material Cloth => Mats.Lit("armor_cloth", Color.white, 0f, 0.15f, Mats.Fabric, Mats.FabricN, 0.4f, 0.05f);
        static Material Visor => Mats.Lit("armor_visor", new Color(0.05f, 0.07f, 0.09f), 0.6f, 0.92f);
        static readonly Color Dark = new Color(0.1f, 0.1f, 0.11f);

        public static MB Helmet(ArmorDef d) => GearModels.Helmet(d);
        public static MB Vest(ArmorDef d) => GearModels.Vest(d);

        // =========================================================================================== BACKPACKS
        // (3.76) FRONT-LOADING soft rucksacks. The whole front panel is the opening: you hold the bag upright in front of
        // you by its top edge, the front panel (the flap) unzipped and folded down, and look straight into it.
        //
        // Bag space (the same for the held bag, the bag on the ground and the worn bag):
        //   origin = centre of the inside of the BACK PANEL;  +y = out through the opening (the front)
        //   +z = up (the top of the bag, with the haul loop);  x = across
        // d.inner = (width, depth front-to-back, height). Things packed inside rest against the back panel.
        public const float BagWall = 0.014f;
        public static Material[] BagMats => new[] { Cloth, Mats.Lit("pack_strap", Color.white, 0f, 0.2f, Mats.Fabric, null, 0.3f, 0f), Fit };

        /// <summary>Vertex colours are linear: convert the palette colours so gear doesn't come out pastel.</summary>
        static Color Lin(Color c) => new Color(Mathf.Pow(Mathf.Clamp01(c.r), 2.2f), Mathf.Pow(Mathf.Clamp01(c.g), 2.2f), Mathf.Pow(Mathf.Clamp01(c.b), 2.2f), 1f);

        /// <summary>Outer size of the bag body: (width, depth, height). The inside compartment is d.inner.</summary>
        public static Vector3 BagOuter(BackpackDef d) => new Vector3(d.inner.x * 1.16f + BagWall * 2, d.inner.y, d.inner.z * 1.16f + BagWall * 2);
        /// <summary>Where the front panel (flap) is hinged: along the BOTTOM edge of the opening, in bag space.</summary>
        public static Vector3 BagHinge(BackpackDef d) => new Vector3(0, d.inner.y + 0.006f, -BagOuter(d).z * 0.5f + 0.006f);
        /// <summary>How far the front panel swings open (degrees about x): out towards you and down below the bag.</summary>
        public const float FlapOpenDeg = -165f;

        // rounded-rectangle ("squircle") cross-section, angle t from +x towards +z: a boxy soft bag with rounded corners
        static Vector3 Sq(float t, float a, float b)
        {
            float c = Mathf.Cos(t), s = Mathf.Sin(t);
            return new Vector3(a * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 0.26f), 0, b * Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), 0.26f));
        }

        static void BagBody(MB mb, BackpackDef d, bool open, int cloth, int strap)
        {
            Vector3 n = d.inner;
            float H = n.y, a = n.x * 0.58f + BagWall, b = n.z * 0.58f + BagWall;   // H = depth (back panel -> opening), a / b = half width / half height
            Color c = Lin(d.color), c2 = Lin(d.color * 0.82f), c3 = Lin(d.color * 0.68f), dk = Lin(new Color(0.15f, 0.15f, 0.14f));
            // the inside is the same fabric as the outside, just in shadow
            Color liner = Lin(d.color * 0.6f), linerLo = Lin(d.color * 0.46f);
            const int NU = 44;
            // the shell, from the back panel (rounded edge, y < 0) to the opening (y = H): nearly straight sides
            float[] ys = { -0.04f, -0.039f, -0.03f, 0f, H * 0.3f, H * 0.6f, H * 0.84f, H };
            float[] sc = { 0.1f, 0.78f, 0.95f, 0.99f, 1.015f, 1.02f, 1.01f, 1.0f };
            System.Func<int, int, Vector3> outer = (u, v) =>
            {
                float t = u / (float)NU * Mathf.PI * 2f;
                var q = Sq(t, a * sc[v], b * sc[v]);
                if (v >= 3 && v < 7) { q.x *= 1.02f; q.z *= 1.02f; }               // the sides belly out a little
                float wr = v >= 3 ? 0.0022f * Mathf.Sin(t * 9f + v * 1.7f) : 0f;   // soft fabric wrinkles
                q += new Vector3(Mathf.Cos(t), 0, Mathf.Sin(t)) * wr;
                q.y = ys[v];
                return q;
            };
            mb.Sub(cloth).Patch(NU, ys.Length - 1, outer, c, true, false, 5f, 2f);
            // the rim of the opening: a fat padded edge in the bag's own fabric, with the zip running round it
            float rimR = 0.016f;
            mb.Sub(cloth).Patch(NU, 8, (u, v) =>
            {
                var r = outer(u, 7); var rad = new Vector3(r.x, 0, r.z).normalized; float ph = v / 8f * Mathf.PI * 2f;
                float t = u / (float)NU * Mathf.PI * 2f;
                float lump = 1f + 0.12f * Mathf.Sin(t * 5f + 0.7f);   // the padding bunches a little
                return r + rad * (rimR * lump * (0.6f + 0.4f * Mathf.Cos(ph)) + rimR * 0.4f) + Vector3.up * (rimR * lump * Mathf.Sin(ph));
            }, c2, true);
            mb.Sub(strap).Patch(NU, 5, (u, v) =>
            {
                var r = outer(u, 7); var rad = new Vector3(r.x, 0, r.z).normalized; float ph = v / 5f * Mathf.PI * 2f;
                return r + rad * (rimR * 1.45f + 0.0028f * Mathf.Cos(ph)) + Vector3.up * (0.0028f * Mathf.Sin(ph) - 0.004f);
            }, dk, true);   // zip track
            if (open)
            {
                // inside: the same fabric in shadow, with soft creases running across the walls; the back panel sags in folds.
                float ka = (a - BagWall) / a, kb = (b - BagWall) / b;
                const int NV = 8;
                System.Func<int, int, Vector3> inner = (u, v) =>
                {
                    float f = v / (float)NV;                                   // 0 = back panel edge, 1 = rim
                    float t = u / (float)NU * Mathf.PI * 2f;
                    float s = Mathf.Lerp(0.99f, 1.0f, f);
                    var q = Sq(t, a * s * ka, b * s * kb);
                    float crease = 0.0055f * Mathf.Sin(t * 7f + 1.3f) * Mathf.Sin(f * Mathf.PI) + 0.003f * Mathf.Sin(t * 13f + f * 5f);
                    q -= new Vector3(Mathf.Cos(t), 0, Mathf.Sin(t)) * crease;
                    q.y = Mathf.Lerp(0f, H, f);
                    return q;
                };
                mb.Sub(cloth).Patch(NU, NV, inner, liner, true, true, 5f, 2f);
                // the inside of the back panel: rings out from the middle, with a couple of slack folds
                const int NR = 5;
                mb.Sub(cloth).Patch(NU, NR, (u, v) =>
                {
                    float r = v / (float)NR; float t = u / (float)NU * Mathf.PI * 2f;
                    var e = inner(u, 0);
                    var q = new Vector3(e.x * r, 0, e.z * r);
                    q.y = 0.002f + 0.006f * Mathf.Sin(r * Mathf.PI) * (0.6f + 0.4f * Mathf.Sin(t * 3f + 0.4f)) * (1f - r * 0.3f);
                    return q;
                }, linerLo, true, true);
            }

            // side bottle pouches, low on each side
            if (d.style >= 2) foreach (var sx in new[] { -1, 1 })
                {
                    float r = Mathf.Min(0.05f, H * 0.42f);
                    Vector3 p0 = new Vector3(sx * (a + r * 0.55f), H * 0.45f, -b * 0.88f), p1 = new Vector3(sx * (a + r * 0.55f), H * 0.45f, -b * 0.2f);
                    mb.Sub(cloth).Cyl(p0, p1, r, r, 14, c2, true);
                    mb.Sub(strap).Cyl(Vector3.Lerp(p0, p1, 0.78f), Vector3.Lerp(p0, p1, 0.8f), r + 0.003f, r + 0.003f, 14, dk, false);
                }
            // compression straps round the sides (front to back): this is where the rifles get strapped
            foreach (var sx in new[] { -1, 1 })
                foreach (var hz in new[] { -0.35f, 0.4f })
                {
                    mb.Sub(strap).Box(new Vector3(sx * (a * 1.02f + 0.003f), H * 0.45f, b * hz), new Vector3(0.008f, H * 1.05f + 0.04f, 0.022f), dk, 0.003f);
                    mb.Sub(2).Box(new Vector3(sx * (a * 1.02f + 0.008f), H * 0.8f, b * hz), new Vector3(0.01f, 0.03f, 0.03f), dk, 0.004f); // buckle
                }
            // the back panel: padded shoulder straps running down it, a webbing tail at the bottom of each
            float by = -0.04f;
            foreach (var sx in new[] { -1, 1 })
            {
                float x = sx * a * 0.42f;
                mb.Sub(cloth).Box(new Vector3(x, by - 0.016f, b * 0.5f), new Vector3(0.062f, 0.024f, b * 0.7f), c3, 0.011f, 2, Quaternion.Euler(-14, 0, 0));
                mb.Sub(cloth).Box(new Vector3(x, by - 0.03f, -b * 0.05f), new Vector3(0.062f, 0.024f, b * 0.6f), c3, 0.011f, 2);
                mb.Sub(strap).Box(new Vector3(x, by - 0.018f, -b * 0.62f), new Vector3(0.028f, 0.008f, b * 0.45f), dk, 0.003f, 1, Quaternion.Euler(16, 0, 0));
            }
            // haul loop on the top, just in front of the back panel
            mb.Sub(strap).Patch(10, 6, (u, v) =>
            {
                float t = u / 10f * Mathf.PI; float ph = v / 6f * Mathf.PI * 2f;
                var cen = new Vector3(Mathf.Cos(t) * 0.035f, by + 0.03f, b + 0.004f + Mathf.Sin(t) * 0.03f);
                var rad = new Vector3(Mathf.Cos(t), 0, Mathf.Sin(t));
                return cen + rad * (0.006f * Mathf.Cos(ph)) + Vector3.up * (0.006f * Mathf.Sin(ph));
            }, dk);
            if (d.style >= 4)
            {
                mb.Sub(cloth).Box(new Vector3(0, by - 0.035f, -b * 0.92f), new Vector3(a * 2.3f, 0.03f, 0.09f), c3, 0.014f, 2); // hip belt
                // rolled sleeping mat strapped under the bag
                float rr = Mathf.Min(0.065f, H * 0.5f);
                mb.Sub(cloth).Cyl(new Vector3(-a * 0.95f, H * 0.45f, -b - rr), new Vector3(a * 0.95f, H * 0.45f, -b - rr), rr, rr, 16, Lin(new Color(0.22f, 0.24f, 0.2f)), true);
                foreach (var sx in new[] { -0.55f, 0.55f }) mb.Sub(strap).Cyl(new Vector3(sx * a, H * 0.45f, -b - rr), new Vector3(sx * a + 0.025f, H * 0.45f, -b - rr), rr + 0.004f, rr + 0.004f, 16, dk, false);
            }
            if (d.style >= 5)
            {
                // hauling frame behind the back panel
                var fr = Lin(new Color(0.32f, 0.32f, 0.34f));
                float fy = by - 0.07f;
                foreach (var sx in new[] { -1, 1 }) mb.Sub(2).Cyl(new Vector3(sx * a * 0.85f, fy, -b - 0.12f), new Vector3(sx * a * 0.85f, fy, b + 0.16f), 0.011f, 0.011f, 8, fr, true);
                foreach (var hz in new[] { -b - 0.1f, b + 0.15f }) mb.Sub(2).Cyl(new Vector3(-a * 0.85f, fy, hz), new Vector3(a * 0.85f, fy, hz), 0.011f, 0.011f, 8, fr, true);
            }
        }

        /// <summary>The front panel: it zips shut over the whole opening. Hinged on its bottom edge (origin on the hinge),
        /// it extends up (+z) when closed; its outside (+y) carries the front pocket, MOLLE and the admin pouch.</summary>
        static void BagFlapInto(MB mb, BackpackDef d, int cloth, int strap)
        {
            var o = BagOuter(d);
            float W = o.x * 1.02f, D = o.z * 1.0f, T = 0.034f;
            Color c = Lin(d.color), c2 = Lin(d.color * 0.82f), dk = Lin(new Color(0.15f, 0.15f, 0.14f)), liner = Lin(d.color * 0.55f);
            mb.Sub(cloth).Box(new Vector3(0, T * 0.5f, D * 0.5f), new Vector3(W, T, D), c, 0.017f, 2);                   // the panel
            mb.Sub(cloth).Box(new Vector3(0, 0.001f, D * 0.5f), new Vector3(W * 0.94f, 0.002f, D * 0.94f), liner, 0f);   // its inside face
            // front pocket (pillow) with a zip
            Vector3 pc = new Vector3(0, T + 0.024f, D * 0.4f), ps = new Vector3(W * 0.72f, 0.05f, D * 0.5f);
            mb.Sub(cloth).Box(pc, ps, c2, 0.022f, 2);
            mb.Sub(strap).Cyl(pc + new Vector3(-ps.x * 0.4f, 0.026f, ps.z * 0.42f), pc + new Vector3(ps.x * 0.4f, 0.026f, ps.z * 0.42f), 0.0035f, 0.0035f, 6, dk, false);
            mb.Sub(strap).Box(pc + new Vector3(ps.x * 0.38f, 0.029f, ps.z * 0.34f), new Vector3(0.012f, 0.005f, 0.03f), dk, 0.002f);   // zip pull
            if (d.style >= 1) for (int k = 0; k < 3; k++)   // MOLLE rows
                    mb.Sub(strap).Box(pc + new Vector3(0, 0.026f, -ps.z * 0.3f + k * ps.z * 0.2f), new Vector3(ps.x * 0.86f, 0.004f, 0.012f), dk, 0.001f);
            if (d.style >= 3)   // admin pouch above the main pocket, with a name tape
            {
                mb.Sub(cloth).Box(new Vector3(0, T + 0.016f, D * 0.79f), new Vector3(W * 0.5f, 0.032f, D * 0.17f), c2, 0.014f, 2);
                mb.Sub(strap).Box(new Vector3(0, T + 0.033f, D * 0.8f), new Vector3(0.06f, 0.004f, 0.03f), Lin(new Color(0.55f, 0.5f, 0.4f)), 0.002f);
            }
            // zip pull tabs at the two top corners (where the zip meets when it's shut)
            foreach (var sx in new[] { -1, 1 }) mb.Sub(2).Box(new Vector3(sx * W * 0.44f, T + 0.004f, D * 0.97f), new Vector3(0.012f, 0.006f, 0.028f), dk, 0.002f);
        }

        /// <summary>The bag's body, opening facing +y (origin = centre of the inside of the back panel, +z up).</summary>
        public static MB OpenBag(BackpackDef d) { var mb = new MB(3); BagBody(mb, d, true, 0, 1); return mb; }

        /// <summary>The front panel, hinged on its bottom edge (origin on the hinge; it extends up +z when closed).</summary>
        public static MB BagFlap(BackpackDef d) { var mb = new MB(3); BagFlapInto(mb, d, 0, 1); return mb; }

        /// <summary>Backpack worn on a character's back (chest-bone space), front panel zipped shut.</summary>
        public static MB Pack(BackpackDef d)
        {
            var mb = new MB(4);
            var o = BagOuter(d);
            // bag +y (its front) points backwards (-z), bag +z (its top) points up; the back panel sits against the back
            float top = 0.2f;
            mb.Push(new Vector3(0, top - o.z * 0.5f, -0.13f - 0.04f - 0.03f), Quaternion.Euler(-90, 0, 0));
            BagBody(mb, d, false, 2, 2);
            mb.Push(BagHinge(d), Quaternion.identity);
            BagFlapInto(mb, d, 2, 2);
            mb.Pop(); mb.Pop();
            return mb;
        }

        public static Material[] Materials => new[] { Shell, Fit, Cloth, Visor };

        /// <summary>Attach a worn piece of gear to a bone. Returns the created object (so it can be removed later).</summary>
        public static GameObject Attach(MB mb, Transform bone, string name, bool shadowOnly)
        {
            var go = mb.Build(name, bone, Materials);
            if (shadowOnly) go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            return go;
        }

        /// <summary>Applies helmet / vest / backpack visuals to a character.</summary>
        /// <summary>Night vision on the helmet's front mount: flipped up on the brow, or down over the eyes.</summary>
        static void Nvg(MB mb, bool down)
        {
            Color body = new Color(0.12f, 0.13f, 0.11f);
            mb.Sub(1).Box(new Vector3(0, 0.175f, 0.118f), new Vector3(0.05f, 0.035f, 0.02f), body, 0.004f);   // mount on the helmet's shroud
            // the goggles hang from a pivot at the mount: down in front of the eyes, or flipped up over the brow
            var pivot = new Vector3(0, 0.185f, 0.13f);
            mb.Push(pivot, down ? Quaternion.identity : Quaternion.Euler(-95f, 0, 0));
            GearModels.NvgDevice(mb, 1, 3, new Vector3(0, -0.1f, 0.035f) + new Vector3(0, 0, 0.012f));
            mb.Pop();
        }

        public static void Dress(HumanRig rig, ArmorDef helmet, ArmorDef vest, BackpackDef pack, bool local) => Dress(rig, helmet, vest, pack, local, 0);
        /// <param name="nvg">0 none, 1 goggles flipped up, 2 flipped down</param>
        public static void Dress(HumanRig rig, ArmorDef helmet, ArmorDef vest, BackpackDef pack, bool local, int nvg) => Dress(rig, helmet, vest, pack, local, nvg, 0);
        /// <param name="cam">creator cam on the helmet: 0 none, 1 on, 2 recording (red light)</param>
        public static void Dress(HumanRig rig, ArmorDef helmet, ArmorDef vest, BackpackDef pack, bool local, int nvg, int cam)
        {
            // (3.80) switched off at once (it's only destroyed at the end of the frame): the name tape placed this frame
            // measured the old vest too and could sit out where it was, or behind the new one
            foreach (var g in rig.gearVisuals) if (g != null) { rig.headRenderers.Remove(g.GetComponent<Renderer>()); g.SetActive(false); Compat.Kill(g); }
            rig.headRenderers.RemoveAll(r => r == null);
            rig.gearVisuals.Clear();
            if (helmet != null)
            {
                var hm = Helmet(helmet);
                if (nvg > 0) Nvg(hm, nvg == 2);
                var g = Attach(hm, rig.head, "Helmet", local);
                rig.gearVisuals.Add(g);
                if (local) rig.headRenderers.Add(g.GetComponent<Renderer>());
                if (cam == 1 || cam == 2)
                {
                    // the creator cam on the right side of the helmet, lens forward
                    var holder = new GameObject("CreatorCam").transform; holder.SetParent(rig.head, false);
                    holder.localPosition = new Vector3(0.135f, 0.12f, 0.03f);
                    var cm = CamItem.Model(holder, cam == 2);
                    rig.gearVisuals.Add(holder.gameObject);
                    if (local) foreach (var rr in holder.GetComponentsInChildren<Renderer>()) { rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly; rig.headRenderers.Add(rr); }
                }
            }
            if (vest != null && (cam == 3 || cam == 4))
            {
                // the creator cam clipped to the front of the vest, right side, lens forward
                var holder = new GameObject("CreatorCamVest").transform; holder.SetParent(rig.chest, false);
                holder.localPosition = new Vector3(0.1f, 0.1f, 0.16f);
                CamItem.Model(holder, cam == 4);
                rig.gearVisuals.Add(holder.gameObject);
                if (local) foreach (var rr in holder.GetComponentsInChildren<Renderer>()) rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            }
            if (vest != null)
            {
                // your own vest sits right under your chin in VR and blocks the view: like your helmet, you only see its
                // shadow (everyone else sees it normally, and it shows again on your body if you die)
                var g = Attach(Vest(vest), rig.chest, "Vest", local);
                rig.gearVisuals.Add(g);
                if (local) rig.headRenderers.Add(g.GetComponent<Renderer>());
            }
            if (pack != null) rig.gearVisuals.Add(Attach(Pack(pack), rig.chest, "Pack", false));
        }
    }

    /// <summary>A helmet or vest lying in the world. Bring it to your head / chest and let go to put it on.
    /// (3.78) A vest can be FOLDED: hold it and pull the trigger - it becomes a small strapped bundle that fits in a backpack
    /// or on a stash shelf. Pull the trigger again to unfold it (or just put it on: it unfolds by itself).</summary>
    public class ArmorItem : Item
    {
        public ArmorDef ad;
        public override bool SnapGrip => false;
        public bool Folded { get; private set; }
        Transform _model, _bundle; BoxCollider _col; Bounds _mesh;
        public bool CanFold => ad != null && ad.slot == ArmorSlot.Vest;

        public static ArmorItem Create(ArmorDef d, Vector3 pos, Quaternion rot)
        {
            var go = new GameObject(d.name);
            go.transform.SetPositionAndRotation(pos, rot);
            var a = go.AddComponent<ArmorItem>();
            a.def = d; a.ad = d;
            var mb = d.slot == ArmorSlot.Helmet ? ArmorBuilder.Helmet(d) : ArmorBuilder.Vest(d);
            var model = mb.Build("Model", go.transform, ArmorBuilder.Materials);
            var mesh = model.GetComponent<MeshFilter>().sharedMesh;
            a._model = model.transform; a._mesh = mesh.bounds;
            model.transform.localPosition = -mesh.bounds.center;
            var col = go.AddComponent<BoxCollider>();
            a._col = col;
            col.center = Vector3.zero;
            col.size = Vector3.Max(mesh.bounds.size, Vector3.one * 0.04f);
            a.localBounds = new Bounds(Vector3.zero, mesh.bounds.size);
            go.AddComponent<SurfaceTag>().surface = Synth.Surface.Metal;
            a.SetupPhysics(d.slot == ArmorSlot.Helmet ? 1.4f : 4f);
            return a;
        }

        /// <summary>Fold the vest up small (or open it back out). (3.79) Folded it's its own model - a neat folded bundle
        /// with straps, buckles and a handle (FoldModels.Vest) - no bigger than the old squashed vest; `animate` plays the
        /// quick squash-and-pop (when you fold it in your hand).</summary>
        public void SetFolded(bool on, bool animate = false)
        {
            if (!CanFold || on == Folded || _model == null) return;
            FoldTween.Stop(this);
            Folded = on;
            Vector3 body = FoldModels.VestSize(_mesh.size, ad.style);
            var fb = FoldModels.VestBounds(body);
            if (on && _bundle == null)
            {
                var go = FoldModels.Vest(ad.color, ad.trim, ad.style, body).Build("Folded", transform, ArmorBuilder.Materials);
                go.layer = gameObject.layer;
                _bundle = go.transform;
            }
            _model.localScale = Vector3.one; _model.localPosition = -_mesh.center;
            _model.gameObject.SetActive(!on);
            if (_bundle != null) _bundle.gameObject.SetActive(on);
            if (_col != null) { _col.center = on ? fb.center : Vector3.zero; _col.size = on ? fb.size : Vector3.Max(_mesh.size, Vector3.one * 0.04f); }
            localBounds = on ? fb : new Bounds(Vector3.zero, _mesh.size);
            if (animate && _bundle != null)
                FoldTween.Play(this, on ? new[] { _model } : new[] { _bundle }, on ? new[] { _bundle } : new[] { _model }, new Vector3(0.62f, 0.4f, 0.7f));
        }

        public override void OnGrab(Hand h) { base.OnGrab(h); DisarmFold(); }

        public override void HeldUpdate(Hand h, HandInput input)
        {
            if (!CanFold || !FoldPressed(input)) return;
            SetFolded(!Folded, true);
            Regrip(h);
            Sfx.Play(Synth.Zipper(), transform.position, 0.4f, Folded ? 1.2f : 0.9f, 0.5f, 5f);
            h.Haptic(0.25f, 0.05f);
            RagoGame.I?.Player?.Toast(Folded ? def.name + " folded - it fits in a backpack now (trigger again to unfold)" : def.name + " unfolded");
        }

        public override ItemData Save() { var d = base.Save(); d.folded = Folded; return d; }
        public override void Load(ItemData d) { if (d != null && d.folded) SetFolded(true); }

        protected override bool TrySlot(Hand h)
        {
            var pl = RagoGame.I != null ? RagoGame.I.Player : null;
            if (pl != null && !pl.Dead && pl.Gear.TryWear(this, h)) return true;
            return base.TrySlot(h);
        }
    }
}

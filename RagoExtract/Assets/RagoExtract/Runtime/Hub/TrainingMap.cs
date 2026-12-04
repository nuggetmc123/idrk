using System.Collections.Generic;
using UnityEngine;

namespace Rago
{
    /// <summary>
    /// (3.82) THE TRAINING MAP. Everyone whose progress is wiped (a moderator wipe, or a new season) is sent here before
    /// they get back to their bunker - their callsign stays. A long concrete hall: draw, shoot the pop-up plates on the
    /// range, reload, take your backpack off, put on a helmet, then stand in the EXTRACT (green smoke). Nothing found or
    /// spent here is kept: you shoot training ammo, and you leave with exactly the kit you came in with.
    /// </summary>
    public class TrainingMap : MapBase
    {
        public const string MapId = "training";
        public static readonly Vector3 FiringLine = new Vector3(-4f, 0, 7f), HelmetTable = new Vector3(4f, 0, 20f), ExtractAt = new Vector3(0, 0, 31f), BagSpot = new Vector3(4f, 0, 12f);

        public override void Build()
        {
            IsRaid = false; Indoor = true;
            Ambience = Synth.Amb.Bunker;
            NavBounds = new Bounds(new Vector3(0, 2, 16), new Vector3(20, 8, 44));
            Lighting(new Color(1f, 0.9f, 0.75f), 0.05f, new Vector3(60, 30, 0), new Color(0.22f, 0.23f, 0.25f), new Color(0.2f, 0.19f, 0.17f), new Color(0.12f, 0.11f, 0.1f),
                new Color(0.1f, 0.1f, 0.1f), 0f, new Color(0.1f, 0.1f, 0.12f), new Color(0.2f, 0.2f, 0.2f), 0f, 0.5f);
            var b = B;
            var conc = Maps.Concrete;
            var tint = new Color(0.55f, 0.56f, 0.55f);
            float W = 16f, z0 = -4f, z1 = 36f, Ht = 5f, zc = (z0 + z1) / 2f, L = z1 - z0;
            // the hall
            b.Box(new Vector3(0, -0.1f, zc), new Vector3(W, 0.2f, L), Maps.ConcreteDark, Color.white);
            b.Box(new Vector3(0, Ht + 0.1f, zc), new Vector3(W, 0.2f, L), conc, new Color(0.35f, 0.35f, 0.35f));
            b.Wall(new Vector3(-W / 2, 0, z1), new Vector3(W / 2, 0, z1), Ht, 0.3f, conc, tint);
            b.Wall(new Vector3(W / 2, 0, z0), new Vector3(-W / 2, 0, z0), Ht, 0.3f, conc, tint);
            b.Wall(new Vector3(W / 2, 0, z1), new Vector3(W / 2, 0, z0), Ht, 0.3f, conc, tint);
            b.Wall(new Vector3(-W / 2, 0, z0), new Vector3(-W / 2, 0, z1), Ht, 0.3f, conc, tint);
            // a low wall down the middle: the range on the left, the walkway on the right
            b.Wall(new Vector3(0, 0, 9f), new Vector3(0, 0, 25f), 1.2f, 0.25f, conc, new Color(0.45f, 0.45f, 0.44f));
            // hazard stripes: the range's firing line
            for (int i = 0; i < 12; i++) b.Box(new Vector3(-7.25f + i * 0.6f, 0.012f, FiringLine.z + 0.6f), new Vector3(0.3f, 0.01f, 0.12f), Maps.Metal, i % 2 == 0 ? new Color(0.95f, 0.75f, 0.1f) : new Color(0.08f, 0.08f, 0.08f), Quaternion.Euler(0, 35, 0), false);
            // lights down the hall
            for (float z = 0f; z <= 32f; z += 8f)
            {
                b.Box(new Vector3(0, Ht - 0.08f, z), new Vector3(1.2f, 0.08f, 0.25f), Mats.Lit("lamp_on", new Color(1f, 0.95f, 0.8f), 0, 0.5f, null, null, 0, 0, false, 0.5f, new Color(2.2f, 2f, 1.6f)), Color.white, null, false);
                b.AddLight(new Vector3(0, Ht - 0.5f, z), new Color(1f, 0.88f, 0.7f), 12f, 1.3f, z == 8f);
            }
            b.Sign(new Vector3(0, 4.2f, z1 - 0.2f), Quaternion.Euler(0, 0, 0), "TRAINING", UI.Accent, 0.4f);
            b.Sign(new Vector3(0, 3.7f, z1 - 0.2f), Quaternion.Euler(0, 0, 0), "Get to the EXTRACT to finish", new Color(0.8f, 0.78f, 0.7f), 0.1f);
            b.Sign(new Vector3(-4f, 3.2f, 26f - 0.2f), Quaternion.identity, "RANGE", new Color(0.9f, 0.8f, 0.6f), 0.18f);
            b.Wall(new Vector3(-W / 2, 0, 26f), new Vector3(0, 0, 26f), Ht, 0.3f, conc, tint);   // the range's back stop
            // the helmet table
            b.Table(HelmetTable + new Vector3(0, 0, 0.6f), 0, new Vector2(1.6f, 0.8f), 0.9f);
            b.Sign(HelmetTable + new Vector3(0, 2.2f, 1.4f), Quaternion.identity, "ARMOR", new Color(0.9f, 0.8f, 0.6f), 0.14f);
            // the extract: green smoke and light
            b.AddLight(ExtractAt + Vector3.up * 2.5f, new Color(0.3f, 1f, 0.4f), 8f, 1.6f);
            b.Sign(ExtractAt + new Vector3(0, 2.6f, 4.6f), Quaternion.identity, "EXTRACT", new Color(0.4f, 1f, 0.5f), 0.25f);
            Spawn(new Vector3(2f, 0.05f, -1.5f), 0);
            if (!Application.isPlaying) return;
            // the pop-up plates on the range
            var plates = new List<TrainingTarget>();
            foreach (var x in new[] { -6.2f, -4f, -1.8f }) plates.Add(TrainingTarget.Create(transform, new Vector3(x, 0, 22f + (x == -4f ? 1.5f : 0f))));
            TrainingExtract.Create(transform, ExtractAt);
            TrainingCourse.Create(transform, plates);
        }
    }

    /// <summary>A plate on a post: knocked down by a hit while the training asks for it, back up when it's asked again.</summary>
    public class TrainingTarget : MonoBehaviour, IBreakable
    {
        public bool Down;
        public static bool Live;   // only counts while the shooting step is on
        Transform _plate;
        Renderer _r;
        static Material _white, _green;

        public static TrainingTarget Create(Transform parent, Vector3 pos)
        {
            var go = new GameObject("TrainingTarget");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var t = go.AddComponent<TrainingTarget>();
            _white ??= Mats.Lit("train_plate", new Color(0.92f, 0.9f, 0.85f), 0.5f, 0.4f, Mats.Metal, null, 0.3f, 0.6f);
            _green ??= Mats.Lit("train_plate_hit", new Color(0.3f, 0.95f, 0.4f), 0.3f, 0.4f, null, null, 0f, 0f, false, 0.5f, new Color(0.2f, 0.8f, 0.3f));
            new MB().Cyl(Vector3.zero, new Vector3(0, 1.1f, 0), 0.04f, 0.04f, 8, new Color(0.3f, 0.3f, 0.3f)).Build("Post", go.transform, Mats.GunMetal);
            var pivot = new GameObject("Pivot").transform; pivot.SetParent(go.transform, false); pivot.localPosition = new Vector3(0, 1.1f, 0);
            var plate = new MB().Box(new Vector3(0, 0.4f, 0), new Vector3(0.55f, 0.75f, 0.03f), Color.white, 0.004f).Build("Plate", pivot, _white);
            var bc = plate.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.4f, 0); bc.size = new Vector3(0.55f, 0.75f, 0.05f);
            plate.AddComponent<SurfaceTag>().surface = Synth.Surface.Metal;
            t._plate = pivot; t._r = plate.GetComponent<Renderer>();
            return t;
        }

        public void Damage(float d, Vector3 p)
        {
            if (Down || !Live) return;
            Down = true;
            if (_r != null) _r.sharedMaterial = _green;
            Sfx.UI(Synth.HitMarker(), 0.5f);
        }

        public void Raise() { Down = false; if (_r != null) _r.sharedMaterial = _white; }

        void Update()
        {
            if (_plate == null) return;
            var want = Quaternion.Euler(Down ? 80f : 0f, 0, 0);
            _plate.localRotation = Quaternion.Slerp(_plate.localRotation, want, Time.deltaTime * 8f);
        }
    }

    /// <summary>The training's extract: a ring of green glow with rising smoke. Stand in it to finish.</summary>
    public class TrainingExtract : MonoBehaviour
    {
        public const float Radius = 2.2f;
        Transform _ring;

        public static TrainingExtract Create(Transform parent, Vector3 pos)
        {
            var go = new GameObject("TrainingExtract");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var e = go.AddComponent<TrainingExtract>();
            var glow = Mats.Unlit("train_ex_glow", new Color(0.3f, 1f, 0.4f, 0.8f), Mats.Glow, Mats.BlendKind.Additive);
            var smoke = Mats.Unlit("train_ex_smoke", new Color(0.35f, 1f, 0.45f, 0.1f), null, Mats.BlendKind.Additive);
            e._ring = new GameObject("Ring").transform; e._ring.SetParent(go.transform, false);
            var r = new MB();
            for (int i = 0; i < 28; i++) { float a = i * (360f / 28f); r.Box(Quaternion.Euler(0, a, 0) * new Vector3(0, 0.02f, Radius), new Vector3(0.28f, 0.01f, 0.06f), Color.white, 0f, 0, Quaternion.Euler(0, a, 0)); }
            r.Build("Ring", e._ring, glow);
            new MB().Cyl(Vector3.zero, Vector3.up * 3.5f, Radius * 0.8f, Radius * 0.3f, 16, Color.white, false).Build("Smoke", go.transform, smoke);
            return e;
        }

        public bool Inside(Vector3 p) { var d = p - transform.position; d.y = 0; return d.magnitude < Radius; }

        void Update() { if (_ring != null) _ring.localRotation = Quaternion.Euler(0, Time.time * 25f, 0); }
    }

    /// <summary>The steps of the training map, one at a time, with a beacon showing where to go.</summary>
    public class TrainingCourse : MonoBehaviour
    {
        class Step { public string vr, desk; public Vector3? at; public System.Func<bool> done; public System.Action begin; }

        public static TrainingCourse I;
        readonly List<Step> _steps = new List<Step>();
        List<TrainingTarget> _plates;
        TutorialMarker _marker;
        TrainingExtract _extract;
        int _step = -1;
        bool _reloaded, _finished;
        float _wait, _inZone, _arrivedT;
        const float ExtractTime = 5f, SkipAfter = 240f;
        WorldButton _skip;
        GameObject _skipPanel;

        public static TrainingCourse Create(Transform parent, List<TrainingTarget> plates)
        {
            var go = new GameObject("TrainingCourse");
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TrainingCourse>();
            t._plates = plates;
            t._marker = TutorialMarker.Create(go.transform);
            t._extract = parent.GetComponentInChildren<TrainingExtract>();
            PlayerRig P() => RagoGame.I.Player;
            var map = parent;
            Vector3 W(Vector3 local) => map.TransformPoint(local);
            t._steps.Add(new Step { done = () => P().HandL.Held is Gun || P().HandR.Held is Gun,
                vr = "Reach to your right hip and squeeze GRIP to draw your pistol.",
                desk = "Press 3 to draw your pistol (1 / 2 are your rifles)." });
            t._steps.Add(new Step { at = W(TrainingMap.FiringLine), done = () => t._plates.TrueForAll(p => p.Down),
                begin = () => { foreach (var p in t._plates) p.Raise(); TrainingTarget.Live = true; },
                vr = "Go to the RANGE (left), aim down the sights and knock down all 3 plates.",
                desk = "Go to the RANGE (left). Hold right mouse to aim, left click to fire - knock down all 3 plates." });
            t._steps.Add(new Step { done = () => t._reloaded,
                begin = () => { TrainingTarget.Live = false; t._reloaded = false; },
                vr = "Reload: tap B/Y to drop the mag, grab a new one from either HIP pouch, push it into the gun, then pull the slide / charging handle back with your other hand.",
                desk = "Press R to reload." });
            t._steps.Add(new Step { at = W(TrainingMap.BagSpot), done = () => P().HandL.Held is Backpack || P().HandR.Held is Backpack,
                vr = "Reach over your LEFT shoulder and grip to pull your backpack off. Loot you find goes in here.",
                desk = "Press Tab to take your backpack off your back. G drops what you hold into it." });
            t._steps.Add(new Step { at = W(TrainingMap.HelmetTable), done = () => P().Gear.Helmet != null,
                begin = () => { if (RagoGame.I.Player.Gear.Helmet == null) ItemFactory.Spawn(new ItemData("helm_bump"), W(TrainingMap.HelmetTable + new Vector3(0, 1.05f, 0.6f)), Quaternion.identity); },
                vr = "Pick up the HELMET on the table and hold it to your head to put it on. Armour stops bullets.",
                desk = "Grab the HELMET on the table (E) and press H to put it on. Armour stops bullets." });
            t._steps.Add(new Step { at = W(TrainingMap.ExtractAt), done = () => t._inZone >= ExtractTime,
                vr = "Last one: stand in the EXTRACT (green smoke) until it counts down. In a raid, that's how you keep your loot.",
                desk = "Last one: stand in the EXTRACT (green smoke) until it counts down. In a raid, that's how you keep your loot." });
            // a way out if something won't work on this headset: after a few minutes
            var panel = UI.Panel(map, "SkipPanel", new Vector3(6.2f, 1.5f, 3f), Quaternion.identity, new Vector2(0.7f, 0.3f), new Color(0.3f, 0.31f, 0.3f));
            UI.Text(panel, "stuck?", new Vector3(0, 0.08f, 0), 0.04f, UI.Dim, TextAnchor.MiddleCenter, FontStyle.Italic);
            t._skip = UI.Button(panel, "SKIP TRAINING", new Vector3(0, -0.05f, 0), new Vector2(0.5f, 0.1f), () => t.Finish(true), new Color(0.45f, 0.2f, 0.12f));
            t._skipPanel = panel.gameObject;
            panel.gameObject.SetActive(false);
            return t;
        }

        void OnEnable() { I = this; Gun.OnReloaded += Reloaded; _arrivedT = Time.time; }
        void OnDisable() { if (I == this) I = null; Gun.OnReloaded -= Reloaded; TrainingTarget.Live = false; var pl = RagoGame.I != null ? RagoGame.I.Player : null; if (pl != null && pl.Hud != null) pl.Hud.Objective(""); }
        void Reloaded(Gun g) { if (_step == 2) _reloaded = true; }

        void Update()
        {
            var pl = RagoGame.I != null ? RagoGame.I.Player : null;
            if (pl == null || pl.Hud == null || _finished || RagoGame.Travelling) return;
            if (_skipPanel != null && !_skipPanel.activeSelf && Time.time - _arrivedT > SkipAfter) _skipPanel.SetActive(true);
            if (_step < 0) { _step = 0; _steps[0].begin?.Invoke(); }
            if (_step >= _steps.Count) { Finish(false); return; }
            var s = _steps[_step];
            // the extract counts down while you stand in it
            if (_step == _steps.Count - 1)
            {
                if (_extract != null && _extract.Inside(pl.transform.position)) { _inZone += Time.deltaTime; pl.Hud.Center("EXTRACTING\n<size=50>" + Mathf.CeilToInt(Mathf.Max(0f, ExtractTime - _inZone)) + "</size>", 0.2f); }
                else _inZone = 0f;
            }
            pl.Hud.Objective("TRAINING  " + (_step + 1) + "/" + _steps.Count + "\n" + (XRInputs.VR ? s.vr : s.desk));
            _marker.gameObject.SetActive(s.at.HasValue);
            if (s.at.HasValue) _marker.transform.position = s.at.Value;
            _wait -= Time.deltaTime;
            bool ok = false;
            try { ok = s.done(); } catch { }
            if (ok && _wait <= 0)
            {
                _step++;
                _wait = 1.2f;
                Sfx.UI(Synth.Ding(), 0.45f);
                if (_step < _steps.Count) { pl.Hud.Center("DONE", 1.2f); try { _steps[_step].begin?.Invoke(); } catch (System.Exception e) { Debug.LogWarning("[Rago] training step: " + e.Message); } }
            }
        }

        /// <summary>Training over: back to the bunker (the kit you came with is put back on the way).</summary>
        public void Finish(bool skipped)
        {
            if (_finished) return;
            _finished = true;
            var p = Profile.Current;
            if (p != null) { p.needsTraining = false; p.tutorialDone = true; p.Save(); }
            var pl = RagoGame.I != null ? RagoGame.I.Player : null;
            if (pl != null && pl.Hud != null)
            {
                pl.Hud.Objective("");
                Sfx.UI(Synth.Extracted(), 0.6f);
                pl.Hud.Center(skipped ? "TRAINING SKIPPED" : "TRAINING COMPLETE\n<size=40>In a raid: loot, fight, then stand in an EXTRACT to keep your loot.\nDie and you lose what you brought.</size>", 6f);
            }
            Invoke(nameof(Home), 3.5f);
        }

        void Home() { if (RagoGame.I != null) RagoGame.I.GoTo(Area.Bunker); }
    }
}

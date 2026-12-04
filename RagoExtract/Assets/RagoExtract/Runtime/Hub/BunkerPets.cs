using System.Collections.Generic;
using UnityEngine;

namespace Rago
{
    /// <summary>
    /// (3.80) YOUR BUNKER PETS. The owner's six animal gifts - the seal, the peanut, the elephant, the lion, the snail and
    /// the ferret - are ALL out in your bunker together, every one you've been given. On top of them ONE more pet is out,
    /// and you pick which (menu > SETTINGS > MORE > MORE): Manda as a pug, Manda as a capybara (once you've earned it), the
    /// giraffe (owner gift) or the axolotl (the Cutie Bundle). Only those six roam together: any pet added from now on goes
    /// in the switcher (one at a time), not in Together. Sits on the bunker map and keeps the right pets out.
    /// </summary>
    public class BunkerPets : MonoBehaviour
    {
        /// <summary>The pets you can be given (Profile.pets).</summary>
        public static readonly string[] Gifted = { "giraffe", "seal", "peanut", "elephant", "lion", "snail", "ferret", "axolotl" };
        public static bool Known(string kind) => System.Array.IndexOf(Gifted, kind) >= 0;
        /// <summary>(3.80) The owner's six that are all out at once (not in the switcher). Fixed: new pets don't go here.</summary>
        public static readonly string[] Together = { "seal", "peanut", "elephant", "lion", "snail", "ferret" };
        public static bool IsTogether(string kind) => System.Array.IndexOf(Together, kind) >= 0;

        public static string Species(string kind)
        {
            switch (kind)
            {
                case "pug": return "Manda (pug)";
                case "capybara": return "Manda (capybara)";
                case "giraffe": return "Giraffe";
                case "seal": return "Seal";
                case "peanut": return "Peanut";
                case "elephant": return "Elephant";
                case "lion": return "Lion";
                case "snail": return "Snail";
                case "ferret": return "Ferret";
                case "axolotl": return "Axolotl";
            }
            return kind;
        }

        /// <summary>The switcher's choices: Manda (and her capybara form, once earned) and every pet you own that isn't one
        /// of the six that are always out together.</summary>
        public static List<string> Options(Profile p)
        {
            var l = new List<string> { "pug" };
            if (p == null) return l;
            if (p.capybara) l.Add("capybara");
            if (p.pets != null) foreach (var g in Gifted) if (p.pets.Contains(g) && !IsTogether(g)) l.Add(g);
            return l;
        }

        /// <summary>(3.80) Which of the six you own - all of them are out in your bunker.</summary>
        public static List<string> OutTogether(Profile p)
        {
            var l = new List<string>();
            if (p?.pets != null) foreach (var g in Together) if (p.pets.Contains(g)) l.Add(g);
            return l;
        }

        /// <summary>The switcher's pet that's out. Not picked yet ("auto", an old save): the newest switcher pet you were
        /// given, else Manda.</summary>
        public static string Current(Profile p)
        {
            if (p == null) return "pug";
            var opts = Options(p);
            string s = p.pet;
            if (!string.IsNullOrEmpty(s) && s != "auto" && opts.Contains(s)) return s;
            if (p.pets != null) for (int i = p.pets.Count - 1; i >= 0; i--) if (Known(p.pets[i]) && !IsTogether(p.pets[i])) return p.pets[i];
            return p.capybara ? "capybara" : "pug";
        }

        /// <summary>Put this pet out (one you own).</summary>
        public static void Choose(string kind)
        {
            var p = Profile.Current; if (p == null || !Options(p).Contains(kind)) return;
            p.pet = kind; p.Save();
        }

        /// <summary>You've got a new pet (a gift, a bundle): it's yours and it comes out now - one of the six joins the
        /// others; any other pet becomes the switcher's pet.</summary>
        public static void Give(string kind)
        {
            var p = Profile.Current; if (p == null || !Known(kind)) return;
            p.pets ??= new List<string>();
            if (!p.pets.Contains(kind)) p.pets.Add(kind);
            if (!IsTogether(kind)) p.pet = kind;
            p.Save();
        }

        static readonly Vector3 Spot = new Vector3(-3f, 0, 1.5f);   // where a pet walks in (the main hall)
        BunkerPet _pet; float _t;
        readonly Dictionary<string, BunkerPet> _gang = new Dictionary<string, BunkerPet>();   // (3.80) the six, all out at once

        void Update()
        {
            if ((_t -= Time.deltaTime) > 0f) return;
            _t = 0.5f;
            try { Sync(); } catch (System.Exception e) { _t = 5f; Debug.LogWarning("[Rago] bunker pet: " + e); }
        }

        void Sync()
        {
            var p = Profile.Current;
            if (p == null || RagoGame.Travelling) return;
            string want = Current(p);
            bool manda = want == "pug" || want == "capybara";
            var pug = GetComponentInChildren<Pug>(true);
            if (pug != null)
            {
                if (pug.gameObject.activeSelf != manda) pug.gameObject.SetActive(manda);
                if (manda) pug.SetForm(want == "capybara");
            }
            // the giraffe (her own class)
            if (want == "giraffe") { if (Giraffe.I == null) { Giraffe.Create(transform, Spot); Debug.Log("[Rago] the giraffe walked into the bunker"); } }
            else if (Giraffe.I != null && Giraffe.I.transform.parent == transform) Destroy(Giraffe.I.gameObject);
            // the switcher's other pets (the axolotl, and any added later)
            if (_pet != null && _pet.Kind != want) { Destroy(_pet.gameObject); _pet = null; }
            if (_pet == null && !manda && want != "giraffe") { _pet = BunkerPet.Spawn(want, transform, Spot); if (_pet != null) Debug.Log("[Rago] the " + want + " came out"); }
            // (3.80) the six that are always out together: each one you own walks in somewhere in the bunker; one you no
            // longer have (a wipe) goes
            var own = OutTogether(p);
            foreach (var k in new List<string>(_gang.Keys))
                if (_gang[k] == null || !own.Contains(k)) { if (_gang[k] != null) Destroy(_gang[k].gameObject); _gang.Remove(k); }
            for (int i = 0; i < own.Count; i++)
            {
                if (_gang.ContainsKey(own[i])) continue;
                Vector3 at = BunkerRooms.Count > 0 ? BunkerRooms.RandomSpot() : Spot + new Vector3((i % 3 - 1) * 1.3f, 0, (i / 3) * 1.3f - 0.65f);
                at.y = 0;
                var pet = BunkerPet.Spawn(own[i], transform, at);
                if (pet != null) { _gang[own[i]] = pet; Debug.Log("[Rago] the " + own[i] + " came out (with the others)"); }
            }
        }
    }

    /// <summary>
    /// (3.80) What every bunker pet does: wander the bunker's rooms (through the doorways), come and follow you about,
    /// look at you, and like being stroked (move an empty hand over its head). Each animal builds its own body and moves
    /// it its own way.
    /// </summary>
    public abstract class BunkerPet : MonoBehaviour
    {
        public string Kind { get; private set; }
        protected Material Mat;
        protected Transform Head;
        protected float Yaw, Speed, ModeT = 3f, Happy, VoiceT, Gait, Duck, BonkCd, LastSpeed, LastYaw;
        protected Vector3 Target;
        protected enum M { Idle, Walk, Follow }
        protected M Mode = M.Idle;
        protected PlayerRig Pl;
        protected Vector3 Me;
        protected float DistMe;

        protected virtual float WalkSpeed => 0.6f;
        protected virtual float FollowSpeed => 1f;
        protected virtual float Accel => 1.2f;
        protected virtual float FollowGap => 1.8f;
        protected virtual float TurnRate => 90f;
        protected virtual float TurnFirst => 50f;      // facing further off than this: turn on the spot first
        protected virtual float LookHigh => 0.6f;      // heights it checks for walls ahead
        protected virtual float LookLow => 0.2f;
        protected virtual float LookAhead => 0.8f;
        protected virtual float PetRadius => 0.25f;
        protected virtual float Shine => 0.3f;
        protected virtual Vector2 VoiceGap => new Vector2(10f, 25f);
        protected virtual Vector3 PetPoint => Head != null ? Head.position : transform.position;

        public Vector3 Pos { get => transform.localPosition; set => transform.localPosition = value; }

        public static BunkerPet Spawn(string kind, Transform parent, Vector3 at)
        {
            var go = new GameObject("Pet_" + kind);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            BunkerPet p;
            switch (kind)
            {
                case "seal": p = go.AddComponent<SealPet>(); break;
                case "peanut": p = go.AddComponent<PeanutPet>(); break;
                case "elephant": p = go.AddComponent<ElephantPet>(); break;
                case "lion": p = go.AddComponent<LionPet>(); break;
                case "snail": p = go.AddComponent<SnailPet>(); break;
                case "ferret": p = go.AddComponent<FerretPet>(); break;
                case "axolotl": p = go.AddComponent<AxolotlPet>(); break;
                default: Destroy(go); return null;
            }
            p.Kind = kind;
            p.Mat = Mats.Lit("pet_" + kind, Color.white, 0f, p.Shine, Mats.Fabric, Mats.FabricN, 0.3f, 0f);
            p.Yaw = Random.Range(0f, 360f); p.LastYaw = p.Yaw;
            p.VoiceT = Random.Range(3f, 8f);
            p.Build();
            p.transform.localRotation = Quaternion.Euler(0, p.Yaw, 0);
            return p;
        }

        protected abstract void Build();
        protected abstract void Animate(float dt);
        protected virtual void Voice(bool happy) { }
        protected virtual void Petted(Hand h) { }
        protected virtual void Bumped() { }
        protected virtual void IdleTick(float dt) { }

        protected virtual void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Pl = RagoGame.I != null ? RagoGame.I.Player : null;
            Me = Pl != null && transform.parent != null ? transform.parent.InverseTransformPoint(Pl.transform.position) : Pos + Vector3.forward * 20f; Me.y = 0;
            Vector3 flat = Pos; flat.y = 0;
            DistMe = Vector3.Distance(flat, Me);
            ModeT -= dt; Duck -= dt; BonkCd -= dt; Happy = Mathf.MoveTowards(Happy, 0f, dt * 0.3f);
            switch (Mode)
            {
                case M.Walk:
                    Steer(Target, WalkSpeed, dt);
                    if (Vector3.Distance(flat, Target) < 0.4f || ModeT <= 0f) { Mode = M.Idle; ModeT = Random.Range(3f, 8f); }
                    break;
                case M.Follow:
                    if (DistMe > FollowGap + 0.4f) Steer(Me + (flat - Me).normalized * FollowGap, DistMe > 5f ? FollowSpeed : WalkSpeed, dt);
                    else { Speed = Mathf.MoveTowards(Speed, 0, dt * 1.5f); Face(Me, dt, TurnRate * 0.6f); }
                    if (ModeT <= 0f || DistMe > 14f) Next();
                    break;
                default:
                    Speed = Mathf.MoveTowards(Speed, 0, dt * 1.5f);
                    if (DistMe < 6f) Face(Me, dt, TurnRate * 0.4f);
                    IdleTick(dt);
                    if (ModeT <= 0f) Next();
                    break;
            }
            if (Pl != null) { TryPet(Pl.HandL); TryPet(Pl.HandR); }
            if ((VoiceT -= dt) <= 0f) { VoiceT = Random.Range(VoiceGap.x, VoiceGap.y); Voice(false); }
            transform.localRotation = Quaternion.Euler(0, Yaw, 0);
            Animate(dt);
            LastYaw = Yaw; LastSpeed = Speed;
        }

        protected void Next()
        {
            if (DistMe < 9f && Random.value < 0.35f) { Mode = M.Follow; ModeT = Random.Range(10f, 25f); return; }
            Target = BunkerRooms.Count > 0 ? BunkerRooms.RandomSpot() : new Vector3(Random.Range(-6f, 6f), 0, Random.Range(-4f, 4f));
            Mode = M.Walk; ModeT = 30f * Mathf.Max(1f, 0.6f / Mathf.Max(0.05f, WalkSpeed));   // a snail gets longer to get there
        }

        protected void Steer(Vector3 to, float speed, float dt)
        {
            Vector3 p = Pos, hop = BunkerRooms.Count > 0 ? BunkerRooms.NextHop(p, to) : to;
            Vector3 d = hop - new Vector3(p.x, 0, p.z); d.y = 0;
            if (d.magnitude < 0.05f) { Speed = Mathf.MoveTowards(Speed, 0, dt * 2f); return; }
            Face(hop, dt, TurnRate);
            Vector3 fwd = Quaternion.Euler(0, Yaw, 0) * Vector3.forward;
            float off = Vector3.Angle(fwd, d);
            Speed = Mathf.MoveTowards(Speed, off > TurnFirst ? speed * 0.2f : speed, dt * Accel);
            var par = transform.parent;
            Vector3 wp = par.TransformPoint(p + Vector3.up * LookHigh), wk = par.TransformPoint(p + Vector3.up * LookLow), wf = par.TransformDirection(fwd);
            if (Physics.Raycast(wp, wf, LookAhead, Ballistics.WallMask, QueryTriggerInteraction.Ignore) || Physics.Raycast(wk, wf, LookAhead, Ballistics.WallMask, QueryTriggerInteraction.Ignore))
            {
                Yaw += 60f * dt * Mathf.Max(1f, TurnRate / 90f); Speed *= 0.6f;
                if (Mode == M.Walk) ModeT = Mathf.Min(ModeT, 2f);
                if (BonkCd <= 0f) { BonkCd = 1f; Bumped(); }
                return;
            }
            Vector3 np = p + fwd * Speed * dt;
            if (BunkerRooms.Count > 0 && !BunkerRooms.Inside(np, 0.05f)) { Yaw += 80f * dt; return; }
            Pos = np;
        }

        protected void Face(Vector3 to, float dt, float rate)
        {
            Vector3 d = to - Pos; d.y = 0;
            if (d.sqrMagnitude < 0.0004f) return;
            Yaw = Mathf.MoveTowardsAngle(Yaw, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, dt * rate);
        }

        void TryPet(Hand h)
        {
            if (h == null || h.Held != null || Head == null) return;
            if (Vector3.Distance(h.TrackedPosition, PetPoint) > PetRadius * Mathf.Max(1f, transform.lossyScale.x)) return;
            if (h.Velocity.magnitude < 0.12f) return;
            if (Happy < 0.2f) Voice(true);
            Happy = 1f;
            h.Haptic(0.12f, 0.03f);
            Petted(h);
            if (Mode == M.Walk) { Mode = M.Idle; ModeT = 4f; }
        }

        /// <summary>Is it (or its head) within this far of a doorway?</summary>
        protected bool NearDoor(float r)
        {
            Vector3 p = Pos; p.y = 0;
            Vector3 h = Head != null && transform.parent != null ? transform.parent.InverseTransformPoint(Head.position) : p; h.y = 0;
            foreach (var room in BunkerRooms.Rooms)
            {
                if (room.parent < 0) continue;
                Vector3 d = room.door; d.y = 0;
                if ((p - d).sqrMagnitude < r * r || (h - d).sqrMagnitude < r * r) return true;
            }
            return false;
        }

        /// <summary>Hit a door frame / the ceiling / a wall with this?</summary>
        protected static bool Hits(Vector3 world, float r) => Physics.CheckSphere(world, r, Ballistics.WallMask, QueryTriggerInteraction.Ignore);

        protected float TurnRateNow(float dt) => Mathf.DeltaAngle(LastYaw, Yaw) / Mathf.Max(dt, 1e-4f);
        protected float AccelNow(float dt) => (Speed - LastSpeed) / Mathf.Max(dt, 1e-4f);

        protected Transform Part(string name, Transform parent, Vector3 at)
        {
            var t = new GameObject(name).transform; t.SetParent(parent, false); t.localPosition = at; return t;
        }

        protected void Sound(AudioClip c, float vol, float pitch, float range = 12f) { if (c != null) Sfx.Play(c, Head != null ? Head.position : transform.position, vol, pitch, 1f, range); }

        /// <summary>A wobbly chain of joints (a trunk, a very long neck): soft springs, little damping - it lags, swings
        /// through and flops about.</summary>
        protected sealed class Wobble
        {
            public readonly Transform[] S; readonly float[] _a, _va, _b, _vb;
            public float K0 = 70f, K1 = 28f, C0 = 3.2f, C1 = 1.6f;
            public Wobble(Transform[] s) { S = s; int n = s.Length; _a = new float[n]; _va = new float[n]; _b = new float[n]; _vb = new float[n]; }
            public void Kick(float pitch, float yaw)
            {
                for (int i = 0; i < S.Length; i++) { _va[i] += pitch * Random.Range(0.6f, 1.2f) * (0.4f + i * 0.15f); _vb[i] += yaw * Random.Range(-1f, 1f) * (0.3f + i * 0.12f); }
            }
            /// <param name="rest0">the first joint's pitch (negative = up)</param><param name="rest">each other joint's</param>
            /// <param name="yaw">how far the whole chain turns (spread over the joints)</param>
            public void Step(float dt, float rest0, float rest, float restLast, float yaw, float accel, float turn, float shake, float phase)
            {
                int n = S.Length;
                for (int i = 0; i < n; i++)
                {
                    float t = n > 1 ? i / (float)(n - 1) : 0f;
                    float up = i == 0 ? rest0 : i == n - 1 ? restLast : rest;
                    float k = Mathf.Lerp(K0, K1, t), c = Mathf.Lerp(C0, C1, t);
                    float drive = accel * 2.2f * (1f + i * 0.4f) + Mathf.Sin(phase * 2f + i * 0.5f) * shake;
                    _va[i] += (-k * (_a[i] - up) - c * _va[i] + drive) * dt;
                    _vb[i] += (-k * (_b[i] - yaw / n) - c * _vb[i] - turn * 0.25f * (1f + i * 0.3f)) * dt;
                    _a[i] += _va[i] * dt; _b[i] += _vb[i] * dt;
                    _a[i] = Mathf.Clamp(_a[i], -88f, 88f); _b[i] = Mathf.Clamp(_b[i], -55f, 55f);
                    S[i].localRotation = Quaternion.Euler(_a[i], _b[i], 0);
                }
            }
        }

        /// <summary>A chain of segments built along +z, each a child of the one before.</summary>
        protected Transform[] Chain(Transform parent, Vector3 at, int n, float len, float r0, float r1, Color col, System.Action<MB, int, float> extra = null)
        {
            var segs = new Transform[n]; Transform par = parent;
            for (int i = 0; i < n; i++)
            {
                var s = Part("Seg" + i, par, i == 0 ? at : new Vector3(0, 0, len));
                float a = Mathf.Lerp(r0, r1, i / (float)n), b = Mathf.Lerp(r0, r1, (i + 1) / (float)n);
                var mb = new MB().Cyl(Vector3.zero, new Vector3(0, 0, len + 0.02f), a, b, 12, col).Sphere(Vector3.zero, Vector3.one * a, 10, col);
                extra?.Invoke(mb, i, a);
                mb.Build("M", s, Mat);
                segs[i] = s; par = s;
            }
            return segs;
        }

        // the same eyes on every pet: a dark glossy ball with a white glint
        protected static void Eye(MB mb, Vector3 at, float r, Color col)
        {
            mb.Sphere(at, Vector3.one * r, 10, col);
            mb.Sphere(at + new Vector3(r * 0.25f * Mathf.Sign(at.x == 0 ? 1 : at.x), r * 0.35f, r * 0.75f), Vector3.one * r * 0.28f, 6, Color.white);
        }
    }

    // =============================================================================================== SEAL
    /// <summary>A grey harbour seal: galumphs along on its belly, raises its head to look at you, barks "ARK ARK" and
    /// claps its flippers (more when you stroke its head).</summary>
    public class SealPet : BunkerPet
    {
        static readonly Color Grey = new Color(0.44f, 0.46f, 0.5f), Pale = new Color(0.66f, 0.66f, 0.64f), Spot = new Color(0.25f, 0.26f, 0.29f), Dark = new Color(0.05f, 0.05f, 0.06f);
        Transform _body, _neck, _flipL, _flipR, _tail;
        float _clapT, _clapPh;
        protected override float WalkSpeed => 0.42f;
        protected override float FollowSpeed => 0.75f;
        protected override float FollowGap => 1.3f;
        protected override float LookHigh => 0.4f;
        protected override float LookLow => 0.12f;
        protected override float Shine => 0.55f;
        protected override Vector2 VoiceGap => new Vector2(8f, 18f);

        protected override void Build()
        {
            _body = Part("Body", transform, new Vector3(0, 0.2f, 0));
            var mb = new MB();
            mb.Capsule(new Vector3(0, -0.04f, -0.55f), new Vector3(0, 0.02f, 0.12f), 0.1f, 0.22f, 18, Grey);
            mb.Capsule(new Vector3(0, -0.09f, -0.45f), new Vector3(0, -0.05f, 0.1f), 0.08f, 0.18f, 14, Pale);   // the paler belly
            var rng = new System.Random(11);
            for (int i = 0; i < 22; i++)
            {
                float z = -0.5f + (float)rng.NextDouble() * 0.6f, a = ((float)rng.NextDouble() - 0.5f) * 2.4f;
                float r = Mathf.Lerp(0.11f, 0.215f, (z + 0.55f) / 0.67f);
                mb.Sphere(new Vector3(Mathf.Sin(a) * r, Mathf.Cos(a) * r - 0.02f, z), new Vector3(0.025f, 0.012f, 0.03f) * (0.8f + (float)rng.NextDouble() * 0.6f), 6, Spot);
            }
            mb.Build("Torso", _body, Mat);
            _neck = Part("Neck", _body, new Vector3(0, 0.08f, 0.12f));
            new MB().Capsule(Vector3.zero, new Vector3(0, 0.16f, 0.12f), 0.17f, 0.13f, 14, Grey).Build("N", _neck, Mat);
            Head = Part("Head", _neck, new Vector3(0, 0.18f, 0.14f));
            var hb = new MB();
            hb.Sphere(Vector3.zero, new Vector3(0.13f, 0.12f, 0.13f), 14, Grey);
            hb.Sphere(new Vector3(0, -0.035f, 0.11f), new Vector3(0.075f, 0.06f, 0.07f), 12, Pale);                   // snout
            hb.Sphere(new Vector3(0, -0.012f, 0.175f), new Vector3(0.026f, 0.018f, 0.014f), 8, Dark);                // nose
            foreach (int s in new[] { -1, 1 })
            {
                Eye(hb, new Vector3(s * 0.065f, 0.035f, 0.085f), 0.034f, Dark);                                       // big dark eyes
                for (int w = 0; w < 3; w++)
                {
                    var root = new Vector3(s * 0.05f, -0.035f - w * 0.012f, 0.15f);
                    hb.Cyl(root, root + new Vector3(s * 0.13f, 0.01f - w * 0.02f, 0.03f), 0.0025f, 0.0012f, 4, new Color(0.85f, 0.83f, 0.78f), false);   // whiskers
                }
            }
            hb.Build("Face", Head, Mat);
            _flipL = Part("FlipL", _body, new Vector3(-0.19f, -0.1f, 0.02f));
            _flipR = Part("FlipR", _body, new Vector3(0.19f, -0.1f, 0.02f));
            new MB().Sphere(new Vector3(-0.05f, -0.02f, 0.06f), new Vector3(0.04f, 0.018f, 0.11f), 10, Grey * 0.9f).Build("F", _flipL, Mat);
            new MB().Sphere(new Vector3(0.05f, -0.02f, 0.06f), new Vector3(0.04f, 0.018f, 0.11f), 10, Grey * 0.9f).Build("F", _flipR, Mat);
            _tail = Part("Tail", _body, new Vector3(0, -0.05f, -0.6f));
            var tb = new MB();
            foreach (int s in new[] { -1, 1 }) tb.Sphere(new Vector3(s * 0.06f, -0.01f, -0.08f), new Vector3(0.06f, 0.015f, 0.1f), 10, Grey * 0.85f);
            tb.Build("T", _tail, Mat);
        }

        protected override void Voice(bool happy) { Sound(Synth.SealBark(), happy ? 0.6f : 0.45f, Random.Range(0.92f, 1.1f)); if (happy || Random.value < 0.4f) _clapT = Mathf.Max(_clapT, 1.2f); }
        protected override void Petted(Hand h) { _clapT = Mathf.Max(_clapT, 0.8f); }
        protected override void IdleTick(float dt) { if (Random.value < dt * 0.05f) _clapT = 1.4f; }

        protected override void Animate(float dt)
        {
            float mv = Mathf.Clamp01(Speed * 2.5f);
            Gait += dt * (2f + Speed * 9f);
            // galumphing: the front and the back take turns to lift as it humps along on its belly
            float hump = Mathf.Sin(Gait) * mv;
            _body.localPosition = new Vector3(0, 0.2f + Mathf.Abs(hump) * 0.05f, 0);
            _body.localRotation = Quaternion.Euler(-hump * 11f, 0, Mathf.Sin(Gait * 0.5f) * 3f * mv);
            _tail.localRotation = Quaternion.Euler(-12f + Mathf.Sin(Gait + 1.2f) * 18f * mv + Mathf.Sin(Time.time * 1.7f) * 6f, 0, 0);
            // the head up, looking about - at you when you're close
            float lookYaw = 0f, lookPitch = -8f;
            if (Pl != null && DistMe < 5f)
            {
                Vector3 eye = transform.InverseTransformPoint(Pl.Head.position) - _neck.localPosition - _body.localPosition;
                lookYaw = Mathf.Clamp(Mathf.Atan2(eye.x, eye.z) * Mathf.Rad2Deg, -60f, 60f);
                lookPitch = Mathf.Clamp(-Mathf.Atan2(eye.y - 0.3f, Mathf.Max(0.3f, new Vector2(eye.x, eye.z).magnitude)) * Mathf.Rad2Deg, -40f, 10f);
            }
            _neck.localRotation = Quaternion.Slerp(_neck.localRotation, Quaternion.Euler(lookPitch + hump * 8f, lookYaw, 0), 1f - Mathf.Exp(-4f * dt));
            // clapping: the front flippers swing together in front of the chest
            float spread = 20f + 25f * mv * Mathf.Sin(Gait + 0.5f);
            if ((_clapT -= dt) > 0f)
            {
                float prev = Mathf.Sin(_clapPh);
                _clapPh += dt * 16f;
                if (prev > 0f && Mathf.Sin(_clapPh) <= 0f) Sound(Synth.FlipperClap(), 0.45f, Random.Range(0.9f, 1.15f), 8f);
                spread = -70f + 60f * (0.5f + 0.5f * Mathf.Sin(_clapPh));
                _body.localRotation *= Quaternion.Euler(-10f, 0, 0);   // sits up to clap
            }
            _flipL.localRotation = Quaternion.Euler(10f, -spread, 25f);
            _flipR.localRotation = Quaternion.Euler(10f, spread, -25f);
        }
    }

    // =============================================================================================== PEANUT
    /// <summary>A pet peanut (a big one). It ROLLS everywhere - sideways along its middle - bumps into things and bounces
    /// off them with a hollow "tok", gets the zoomies, and rattles when you stroke it.</summary>
    public class PeanutPet : BunkerPet
    {
        static readonly Color Shell = new Color(0.82f, 0.66f, 0.42f), Pit = new Color(0.66f, 0.5f, 0.3f), Dark = new Color(0.04f, 0.03f, 0.03f);
        const float R = 0.15f;
        Transform _nut;
        float _roll, _zoomT, _spin, _hop, _hopV;
        protected override float WalkSpeed => _zoomT > 0f ? 1.7f : 0.45f;
        protected override float FollowSpeed => 1.2f;
        protected override float FollowGap => 1.2f;
        protected override float TurnRate => 260f;
        protected override float TurnFirst => 360f;
        protected override float Accel => 2.5f;
        protected override float LookHigh => 0.35f;
        protected override float LookLow => 0.12f;
        protected override float LookAhead => 0.5f;
        protected override float PetRadius => 0.3f;
        protected override float Shine => 0.25f;
        protected override Vector2 VoiceGap => new Vector2(12f, 30f);

        const float Scale = 1.6f;   // a big peanut (about 80 cm), so you can see it rolling about

        protected override void Build()
        {
            transform.localScale = Vector3.one * Scale;
            Head = _nut = Part("Nut", transform, new Vector3(0, R, 0));
            var mb = new MB();
            // two lobes along x, a waist between them
            mb.Sphere(new Vector3(-0.13f, 0, 0), new Vector3(0.16f, R, R), 18, Shell);
            mb.Sphere(new Vector3(0.14f, 0, 0), new Vector3(0.15f, R * 0.95f, R * 0.95f), 18, Shell);
            mb.Sphere(Vector3.zero, new Vector3(0.1f, R * 0.8f, R * 0.8f), 14, Shell * 0.97f);
            // the shell's waffle pattern: little dimples all over
            foreach (var (cx, rr) in new[] { (-0.13f, R), (0.14f, R * 0.95f) })
                for (int ring = 0; ring < 5; ring++)
                    for (int k = 0; k < 9; k++)
                    {
                        float ax = -0.85f + ring * 0.42f, a = k / 9f * Mathf.PI * 2f + ring * 0.35f;
                        float rx = Mathf.Sin(ax), r = Mathf.Cos(ax) * rr;
                        var n = new Vector3(rx * 0.16f, Mathf.Sin(a) * r, Mathf.Cos(a) * r);
                        mb.Sphere(new Vector3(cx, 0, 0) + n * (1f - 0.016f / rr), Vector3.one * 0.02f, 6, Pit);   // sunk in: only a shallow darker pit shows
                    }
            // a little face (it rolls round with the rest of it)
            foreach (int s in new[] { -1, 1 }) Eye(mb, new Vector3(-0.13f + s * 0.045f, 0.035f, R * 0.95f), 0.017f, Dark);
            mb.Cyl(new Vector3(-0.15f, -0.025f, R * 0.97f), new Vector3(-0.11f, -0.025f, R * 0.97f), 0.004f, 0.004f, 5, Dark, true);
            mb.Build("Shell", _nut, Mat);
        }

        protected override void Voice(bool happy) { Sound(Synth.PeanutRattle(), happy ? 0.6f : 0.4f, Random.Range(0.9f, 1.15f), 8f); }
        protected override void Petted(Hand h) { _spin = 1.2f; if (_hop <= 0f) _hopV = 1.2f; }
        protected override void Bumped()
        {
            Sound(Synth.PeanutTok(), 0.5f, Random.Range(0.9f, 1.2f), 8f);
            Yaw += Random.Range(140f, 220f); Speed = 0.6f; _hopV = 0.8f;
        }
        protected override void IdleTick(float dt)
        {
            if (Random.value < dt * 0.06f) { _zoomT = Random.Range(2f, 4f); Target = BunkerRooms.Count > 0 ? BunkerRooms.RandomSpot() : Pos + Random.onUnitSphere * 3f; Target.y = 0; Mode = M.Walk; ModeT = 6f; }
        }

        protected override void Animate(float dt)
        {
            _zoomT -= dt; _spin -= dt;
            // rolling: the distance it went, turned into a roll round its long axis
            _roll += Speed * dt / (R * Scale) * Mathf.Rad2Deg;
            if (_spin > 0f) _roll += dt * 720f * Mathf.Sin(_spin * 6f);   // a happy little spin back and forth
            // hops off bumps (and when it's happy)
            _hopV -= 9.8f * dt; _hop = Mathf.Max(0f, _hop + _hopV * dt); if (_hop <= 0f) _hopV = Mathf.Max(0f, _hopV);
            _nut.localPosition = new Vector3(0, R + _hop, 0);
            _nut.localRotation = Quaternion.Euler(_roll, 0, Mathf.Sin(Time.time * 3f) * 4f * Mathf.Clamp01(Speed));
        }
    }

    // =============================================================================================== ELEPHANT
    /// <summary>A really silly elephant: a big round body on stubby little legs, enormous floppy ears, wonky googly eyes
    /// that roll about on their own, crooked tusks, its tongue hanging out, three hairs on top and a ridiculously long,
    /// floppy trunk that drags along the floor and flings about when it turns. Toots (badly).</summary>
    public class ElephantPet : BunkerPet
    {
        static readonly Color Grey = new Color(0.6f, 0.6f, 0.64f), Pink = new Color(0.95f, 0.55f, 0.62f), Tusk = new Color(0.96f, 0.93f, 0.84f), Dark = new Color(0.04f, 0.04f, 0.05f);
        Transform _body, _earL, _earR, _tail, _eyeL, _eyeR, _pupL, _pupR;
        readonly Transform[] _legs = new Transform[4];
        Wobble _trunk;
        Vector2 _pl, _plv, _pr, _prv;   // where each pupil has rolled to (and how fast)
        float _tootT, _flap;
        Vector3 _lastHeadPos;
        protected override float WalkSpeed => 0.5f;
        protected override float FollowSpeed => 0.9f;
        protected override float TurnRate => 70f;
        protected override float LookHigh => 1.2f;
        protected override float LookLow => 0.4f;
        protected override float LookAhead => 1.0f;
        protected override float PetRadius => 0.35f;
        protected override Vector2 VoiceGap => new Vector2(14f, 30f);

        protected override void Build()
        {
            _body = Part("Body", transform, new Vector3(0, 0.95f, 0));
            var mb = new MB();
            mb.Sphere(new Vector3(0, 0, -0.05f), new Vector3(0.46f, 0.42f, 0.6f), 18, Grey);
            mb.Sphere(new Vector3(0, -0.05f, -0.42f), new Vector3(0.36f, 0.34f, 0.3f), 14, Grey);   // a big round bottom
            mb.Build("Torso", _body, Mat);
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2; int side = i % 2 == 0 ? -1 : 1;
                _legs[i] = Part("Leg" + i, _body, new Vector3(side * 0.26f, -0.28f, front ? 0.3f : -0.38f));
                var lb = new MB().Cyl(Vector3.zero, new Vector3(0, -0.67f, 0), 0.15f, 0.14f, 14, Grey).Sphere(new Vector3(0, -0.67f, 0), new Vector3(0.14f, 0.03f, 0.14f), 12, Grey);
                for (int t = -1; t <= 1; t++) lb.Sphere(new Vector3(t * 0.06f, -0.63f, 0.12f), new Vector3(0.035f, 0.035f, 0.025f), 6, Tusk);   // toenails
                lb.Build("L", _legs[i], Mat);
            }
            Head = Part("Head", _body, new Vector3(0, 0.22f, 0.62f));
            var hb = new MB();
            hb.Sphere(Vector3.zero, new Vector3(0.3f, 0.29f, 0.27f), 16, Grey);
            for (int h = -1; h <= 1; h++) hb.Cyl(new Vector3(h * 0.03f, 0.27f, 0), new Vector3(h * 0.07f, 0.42f, -0.02f + h * 0.02f), 0.006f, 0.003f, 4, Dark);   // three hairs
            // the mouth hanging open with its tongue lolling out of one side
            hb.Sphere(new Vector3(0, -0.17f, 0.17f), new Vector3(0.12f, 0.06f, 0.09f), 12, Dark * 2f);
            hb.Sphere(new Vector3(0.05f, -0.22f, 0.22f), new Vector3(0.06f, 0.025f, 0.08f), 10, Pink);
            // crooked tusks: one up, one down
            hb.Capsule(new Vector3(-0.1f, -0.14f, 0.2f), new Vector3(-0.16f, -0.02f, 0.38f), 0.03f, 0.012f, 8, Tusk);
            hb.Capsule(new Vector3(0.1f, -0.15f, 0.2f), new Vector3(0.14f, -0.32f, 0.33f), 0.03f, 0.012f, 8, Tusk);
            hb.Build("Face", Head, Mat);
            // googly eyes: big white balls, a black pupil each that rolls about by itself
            _eyeL = Part("EyeL", Head, new Vector3(-0.15f, 0.1f, 0.21f)); _eyeR = Part("EyeR", Head, new Vector3(0.16f, 0.12f, 0.2f));
            foreach (var e in new[] { _eyeL, _eyeR })
            {
                e.localRotation = Quaternion.Euler(0, e == _eyeL ? -25f : 25f, 0);
                new MB().Sphere(Vector3.zero, Vector3.one * 0.08f, 14, new Color(0.97f, 0.97f, 0.95f)).Build("White", e, Mat);
            }
            _pupL = Part("Pupil", _eyeL, Vector3.zero); _pupR = Part("Pupil", _eyeR, Vector3.zero);
            new MB().Sphere(Vector3.zero, new Vector3(0.032f, 0.032f, 0.015f), 10, Dark).Build("P", _pupL, Mat);
            new MB().Sphere(Vector3.zero, new Vector3(0.026f, 0.026f, 0.015f), 10, Dark).Build("P", _pupR, Mat);   // not even the same size
            _pl = new Vector2(-0.025f, 0.02f); _pr = new Vector2(0.028f, -0.025f);
            // enormous floppy ears
            _earL = Part("EarL", Head, new Vector3(-0.24f, 0.05f, -0.05f)); _earR = Part("EarR", Head, new Vector3(0.24f, 0.05f, -0.05f));
            new MB().Sphere(new Vector3(-0.22f, -0.04f, -0.06f), new Vector3(0.24f, 0.3f, 0.03f), 14, Grey * 0.95f).Sphere(new Vector3(-0.2f, -0.05f, -0.045f), new Vector3(0.18f, 0.23f, 0.02f), 12, Pink * 0.9f).Build("E", _earL, Mat);
            new MB().Sphere(new Vector3(0.22f, -0.04f, -0.06f), new Vector3(0.24f, 0.3f, 0.03f), 14, Grey * 0.95f).Sphere(new Vector3(0.2f, -0.05f, -0.045f), new Vector3(0.18f, 0.23f, 0.02f), 12, Pink * 0.9f).Build("E", _earR, Mat);
            // the trunk: much too long, very floppy
            var segs = Chain(Head, new Vector3(0, -0.04f, 0.24f), 9, 0.12f, 0.095f, 0.035f, Grey, (mb2, i, r) =>
            {
                for (int w = 0; w < 2; w++) mb2.Cyl(new Vector3(0, 0, 0.03f + w * 0.055f), new Vector3(0, 0, 0.032f + w * 0.055f), r * 1.04f, r * 1.04f, 10, Grey * 0.85f, false);   // wrinkles
                if (i == 8) mb2.Sphere(new Vector3(0, 0, 0.13f), new Vector3(0.04f, 0.04f, 0.02f), 8, Pink);
            });
            _trunk = new Wobble(segs) { K0 = 40f, K1 = 12f, C0 = 2.2f, C1 = 0.9f };
            _tail = Part("Tail", _body, new Vector3(0, 0.05f, -0.68f));
            new MB().Cyl(Vector3.zero, new Vector3(0, -0.3f, -0.05f), 0.02f, 0.012f, 6, Grey).Sphere(new Vector3(0, -0.33f, -0.055f), new Vector3(0.03f, 0.05f, 0.03f), 6, Dark).Build("T", _tail, Mat);
            _lastHeadPos = Head.position;
        }

        protected override void Voice(bool happy) { _tootT = 1.3f; _trunk.Kick(-120f, 60f); Sound(Synth.ElephantToot(), happy ? 0.6f : 0.45f, Random.Range(0.9f, 1.1f), 18f); }
        protected override void Petted(Hand h) { _flap = 1f; _trunk.Kick(-60f, 80f); }

        protected override void Animate(float dt)
        {
            float mv = Mathf.Clamp01(Speed * 2f);
            Gait += dt * Speed * 5f;
            _body.localPosition = new Vector3(0, 0.95f + Mathf.Abs(Mathf.Sin(Gait)) * 0.03f * mv, 0);
            _body.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(Gait) * 3.5f * mv);   // a big waddle
            for (int i = 0; i < 4; i++) _legs[i].localRotation = Quaternion.Euler(Mathf.Sin(Gait + (i == 0 || i == 3 ? 0f : Mathf.PI)) * 18f * mv, 0, 0);
            _tail.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 2f) * 10f, Mathf.Sin(Time.time * 3.1f) * 25f, 0);
            // ears: flop as it walks, flap like mad when it's happy
            _flap = Mathf.MoveTowards(_flap, 0f, dt * 0.4f);
            float ear = Mathf.Sin(Time.time * (1.5f + _flap * 12f)) * (6f + _flap * 35f) + Mathf.Sin(Gait) * 8f * mv;
            _earL.localRotation = Quaternion.Euler(0, -20f - ear, 0); _earR.localRotation = Quaternion.Euler(0, 20f + ear, 0);
            // the head nods about, looks at you a bit
            float ly = 0f; if (Pl != null && DistMe < 5f) { var e = transform.InverseTransformPoint(Pl.Head.position); ly = Mathf.Clamp(Mathf.Atan2(e.x, e.z) * Mathf.Rad2Deg, -35f, 35f); }
            Head.localRotation = Quaternion.Slerp(Head.localRotation, Quaternion.Euler(Mathf.Sin(Gait * 2f) * 4f * mv, ly, Mathf.Sin(Time.time * 0.7f) * 6f), 1f - Mathf.Exp(-3f * dt));
            // the trunk: hangs down and drags; tooting, it swings right up
            _tootT -= dt;
            float rest0 = _tootT > 0f ? -55f : 55f;
            _trunk.Step(dt, rest0, _tootT > 0f ? -6f : 5f, _tootT > 0f ? -20f : -25f, -ly * 0.5f, AccelNow(dt), TurnRateNow(dt), 30f * mv, Gait);
            // googly pupils: they roll round the eye with every jolt, settle where they like and never agree with each other
            Vector3 hp = Head.position, hv = (hp - _lastHeadPos) / Mathf.Max(dt, 1e-4f); _lastHeadPos = hp;
            Googly(_eyeL, _pupL, ref _pl, ref _plv, new Vector2(-0.025f, 0.02f), hv, dt, 0.042f);
            Googly(_eyeR, _pupR, ref _pr, ref _prv, new Vector2(0.028f, -0.025f), hv, dt, 0.046f);
        }

        Vector3 _hvLast;
        void Googly(Transform eye, Transform pupil, ref Vector2 p, ref Vector2 v, Vector2 rest, Vector3 headVel, float dt, float maxR)
        {
            Vector3 g = Quaternion.Inverse(eye.rotation) * (Vector3.down * 9.8f - (headVel - _hvLast) / Mathf.Max(dt, 1e-4f) * 0.5f);
            if (eye == _eyeR) _hvLast = headVel;
            v += (new Vector2(g.x, g.y) * 0.02f - (p - rest) * 18f - v * 1.6f) * dt + Random.insideUnitCircle * dt * 0.15f;
            p += v * dt;
            if (p.magnitude > maxR) { p = p.normalized * maxR; v = Vector2.Reflect(v, -p.normalized) * 0.5f; }
            float z = Mathf.Sqrt(Mathf.Max(0f, 0.08f * 0.08f - p.sqrMagnitude)) - 0.004f;
            pupil.localPosition = new Vector3(p.x, p.y, z);
            pupil.localRotation = Quaternion.LookRotation(pupil.localPosition.normalized);
        }
    }

    // =============================================================================================== LION
    /// <summary>A lion on disturbingly long, thin legs - two metres of them. It stalks about the bunker with its body up
    /// by the ceiling, folds its legs out like a spider to squeeze under the doorways (and bonks its head when it forgets),
    /// and when you stand still near it, it slowly lowers itself until it's staring you right in the face. Purrs.</summary>
    public class LionPet : BunkerPet
    {
        static readonly Color Tan = new Color(0.8f, 0.6f, 0.35f), Mane = new Color(0.42f, 0.24f, 0.09f), Belly = new Color(0.9f, 0.8f, 0.6f), Nose = new Color(0.3f, 0.18f, 0.16f), Dark = new Color(0.05f, 0.04f, 0.03f);
        const float L1 = 1.06f, L2 = 1.06f, Tall = 1.95f, Low = 1.05f;
        Transform _body, _tail;
        readonly Transform[] _up = new Transform[4], _lo = new Transform[4];
        float _h = Tall, _bonkFlash;
        protected override float WalkSpeed => 0.45f;
        protected override float FollowSpeed => 0.8f;
        protected override float TurnRate => 60f;
        protected override float LookHigh => 1.0f;
        protected override float LookLow => 0.3f;
        protected override float PetRadius => 0.3f;
        protected override Vector2 VoiceGap => new Vector2(12f, 26f);

        protected override void Build()
        {
            _body = Part("Body", transform, new Vector3(0, Tall, 0));
            var mb = new MB();
            mb.Sphere(new Vector3(0, 0, -0.05f), new Vector3(0.22f, 0.22f, 0.55f), 16, Tan);
            mb.Sphere(new Vector3(0, -0.06f, 0f), new Vector3(0.17f, 0.12f, 0.45f), 12, Belly);
            mb.Build("Torso", _body, Mat);
            Head = Part("Head", _body, new Vector3(0, 0.12f, 0.6f));
            var hb = new MB();
            // the mane: a dark ruff of fur all round the head
            for (int i = 0; i < 22; i++)
            {
                float a = i / 22f * Mathf.PI * 2f;
                hb.Sphere(new Vector3(Mathf.Cos(a) * 0.17f, Mathf.Sin(a) * 0.17f, -0.07f), new Vector3(0.1f, 0.1f, 0.12f), 8, Mane * (0.85f + 0.3f * Mathf.Abs(Mathf.Sin(a * 3f))));
            }
            hb.Sphere(new Vector3(0, 0, -0.12f), new Vector3(0.2f, 0.2f, 0.12f), 10, Mane);
            hb.Sphere(Vector3.zero, new Vector3(0.14f, 0.14f, 0.15f), 14, Tan);
            hb.Sphere(new Vector3(0, -0.05f, 0.12f), new Vector3(0.08f, 0.065f, 0.08f), 12, Belly);   // muzzle
            hb.Sphere(new Vector3(0, -0.01f, 0.19f), new Vector3(0.03f, 0.02f, 0.015f), 8, Nose);
            hb.Cyl(new Vector3(0, -0.04f, 0.195f), new Vector3(0, -0.08f, 0.185f), 0.004f, 0.004f, 4, Dark, false);
            foreach (int s in new[] { -1, 1 })
            {
                // eyes that don't blink: amber, with a thin dark slit
                hb.Sphere(new Vector3(s * 0.055f, 0.04f, 0.115f), new Vector3(0.024f, 0.02f, 0.012f), 10, new Color(0.95f, 0.7f, 0.15f));
                hb.Sphere(new Vector3(s * 0.055f, 0.04f, 0.124f), new Vector3(0.005f, 0.017f, 0.005f), 6, Dark);
                hb.Sphere(new Vector3(s * 0.09f, 0.12f, -0.01f), new Vector3(0.035f, 0.035f, 0.02f), 8, Tan);   // round ears
            }
            hb.Build("Face", Head, Mat);
            for (int i = 0; i < 4; i++)
            {
                _up[i] = Part("Thigh" + i, transform, Vector3.zero); _lo[i] = Part("Shin" + i, transform, Vector3.zero);
                new MB().Cyl(Vector3.zero, new Vector3(0, -L1, 0), 0.05f, 0.035f, 10, Tan).Sphere(new Vector3(0, -L1, 0), Vector3.one * 0.042f, 8, Tan).Build("U", _up[i], Mat);
                new MB().Cyl(Vector3.zero, new Vector3(0, -L2, 0), 0.034f, 0.028f, 10, Tan).Sphere(new Vector3(0, -L2, 0.03f), new Vector3(0.055f, 0.035f, 0.07f), 10, Belly).Build("D", _lo[i], Mat);
            }
            _tail = Part("Tail", _body, new Vector3(0, 0.05f, -0.58f));
            new MB().Cyl(Vector3.zero, new Vector3(0, -0.15f, -0.45f), 0.025f, 0.015f, 6, Tan).Sphere(new Vector3(0, -0.16f, -0.48f), new Vector3(0.04f, 0.04f, 0.06f), 8, Mane).Build("T", _tail, Mat);
        }

        protected override void Voice(bool happy) { Sound(Synth.LionPurr(), happy ? 0.7f : 0.45f, Random.Range(0.85f, 1.0f), 14f); }

        protected override void Animate(float dt)
        {
            float mv = Mathf.Clamp01(Speed * 2.2f);
            Gait += dt * Speed * 3.6f;
            // how high it holds itself: right up; folded down like a spider by a doorway (or after a bonk); and, when you're
            // standing near it, slowly down until its face is level with yours
            float want = Tall;
            if (Pl != null && DistMe < 2.6f && Speed < 0.2f)
            {
                float eyeY = transform.parent.InverseTransformPoint(Pl.Head.position).y;
                want = Mathf.Clamp(eyeY - 0.15f, Low, Tall);
            }
            if (Duck > 0f && NearDoor(1.7f)) Duck = Mathf.Max(Duck, 0.6f);
            if (Duck > 0f || NearDoor(1.1f)) want = Low;
            _h = Mathf.MoveTowards(_h, want, dt * (want < _h ? 0.55f : 0.35f));
            float crouch = Mathf.InverseLerp(Tall, Low, _h);
            _body.localPosition = new Vector3(0, _h + Mathf.Abs(Mathf.Sin(Gait)) * 0.03f * mv, 0);
            _body.localRotation = Quaternion.Euler(Mathf.Sin(Gait * 2f) * 1.5f * mv, 0, Mathf.Sin(Gait) * 2f * mv);
            _tail.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 0.9f) * 12f, Mathf.Sin(Time.time * 1.4f) * 25f, 0);
            // the stare: head turned right at you
            float ly = 0f, lp = 0f;
            if (Pl != null && DistMe < 6f)
            {
                Vector3 e = transform.InverseTransformPoint(Pl.Head.position) - (_body.localPosition + new Vector3(0, 0.12f, 0.6f));
                ly = Mathf.Clamp(Mathf.Atan2(e.x, e.z) * Mathf.Rad2Deg, -70f, 70f);
                lp = Mathf.Clamp(-Mathf.Atan2(e.y, Mathf.Max(0.2f, new Vector2(e.x, e.z).magnitude)) * Mathf.Rad2Deg, -40f, 70f);
            }
            Head.localRotation = Quaternion.Slerp(Head.localRotation, Quaternion.Euler(lp, ly, 0), 1f - Mathf.Exp(-2.5f * dt));
            // the legs: two long bones each, the knees folding forward (front) and back (hind) - and out to the sides, like a
            // spider's, the lower it gets
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2; float side = i % 2 == 0 ? -1f : 1f;
                Vector3 hip = _body.localPosition + _body.localRotation * new Vector3(side * 0.13f, -0.12f, front ? 0.38f : -0.4f);
                float ph = Gait + (i == 0 || i == 3 ? 0f : Mathf.PI);
                Vector3 foot = new Vector3(hip.x * Mathf.Lerp(1.4f, 3.2f, crouch), 0f, hip.z * Mathf.Lerp(1f, 1.15f, crouch))
                             + new Vector3(0, Mathf.Max(0f, Mathf.Cos(ph)) * 0.2f * mv, Mathf.Sin(ph) * 0.32f * mv);
                Vector3 v = foot - hip; float d = Mathf.Clamp(v.magnitude, 0.05f, (L1 + L2) * 0.999f);
                Vector3 dir = v.normalized;
                if (v.magnitude > d) foot = hip + dir * d;
                float a = d * 0.5f, hk = Mathf.Sqrt(Mathf.Max(0f, L1 * L1 - a * a));
                Vector3 hint = Vector3.Lerp(new Vector3(0, 0.15f, front ? 1f : -1f), new Vector3(side, 0.9f, front ? 0.25f : -0.25f), crouch);
                Vector3 perp = (hint - dir * Vector3.Dot(hint, dir)).normalized;
                Vector3 knee = hip + dir * a + perp * hk;
                _up[i].localPosition = hip; _up[i].localRotation = Quaternion.FromToRotation(Vector3.down, knee - hip);
                _lo[i].localPosition = knee; _lo[i].localRotation = Quaternion.FromToRotation(Vector3.down, foot - knee);
            }
            // BONK: its head or back hits the top of a doorway (or the ceiling)
            if (BonkCd <= 0f && (Hits(Head.position + Head.forward * 0.05f, 0.15f) || Hits(_body.position + _body.up * 0.25f, 0.18f)))
            {
                BonkCd = 0.8f; Duck = 2.5f; Speed *= 0.3f;
                Sound(Synth.Bonk(), 0.8f, Random.Range(0.8f, 0.95f), 18f);
            }
        }
    }

    // =============================================================================================== SNAIL
    /// <summary>A snail with a stupidly long neck: a spiral shell on a slimy foot, and a neck two metres long that sways
    /// about (and bonks the doorways). It goes VERY slowly and leaves a shiny slime trail. Stroke it and it pulls its eye
    /// stalks in.</summary>
    public class SnailPet : BunkerPet
    {
        static readonly Color Body = new Color(0.56f, 0.6f, 0.5f), ShellA = new Color(0.62f, 0.36f, 0.16f), ShellB = new Color(0.88f, 0.68f, 0.42f), Dark = new Color(0.04f, 0.04f, 0.04f);
        Transform _foot, _shell, _stalkL, _stalkR;
        Wobble _neck;
        float _shy, _look, _trailD;
        Vector3 _lastPos;
        readonly List<(Transform t, float born)> _slime = new List<(Transform, float)>();
        static Material _slimeMat;
        protected override float WalkSpeed => 0.09f;
        protected override float FollowSpeed => 0.16f;
        protected override float Accel => 0.3f;
        protected override float FollowGap => 1.2f;
        protected override float TurnRate => 25f;
        protected override float TurnFirst => 360f;
        protected override float LookHigh => 0.3f;
        protected override float LookLow => 0.1f;
        protected override float LookAhead => 0.5f;
        protected override float PetRadius => 0.22f;
        protected override float Shine => 0.75f;
        protected override Vector2 VoiceGap => new Vector2(15f, 35f);

        protected override void Build()
        {
            _foot = Part("Foot", transform, new Vector3(0, 0.06f, 0));
            var fb = new MB();
            fb.Push(Vector3.zero, Quaternion.identity, new Vector3(1f, 0.55f, 1f));
            fb.Capsule(new Vector3(0, 0, -0.38f), new Vector3(0, 0.02f, 0.22f), 0.07f, 0.12f, 14, Body);
            fb.Pop();
            fb.Build("F", _foot, Mat);
            // the shell: a spiral of shrinking balls, striped (not on the foot: the foot ripples, and would drag it with it)
            _shell = Part("Shell", transform, new Vector3(0, 0.28f, -0.1f));
            var sb = new MB();
            int n = 46;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1), th = t * Mathf.PI * 2f * 2.6f;
                float k = Mathf.Exp(-0.24f * th);
                float rp = 0.15f * k, rs = 0.14f * k;
                var p = new Vector3(0.05f * t, Mathf.Sin(th) * rp, Mathf.Cos(th) * rp);
                sb.Sphere(p, new Vector3(rs * 0.9f, rs, rs), 10, (i / 3) % 2 == 0 ? ShellA : ShellB);
            }
            sb.Build("S", _shell, Mat);
            // the neck: ten long segments, up out of the front of the foot
            var segs = Chain(transform, new Vector3(0, 0.09f, 0.18f), 10, 0.2f, 0.075f, 0.045f, Body);
            _neck = new Wobble(segs) { K0 = 55f, K1 = 18f, C0 = 2.6f, C1 = 1.1f };
            Head = Part("Head", segs[segs.Length - 1], new Vector3(0, 0, 0.2f));
            var hb = new MB();
            hb.Sphere(Vector3.zero, new Vector3(0.06f, 0.055f, 0.07f), 12, Body);
            foreach (int s in new[] { -1, 1 }) hb.Cyl(new Vector3(s * 0.02f, -0.03f, 0.05f), new Vector3(s * 0.03f, -0.05f, 0.1f), 0.008f, 0.005f, 5, Body);   // the little feelers
            hb.Build("H", Head, Mat);
            _stalkL = Part("StalkL", Head, new Vector3(-0.025f, 0.04f, 0.02f)); _stalkR = Part("StalkR", Head, new Vector3(0.025f, 0.04f, 0.02f));
            foreach (var st in new[] { _stalkL, _stalkR })
            {
                st.localRotation = Quaternion.Euler(-20f, st == _stalkL ? -18f : 18f, 0);
                var mb = new MB().Cyl(Vector3.zero, new Vector3(0, 0.15f, 0), 0.009f, 0.007f, 6, Body);
                Eye(mb, new Vector3(0, 0.155f, 0.005f), 0.02f, Dark);
                mb.Build("E", st, Mat);
            }
            _lastPos = Pos;
        }

        protected override void Voice(bool happy) { Sound(Synth.SnailSquelch(), 0.4f, Random.Range(0.8f, 1.1f), 8f); }
        protected override void Petted(Hand h) { _shy = 2.5f; }

        protected override void Animate(float dt)
        {
            Gait += dt * (0.8f + Speed * 10f);
            _foot.localScale = new Vector3(1f, 1f, 1f + Mathf.Sin(Gait * 3f) * 0.04f * Mathf.Clamp01(Speed * 10f));   // the foot ripples as it slides
            _shell.localRotation = Quaternion.Euler(Mathf.Sin(Gait) * 2f, 0, Mathf.Sin(Gait * 0.7f) * 4f);
            // the neck: up, swaying; leaning over to look at you; ducked (straight out in front) after a bonk
            float rest0 = -72f, yaw = Mathf.Sin(Time.time * 0.35f) * 30f;
            if (Pl != null)
            {
                Vector3 e = transform.InverseTransformPoint(Pl.Head.position);
                bool curious = DistMe < 3f;
                _look = Mathf.MoveTowards(_look, curious ? 1f : 0f, dt * 0.5f);
                if (_look > 0f)
                {
                    rest0 = Mathf.Lerp(rest0, Mathf.Clamp(-Mathf.Atan2(e.y + 0.2f, Mathf.Max(0.3f, new Vector2(e.x, e.z).magnitude - 0.4f)) * Mathf.Rad2Deg, -75f, 20f), _look);
                    yaw = Mathf.Lerp(yaw, Mathf.Clamp(Mathf.Atan2(e.x, e.z) * Mathf.Rad2Deg, -60f, 60f), _look);
                }
            }
            if (Duck > 0f && NearDoor(1.6f)) Duck = Mathf.Max(Duck, 0.6f);
            if (Duck > 0f) rest0 = Mathf.Lerp(rest0, 10f, Mathf.Clamp01(Duck * 2f));
            _neck.Step(dt, rest0, 1.2f, 30f, yaw, AccelNow(dt), TurnRateNow(dt), 4f, Gait);
            // the head stays roughly level
            Vector3 hf = _neck.S[_neck.S.Length - 1].forward; Vector3 hfl = new Vector3(hf.x, 0, hf.z);
            if (hfl.sqrMagnitude > 0.0001f) Head.rotation = Quaternion.Slerp(Quaternion.LookRotation(hfl.normalized, Vector3.up), _neck.S[_neck.S.Length - 1].rotation, 0.2f);
            // shy: the eye stalks pull right in when you touch it, then slowly come back out
            _shy -= dt;
            float stalk = _shy > 0f ? 0.15f : Mathf.MoveTowards(_stalkL.localScale.y, 1f, dt * 0.5f);
            _stalkL.localScale = _stalkR.localScale = new Vector3(1f, stalk, 1f);
            // BONK
            if (BonkCd <= 0f && (Hits(Head.position, 0.08f) || Hits(_neck.S[_neck.S.Length - 2].position, 0.06f)))
            {
                BonkCd = 1f; Duck = 3f; _neck.Kick(150f, 120f);
                Sound(Synth.Bonk(), 0.6f, Random.Range(1.2f, 1.4f), 12f);
            }
            Trail(dt);
        }

        // a shiny slime trail behind it, fading away over a couple of minutes
        void Trail(float dt)
        {
            Vector3 p = Pos; _trailD += (p - _lastPos).magnitude; _lastPos = p;
            if (_trailD > 0.14f && transform.parent != null)
            {
                _trailD = 0f;
                Transform t;
                if (_slime.Count >= 60) { t = _slime[0].t; _slime.RemoveAt(0); }
                else
                {
                    if (_slimeMat == null) _slimeMat = Mats.Lit("snail_slime", new Color(0.78f, 0.82f, 0.74f), 0f, 0.95f);
                    t = new MB().Box(Vector3.zero, new Vector3(0.13f, 0.002f, 0.18f), Color.white, 0f).Build("Slime", transform.parent, _slimeMat).transform;
                }
                if (t == null) return;
                t.localPosition = p - Quaternion.Euler(0, Yaw, 0) * Vector3.forward * 0.3f + Vector3.up * 0.004f;
                t.localRotation = Quaternion.Euler(0, Yaw, 0);
                t.localScale = Vector3.one;
                _slime.Add((t, Time.time));
            }
            for (int i = 0; i < _slime.Count; i++)
            {
                var s = _slime[i]; if (s.t == null) continue;
                float k = Mathf.Clamp01(1f - (Time.time - s.born) / 150f);
                s.t.localScale = new Vector3(k, 1f, k);
            }
        }

        void OnDestroy() { foreach (var s in _slime) if (s.t != null) Destroy(s.t.gameObject); _slime.Clear(); }
    }

    // =============================================================================================== FERRET
    /// <summary>A very, VERY long ferret: two and a half metres of it. The body follows exactly where the head went, so it
    /// snakes round corners and through the doorways behind itself. Bounces about doing the ferret "war dance" when it's
    /// happy, and dooks.</summary>
    public class FerretPet : BunkerPet
    {
        static readonly Color Sable = new Color(0.36f, 0.25f, 0.16f), Cream = new Color(0.92f, 0.85f, 0.7f), Mask = new Color(0.16f, 0.11f, 0.08f), Pink = new Color(0.95f, 0.6f, 0.62f), Dark = new Color(0.03f, 0.02f, 0.02f);
        const int Segs = 24; const float Gap = 0.105f;
        Transform _holder;
        readonly Transform[] _seg = new Transform[Segs];
        readonly Transform[] _legs = new Transform[4];
        readonly List<Vector3> _trail = new List<Vector3>();
        float _dance;
        protected override float WalkSpeed => 0.75f;
        protected override float FollowSpeed => 1.5f;
        protected override float Accel => 2f;
        protected override float FollowGap => 1.4f;
        protected override float TurnRate => 160f;
        protected override float LookHigh => 0.2f;
        protected override float LookLow => 0.08f;
        protected override float LookAhead => 0.45f;
        protected override float PetRadius => 0.2f;
        protected override Vector2 VoiceGap => new Vector2(9f, 22f);

        protected override void Build()
        {
            Head = Part("Head", transform, new Vector3(0, 0.12f, 0));
            var hb = new MB();
            hb.Push(Vector3.zero, Quaternion.identity, Vector3.one * 1.35f);   // a good-sized head on it
            hb.Sphere(Vector3.zero, new Vector3(0.06f, 0.055f, 0.07f), 12, Sable);
            hb.Sphere(new Vector3(0, -0.01f, 0.05f), new Vector3(0.045f, 0.04f, 0.05f), 10, Cream);           // pale face
            hb.Sphere(new Vector3(0, 0.012f, 0.035f), new Vector3(0.058f, 0.02f, 0.035f), 10, Mask);           // the bandit mask
            hb.Sphere(new Vector3(0, -0.008f, 0.098f), new Vector3(0.012f, 0.009f, 0.007f), 6, Pink);          // nose
            foreach (int s in new[] { -1, 1 })
            {
                Eye(hb, new Vector3(s * 0.027f, 0.016f, 0.06f), 0.011f, Dark);
                hb.Sphere(new Vector3(s * 0.045f, 0.045f, -0.01f), new Vector3(0.02f, 0.02f, 0.01f), 8, Cream);   // little round ears
                for (int w = 0; w < 2; w++) hb.Cyl(new Vector3(s * 0.02f, -0.012f - w * 0.008f, 0.09f), new Vector3(s * 0.09f, -0.005f - w * 0.02f, 0.1f), 0.0015f, 0.0008f, 4, Cream, false);
            }
            hb.Pop();
            hb.Build("Face", Head, Mat);
            _holder = new GameObject("FerretBody").transform; _holder.SetParent(transform.parent, false);
            for (int i = 0; i < Segs; i++)
            {
                bool tail = i >= Segs - 4;
                float r = tail ? Mathf.Lerp(0.05f, 0.02f, (i - (Segs - 4)) / 3f) : 0.075f;
                _seg[i] = Part("Seg" + i, _holder, Vector3.zero);
                var mb = new MB().Sphere(Vector3.zero, new Vector3(r, r * 0.92f, Gap * 0.85f), 10, tail && i == Segs - 1 ? Mask : Sable);
                if (!tail) mb.Sphere(new Vector3(0, -r * 0.45f, 0), new Vector3(r * 0.8f, r * 0.5f, Gap * 0.8f), 8, Cream * 0.9f);   // a pale belly
                mb.Build("M", _seg[i], Mat);
            }
            int[] at = { 1, 1, Segs - 6, Segs - 6 };
            for (int i = 0; i < 4; i++)
            {
                _legs[i] = Part("Leg" + i, _seg[at[i]], new Vector3(i % 2 == 0 ? -0.05f : 0.05f, -0.035f, 0));
                new MB().Cyl(Vector3.zero, new Vector3(0, -0.085f, 0), 0.02f, 0.016f, 6, Mask).Sphere(new Vector3(0, -0.09f, 0.01f), new Vector3(0.02f, 0.012f, 0.028f), 6, Mask).Build("L", _legs[i], Mat);
            }
            ResetTrail();
        }

        void ResetTrail()
        {
            _trail.Clear();
            Vector3 back = Quaternion.Euler(0, Yaw, 0) * Vector3.back;
            for (int i = 0; i <= Segs * 6; i++) _trail.Add(Pos + back * (i * Gap / 5f));
        }

        protected override void Voice(bool happy) { Sound(Synth.FerretDook(), happy ? 0.55f : 0.4f, Random.Range(0.95f, 1.15f), 9f); }
        protected override void Petted(Hand h) { _dance = 3f; }
        protected override void IdleTick(float dt) { if (Random.value < dt * 0.03f) { _dance = 2.5f; Voice(true); } }

        protected override void Animate(float dt)
        {
            if (_holder == null) return;
            _dance -= dt;
            float mv = Mathf.Clamp01(Speed * 2f);
            Gait += dt * (Speed * 14f + (_dance > 0f ? 10f : 0f));
            // the trail the body follows: where the head has been
            Vector3 hp = Pos;
            if (_trail.Count == 0 || (hp - _trail[0]).sqrMagnitude > 4f) ResetTrail();   // moved a long way at once: start again
            if ((hp - _trail[0]).sqrMagnitude > 0.0004f) _trail.Insert(0, hp);
            int keep = Segs * 12; if (_trail.Count > keep) _trail.RemoveRange(keep, _trail.Count - keep);
            float dance = Mathf.Max(0f, _dance);
            Head.localPosition = new Vector3(0, 0.12f + Mathf.Abs(Mathf.Sin(Gait * 0.5f)) * 0.06f * Mathf.Clamp01(dance), 0);
            Head.localRotation = Quaternion.Euler(Mathf.Sin(Gait * 0.5f) * 8f * Mathf.Clamp01(dance), Mathf.Sin(Time.time * 1.3f) * 10f, 0);
            // each segment: a set distance back along the trail; the war dance sends a bounce rippling down its back
            float want = Gap * 0.9f; int j = 0; float acc = 0f;
            Vector3 prev = hp + Vector3.up * 0.11f;
            for (int i = 0; i < Segs; i++)
            {
                float target = want * (i + 1);
                while (j < _trail.Count - 1)
                {
                    float seg = Vector3.Distance(_trail[j], _trail[j + 1]);
                    if (acc + seg >= target) break;
                    acc += seg; j++;
                }
                Vector3 p;
                if (j >= _trail.Count - 1) p = _trail[_trail.Count - 1];
                else { float seg = Mathf.Max(1e-4f, Vector3.Distance(_trail[j], _trail[j + 1])); p = Vector3.Lerp(_trail[j], _trail[j + 1], (target - acc) / seg); }
                float bounce = dance > 0f ? Mathf.Max(0f, Mathf.Sin(Gait * 0.5f - i * 0.45f)) * 0.08f * Mathf.Clamp01(dance) : 0f;
                p.y = 0.11f + bounce + (i >= Segs - 4 ? -0.02f * (i - Segs + 5) : 0f);
                _seg[i].localPosition = p;
                Vector3 d = prev - p;
                if (d.sqrMagnitude > 1e-6f) _seg[i].localRotation = Quaternion.LookRotation(d.normalized, Vector3.up);
                prev = p;
            }
            for (int i = 0; i < 4; i++) _legs[i].localRotation = Quaternion.Euler(Mathf.Sin(Gait + (i == 0 || i == 3 ? 0f : Mathf.PI)) * 40f * mv, 0, 0);
        }

        void OnDestroy() { if (_holder != null) Destroy(_holder.gameObject); }
    }

    // =============================================================================================== AXOLOTL
    /// <summary>A big pink axolotl (the Cutie Bundle's pet): a wide smiley face, tiny eyes, three feathery gills each side
    /// that sway as it waddles along, little legs and a long frilly tail. Blows bubbles; stroke it and it wiggles and
    /// fluffs its gills up.</summary>
    public class AxolotlPet : BunkerPet
    {
        static readonly Color Pink = new Color(1f, 0.72f, 0.8f), Belly = new Color(1f, 0.85f, 0.88f), Gill = new Color(0.95f, 0.32f, 0.5f), Dark = new Color(0.05f, 0.03f, 0.04f);
        Transform _body, _tail;
        readonly Transform[] _gills = new Transform[6];
        readonly Transform[] _legs = new Transform[4];
        float _wiggle;
        protected override float WalkSpeed => 0.28f;
        protected override float FollowSpeed => 0.5f;
        protected override float FollowGap => 1.2f;
        protected override float TurnRate => 80f;
        protected override float LookHigh => 0.3f;
        protected override float LookLow => 0.1f;
        protected override float LookAhead => 0.6f;
        protected override float PetRadius => 0.16f;
        protected override float Shine => 0.65f;
        protected override Vector2 VoiceGap => new Vector2(10f, 22f);

        protected override void Build()
        {
            transform.localScale = Vector3.one * 1.8f;   // a big one, so you can see it in VR
            _body = Part("Body", transform, new Vector3(0, 0.09f, 0));
            var mb = new MB();
            mb.Capsule(new Vector3(0, 0, -0.12f), new Vector3(0, 0.005f, 0.08f), 0.06f, 0.072f, 14, Pink);
            mb.Capsule(new Vector3(0, -0.025f, -0.1f), new Vector3(0, -0.02f, 0.07f), 0.045f, 0.055f, 10, Belly);
            mb.Build("Torso", _body, Mat);
            Head = Part("Head", _body, new Vector3(0, 0.012f, 0.14f));
            var hb = new MB();
            hb.Sphere(Vector3.zero, new Vector3(0.1f, 0.06f, 0.085f), 14, Pink);
            foreach (int s in new[] { -1, 1 }) Eye(hb, new Vector3(s * 0.062f, 0.03f, 0.05f), 0.011f, Dark);
            for (int k = -3; k <= 3; k++)   // the smile
            {
                float x = k * 0.012f;
                hb.Sphere(new Vector3(x, -0.012f + x * x * 3f, 0.083f - Mathf.Abs(x) * 0.15f), Vector3.one * 0.0035f, 4, Dark);
            }
            hb.Build("Face", Head, Mat);
            for (int i = 0; i < 6; i++)
            {
                int s = i < 3 ? -1 : 1, k = i % 3;
                _gills[i] = Part("Gill" + i, Head, new Vector3(s * 0.085f, 0.03f - k * 0.025f, -0.035f));
                _gills[i].localRotation = Quaternion.Euler(-30f + k * 25f, s * (70f + k * 10f), 0);
                var g = new MB().Cyl(Vector3.zero, new Vector3(0, 0, 0.075f - k * 0.01f), 0.007f, 0.004f, 5, Gill);
                for (int f = 0; f < 5; f++) { float z = 0.015f + f * 0.013f; g.Sphere(new Vector3(0, 0.008f, z), new Vector3(0.006f, 0.012f, 0.005f), 5, Gill * 1.05f); g.Sphere(new Vector3(0, -0.008f, z), new Vector3(0.006f, 0.012f, 0.005f), 5, Gill * 0.95f); }
                g.Build("G", _gills[i], Mat);
            }
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2; int s = i % 2 == 0 ? -1 : 1;
                _legs[i] = Part("Leg" + i, _body, new Vector3(s * 0.055f, -0.03f, front ? 0.05f : -0.09f));
                new MB().Cyl(Vector3.zero, new Vector3(s * 0.03f, -0.055f, 0.01f), 0.014f, 0.011f, 6, Pink).Sphere(new Vector3(s * 0.032f, -0.058f, 0.015f), new Vector3(0.016f, 0.006f, 0.016f), 6, Pink).Build("L", _legs[i], Mat);
            }
            _tail = Part("Tail", _body, new Vector3(0, 0, -0.17f));
            var tb = new MB();
            tb.Capsule(Vector3.zero, new Vector3(0, 0.005f, -0.2f), 0.045f, 0.012f, 10, Pink);
            tb.Sphere(new Vector3(0, 0.02f, -0.1f), new Vector3(0.006f, 0.04f, 0.14f), 8, Pink * 0.95f);   // the frilly fin along it
            tb.Build("T", _tail, Mat);
        }

        protected override void Voice(bool happy) { Sound(Synth.AxolotlBlub(), happy ? 0.55f : 0.4f, Random.Range(0.95f, 1.2f), 8f); }
        protected override void Petted(Hand h) { _wiggle = 2f; }

        protected override void Animate(float dt)
        {
            _wiggle -= dt;
            float mv = Mathf.Clamp01(Speed * 4f), happy = Mathf.Clamp01(_wiggle);
            Gait += dt * (Speed * 18f + happy * 12f + 1f);
            // the waddle: the body swings side to side, the tail the other way
            _body.localRotation = Quaternion.Euler(0, Mathf.Sin(Gait) * (10f * mv + 14f * happy), 0);
            _tail.localRotation = Quaternion.Euler(0, -Mathf.Sin(Gait - 0.6f) * (22f * mv + 25f * happy + 6f), 0);
            for (int i = 0; i < 4; i++) _legs[i].localRotation = Quaternion.Euler(Mathf.Sin(Gait + (i == 0 || i == 3 ? 0f : Mathf.PI)) * 35f * mv, 0, 0);
            // gills: a gentle sway, fluffed right up when you stroke it
            for (int i = 0; i < 6; i++)
            {
                int s = i < 3 ? -1 : 1, k = i % 3;
                _gills[i].localRotation = Quaternion.Euler(-30f + k * 25f + Mathf.Sin(Time.time * 2.2f + i) * 8f, s * (70f + k * 10f - happy * 25f), 0);
                _gills[i].localScale = Vector3.one * (1f + happy * 0.35f);
            }
            // a tiny tilt of the head towards you
            float ly = 0f; if (Pl != null && DistMe < 4f) { var e = transform.InverseTransformPoint(Pl.Head.position); ly = Mathf.Clamp(Mathf.Atan2(e.x, e.z) * Mathf.Rad2Deg, -30f, 30f); }
            Head.localRotation = Quaternion.Slerp(Head.localRotation, Quaternion.Euler(-10f * happy, ly, Mathf.Sin(Time.time * 1.1f) * 5f), 1f - Mathf.Exp(-3f * dt));
        }
    }
}

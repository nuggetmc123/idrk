using System.Collections.Generic;
using UnityEngine;

namespace Rago
{
    /// <summary>
    /// (3.78) The bunker's rooms, for the pets: the main hall, the Armory, the Armor Room, and every expansion room that's
    /// been built (Storage Room, Generator Room, Trophy Vault, Med Bay). Each room knows the doorway to the room it opens off,
    /// so a pet can walk from any room to any other: to the doorway, straight through it, and on. (The pug used to be kept
    /// in a box in the middle of the main hall.) All in the bunker map's own coordinates.
    /// </summary>
    public static class BunkerRooms
    {
        public class Room
        {
            public string name;
            public Rect area;      // the room's floor (for "which room is this point in")
            public Rect roam;      // where a pet may wander to (clear of the stands, benches and racks)
            public int parent = -1;
            public Vector3 door;   // the middle of the doorway to the parent room
            public Vector3 into;   // through that doorway, from the parent into this room
        }
        public static readonly List<Room> Rooms = new List<Room>();
        public static int Count => Rooms.Count;

        static int Add(string name, Rect area, Rect roam, int parent = -1, Vector3 door = default, Vector3 into = default)
        {
            Rooms.Add(new Room { name = name, area = area, roam = roam, parent = parent, door = door, into = into });
            return Rooms.Count - 1;
        }

        static Rect R(float x0, float z0, float x1, float z1) => Rect.MinMaxRect(x0, z0, x1, z1);

        /// <summary>Called when the bunker is built (the rooms depend on what the Foreman has built so far).</summary>
        public static void Build(Profile prof)
        {
            Rooms.Clear();
            int main = Add("Main hall", R(-8f, -6f, 8f, 6f), R(-6.5f, -4.5f, 6.5f, 4.5f));
            int armory = Add("Armory", R(-6f, 6f, 6f, 13f), R(-4f, 7.2f, 4f, 11.5f), main, new Vector3(0f, 0, 6f), Vector3.forward);
            int armor = Add("Armor Room", R(8f, -7f, 15f, 3f), R(9.2f, -6f, 13.5f, 1.3f), main, new Vector3(8f, 0, -2f), Vector3.right);
            if (BunkerJobs.Built(prof, "storage")) Add("Storage Room", R(-13f, 6f, -6f, 13f), R(-12f, 7.2f, -7.5f, 11.5f), armory, new Vector3(-6f, 0, 7.5f), Vector3.left);
            if (BunkerJobs.Built(prof, "generator")) Add("Generator Room", R(6f, 6f, 13f, 13f), R(7.2f, 7.2f, 11.8f, 11.8f), armory, new Vector3(6f, 0, 11f), Vector3.right);
            if (BunkerJobs.Built(prof, "vault")) Add("Trophy Vault", R(-1f, 13f, 6f, 20f), R(0f, 14f, 5f, 19f), armory, new Vector3(4.5f, 0, 13f), Vector3.forward);
            if (BunkerJobs.Built(prof, "medbay")) Add("Med Bay", R(8f, -13f, 15f, -7f), R(10.5f, -12f, 14f, -8f), armor, new Vector3(11.5f, 0, -7f), Vector3.back);
        }

        static Vector2 XZ(Vector3 p) => new Vector2(p.x, p.z);

        /// <summary>The room this point is in (-1: none - outside, or in a doorway's wall).</summary>
        public static int RoomOf(Vector3 p, float margin = 0f)
        {
            var q = XZ(p);
            for (int i = 0; i < Rooms.Count; i++)
            {
                var a = Rooms[i].area;
                if (q.x >= a.xMin - margin && q.x <= a.xMax + margin && q.y >= a.yMin - margin && q.y <= a.yMax + margin) return i;
            }
            return -1;
        }

        /// <summary>The room this point is in, or the nearest one.</summary>
        public static int NearestRoom(Vector3 p)
        {
            int r = RoomOf(p); if (r >= 0) return r;
            var q = XZ(p); float bd = 1e9f;
            for (int i = 0; i < Rooms.Count; i++)
            {
                var a = Rooms[i].area;
                float dx = Mathf.Max(a.xMin - q.x, 0f, q.x - a.xMax), dz = Mathf.Max(a.yMin - q.y, 0f, q.y - a.yMax);
                float d = dx * dx + dz * dz;
                if (d < bd) { bd = d; r = i; }
            }
            return r;
        }

        public static bool Inside(Vector3 p, float margin = 0f) => RoomOf(p, margin) >= 0;

        /// <summary>Somewhere to wander to: the main hall half the time, any other room the rest.</summary>
        public static Vector3 RandomSpot()
        {
            if (Rooms.Count == 0) return Vector3.zero;
            int i = Rooms.Count == 1 || Random.value < 0.5f ? 0 : Random.Range(1, Rooms.Count);
            var r = Rooms[i].roam;
            return new Vector3(Random.Range(r.xMin, r.xMax), 0, Random.Range(r.yMin, r.yMax));
        }

        /// <summary>Where to head next on the way from `from` to `to`: `to` itself in the same room, otherwise the near
        /// side of the next doorway, then (once lined up with it) straight through to its far side.</summary>
        public static Vector3 NextHop(Vector3 from, Vector3 to)
        {
            if (Rooms.Count == 0) return to;
            int cur = NearestRoom(from), tgt = NearestRoom(to);
            if (cur < 0 || tgt < 0 || cur == tgt) return to;
            // the rooms above each one, up to the main hall
            var up = new List<int>(); for (int r = cur; r >= 0; r = Rooms[r].parent) up.Add(r);
            var down = new List<int>(); for (int r = tgt; r >= 0; r = Rooms[r].parent) down.Add(r);
            int meet = up.Find(r => down.Contains(r));
            Vector3 door, dir;
            if (cur != meet) { door = Rooms[cur].door; dir = -Rooms[cur].into; }   // out of this room, towards the hall
            else
            {
                int child = down[Mathf.Max(0, down.IndexOf(meet) - 1)];             // in towards the target
                door = Rooms[child].door; dir = Rooms[child].into;
            }
            Vector3 d = from - door; d.y = 0;
            float s = Vector3.Dot(d, dir), side = (d - dir * s).magnitude;
            if (side < 0.6f && s > -1.0f) return door + dir * 1.0f;   // lined up: straight through
            return door - dir * 0.9f;                                   // get in front of the doorway first
        }
    }

    /// <summary>
    /// (3.78) A PET GIRAFFE (the owner gives one from the owner panel - she moves in the next time you're in your bunker).
    /// She wanders every room of the bunker and comes over to see you. Her neck is a chain of springy segments, so it
    /// wobbles with every step, stop and turn - and she's too tall for the doorways: her head BONKS the top of the door,
    /// the neck flops about, and she ducks under. Come close and she lowers her head to look at you; stroke it and she hums.
    /// </summary>
    public class Giraffe : MonoBehaviour
    {
        const int Segs = 7;
        const float SegLen = 0.2f;
        static readonly Color Cream = new Color(0.96f, 0.86f, 0.6f), Patch = new Color(0.62f, 0.35f, 0.12f), Hoof = new Color(0.18f, 0.13f, 0.1f), Mane = new Color(0.45f, 0.25f, 0.1f);

        Transform _body, _head, _tail;
        readonly Transform[] _legs = new Transform[4];
        readonly Transform[] _seg = new Transform[Segs];
        readonly float[] _a = new float[Segs], _va = new float[Segs], _b = new float[Segs], _vb = new float[Segs];   // each neck joint: pitch / yaw off its rest, and how fast it's swinging
        float _yaw, _speed, _lastSpeed, _lastYaw, _gait, _modeT, _duck, _bonkCd, _humT = 5f, _happy, _look;
        Vector3 _target;
        enum Mode { Idle, Walk, Follow }
        Mode _mode = Mode.Idle;

        /// <summary>The giraffe in the bunker right now (null: none).</summary>
        public static Giraffe I { get; private set; }
        void OnDestroy() { if (I == this) I = null; }

        public static Giraffe Create(Transform parent, Vector3 at)
        {
            if (I != null && I.transform.parent == parent) return I;   // she's already here
            var go = new GameObject("Giraffe");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            var g = go.AddComponent<Giraffe>();
            I = g;
            g._yaw = Random.Range(0f, 360f);
            g.Build(Mats.Lit("giraffe", Color.white, 0f, 0.3f, Mats.Fabric, Mats.FabricN, 0.3f, 0f));
            g._modeT = 3f;
            return g;
        }

        // ------------------------------------------------------------------ the model
        void Build(Material mat)
        {
            _body = new GameObject("Body").transform; _body.SetParent(transform, false); _body.localPosition = new Vector3(0, 1.55f, 0);
            var mb = new MB();
            mb.Sphere(new Vector3(0, 0, 0.05f), new Vector3(0.36f, 0.34f, 0.62f), 16, Cream);          // the body, higher at the shoulders
            mb.Sphere(new Vector3(0, 0.08f, 0.35f), new Vector3(0.32f, 0.33f, 0.3f), 14, Cream);
            // her patches: flattened brown blobs just proud of the coat
            var rng = new System.Random(7);
            for (int i = 0; i < 26; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, z = (float)rng.NextDouble() * 1.0f - 0.45f;
                float rx = 0.355f * Mathf.Cos(a), ry = 0.335f * Mathf.Sin(a);
                if (ry < -0.24f) continue;   // not underneath
                var p = new Vector3(rx, ry, z * 0.95f);
                mb.Sphere(p * 0.985f, new Vector3(0.075f, 0.075f, 0.09f) * (0.8f + (float)rng.NextDouble() * 0.5f), 7, Patch);
            }
            mb.Build("Torso", _body, mat);
            // legs: long and thin, knobbly knees, dark hooves (front ones a little longer: the back slopes down)
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2; int side = i % 2 == 0 ? -1 : 1;
                _legs[i] = new GameObject("Leg" + i).transform; _legs[i].SetParent(_body, false);
                _legs[i].localPosition = new Vector3(side * 0.17f, -0.2f, front ? 0.38f : -0.36f);
                float len = 1.35f;
                new MB().Cyl(Vector3.zero, new Vector3(0, -len * 0.55f, 0), 0.07f, 0.05f, 10, Cream)
                        .Sphere(new Vector3(0, -len * 0.55f, 0), Vector3.one * 0.06f, 8, Cream)
                        .Cyl(new Vector3(0, -len * 0.55f, 0), new Vector3(0, -len + 0.06f, 0), 0.045f, 0.04f, 10, Cream)
                        .Cyl(new Vector3(0, -len + 0.06f, 0), new Vector3(0, -len, 0), 0.05f, 0.055f, 10, Hoof)
                        .Sphere(new Vector3(0, -len * 0.25f, 0.03f), new Vector3(0.05f, 0.07f, 0.03f), 6, Patch)
                        .Build("L", _legs[i], mat);
            }
            // tail with a dark tuft
            _tail = new GameObject("Tail").transform; _tail.SetParent(_body, false); _tail.localPosition = new Vector3(0, 0.1f, -0.6f);
            new MB().Cyl(Vector3.zero, new Vector3(0, -0.5f, -0.05f), 0.02f, 0.015f, 6, Cream).Sphere(new Vector3(0, -0.55f, -0.06f), new Vector3(0.05f, 0.09f, 0.05f), 8, Hoof).Build("T", _tail, mat);
            // the neck: a chain of segments, each one a child of the one before, so a swing at the bottom whips the top
            Transform parent = _body;
            for (int i = 0; i < Segs; i++)
            {
                var s = new GameObject("Neck" + i).transform; s.SetParent(parent, false);
                s.localPosition = i == 0 ? new Vector3(0, 0.22f, 0.5f) : new Vector3(0, 0, SegLen);
                float r0 = Mathf.Lerp(0.13f, 0.065f, i / (float)Segs), r1 = Mathf.Lerp(0.13f, 0.065f, (i + 1) / (float)Segs);
                var nb = new MB().Cyl(Vector3.zero, new Vector3(0, 0, SegLen + 0.02f), r0, r1, 12, Cream);
                nb.Sphere(new Vector3(r0 * 0.7f, 0, SegLen * 0.5f), new Vector3(0.05f, 0.055f, 0.06f), 6, Patch);
                nb.Sphere(new Vector3(-r0 * 0.7f, 0.02f, SegLen * 0.3f), new Vector3(0.05f, 0.05f, 0.06f), 6, Patch);
                nb.Box(new Vector3(0, r0 * 0.95f, SegLen * 0.5f), new Vector3(0.025f, 0.05f, SegLen + 0.02f), Mane, 0.01f);   // the short mane down the back of the neck
                nb.Build("N", s, mat);
                _seg[i] = s; parent = s;
            }
            // the head: long face, ossicones (the little horns), ears, big dark eyes, a soft muzzle
            _head = new GameObject("Head").transform; _head.SetParent(_seg[Segs - 1], false); _head.localPosition = new Vector3(0, 0, SegLen);
            var hb = new MB();
            hb.Sphere(new Vector3(0, 0.02f, 0.06f), new Vector3(0.1f, 0.11f, 0.15f), 12, Cream);
            hb.Sphere(new Vector3(0, -0.03f, 0.2f), new Vector3(0.075f, 0.07f, 0.11f), 12, Cream * 0.92f);     // muzzle
            foreach (int sd in new[] { -1, 1 })
            {
                hb.Cyl(new Vector3(sd * 0.04f, 0.1f, 0.02f), new Vector3(sd * 0.045f, 0.2f, 0f), 0.017f, 0.014f, 8, Cream);   // ossicones
                hb.Sphere(new Vector3(sd * 0.045f, 0.21f, 0f), Vector3.one * 0.028f, 8, Hoof);
                hb.Box(new Vector3(sd * 0.1f, 0.08f, -0.02f), new Vector3(0.09f, 0.03f, 0.05f), Cream, 0.012f, 1, Quaternion.Euler(0, 0, sd * -25f));   // ears
                hb.Sphere(new Vector3(sd * 0.085f, 0.05f, 0.1f), Vector3.one * 0.026f, 8, new Color(0.05f, 0.03f, 0.02f));   // eyes
                hb.Sphere(new Vector3(sd * 0.093f, 0.058f, 0.115f), Vector3.one * 0.007f, 5, Color.white);
                hb.Sphere(new Vector3(sd * 0.03f, -0.02f, 0.3f), new Vector3(0.012f, 0.008f, 0.006f), 5, Hoof);              // nostrils
            }
            hb.Sphere(new Vector3(0, 0.1f, 0.12f), new Vector3(0.04f, 0.03f, 0.05f), 6, Patch);
            hb.Build("Face", _head, mat);
        }

        // ------------------------------------------------------------------ behaviour
        Vector3 Pos { get => transform.localPosition; set => transform.localPosition = value; }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            var pl = RagoGame.I != null ? RagoGame.I.Player : null;
            Vector3 me = pl != null ? transform.parent.InverseTransformPoint(pl.transform.position) : Pos + Vector3.forward * 20f; me.y = 0;
            Vector3 flat = Pos; flat.y = 0;
            float distMe = Vector3.Distance(flat, me);
            _modeT -= dt; _duck -= dt; _bonkCd -= dt; _happy = Mathf.MoveTowards(_happy, 0f, dt * 0.3f);
            switch (_mode)
            {
                case Mode.Walk:
                    Steer(_target, 0.8f, dt);
                    if (Vector3.Distance(flat, _target) < 0.4f || _modeT <= 0f) { _mode = Mode.Idle; _modeT = Random.Range(3f, 8f); }
                    break;
                case Mode.Follow:
                    if (distMe > 2.4f) Steer(me + (flat - me).normalized * 2f, distMe > 5f ? 1.3f : 0.8f, dt); else { _speed = Mathf.MoveTowards(_speed, 0, dt * 1.5f); Face(me, dt, 60f); }
                    if (_modeT <= 0f || distMe > 14f) Next(distMe);
                    break;
                default:
                    _speed = Mathf.MoveTowards(_speed, 0, dt * 1.5f);
                    if (distMe < 6f) Face(me, dt, 40f);
                    if (_modeT <= 0f) Next(distMe);
                    break;
            }
            if (pl != null) { Pet(pl.HandL); Pet(pl.HandR); }
            // a low hum now and then (giraffes really do hum)
            if ((_humT -= dt) <= 0f) { _humT = Random.Range(9f, 20f); if (_head != null) Sfx.Play(Synth.GiraffeHum(), _head.position, 0.45f, Random.Range(0.9f, 1.1f), 1f, 12f); }
            Animate(dt, pl);
        }

        void Next(float distMe)
        {
            if (distMe < 9f && Random.value < 0.35f) { _mode = Mode.Follow; _modeT = Random.Range(10f, 25f); return; }
            _target = BunkerRooms.Count > 0 ? BunkerRooms.RandomSpot() : new Vector3(Random.Range(-6f, 6f), 0, Random.Range(-4f, 4f));
            _mode = Mode.Walk; _modeT = 30f;
        }

        void Steer(Vector3 to, float speed, float dt)
        {
            Vector3 p = Pos, hop = BunkerRooms.NextHop(p, to);
            Vector3 d = hop - new Vector3(p.x, 0, p.z); d.y = 0;
            if (d.magnitude < 0.05f) { _speed = Mathf.MoveTowards(_speed, 0, dt * 2f); return; }
            Face(hop, dt, 70f);
            Vector3 fwd = Quaternion.Euler(0, _yaw, 0) * Vector3.forward;
            // facing well away from where she's going: turn on the spot first (a giraffe doesn't walk sideways)
            float off = Vector3.Angle(fwd, d);
            _speed = Mathf.MoveTowards(_speed, off > 50f ? 0.15f : speed, dt * 1.2f);
            // walls and furniture: chest-high and knee-high looks ahead
            Vector3 wp = transform.parent.TransformPoint(p + Vector3.up * 1.2f), wk = transform.parent.TransformPoint(p + Vector3.up * 0.5f);
            Vector3 wf = transform.parent.TransformDirection(fwd);
            if (Physics.Raycast(wp, wf, 1.0f, Ballistics.WallMask, QueryTriggerInteraction.Ignore) || Physics.Raycast(wk, wf, 0.9f, Ballistics.WallMask, QueryTriggerInteraction.Ignore))
            {
                _yaw += 60f * dt; _speed *= 0.6f;
                if (_mode == Mode.Walk) _modeT = Mathf.Min(_modeT, 2f);
                return;
            }
            Vector3 np = p + fwd * _speed * dt;
            if (BunkerRooms.Count > 0 && !BunkerRooms.Inside(np, 0.05f)) { _yaw += 80f * dt; return; }   // never out of the bunker
            Pos = np;
        }

        /// <summary>Is her body or her head within this far of a doorway?</summary>
        bool NearDoor(float r)
        {
            Vector3 p = Pos; p.y = 0;
            Vector3 h = _head != null ? transform.parent.InverseTransformPoint(_head.position) : p; h.y = 0;
            foreach (var room in BunkerRooms.Rooms)
            {
                if (room.parent < 0) continue;
                Vector3 d = room.door; d.y = 0;
                if ((p - d).sqrMagnitude < r * r || (h - d).sqrMagnitude < r * r) return true;
            }
            return false;
        }

        void Face(Vector3 to, float dt, float rate)
        {
            Vector3 d = to - Pos; d.y = 0;
            if (d.sqrMagnitude < 0.0004f) return;
            _yaw = Mathf.MoveTowardsAngle(_yaw, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, dt * rate);
        }

        void Pet(Hand h)
        {
            if (h == null || h.Held != null || _head == null) return;
            if (Vector3.Distance(h.TrackedPosition, _head.position) > 0.25f && Vector3.Distance(h.TrackedPosition, _seg[Segs - 2].position) > 0.2f) return;
            if (h.Velocity.magnitude < 0.12f) return;
            if (_happy < 0.2f) Sfx.Play(Synth.GiraffeHum(), _head.position, 0.55f, 1.15f, 1f, 10f);
            _happy = 1f;
            h.Haptic(0.12f, 0.03f);
            for (int i = Segs / 2; i < Segs; i++) _vb[i] += Random.Range(-30f, 30f) * Time.deltaTime * 3f;   // a happy little sway
            if (_mode == Mode.Walk) { _mode = Mode.Idle; _modeT = 4f; }
        }

        // ------------------------------------------------------------------ the wobbly neck
        void Animate(float dt, PlayerRig pl)
        {
            transform.localRotation = Quaternion.Euler(0, _yaw, 0);
            _gait += dt * _speed * 4.2f;
            float bob = Mathf.Abs(Mathf.Sin(_gait)) * 0.035f * Mathf.Clamp01(_speed * 2f);
            _body.localPosition = new Vector3(0, 1.55f + bob, 0);
            _body.localRotation = Quaternion.Euler(-6f + Mathf.Sin(_gait * 2f) * 1.5f * Mathf.Clamp01(_speed), 0, Mathf.Sin(_gait) * 2f * Mathf.Clamp01(_speed));
            for (int i = 0; i < 4; i++)
            {
                float swing = Mathf.Sin(_gait + (i == 0 || i == 3 ? 0 : Mathf.PI)) * 24f * Mathf.Clamp01(_speed * 1.5f);   // the pace: both legs on a side together
                if (i == 1 || i == 3) swing = Mathf.Sin(_gait + (i == 3 ? 0 : Mathf.PI) + Mathf.PI) * 24f * Mathf.Clamp01(_speed * 1.5f);
                _legs[i].localRotation = Quaternion.Euler(swing, 0, 0);
            }
            _tail.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 1.3f) * 8f, Mathf.Sin(Time.time * 2.1f) * 20f, 0);

            // what the neck wants: up and a little forward - or, ducking under a doorway, straight out in front;
            // or, with you close, bent down to look you in the eye
            float restUp = -62f;              // segment 0's pitch (negative = up)
            float wantYaw = 0f;
            if (pl != null && _duck <= 0f)
            {
                Vector3 eye = transform.parent.InverseTransformPoint(pl.Head.position);
                Vector3 baseP = transform.parent.InverseTransformPoint(_seg[0].position);
                Vector3 toEye = eye - baseP; float flatD = new Vector2(toEye.x, toEye.z).magnitude;
                bool curious = flatD < 3.2f && _speed < 0.3f;
                _look = Mathf.MoveTowards(_look, curious ? 1f : 0f, dt * 0.8f);
                if (_look > 0f)
                {
                    float wantPitch = -Mathf.Atan2(toEye.y + 0.1f, Mathf.Max(0.3f, flatD - 0.5f)) * Mathf.Rad2Deg;   // aim the neck at your face
                    restUp = Mathf.Lerp(restUp, Mathf.Clamp(wantPitch, -62f, 25f), _look);
                    Vector3 local = Quaternion.Inverse(Quaternion.Euler(0, _yaw, 0)) * toEye;
                    wantYaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -50f, 50f) * _look;
                }
            }
            // once she's bonked a doorway she stays ducked until she's through it (not just for a moment)
            if (_duck > 0f && NearDoor(1.9f)) _duck = Mathf.Max(_duck, 0.6f);
            if (_duck > 0f) restUp = Mathf.Lerp(restUp, 8f, Mathf.Clamp01(_duck * 2f));   // ducked: the neck straight out in front, under the doorway

            // what shakes it: speeding up / slowing down (the neck lags behind, then swings through), turning, every step
            float accel = (_speed - _lastSpeed) / Mathf.Max(dt, 1e-4f); _lastSpeed = _speed;
            float turn = Mathf.DeltaAngle(_lastYaw, _yaw) / Mathf.Max(dt, 1e-4f); _lastYaw = _yaw;
            for (int i = 0; i < Segs; i++)
            {
                float up = i == 0 ? restUp : (i == Segs - 1 ? 4f : 1.5f);   // the curve of the neck
                float yawRest = wantYaw / Segs;
                float k = Mathf.Lerp(70f, 28f, i / (float)(Segs - 1)), c = Mathf.Lerp(3.2f, 1.6f, i / (float)(Segs - 1));   // very wobbly: soft springs, little damping
                float drive = accel * 2.2f * (1f + i * 0.4f) + Mathf.Sin(_gait * 2f + i * 0.5f) * 30f * Mathf.Clamp01(_speed);
                float yawDrive = -turn * 0.25f * (1f + i * 0.3f);
                _va[i] += (-k * (_a[i] - up) - c * _va[i] + drive) * dt;
                _vb[i] += (-k * (_b[i] - yawRest) - c * _vb[i] + yawDrive) * dt;
                _a[i] += _va[i] * dt; _b[i] += _vb[i] * dt;
                _a[i] = Mathf.Clamp(_a[i], -80f, 70f); _b[i] = Mathf.Clamp(_b[i], -45f, 45f);
                _seg[i].localRotation = Quaternion.Euler(_a[i], _b[i], 0);
            }
            // the head stays roughly level (pointing where the neck goes, but nose not up in the air)
            Vector3 hf = _seg[Segs - 1].forward; Vector3 hfl = new Vector3(hf.x, 0, hf.z);
            if (hfl.sqrMagnitude < 0.0001f) hfl = transform.forward;
            var level = Quaternion.LookRotation(hfl.normalized, Vector3.up) * Quaternion.Euler(18f, 0, 0);
            _head.rotation = Quaternion.Slerp(level, _seg[Segs - 1].rotation, 0.25f);

            // BONK: the head (or the top of the neck) runs into a door frame, the ceiling or a wall
            if (_bonkCd <= 0f)
            {
                bool hit = Physics.CheckSphere(_head.position + _head.forward * 0.08f, 0.16f, Ballistics.WallMask, QueryTriggerInteraction.Ignore)
                        || Physics.CheckSphere(_seg[Segs - 2].position, 0.1f, Ballistics.WallMask, QueryTriggerInteraction.Ignore);
                if (hit)
                {
                    _bonkCd = 0.7f; _duck = 2.2f;
                    Sfx.Play(Synth.Bonk(), _head.position, 0.8f, Random.Range(0.9f, 1.1f), 1.5f, 18f);
                    // the neck whips back and flops about
                    for (int i = 0; i < Segs; i++) { _va[i] += Random.Range(160f, 260f) * (0.4f + i * 0.15f); _vb[i] += Random.Range(-140f, 140f) * (0.3f + i * 0.12f); }
                    _speed *= 0.3f;
                }
            }
        }
    }
}

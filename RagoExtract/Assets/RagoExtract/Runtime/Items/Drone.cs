using System.Collections.Generic;
using UnityEngine;

namespace Rago
{
    /// <summary>
    /// (3.84) GRENADE DRONE. A small quadcopter you load with a grenade and fly by remote.
    /// LOAD: let go of a frag, flashbang or impact grenade (pin still in) under the drone - it clips into the bay.
    /// Holding the drone, B / Y (desktop F) pops the grenade back out.
    /// FLY: hold it and pull the TRIGGER - it leaves your hand and you're flying it, watching its camera on a screen above
    /// your left hand. Left stick flies it (forward / back / sideways), right stick is up / down and turn. You stand still
    /// while you fly. TRIGGER on an empty hand drops the grenade (it goes off where it lands). B / Y on an empty hand lands it.
    /// Desktop: W A S D fly, Space up, Shift down, mouse turns, click drops, F lands.
    /// CRASH: hit something hard (or fly into someone) with a grenade loaded and it goes off right there. Without one the
    /// drone just breaks. It can be shot down (a loaded one blows up). 150 s of battery, about 170 m of signal.
    /// Multiplayer: everyone sees it fly (Msg.Drone); a hit on someone else's drone is sent to its pilot (Msg.DroneHit).
    /// </summary>
    public class DroneItem : Item, IBreakable
    {
        public const string Id = "drone";
        public const float MaxSpeed = 9f, ClimbSpeed = 3.5f, TurnRate = 95f, Battery = 150f, Range = 170f, CrashSpeed = 6f;

        public static readonly List<DroneItem> Drones = new List<DroneItem>();
        /// <summary>The drone the local player is flying (null = not flying one). PlayerRig stops walking / turning while set.</summary>
        public static DroneItem Piloted;
        public static bool Piloting => Piloted != null;

        string _payload = "";        // the grenade in the bay ("" = empty)
        Transform _frame, _bayNade;
        readonly List<Transform> _props = new List<Transform>();
        bool _flying, _landing, _launching, _dead, _remote;
        float _yaw, _battery, _launchT, _hp = 45f, _noiseT, _sendT, _heardT, _propSpin;
        Vector2 _move; float _climb, _turn;
        float _deskYaw;
        Vector3 _netPos, _netVel; Quaternion _netRot = Quaternion.identity;
        AudioSource _buzz;
        Camera _cam; RenderTexture _rt; Transform _screen; TextMesh _hud; Material _screenMat;

        /// <summary>Flying or coming down (here, or someone else's copy following its pilot): not something to pick up.</summary>
        public bool Busy => _flying || _remote;
        /// <summary>Desktop: the way you were facing when you launched it (your view stays put while the mouse turns the drone).</summary>
        public float LockedYaw => _deskYaw;
        public string Payload => _payload;

        // ------------------------------------------------------------------------------------------------ model
        public static DroneItem Create(SimpleDef d, ItemData data, Vector3 pos, Quaternion rot)
        {
            var go = new GameObject(d.name);
            go.transform.SetPositionAndRotation(pos, rot);
            var dr = go.AddComponent<DroneItem>();
            dr.def = d;
            dr.Build();
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0, 0.01f, 0); col.size = new Vector3(0.36f, 0.09f, 0.36f);
            dr.localBounds = new Bounds(col.center, col.size);
            go.AddComponent<SurfaceTag>().surface = Synth.Surface.Metal;
            dr.SetupPhysics(0.9f);
            dr.Load(data);
            return dr;
        }

        static Transform Part(PrimitiveType t, Transform parent, Vector3 pos, Vector3 scale, Material m, Quaternion? rot = null)
        {
            var g = GameObject.CreatePrimitive(t);
            var c = g.GetComponent<Collider>(); if (c != null) Destroy(c);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos; g.transform.localScale = scale; g.transform.localRotation = rot ?? Quaternion.identity;
            g.GetComponent<MeshRenderer>().sharedMaterial = m;
            return g.transform;
        }

        void Build()
        {
            var body = Mats.Lit("drone_body", new Color(0.16f, 0.17f, 0.18f), 0.3f, 0.45f, Mats.Noise, null, 0.3f, 0.2f);
            var arm = Mats.Lit("drone_arm", new Color(0.08f, 0.08f, 0.09f), 0.1f, 0.3f);
            var motor = Mats.Lit("drone_motor", new Color(0.55f, 0.56f, 0.6f), 0.9f, 0.6f, Mats.Metal);
            var prop = Mats.Lit("drone_prop", new Color(0.85f, 0.4f, 0.1f), 0f, 0.4f);
            var lens = Mats.Lit("drone_lens", new Color(0.02f, 0.02f, 0.03f), 0.2f, 0.95f);
            _frame = new GameObject("Frame").transform; _frame.SetParent(transform, false);
            Part(PrimitiveType.Cube, _frame, new Vector3(0, 0.01f, 0), new Vector3(0.11f, 0.045f, 0.17f), body);       // main body
            Part(PrimitiveType.Cube, _frame, new Vector3(0, 0.04f, -0.02f), new Vector3(0.07f, 0.02f, 0.09f), arm);    // battery on top
            for (int i = 0; i < 4; i++)
            {
                float a = 45f + i * 90f;
                var q = Quaternion.Euler(0, a, 0);
                Vector3 tip = q * new Vector3(0, 0, 0.17f);
                Part(PrimitiveType.Cube, _frame, tip * 0.5f + new Vector3(0, 0.012f, 0), new Vector3(0.022f, 0.014f, 0.19f), arm, q);
                Part(PrimitiveType.Cylinder, _frame, tip + new Vector3(0, 0.02f, 0), new Vector3(0.04f, 0.018f, 0.04f), motor);
                var p = new GameObject("Prop" + i).transform; p.SetParent(_frame, false); p.localPosition = tip + new Vector3(0, 0.042f, 0);
                Part(PrimitiveType.Cube, p, Vector3.zero, new Vector3(0.15f, 0.003f, 0.018f), prop);
                Part(PrimitiveType.Cube, p, Vector3.zero, new Vector3(0.018f, 0.003f, 0.15f), prop);
                _props.Add(p);
            }
            // camera on the nose, tipped down a little (you see what's under you as well as ahead)
            Part(PrimitiveType.Cube, _frame, new Vector3(0, 0.005f, 0.095f), new Vector3(0.045f, 0.04f, 0.03f), arm);
            Part(PrimitiveType.Sphere, _frame, new Vector3(0, 0.005f, 0.11f), new Vector3(0.026f, 0.026f, 0.012f), lens);
            // lights: green at the front, red at the back (so you can tell which way it's facing from the ground)
            Part(PrimitiveType.Sphere, _frame, new Vector3(0.04f, 0.03f, 0.085f), Vector3.one * 0.012f, Mats.Unlit("drone_led_g", new Color(0.3f, 1f, 0.4f)));
            Part(PrimitiveType.Sphere, _frame, new Vector3(-0.04f, 0.03f, -0.085f), Vector3.one * 0.012f, Mats.Unlit("drone_led_r", new Color(1f, 0.2f, 0.15f)));
            // the grenade bay: two rails under the body
            Part(PrimitiveType.Cube, _frame, new Vector3(0.035f, -0.025f, 0), new Vector3(0.008f, 0.03f, 0.09f), arm);
            Part(PrimitiveType.Cube, _frame, new Vector3(-0.035f, -0.025f, 0), new Vector3(0.008f, 0.03f, 0.09f), arm);
        }

        /// <summary>Show (or hide) the grenade hanging in the bay.</summary>
        void ShowPayload()
        {
            if (_bayNade != null) { Destroy(_bayNade.gameObject); _bayNade = null; }
            if (string.IsNullOrEmpty(_payload) || _frame == null) return;
            var gd = Db.Get(_payload) as SimpleDef;
            var m = Mats.Lit("drone_nade_" + _payload, gd != null ? gd.color : new Color(0.3f, 0.34f, 0.22f), 0.2f, 0.35f);
            _bayNade = Part(PrimitiveType.Capsule, _frame, new Vector3(0, -0.045f, 0), new Vector3(0.055f, 0.04f, 0.055f), m);
        }

        public Vector3 BayPoint => transform.TransformPoint(new Vector3(0, -0.05f, 0));

        public override ItemData Save() { var d = base.Save(); d.contents = _payload ?? ""; d.cam = camAtt != null; return d; }
        public override void Load(ItemData d)
        {
            _payload = d != null && !string.IsNullOrEmpty(d.contents) && Db.Get(d.contents) is SimpleDef sd && sd.kind == ItemKind.Throwable ? d.contents : "";
            ShowPayload();
            if (d != null && d.cam && camAtt == null && ItemFactory.Spawn("cc_cam", transform.position, transform.rotation) is CamItem ci) ci.MountOnDrone(this);
        }

        // ------------------------------------------------------------------------------------------------ (3.84) the camera
        /// <summary>A CAMERA clipped under the nose (let go of one next to the drone). It records while you fly.</summary>
        public CamItem camAtt;
        public Transform CamMount => _frame != null ? _frame : transform;
        public bool Broken => _dead;
        bool _autoRec;   // the flight started the recording (so landing ends it)

        /// <summary>Launching with a camera on: start recording, unless it already is.</summary>
        void CamOnLaunch(PlayerRig pl)
        {
            _autoRec = false;
            if (camAtt == null || CreatorCamRecorder.Active) return;
            camAtt.ToggleRec(pl, true);
            _autoRec = camAtt.Rec;
        }

        /// <summary>Landed: a recording the flight started ends here (one you started by hand keeps going).</summary>
        void CamOnLand(PlayerRig pl)
        {
            if (_autoRec && camAtt != null && camAtt.Rec && CreatorCamRecorder.Active && pl != null) camAtt.ToggleRec(pl, true);
            _autoRec = false;
        }

        /// <summary>Wrecked: the camera falls off, and if it was filming the video ends and is saved.</summary>
        void CamOnCrash()
        {
            _autoRec = false;
            if (camAtt == null) return;
            var c = camAtt;
            var pl = RagoGame.I != null ? RagoGame.I.Player : null;
            if (c.Rec && CreatorCamRecorder.Active && pl != null) c.ToggleRec(pl, true);
            c.DropOffDrone();
            if (c.rb != null) c.rb.SetVel(Random.insideUnitSphere * 1.5f + Vector3.up * 2f);
        }
        public override string Label => def.name + (string.IsNullOrEmpty(_payload) ? "  (empty)" : "  (" + (Db.Get(_payload)?.name ?? _payload) + ")");
        public override int Value => base.Value + (string.IsNullOrEmpty(_payload) ? 0 : (Db.Get(_payload)?.price ?? 0));

        protected override void Awake() { base.Awake(); Drones.Add(this); }

        protected override void OnDestroy()
        {
            Drones.Remove(this);
            if (Piloted == this) { Piloted = null; RagoGame.I?.Player?.Toast(_dead ? "Drone lost" : "Drone gone"); }
            DropView();
            base.OnDestroy();
        }

        // ------------------------------------------------------------------------------------------------ loading
        /// <summary>A grenade let go of near a drone's bay: it clips in (pin still in, bay empty, drone on the ground or in
        /// a hand). Called from Grenade.TryAttach.</summary>
        public static bool TryLoad(Grenade g)
        {
            if (g == null || g.def == null) return false;
            DroneItem best = null; float bd = 0.16f * 0.16f;
            foreach (var d in Drones)
            {
                if (d == null || d._dead || d.Busy || !string.IsNullOrEmpty(d._payload)) continue;
                float dd = (d.BayPoint - g.transform.position).sqrMagnitude;
                if (dd < bd) { bd = dd; best = d; }
            }
            if (best == null) return false;
            best._payload = g.def.id;
            best.ShowPayload();
            Sfx.Play(Synth.MagIn(), best.transform.position, 0.6f, 1.3f, 0.5f, 8f);
            RagoGame.I?.Player?.Toast(g.def.name + " loaded - hold the drone and pull the trigger to fly it");
            if (best.netId != 0 && NetGame.Live) NetGame.I.DroneState(best, false);   // a drone on the ground: everyone sees it loaded
            g.Consumed = true;
            Destroy(g.gameObject);
            return true;
        }

        void Eject()
        {
            if (string.IsNullOrEmpty(_payload)) return;
            var it = ItemFactory.Spawn(new ItemData(_payload), BayPoint + Vector3.down * 0.06f, transform.rotation);
            _payload = ""; ShowPayload();
            if (it != null) { Compat.IgnoreAll(it.gameObject, gameObject); if (it.rb != null) { it.rb.isKinematic = false; it.SetCollidersTrigger(false); } }
            Sfx.Play(Synth.MagOut(), transform.position, 0.6f, 1.2f, 0.5f, 8f);
        }

        // ------------------------------------------------------------------------------------------------ in your hand
        public override bool CanGrab(Hand h) => !Busy && !_dead;

        public override void HeldUpdate(Hand h, HandInput input)
        {
            if (input.SecondaryDown) { Eject(); h.Haptic(0.3f, 0.05f); return; }
            if (input.TriggerDown) Launch(h);
        }

        void Launch(Hand h)
        {
            var pl = RagoGame.I != null ? RagoGame.I.Player : null;
            if (pl == null) return;
            if (RagoGame.I.SafeZone) { pl.Toast("Safe zone - no drones here"); Sfx.UI(Synth.UiError(), 0.3f); return; }
            if (Piloting) { pl.Toast("You're already flying a drone"); return; }
            if (secondaryHand != null) secondaryHand.ForceRelease(true);
            _launching = true;
            try { h.ForceRelease(); } finally { _launching = false; }
            if (primaryHand != null || slot != null) return;   // didn't leave the hand after all
            _flying = true; _landing = false; _dead = false;
            _yaw = pl.Head.eulerAngles.y;
            _battery = Battery; _launchT = Time.time;
            rb.isKinematic = false; SetCollidersTrigger(false);
            rb.useGravity = false; rb.freezeRotation = true;
            rb.SetVel(Vector3.up * 1.5f);
            rb.MoveRotation(Quaternion.Euler(0, _yaw, 0));
            Piloted = this;
            _deskYaw = Desktop.Yaw;
            MakeView();
            CamOnLaunch(pl);
            Sfx.Play(Synth.Beep(), transform.position, 0.4f, 1.5f, 0.5f, 6f);
            pl.Toast((_autoRec ? "REC - recording from the drone's camera.  " : "") + (XRInputs.VR
                ? "FLYING: left stick moves, right stick up/down + turn. Empty hand TRIGGER drops the grenade, B / Y lands"
                : "FLYING: W A S D move, Space up, Shift down, mouse turns. Click drops the grenade, F lands"));
        }

        public override void OnRelease(Hand h, Vector3 vel, Vector3 angVel)
        {
            if (_launching && h == primaryHand)
            {
                // launched: out of your hand and just in front of you (not into a holster or a bag)
                primaryHand = null;
                var pl = RagoGame.I.Player;
                Vector3 f = pl.Head.forward; f.y = 0; f = f.sqrMagnitude > 0.01f ? f.normalized : Vector3.forward;
                transform.position = h.Anchor.position + f * 0.3f + Vector3.up * 0.1f;
                transform.rotation = Quaternion.Euler(0, pl.Head.eulerAngles.y, 0);
                Drop(Vector3.zero, Vector3.zero);
                return;
            }
            base.OnRelease(h, vel, angVel);
        }

        // ------------------------------------------------------------------------------------------------ flying
        public override void AnyUpdate()
        {
            SpinProps();
            Buzz();
            if (_remote) { RemoteTick(); return; }
            if (!_flying) return;
            var pl = RagoGame.I != null ? RagoGame.I.Player : null;
            _battery -= Time.deltaTime;
            if (Time.time > _noiseT) { _noiseT = Time.time + 1f; Noise.Emit(transform.position, 20f, 0); }   // raiders hear it buzzing
            if (Piloted == this)
            {
                if (pl == null || pl.Dead) { StopPiloting("Signal lost"); }
                else
                {
                    ReadInput(pl);
                    float dist = Vector3.Distance(pl.Head.position, transform.position);
                    if (_battery <= 0f) StopPiloting("Battery flat - landing");
                    else if (dist > Range) StopPiloting("Out of range - landing");
                }
            }
            if (Piloted != this) { _move = Vector2.zero; _climb = 0f; _turn = 0f; _landing = true; }
            if (_landing && Time.time - _launchT > 0.5f && (Grounded() || _battery < -40f)) Land();
            if (netId != 0 && NetGame.Live && Time.time > _sendT) { _sendT = Time.time + 1f / 15f; NetGame.I.DroneState(this, true); }
        }

        void ReadInput(PlayerRig pl)
        {
            bool drop, stop;
            if (XRInputs.VR)
            {
                _move = XRInputs.Left.Stick; if (_move.magnitude < 0.15f) _move = Vector2.zero;
                var r = XRInputs.Right.Stick;
                _climb = Mathf.Abs(r.y) > 0.2f ? r.y : 0f;
                _turn = Mathf.Abs(r.x) > 0.2f ? r.x : 0f;
                drop = (pl.HandR.Held == null && XRInputs.Right.TriggerDown) || (pl.HandL.Held == null && XRInputs.Left.TriggerDown);
                stop = (pl.HandR.Held == null && XRInputs.Right.SecondaryDown) || (pl.HandL.Held == null && XRInputs.Left.SecondaryDown);
            }
            else
            {
                _move = Desktop.Move;
                _climb = (KeyHeld(KeyCode.Space) ? 1f : 0f) - (KeyHeld(KeyCode.LeftShift) ? 1f : 0f);
                // the mouse turns the drone, not you (PlayerRig holds your own view at LockedYaw while you fly)
                float mx = 0f;
                try { if (Cursor.lockState == CursorLockMode.Locked) mx = Input.GetAxisRaw("Mouse X") * 2.2f; } catch { }
                _yaw += mx; _turn = 0f;
                drop = Desktop.Click && pl.HandR.Held == null;
                stop = Desktop.Interact;
            }
            if (Time.time - _launchT < 0.4f) drop = stop = false;   // the trigger press that launched it isn't a drop
            if (drop) DropGrenade();
            if (stop) StopPiloting("Landing");
        }

        static bool KeyHeld(KeyCode k) { try { return Input.GetKey(k); } catch { return false; } }

        protected override void FixedUpdate()
        {
            if (!_flying || _remote || rb == null || rb.isKinematic) { if (!_remote) base.FixedUpdate(); return; }
            float dt = Time.fixedDeltaTime;
            _yaw += _turn * TurnRate * dt;
            var q = Quaternion.Euler(0, _yaw, 0);
            Vector3 want = _landing ? Vector3.down * 1.8f : (q * new Vector3(_move.x, 0, _move.y)) * MaxSpeed + Vector3.up * (_climb * ClimbSpeed);
            Vector3 v = Vector3.MoveTowards(rb.Vel(), want, 14f * dt);
            rb.SetVel(v);
            rb.angularVelocity = Vector3.zero;
            rb.MoveRotation(q);
        }

        bool Grounded() => Physics.Raycast(transform.position + Vector3.up * 0.05f, Vector3.down, 0.14f, Ballistics.WallMask, QueryTriggerInteraction.Ignore);

        void StopPiloting(string why)
        {
            if (Piloted == this) { Piloted = null; RagoGame.I?.Player?.Toast(why); }
            _landing = true;
            DropView();
        }

        void Land()
        {
            _flying = false; _landing = false;
            if (Piloted == this) Piloted = null;
            DropView();
            CamOnLand(RagoGame.I != null ? RagoGame.I.Player : null);
            rb.useGravity = true; rb.freezeRotation = false;
            if (netId != 0 && NetGame.Live) NetGame.I.DroneState(this, false);
        }

        /// <summary>Drop the grenade: it falls from the bay already armed and goes off where it lands.</summary>
        void DropGrenade()
        {
            if (string.IsNullOrEmpty(_payload)) { RagoGame.I?.Player?.Toast("No grenade loaded"); Sfx.UI(Synth.UiError(), 0.3f); return; }
            if (RagoGame.I != null && RagoGame.I.SafeZone) return;
            var it = ItemFactory.Spawn(new ItemData(_payload), BayPoint + Vector3.down * 0.08f, Random.rotation);
            _payload = ""; ShowPayload();
            if (netId != 0 && NetGame.Live) NetGame.I.DroneState(this, true);
            if (it is Grenade g)
            {
                Compat.IgnoreAll(g.gameObject, gameObject);
                if (g.rb != null) { g.rb.isKinematic = false; g.SetCollidersTrigger(false); g.rb.SetVel(rb.Vel()); }
                g.ArmDropped();
            }
            Sfx.Play(Synth.MagOut(), transform.position, 0.7f, 0.8f, 1f, 12f);
        }

        void OnCollisionEnter(Collision c)
        {
            if (!_flying || _remote || _dead || Time.time - _launchT < 0.6f) return;
            float sp = c.relativeVelocity.magnitude;
            bool person = c.collider != null && (c.collider.GetComponentInParent<HitZone>() != null || c.collider.GetComponentInParent<Npc>() != null || c.collider.GetComponentInParent<RemotePlayer>() != null);
            if (sp > CrashSpeed || (person && sp > 2.5f && !string.IsNullOrEmpty(_payload))) { Crash(); return; }
            if (sp > 1.5f) Sfx.Play(Synth.Impact(Synth.Surface.Metal, Random.Range(0, 3)), transform.position, 0.4f, 1.4f, 1f, 15f);
        }

        /// <summary>Wrecked (a hard hit, shot down, caught in a blast). With a grenade loaded it goes off right here.</summary>
        void Crash()
        {
            if (_dead) return;
            _dead = true;
            Vector3 p = transform.position;
            string nade = _payload; _payload = "";
            if (Piloted == this) { Piloted = null; RagoGame.I?.Player?.Toast(string.IsNullOrEmpty(nade) ? "Drone crashed" : "BOOM - drone down"); }
            DropView();
            CamOnCrash();
            try { Fx.Impact(p, Vector3.up, Vector3.down, Synth.Surface.Metal, null, 2f); Sfx.Play(Synth.Impact(Synth.Surface.Metal, 0), p, 1f, 0.7f, 2f, 30f); } catch { }
            try { if (!string.IsNullOrEmpty(nade) && !(RagoGame.I != null && RagoGame.I.SafeZone)) Blast.Detonate(p, nade == "flash", 0, true); }
            finally { Consumed = true; if (primaryHand != null) primaryHand.ForceRelease(true); if (slot != null) slot.Release(this); Destroy(gameObject); }
        }

        /// <summary>Bullets (IBreakable): here, or reported to the pilot when it's someone else's drone in the air.</summary>
        public void Damage(float d, Vector3 p)
        {
            if (_dead || Held || slot != null) return;
            try { Fx.Impact(p, (p - transform.position).normalized, Vector3.down, Synth.Surface.Metal, transform, 0.6f); } catch { }
            if (_remote) { if (netId != 0 && NetGame.Live) NetGame.I.DroneHit(netId, d); return; }
            _hp -= d;
            if (_hp <= 0f) Crash();
        }

        /// <summary>Another player shot our drone (Msg.DroneHit).</summary>
        public void NetHit(float d) { if (_flying && !_remote) { _hp -= d; if (_hp <= 0f) Crash(); } }

        /// <summary>A grenade went off (every machine runs this): drones close to it are wrecked. Only a drone flying here
        /// blows its own grenade (one blast, from its pilot); others on the ground just break, the same on every machine.</summary>
        public static void Blasted(Vector3 p, bool flash)
        {
            if (flash || Drones.Count == 0) return;
            foreach (var d in new List<DroneItem>(Drones))
            {
                if (d == null || d._dead || d._remote || d.Held || d.slot != null) continue;
                if ((d.transform.position - p).sqrMagnitude > 5.5f * 5.5f) continue;
                if (d._flying) d.Crash();
                else { d._dead = true; d.CamOnCrash(); d.Consumed = true; Destroy(d.gameObject); }
            }
        }

        // ------------------------------------------------------------------------------------------------ the camera screen
        void MakeView()
        {
            if (_cam != null) return;
            _rt = new RenderTexture(512, 288, 16) { name = "DroneRT" };
            _rt.Create();
            _cam = new GameObject("DroneCam").AddComponent<Camera>();
            _cam.transform.SetParent(_frame != null ? _frame : transform, false);
            _cam.transform.localPosition = new Vector3(0, 0.005f, 0.12f);
            _cam.transform.localRotation = Quaternion.Euler(28f, 0, 0);
            _cam.targetTexture = _rt; _cam.stereoTargetEye = StereoTargetEyeMask.None;
            _cam.nearClipPlane = 0.05f; _cam.farClipPlane = 300f; _cam.fieldOfView = 70f; _cam.depth = -50f;
            _cam.allowHDR = false; _cam.allowMSAA = false;
            int mask = ~0; if (Layers.Hands >= 0) mask &= ~(1 << Layers.Hands);
            _cam.cullingMask = mask;
            var main = Camera.main;
            if (main != null) { _cam.clearFlags = main.clearFlags; _cam.backgroundColor = main.backgroundColor; }
            var sg = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var sc = sg.GetComponent<Collider>(); if (sc != null) Destroy(sc);
            sg.name = "DroneScreen";
            _screen = sg.transform;
            _screenMat = Mats.UnlitTexture(_rt);
            sg.GetComponent<MeshRenderer>().sharedMaterial = _screenMat;
            var frame = Part(PrimitiveType.Cube, _screen, new Vector3(0, 0, 0.004f), new Vector3(1.04f, 1.08f, 0.005f), Mats.Lit("drone_screen_frame", new Color(0.06f, 0.06f, 0.07f), 0f, 0.3f));
            _hud = UI.Text(_screen, "", new Vector3(-0.48f, 0.46f, -0.002f), 0.035f, new Color(0.6f, 1f, 0.6f), TextAnchor.UpperLeft, FontStyle.Bold);
            _hud.richText = true;
            _hud.transform.localScale = new Vector3(_hud.transform.localScale.x, _hud.transform.localScale.y * 16f / 9f, 1f);   // the quad is squashed to 16:9: keep the letters square
            var cross = UI.Text(_screen, "+", new Vector3(0, 0, -0.002f), 0.06f, new Color(1f, 1f, 1f, 0.6f));
            cross.transform.localScale = new Vector3(cross.transform.localScale.x, cross.transform.localScale.y * 16f / 9f, 1f);
        }

        void DropView()
        {
            if (_cam != null) { Destroy(_cam.gameObject); _cam = null; }
            if (_screen != null) { Destroy(_screen.gameObject); _screen = null; _hud = null; }
            if (_screenMat != null) { Destroy(_screenMat); _screenMat = null; }
            if (_rt != null) { _rt.Release(); Destroy(_rt); _rt = null; }
        }

        void LateUpdate()
        {
            if (_screen == null) return;
            var pl = RagoGame.I != null ? RagoGame.I.Player : null;
            if (pl == null || Piloted != this) { DropView(); return; }
            Vector3 head = pl.Head.position, at; float w;
            if (XRInputs.VR) { at = pl.HandL.Anchor.position + Vector3.up * 0.14f; w = 0.3f; }
            else { at = head + pl.Head.forward * 0.55f - pl.Head.up * 0.04f; w = 0.62f; }
            _screen.position = at;
            _screen.rotation = Quaternion.LookRotation(at - head, pl.Head.up);
            _screen.localScale = new Vector3(w, w * 9f / 16f, 1f);
            if (_hud != null)
            {
                float dist = Vector3.Distance(head, transform.position);
                string n = string.IsNullOrEmpty(_payload) ? "<color=#FF8866>NO GRENADE</color>" : (Db.Get(_payload)?.name ?? _payload).ToUpper();
                _hud.text = "BATTERY " + Mathf.Max(0, Mathf.CeilToInt(_battery / Battery * 100f)) + "%   " + Mathf.RoundToInt(dist) + " m"
                          + (dist > Range * 0.85f ? "  <color=#FF5544>WEAK SIGNAL</color>" : "") + "\n" + n;
            }
        }

        // ------------------------------------------------------------------------------------------------ looks and sound
        void SpinProps()
        {
            bool on = Busy && !(_remote && !_netOn);
            _propSpin = Mathf.MoveTowards(_propSpin, on ? 2200f : 0f, Time.deltaTime * 3000f);
            if (_propSpin > 1f) foreach (var p in _props) if (p != null) p.Rotate(0, _propSpin * Time.deltaTime, 0, Space.Self);
            if (_frame != null && rb != null)
            {
                // lean into the way it's flying
                Vector3 lv = transform.InverseTransformDirection(_remote ? _netVel : rb.Vel());
                var tilt = Busy ? Quaternion.Euler(Mathf.Clamp(lv.z * 2.2f, -20f, 20f), 0, Mathf.Clamp(-lv.x * 2.2f, -20f, 20f)) : Quaternion.identity;
                _frame.localRotation = Quaternion.Slerp(_frame.localRotation, tilt, Time.deltaTime * 6f);
            }
        }

        static AudioClip _buzzClip;
        static AudioClip BuzzClip()
        {
            if (_buzzClip != null) return _buzzClip;
            const int sr = 22050;
            var d = new float[sr];
            var rng = new System.Random(7);
            float lp = 0f;
            for (int i = 0; i < sr; i++)
            {
                float t = i / (float)sr;
                // four rotors, a little out of step with each other (whole cycles per second, so it loops cleanly)
                float s = 0f;
                foreach (int f in new[] { 196, 203, 211, 217 }) { float ph = t * f % 1f; s += (ph * 2f - 1f) * 0.18f; }
                lp += ((float)rng.NextDouble() * 2f - 1f - lp) * 0.08f;
                d[i] = s * 0.8f + lp * 0.6f;
            }
            _buzzClip = AudioClip.Create("drone_buzz", sr, 1, sr, false);
            _buzzClip.SetData(d, 0);
            return _buzzClip;
        }

        void Buzz()
        {
            bool on = _propSpin > 200f;
            if (_buzz == null)
            {
                if (!on) return;
                _buzz = gameObject.AddComponent<AudioSource>();
                _buzz.clip = BuzzClip(); _buzz.loop = true; _buzz.spatialBlend = 1f; _buzz.minDistance = 1.5f; _buzz.maxDistance = 45f;
                _buzz.rolloffMode = AudioRolloffMode.Linear; _buzz.volume = 0f;
            }
            float speed = rb != null ? (_remote ? _netVel.magnitude : rb.Vel().magnitude) : 0f;
            _buzz.volume = Mathf.MoveTowards(_buzz.volume, on ? 0.35f * Sfx.Effects : 0f, Time.deltaTime);
            _buzz.pitch = 0.9f + Mathf.Clamp01(speed / MaxSpeed) * 0.35f + (_climb > 0 ? 0.08f : 0f);
            if (_buzz.volume > 0.001f && !_buzz.isPlaying) _buzz.Play(); else if (_buzz.volume <= 0.001f && _buzz.isPlaying) _buzz.Stop();
        }

        // ------------------------------------------------------------------------------------------------ network
        /// <summary>Flags for Msg.Drone: 1 rotors on, 2 grenade loaded.</summary>
        public byte NetFlags => (byte)((_flying ? 1 : 0) | (string.IsNullOrEmpty(_payload) ? 0 : 2));
        public Vector3 NetVelocity => rb != null ? rb.Vel() : Vector3.zero;

        bool _netOn;
        /// <summary>Someone else's drone (Msg.Drone): follow its pilot's copy.</summary>
        public void NetState(Vector3 pos, Quaternion rot, Vector3 vel, byte flags, string payload)
        {
            if (_flying || Held || slot != null || _dead) return;   // ours, or in someone's hand here
            if (payload != _payload) { _payload = payload; ShowPayload(); }
            _netPos = pos; _netRot = rot; _netVel = vel; _heardT = Time.time;
            _netOn = (flags & 1) != 0;
            if (_netOn)
            {
                if (!_remote) { _remote = true; rb.isKinematic = true; SetCollidersTrigger(false); transform.SetPositionAndRotation(pos, rot); }
            }
            else if (_remote)
            {
                // landed: a normal item again, right where its pilot's copy came down
                _remote = false;
                transform.SetPositionAndRotation(pos, rot);
                rb.isKinematic = false; rb.SetVel(Vector3.zero);
            }
        }

        void RemoteTick()
        {
            float dt = Time.deltaTime;
            _netPos += _netVel * dt;   // carry on between updates
            transform.position = Vector3.Lerp(transform.position, _netPos, 1f - Mathf.Exp(-12f * dt));
            transform.rotation = Quaternion.Slerp(transform.rotation, _netRot, 1f - Mathf.Exp(-12f * dt));
            if (Time.time - _heardT > 4f) { _remote = false; _netOn = false; rb.isKinematic = false; }   // its pilot went quiet: it drops
        }
    }
}

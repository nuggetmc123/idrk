using System.Collections.Generic;
using UnityEngine;

namespace Rago
{
    /// <summary>
    /// Body-mounted gear, Ghost-of-Tabor style:
    ///  - front of the chest: primary long gun on a sling, muzzle down to the left (no backpack needed)
    ///  - behind lower back: secondary long gun
    ///  - right hip: pistol holster
    ///  - left hip / right chest: utility pouches (meds, keys, sights, valuables)
    ///  - front of both hips: magazine pouches (pull a fresh mag for the gun in your other hand from your ammo reserve)
    ///  - over left shoulder: backpack (pull it off to open it)
    ///  - head / chest: helmet and vest. No armour at the start: find it in raids, bring it to your
    ///    head or chest and let go to wear it; grab the top of your head / your collar to take it off.
    /// </summary>
    public class Gear : MonoBehaviour
    {
        PlayerRig _p;
        public Transform Root;
        public Slot Primary, Secondary, Pistol, Util1, Util2, PackSlot, TabletSlot;
        public Backpack Pack;
        public ArmorDef Helmet, Vest;
        public System.Action OnGearChanged;
        public int[] Ammo = new int[System.Enum.GetValues(typeof(Caliber)).Length];
        /// <summary>What the next mag you pull from your pouch is loaded with (switch with B / Y on an empty magwell, or T).</summary>
        public AmmoType NextAmmo = AmmoType.Standard;
        public int[] ApAmmo = new int[System.Enum.GetValues(typeof(Caliber)).Length], IncAmmo = new int[System.Enum.GetValues(typeof(Caliber)).Length];
        /// <summary>The reserve a type of round comes out of.</summary>
        public int[] Reserve(AmmoType t) => t == AmmoType.AP ? ApAmmo : t == AmmoType.Incendiary ? IncAmmo : Ammo;
        float _yaw, _magHintT;

        public void Init(PlayerRig p)
        {
            _p = p;
            Root = new GameObject("GearRoot").transform;
            DontDestroyOnLoad(Root.gameObject);
            // front sling: the rifle hangs across your stomach, muzzle down to the left, top of the gun facing out
            // low on the stomach and nearly flat, so even a long stock stays below your chest - never up by your face
            Primary = MakeSlot("FrontSling", new Vector3(0f, -0.56f, 0.27f), Quaternion.LookRotation(new Vector3(-0.86f, -0.5f, 0f), Vector3.forward), it => it is Gun g && g.g.TwoHanded, 0.3f, 0f);
            // second long gun (rifle / shotgun) slung diagonally across your back, flat against it: stock up behind
            // your right shoulder, muzzle down by your left hip. Reach over your right shoulder (or anywhere along it).
            Secondary = MakeSlot("BackSling", new Vector3(0f, -0.42f, -0.15f), Quaternion.LookRotation(new Vector3(-0.55f, -0.83f, 0f), Vector3.back), it => it is Gun g && g.g.TwoHanded, 0.3f, 0f);
            Pistol = MakeSlot("Holster", new Vector3(0.22f, -0.66f, 0.04f), Quaternion.Euler(90, 0, 0) * Quaternion.Euler(0, 0, 0), it => it is Gun g && !g.g.TwoHanded, 0.16f, 0f);
            Util1 = MakeSlot("PouchL", new Vector3(-0.22f, -0.64f, 0.04f), Quaternion.identity, it => !(it is Gun) && !(it is Backpack) && !(it is ArmorItem), 0.13f, 0.11f);
            Util2 = MakeSlot("PouchChest", new Vector3(0.15f, -0.36f, 0.17f), Quaternion.identity, it => !(it is Gun) && !(it is Backpack) && !(it is ArmorItem), 0.11f, 0.09f);
            PackSlot = MakeSlot("PackSlot", new Vector3(-0.16f, -0.32f, -0.2f), Quaternion.identity, it => it is Backpack, 0.3f, 0.02f);
            int bodyLayer = Layers.LocalBody > 0 ? Layers.LocalBody : 0;
            // (3.84) the MAP pouch on the left of your chest: your map tablet slides into it, screen in. Let go of the tablet
            // there to put it away; grab it to take it out (holding it shows the raid map)
            TabletSlot = MakeSlot("MapPouch", new Vector3(-0.17f, -0.4f, 0.17f), Quaternion.identity, it => it is TabletItem, 0.13f, 0.17f);
            var mp = new MB();
            mp.Box(new Vector3(0, -0.05f, 0.013f), new Vector3(0.17f, 0.08f, 0.012f), new Color(0.2f, 0.22f, 0.16f), 0.004f);    // the pocket's front
            mp.Box(new Vector3(0, -0.02f, -0.008f), new Vector3(0.17f, 0.14f, 0.006f), new Color(0.16f, 0.17f, 0.13f), 0.003f);  // its back, against your chest
            var mpv = mp.Build("MapPouchMesh", TabletSlot.transform, Mats.Lit("pouch", Color.white, 0f, 0.2f, Mats.Fabric, Mats.FabricN, 0.4f, 0f));
            mpv.layer = bodyLayer;
            var mpl = UI.Text(mpv.transform, "MAP", new Vector3(0, -0.006f, 0.02f), 0.016f, new Color(0.45f, 0.95f, 0.55f), TextAnchor.MiddleCenter, FontStyle.Bold);
            mpl.transform.localRotation = Quaternion.Euler(70, 0, 0);
            mpl.gameObject.layer = bodyLayer;
            // pistol holster on the right hip: polymer shell, retention hood and a thigh strap
            var hb = new MB(2);
            hb.Sub(0).Box(new Vector3(0, -0.05f, 0.03f), new Vector3(0.05f, 0.19f, 0.13f), new Color(0.12f, 0.12f, 0.11f), 0.012f, 2);
            hb.Sub(0).Box(new Vector3(0, 0.055f, 0.035f), new Vector3(0.056f, 0.04f, 0.11f), new Color(0.09f, 0.09f, 0.085f), 0.008f);   // hood
            hb.Sub(1).Box(new Vector3(-0.01f, -0.1f, 0.0f), new Vector3(0.012f, 0.035f, 0.2f), new Color(0.2f, 0.22f, 0.16f), 0.004f);      // thigh strap
            hb.Sub(1).Box(new Vector3(-0.01f, 0.1f, 0.03f), new Vector3(0.012f, 0.05f, 0.06f), new Color(0.2f, 0.22f, 0.16f), 0.004f);       // belt loop
            var hv = hb.Build("HolsterMesh", Pistol.transform, Mats.Polymer, Mats.Lit("pouch", Color.white, 0f, 0.2f, Mats.Fabric, Mats.FabricN, 0.4f, 0f));
            hv.transform.localRotation = Quaternion.Inverse(Pistol.transform.localRotation);
            hv.layer = bodyLayer;
            // front sling: a strap from the right shoulder down to the left hip, and a padded front holster plate with a clip
            var sl = new MB(2);
            Vector3 sa = new Vector3(0.19f, -0.3f, 0.05f), sbp = new Vector3(-0.22f, -0.76f, 0.16f);   // from the shoulder (behind and below your chin) to the left hip
            var sdir = sbp - sa;
            sl.Sub(0).Box((sa + sbp) * 0.5f, new Vector3(0.04f, sdir.magnitude, 0.008f), new Color(0.18f, 0.19f, 0.14f), 0.002f, 0, Quaternion.FromToRotation(Vector3.up, sdir.normalized));
            var sv = sl.Build("FrontSlingMesh", Root, Mats.Lit("pouch", Color.white, 0f, 0.2f, Mats.Fabric, Mats.FabricN, 0.4f, 0f), Mats.Polymer);
            sv.layer = bodyLayer;
            // AMMO POUCHES on the front of each hip: pull a fresh mag for the gun in your other hand, or put ammo
            // you find (boxes, mags) back in. Yellow flap + AMMO label so you can't miss them; the flap turns
            // green when what you're holding will go in, and your reserve shows when your hand is near.
            for (int k = 0; k < 2; k++)
            {
                float sx = k == 0 ? -1f : 1f;
                var pb = new MB(2);
                pb.Sub(0).Box(new Vector3(0, -0.01f, 0), new Vector3(0.11f, 0.12f, 0.05f), new Color(0.2f, 0.22f, 0.16f), 0.008f, 1);           // pouch body
                foreach (float mx in new[] { -0.026f, 0.026f }) pb.Sub(0).Box(new Vector3(mx, 0.062f, 0), new Vector3(0.036f, 0.03f, 0.024f), new Color(0.08f, 0.08f, 0.08f), 0.003f); // mag tops
                var pv = pb.Build(sx < 0 ? "AmmoPouchL" : "AmmoPouchR", Root, Mats.Lit("pouch", Color.white, 0f, 0.2f, Mats.Fabric, Mats.FabricN, 0.4f, 0f), Mats.Polymer);
                pv.transform.localPosition = new Vector3(sx * 0.15f, -0.62f, 0.13f);
                pv.transform.localRotation = Quaternion.Euler(0, sx * 25f, 0);
                pv.layer = Layers.LocalBody > 0 ? Layers.LocalBody : 0;
                // the flap: its own material so it can light up
                var fb = new MB();
                fb.Box(new Vector3(0, 0.035f, 0.027f), new Vector3(0.112f, 0.03f, 0.006f), Color.white, 0.002f);
                var flap = fb.Build("Flap", pv.transform, new Material(Mats.Lit("ammo_flap", Color.white, 0f, 0.4f)));
                flap.layer = pv.layer;
                _flap[k] = flap.GetComponent<MeshRenderer>().material;
                _flap[k].SetColor("_Color", FlapIdle);
                // label and readout lie on top, tilted up towards your eyes (you look down at your hip)
                var lbl = UI.Text(pv.transform, "AMMO", new Vector3(0, 0.052f, 0.021f), 0.016f, new Color(0.95f, 0.8f, 0.2f), TextAnchor.MiddleCenter, FontStyle.Bold);
                lbl.transform.localRotation = Quaternion.Euler(70, 0, 0);
                lbl.gameObject.layer = pv.layer;
                _pouchInfo[k] = UI.Text(pv.transform, "", new Vector3(0, 0.1f, 0.06f), 0.016f, Color.white, TextAnchor.LowerCenter, FontStyle.Bold);
                _pouchInfo[k].transform.localRotation = Quaternion.Euler(70, 0, 0);
                _pouchInfo[k].gameObject.layer = pv.layer;
            }
        }

        Slot MakeSlot(string name, Vector3 local, Quaternion storeRot, System.Func<Item, bool> filter, float radius, float fit)
        {
            var go = new GameObject(name);
            go.transform.SetParent(Root, false);
            go.transform.localPosition = local;
            var s = go.AddComponent<Slot>();
            s.filter = filter; s.radius = radius; s.fit = fit; s.storeRot = storeRot;
            return s;
        }

        static readonly Color FlapIdle = new Color(0.95f, 0.75f, 0.12f), FlapReady = new Color(0.25f, 0.95f, 0.35f);
        readonly Material[] _flap = new Material[2];
        readonly TextMesh[] _pouchInfo = new TextMesh[2];

        /// <summary>Is this something the ammo pouch takes (a magazine or a box of ammo)?</summary>
        static bool AmmoThing(Item it) => it is Magazine || (it != null && it.def is SimpleDef sd && sd.kind == ItemKind.Ammo);

        void TickPouches()
        {
            var pos = new[] { HipMagL, HipMagR };
            for (int k = 0; k < 2; k++)
            {
                if (_flap[k] == null) continue;
                bool ready = false, near = false;
                foreach (var h in new[] { _p.HandL, _p.HandR })
                {
                    if (h == null) continue;
                    float d = Vector3.Distance(h.transform.position, pos[k]);
                    if (d < 0.2f) near = true;
                    if (d < 0.16f && h.Held != null && !h.HeldAsSecondary && AmmoThing(h.Held)) ready = true;
                }
                _flap[k].SetColor("_Color", ready ? FlapReady : FlapIdle);
                if (_pouchInfo[k] != null) _pouchInfo[k].text = ready ? "LET GO TO STORE" : near ? ReserveText() : "";
            }
        }

        /// <summary>Your reserve for the guns you have on you, e.g. "5.45x39  120".</summary>
        string ReserveText()
        {
            var cals = new List<Caliber>();
            foreach (var s in new[] { Primary, Secondary, Pistol }) if (s != null && s.item is Gun g && !cals.Contains(g.g.cal)) cals.Add(g.g.cal);
            foreach (var h in new[] { _p.HandL, _p.HandR }) if (h != null && h.Held is Gun hg && !cals.Contains(hg.g.cal)) cals.Add(hg.g.cal);
            if (cals.Count == 0) return "AMMO POUCH";
            var sb = new System.Text.StringBuilder();
            // what the next mag is loaded with, then every calibre's reserve (with any AP / incendiary you've found)
            sb.Append("LOADING: ").Append(NextAmmo == AmmoType.AP ? "AP" : NextAmmo == AmmoType.Incendiary ? "INCENDIARY" : "STANDARD").Append('\n');
            foreach (var c in cals)
            {
                sb.Append(Db.CalName(c)).Append("  ").Append(Ammo[(int)c]);
                if (ApAmmo[(int)c] > 0) sb.Append("  AP ").Append(ApAmmo[(int)c]);
                if (IncAmmo[(int)c] > 0) sb.Append("  INC ").Append(IncAmmo[(int)c]);
                sb.Append('\n');
            }
            return sb.ToString().TrimEnd();
        }

        public void Tick()
        {
            if (_p.Dead) return;
            TickPouches();
            // gear follows the torso (head position, smoothed yaw)
            float headYaw = _p.Head.eulerAngles.y;
            if (Mathf.Abs(Mathf.DeltaAngle(_yaw, headYaw)) > 30f || _p.MoveVelocity.sqrMagnitude > 0.3f) _yaw = Mathf.MoveTowardsAngle(_yaw, headYaw, Time.deltaTime * 240f);
            // hang from the neck, not the eyes: looking down tips your eyes forward, which used to swing your belt gear
            // (pouches, slung rifle, bag) out in front of your face
            var head = _p.Head;
            Vector3 neck = head.position - head.rotation * new Vector3(0f, 0.1f, 0.09f);
            var bodyRot = Quaternion.Euler(0, _yaw, 0);
            Root.position = neck + Vector3.up * 0.1f + bodyRot * new Vector3(0f, 0f, 0.09f);   // = your eyes when you stand straight
            Root.rotation = bodyRot;
            // shoulder slots are grabbed from over the shoulder, so their store point follows head height closely
        }

        Vector3 ChestPouch => Root.TransformPoint(new Vector3(0.0f, -0.42f, 0.2f));
        Vector3 LeftShoulder => Root.TransformPoint(new Vector3(-0.18f, -0.15f, -0.08f));
        /// <summary>(3.52) Where a bag goes on: over either shoulder, or behind you on either side.</summary>
        public bool NearPackSpot(Vector3 p) => NearPackSpot(p, false);
        /// <param name="behindOnly">only the area behind you (for where the bag itself is)</param>
        public bool NearPackSpot(Vector3 p, bool behindOnly)
        {
            if (behindOnly) { Vector3 bl = Root.InverseTransformPoint(p); return Mathf.Abs(bl.x) < 0.45f && bl.y < 0.3f && bl.y > -0.8f && bl.z < -0.08f && bl.z > -0.6f; }
            if (Vector3.Distance(p, PackSlot.transform.position) < 0.35f || Vector3.Distance(p, Root.TransformPoint(new Vector3(0.16f, -0.32f, -0.2f))) < 0.35f
                || Vector3.Distance(p, LeftShoulder) < 0.25f || Vector3.Distance(p, RightShoulder) < 0.25f) return true;
            // (3.58) a much bigger area: let go anywhere over a shoulder or behind your head / back and it goes on. The small
            // spots above missed the natural swing (the hand ends up up by your ear or behind your head) and the bag fell.
            Vector3 lp = Root.InverseTransformPoint(p);   // from your eyes: x right, y up, z forward
            if (Mathf.Abs(lp.x) > 0.5f || lp.y > 0.3f || lp.y < -0.8f) return false;
            if (lp.z < -0.04f && lp.z > -0.55f) return true;   // behind your head or back
            return Mathf.Abs(lp.x) > 0.1f && lp.y < 0.15f && lp.y > -0.4f && lp.z < 0.14f;   // on top of a shoulder
        }
        Vector3 RightShoulder => Root.TransformPoint(new Vector3(0.18f, -0.15f, -0.08f));
        Vector3 BackSlingGrab => Root.TransformPoint(new Vector3(0.17f, -0.2f, -0.13f));   // behind your right shoulder

        /// <summary>Is the hand within reach of any part of this stored gun (along its length)?</summary>
        static bool NearGun(Item it, Vector3 p, float reach)
        {
            var b = it.localBounds;
            Vector3 a = it.transform.TransformPoint(b.center - Vector3.forward * b.extents.z), c = it.transform.TransformPoint(b.center + Vector3.forward * b.extents.z);
            Vector3 ac = c - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ac) / Mathf.Max(ac.sqrMagnitude, 1e-5f));
            return Vector3.Distance(p, a + ac * t) < reach;
        }

        Vector3 HeadTop => _p.Head.position + Vector3.up * 0.12f;
        Vector3 Collar => Root.TransformPoint(new Vector3(0f, -0.24f, 0.14f));
        Vector3 VestGrab { get { float yaw = _p.Head.eulerAngles.y; return _p.Head.position + Quaternion.Euler(0, yaw, 0) * new Vector3(0f, -0.32f, 0.13f); } }
        Vector3 ChestCenter => Root.TransformPoint(new Vector3(0f, -0.4f, 0.08f));

        public bool NearChestPouch(Vector3 p) => Vector3.Distance(p, ChestPouch) < 0.17f;
        // mag pouches on the front of both hips (either hand, either side) plus the chest one
        Vector3 HipMagL => Root.TransformPoint(new Vector3(-0.15f, -0.62f, 0.13f));
        Vector3 HipMagR => Root.TransformPoint(new Vector3(0.15f, -0.62f, 0.13f));
        public bool NearMagPouch(Vector3 p) => Vector3.Distance(p, HipMagL) < 0.16f || Vector3.Distance(p, HipMagR) < 0.16f;

        /// <summary>Switch what the next mag from your pouch is loaded with: STANDARD -> AP -> INCENDIARY.</summary>
        public void CycleAmmo(Hand h)
        {
            // only the rounds you actually have: for the gun in your other hand, its calibre; with no gun, any calibre
            var gun = h != null && h.Other != null ? h.Other.Held as Gun : null;
            bool Have(AmmoType t) => t == AmmoType.Standard || (gun != null ? Reserve(t)[(int)gun.g.cal] > 0 : System.Array.Exists(Reserve(t), x => x > 0));
            var next = NextAmmo;
            for (int i = 0; i < 3; i++) { next = (AmmoType)(((int)next + 1) % 3); if (Have(next)) break; }
            Sfx.Play(Synth.Grab(1), h != null ? h.transform.position : _p.transform.position, 0.4f, 1.5f, 0.5f, 5f);
            h?.Haptic(0.25f, 0.03f);
            if (next == NextAmmo && next == AmmoType.Standard) { _p.Toast("No AP or incendiary rounds - find them in raids"); return; }
            NextAmmo = next;
            string cal = gun != null ? " " + Db.CalName(gun.g.cal) + " (" + Reserve(next)[(int)gun.g.cal] + ")" : "";
            string what = next == AmmoType.AP ? "AP" + cal + " - armour-piercing, goes through walls" : next == AmmoType.Incendiary ? "INCENDIARY" + cal + " - sets them on fire" : "STANDARD" + cal;
            _p.Toast("Pouch: " + what);
        }

        // ---------------------------------------------------------------------- armour
        /// <summary>Wear an armour item released near your head (helmet) or chest (vest). Swaps out what you had on.</summary>
        public bool TryWear(ArmorItem a, Hand h)
        {
            bool helm = a.ad.slot == ArmorSlot.Helmet;
            Vector3 target = helm ? _p.Head.position + Vector3.up * 0.04f : ChestCenter;
            if (Vector3.Distance(a.transform.position, target) > (helm ? 0.3f : 0.32f)) return false;
            var old = helm ? Helmet : Vest;
            if (helm) Helmet = a.ad; else Vest = a.ad;
            if (old != null)
            {
                var o = ItemFactory.Spawn(old.id, a.transform.position, a.transform.rotation);
                if (o != null) o.Drop(Vector3.zero, Vector3.zero);
            }
            Destroy(a.gameObject);
            Sfx.Play(Synth.Zipper(), target, 0.5f, helm ? 1.3f : 0.9f, 0.5f, 6f);
            h.Haptic(0.4f, 0.1f);
            _p.Toast(a.ad.name + " on  (-" + Mathf.RoundToInt(a.ad.protection * 100) + "% " + (helm ? "head" : "chest") + " damage)");
            Changed();
            return true;
        }

        // ---- creator cam (helmet camera, right side): one button - record
        public bool CamWorn, CamRec, CamOnVest;
        /// <summary>For your body and other players: 0 none, 1 / 2 helmet (off / recording), 3 / 4 vest.</summary>
        public int CamCode => !CamWorn ? 0 : (CamOnVest ? 3 : 1) + (CamRec ? 1 : 0);
        public Vector3 CamPoint => CamOnVest ? Root.TransformPoint(new Vector3(0.1f, -0.3f, 0.2f)) : _p.Head.position + _p.Head.right * 0.13f + _p.Head.up * 0.04f;
        /// <summary>Where the recording is filmed from: your head (helmet) or your chest (vest).</summary>
        public Transform CamSource => CamOnVest && _p.Body != null && _p.Body.Rig != null ? _p.Body.Rig.chest : null;
        /// <summary>Is a hand at the camera? Anywhere up by the right side of your head (not the forehead - that's the NVG).</summary>
        public bool NearCam(Vector3 p)
        {
            if (CamOnVest) return Vector3.Distance(p, CamPoint) < 0.14f;
            if (Vector3.Distance(p, CamPoint) < 0.22f) return true;
            var l = _p.Head.InverseTransformPoint(p);
            return l.x > 0.06f && l.x < 0.32f && l.y > -0.12f && l.y < 0.22f && l.z > -0.2f && l.z < 0.2f;
        }

        public bool TryWearCam(Item cam, Hand h)
        {
            if (CamWorn) return false;
            bool atHead = Vector3.Distance(cam.transform.position, _p.Head.position) < 0.3f;
            bool atChest = Vector3.Distance(cam.transform.position, ChestCenter) < 0.3f;
            if (!atHead && !atChest) return false;
            if (atHead && Helmet == null && !(atChest && Vest != null)) { _p.Toast("The Camera clips onto a helmet or a vest - put one on first"); return false; }
            if (!atHead && Vest == null) { _p.Toast("The Camera clips onto a vest (or a helmet) - put one on first"); return false; }
            CamOnVest = !(atHead && Helmet != null);
            CamWorn = true; CamRec = CreatorCamRecorder.Active;   // put back on while it's still recording: it films from you again
            if (CamRec) CreatorCamRecorder.Retarget(_p, CamSource);
            cam.Consumed = true; Destroy(cam.gameObject);
            Sfx.Play(Synth.Zipper(), _p.Head.position, 0.45f, 1.6f, 0.5f, 6f);
            h.Haptic(0.4f, 0.1f);
            _p.Toast("Camera on your " + (CamOnVest ? "vest - reach to it (right of your chest)" : "helmet - reach to the right side of it") + " and pull the trigger to RECORD" + (XRInputs.VR ? "" : " (C)"));
            Changed();
            return true;
        }

        public Item TakeOffCam(Vector3 p, Quaternion rot)
        {
            if (!CamWorn) return null;
            bool rec = CamRec;
            CamRec = false; CamWorn = false; CamOnVest = false;
            Sfx.Play(Synth.Zipper(), p, 0.4f, 1.5f, 0.5f, 6f);
            Changed();
            var item = ItemFactory.Spawn("cc_cam", p, rot);
            // still recording: it carries on from the camera itself, wherever it goes (even if you hand it to someone) -
            // until you die
            if (rec && item != null) { CreatorCamRecorder.Retarget(_p, item.transform); if (item is CamItem ci) ci.Rec = true; }
            return item;
        }

        float _camLockT = -9f;
        public void ToggleRec() { if (CamWorn) { if (!CamRec && CreatorCamRecorder.Active) { CreatorCamRecorder.Stop(_p); _p.Toast("Recording stopped"); Changed(); return; } SetRec(!CamRec); Sfx.Play(Synth.Beep(), _p.Head.position, 0.3f, CamRec ? 1.4f : 0.9f, 0.3f, 4f); Changed(); } }
        void SetRec(bool on)
        {
            on = on && CamWorn;
            if (on == CamRec) return;
            CamRec = on;
            CreatorCamRecorder.Set(_p, on, CamSource);
            _p.Toast(on ? "REC - recording" : "Recording stopped");
        }

        // ---- night vision goggles
        public bool NvgWorn, NvgOn;
        public Vector3 NvgPoint => _p.Head.position + _p.Head.forward * 0.09f + _p.Head.up * 0.05f;

        public bool TryWearNvg(Item nvg, Hand h)
        {
            if (NvgWorn || Vector3.Distance(nvg.transform.position, _p.Head.position + Vector3.up * 0.03f) > 0.3f) return false;
            if (Helmet == null) { _p.Toast("Night vision mounts on a helmet - put a helmet on first"); return false; }
            NvgWorn = true;
            nvg.Consumed = true;
            Destroy(nvg.gameObject);
            Sfx.Play(Synth.Zipper(), _p.Head.position, 0.45f, 1.4f, 0.5f, 6f);
            h.Haptic(0.4f, 0.1f);
            _p.Toast("Night vision mounted on your helmet - reach to the front of it and pull the trigger to flip it down" + (XRInputs.VR ? "" : " (V)"));
            Changed();
            return true;
        }

        public Item TakeOffNvg(Vector3 p, Quaternion rot)
        {
            if (!NvgWorn) return null;
            NvgWorn = false; SetNvg(false);
            Sfx.Play(Synth.Zipper(), p, 0.4f, 1.3f, 0.5f, 6f);
            Changed();
            return ItemFactory.Spawn("nvg", p, rot);
        }

        public void ToggleNvg() { if (NvgWorn) { SetNvg(!NvgOn); Sfx.Play(Synth.MagIn(), _p.Head.position, 0.35f, 1.8f, 0.3f, 4f); Changed(); } }   // flips the goggles on the helmet for everyone

        public void SetNvg(bool on)
        {
            on = on && NvgWorn;
            if (on == NvgOn) return;
            NvgOn = on;
            NightVision.Set(on, _p);
        }

        /// <summary>Takes worn armour off into the hand.</summary>
        public Item TakeOff(ArmorSlot slot, Vector3 p, Quaternion rot)
        {
            var d = slot == ArmorSlot.Helmet ? Helmet : Vest;
            if (d == null) return null;
            if (slot == ArmorSlot.Helmet) Helmet = null; else Vest = null;
            var it = ItemFactory.Spawn(d.id, p, rot);
            // the goggles come off with the helmet (they're mounted on it): they drop just below it
            if (slot == ArmorSlot.Helmet && NvgWorn) { NvgWorn = false; SetNvg(false); ItemFactory.Spawn("nvg", p + Vector3.down * 0.15f, rot); }
            if (slot == ArmorSlot.Helmet && CamWorn && !CamOnVest) { SetRec(false); CamWorn = false; ItemFactory.Spawn("cc_cam", p + Vector3.down * 0.2f, rot); }
            if (slot == ArmorSlot.Vest && CamWorn && CamOnVest) { SetRec(false); CamWorn = false; CamOnVest = false; ItemFactory.Spawn("cc_cam", p + Vector3.down * 0.2f, rot); }
            Sfx.Play(Synth.Zipper(), p, 0.45f, 1.1f, 0.5f, 6f);
            Changed();
            return it;
        }

        public void Changed() { OnGearChanged?.Invoke(); }

        /// <summary>Called when a hand grips empty air near your body.</summary>
        public Item TakeFromBody(Hand h)
        {
            Vector3 p = h.Anchor.position;
            // magazine pouch
            if (NearMagPouch(p))
            {
                var gun = h.Other.Held as Gun;
                if (gun == null || h.Other.HeldAsSecondary)
                {
                    if (Time.time > _magHintT) { _magHintT = Time.time + 3f; _p.Toast("Hold a gun in your other hand to pull a mag for it"); }
                }
                else
                {
                    if (NextAmmo != AmmoType.Standard && Reserve(NextAmmo)[(int)gun.g.cal] <= 0) { _p.Toast("Out of " + (NextAmmo == AmmoType.AP ? "AP" : "incendiary") + " " + Db.CalName(gun.g.cal) + " - back to standard"); NextAmmo = AmmoType.Standard; }
                    var res = Reserve(NextAmmo);
                    int have = res[(int)gun.g.cal];
                    if (have <= 0) { _p.Toast("No " + Db.CalName(gun.g.cal) + " left"); Sfx.UI(Synth.UiError(), 0.3f); return null; }
                    int n = Mathf.Min(have, gun.g.magSize);
                    res[(int)gun.g.cal] -= n;
                    var m = Magazine.Create(gun, n, p, h.Anchor.rotation);
                    m.ammoType = NextAmmo;
                    Sfx.Play(Synth.Zipper(), p, 0.35f, 1.4f, 0.5f, 5f);
                    return m;
                }
            }
            // armour: grab the helmet anywhere on top of your head; grab the vest at your collar / upper chest.
            // Both follow your head (not the slower body turn), so they're where you reach even with your head turned.
            Vector3 hp = _p.Head.position;
            // night vision: grab it at your forehead
            if (NvgWorn && Vector3.Distance(p, NvgPoint) < 0.13f) return TakeOffNvg(p, h.Anchor.rotation);
            bool camLock = false;
            if (CamWorn && (Vector3.Distance(p, CamPoint) < 0.16f || NearCam(p)))
            {
                // (3.58) recording: it stays on your helmet / chest (reaching to press RECORD kept pulling it off)
                if (CamRec && CreatorCamRecorder.Active) { if (Time.time - _camLockT > 3f) { _camLockT = Time.time; _p.Toast("Recording - trigger on the camera to stop, then take it off"); } camLock = true; }
                else
                return TakeOffCam(p, h.Anchor.rotation);
            }   // grip anywhere on it (the controller bumps your head / chest long before it's within a few cm)
            if (!camLock && Helmet != null && (Vector3.Distance(p, HeadTop) < 0.19f || (Vector3.Distance(p, hp) < 0.18f && p.y > hp.y + 0.02f)))
                return TakeOff(ArmorSlot.Helmet, p, h.Anchor.rotation);
            if (!camLock && Vest != null && Vector3.Distance(p, VestGrab) < 0.17f) return TakeOff(ArmorSlot.Vest, p, h.Anchor.rotation);
            // the backpack comes off your shoulder with grip AND trigger together (grip alone kept snatching it by accident)
            if ((Vector3.Distance(p, LeftShoulder) < 0.2f || Vector3.Distance(p, RightShoulder) < 0.2f) && PackSlot.item != null && (!XRInputs.VR || h.Input.Trigger > 0.5f)) return PackSlot.item;   // (3.52) either shoulder
            if (Vector3.Distance(p, Primary.transform.position) < 0.22f && Primary.item != null) return Primary.item;   // front sling
            if (Secondary.item != null && (NearGun(Secondary.item, p, 0.13f) || Vector3.Distance(p, BackSlingGrab) < 0.2f)) return Secondary.item;
            return null;
        }

        public void AddAmmo(Caliber c, int n, AmmoType t = AmmoType.Standard) { Reserve(t)[(int)c] += n; _p.Toast("+" + n + " " + Db.CalName(c) + (t == AmmoType.AP ? " AP" : t == AmmoType.Incendiary ? " INCENDIARY" : "")); }

        // ---------------------------------------------------------------------- persistence
        /// <summary>(3.51) Rounds in the mags in your hands, by calibre - they come home with you when a raid ends.</summary>
        public int[] HeldMagRounds()
        {
            var a = new int[Ammo.Length];
            foreach (var hand in new[] { _p.HandL, _p.HandR })
                if (hand != null && !hand.HeldAsSecondary && hand.Held is Magazine m && (int)m.cal < a.Length) a[(int)m.cal] += m.rounds;
            return a;
        }

        public Loadout SaveLoadout()
        {
            var l = new Loadout();
            l.primary = Primary.item != null ? Primary.item.Save() : null;
            l.secondary = Secondary.item != null ? Secondary.item.Save() : null;
            l.pistol = Pistol.item != null ? Pistol.item.Save() : null;
            l.util1 = Util1.item != null ? Util1.item.Save() : null;
            l.util2 = Util2.item != null ? Util2.item.Save() : null;
            l.tablet = TabletSlot.item != null ? TabletSlot.item.Save() : null;
            bool packOnMe = Pack != null && (Pack.slot == PackSlot || Pack.primaryHand == _p.HandL || Pack.primaryHand == _p.HandR);
            l.hasPack = packOnMe;
            l.packId = packOnMe ? Pack.def.id : "";
            l.pack = packOnMe ? Pack.SaveContents() : new List<ItemData>();
            l.helmet = Helmet != null ? Helmet.id : "";
            l.nvg = NvgWorn;
            l.cam = CamWorn; l.camVest = CamWorn && CamOnVest;
            l.vest = Vest != null ? Vest.id : "";
            // items held in hands go to the best matching slot
            var ammo = (int[])Ammo.Clone();   // (3.51) a held mag's rounds go into the SAVED ammo - this used to add them to your
                                              // live reserve, so every bunker autosave (20 s) with a mag in your hand duped its rounds
            foreach (var hand in new[] { _p.HandL, _p.HandR })
            {
                if (hand.Held == null || hand.HeldAsSecondary || hand.Held is Backpack) continue;
                if (hand.Held is ArmorItem ai)
                {
                    // armour in your hand: put it on if that slot is free, otherwise into the pack
                    if (ai.ad.slot == ArmorSlot.Helmet && string.IsNullOrEmpty(l.helmet)) l.helmet = ai.ad.id;
                    else if (ai.ad.slot == ArmorSlot.Vest && string.IsNullOrEmpty(l.vest)) l.vest = ai.ad.id;
                    else l.pack.Add(hand.Held.Save());
                    continue;
                }
                var d = hand.Held.Save();
                if (hand.Held is Gun g)
                {
                    if (g.g.TwoHanded) { if (l.primary == null) l.primary = d; else if (l.secondary == null) l.secondary = d; else l.pack.Add(d); }
                    else if (l.pistol == null) l.pistol = d; else l.pack.Add(d);
                }
                else if (hand.Held is Magazine mag) ammo[(int)mag.cal] += mag.rounds;
                else if (hand.Held is TabletItem && l.tablet == null) l.tablet = d;
                else if (l.util1 == null) l.util1 = d; else if (l.util2 == null) l.util2 = d; else l.pack.Add(d);
            }
            l.ammo = ammo;
            return l;
        }

        public void ClearAll()
        {
            bool packHeld = Pack != null && (Pack.primaryHand == _p.HandL || Pack.primaryHand == _p.HandR);
            _p.HandL.ForceRelease(); _p.HandR.ForceRelease();
            foreach (var s in new[] { Primary, Secondary, Pistol, Util1, Util2, PackSlot, TabletSlot })
                if (s.item != null) { var it = s.item; s.Release(it); Destroy(it.gameObject); }
            // a bag you put down (in the stash, on the floor) stays where it is
            if (Pack != null && packHeld) Destroy(Pack.gameObject);
            Pack = null;
            Helmet = null; Vest = null;
            NvgWorn = false; SetNvg(false);
            SetRec(false); CamWorn = false;   // the camera went with the helmet (and stops recording)
            for (int i = 0; i < Ammo.Length; i++) Ammo[i] = 0;
            Changed();
        }

        public void LoadLoadout(Loadout l)
        {
            ClearAll();
            if (l == null) return;
            Put(Primary, l.primary); Put(Secondary, l.secondary); Put(Pistol, l.pistol); Put(Util1, l.util1); Put(Util2, l.util2); Put(TabletSlot, l.tablet);
            if (l.hasPack)
            {
                Pack = Backpack.Create(Root.position, Db.Get<BackpackDef>(string.IsNullOrEmpty(l.packId) ? "pack_assault" : l.packId));
                PackSlot.Store(Pack, false);
                Pack.Fill(l.pack);
            }
            Helmet = string.IsNullOrEmpty(l.helmet) ? null : Db.Get<ArmorDef>(l.helmet);
            NvgWorn = l.nvg; SetNvg(false);
            CamWorn = l.cam; CamOnVest = l.cam && l.camVest; SetRec(false);
            Vest = string.IsNullOrEmpty(l.vest) ? null : Db.Get<ArmorDef>(l.vest);
            Changed();
            if (l.ammo != null) for (int i = 0; i < Mathf.Min(Ammo.Length, l.ammo.Length); i++) Ammo[i] = l.ammo[i];
        }

        void Put(Slot s, ItemData d)
        {
            if (d == null || string.IsNullOrEmpty(d.id)) return;
            var it = ItemFactory.Spawn(d, s.transform.position, s.transform.rotation);
            if (it == null) return;
            it.transform.SetParent(null, true);
            if (s.Accepts(it)) s.Store(it, false); else Destroy(it.gameObject);
        }

        /// <summary>Everything you carry (for death drops / extraction value).</summary>
        public List<ItemData> AllCarried()
        {
            var l = SaveLoadout();
            var all = new List<ItemData>();
            foreach (var d in new[] { l.primary, l.secondary, l.pistol, l.util1, l.util2, l.tablet }) if (d != null) all.Add(d);
            if (l.hasPack && !string.IsNullOrEmpty(l.packId)) all.Add(new ItemData(l.packId) { contents = Backpack.Pack(l.pack) });
            else all.AddRange(l.pack);
            if (!string.IsNullOrEmpty(l.helmet)) all.Add(new ItemData(l.helmet));
            if (!string.IsNullOrEmpty(l.vest)) all.Add(new ItemData(l.vest));
            if (l.nvg) all.Add(new ItemData("nvg"));
            if (l.cam) all.Add(new ItemData("cc_cam"));
            return all;
        }

        // ---------------------------------------------------------------------- desktop helpers
        public void DesktopReload(Gun gun)
        {
            if (gun.Internal)
            {
                if (Reserve(NextAmmo)[(int)gun.g.cal] <= 0) NextAmmo = AmmoType.Standard;
                var res = Reserve(NextAmmo);
                int have = res[(int)gun.g.cal];
                int need = gun.g.magSize - gun.internalRounds;
                int n = Mathf.Min(have, need);
                if (n <= 0) { _p.Toast(have <= 0 ? "No ammo" : "Full"); return; }
                res[(int)gun.g.cal] -= n;
                var m = Magazine.Create(gun, n, gun.transform.position, gun.transform.rotation);
                m.ammoType = NextAmmo;
                gun.InsertMag(m);
                if (m != null && m.rounds > 0) { res[(int)gun.g.cal] += m.rounds; Object.Destroy(m.gameObject); }   // what didn't fit goes back in your pouch
                if (!gun.chambered) gun.Rack();
                return;
            }
            if (gun.mag != null) gun.EjectMag();
            if (Reserve(NextAmmo)[(int)gun.g.cal] <= 0) NextAmmo = AmmoType.Standard;
            var res2 = Reserve(NextAmmo);
            int have2 = res2[(int)gun.g.cal];
            if (have2 <= 0) { _p.Toast("No " + Db.CalName(gun.g.cal) + " left"); return; }
            int k = Mathf.Min(have2, gun.g.magSize);
            res2[(int)gun.g.cal] -= k;
            var mag = Magazine.Create(gun, k, gun.transform.position, gun.transform.rotation);
            mag.ammoType = NextAmmo;
            gun.InsertMag(mag);
            if (!gun.chambered) gun.Rack();
        }

        public void DesktopEquip(int idx)
        {
            var s = idx == 0 ? Primary : idx == 1 ? Secondary : Pistol;
            var h = _p.HandR;
            if (h.Held != null)
            {
                var cur = h.Held;
                h.ForceRelease(true);
                var dest = Slot.FindFor(cur, cur.transform.position);
                if (cur is Gun g) dest = g.g.TwoHanded ? (Primary.item == null ? Primary : Secondary.item == null ? Secondary : null) : (Pistol.item == null ? Pistol : null);
                if (dest != null) dest.Store(cur); else cur.Drop(Vector3.zero, Vector3.zero);
                if (_p.HandL.HeldAsSecondary) _p.HandL.ForceRelease();
                if (cur.slot == s) { Desktop.RightGripToggle = false; return; }
            }
            if (s.item != null) { h.Grab(s.item); Desktop.RightGripToggle = true; }
        }

        public void DesktopBackpack()
        {
            var h = _p.HandL;
            if (h.Held is Backpack bp) { h.ForceRelease(true); PackSlot.Store(bp); Desktop.LeftGripToggle = false; return; }
            if (PackSlot.item != null && h.Held == null) { h.Grab(PackSlot.item); Desktop.LeftGripToggle = true; }
        }

        /// <summary>Desktop H: wear the armour in either hand, or take off the helmet, then the vest.</summary>
        public void DesktopArmor()
        {
            foreach (var hand in new[] { _p.HandR, _p.HandL })
                if (hand.Held is ArmorItem a && !hand.HeldAsSecondary)
                {
                    hand.ForceRelease(true);
                    a.transform.position = a.ad.slot == ArmorSlot.Helmet ? _p.Head.position : ChestCenter;
                    if (!TryWear(a, hand)) a.Drop(Vector3.zero, Vector3.zero);
                    if (hand == _p.HandR) Desktop.RightGripToggle = false; else Desktop.LeftGripToggle = false;
                    return;
                }
            var free = _p.HandR.Held == null ? _p.HandR : _p.HandL.Held == null ? _p.HandL : null;
            if (free == null) { _p.Toast("Free a hand first"); return; }
            var it = Helmet != null ? TakeOff(ArmorSlot.Helmet, free.Anchor.position, free.Anchor.rotation)
                   : Vest != null ? TakeOff(ArmorSlot.Vest, free.Anchor.position, free.Anchor.rotation) : null;
            if (it == null) { _p.Toast("No armour on"); return; }
            free.Grab(it);
            if (free == _p.HandR) Desktop.RightGripToggle = true; else Desktop.LeftGripToggle = true;
        }
    }

    [System.Serializable]
    public class Loadout
    {
        public ItemData primary, secondary, pistol, util1, util2;
        public ItemData tablet;                    // (3.84) the map tablet in the MAP pouch
        public bool hasPack = true;
        public string packId = "";                 // which backpack (BackpackDef id)
        public List<ItemData> pack = new List<ItemData>();
        public string helmet = "", vest = "";      // worn armour (ArmorDef ids, "" = none)
        public bool nvg;                           // night vision goggles worn
        public bool cam;                           // creator cam on the helmet
        public bool camVest;                       // ...on the vest instead
        public int[] ammo;
    }

    [System.Serializable]
    public class ItemList { public List<ItemData> items = new List<ItemData>(); }

    /// <summary>
    /// A backpack. Pull it off your left shoulder (or pick it up) and the flap opens onto one big open compartment:
    /// drop things in and they stack up where you let go - meds, loot, helmets, vests, pistols and SMGs.
    /// Things that are a bit too big get squeezed in; things that don't fit at all fall out.
    /// Long guns strap onto the sides. The bag keeps its contents wherever it goes (back, stash, floor, body, trader).
    /// </summary>
    public class Backpack : Item
    {
        public BackpackDef bd;
        public readonly List<Slot> Sides = new List<Slot>();
        public static readonly List<Backpack> AllBags = new List<Backpack>();
        Transform _space, _lid;
        float _lidOpen;
        bool _filling;

        class Stored { public Item it; public Slot slot; public Vector3 size; public float x, z, bottom, sc = 1f; public Quaternion rot = Quaternion.identity; }
        readonly List<Stored> _stored = new List<Stored>();

        const float Wall = ArmorBuilder.BagWall;
        Vector3 In => bd.inner;

        public static Backpack Create(Vector3 pos, BackpackDef d)
        {
            if (d == null) d = Db.Packs.Count > 0 ? Db.Packs[0] : new BackpackDef { id = "pack_day", name = "Daypack", kind = ItemKind.Backpack, inner = new Vector3(0.32f, 0.2f, 0.24f), sides = 1, color = new Color(0.3f, 0.32f, 0.26f) };
            var go = new GameObject(d.name);
            go.transform.position = pos;
            var bp = go.AddComponent<Backpack>();
            bp.bd = d; bp.def = d;
            Vector3 n = d.inner, o = ArmorBuilder.BagOuter(d);
            float W = n.x + Wall * 2, H = n.y, D = n.z + Wall * 2;
            ArmorBuilder.OpenBag(d).Build("Model", go.transform, ArmorBuilder.BagMats);
            // (3.76) FRONT-LOADER: the front panel (flap) is hinged along the bottom edge of the opening. Shut on the ground
            // (the bag lies on its back); when you hold the bag it unzips and folds down below it, out of your way, and
            // you look straight into the bag
            bp._lid = new GameObject("Flap").transform;
            bp._lid.SetParent(go.transform, false);
            bp._lid.localPosition = ArmorBuilder.BagHinge(d);
            bp._lid.localRotation = Quaternion.identity;
            ArmorBuilder.BagFlap(d).Build("FlapMesh", bp._lid, ArmorBuilder.BagMats);
            // colliders on the back panel and the four sides only, so your hand can reach in and grab what's inside
            float cw = o.x * 0.94f, cd = o.z * 0.94f, t = 0.02f;
            AddCol(go, new Vector3(0, -t * 0.5f - 0.02f, 0), new Vector3(cw, t + 0.04f, cd));           // back panel
            AddCol(go, new Vector3(-cw / 2 + t / 2, H / 2, 0), new Vector3(t, H, cd));                  // left / right
            AddCol(go, new Vector3(cw / 2 - t / 2, H / 2, 0), new Vector3(t, H, cd));
            AddCol(go, new Vector3(0, H / 2, -cd / 2 + t / 2), new Vector3(cw, H, t + 0.02f));          // bottom / top
            AddCol(go, new Vector3(0, H / 2, cd / 2 - t / 2), new Vector3(cw, H, t + 0.02f));
            go.AddComponent<SurfaceTag>().surface = Synth.Surface.Dirt;
            bp.localBounds = new Bounds(new Vector3(0, H / 2, 0), new Vector3(o.x, H + 0.08f, o.z));
            bp._space = new GameObject("Compartment").transform;
            bp._space.SetParent(go.transform, false);
            // rifle straps on the sides: the gun rides along the bag's height (+z), muzzle up, its top facing the front
            // (3.78) a HELMET clips on instead: dome out, its brim towards the top of the bag
            for (int i = 0; i < Mathf.Clamp(d.sides, 0, 2); i++)
            {
                float sx = i == 0 ? 1 : -1;
                var sgo = new GameObject("SideStrap" + i);
                sgo.transform.SetParent(go.transform, false);
                sgo.transform.localPosition = new Vector3(sx * (o.x / 2 + 0.04f), H * 0.5f, 0);
                var sl = sgo.AddComponent<Slot>();
                sl.radius = 0.22f; sl.fit = 0f;
                sl.storeRot = Quaternion.identity;
                sl.filter = it => ((it is Gun g && g.g.TwoHanded) || IsHelmet(it)) && (bp.Open || bp._filling);
                // (3.84 dupe fix) a gun / helmet taken off (or put on) a side strap tells the other players too - only the
                // inside of the bag did, so on everyone else's copy it was still there and the bag's owner could take it again
                sl.onChanged = s => { if (IsHelmet(s.item)) ClipHelmet(s, sx); bp.ContentsChanged(); };
                bp.Sides.Add(sl);
            }
            bp._openCols = new List<BoxCollider>(go.GetComponents<BoxCollider>());
            bp._openBounds = bp.localBounds;
            bp.SetupPhysics(1f + n.x * n.y * n.z * 20f);
            return bp;
        }

        static bool IsHelmet(Item it) => it is ArmorItem a && a.ad != null && a.ad.slot == ArmorSlot.Helmet;

        /// <summary>(3.78) A helmet on a side strap: its top facing out from the bag, the inside of the shell against the
        /// strap, the front towards the top of the bag.</summary>
        static void ClipHelmet(Slot s, float sx)
        {
            var it = s.item; if (it == null) return;
            var b = it.localBounds;
            var rot = Quaternion.LookRotation(Vector3.forward, new Vector3(sx, 0, 0));
            it.transform.localRotation = rot;
            it.transform.localScale = Vector3.one;
            it.transform.localPosition = -(rot * b.center) + new Vector3(sx * Mathf.Max(0.02f, b.extents.y - 0.03f), 0, 0);
        }

        // ------------------------------------------------------------------------------- (3.78) folding
        /// <summary>Folded up into a small rolled bundle (hold it and pull the trigger): it keeps everything inside and on
        /// its straps, fits in another backpack or on a stash shelf, and unfolds when you pull the trigger again or put it on.</summary>
        public bool Folded { get; private set; }
        List<BoxCollider> _openCols; Bounds _openBounds;
        GameObject _bundle; BoxCollider _bundleCol;

        public void SetFolded(bool on, bool animate = false)
        {
            if (on == Folded) return;
            FoldTween.Stop(this);
            Folded = on;
            if (on && _lid != null) { _lidOpen = 0f; _lid.localRotation = Quaternion.identity; }
            var model = transform.Find("Model");
            if (model != null) model.gameObject.SetActive(!on);
            if (_lid != null) _lid.gameObject.SetActive(!on);
            if (_space != null) _space.gameObject.SetActive(!on);   // what's inside goes with it, out of sight
            foreach (var s in Sides) if (s != null) s.gameObject.SetActive(!on);
            Vector3 o = ArmorBuilder.BagOuter(bd);
            float len = Mathf.Clamp(o.x * 0.85f, 0.18f, 0.34f);
            float r = Mathf.Clamp(Mathf.Pow(bd.inner.x * bd.inner.y * bd.inner.z, 1f / 3f) * 0.33f, 0.055f, 0.11f);
            if (on && _bundle == null)
            {
                // (3.79) the bag rolled up tight: the rolled layers spiral on the ends, compression straps with buckles, the
                // shoulder straps tucked along the back, a haul loop and a patch (FoldModels.Roll)
                _bundle = FoldModels.Roll(bd.color, len, r).Build("Folded", transform, ArmorBuilder.BagMats);
                _bundle.layer = gameObject.layer;
                _bundleCol = gameObject.AddComponent<BoxCollider>();
                _bundleCol.center = new Vector3(0, r, 0); _bundleCol.size = new Vector3(len, r * 2f, r * 2f);
                _bundleCol.isTrigger = InSlot || Held;
                RefreshColliders();
            }
            if (_bundle != null) _bundle.SetActive(on);
            if (_bundleCol != null) _bundleCol.enabled = on;
            if (_openCols != null) foreach (var c in _openCols) if (c != null) c.enabled = !on;
            localBounds = on ? new Bounds(new Vector3(0, r, 0), new Vector3(len, r * 2f, r * 2f)) : _openBounds;
            if (Held) Regrip(primaryHand);
            if (animate && _bundle != null && model != null)
            {
                var open = _lid != null ? new[] { model, _lid } : new[] { model };
                FoldTween.Play(this, on ? open : new[] { _bundle.transform }, on ? new[] { _bundle.transform } : open, new Vector3(0.75f, 0.35f, 0.75f));
            }
        }

        /// <summary>(3.80) Anything in the bag or on its side straps.</summary>
        public bool HasAnything
        {
            get
            {
                foreach (var s in _stored) if (s.it != null) return true;
                foreach (var s in Sides) if (s != null && s.item != null) return true;
                return false;
            }
        }

        public override void HeldUpdate(Hand h, HandInput input)
        {
            if (!FoldPressed(input)) return;
            // (3.80) only an EMPTY bag rolls up. Rolled bags full of loot went inside each other, each one's contents
            // saved as text inside the next one's: every level doubled it, and dropping a stack of them in a raid or the
            // Market sent megabytes at once and crashed the game.
            if (!Folded && HasAnything)
            {
                Sfx.UI(Synth.UiError(), 0.3f); h.Haptic(0.15f, 0.05f);
                RagoGame.I?.Player?.Toast(def.name + " has things in it - empty it (and its straps) to roll it up");
                return;
            }
            SetFolded(!Folded, true);
            Sfx.Play(Synth.Zipper(), transform.position, 0.5f, Folded ? 1.25f : 0.85f, 0.5f, 6f);
            h.Haptic(0.3f, 0.05f);
            RagoGame.I?.Player?.Toast(Folded ? def.name + " rolled up - it fits in another bag now (trigger again to unroll)" : def.name + " unrolled");
        }

        static void AddCol(GameObject go, Vector3 c, Vector3 s) { var b = go.AddComponent<BoxCollider>(); b.center = c; b.size = s; }

        protected override void Awake() { base.Awake(); AllBags.Add(this); }
        protected override void OnDestroy() { base.OnDestroy(); AllBags.Remove(this); }

        /// <summary>True when the bag is full-size (not shrunk onto your shoulder or a stash shelf).</summary>
        public bool Open => transform.lossyScale.x > 0.9f;
        /// <summary>(3.76) The front flap is open: you're holding the bag. Only then can things inside be grabbed or put in.</summary>
        public bool FlapOpen => Held && Open && !Folded;
        /// <summary>(3.76) Is this item in the bag's main compartment (not strapped to its side)?</summary>
        public bool InCompartment(Item it) => it != null && it.slot != null && _space != null && it.slot.transform.parent == _space;

        public override bool SnapGrip => false;
        // your other hand reaches into the bag you're holding instead of snatching the bag itself
        public override bool CanGrab(Hand h) => !(Held && primaryHand != h);
        public override int Value => (def != null ? def.price : 0) + ContentsValue();
        public override string Label => def.name + (Folded ? " (folded)" : "") + "  (" + bd.Liters + " L" + (bd.sides > 0 ? ", " + bd.sides + " side strap" + (bd.sides > 1 ? "s" : "") : "") + ")";

        public int ContentsValue()
        {
            int v = 0;
            foreach (var s in _stored) if (s.it != null) v += s.it.Value;
            foreach (var s in Sides) if (s.item != null) v += s.item.Value;
            return v;
        }

        // ------------------------------------------------------------------------------- packing
        static readonly Quaternion[] Orient = BuildOrient();
        static Quaternion[] BuildOrient()
        {
            var axes = new[] { Vector3.right, Vector3.up, Vector3.forward };
            var l = new List<Quaternion>();
            for (int f = 0; f < 3; f++) for (int u = 0; u < 3; u++) if (f != u) l.Add(Quaternion.LookRotation(axes[f], axes[u]));
            return l.ToArray();
        }

        static float MinScale(Item it) => it is Gun ? 0.8f : 0.55f;

        // (3.78) a FOLDED backpack can go inside another one (with everything in it)
        static bool CanGoInside(Item it) => !(it is Backpack bp && !bp.Folded) && it.rb != null;

        /// <summary>Find room for an item: (orientation, scale, x, z, bottom). Prefers the spot nearest `want` and an orientation close to `cur`.</summary>
        bool FindSpot(Item it, Vector2 want, Quaternion cur, Stored ignore, out Quaternion rot, out float scale, out Vector3 size, out float x, out float z, out float bottom)
        {
            rot = Quaternion.identity; scale = 1; size = Vector3.zero; x = z = bottom = 0;
            var b = it.localBounds.size;
            if (b.sqrMagnitude < 1e-6f) b = Vector3.one * 0.05f;
            float best = -1;
            foreach (var q in Orient)
            {
                Vector3 e = Abs(q * b);
                float sc = Mathf.Min(1f, In.x / e.x, (In.y + 0.04f) / e.y, In.z / e.z);
                float score = sc * 10f - e.y * sc * 2f - Quaternion.Angle(q, cur) / 900f;
                if (sc >= MinScale(it) && score > best) { best = score; rot = q; scale = sc; size = e * sc; }
            }
            if (best < 0) return false;
            // try the spot you let go first, then every other spot nearest to it
            float step = 0.025f;
            float hx = (In.x - size.x) / 2f, hz = (In.z - size.z) / 2f;
            var cands = new List<Vector2>();
            cands.Add(new Vector2(Mathf.Clamp(want.x, -hx, hx), Mathf.Clamp(want.y, -hz, hz)));
            for (float cx = -hx; cx <= hx + 1e-4f; cx += step) for (float cz = -hz; cz <= hz + 1e-4f; cz += step) cands.Add(new Vector2(cx, cz));
            var w0 = cands[0];
            cands.Sort(1, cands.Count - 1, Comparer<Vector2>.Create((a, c) => (a - w0).sqrMagnitude.CompareTo((c - w0).sqrMagnitude)));
            foreach (var p in cands)
            {
                float bot = BaseAt(p.x, p.y, size, ignore);
                if (bot + size.y <= In.y + 0.04f) { x = p.x; z = p.y; bottom = bot; return true; }
            }
            return false;
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        static Vector3 BoxAt(Vector3 b, Quaternion q)
        {
            var m = Matrix4x4.Rotate(q);
            return new Vector3(Mathf.Abs(m.m00) * b.x + Mathf.Abs(m.m01) * b.y + Mathf.Abs(m.m02) * b.z,
                               Mathf.Abs(m.m10) * b.x + Mathf.Abs(m.m11) * b.y + Mathf.Abs(m.m12) * b.z,
                               Mathf.Abs(m.m20) * b.x + Mathf.Abs(m.m21) * b.y + Mathf.Abs(m.m22) * b.z);
        }

        /// <summary>(3.76) Put in by hand: it stays EXACTLY where you let go of it and at the angle you held it - anywhere in
        /// the bag, at any depth. Only nudged in from the side walls so it doesn't poke through them, lifted off anything
        /// it was let go inside of, and shrunk (never refused) if it's too big at that angle.</summary>
        bool PlaceAsHeld(Item it, Vector3 lp, Quaternion cur, out Quaternion rot, out float scale, out Vector3 size, out float x, out float z, out float bottom)
        {
            rot = cur;
            var b = it.localBounds.size; if (b.sqrMagnitude < 1e-6f) b = Vector3.one * 0.05f;
            var full = BoxAt(b, cur);   // the box it takes up at this angle
            scale = Mathf.Min(1f, In.x / full.x, In.z / full.z, (In.y + 0.12f) / full.y);
            // (3.76 STACKING FIX) too big for this bag at this angle: not squashed to a third of its size any more (a
            // vest or a rifle shrunk to nothing and in it went) - the bag tries other angles (FindSpot) or says no
            size = Vector3.zero; x = z = bottom = 0f;
            if (scale < MinScale(it)) return false;
            scale = Mathf.Min(scale, 1f);
            size = full * scale;
            float hx = Mathf.Max(0f, (In.x - size.x) / 2f), hz = Mathf.Max(0f, (In.z - size.z) / 2f);
            x = Mathf.Clamp(lp.x, -hx, hx); z = Mathf.Clamp(lp.z, -hz, hz);
            // where you let go (its middle), no deeper than the back panel and no further out than a little past the opening
            float want = Mathf.Clamp(lp.y - size.y / 2f, 0f, Mathf.Max(0f, In.y + 0.06f - size.y * 0.5f));
            bottom = Mathf.Max(want, Overlapping(x, z, size, want));
            // (3.76 STACKING FIX) lifted off what's already there it has to still be IN the bag (a little poking out of the
            // mouth is fine). Before, every new item went on top of the last one with no limit, so armour and guns stacked
            // out of an open bag forever
            if (bottom + size.y > In.y + 0.06f) return false;
            return true;
        }

        /// <summary>If a box at this depth would sit inside something already in the bag, the depth just in front of it.</summary>
        float Overlapping(float x, float z, Vector3 size, float bottom)
        {
            float top = bottom;
            foreach (var s in _stored)
            {
                if (s.it == null) continue;
                bool side = Mathf.Abs(s.x - x) * 2f < s.size.x + size.x - 0.004f && Mathf.Abs(s.z - z) * 2f < s.size.z + size.z - 0.004f;
                bool depth = bottom < s.bottom + s.size.y - 0.004f && bottom + size.y > s.bottom + 0.004f;
                if (side && depth) top = Mathf.Max(top, s.bottom + s.size.y);
            }
            return top;
        }

        float BaseAt(float x, float z, Vector3 size, Stored ignore)
        {
            float top = 0;
            foreach (var s in _stored)
            {
                if (s == ignore || s.it == null) continue;
                if (Mathf.Abs(s.x - x) * 2f < s.size.x + size.x - 0.004f && Mathf.Abs(s.z - z) * 2f < s.size.z + size.z - 0.004f)
                    top = Mathf.Max(top, s.bottom + s.size.y);
            }
            return top;
        }

        /// <summary>Put an item into the main compartment, as close as possible to where it is now. False if it doesn't fit.</summary>
        public bool Add(Item it, bool sound = true) => AddAt(it, null, sound);

        bool AddAt(Item it, Vector3? worldPos, bool sound)
        {
            if (it == null || it == this || !CanGoInside(it)) return false;
            // (3.80) a rolled bag from before 3.80 that still has things in it can't go into another bag (no deeper stacks);
            // one already saved inside a bag still loads back into it, so nobody loses anything
            if (!_filling && it is Backpack full && full.HasAnything) return false;
            // long guns go on the side straps first
            if (it is Gun g && g.g.TwoHanded) foreach (var s in Sides) if (s.Accepts(it)) { s.Store(it, sound); return true; }
            // (3.78) a helmet saved on a side strap goes back on it (one put in by hand is placed where it's let go)
            if (_filling && !worldPos.HasValue && IsHelmet(it)) foreach (var s in Sides) if (s.Accepts(it)) { s.Store(it, sound); return true; }
            Quaternion rot; float sc; Vector3 size; float x, z, bottom;
            if (worldPos.HasValue)
            {
                // put in by hand: exactly where you let go (the same answer the green / red preview shows), or not at all
                if (!PlanHand(it, worldPos.Value, out rot, out sc, out size, out x, out z, out bottom)) return false;
            }
            else if (!FindSpot(it, Vector2.zero, Quaternion.Inverse(_space.rotation) * it.transform.rotation, null, out rot, out sc, out size, out x, out z, out bottom)) return false;
            Place(it, rot, sc, size, x, z, bottom, sound);
            return true;
        }

        /// <summary>(3.76) Where an item let go of at this point would go in the bag - false: it can't go there. Used both
        /// to put it in and for the green / red preview, so they always agree. As you hold it; or, if it doesn't fit at
        /// that angle, turned to fit - but only RIGHT where you let go (it used to jump to any free corner of the bag and
        /// leave things in a mess).</summary>
        bool PlanHand(Item it, Vector3 worldCenter, out Quaternion rot, out float sc, out Vector3 size, out float x, out float z, out float bottom)
        {
            Vector3 lp = _space.InverseTransformPoint(worldCenter);
            Quaternion cur = Quaternion.Inverse(_space.rotation) * it.transform.rotation;
            if (PlaceAsHeld(it, lp, cur, out rot, out sc, out size, out x, out z, out bottom)) return true;
            if (FindSpot(it, new Vector2(lp.x, lp.z), cur, null, out rot, out sc, out size, out x, out z, out bottom))
            {
                float wx = Mathf.Clamp(lp.x, -Mathf.Max(0f, (In.x - size.x) / 2f), Mathf.Max(0f, (In.x - size.x) / 2f));
                float wz = Mathf.Clamp(lp.z, -Mathf.Max(0f, (In.z - size.z) / 2f), Mathf.Max(0f, (In.z - size.z) / 2f));
                if (Mathf.Abs(x - wx) <= 0.05f && Mathf.Abs(z - wz) <= 0.05f) return true;
            }
            return false;
        }

        /// <summary>Is this point in the bag or just in front of its opening (where letting go puts things in)?</summary>
        bool InDropZone(Vector3 worldCenter)
        {
            var lp = _space.InverseTransformPoint(worldCenter);
            var n = In;
            return !(Mathf.Abs(lp.x) > n.x / 2 + 0.06f || Mathf.Abs(lp.z) > n.z / 2 + 0.06f || lp.y < -0.06f || lp.y > n.y + 0.18f);
        }

        // ------------------------------------------------------------------------------- the green / red preview
        GameObject _fit; MeshRenderer _fitR;
        static Material _fitOk, _fitNo;

        /// <summary>(3.76) Holding this bag open and something in your other hand near its opening: a see-through box shows
        /// where it would go - GREEN if it fits there, RED if it doesn't.</summary>
        void UpdatePreview()
        {
            Item it = null;
            if (FlapOpen && primaryHand != null && primaryHand.Other != null) it = primaryHand.Other.Held;
            bool show = false;
            if (it != null && it != this && CanGoInside(it) && !(it is Gun sg && sg.g.TwoHanded && SideFree(it)))
            {
                var c = it.transform.TransformPoint(it.localBounds.center);
                if (InDropZone(c))
                {
                    show = true;
                    if (_fit == null)
                    {
                        if (_fitOk == null) _fitOk = Mats.Unlit("bag_fit_ok", new Color(0.2f, 1f, 0.35f, 0.28f), null, Mats.BlendKind.Alpha);
                        if (_fitNo == null) _fitNo = Mats.Unlit("bag_fit_no", new Color(1f, 0.15f, 0.1f, 0.3f), null, Mats.BlendKind.Alpha);
                        _fit = new MB().Box(Vector3.zero, Vector3.one, Color.white, 0f).Build("FitPreview", _space, _fitOk);
                        _fitR = _fit.GetComponent<MeshRenderer>();
                        _fitR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                    var t = _fit.transform;
                    if (PlanHand(it, c, out var rot, out _, out var size, out float x, out float z, out float bottom))
                    {
                        _fitR.sharedMaterial = _fitOk;
                        t.localPosition = new Vector3(x, bottom + size.y / 2f, z);
                        t.localRotation = Quaternion.identity;   // size is the box it takes up, in the bag's own axes
                        t.localScale = size;
                    }
                    else
                    {
                        // where you're holding it, at the size it is: it doesn't fit there
                        var lp = _space.InverseTransformPoint(c);
                        var b = it.localBounds.size; if (b.sqrMagnitude < 1e-6f) b = Vector3.one * 0.05f;
                        _fitR.sharedMaterial = _fitNo;
                        t.localPosition = lp;
                        t.localRotation = Quaternion.Inverse(_space.rotation) * it.transform.rotation;
                        t.localScale = b;
                    }
                }
            }
            if (_fit != null && _fit.activeSelf != show) _fit.SetActive(show);
        }

        /// <summary>(3.76 dupe fix) Something that was saved INSIDE this bag always goes back in, even when the packing can't
        /// find it a proper spot this time (the bag rebuilt on another player's machine, or loaded from a save, packs things
        /// in a different order than the hand that put them there). It used to fall out onto the ground as a NEW shared item
        /// while the bag's owner still had it inside - a copy for everyone. Now it's shrunk to the bag's footprint and laid
        /// on top of whatever's there (it may poke out of the mouth).</summary>
        void ForcePlace(Item it)
        {
            var b = it.localBounds.size; if (b.sqrMagnitude < 1e-6f) b = Vector3.one * 0.05f;
            Quaternion rot = Quaternion.identity; float sc = 1f; Vector3 size = b; float best = -1f;
            foreach (var q in Orient)
            {
                Vector3 e = Abs(q * b);
                float s = Mathf.Min(1f, In.x / e.x, In.z / e.z);
                float score = s * 10f - e.y * s;   // biggest it can stay, lying as flat as it can
                if (score > best) { best = score; rot = q; sc = s; size = e * s; }
            }
            float bottom = BaseAt(0f, 0f, size, null);
            Place(it, rot, sc, size, 0f, 0f, bottom, false);
        }

        void Place(Item it, Quaternion rot, float sc, Vector3 size, float x, float z, float bottom, bool sound)
        {
            var sgo = new GameObject("In_" + it.name);
            sgo.transform.SetParent(_space, false);
            var sl = sgo.AddComponent<Slot>();
            sl.showGhost = false; sl.radius = 0f;
            sl.storeRot = rot;
            float m = Mathf.Max(it.localBounds.size.x, Mathf.Max(it.localBounds.size.y, it.localBounds.size.z));
            sl.fit = sc < 0.999f ? m * sc : 0f;
            var st = new Stored { it = it, slot = sl, size = size, x = x, z = z, bottom = bottom, sc = sc, rot = rot };
            _stored.Add(st);
            sgo.transform.localPosition = new Vector3(x, bottom + size.y / 2f, z);
            sl.Store(it, false);
            sl.onChanged = s => { if (s.item == null) OnTakenOut(st); };
            if (sound) Sfx.Play(Synth.Grab(2), transform.position, 0.4f, 0.8f, 0.5f, 6f);
            ContentsChanged();
        }

        // (3.57) a bag dropped in a raid / the Market is shared with the other players (it used to be invisible to them):
        // when what's in it changes here, everyone else's copy of it gets the new contents - so nothing can be taken twice
        bool _netApplying;
        void ContentsChanged() { if (!_netApplying && !_filling && netId != 0 && !Held) NetGame.I?.BagChanged(this); }

        /// <summary>Another player took something out of (or put something into) this bag: show what's in it now.</summary>
        public void ReplaceContentsFromNet(List<ItemData> items)
        {
            _netApplying = true;
            try
            {
                foreach (var s in Sides) if (s.item != null) { var it = s.item; it.Consumed = true; s.Release(it); Destroy(it.gameObject); }
                foreach (var st in _stored) { if (st.it != null) { st.it.Consumed = true; Destroy(st.it.gameObject); } if (st.slot != null) Destroy(st.slot.gameObject); }
                _stored.Clear();
                Fill(items);
            }
            finally { _netApplying = false; }
        }

        void OnTakenOut(Stored st)
        {
            _stored.Remove(st);
            ContentsChanged();
            if (st.slot != null) Compat.Kill(st.slot.gameObject);
            // (3.76) everything else stays exactly where it was put (it used to all slide back towards the back panel)
            _stored.RemoveAll(s => s.it == null);
        }

        /// <summary>Called for any item let go of in the world: if it was released inside an open bag, it goes in.</summary>
        public static bool TryDropInto(Item it)
        {
            if (it == null || (it is Backpack ob && !ob.Folded)) return false;   // (3.78) folded bags go in
            var c = it.transform.TransformPoint(it.localBounds.center);
            Backpack best = null; float bd = 1e9f;
            foreach (var b in AllBags)
            {
                if (b == null || !b.FlapOpen) continue; // the flap has to be open: hold the bag
                // (3.76) anywhere in the bag, or just in front of its opening (within ~18 cm) - it goes in where you let go
                if (!b.InDropZone(c)) continue;
                var lp = b._space.InverseTransformPoint(c);
                float d = new Vector2(lp.x, lp.z).sqrMagnitude;
                if (d < bd) { bd = d; best = b; }
            }
            if (best == null) return false;
            if (it is Backpack full && full.HasAnything)
            {
                RagoGame.I?.Player?.Toast("That bag has things in it - empty it before it goes in another bag");
                return false;
            }
            if (best.AddAt(it, c, true)) return true;
            RagoGame.I?.Player?.Toast(it is Gun gg && gg.g.TwoHanded && !best.SideFree(it) ? "Too long - and both rifle straps are full" : "Doesn't fit there - find a green spot");
            return false;
        }

        // ------------------------------------------------------------------------------- save / load
        public static string Pack(List<ItemData> items) => items == null || items.Count == 0 ? "" : JsonUtility.ToJson(new ItemList { items = items });
        public static List<ItemData> Unpack(string json)
        {
            if (string.IsNullOrEmpty(json)) return new List<ItemData>();
            try { var l = JsonUtility.FromJson<ItemList>(json); if (l != null && l.items != null) return l.items; } catch { }
            return new List<ItemData>();
        }

        /// <summary>Sell value of an item, including everything inside it if it's a backpack.</summary>
        public static int DataValue(ItemData d)
        {
            var def = d != null ? Db.Get(d.id) : null;
            if (def == null) return 0;
            int v = def.price;
            if (!string.IsNullOrEmpty(d.contents)) foreach (var c in Unpack(d.contents)) v += DataValue(c);
            return v;
        }

        public List<ItemData> SaveContents()
        {
            var l = new List<ItemData>();
            foreach (var s in Sides) if (s.item != null) l.Add(s.item.Save());
            // (3.76) with where and how each thing sits, so it comes back exactly there
            foreach (var s in _stored) if (s.it != null) { var d = s.it.Save(); d.inBag = true; d.bagPos = new Vector3(s.x, s.bottom, s.z); d.bagRot = s.rot; d.bagSc = s.sc; l.Add(d); }
            return l;
        }

        public override ItemData Save()
        {
            var d = base.Save();
            d.contents = Pack(SaveContents());
            d.folded = Folded;
            return d;
        }

        public override void Load(ItemData d) { if (d != null) { Fill(Unpack(d.contents)); if (d.folded) SetFolded(true); } }

        bool SideFree(Item it) { foreach (var s in Sides) if (s.Accepts(it)) return true; return false; }

        public void Fill(List<ItemData> items)
        {
            if (items == null) return;
            var spawned = new List<Item>();
            _filling = true;
            foreach (var d in items)
            {
                var it = ItemFactory.Spawn(d, transform.position + Vector3.up * 0.3f, transform.rotation);
                if (it == null) continue;
                // (3.76) saved with its spot in the bag: straight back there, exactly as it was
                if (d.inBag && !(it is Backpack ib && !ib.Folded) && it.rb != null && !(it is Gun gg && gg.g.TwoHanded && SideFree(it)))
                {
                    var b = it.localBounds.size; if (b.sqrMagnitude < 1e-6f) b = Vector3.one * 0.05f;
                    var q = d.bagRot; if (Mathf.Abs(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w - 1f) > 0.01f) q = Quaternion.identity;
                    float s = Mathf.Clamp(d.bagSc, 0.3f, 1f);
                    var size = BoxAt(b, q) * s;
                    float hx = Mathf.Max(0f, (In.x - size.x) / 2f), hz = Mathf.Max(0f, (In.z - size.z) / 2f);
                    Place(it, q, s, size, Mathf.Clamp(d.bagPos.x, -hx, hx), Mathf.Clamp(d.bagPos.z, -hz, hz), Mathf.Clamp(d.bagPos.y, 0f, In.y + 0.06f), false);
                    continue;
                }
                spawned.Add(it);
            }
            _filling = false;
            // the rest (strapped rifles, things from older saves): biggest first so they end up at the back
            spawned.Sort((a, b) => (b.localBounds.size.x * b.localBounds.size.y * b.localBounds.size.z).CompareTo(a.localBounds.size.x * a.localBounds.size.y * a.localBounds.size.z));
            _filling = true;
            // (3.76 dupe fix) nothing that was in the bag ever falls out of it here: dropping it made a second, shared copy
            foreach (var it in spawned)
                if (!AddAt(it, null, false))
                {
                    if ((it is Backpack fb && !fb.Folded) || it.rb == null) { it.Consumed = true; Destroy(it.gameObject); continue; }   // can't go inside a bag at all (never saved in one)
                    ForcePlace(it);
                }
            _filling = false;
        }

        // ------------------------------------------------------------------------------- holding
        public override void OnGrab(Hand h)
        {
            base.OnGrab(h);
            DisarmFold();   // (3.78) the trigger that helped grab it doesn't fold it
            if (!Folded) Sfx.Play(Synth.Zipper(), transform.position, 0.5f, 1f, 0.5f, 6f);
        }

        public override void AnyUpdate()
        {
            UpdatePreview();
            float target = Held && Open ? 1f : 0f;
            if (Mathf.Abs(_lidOpen - target) > 0.001f)
            {
                _lidOpen = Mathf.MoveTowards(_lidOpen, target, Time.deltaTime * 4f);
                _lid.localRotation = Quaternion.Euler(ArmorBuilder.FlapOpenDeg * Mathf.SmoothStep(0, 1, _lidOpen), 0, 0);   // the front panel folds down
            }
        }

        Quaternion _heldRot; bool _heldRotInit; int _heldRotFrame = -10;

        public override void GetHeldPose(out Vector3 pos, out Quaternion rot)
        {
            if (Folded) { base.GetHeldPose(out pos, out rot); return; }   // (3.78) a rolled-up bag is just held in the hand
            // hold the bag open in front of you by its near rim, level, mouth up
            // which way it faces comes from where your hand is (from your head), not which way the hand points - pointing
            // the hand up or down used to flip the bag right round. Turned smoothly, so it never snaps.
            var a = primaryHand.Anchor;
            var pl = RagoGame.I != null ? RagoGame.I.Player : null;
            // the bag turns with your hand (where the hand points, flattened) and stays level, mouth up; with the hand
            // pointing straight up or down it falls back to the back of the hand, then to head-to-hand
            // steady: mostly from where the hand is relative to your head (that doesn't wobble), only a little from the
            // way the hand points - big bags hang a long way from the hand and swung all over the place with every twitch
            Vector3 fwd = a.forward; fwd.y = 0;
            if (fwd.sqrMagnitude < 0.04f) { fwd = -a.up * Mathf.Sign(Vector3.Dot(a.forward, Vector3.down) + 0.0001f); fwd.y = 0; }
            if (pl != null)
            {
                Vector3 fromHead = a.position - pl.Head.position; fromHead.y = 0;
                if (fromHead.sqrMagnitude > 0.0025f) fwd = fromHead.normalized * 0.8f + (fwd.sqrMagnitude > 0.0001f ? fwd.normalized : Vector3.zero) * 0.2f;
            }
            if (fwd.sqrMagnitude < 0.04f && pl != null) { fwd = a.position - pl.Head.position; fwd.y = 0; }
            if (fwd.sqrMagnitude < 0.0025f && pl != null) { fwd = pl.Head.forward; fwd.y = 0; }
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
            // (3.76) front-loader: the bag hangs upright (its top, +z, up - leaning a little away from you) with its open
            // front (+y) facing you, so you look straight into it
            Vector3 away = fwd.normalized;
            var want = Quaternion.LookRotation((Vector3.up * 0.94f + away * 0.34f).normalized, -away);
            if (!_heldRotInit || Time.frameCount - _heldRotFrame > 2) _heldRot = want;
            else if (Time.frameCount != _heldRotFrame)
            {
                float size = bd != null ? Mathf.Max(bd.inner.x, bd.inner.y, bd.inner.z) : 0.3f;
                float rate = Mathf.Lerp(10f, 5f, Mathf.InverseLerp(0.25f, 0.5f, size));   // big bags turn more slowly (they're heavy)
                if (Quaternion.Angle(_heldRot, want) > 2f) _heldRot = Quaternion.Slerp(_heldRot, want, 1f - Mathf.Exp(-rate * Time.deltaTime));   // a small dead zone: no jitter
            }
            _heldRotInit = true; _heldRotFrame = Time.frameCount;
            rot = _heldRot;
            var n = In;
            Vector3 grip = new Vector3(0, n.y + 0.01f, ArmorBuilder.BagOuter(bd).z / 2 + 0.01f); // (3.76) by the top edge of the opening
            pos = a.position - rot * grip;
        }

        protected override bool TrySlot(Hand h)
        {
            var g = RagoGame.I.Player.Gear;
            // (3.58) where your hand is, or where the bag itself is (swung over your shoulder it hangs down behind you)
            if (g.PackSlot.item == null && (g.NearPackSpot(h.Anchor.position) || g.NearPackSpot(transform.TransformPoint(localBounds.center), true)))   // (3.52) over either shoulder
            {
                SetFolded(false);   // (3.78) put on folded: it unrolls onto your back
                g.PackSlot.Store(this);
                if (g.Pack != this) { g.Pack = this; g.Changed(); }
                return true;
            }
            // stash, crate and trader slots accept a bag too
            return base.TrySlot(h);
        }
    }
}

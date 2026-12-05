using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Rago
{
    /// <summary>Hooks gameplay code calls; forwarded to NetGame when a session is live.</summary>
    public static class NetEvents
    {
        public static void ItemTaken(Item it) { if (NetGame.Live) NetGame.I.OnItemTaken(it); }
        public static void ItemDropped(Item it) { if (NetGame.Live) NetGame.I.OnItemDropped(it); }
        public static void ItemStored(Item it) { if (NetGame.Live) NetGame.I.OnItemTaken(it); }
    }

    /// <summary>
    /// Game-level replication on top of any INetBackend: player avatars (head/hands/body), gunshots,
    /// player damage, deaths with lootable bodies, world item pickups/drops, host-authoritative NPCs,
    /// vault openings and extractions. Messages are small binary packets relayed by the host.
    /// </summary>
    public class NetGame : MonoBehaviour
    {
        public static NetGame I;
        readonly HashSet<string> _warned = new HashSet<string>();
        public static bool Live => I != null && NetHub.Backend != null && NetHub.Backend.InSession && I._active;
        public static bool IsHost => !Live || NetHub.Backend.IsHost;
        public readonly Dictionary<ulong, RemotePlayer> Remotes = new Dictionary<ulong, RemotePlayer>();
        public readonly Dictionary<int, Item> Items = new Dictionary<int, Item>();
        bool _active;
        float _poseT, _npcT, _voiceT, _gearT, _npcFullT;
        readonly Dictionary<ulong, float> _poseSentTo = new Dictionary<ulong, float>();
        /// <summary>How often a player at this distance needs your pose: close (or in your squad) every update, mid-range
        /// ~8 a second, far away 4 a second.</summary>
        float PoseEvery(ulong id, Vector3 me, float step)
        {
            if (!InRaid || NetHub.Backend.IsTeammate(id) || !Remotes.TryGetValue(id, out var rp) || rp == null) return step;
            float d = (rp.transform.position - me).magnitude;
            return d < 30f ? step : d < 90f ? Mathf.Max(step, 1f / 8f) : Mathf.Max(step, 1f / 4f);
        }
        string _lastGear;
        // last raider state sent, per raider: only changes go out (everything is on the reliable channel, which backs up
        // - and lags the whole game - if it's fed more than it can carry)
        readonly Dictionary<int, (Vector3 pos, float yaw, byte st, Vector3 aim)> _npcSent = new Dictionary<int, (Vector3, float, byte, Vector3)>();
        const float NetStep = 0.03f;   // 3 cm grid for positions in raider updates
        static void P3(BinaryWriter w, Vector3 v) { w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v.x / NetStep), -32767, 32767)); w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v.y / NetStep), -32767, 32767)); w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v.z / NetStep), -32767, 32767)); }
        static Vector3 P3(BinaryReader r) => new Vector3(r.ReadInt16() * NetStep, r.ReadInt16() * NetStep, r.ReadInt16() * NetStep);
        // offsets from the body (head, hands) to the millimetre, velocity to the cm/s: half the size of three floats
        static void S3(BinaryWriter w, Vector3 v, float step) { w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v.x / step), -32767, 32767)); w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v.y / step), -32767, 32767)); w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v.z / step), -32767, 32767)); }
        static Vector3 S3(BinaryReader r, float step) => new Vector3(r.ReadInt16() * step, r.ReadInt16() * step, r.ReadInt16() * step);
        int _dropCounter, _deaths;
        public bool InRaid;
        readonly HashSet<ulong> _helloSent = new HashSet<ulong>();
        bool _wasHost;

        const float VoiceRangeRaid = 40f;   // (3.82) how far your voice carries in a raid (was 35 m sent, 25 m heard)

        /// <summary>Microphone audio from VoiceChat (8 kHz u-law frames).</summary>
        public void SendVoice(byte[] frame)
        {
            if (!Live || Spectator.Active) return;
            // the line is badly backed up: skip voice until it clears (at 0.3 s it cut out all the time on a TCP-only connection).
            // (3.82) Only when voice would have to queue on that TCP line: over UDP it doesn't wait behind anything, and a slow
            // moment on the server used to silence every mic in the raid
            if (NetHub.Backend.Rtt > 1.0f && !(NetHub.Backend is RelayBackend rb && rb.UdpOk)) return;
            // voice is by far the biggest thing we send: only to the players who can actually hear you - near you, or in
            // your squad (they hear you on the radio). It used to go to everyone once anyone was near.
            var me = RagoGame.I != null && RagoGame.I.Player != null ? RagoGame.I.Player.transform.position : Vector3.zero;
            var w = W(Msg.Voice);
            w.Write((short)frame.Length); w.Write(frame);
            float hear = InRaid ? VoiceRangeRaid : 25f;
            if (AgeGate.Restricted)
            {
                // a younger player: their voice goes to their own squad only, never to strangers
                foreach (var kv in Remotes) if (kv.Value != null && NetHub.Backend.IsTeammate(kv.Key)) Send(false, kv.Key);
                return;
            }
            if (NetHub.Backend.FastBroadcast)
            {
                // one copy through Photon's server, but only if someone can hear it
                foreach (var kv in Remotes) if (kv.Value != null && ((kv.Value.transform.position - me).sqrMagnitude < hear * hear || NetHub.Backend.IsTeammate(kv.Key))) { Send(false); break; }
                return;
            }
            foreach (var kv in Remotes)
                if (kv.Value != null && ((kv.Value.transform.position - me).sqrMagnitude < hear * hear || NetHub.Backend.IsTeammate(kv.Key)))
                    Send(false, kv.Key);
        }

        enum Msg : byte { Hello = 1, Pose, Fire, HitPlayer, Died, ItemTaken, ItemSpawned, NpcStates, NpcHit, NpcFire, NpcDied, Vault, Extracted, Bye, Voice, Blast, NpcVoice, Hidden, NpcSpawnAsk, NpcSpawned, LightState, AirDrop, CrateOpen, ItemRest, WindowBroken, Feed, LockBroken, Market, Door, Cart, CartSpawn, BagContents, Catchup, Drone, DroneHit }   // (3.84) Drone = 34, DroneHit = 35 (grenade drones)

        public static void Ensure()
        {
            if (I != null) return;
            var go = new GameObject("NetGame");
            DontDestroyOnLoad(go);
            I = go.AddComponent<NetGame>();
        }

        public void Begin(bool raid)
        {
            End();
            var b = NetHub.Backend;
            if (b == null || !b.InSession) return;
            _active = true;
            InRaid = raid;
            _lastRx = Time.time;
            _wasHost = !raid || b.IsHost;
            b.OnData += OnData;
            b.OnPeerJoined += OnPeerJoined;
            b.OnPeerLeft += OnPeerLeft;
            b.OnDisconnected += OnDisconnected;
            Gun.OnLocalFire = LocalFire;
            Vitals.OnLocalDamaged = null;
            Ballistics.OnHitActor = OnHitActor;
            SendHello(ulong.MaxValue);
            if (NetHub.Voice != null) NetHub.Voice.Join("rago_" + b.SessionId, true);
        }

        public void End()
        {
            var b = NetHub.Backend;
            if (_active && b != null)
            {
                b.OnData -= OnData; b.OnPeerJoined -= OnPeerJoined; b.OnPeerLeft -= OnPeerLeft; b.OnDisconnected -= OnDisconnected;
            }
            _active = false;
            foreach (var r in Remotes.Values) if (r != null) Destroy(r.gameObject);
            Remotes.Clear();
            Items.Clear();
            _taken.Clear();
            _flying.Clear();
            _helloSent.Clear();
            Gun.OnLocalFire = null;
            Ballistics.OnHitActor = null;
            if (NetHub.Voice != null && NetHub.Voice.Ready) NetHub.Voice.Leave();
        }

        void OnDisconnected()
        {
            bool raid = InRaid;
            End();
            // Photon dropped us mid-raid: you stay right where you are and keep playing (the raiders carry on on your
            // machine) while the game quietly gets you back into the same raid - no trip to the bunker, no reload
            if (raid && RaidManager.I != null && !RaidManager.I.Done) { NpcDirector.I?.BecomeAuthority(); StartCoroutine(QuietRejoin()); return; }
            RagoGame.I?.Player?.Toast("Lost connection to the other players");
        }

        System.Collections.IEnumerator QuietRejoin()
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                if (RaidManager.I == null || RaidManager.I.Done || NetHub.Backend == null) yield break;
                bool? result = null;
                if (NetHub.Backend.CanReconnect) NetHub.Backend.Reconnect(ok => result = ok); else result = false;
                float until = Time.realtimeSinceStartup + 25f;
                while (result == null && Time.realtimeSinceStartup < until) yield return null;
                if (result == true && RaidManager.I != null && !RaidManager.I.Done)
                {
                    Begin(true);
                    Debug.Log("[Rago] back in the raid after a dropped connection");
                    yield break;
                }
                yield return new WaitForSecondsRealtime(4f);
            }
            Debug.Log("[Rago] couldn't get back into the raid - carrying on alone");
        }

        float _lastRx, _staleT, _helloT = 4f;
        /// <summary>Players we stopped hearing from (crashed, or their connection died without Photon noticing yet):
        /// take their frozen body out of the world. They come back on their next update.</summary>
        void CheckStale()
        {
            _staleT -= Time.deltaTime;
            if (_staleT > 0f) return;
            _staleT = 1f;
            List<ulong> gone = null;
            foreach (var kv in Remotes)
                if (kv.Value == null || (Time.time - kv.Value.LastHeard > 30f && !kv.Value.IsDead)) (gone ??= new List<ulong>()).Add(kv.Key);
            if (gone != null) foreach (var id in gone) { if (Remotes[id] != null) Destroy(Remotes[id].gameObject); Remotes.Remove(id); }
            // say who we are every few seconds: someone still loading when the first hello went out missed it
            // (they saw you as "Operator"), and a player who reconnects needs it again
            _helloT -= 1f;
            if (_helloT <= 0f) { _helloT = 4f; SendHello(ulong.MaxValue); }
        }

        void OnPeerJoined(ulong id) { SendHello(id); }
        void OnPeerLeft(ulong id) { if (Remotes.TryGetValue(id, out var r)) { if (r != null) Destroy(r.gameObject); Remotes.Remove(id); } }

        // -------------------------------------------------------------------------------- send helpers
        static MemoryStream _ms = new MemoryStream(1024);
        static BinaryWriter _w = new BinaryWriter(_ms);
        static BinaryWriter W(Msg m) { _ms.SetLength(0); _w.Write((byte)m); return _w; }
        static void Send(bool reliable, ulong target = ulong.MaxValue) { if (NetHub.Backend != null && NetHub.Backend.InSession) NetHub.Backend.Send(_ms.ToArray(), reliable, target); }
        static void V3(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        static Vector3 V3(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        static void Q(BinaryWriter w, Quaternion q) { w.Write((short)(q.x * 32000)); w.Write((short)(q.y * 32000)); w.Write((short)(q.z * 32000)); w.Write((short)(q.w * 32000)); }
        static Quaternion Q(BinaryReader r) { var q = new Quaternion(r.ReadInt16() / 32000f, r.ReadInt16() / 32000f, r.ReadInt16() / 32000f, r.ReadInt16() / 32000f); float m = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w); if (m < 0.001f) return Quaternion.identity; return new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m); }

        /// <summary>"helmet|vest|pack" ids of what the local player is wearing.</summary>
        static string GearKey(PlayerRig p)
        {
            var g = p.Gear;
            var pack = g.PackSlot.item as Backpack;
            return (g.Helmet != null ? g.Helmet.id : "") + "|" + (g.Vest != null ? g.Vest.id : "") + "|" + (pack != null ? pack.def.id : "") + "|" + (g.NvgWorn ? (g.NvgOn ? "2" : "1") : "0") + "|" + g.CamCode.ToString() + "|" + (RelayBackend.Undercover ? "" : Profile.Current != null && Profile.Current.owner ? "own" : RelayBackend.IsMod ? "mod" : Profile.Current != null && Profile.Current.creator ? "cc" : "");   // (3.78) badge: owner > (3.80) moderator > creator; (3.79) none undercover
        }

        /// <summary>(3.80) The server's list of who really has a badge changed: re-check every name tape.</summary>
        public void BadgesChanged() { foreach (var kv in Remotes) if (kv.Value != null) kv.Value.RecheckBadge(); }

        /// <summary>(3.84) The name we show for another player (name tape, kill feed, dog tag, raid summary, mod pointer).
        /// Their own game says who they are, but a hacked one sent hidden names (formatting that shrank it to nothing,
        /// invisible characters) to stay off the kill feed. On our server we use the callsign the SERVER has for them; a
        /// claimed name that hides itself is never shown.</summary>
        static string TrustedName(ulong from, string claimed)
        {
            string srv = NetHub.Backend is RelayBackend rb ? rb.ServerName(from) : null;
            bool hidden = Rago.Relay.NameFilter.Hidden(claimed);
            if (srv != null && (RelayBackend.ServerNamesOn || hidden)) return srv;
            if (!hidden) return claimed;
            return srv ?? "UNNAMED#" + (from % 10000).ToString("0000");
        }

        /// <summary>(3.84) The server says this player's callsign changed (undercover on / off): show the new one.</summary>
        public void PeerRenamed(ulong id, string name)
        {
            if (Remotes.TryGetValue(id, out var rp) && rp != null && !string.IsNullOrEmpty(name)) rp.DisplayName = name;
        }

        /// <summary>Introduce yourself to everyone (after you stop spectating).</summary>
        public void Announce() { if (Live) SendHello(ulong.MaxValue); }

        void SendHello(ulong to)
        {
            if (Spectator.Active) return;   // spectating: nobody gets told you're here
            var w = W(Msg.Hello);
            // (3.80) undercover: the disguise's callsign, body and clothes instead of your own
            w.Write(RelayBackend.ShownName);
            w.Write(RelayBackend.ShownSeed);
            // game version and a fingerprint of the map I built: a mismatch means we'd see different worlds
            w.Write(PatchNotes.All[0].version);
            var map = RagoGame.I != null ? RagoGame.I.Map : null;
            w.Write(map != null ? map.Id ?? "" : "");
            w.Write(map != null ? map.Fingerprint() : 0);
            w.Write(RelayBackend.ShownLook);   // your clothes (or the disguise's)
            Send(true, to);
        }

        void Update()
        {
            if (!Live) return;
            CheckStale();
            if (!Live) return;
            var p = RagoGame.I != null ? RagoGame.I.Player : null;
            if (p == null) return;
            _poseT -= Time.deltaTime;
            if (_poseT <= 0 && !Spectator.Active)   // spectating: no body is sent, so nobody sees you
            {
                // 15 a second normally; fewer when the line to the other players is backing up (it only ever needs the latest)
                float rtt = NetHub.Backend.Rtt;
                // 15 a second at most: Photon's shared mode only sends about 16 times a second, so anything faster just
                // queued up and arrived late (that's what made 3+ players lag). Slower again when the line backs up.
                // 12 a second (10 with 4+ other players or a slow line, 6 when it's really backing up)
                float step = rtt < 0.25f ? 1f / 12f : rtt < 0.5f ? 1f / 10f : 1f / 6f;
                int others = NetHub.Backend.Peers.Count;
                if (others >= 4) step = Mathf.Max(step, 1f / 10f);
                _poseT = step;
                var w = W(Msg.Pose);
                var root = p.SeatPoint;   // riding: the seat (everyone else draws you sitting on it)
                // what each hand is holding (the gun itself, with its attachments), where it is, and whether the light /
                // laser is on - so other players see your gun exactly where it is, your hands on its grips, and its beam
                var il = PrimaryHeld(p.HandL); var ir = PrimaryHeld(p.HandR);
                var sideGun = (ir as Gun) ?? (il as Gun);
                byte f = 0;
                if (p.Dead) f |= 1;
                if (il != null) f |= 8;
                if (ir != null) f |= 16;
                if (p.HandL.Held != null && p.HandL.HeldAsSecondary) f |= 32;
                if (p.HandR.Held != null && p.HandR.HeldAsSecondary) f |= 64;
                if (sideGun != null && sideGun.SideOn && (sideGun.Attached(AttachSlot.Side) != null)) f |= 128;
                string kl = HeldKey(p.HandL), kr = HeldKey(p.HandR), gk = GearKey(p);
                _gearT -= step;
                bool keys = kl != _lastKl || kr != _lastKr || _gearT <= 0f, gear = gk != _lastGear || _gearT <= 0f;
                if (_gearT <= 0f) _gearT = 2f;
                // riding a golf cart: the whole pose goes relative to the cart, so on everyone's screen you sit in the seat of
                // the cart they see (it used to be two separate positions, each lagging differently: you ran along behind it)
                var cart = p.Driving; Transform ct = cart != null ? cart.transform : null;
                Quaternion inv = ct != null ? Quaternion.Inverse(ct.rotation) : Quaternion.identity;
                Vector3 Dv(Vector3 v) => ct != null ? ct.InverseTransformDirection(v) : v;
                // (3.82) 16: knocked down (a ragdoll, still alive) - the velocity slot then carries the push that threw you
                byte f2 = (byte)((keys ? 1 : 0) | (gear ? 2 : 0) | (p.Vitals.OnFire ? 4 : 0) | (ct != null ? 8 : 0) | (p.KnockedDown && !p.Dead ? 16 : 0));
                w.Write(f); w.Write(f2);
                w.Write(Time.time);   // our clock: the others show us smoothly at a fixed delay (no jumping when packets bunch up)
                if (ct != null) w.Write((short)cart.Id);
                V3(w, ct != null ? ct.InverseTransformPoint(root) : root);
                S3(w, Dv(p.Head.position - root), 0.001f); Q(w, inv * p.Head.rotation);
                S3(w, Dv(p.HandL.Visual.position - root), 0.001f); Q(w, inv * p.HandL.Visual.rotation);
                S3(w, Dv(p.HandR.Visual.position - root), 0.001f); Q(w, inv * p.HandR.Visual.rotation);
                S3(w, ct != null ? Vector3.zero : p.Dead || p.KnockedDown ? p.RagdollPush : p.MoveVelocity, 0.01f);
                if (il != null) { S3(w, Dv(il.transform.position - root), 0.001f); Q(w, inv * il.transform.rotation); }
                if (ir != null) { S3(w, Dv(ir.transform.position - root), 0.001f); Q(w, inv * ir.transform.rotation); }
                if (keys) { w.Write(kl); w.Write(kr); _lastKl = kl; _lastKr = kr; }
                if (gear) { w.Write(gk); _lastGear = gk; }
                // who gets this one: everyone near you (and your squad) every time, players far away only a few times a
                // second - they can barely see you, and every copy is a separate message through Photon
                float now = Time.time;
                if (NetHub.Backend.FastBroadcast) Send(keys || gear);   // one copy, Photon hands it to everyone (the every-2-s one with your gun / gear names is bigger: reliable)
                else foreach (var id in NetHub.Backend.Peers)
                {
                    float every = keys || gear ? 0f : PoseEvery(id, root, step);
                    if (_poseSentTo.TryGetValue(id, out var last) && now - last < every - 0.005f) continue;
                    _poseSentTo[id] = now;
                    Send(false, id);
                }
            }
            if (_flying.Count > 0) TrackFlying();
            if (InRaid && NpcDirector.I != null)
            {
                // no host: every player runs its share of the raiders and tells the others where they are
                _ownT -= Time.deltaTime;
                if (_ownT <= 0f) { _ownT = 0.5f; ShareOutNpcs(); }
                _npcT -= Time.deltaTime;
                if (_npcT <= 0)
                {
                    float rtt = NetHub.Backend.Rtt; int others = NetHub.Backend.Peers.Count;
                    _npcT = NetHub.Backend.FastBroadcast ? (rtt < 0.3f ? 0.1f : 0.2f)   // fast lane: one copy for everyone, so raiders can be smoother
                          : (rtt < 0.3f ? 0.2f : rtt < 0.6f ? 0.35f : 0.5f) * (others >= 4 ? 1.25f : 1f);
                    SendNpcStates(_npcT);
                }
            }
            _voiceT -= Time.deltaTime;
            if (_voiceT <= 0 && NetHub.Voice != null && NetHub.Voice.Ready) { _voiceT = 0.25f; NetHub.Voice.UpdatePosition(p.Head); }
        }

        /// <summary>The bodies this machine shows (menu > RECENT, for testing).</summary>
        public string DebugInfo()
        {
            var sb = new System.Text.StringBuilder("BODIES (" + Remotes.Count + ")" + (InRaid ? "  raiders I run: " + MyNpcs() : "") + "\n");
            foreach (var kv in Remotes)
                if (kv.Value != null) sb.Append(kv.Key).Append(" ").Append(kv.Value.DisplayName).Append("  moved ").Append((Time.time - kv.Value.LastHeard).ToString("0.0")).Append("s ago\n");
            return sb.ToString();
        }
        int MyNpcs() { int c = 0; if (NpcDirector.I != null) foreach (var n in NpcDirector.I.Npcs) if (n != null && n.Alive && !n.Puppet) c++; return c; }

        bool NearAnyPlayer(Vector3 p, float r)
        {
            var me = RagoGame.I != null && RagoGame.I.Player != null ? RagoGame.I.Player.transform.position : p;
            if ((me - p).sqrMagnitude < r * r) return true;
            foreach (var rp in Remotes.Values) if (rp != null && (rp.transform.position - p).sqrMagnitude < r * r) return true;
            return false;
        }

        float _ownT;
        static readonly List<ulong> _everyone = new List<ulong>();
        /// <summary>Which player runs this raider's brain. Nobody is in charge: each raider is given to one of the
        /// players by a hash of (raider, player) - every machine works out the same answer, and when a player leaves
        /// only their raiders move to someone else.</summary>
        public static ulong OwnerOf(int npcId)
        {
            var b = NetHub.Backend;
            if (!Live || b == null) return 0;
            ulong best = b.LocalId; uint bestH = Mix(npcId, b.LocalId);
            foreach (var p in b.Peers) { uint h = Mix(npcId, p); if (h > bestH || (h == bestH && p < best)) { bestH = h; best = p; } }
            return best;
        }
        static uint Mix(int npc, ulong player)
        {
            unchecked
            {
                uint x = (uint)npc * 0x9E3779B1u ^ (uint)player * 0x85EBCA77u ^ (uint)(player >> 32);
                x ^= x >> 16; x *= 0x7FEB352Du; x ^= x >> 15; x *= 0x846CA68Bu; x ^= x >> 16;
                return x;
            }
        }
        /// <summary>This player runs this raider (offline: always).</summary>
        public static bool Mine(int npcId) => !Live || NetHub.Backend == null || OwnerOf(npcId) == NetHub.Backend.LocalId;
        /// <summary>One player, the same on every machine, for one-off jobs (spawning the air drop's guards).</summary>
        public static bool FirstPlayer
        {
            get
            {
                var b = NetHub.Backend;
                if (!Live || b == null) return true;
                foreach (var p in b.Peers) if (p < b.LocalId) return false;
                return true;
            }
        }

        void ShareOutNpcs()
        {
            foreach (var n in NpcDirector.I.Npcs)
            {
                if (n == null || !n.Alive) continue;
                bool mine = Mine(n.Id);
                if (mine && n.Puppet) n.BecomeAuthority();
                else if (!mine && !n.Puppet) n.MakePuppet();
            }
        }

        string _lastKl, _lastKr;
        static Item PrimaryHeld(Hand h) => h.Held != null && !h.HeldAsSecondary && h.Held.def != null ? h.Held : null;
        /// <summary>"id" or, for a gun, "id;sight;muzzle;side;grip" - enough for others to build the same gun.</summary>
        static string HeldKey(Hand h)
        {
            var it = PrimaryHeld(h);
            if (it == null) return "";
            if (it is Gun g)
            {
                var d = g.Save(); var ci = System.Globalization.CultureInfo.InvariantCulture;
                // + where the attachments sit and the paint job, so everyone sees your gun as it is
                return d.id + ";" + d.sight + ";" + d.muzzle + ";" + d.side + ";" + d.gripAtt + ";" + d.sightZ.ToString("0.###", ci) + ";" + d.sideZ.ToString("0.###", ci) + ";" + d.gripZ.ToString("0.###", ci) + ";" + (d.sideLeft ? "1" : "0") + ";" + d.skin;
            }
            return it.def.id;
        }

        // -------------------------------------------------------------------------------- gameplay hooks
        /// <summary>A shot from the sidecar machine gun: goes out like any gun's shot.</summary>
        public void TurretFire(string gunId, Vector3 origin, Vector3 dir)
        {
            if (!Live) return;
            var w = W(Msg.Fire);
            w.Write(gunId); V3(w, origin); V3(w, dir); w.Write((byte)AmmoType.Standard);
            Send(true);
            NetHub.Backend?.FlushNow();
        }

        void LocalFire(Gun g, Vector3 origin, Vector3 dir)
        {
            var w = W(Msg.Fire);
            w.Write(g.Quiet && !g.g.suppressed ? g.g.id + "~s" : g.g.id); V3(w, origin); V3(w, dir);   // ~s: a suppressor is screwed on
            w.Write((byte)g.CurrentAmmo);
            Send(true);
            NetHub.Backend?.FlushNow();   // shots / hits / deaths go out this frame, not with the next batch
        }

        /// <summary>A grenade we threw went off: everyone else shows it (and works out their own flash).</summary>
        /// <summary>Player market traffic (trade table, player stalls): the writer gets the payload after the message byte.</summary>
        public static System.Action<ulong, BinaryReader> OnMarket;
        public void SendMarket(System.Action<BinaryWriter> write, ulong target = ulong.MaxValue)
        {
            var w = W(Msg.Market);
            write(w);
            Send(true, target);
        }

        public void SendBlast(Vector3 p, bool flash, bool byPlayer = true)
        {
            var w = W(Msg.Blast);
            V3(w, p); w.Write(flash);
            w.Write(byPlayer);   // (3.76) a player's grenade, not a raider's (old games stop reading before this)
            Send(true);
        }

        /// <summary>(3.76) A PvE raid: players can't hurt each other (bullets, melee, grenades, carts) - only the raiders
        /// can hurt you. Set when the raid starts, from what was picked on the raid terminal.</summary>
        public static bool Pve;

        void OnHitActor(HitInfo h, HitZone z)
        {
            if (h.attacker != 0)
            {
                // host simulates NPC bullets: forward their damage to the player that got hit
                return; // only report our own hits (raider shots are worked out by each player against themselves)
            }
            if (z.owner is RemotePlayer && Pve) { }   // (3.76) PvE raid: your shots, punches and carts don't hurt other players
            else if (z.owner is RemotePlayer && h.gunId == "frag") { }   // grenades: each player works out their own shrapnel (Msg.Blast)
            else if (z.owner is RemotePlayer mrp)
            {
                // you hit another player on YOUR screen: they take it (bullets, punches, knives). Working shots out on
                // the target's machine missed whenever they were moving - they'd already moved on from where you saw them.
                var w = W(Msg.HitPlayer);
                w.Write(mrp.NetId); w.Write(h.damage); w.Write((byte)h.part); V3(w, h.point); V3(w, h.dir); w.Write(h.force);
                w.Write(h.gunId ?? "");
                w.Write((byte)h.ammo);
                Send(true, mrp.NetId);
                _lastHitOn[mrp.NetId] = Time.time;   // if they die in the next few seconds, it was you
            }
            else if (z.owner is Npc npc)
            {
                // to everyone (not just the host): each copy of the raider keeps the same health, and whoever's shot
                // takes them to zero kills them for all
                var w = W(Msg.NpcHit);
                w.Write(npc.Id); w.Write(h.damage); w.Write((byte)h.part); V3(w, h.point); V3(w, h.dir); w.Write(h.force);
                w.Write((byte)h.ammo); w.Write(h.gunId ?? "");
                Send(true);
            }
            NetHub.Backend?.FlushNow();   // shots / hits / deaths go out this frame, not with the next batch
        }

        public void LocalDied(Vector3 pos, List<ItemData> items)
        {
            if (!Live) return;
            var w = W(Msg.Died);
            V3(w, pos);
            w.Write(items.Count);
            int baseId = 50000000 + (int)(NetHub.Backend.LocalId % 1000) * 1000 + (++_deaths % 10) * 100;
            // (3.80) anything too big to send (a stack of full rolled-up bags from before 3.80) goes as an empty placeholder
            // id instead of the whole lot - the message stays small enough to send (the count and ids stay the same)
            for (int i = 0; i < items.Count; i++) { string j = JsonUtility.ToJson(items[i]); w.Write(baseId + i); w.Write(j.Length > MaxShared ? JsonUtility.ToJson(new ItemData(items[i].id)) : j); }
            Send(true);
            NetHub.Backend?.FlushNow();   // shots / hits / deaths go out this frame, not with the next batch
        }

        public int NewDropId() => 200000000 + (int)(NetHub.Backend.LocalId % 1000) * 100000 + (++_dropCounter % 90000);

        /// <summary>Loose items are shared in raids AND the Market: drop something there and other players see it and can
        /// pick it up.</summary>
        bool ShareItems => InRaid || (RagoGame.I != null && RagoGame.I.Area == Area.Market);
        readonly HashSet<int> _mine = new HashSet<int>();
        /// <summary>Did I drop this (shared) item? Leaving the Market, only your own drops go home with you.</summary>
        public bool MyDrop(int id) => _mine.Contains(id);

        public void OnItemTaken(Item it)
        {
            if (it.netId == 0 || !ShareItems) return;
            _mine.Remove(it.netId);
            var w = W(Msg.ItemTaken); w.Write(it.netId); Send(true);
            _taken.Add(it.netId);   // (3.57) so a player who joins later hears it's gone (see SendCatchup)
            Items.Remove(it.netId);
            RememberTake(it.netId, it);
            it.netId = 0;
        }

        // ---- no dupes (3.47): two players grabbing the same item in the same moment each took it before hearing about the
        // other, and both kept it. Now each remembers what it took for a few seconds; if the other player's "taken" for the
        // same item arrives in that time, the player with the lower id keeps it and the other copy is removed - both
        // machines make the same call, so exactly one item survives.
        readonly Dictionary<int, (Item it, float t)> _myTakes = new Dictionary<int, (Item it, float t)>();
        void RememberTake(int id, Item it)
        {
            if (_myTakes.Count > 64)
            {
                var old = new List<int>();
                foreach (var kv in _myTakes) if (Time.time - kv.Value.t > 6f) old.Add(kv.Key);
                foreach (var k in old) _myTakes.Remove(k);
            }
            _myTakes[id] = (it, Time.time);
        }
        void ResolveDoubleTake(int id, ulong from)
        {
            if (!_myTakes.TryGetValue(id, out var mine)) return;
            _myTakes.Remove(id);
            var it = mine.it;
            if (it == null || Time.time - mine.t > 6f || NetHub.Backend == null || from > NetHub.Backend.LocalId) return;   // I keep it
            try
            {
                it.Consumed = true;   // gone: don't drop it or announce it again
                it.primaryHand?.ForceRelease();
                it.secondaryHand?.ForceRelease();
                if (it.slot != null) it.slot.Release(it);
                it.netId = 0;
                Destroy(it.gameObject);
                var pl = RagoGame.I != null ? RagoGame.I.Player : null;
                if (pl != null) pl.Toast("Someone else grabbed that first");
            }
            catch (System.Exception e) { Debug.LogWarning("[Rago] double take: " + e.Message); }
        }

        public void OnItemDropped(Item it)
        {
            if (!ShareItems || it is Magazine || it.Consumed) return;   // (3.57) backpacks too, with what's in them (BagChanged keeps them in step)
            // (3.51 dupe fix) still carrying its shared id = it was never picked up here: something knocked it loose (a
            // distance-grab pull cut short, the safety net dropping a thing stuck in mid-air). Everyone already has it -
            // announcing it as a new drop gave every other player a second copy. Just tell them where it ends up.
            if (it.netId != 0) { if (!_flying.Exists(f => f.it == it)) _flying.Add((it, Time.time)); return; }
            string json = JsonUtility.ToJson(it.Save());
            if (TooBig(json, it)) return;   // (3.80) it stays here, just not shared (sending it crashed the game)
            it.netId = NewDropId();
            _mine.Add(it.netId); _everMine.Add(it.netId);
            Items[it.netId] = it;
            var w = W(Msg.ItemSpawned);
            w.Write(it.netId); w.Write(json); V3(w, it.transform.position); Q(w, it.transform.rotation);
            // how it was thrown: everyone sees it fly the same way, and its resting spot is sent when it stops
            V3(w, it.rb != null ? it.rb.Vel() : Vector3.zero); V3(w, it.rb != null ? it.rb.angularVelocity : Vector3.zero);
            Send(true);
            _flying.Add((it, Time.time));
        }

        /// <summary>(3.57) A shared bag's contents changed here: everyone else gets what's in it now.</summary>
        public void BagChanged(Backpack b)
        {
            if (!Live || !ShareItems || b == null || b.netId == 0) return;
            string packed = Backpack.Pack(b.SaveContents());
            if (TooBig(packed, b)) return;
            var w = W(Msg.BagContents); w.Write(b.netId); w.Write(packed); Send(true);
        }

        /// <summary>(3.80) The most one shared item (with everything inside it) may be: 256 KB of text. Rolled-up bags full
        /// of loot stacked inside each other (before 3.80) grew to megabytes - every level doubled it - and sending one
        /// crashed the game (and the server cuts off anything over 1 MB). Bigger than this, it isn't shared.</summary>
        public const int MaxShared = 256 * 1024;
        static bool TooBig(string json, Item it)
        {
            if (json == null || json.Length <= MaxShared) return false;
            Debug.LogWarning("[Rago] not shared - too big to send (" + (json.Length / 1024) + " KB): " + (it != null && it.def != null ? it.def.id : "?"));
            return true;
        }

        readonly HashSet<int> _taken = new HashSet<int>();
        /// <summary>Every drop id this machine ever handed out: a "spawned" message for one of them is our own drop coming
        /// back (never make a copy of it).</summary>
        readonly HashSet<int> _everMine = new HashSet<int>();
        /// <summary>Has another player already picked up the loot with this id? (Crates and bodies roll the same loot on every
        /// machine; without this, a crate you opened after someone emptied it was full again.)</summary>
        public static bool Taken(int id) => I != null && Live && id != 0 && I._taken.Contains(id);

        public void Register(Item it)
        {
            if (it == null || it.netId == 0) return;
            if (Taken(it.netId)) { var s = it.slot; if (s != null) s.Release(it); it.gameObject.SetActive(false); it.netId = 0; Destroy(it.gameObject); return; }
            Items[it.netId] = it;
        }

        /// <summary>Tell everyone (the host runs the raiders) whether raiders should ignore you (tester tool).</summary>
        public void SendHidden(bool hidden)
        {
            if (!Live) return;
            var w = W(Msg.Hidden); w.Write(hidden); Send(true);
        }

        public void WindowBroken(int id) { if (!Live) return; var w = W(Msg.WindowBroken); w.Write(id); Send(true); }

        /// <summary>(3.57) A player who joins a raid that's already going: the crates already opened and the loot already taken,
        /// so for them the crates are open with the same things missing (they used to find every box shut and full).</summary>
        void SendCatchup(ulong to)
        {
            if (!InRaid) return;
            var open = new List<int>();
            foreach (var kv in LootCrate.ByIndex) if (kv.Value != null && kv.Value.opened && !kv.Value.local) open.Add(kv.Key);
            if (open.Count == 0 && _taken.Count == 0) return;
            var w = W(Msg.Catchup);
            int nt = Mathf.Min(_taken.Count, 2000);
            w.Write(nt); int k = 0;
            foreach (var id in _taken) { if (k++ >= nt) break; w.Write(id); }
            w.Write(open.Count); foreach (var ix in open) w.Write(ix);
            Send(true, to);
        }

        public void CrateOpened(int index) { if (!Live || !InRaid) return; var w = W(Msg.CrateOpen); w.Write(index); Send(true); }

        // items we dropped / threw: once they come to rest, everyone puts them in the same final spot
        readonly List<(Item it, float t)> _flying = new List<(Item, float)>();
        void TrackFlying()
        {
            for (int i = _flying.Count - 1; i >= 0; i--)
            {
                var (it, t) = _flying[i];
                if (it == null || it.netId == 0 || it.Held || it.slot != null) { _flying.RemoveAt(i); continue; }
                bool rest = it.rb == null || it.rb.isKinematic || it.rb.IsSleeping() || it.rb.Vel().sqrMagnitude < 0.01f && Time.time - t > 0.6f;
                if (!rest && Time.time - t < 6f) continue;
                _flying.RemoveAt(i);
                var w = W(Msg.ItemRest); w.Write(it.netId); V3(w, it.transform.position); Q(w, it.transform.rotation); Send(true);
            }
        }

        /// <summary>A radio air drop called in by us: everyone sees the same plane and crate.</summary>
        public void SendAirDrop(Vector3 target, float heading, bool boss, int index)
        {
            if (!Live) return;
            var w = W(Msg.AirDrop); V3(w, target); w.Write(heading); w.Write(boss); w.Write(index); Send(true);
        }

        /// <summary>Tester: spawn a raider in an online raid. The host makes it and tells everyone (with its id).</summary>
        public void RequestNpc(int kind, Vector3 pos, float yaw)
        {
            HostSpawnNpc(kind, pos, yaw);   // no host: whoever spawns it makes it and tells everyone (with its id)
        }

        void HostSpawnNpc(int kind, Vector3 pos, float yaw)
        {
            if (NpcDirector.I == null) return;
            // each player's spawns get their own id block, so two players spawning at once never clash
            int id = Mathf.Max(NpcDirector.I.NextTesterId(), 9000 + (int)(NetHub.Backend.LocalId % 40) * 500), seed = Random.Range(1, 99999);
            NpcDirector.I.SpawnNet(id, pos, yaw, seed, kind >= 1, Tester.BossFor(kind), false);
            var w = W(Msg.NpcSpawned); w.Write(id); w.Write((byte)kind); V3(w, pos); w.Write(yaw); w.Write(seed); Send(true);
        }

        public void NpcVoice(int id, byte line, byte idx)
        {
            if (!Live) return;
            var w = W(Msg.NpcVoice); w.Write(id); w.Write(line); w.Write(idx); Send(false);
        }

        public void NpcFire(int id, Vector3 origin, Vector3 dir)
        {
            if (!Live) return;
            var w = W(Msg.NpcFire); w.Write(id); V3(w, origin); V3(w, dir); Send(false);
        }

        public void NpcDied(int id, Vector3 point, Vector3 impulse, int killer = 0, bool head = false)
        {
            if (!Live) return;
            var w = W(Msg.NpcDied); w.Write(id); V3(w, point); V3(w, impulse); w.Write(killer); w.Write(head); Send(true);
            NetHub.Backend.FlushNow();
        }

        /// <summary>The cart I'm driving is here (fast lane while driving; reliable when I get out, so it's parked in the same spot for everyone).</summary>
        public void CartState(int id, Vector3 pos, Quaternion rot, bool driving, Vector3 vel = default, Vector3 ang = default)
        {
            if (!Live) return;
            var w = W(Msg.Cart); w.Write((short)id); V3(w, pos); Q(w, rot); w.Write((byte)(driving ? 1 : 0)); V3(w, vel); V3(w, ang); w.Write(Time.time);
            Send(!driving);
        }

        /// <summary>A tester spawned a cart: everyone gets one in the same place.</summary>
        /// <summary>(3.84) The grenade drone I'm flying: where it is, how it's moving, rotors on / grenade loaded (fast lane while
        /// flying; reliable when it lands or its grenade changes, so everyone ends up with it in the same state).</summary>
        public void DroneState(DroneItem d, bool fast)
        {
            if (!Live || d == null || d.netId == 0) return;
            var w = W(Msg.Drone); w.Write(d.netId); V3(w, d.transform.position); Q(w, d.transform.rotation); V3(w, d.NetVelocity);
            w.Write(d.NetFlags); w.Write(d.Payload ?? "");
            Send(!fast);
        }

        /// <summary>(3.84) I shot someone else's drone: its pilot takes the damage (they run its flight).</summary>
        public void DroneHit(int netId, float dmg)
        {
            if (!Live || netId == 0) return;
            var w = W(Msg.DroneHit); w.Write(netId); w.Write(dmg); Send(true);
        }

        public void CartSpawned(int id, Vector3 pos, float yaw, bool bike = false)
        {
            if (!Live) return;
            var w = W(Msg.CartSpawn); w.Write((short)id); V3(w, pos); w.Write(yaw); w.Write(bike);
            Send(true);
        }

        public void DoorAngle(int doorId, float angle) { if (!Live) return; var w = W(Msg.Door); w.Write(doorId); w.Write((short)Mathf.RoundToInt(angle * 10f)); Send(true); }

        public void LockBroken(int doorId) { if (!Live) return; var w = W(Msg.LockBroken); w.Write(doorId); Send(true); }

        public void VaultOpened(int id) { if (!Live) return; var w = W(Msg.Vault); w.Write(id); Send(true); }

        readonly Dictionary<ulong, float> _lastHitOn = new Dictionary<ulong, float>();

        public void NpcDamageToRemote(ulong target, HitInfo h)
        {
            var w = W(Msg.HitPlayer);
            w.Write(target); w.Write(h.damage); w.Write((byte)h.part); V3(w, h.point); V3(w, h.dir); w.Write(h.force);
            Send(true, target);
        }

        void SendNpcStates(float dt)
        {
            var list = NpcDirector.I.Npcs;
            _npcFullT -= dt;
            bool full = _npcFullT <= 0f;
            if (full) _npcFullT = 3f;   // everyone, now and then (someone joining, a lost update)
            var send = new List<Npc>();
            foreach (var n in list)
            {
                if (n == null || n.Puppet) continue;   // only the raiders this player runs
                if (!NearAnyPlayer(n.transform.position, 320f)) continue;   // nobody's near enough to see it: nothing to send (far enough out that nobody sees them pop in)
                byte st = (byte)((byte)n.State | n.NetFlags | (n.Alive ? 0x80 : 0));
                if (!full && _npcSent.TryGetValue(n.Id, out var last) && last.st == st && (last.pos - n.transform.position).sqrMagnitude < 0.0036f
                    && Mathf.Abs(Mathf.DeltaAngle(last.yaw, n.Yaw)) < 3f && (last.aim - n.AimPoint).sqrMagnitude < 0.04f) continue;
                _npcSent[n.Id] = (n.transform.position, n.Yaw, st, n.AimPoint);
                send.Add(n);
            }
            if (send.Count == 0) return;
            // in groups of 10, so each message fits the fast lane (one big message fell back to slow per-player sends)
            for (int at = 0; at < send.Count; at += 10)
            {
                int cnt = Mathf.Min(10, send.Count - at);
                var w = W(Msg.NpcStates);
                w.Write((short)cnt);
                w.Write(Time.time);   // our clock: the others play raiders back smoothly at a small fixed delay (like players)
                for (int k = at; k < at + cnt; k++)
                {
                    var n = send[k];
                    w.Write((short)n.Id);
                    P3(w, n.transform.position);
                    w.Write((byte)Mathf.RoundToInt(Mathf.Repeat(n.Yaw, 360f) / 360f * 255f));
                    w.Write((byte)((byte)n.State | n.NetFlags | (n.Alive ? 0x80 : 0)));
                    P3(w, n.AimPoint);
                }
                Send(false);
            }
        }

        // -------------------------------------------------------------------------------- receive
        void OnData(ulong from, byte[] data)
        {
            if (data == null || data.Length == 0) return;
            _lastRx = Time.time;
            Perf.NetBegin();
            try { OnDataInner(from, data); } finally { Perf.NetEnd(); }
        }

        void OnDataInner(ulong from, byte[] data)
        {
            try
            {
                using (var ms = new MemoryStream(data))
                using (var r = new BinaryReader(ms))
                {
                    var m = (Msg)r.ReadByte();
                    switch (m)
                    {
                        case Msg.Hello:
                            {
                                string name = r.ReadString(); int seed = r.ReadInt32(); string look = "";
                                name = TrustedName(from, name);   // (3.84) never a hidden / faked name
                                if (r.BaseStream.Position < r.BaseStream.Length)
                                {
                                    string ver = r.ReadString(), mid = r.ReadString(); int fp = r.ReadInt32();
                                    if (r.BaseStream.Position < r.BaseStream.Length) look = r.ReadString();
                                    var mm = RagoGame.I != null ? RagoGame.I.Map : null;
                                    string warnKey = name + ver + mid + fp;
                                    if (!_warned.Contains(warnKey))
                                    {
                                        if (ver != PatchNotes.All[0].version) { _warned.Add(warnKey); RagoGame.I?.Player?.Toast(name + " is on version " + ver + ", you're on " + PatchNotes.All[0].version + " - you'll see different maps. Both update to the same version."); }
                                        else if (mm != null && mid == mm.Id && fp != 0 && fp != mm.Fingerprint()) { _warned.Add(warnKey); RagoGame.I?.Player?.Toast("WARNING: " + name + "'s map is different from yours"); Debug.LogWarning("[Rago] map fingerprint mismatch with " + name + ": " + fp + " vs " + mm.Fingerprint()); }
                                    }
                                }
                                else if (!_warned.Contains(name + "old")) { _warned.Add(name + "old"); RagoGame.I?.Player?.Toast(name + " is on an older version - you'll see different maps. Both update."); }
                                var me = Profile.Current;
                                if (me != null && name == RelayBackend.ShownName && from != NetHub.Backend.LocalId && NetHub.Backend.LocalId > from)
                                {
                                    // two operators with the same callsign + tag: the newer one (higher id) gets a fresh tag
                                    // (3.80) undercover: the disguise gets a new callsign instead - your real tag is left alone
                                    if (RelayBackend.Undercover) { RelayBackend.NewUndercoverName(); RelayBackend.ShowDisguise(); }
                                    else
                                    {
                                        me.tag = Profile.NewTagFor(me.tag); me.Save();
                                        RagoGame.I?.Player?.Toast("Another operator is " + name + " - your tag is now #" + me.tag.ToString("0000"));
                                    }
                                    SendHello(ulong.MaxValue);
                                }
                                // the same operator under another id (they reconnected, or an old relayed copy): one body only
                                if (!string.IsNullOrEmpty(name))
                                {
                                    List<ulong> dup = null;
                                    foreach (var kv in Remotes) if (kv.Key != from && kv.Value != null && kv.Value.DisplayName == name) (dup ??= new List<ulong>()).Add(kv.Key);
                                    if (dup != null) foreach (var d in dup) { Destroy(Remotes[d].gameObject); Remotes.Remove(d); }
                                }
                                var rp = GetRemote(from, seed);
                                // only for someone who just arrived (3.80: not when someone already here changes name - an undercover mod)
                                if (rp.DisplayName == "Operator" && !string.IsNullOrEmpty(name) && name != "Operator") RagoGame.I?.Player?.Toast(name + " is here");
                                rp.DisplayName = name;
                                rp.SetLook(seed, look);
                                if (_helloSent.Add(from)) { SendHello(from); SendCatchup(from); } // introduce ourselves back (and what's already happened)
                                break;
                            }
                        case Msg.Pose:
                            {
                                var rp = GetRemote(from, (int)from * 31);
                                rp.LastHeard = Time.time;
                                if (_helloSent.Add(from)) SendHello(from);   // their movement got here before their hello: introduce ourselves
                                byte f = r.ReadByte(), f2 = r.ReadByte();
                                if ((f2 & 4) != 0) rp.ShowBurning();
                                float st = r.ReadSingle();
                                GolfCart rc = null; bool inCart = (f2 & 8) != 0;
                                if (inCart) rc = GolfCart.Find(r.ReadInt16());
                                var root = V3(r); var hp = root + S3(r, 0.001f); var hr = Q(r); var lp = root + S3(r, 0.001f); var lr = Q(r); var rpp = root + S3(r, 0.001f); var rr = Q(r); var vel = S3(r, 0.01f);
                                Vector3 glp = default, grp = default; Quaternion glr = Quaternion.identity, grr = Quaternion.identity;
                                if ((f & 8) != 0) { glp = root + S3(r, 0.001f); glr = Q(r); }
                                if ((f & 16) != 0) { grp = root + S3(r, 0.001f); grr = Q(r); }
                                if ((f2 & 1) != 0) rp.ApplyHeld(r.ReadString(), r.ReadString());
                                if ((f2 & 2) != 0) rp.ApplyGear(r.ReadString());
                                if (inCart && rc == null) break;   // a cart we don't have (yet): can't place them in it
                                rp.SetCart(rc);   // before the pose: switching in / out of a cart starts their playback over
                                rp.ApplyPose((f & 1) != 0, root, hp, hr, lp, lr, rpp, rr, vel, (f2 & 16) != 0);
                                rp.ApplyHeldPose((f & 8) != 0, glp, glr, (f & 16) != 0, grp, grr, (f & 32) != 0, (f & 64) != 0, (f & 128) != 0);
                                rp.CommitSnap(st);
                                break;
                            }
                        case Msg.Market:
                            OnMarket?.Invoke(from, r);
                            break;
                        case Msg.Blast:
                            {
                                var bp = V3(r); bool fl = r.ReadBoolean();
                                bool byPl = r.BaseStream.Position < r.BaseStream.Length ? r.ReadBoolean() : true;
                                Blast.Detonate(bp, fl, (int)from + 1, false, !(Pve && byPl));   // (3.76) PvE: another player's grenade can't hurt you
                                break;
                            }
                        case Msg.Fire:
                            {
                                string gid = r.ReadString(); bool sup = gid.EndsWith("~s"); if (sup) gid = gid.Substring(0, gid.Length - 2);
                                var g = Db.Get<GunDef>(gid); var o = V3(r); var d = V3(r);
                                var fa = r.BaseStream.Position < r.BaseStream.Length ? (AmmoType)r.ReadByte() : AmmoType.Standard;
                                if (g == null) break;
                                if (sup) g = g.Quiet;
                                Remotes.TryGetValue(from, out var rp);
                                // another player's shot: it can hurt us here (we're the only ones who know where we really are)
                                // just the shot you see and hear - the shooter tells whoever they hit (Msg.HitPlayer)
                                Ballistics.Fire(o, d, g, (int)from + 1, rp != null ? rp.transform : null, rp, true, g.cls == GunClass.LMG, false, fa);
                                Sfx.Gunshot(g, o, false);
                                if (rp != null && rp.HoldsSkin("uwu")) Sfx.Play(Synth.Uwu(true), o, 0.55f, 0.06f, 2f, 25f);   // (3.78) their UwU gun goes "uwu" too
                                if (Turret.RemoteShot(o, d)) { }   // fired from a sidecar gun: that gun flashes
                                else if (rp != null) rp.MuzzleFlash(g); else Fx.TracerLine(o, o + d * 50f);
                                break;
                            }
                        case Msg.HitPlayer:
                            {
                                ulong target = r.ReadUInt64(); float dmg = r.ReadSingle(); var part = (BodyPart)r.ReadByte(); var pt = V3(r); var dir = V3(r); float force = r.ReadSingle();
                                // a PLAYER's hit carries the weapon after this; a raider's (the host forwarding its damage to
                                // you, NpcDamageToRemote) stops here
                                bool playerHit = r.BaseStream.Position < r.BaseStream.Length;
                                string hg = playerHit ? r.ReadString() : "";
                                var ha = r.BaseStream.Position < r.BaseStream.Length ? (AmmoType)r.ReadByte() : AmmoType.Standard;
                                // it was sent only to us, so it's ours (not checking the id: a mismatch must never make you bulletproof)
                                if (RagoGame.I == null || RagoGame.I.Player == null || RagoGame.I.Player.Dead) break;
                                if (Pve && playerHit) break;   // (3.76) PvE raid: other players can't hurt you (raiders still can)
                                if (!AntiCheat.HitOk(from, dmg, hg, part)) { Debug.LogWarning("[Rago] ignored an impossible hit from #" + from + " (" + dmg.ToString("0") + " dmg, " + hg + ")"); break; }
                                var v = RagoGame.I.Player.Vitals;
                                v.TakeHit(new HitInfo { damage = dmg, part = part, point = pt, dir = dir, attacker = (int)from + 1, fromNet = true, force = force, gunId = hg, ammo = ha }, null);
                                break;
                            }
                        case Msg.Died:
                            {
                                var pos = V3(r);
                                int n = r.ReadInt32();
                                if (Remotes.TryGetValue(from, out var rp)) rp.Die();
                                // you hit them just before they died: your kill (for the raid summary)
                                if (rp != null && _lastHitOn.TryGetValue(from, out var lh) && Time.time - lh < 4f && NpcDirector.I != null) { NpcDirector.I.KillNames.Add("PLAYER  " + rp.DisplayName); _lastHitOn.Remove(from); }
                                for (int i = 0; i < n; i++)
                                {
                                    int id = r.ReadInt32(); var d = JsonUtility.FromJson<ItemData>(r.ReadString());
                                    var it = ItemFactory.Spawn(d, pos + Vector3.up * (0.4f + i * 0.08f) + Random.insideUnitSphere * 0.3f, Random.rotation);
                                    if (it != null) { it.netId = id; Items[id] = it; }
                                }
                                break;
                            }
                        case Msg.ItemTaken:
                            {
                                int id = r.ReadInt32();
                                ResolveDoubleTake(id, from);   // we both grabbed it at once: only one of us keeps it
                                _taken.Add(id);   // someone has it: if this crate / body hasn't been opened here yet, it won't appear when it is
                                if (Items.TryGetValue(id, out var it) && it != null && !it.Held)
                                {
                                    if (it.slot != null) it.slot.Release(it);
                                    it.netId = 0;   // already gone for everyone: don't announce it again
                                    Destroy(it.gameObject);
                                }
                                Items.Remove(id);
                                break;
                            }
                        case Msg.ItemSpawned:
                            {
                                int id = r.ReadInt32(); var d = JsonUtility.FromJson<ItemData>(r.ReadString()); var pos = V3(r); var rot = Q(r);
                                Vector3 vel = Vector3.zero, ang = Vector3.zero;
                                if (r.BaseStream.Position < r.BaseStream.Length) { vel = V3(r); ang = V3(r); }
                                if (Items.ContainsKey(id)) break;
                                if (_everMine.Contains(id) || (NetHub.Backend != null && from == NetHub.Backend.LocalId)) break;   // our own drop echoed back: picked up again since, or it'd be a copy
                                var it = ItemFactory.Spawn(d, pos, rot);
                                if (it != null)
                                {
                                    it.netId = id; Items[id] = it;
                                    if (it.rb != null) { it.rb.isKinematic = false; it.SetCollidersTrigger(false); it.rb.SetVel(vel); it.rb.angularVelocity = ang; }
                                }
                                break;
                            }
                        case Msg.NpcStates:
                            {
                                if (NpcDirector.I == null) break;
                                int n = r.ReadInt16(); float st = r.ReadSingle();
                                for (int i = 0; i < n; i++)
                                {
                                    int id = r.ReadInt16(); var pos = P3(r); float yaw = r.ReadByte() / 255f * 360f; byte sb = r.ReadByte(); var aim = P3(r);
                                    var sn = NpcDirector.I.Get(id);
                                    if (sn != null && sn.Puppet) { sn.ApplyNetState(pos, yaw, (NpcState)(sb & 0x0f), aim, (sb & 0x80) != 0, from, st); sn.ApplyNetFlags(sb); }   // ones we run ourselves: ours wins
                                }
                                break;
                            }
                        case Msg.NpcHit:
                            {
                                int id = r.ReadInt32(); float dmg = r.ReadSingle(); var part = (BodyPart)r.ReadByte(); var pt = V3(r); var dir = V3(r); float force = r.ReadSingle();
                                var na = r.BaseStream.Position < r.BaseStream.Length ? (AmmoType)r.ReadByte() : AmmoType.Standard;
                                string ng = r.BaseStream.Position < r.BaseStream.Length ? r.ReadString() : null;
                                if (NpcDirector.I == null) break;
                                var npc = NpcDirector.I.Get(id);
                                npc?.TakeHit(new HitInfo { damage = dmg, part = part, point = pt, dir = dir, attacker = (int)from + 1, fromNet = true, force = force, ammo = na, gunId = ng }, null);
                                break;
                            }
                        case Msg.Hidden:
                            {
                                bool hid = r.ReadBoolean();
                                if (Remotes.TryGetValue(from, out var hp) && hp != null) hp.HiddenFromAi = hid;   // a tester made themselves invisible to raiders
                                break;
                            }
                        case Msg.Cart:
                            {
                                int cid = r.ReadInt16(); var cp = V3(r); var cr = Q(r); bool drv = r.ReadByte() == 1;
                                var cv = V3(r); var ca = V3(r); float ct = r.ReadSingle();
                                var cart = GolfCart.Find(cid);
                                if (cart != null) cart.NetState(from, cp, cr, drv, cv, ca, ct);
                                break;
                            }
                        case Msg.Drone:
                            {
                                int did = r.ReadInt32(); var dp = V3(r); var dr = Q(r); var dv = V3(r); byte df = r.ReadByte(); string dpay = r.ReadString();
                                if (Items.TryGetValue(did, out var dit) && dit is DroneItem drone) drone.NetState(dp, dr, dv, df, dpay);
                                break;
                            }
                        case Msg.DroneHit:
                            {
                                int did = r.ReadInt32(); float ddmg = r.ReadSingle();
                                if (Items.TryGetValue(did, out var dit) && dit is DroneItem drone) drone.NetHit(ddmg);
                                break;
                            }
                        case Msg.CartSpawn:
                            {
                                int cid = r.ReadInt16(); var cp = V3(r); float cy = r.ReadSingle();
                                bool cbike = r.BaseStream.Position < r.BaseStream.Length && r.ReadBoolean();
                                if (GolfCart.Find(cid) == null) GolfCart.Create(cid, cp, Quaternion.Euler(0, cy, 0), RagoGame.I != null && RagoGame.I.Map != null ? RagoGame.I.Map.transform : null, cbike);
                                break;
                            }
                        case Msg.Door:
                            {
                                int did = r.ReadInt32(); float ang = r.ReadInt16() / 10f;
                                var door = SwingDoor.All.Find(x => x != null && x.Id == did);
                                if (door != null) door.NetAngle(ang);
                                break;
                            }
                        case Msg.LockBroken:
                            {
                                int did = r.ReadInt32();
                                var door = SwingDoor.All.Find(x => x != null && x.Id == did);
                                if (door != null) door.BreakLock(false);
                                break;
                            }
                        case Msg.WindowBroken:
                            {
                                int wid = r.ReadInt32();
                                var win = global::Rago.Window.All.Find(x => x != null && x.Id == wid);
                                if (win != null) win.Break();
                                break;
                            }
                        case Msg.CrateOpen:
                            {
                                int ix = r.ReadInt32();
                                if (LootCrate.ByIndex.TryGetValue(ix, out var cr) && cr != null) cr.Open(false);
                                break;
                            }
                        case Msg.Catchup:
                            {
                                int nt = r.ReadInt32();
                                for (int i = 0; i < nt; i++)
                                {
                                    int id = r.ReadInt32();
                                    if (!_taken.Add(id)) continue;
                                    if (Items.TryGetValue(id, out var it) && it != null && !it.Held)
                                    {
                                        if (it.slot != null) it.slot.Release(it);
                                        it.netId = 0; Destroy(it.gameObject);
                                    }
                                    Items.Remove(id);
                                }
                                int no = r.ReadInt32();
                                for (int i = 0; i < no; i++)
                                {
                                    int ix = r.ReadInt32();
                                    if (LootCrate.ByIndex.TryGetValue(ix, out var cr) && cr != null) cr.Open(false);   // the same loot, minus what's gone
                                }
                                break;
                            }
                        case Msg.BagContents:
                            {
                                int id = r.ReadInt32(); string c = r.ReadString();
                                if (Items.TryGetValue(id, out var it) && it is Backpack bp && !bp.Held) bp.ReplaceContentsFromNet(Backpack.Unpack(c));
                                break;
                            }
                        case Msg.ItemRest:
                            {
                                int id = r.ReadInt32(); var pos = V3(r); var rot = Q(r);
                                if (Items.TryGetValue(id, out var it) && it != null && !it.Held && it.slot == null)
                                {
                                    if (it.rb != null) { it.rb.SetVel(Vector3.zero); it.rb.angularVelocity = Vector3.zero; it.rb.position = pos; it.rb.rotation = rot; }
                                    it.transform.SetPositionAndRotation(pos, rot);
                                }
                                break;
                            }
                        case Msg.AirDrop:
                            {
                                var t = V3(r); float hd = r.ReadSingle(); bool boss = r.ReadBoolean(); int ix = r.ReadInt32();
                                if (InRaid) global::Rago.AirDrop.Call(t, hd, boss, false, ix);
                                break;
                            }
                        case Msg.NpcSpawnAsk:
                            {
                                int kind = r.ReadByte(); var pos = V3(r); float yaw = r.ReadSingle();
                                HostSpawnNpc(kind, pos, yaw);   // an older client asking: make it for them
                                break;
                            }
                        case Msg.NpcSpawned:
                            {
                                int id = r.ReadInt32(); int kind = r.ReadByte(); var pos = V3(r); float yaw = r.ReadSingle(); int seed = r.ReadInt32();
                                if (NpcDirector.I != null) NpcDirector.I.SpawnNet(id, pos, yaw, seed, kind >= 1, Tester.BossFor(kind), !Mine(id));
                                break;
                            }
                        case Msg.NpcVoice:
                            {
                                int id = r.ReadInt32(); byte l = r.ReadByte(); byte ix = r.ReadByte();
                                NpcDirector.I?.Get(id)?.RemoteVoice(l, ix);
                                break;
                            }
                        case Msg.NpcFire:
                            {
                                int id = r.ReadInt32(); var o = V3(r); var d = V3(r);
                                NpcDirector.I?.Get(id)?.RemoteFire(o, d);
                                break;
                            }
                        case Msg.NpcDied:
                            {
                                int id = r.ReadInt32(); var pt = V3(r); var imp = V3(r);
                                int killer = r.BaseStream.Position < r.BaseStream.Length ? r.ReadInt32() : 0;
                                bool head = r.BaseStream.Position < r.BaseStream.Length && r.ReadBoolean();
                                var dn = NpcDirector.I?.Get(id);
                                if (dn != null && dn.Alive) { if (killer != 0) { dn.KillerId = killer; dn.KillerHeadshot = head; } dn.Die(pt, imp, true); }
                                break;
                            }
                        case Msg.Voice:
                            {
                                int n = r.ReadInt16();
                                var frame = r.ReadBytes(n);
                                if (AgeGate.Restricted && !NetHub.Backend.IsTeammate(from)) break;   // younger players hear their squad only
                                if (Remotes.TryGetValue(from, out var rp) && rp != null)
                                {
                                    // a squad mate further than shouting distance comes over the radio; anyone else only in earshot
                                    var me = RagoGame.I != null && RagoGame.I.Player != null ? RagoGame.I.Player.transform.position : rp.transform.position;
                                    // (3.82) in a raid you hear anyone the sender's game sent it to (it was cut at 25 m here while
                                    // the sender sent it to 35 m: players 25-35 m apart heard nothing)
                                    float earshot = InRaid ? VoiceRangeRaid : 25f;
                                    bool far = (rp.transform.position - me).sqrMagnitude > earshot * earshot;
                                    bool squad = InRaid && NetHub.Backend.IsTeammate(from);
                                    if (!far || squad) rp.PlayVoice(frame, far && squad);
                                }
                                break;
                            }
                        case Msg.Vault:
                            {
                                int id = r.ReadInt32();
                                Vault.Find(id)?.Open(false);
                                break;
                            }
                    }
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[Rago] bad packet: " + e.Message); }
        }

        RemotePlayer GetRemote(ulong id, int seed)
        {
            if (Remotes.TryGetValue(id, out var rp) && rp != null) return rp;
            rp = RemotePlayer.Create(id, seed);
            rp.LastHeard = Time.time;
            // (3.84) named by the server straight away: a hacked game that never says hello isn't a nameless "Operator"
            if (NetHub.Backend is RelayBackend rb && rb.ServerName(id) is string sn) rp.DisplayName = sn;
            Remotes[id] = rp;
            return rp;
        }
    }
}

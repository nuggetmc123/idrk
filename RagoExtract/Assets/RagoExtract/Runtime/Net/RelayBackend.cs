using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Rago.Relay;
using UnityEngine;

namespace Rago
{
    /// <summary>
    /// Online play through our OWN game server (Server: RagoServer, on idrk.dev). Used instead of Photon whenever
    /// Resources/Rago/server.txt holds an address ("idrk.dev" or "idrk.dev:27015"); empty or missing = Photon as before.
    ///
    ///  * One connection to the server for the whole time the game runs. Being connected is the "lobby": invites reach you
    ///    straight away, and the server says how many players are online. No player limit.
    ///  * Rooms are what Photon called sessions: "rago_party_&lt;leader&gt;", "RagoMarket", raid queues
    ///    "rago_q_&lt;map&gt;[_n]_&lt;slot&gt;", all ending in the game version. The server picks each room's host (first in,
    ///    handed on when they leave), keeps the room's properties, and passes messages between the players in it.
    ///  * Events (shots, hits, items, trades) go over TCP (reliable, in order); movement, voice and raiders go over UDP
    ///    (the server copies each packet to everyone in the room). If UDP doesn't get through, they go over TCP too.
    ///  * The game's own messages and the system codes (go, host, callsign, party, follow-the-leader...) are the same as
    ///    with Photon, so everything above this file works unchanged.
    /// </summary>
    public class RelayBackend : MonoBehaviour, INetBackend
    {
        // =========================================================================================== config
        static string _addr; static bool _addrRead;
        public static string Address
        {
            get
            {
                if (_addrRead) return _addr;
                _addrRead = true;
                try
                {
                    var t = Resources.Load<TextAsset>("Rago/server");
                    var s = t != null ? t.text.Trim() : "";
                    foreach (var line in s.Split('\n')) { var l = line.Trim(); if (l.Length > 0 && !l.StartsWith("#")) { _addr = l; break; } }
                }
                catch { _addr = null; }
                return _addr;
            }
        }
        /// <summary>Our own server is set up (Resources/Rago/server.txt): Photon stays out of the way.</summary>
        public static bool Configured => !string.IsNullOrEmpty(Address);

        public static RelayBackend Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            if (!Configured) return;
            var go = new GameObject("RagoRelay");
            DontDestroyOnLoad(go);
            NetHub.Backend = Instance = go.AddComponent<RelayBackend>();
        }

        // ---- identity: a random key made once per install, and a hash of the device id (bans match either)
        static string PlayerKey
        {
            get
            {
                var k = PlayerPrefs.GetString("rago_player_key", "");
                if (k.Length < 16) { k = Guid.NewGuid().ToString("N"); PlayerPrefs.SetString("rago_player_key", k); PlayerPrefs.Save(); }
                return k;
            }
        }
        static string DeviceId
        {
            get
            {
                try
                {
                    var id = SystemInfo.deviceUniqueIdentifier;
                    if (string.IsNullOrEmpty(id) || id == SystemInfo.unsupportedIdentifier) return "";
                    using (var sha = System.Security.Cryptography.SHA256.Create())
                        return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes("rago:" + id))).Replace("-", "").Substring(0, 32);
                }
                catch { return ""; }
            }
        }

        // ---- moderation (MOD tab)
        public static bool IsMod { get; private set; }
        /// <summary>(3.76) The server says this is one of the owner's test accounts (tester tools). Never saved on the device.</summary>
        public static bool IsDev { get; private set; }
        /// <summary>(3.81) The owner gave this player the SPAWN menu (owner panel: "Give spawn menu"). Only the server says so.</summary>
        public static bool CanSpawn { get; private set; }
        /// <summary>(3.79) UNDERCOVER (MOD tab): a moderator who looks like everyone else - no MOD / OWNER / CC badge on the
        /// name tape, a plain dog tag, and live events they start say "by a moderator". The mod tools all still work.
        /// (3.80) And a DISGUISE: a made-up callsign, a random body and random clothes, new each time you go undercover -
        /// on your name tape, your dog tag, the kill feed and your body. Turn it off and your own callsign, body and
        /// clothes come straight back (your profile is never changed - only what's shown).
        /// Remembered on this headset; it only counts while the server says you're a moderator (or a test account).</summary>
        public static bool Undercover
        {
            get => (IsMod || IsDev) && PlayerPrefs.GetInt("rago_undercover", 0) == 1;
            set
            {
                PlayerPrefs.SetInt("rago_undercover", value ? 1 : 0);
                if (value) NewDisguise();
                else { PlayerPrefs.DeleteKey("rago_uc_name"); PlayerPrefs.DeleteKey("rago_uc_seed"); PlayerPrefs.DeleteKey("rago_uc_look"); }
                PlayerPrefs.Save();
                ShowDisguise();
            }
        }

        // ---- (3.80) the undercover disguise: what everyone else sees instead of your callsign, body and clothes
        static readonly string[] UcWords = { "Viper", "Ghost", "Rook", "Maverick", "Shadow", "Falcon", "Nomad", "Raven", "Blaze", "Hunter", "Wolf",
            "Fox", "Bandit", "Ranger", "Saber", "Cobra", "Phantom", "Titan", "Jinx", "Ace", "Duke", "Spike", "Echo", "Bolt", "Storm", "Frost",
            "Ember", "Pixel", "Nova", "Rocket", "Moose", "Badger", "Otter", "Panda", "Waffles", "Pickles", "Biscuit", "Noodle", "Turbo", "Gizmo",
            "Sarge", "Scout", "Chief", "Ziggy", "Mango", "Coco", "Taco", "Bean", "Dusty", "Rusty", "Tank", "Sparky", "Cricket", "Hawk", "Jester" };
        static string UcName => PlayerPrefs.GetString("rago_uc_name", "");
        static int UcSeed => PlayerPrefs.GetInt("rago_uc_seed", 0);
        static string UcLook => PlayerPrefs.GetString("rago_uc_look", "");
        /// <summary>The callsign everyone else sees (your own, or your undercover one).</summary>
        public static string ShownName => Undercover && UcName.Length > 0 ? UcName : Profile.Current != null ? Profile.Current.DisplayName : "Operator";
        /// <summary>The body (face, skin colour) everyone else sees.</summary>
        public static int ShownSeed => Undercover && UcSeed > 0 ? UcSeed : Profile.Current != null ? Profile.Current.outfitSeed : 7;
        /// <summary>The clothes everyone else sees.</summary>
        public static string ShownLook => Undercover && UcLook.Length > 0 ? UcLook : Cosmetics.Mine;

        /// <summary>A new undercover callsign (like "Rook27#4821"): a call word, sometimes a number, and a #tag.</summary>
        public static void NewUndercoverName()
        {
            string n = UcWords[UnityEngine.Random.Range(0, UcWords.Length)] + (UnityEngine.Random.value < 0.4f ? UnityEngine.Random.Range(2, 100).ToString() : "");
            PlayerPrefs.SetString("rago_uc_name", n + "#" + UnityEngine.Random.Range(1000, 10000));
        }
        static void NewDisguise()
        {
            NewUndercoverName();
            PlayerPrefs.SetInt("rago_uc_seed", UnityEngine.Random.Range(1, 99999));   // a different face and skin colour
            int C() => UnityEngine.Random.Range(0, Cosmetics.Colors.Length);
            PlayerPrefs.SetString("rago_uc_look", Cosmetics.Encode(new Cosmetics.Look
            {
                shirt = UnityEngine.Random.Range(0, Cosmetics.ShirtNone), shirtCol = C(), pants = UnityEngine.Random.Range(0, Cosmetics.PantsNone), pantsCol = C(),
                hat = UnityEngine.Random.Range(0, Cosmetics.Hats.Length), hatCol = C(), face = UnityEngine.Random.Range(0, Cosmetics.Faces.Length), shoes = 0, body = 0,
            }));
        }
        /// <summary>Put the disguise on (or take it off): your own body and hands, then tell everyone in the room.</summary>
        public static void ShowDisguise()
        {
            var pl = RagoGame.I != null ? RagoGame.I.Player : null;
            if (pl != null)
            {
                if (pl.Body != null && !pl.Dead) pl.Body.Revive();
                pl.HandL?.RebuildVisual(); pl.HandR?.RebuildVisual();
            }
            if (NetGame.Live) NetGame.I.Announce();
            Instance?.TellShownName();
        }

        /// <summary>(3.82) Tells the server (and anyone here with you) the callsign others should see: the undercover one,
        /// or your own. The server hands that name out instead of your real one, so nobody's RECENT list shows it.</summary>
        void TellShownName()
        {
            if (_link == null || !_link.Connected) return;
            _link.Send(new W(P.Undercover).Str(Undercover ? ShownName : "").Frame());
            foreach (var p in _peers) SendSys(p, 3, ShownName);
        }
        public static bool Banned { get; private set; }
        /// <summary>(3.58) The server said this version is too old: everything but your bunker is locked until you update.
        /// Remembered, so the game stays locked offline too (until the server takes this version again).</summary>
        public static bool Outdated
        {
            get { if (_outdated == null) { try { _outdated = PlayerPrefs.GetString("rago_outdated", "") == CurVer; } catch { _outdated = false; } } return _outdated.Value; }
            private set { _outdated = value; try { PlayerPrefs.SetString("rago_outdated", value ? CurVer : ""); PlayerPrefs.Save(); } catch { } }
        }
        static bool? _outdated;
        static bool _toldOutdated;
        public static string NeedVersion = "";
        static string CurVer { get { try { return PatchNotes.All[0].version; } catch { return ""; } } }
        public static string LastModReply = "";

        /// <summary>(3.80) What the server knows about a player, for the moderator's pointer: money and XP (and raid stats)
        /// from the last save its anti-cheat checked. known = false: nothing saved on the server for them yet.</summary>
        public class ModInfoData { public bool known; public int money, xp, raids, kills, age, played = -2; public string where = ""; public float at; }   // where: (3.84) "in a raid: PINEWOOD, 6 players", "offline"...   // played: (3.84) seconds on the server, -1 unknown, -2 the server doesn't send it yet
        public static readonly Dictionary<string, ModInfoData> ModInfos = new Dictionary<string, ModInfoData>(StringComparer.OrdinalIgnoreCase);
        /// <summary>(3.80) Badges the server says each player in your raid / Market really has (bits: 1 owner, 2 moderator,
        /// 4 creator). A badge a player's game claims is only drawn if it's here - a hacked copy can't give itself one.</summary>
        public static readonly Dictionary<ulong, byte> VerifiedBadges = new Dictionary<ulong, byte>();
        public static byte BadgesOf(ulong id) => VerifiedBadges.TryGetValue(id, out var b) ? b : (byte)0;
        readonly Dictionary<string, float> _modInfoAsked = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Ask the server about a player (moderators only - it doesn't answer anyone else). At most every 5 s each.</summary>
        public void AskModInfo(string name)
        {
            if (_link == null || !_link.Connected || string.IsNullOrEmpty(name)) return;
            if (_modInfoAsked.TryGetValue(name, out var t) && Time.unscaledTime - t < 5f) return;
            _modInfoAsked[name] = Time.unscaledTime;
            _link.Send(new W(P.ModInfo).Str(name).Frame());
        }

        Action<List<string>> _searchCb; int _searchId;
        /// <summary>Callsigns matching what's typed (online players first, then anyone who's played here).</summary>
        public void Search(string q, Action<List<string>> cb)
        {
            if (_link == null || !_link.Connected || string.IsNullOrWhiteSpace(q)) { cb?.Invoke(new List<string>()); return; }
            _searchCb = cb;
            _link.Send(new W(P.Search).Str(q.Trim()).I32(++_searchId).Frame());
        }
        // ---- black market on the server (shops stay open while their owner is offline)
        public class ServerShop { public string key, name; public bool online; public readonly List<ShopEntry> entries = new List<ShopEntry>(); }
        Action<List<ServerShop>> _shopsCb; int _shopsId;
        readonly Dictionary<string, Action<bool, string>> _buyCb = new Dictionary<string, Action<bool, string>>();
        readonly Dictionary<int, Action<bool>> _unlistCb = new Dictionary<int, Action<bool>>();
        public bool MarketReady => _link != null && _link.Connected && _welcomed;
        bool _welcomed;
        public void ShopPut(List<ShopEntry> mine)
        {
            if (!MarketReady) return;
            // (3.80) a listing too big to send (a stack of full rolled-up bags from before 3.80) is left off the shop
            var ok = new List<(ShopEntry e, string j)>();
            foreach (var e in mine) { if (ok.Count >= 40) break; string j = JsonUtility.ToJson(e.item); if (j.Length <= 60000) ok.Add((e, j)); }
            var w = new W(P.ShopPut).U16(ok.Count);
            foreach (var (e, j) in ok) w.I32(e.id).Str(j).I32(e.price).Str(e.want ?? "");
            _link.Send(w.Frame());
        }
        public void ShopGet(Action<List<ServerShop>> cb) { if (!MarketReady) return; _shopsCb = cb; _link.Send(new W(P.ShopGet).I32(++_shopsId).Frame()); }
        public void ShopBuy(string sellerKey, int entryId, int price, List<string> offers, Action<bool, string> cb)
        {
            if (!MarketReady) { cb?.Invoke(false, "Not connected"); return; }
            _buyCb[sellerKey + "/" + entryId] = cb;
            var w = new W(P.ShopBuy).Str(sellerKey).I32(entryId).I32(price).U16(offers != null ? offers.Count : 0);
            if (offers != null) foreach (var o in offers) w.Str(o);
            _link.Send(w.Frame());
        }
        public void ShopUnlist(int entryId, Action<bool> cb) { if (!MarketReady) { cb?.Invoke(false); return; } _unlistCb[entryId] = cb; _link.Send(new W(P.ShopUnlist).I32(entryId).Frame()); }

        /// <summary>A moderator's ban / unban / wipe / kick (3.76: applied straight away by the server, no owner approval;
        /// hours = ban length, 0 = permanent).</summary>
        public void ModRequest(byte act, string target, string reason, int hours, bool ip = false)
        {
            if (_link == null || !_link.Connected) { LastModReply = "Not connected to the server."; return; }
            _link.Send(new W(P.ModReq).U8(act).Str(target ?? "").Str(reason ?? "").I32(hours).Bool(ip).Frame());   // (3.84) + IP on the end
            LastModReply = "Sending...";
        }

        /// <summary>A moderator starts a live event for everyone (kind 0 = stop the one running).</summary>
        public void StartEvent(byte kind, int minutes)
        {
            if (_link == null || !_link.Connected) { LastModReply = "Not connected to the server."; return; }
            _link.Send(new W(P.EventReq).U8(kind).I32(minutes).Bool(Undercover).Frame());   // (3.79) undercover: "by a moderator"
            LastModReply = "Sending...";
        }

        static void HostPort(out string host, out int port)
        {
            host = Address.Trim(); port = P.Port;
            int c = host.LastIndexOf(':');
            if (c > 0 && host.IndexOf(':') == c && int.TryParse(host.Substring(c + 1), out var p)) { port = p; host = host.Substring(0, c); }
        }

        // =========================================================================================== state
        RelayLink _link;
        string _status = "Offline";
        bool _ready, _wantOnline;
        float _retryT;
        string _room;                       // the room we're in, or null
        string _sessionKind = "";
        readonly Dictionary<string, string> _props = new Dictionary<string, string>();
        readonly List<ulong> _peers = new List<ulong>();
        readonly Dictionary<ulong, string> _names = new Dictionary<ulong, string>();
        /// <summary>(3.84) Each player's callsign as the SERVER has it (room lists, PeerName) - not what their own game claims.</summary>
        readonly Dictionary<ulong, string> _srvNames = new Dictionary<ulong, string>();
        /// <summary>(3.84) The server sends PeerName (so its names stay right when someone goes undercover mid-raid).</summary>
        public static bool ServerNamesOn;
        /// <summary>(3.84) The callsign the server has for this player in your room, or null.</summary>
        public string ServerName(ulong id) => _srvNames.TryGetValue(id, out var n) && !string.IsNullOrEmpty(n) && n != "?" ? n : null;
        readonly Dictionary<ulong, string> _peerParty = new Dictionary<ulong, string>();
        readonly Dictionary<ulong, float> _lastHeard = new Dictionary<ulong, float>();
        ulong _hostId;
        int _online = -1;

        /// <summary>(3.76) Tell the server's anti-cheat what the game's own checks caught (queued until we're connected).</summary>
        public static void ReportCheat(string what, string detail)
        {
            var me = NetHub.Backend as RelayBackend;
            if (me != null && me._link != null && me._link.Connected && me._welcomed) me._link.Send(new W(P.AcReport).Str(what ?? "").Str(detail ?? "").Frame());
            else if (_acQueue.Count < 8) _acQueue.Add((what, detail));
        }
        static readonly List<(string what, string detail)> _acQueue = new List<(string, string)>();
        void FlushCheatReports()
        {
            if (_acQueue.Count == 0 || _link == null || !_link.Connected) return;
            foreach (var q in _acQueue) _link.Send(new W(P.AcReport).Str(q.what ?? "").Str(q.detail ?? "").Frame());
            _acQueue.Clear();
        }

        /// <summary>(3.81) Tell the server something was made with the tester tools (an item, ammo, an NPC, a cart...): the
        /// owner sees every spawn on the owner panel and gets a message in the game. Kept until we're connected.</summary>
        public static void ReportSpawn(string what)
        {
            string where = RagoGame.I == null ? "" : RagoGame.I.Area == Area.Raid && RagoGame.I.Map != null ? (RagoGame.I.Map.DisplayName ?? RagoGame.I.Map.Id ?? "raid") : RagoGame.I.Area.ToString();
            var me = NetHub.Backend as RelayBackend;
            if (me != null && me._link != null && me._link.Connected && me._welcomed) me._link.Send(new W(P.SpawnLog).Str(what ?? "").Str(where ?? "").Frame());
            else if (_spawnQueue.Count < 30) _spawnQueue.Add((what, where));
        }
        static readonly List<(string what, string where)> _spawnQueue = new List<(string, string)>();
        void FlushSpawnReports()
        {
            if (_spawnQueue.Count == 0 || _link == null || !_link.Connected) return;
            foreach (var q in _spawnQueue) _link.Send(new W(P.SpawnLog).Str(q.what ?? "").Str(q.where ?? "").Frame());
            _spawnQueue.Clear();
        }

        public string Status => _status;
        public bool Ready => _ready;
        public bool InSession => _room != null && _link != null && _link.Connected;
        public bool IsHost => InSession && _hostId == LocalId;
        public ulong LocalId => _link != null ? _link.Id : 0;
        public ulong HostId => _hostId;
        public string SessionId => _room ?? "";
        public IReadOnlyList<ulong> Peers => _peers;
        public bool FastBroadcast => InSession;   // one copy to the server, it copies to everyone
        /// <summary>(3.82) The fast lane goes over UDP (not queued behind everything else on the TCP line).</summary>
        public bool UdpOk => _link != null && _link.Connected && _link.UdpOk;
        public event Action<ulong, byte[]> OnData;
        public event Action<ulong> OnPeerJoined;
        public event Action<ulong> OnPeerLeft;
        public event Action OnDisconnected;
        public event Action OnPartyChanged;
        public event Action<string> OnPartyQueue;
        public event Action OnPartyQueueCancelled;
        public event Action<string> OnMetPlayer;

        static string MyName() => Profile.Current != null ? Profile.Current.DisplayName : "Operator";
        static string Key(string callsign) => (callsign ?? "").Trim().ToLowerInvariant();
        static string Ver { get { try { return "_v" + PatchNotes.All[0].version.Replace('.', '_'); } catch { return ""; } } }
        static int Fnv(string s) { unchecked { int h = (int)2166136261; foreach (char c in s ?? "") h = (h ^ c) * 16777619; return h & 0x7fffffff; } }

        // =========================================================================================== log
        static readonly List<string> _log = new List<string>();
        static void Log(string s, bool warn = false)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + " " + s;
            _log.Add(line); while (_log.Count > 12) _log.RemoveAt(0);
            if (warn) Debug.LogWarning("[Rago] " + s); else Debug.Log("[Rago] " + s);
        }

        public string DebugInfo
        {
            get
            {
                var sb = new System.Text.StringBuilder();
                float now = Time.realtimeSinceStartup;
                sb.Append("NETWORK  v").Append(Ver.Replace("_v", "").Replace('_', '.')).Append("  server ").Append(Address).Append('\n');
                if (AntiCheat.Fingerprint.Length > 0) sb.Append("build signature ").Append(AntiCheat.Fingerprint.Substring(0, 16)).Append("...").Append(AntiCheat.Tampered ? "  MODIFIED" : "").Append('\n');
                sb.Append(_status).Append(_link != null && _link.Connected ? (_link.UdpOk ? "  UDP ok" : "  UDP blocked (all TCP)") : "").Append('\n');
                if (InSession)
                {
                    sb.Append("room ").Append(_room).Append(" (").Append(_sessionKind).Append(")\n");
                    sb.Append("me #").Append(LocalId).Append(IsHost ? "  HOST" : "  host #" + _hostId).Append("  rtt ").Append((_rtt * 1000f).ToString("0")).Append("ms  server ").Append((_serverRtt * 1000f).ToString("0")).Append("ms\n");
                    foreach (var p in _peers)
                        sb.Append(" #").Append(p).Append(' ').Append(_names.TryGetValue(p, out var n) ? n : "?")
                          .Append("  heard ").Append(_lastHeard.TryGetValue(p, out var h) ? (now - h).ToString("0.0") + "s" : "never").Append('\n');
                }
                else sb.Append(_link != null && _link.Connected ? "connected (invites can reach you)\n" : "not connected\n");
                if (_partyCode != null) sb.Append("party ").Append(_partyCode).Append(_inPartySession ? " (together)" : " (apart)").Append('\n');
                if (_link != null) sb.Append("sent ").Append(_link.SentBytes / 1024).Append(" KB  got ").Append(_link.ReceivedBytes / 1024).Append(" KB\n");
                sb.Append("-- log --\n");
                foreach (var l in _log) sb.Append(l).Append('\n');
                return sb.ToString();
            }
        }

        // =========================================================================================== connection
        public void Init(Action<bool> done)
        {
            // (3.76) a copy that fails the signature check is NOT locked out of online play any more: a build signed with
            // another key (built on a different PC, a store re-sign) locked every real player out with "this copy has been
            // modified". It's reported to the owner panel's ANTI-CHEAT list instead (GameGuard), and the server's own checks
            // (saves, tester-only actions, keys, bans) do the real work
            if (AntiCheat.Tampered) Log("signature check: " + AntiCheat.Why + " - online play stays on, reported to the server", true);
            _wantOnline = true;
            Connect();
            done?.Invoke(true);   // "online" from the start: the connection comes up in the background
        }

        /// <summary>(3.77) A callsign has been picked. Until then the game stays offline: the server bans anyone playing as
        /// OPERATOR (the name every game starts with), so going online on the welcome screen would get a new player banned.</summary>
        /// <summary>(3.77) The ID terminal asking the server whether a callsign is free: 1 = waiting, 2 = free, 3 = refused
        /// (RefusedName / RefusedWhy say which and why).</summary>
        public static int NameCheck;
        public static string RefusedName = "", RefusedWhy = "";
        /// <summary>(3.77) True while the game is trying to reach the server (so the ID terminal waits for its answer).</summary>
        public static bool TryingOnline { get { var b = Instance; return b != null && b._wantOnline && !Banned && !_toldOutdated && (b._link == null || !b._link.Failed); } }
        static bool Named { get { var p = Profile.Current; return p != null && p.nameSet && !Profile.NeedsName(p.name); } }

        void Connect()
        {
            if (_link != null) { _link.Close(); _link = null; }
            if (!Named) { _status = "Pick a callsign to go online"; return; }   // Update() connects once you have
            HostPort(out var host, out var port);
            _status = "Connecting to " + host + "...";
            _ready = true;
            _link = new RelayLink();
            _helloName = MyName(); _helloAccount = MetaPlatform.AccountCode;
            _link.Connect(host, port, _helloName, Ver, PlayerKey, DeviceId, _helloAccount);
            Log("connecting to " + host + ":" + port);
        }

        void Update()
        {
            if (_link == null) { if (_wantOnline && !Banned && !_toldOutdated && Named) Connect(); return; }   // (3.77) the callsign was just picked
            // what arrived from the server
            int n = 0;
            while (n++ < 2000 && _link.Inbox.TryDequeue(out var m))
            {
                try { Handle(m); } catch (Exception e) { Debug.LogWarning("[Rago] server message " + m.Type + ": " + e.Message); }
            }
            float now = Time.realtimeSinceStartup;
            // lost the server (or never reached it): try again every 5 s
            if (!_link.Connected)
            {
                if (_link.Failed && _wantOnline && !Banned && !_toldOutdated && now > _retryT)
                {
                    if (_retryT > 0f) Log("server: " + _link.Error, true);
                    _status = "Can't reach the game server (" + _link.Error + ") - retrying";
                    _retryT = now + 5f;
                    Connect();
                }
                return;
            }
            _keepT -= Time.unscaledDeltaTime;
            if (_keepT <= 0f)
            {
                _keepT = 1f; _link.KeepAlive(); _link.Send(new W(P.Ping).F32(now).Frame());
                // (3.73) a save happened: push it up a few seconds after the last change (so a burst of saves is one upload)
                if (_cloudSynced && Profile.CloudDirty && _cloudPushT < 0f) _cloudPushT = now + 4f;
                if (_cloudPushT >= 0f && now >= _cloudPushT) PushCloud();
                // the profile (callsign) was picked after we connected: tell the server, so invites by callsign find us
                if (MyName() != _helloName) { _helloName = MyName(); _helloAccount = MetaPlatform.AccountCode; _link.Send(new W(P.Hello).Str(_helloName).Str(Ver).Str(PlayerKey).Str(DeviceId).Str(_helloAccount).Frame()); }
                // (3.84) Meta told us the account after we connected: just that (a hello again would re-fetch the cloud save)
                if (_welcomed && MetaPlatform.AccountCode != _helloAccount) { _helloAccount = MetaPlatform.AccountCode; _link.Send(new W(P.Account).Str(_helloAccount).Frame()); }
            }
            if (!InSession) return;
            Tick(now);
        }
        float _keepT, _serverRtt;
        string _helloName, _helloAccount = "";

        // (3.73) CLOUD SAVE: the profile lives on the server. We fetch it on connect; if the server's copy is newer we take
        // it (and reload the bunker), otherwise we push ours up. Later saves push up, a few seconds after the last change.
        bool _cloudSynced; float _cloudPushT = -1f;
        void OnCloud(bool has, int rev, byte[] blob)
        {
            var me = Profile.Current;
            if (me == null) { _cloudSynced = true; return; }
            Profile cloud = has && blob != null && blob.Length > 0 ? Profile.FromSealed(blob) : null;
            // (3.77) sent while we're playing (not the fetch on connect): the server's anti-cheat put a number back. Take just
            // those numbers - reloading the whole profile sent you to your bunker in the middle of the Market or a sale
            if (_cloudSynced && cloud != null)
            {
                // (taken even if we've saved again since - otherwise the next upload carries the old numbers and is caught again)
                Log("the server corrected this save (money $" + me.Money + " -> $" + cloud.Money + ")", true);
                me.Money = cloud.Money; me.xp = cloud.xp; me.raids = cloud.raids; me.extracts = cloud.extracts; me.kills = cloud.kills;
                me.cloudRev = Mathf.Max(me.cloudRev, cloud.cloudRev);
                try { me.SaveLocalOnly(); } catch { }
                return;
            }
            // (3.76) a profile converted from an old plain-text save never beats the server's copy
            if (cloud != null && (cloud.cloudRev > me.cloudRev || me.fromPlainText))
            {
                // the server has a newer profile (another device, a reinstall, or a wiped edit): take it
                Log("cloud save is newer (rev " + cloud.cloudRev + " vs " + me.cloudRev + ") - loading it", true);
                Profile.AdoptFromCloud(cloud);
            }
            else
            {
                // ours is newest (or the server has none yet): upload it
                me.fromPlainText = false;   // (3.76) the server had nothing to compare it with: it's the real one from now on
                PushCloud();
            }
            _cloudSynced = true;
        }
        void PushCloud()
        {
            var me = Profile.Current; if (me == null || _link == null || !_link.Connected) return;
            var blob = me.ToSealed(); if (blob == null) return;
            _link.Send(new W(P.CloudPut).I32(me.cloudRev).Bytes(blob).Frame());
            Profile.CloudDirty = false; _cloudPushT = -1f;
        }

        void Handle(RelayLink.Msg m)
        {
            var r = new R(m.Body);
            switch (m.Type)
            {
                case P.Welcome:
                    r.U64(); r.U32(); _online = r.I32();
                    _status = "Online (Rago server)";
                    _retryT = 0f;
                    _welcomed = true;
                    if (NameCheck == 1) NameCheck = 2;   // (3.77) the callsign just picked is free
                    if (Outdated) Outdated = false;   // the server takes this version (again)
                    _cloudSynced = false; _link.Send(new W(P.CloudGet).Frame());   // (3.73) fetch my cloud save
                    FlushCheatReports();   // (3.76) anything the game's cheat checks caught while offline
                    FlushSpawnReports();   // (3.81) anything spawned with the tester tools while offline
                    Shops.PushToServer();   // our black market shop, as it is now
                    Log("connected to the game server as #" + _link.Id + " (" + _online + " online)");
                    if (_partyCode != null && _room == null) RejoinParty();
                    break;
                case P.Online: _online = r.I32(); break;
                case P.CloudData:
                {
                    bool has = r.Bool(); int rev = r.I32(); var blob = r.Bytes();
                    OnCloud(has, rev, blob);
                    break;
                }
                case P.ShopsIn:
                {
                    int id = r.I32(); int n = r.U16(); var list = new List<ServerShop>();
                    for (int i = 0; i < n; i++)
                    {
                        var sh = new ServerShop { key = r.Str(), name = r.Str(), online = r.Bool() }; int cnt = r.U16();
                        for (int k = 0; k < cnt; k++) { var e = new ShopEntry { id = r.I32(), item = MarketNet.Data(r.Str()), price = r.I32(), want = r.Str() }; if (e.item != null) sh.entries.Add(e); }
                        list.Add(sh);
                    }
                    if (id == _shopsId) { var cb = _shopsCb; _shopsCb = null; cb?.Invoke(list); }
                    break;
                }
                case P.BuyResult:
                {
                    int eid = r.I32(); string sk = r.Str(); bool ok = r.Bool(); string txt = r.Str();
                    if (_buyCb.TryGetValue(sk + "/" + eid, out var cb)) { _buyCb.Remove(sk + "/" + eid); cb?.Invoke(ok, txt); }
                    break;
                }
                case P.UnlistResult:
                {
                    int eid = r.I32(); bool ok = r.Bool();
                    if (_unlistCb.TryGetValue(eid, out var cb)) { _unlistCb.Remove(eid); cb?.Invoke(ok); }
                    break;
                }
                case P.ShopSold:
                {
                    int eid = r.I32(), money = r.I32(); string buyer = r.Str(); int n = r.U16(); var items = new List<string>();
                    for (int i = 0; i < n; i++) items.Add(r.Str());
                    Shops.OnServerSold(eid, money, buyer, items);
                    break;
                }
                case P.Role:
                {
                    bool wasUc = Undercover;
                    IsMod = r.U8() == 1;
                    IsDev = r.More && r.Bool();   // (3.76) a test account: only the server can say so
                    bool couldSpawn = CanSpawn;
                    CanSpawn = r.More && r.Bool();   // (3.81) the owner gave this player the spawn menu
                    if (CanSpawn && !couldSpawn && !IsDev) RagoGame.I?.Player?.Toast("You've been given the SPAWN menu - it's in the MOD tab of your menu");
                    // (3.82) god mode and invisible are test-account tools: anyone else has them switched off straight away
                    // (the moment the spawn menu or moderator role is taken away too)
                    if (!Spectator.IsTestAccount)
                    {
                        var vit = RagoGame.I != null && RagoGame.I.Player != null ? RagoGame.I.Player.Vitals : null;
                        if (vit != null) vit.God = false;
                        Tester.Invisible = false;
                    }
                    if (couldSpawn && !CanSpawn && !IsDev) RagoGame.I?.Player?.Toast("The SPAWN menu was taken away");
                    Log(IsMod ? "you're a moderator (MOD tab in the menu)" : "moderator role removed");
                    if (IsMod) RagoGame.I?.Player?.Toast("You're a moderator - the MOD tab is in your menu");
                    if (Undercover != wasUc) ShowDisguise();   // (3.80) the undercover disguise goes on (or off) once the server says who you are
                    else if (Undercover) TellShownName();   // (3.82) reconnected undercover: the server needs the made-up name again
                    break;
                }
                case P.Outdated:
                {
                    NeedVersion = r.More ? r.Str() : "";
                    Outdated = true; _toldOutdated = true;
                    _status = "OUTDATED VERSION (" + CurVer + "): playing offline - update to " + (NeedVersion.Length > 0 ? NeedVersion + " or newer" : "the latest version") + " to play online";
                    Log(_status, true);
                    RagoGame.I?.OutdatedLock();
                    break;
                }
                case P.Banned:
                {
                    string why = r.Str();
                    Banned = true; _wantOnline = false;
                    _status = "BANNED from online play: " + why;
                    Log(_status, true);
                    RagoGame.I?.Player?.Hud?.Center("BANNED FROM ONLINE PLAY\n<size=34>" + why + "</size>", 8f);
                    break;
                }
                case P.AttestAsk:
                {
                    // (3.78) the server's STORE CHECK: get Meta's signed token for its one-time code and send it back
                    string nonce = r.Str();
                    var link = _link;
                    MetaPlatform.IntegrityToken(nonce, (tok, err) =>
                    {
                        if (link != _link || link == null || !link.Connected) return;   // reconnected meanwhile: the server asks again
                        link.Send(new W(P.Attest).Str(tok ?? "").Str(err ?? "").Frame());
                        if (!string.IsNullOrEmpty(err)) Log("store check: couldn't get a token (" + err + ")");
                    });
                    break;
                }
                case P.NameRefused:
                {
                    // (3.77) someone else already has this callsign (or it isn't allowed): back to the ID terminal to pick
                    // another. The server closes the connection; once a new callsign is picked, Update() connects again
                    string nm = r.Str(), why = r.More ? r.Str() : "that callsign can't be used";
                    RefusedName = nm; RefusedWhy = why;
                    if (NameCheck == 1) NameCheck = 3;
                    var pf = Profile.Current;
                    if (pf != null && pf.nameSet) { pf.nameSet = false; pf.Save(); }
                    _status = "Pick a new callsign to go online (" + why + ")";
                    Log("callsign refused: " + why, true);
                    var g = RagoGame.I;
                    if (g != null && g.Area != Area.Welcome)
                    {
                        g.Player?.Hud?.Center("PICK A NEW CALLSIGN\n<size=34>" + why + ".\nCallsigns are one per player - pick a new one at the ID terminal.</size>", 8f);
                        if (!RagoGame.Travelling && (g.Area == Area.Bunker || g.Area == Area.Market)) g.GoTo(Area.Welcome);   // (in a raid: after it)
                    }
                    break;
                }
                case P.Wipe:
                {
                    Log("your progress was wiped by a moderator", true);
                    Profile.Current?.Wipe();
                    RagoGame.I?.Player?.Hud?.Center("YOUR PROGRESS WAS WIPED\n<size=34>by a moderator</size>", 6f);
                    if (RagoGame.I != null && (RagoGame.I.Area == Area.Bunker || RagoGame.I.Area == Area.Market)) { RagoGame.SkipHubSave = true; RagoGame.I.GoTo(Area.Bunker); }   // reload the (now empty) bunker without saving the old one back
                    break;
                }
                case P.Kicked:
                {
                    string why = r.Str();
                    Log("kicked: " + why, true);
                    ClearRoom();
                    // (3.76) a moderator's kick works wherever you are online (Market or raid): back to your bunker
                    RagoGame.I?.Player?.Hud?.Center("KICKED BY A MODERATOR\n<size=34>" + why + "</size>", 6f);
                    if (RagoGame.I != null && RagoGame.I.Area != Area.Bunker) RagoGame.I.GoTo(Area.Bunker);
                    break;
                }
                case P.ModReply: LastModReply = r.Str(); RagoGame.I?.Player?.Toast(LastModReply); break;
                case P.Badges:   // (3.80) who here really has a badge (only those are drawn on name tapes)
                {
                    int n = r.U16();
                    VerifiedBadges.Clear();
                    for (int i = 0; i < n; i++) { ulong id = r.U64(); VerifiedBadges[id] = r.U8(); }
                    NetGame.I?.BadgesChanged();
                    break;
                }
                case P.ModInfoIn:   // (3.80) a player's level and money, for the moderator's pointer
                {
                    string n = r.Str(); var d = new ModInfoData { known = r.Bool(), at = Time.unscaledTime };
                    if (d.known) { d.money = r.I32(); d.xp = r.I32(); d.raids = r.I32(); d.kills = r.I32(); d.age = r.I32(); }
                    if (r.More) d.played = r.I32();   // (3.84) playtime, from a 3.84+ server
                    if (r.More) d.where = r.Str();    // (3.84) where they are right now
                    ModInfos[n] = d;
                    break;
                }
                case P.Gift:
                {
                    string id = r.Str(), note = r.Str();
                    if (id == "skin_beta")
                    {
                        // the BETA TESTER skin: unlocked at the paint booth (a gift - it stays through season resets)
                        var pf = Profile.Current;
                        if (pf != null) { pf.dlc ??= new System.Collections.Generic.List<string>(); if (!pf.dlc.Contains("beta")) pf.dlc.Add("beta"); pf.Save(); }
                        Sfx.UI(Synth.Ding(), 0.6f);
                        RagoGame.I?.Player?.Hud.Center("BETA TESTER SKIN\n<size=40>" + note + "\nPaint it on any gun at the booth in your bunker.</size>", 6f);
                        break;
                    }
                    if (id == "skin_cc")
                    {
                        // (3.58) the CREATOR skin for content creators: unlocked at the paint booth, kept through season resets
                        var pf = Profile.Current;
                        if (pf != null) { pf.dlc ??= new System.Collections.Generic.List<string>(); if (!pf.dlc.Contains("cc")) pf.dlc.Add("cc"); pf.creator = true; pf.Save(); }
                        Sfx.UI(Synth.Ding(), 0.6f);
                        RagoGame.I?.Player?.Hud.Center("CREATOR SKIN\n<size=40>" + note + "\nPaint it on any gun at the booth in your bunker.</size>", 6f);
                        break;
                    }
                    // (3.78) the UwU skin and the owner's own skin: unlocked at the paint booth, kept through season resets
                    if (id == "skin_uwu" || id == "skin_owner")
                    {
                        bool uwu = id == "skin_uwu";
                        var pf = Profile.Current;
                        if (pf != null) { pf.dlc ??= new System.Collections.Generic.List<string>(); string pk = uwu ? "uwu" : "owner"; if (!pf.dlc.Contains(pk)) pf.dlc.Add(pk); pf.Save(); }
                        Sfx.UI(Synth.Ding(), 0.6f);
                        RagoGame.I?.Player?.Hud.Center((uwu ? "UWU SKIN" : "OWNER SKIN") + "\n<size=40>" + note + "\nPaint it on any gun at the booth in your bunker.</size>", 6f);
                        break;
                    }
                    if (id == "skins_all")
                    {
                        // (3.78) EVERY gun skin in the game, unlocked at the paint booth (wheel, DLC, vault, quest and gift skins)
                        var pf = Profile.Current;
                        int n = 0;
                        if (pf != null)
                        {
                            pf.skins ??= new System.Collections.Generic.List<string>();
                            foreach (var s in GunSkins.All) if (s.mat != null && !pf.skins.Contains(s.id)) { pf.skins.Add(s.id); n++; }
                            pf.Save();
                        }
                        Sfx.UI(Synth.Ding(), 0.6f);
                        RagoGame.I?.Player?.Hud.Center("ALL SKINS UNLOCKED\n<size=40>" + note + "\n" + n + " new gun skins - paint them on at the booth in your bunker.</size>", 7f);
                        break;
                    }
                    if (id == "badge_owner")
                    {
                        // (3.78) the OWNER badge: gold name tape with a crown (everyone sees it), gold dog tag
                        var pf = Profile.Current;
                        if (pf != null) { pf.owner = true; pf.Save(); }
                        Sfx.UI(Synth.Ding(), 0.6f);
                        RagoGame.I?.Player?.Hud.Center("OWNER BADGE\n<size=40>A gold name tape with a crown, and a gold dog tag.</size>", 6f);
                        break;
                    }
                    if (id.StartsWith("pet_") && BunkerPets.Known(id.Substring(4)))
                    {
                        // (3.78) a pet from the owner (the giraffe; 3.80: the seal, peanut, elephant, lion, snail, ferret, axolotl):
                        // it's yours, and it's the pet that's out in your bunker now (BunkerPets brings it out in a moment)
                        string kind = id.Substring(4);
                        BunkerPets.Give(kind);
                        Sfx.UI(Synth.Ding(), 0.6f);
                        var gm = RagoGame.I;
                        bool here = gm != null && !RagoGame.Travelling && gm.Area == Area.Bunker && gm.Map is BunkerMap;
                        string what = kind == "peanut" ? "A PET PEANUT" : kind == "elephant" || kind == "axolotl" ? "AN " + kind.ToUpper() : "A PET " + kind.ToUpper();
                        gm?.Player?.Hud.Center("YOU GOT " + what + "\n<size=40>" + note + "\n" + (here ? "It's in your bunker now." : "It'll be in your bunker when you get home.")
                            + (BunkerPets.IsTogether(kind) ? "\nIt's out with all your other animals."   // (3.80) the six are all out at once
                                                           : "\nSwitch pets any time: menu > SETTINGS > MORE > MORE") + "</size>", 8f);
                        break;
                    }
                    if (id != "cc_trophy" || Db.Get(id) == null) break;   // only what the owner hands out
                    if (Profile.Current != null) Profile.Current.creator = true;   // a content creator: red name tape + CC badge for everyone to see
                    Profile.Deliver(new ItemData(id), note);
                    RagoGame.I?.Player?.Toast("You got the " + Db.Get(id).name + "! It's waiting on the Deliveries screen in your bunker.");
                    break;
                }
                case P.WatchOn: case P.WatchOff: break;   // the owner's Watch feature was removed: an older server's requests are ignored
                case P.Rename:
                {
                    // the owner changed our callsign (the #tag stays): the next keep-alive tells the server the new name
                    string nn = r.Str().Trim().ToUpperInvariant();
                    var pf = Profile.Current;
                    if (pf == null || nn.Length < IdTerminal.MinLen || nn.Length > IdTerminal.MaxLen) break;
                    bool okName = true; foreach (var ch in nn) if (!(ch >= 'A' && ch <= 'Z') && !(ch >= '0' && ch <= '9') && ch != '_') okName = false;
                    if (!okName) break;   // (the owner may give a reserved-looking name; only the characters are checked)
                    string was = pf.DisplayName;
                    pf.name = nn; pf.nameSet = true; pf.Save();
                    RagoGame.I?.Player?.Toast("Your callsign is now " + pf.DisplayName + " (was " + was + ")");
                    Log("callsign changed by the owner: " + was + " -> " + pf.DisplayName);
                    break;
                }
                case P.EventIn: { byte k = r.U8(); int secs = r.I32(); string by = r.Str(); LiveEvent.Set(k, secs, by); break; }
                case P.Found:
                {
                    int id = r.I32(); int cnt = r.U16(); var names = new List<string>();
                    for (int i = 0; i < cnt; i++) names.Add(r.Str());
                    if (id == _searchId) { var cb = _searchCb; _searchCb = null; cb?.Invoke(names); }
                    break;
                }
                case P.Pong: { float sent = r.F32(); _serverRtt = Mathf.Max(0f, Time.realtimeSinceStartup - sent); break; }
                case P.Joined:
                {
                    string room = r.Str(); ulong host = r.U64(); var props = r.Dict(); int cnt = r.U16();
                    _room = room; _hostId = host;
                    _props.Clear(); foreach (var kv in props) _props[kv.Key] = kv.Value;
                    _sessionKind = _props.TryGetValue("kind", out var k) ? k : "";
                    for (int i = 0; i < cnt; i++) { ulong id = r.U64(); string nm = r.Str(); AddPeer(id, nm); }
                    Log("joined " + room + " (" + (_peers.Count + 1) + " here" + (IsHost ? ", host" : "") + ")");
                    _join?.TrySetResult(true); _join = null;
                    break;
                }
                case P.JoinFail:
                {
                    string room = r.Str(), why = r.Str();
                    Log("couldn't join " + room + ": " + why, why != "not found");
                    _join?.TrySetResult(false); _join = null;
                    break;
                }
                case P.PeerJoin: { ulong id = r.U64(); string nm = r.Str(); if (_room != null) AddPeer(id, nm); break; }
                case P.PeerName:   // (3.84) the server's callsign for someone here (or us): it wins over what their game claims
                {
                    ulong id = r.U64(); string nm = r.Str();
                    ServerNamesOn = true;
                    if (id == LocalId || string.IsNullOrEmpty(nm) || !_peers.Contains(id)) break;
                    _srvNames[id] = nm;
                    SetName(id, nm);
                    NetGame.I?.PeerRenamed(id, nm);
                    break;
                }
                case P.PeerLeft: RemovePeer(r.U64()); break;
                case P.Host:
                    _hostId = r.U64();
                    if (IsHost) foreach (var p in _peers) SendSys(p, 2, "host");
                    break;
                case P.Props:
                {
                    string room = r.Str(); var d = r.Dict();
                    if (room != _room) break;
                    _props.Clear(); foreach (var kv in d) _props[kv.Key] = kv.Value;
                    break;
                }
                case P.DataIn: { ulong from = r.U64(); var data = r.Bytes(); Got(from, data); break; }
                case P.FastIn:
                {
                    if (m.From != 0) { Got(m.From, m.Body); break; }   // over UDP: the body is the data
                    ulong from = r.U64(); var data = r.Bytes(); Got(from, data); break;
                }
                case P.Rooms:
                {
                    int id = r.I32(); int cnt = r.U16();
                    var list = new List<RoomInfo>();
                    for (int i = 0; i < cnt; i++) list.Add(new RoomInfo { name = r.Str(), players = r.U8(), max = r.U8(), props = r.Dict() });
                    if (_lists.TryGetValue(id, out var tcs)) { _lists.Remove(id); tcs.TrySetResult(list); }
                    break;
                }
                case P.WhisperIn:
                {
                    string fromName = r.Str(); r.U64(); var data = r.Bytes();
                    OnWhisper(fromName, System.Text.Encoding.UTF8.GetString(data));
                    break;
                }
                case P.NoSuch:
                {
                    string who = r.Str();
                    RagoGame.I?.Player?.Toast(who + " isn't online right now - try again when they are");
                    Log(who + " isn't online");
                    break;
                }
                case P.Bye:
                {
                    Log("lost the game server: " + _link.Error, true);
                    _welcomed = false;
                    foreach (var kv in _buyCb) kv.Value?.Invoke(false, "Lost the connection");
                    _buyCb.Clear();
                    foreach (var kv in _unlistCb) kv.Value?.Invoke(false);
                    _unlistCb.Clear();
                    _status = "Disconnected from the game server";
                    bool was = _room != null;
                    ClearRoom();
                    _join?.TrySetResult(false); _join = null;
                    foreach (var kv in _lists) kv.Value.TrySetResult(new List<RoomInfo>());
                    _lists.Clear();
                    if (_inPartySession) { _inPartySession = false; OnPartyChanged?.Invoke(); }
                    if (was) OnDisconnected?.Invoke();
                    _retryT = Time.realtimeSinceStartup + 2f;
                    break;
                }
            }
        }

        void AddPeer(ulong id, string name)
        {
            if (id == LocalId || _peers.Contains(id)) return;
            _peers.Add(id);
            if (!string.IsNullOrEmpty(name) && name != "?") _srvNames[id] = name;   // (3.84) from the server's room list
            _lastHeard[id] = Time.realtimeSinceStartup;
            if (!string.IsNullOrEmpty(name) && name != "?") SetName(id, name);
            Log("player #" + id + " here (" + name + ")");
            if (IsHost) SendSys(id, 2, "host");
            if (_partyCode != null && !_inPartySession) SendSys(id, 4, _partyCode);
            OnPeerJoined?.Invoke(id);
            if (_inPartySession) { _status = "Party (" + (_peers.Count + 1) + ")"; OnPartyChanged?.Invoke(); }
        }

        void RemovePeer(ulong id)
        {
            if (!_peers.Remove(id)) return;
            Log("player #" + id + " left" + (_names.TryGetValue(id, out var n) ? " (" + n + ")" : ""));
            _names.Remove(id); _srvNames.Remove(id); _peerParty.Remove(id); _lastHeard.Remove(id); _out.Remove(id);
            OnPeerLeft?.Invoke(id);
            if (_inPartySession) { _status = "Party (" + (_peers.Count + 1) + ")"; OnPartyChanged?.Invoke(); }
        }

        void SetName(ulong id, string name)
        {
            bool isNew = !_names.TryGetValue(id, out var old) || old != name;
            _names[id] = name;
            if (!isNew) return;
            KnownPlayers.Add(name);
            OnMetPlayer?.Invoke(name);
            OnPartyChanged?.Invoke();
        }

        void ClearRoom()
        {
            _room = null; _props.Clear(); _peers.Clear(); _names.Clear(); _srvNames.Clear(); _peerParty.Clear(); _lastHeard.Clear();
            _out.Clear(); _fastOut.SetLength(0); _hostId = 0; _rtt = 0f; _pingOut = -1f; _acks.Clear();
        }

        // =========================================================================================== rooms
        TaskCompletionSource<bool> _join;
        bool _starting;
        public class RoomInfo { public string name; public int players, max; public Dictionary<string, string> props; }
        readonly Dictionary<int, TaskCompletionSource<List<RoomInfo>>> _lists = new Dictionary<int, TaskCompletionSource<List<RoomInfo>>>();
        int _listN;

        async Task<bool> WaitConnected(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while ((_link == null || !_link.Connected) && Time.realtimeSinceStartup < until) await Task.Delay(100);
            return _link != null && _link.Connected;
        }

        /// <summary>Leave the room we're in (if any) and join / create this one.</summary>
        async Task<bool> StartSession(string name, Dictionary<string, string> props, int max, bool allowCreate = true)
        {
            _starting = true;
            try
            {
                if (!await WaitConnected(8f)) { _status = "Can't reach the game server"; return false; }
                Shutdown();
                _inPartySession = false;
                _join = new TaskCompletionSource<bool>();
                var tcs = _join;
                _link.Send(new W(P.Join).Str(name).U8((byte)Mathf.Clamp(max, 1, 255)).Bool(allowCreate).Dict(props).Frame());
                var done = await Task.WhenAny(tcs.Task, Task.Delay(8000));
                if (done != tcs.Task) { _join = null; Log("no answer joining " + name, true); return false; }
                return tcs.Task.Result && _room == name;
            }
            finally { _starting = false; }
        }

        void Shutdown()
        {
            if (_room == null) return;
            FlushAll();
            if (_link != null && _link.Connected) _link.Send(new W(P.Leave).Frame());
            ClearRoom();
        }

        async Task<List<RoomInfo>> ListRooms(string prefix)
        {
            if (_link == null || !_link.Connected) return new List<RoomInfo>();
            int id = ++_listN;
            var tcs = new TaskCompletionSource<List<RoomInfo>>();
            _lists[id] = tcs;
            _link.Send(new W(P.List).Str(prefix).I32(id).Frame());
            var done = await Task.WhenAny(tcs.Task, Task.Delay(4000));
            if (done != tcs.Task) { _lists.Remove(id); return new List<RoomInfo>(); }
            return tcs.Task.Result;
        }

        /// <summary>(3.81) HOT MAP: how many players are in each map's raid rooms right now (queueing or raiding, every game
        /// version), from the server's room list - raid rooms are named "rago_q_" + map + "_..." (see SlotName).
        /// done gets an empty list when offline.</summary>
        public static readonly string[] RaidMaps = { "dockyard", "pinewood", "oldtown", "underground", "northpole", "swamp" };
        public async void MapActivity(Action<Dictionary<string, int>> done)
        {
            var counts = new Dictionary<string, int>();
            try
            {
                var rooms = await ListRooms("rago_q_");
                foreach (var ri in rooms)
                {
                    if (ri?.name == null || ri.name.Length <= 7) continue;
                    string rest = ri.name.Substring(7);
                    foreach (var m in RaidMaps)
                        if (rest.StartsWith(m + "_", StringComparison.Ordinal)) { counts.TryGetValue(m, out int n); counts[m] = n + ri.players; break; }
                }
            }
            catch (Exception e) { Debug.LogWarning("[Rago] hot map: " + e.Message); }
            done?.Invoke(counts);
        }

        void SetProps(Dictionary<string, string> d)
        {
            if (!InSession) return;
            foreach (var kv in d) { if (string.IsNullOrEmpty(kv.Value)) _props.Remove(kv.Key); else _props[kv.Key] = kv.Value; }
            _link.Send(new W(P.SetProps).Dict(d).Frame());
        }

        string Prop(string k) => _props.TryGetValue(k, out var v) ? v : null;

        public async void JoinMarket(Action<bool> done)
        {
            _status = "Joining the Market...";
            bool ok = await StartSession("RagoMarket" + Ver, new Dictionary<string, string> { { "kind", "market" } }, 32);
            _status = ok ? "Market (" + (_peers.Count + 1) + " players)" : "Couldn't join the Market";
            done?.Invoke(ok);
        }

        public void Leave()
        {
            if (InSession) Log("left " + _room);
            Shutdown();
            _inPartySession = false;
            if (_link != null && _link.Connected) _status = "Online (Rago server)";
        }

        public int OnlineCount => _online > 0 ? _online : (InSession ? _peers.Count + 1 : -1);

        // =========================================================================================== raids
        RaidStart _pendingStart;
        bool _queueing, _cancel, _queueNight;
        int _queuePartySize = 1;
        string _lastRaidSession, _lastRaidMap; float _lastRaidAt = -999f;

        static string SlotName(string map, bool night, int slot) => "rago_q_" + map + (night ? "_n" : "") + (_slotPve ? "_pve" : "") + "_" + slot + Ver;
        /// <summary>(3.76) Queueing for a PvE raid (set when the queue starts): its rooms are kept apart from PvP ones.</summary>
        static bool _slotPve;
        static int SlotOf(string name)
        {
            if (name == null) return 1;
            string core = name.EndsWith(Ver) ? name.Substring(0, name.Length - Ver.Length) : name;
            int u = core.LastIndexOf('_');
            return u >= 0 && int.TryParse(core.Substring(u + 1), out int n) ? n : 1;
        }

        /// <summary>The first queue room (from this number on) that hasn't launched and has room for us.</summary>
        async Task<string> ChooseSlot(string map, bool night, int partySize, int from)
        {
            var rooms = await ListRooms("rago_q_" + map + (night ? "_n" : "") + "_");
            var byName = new Dictionary<string, RoomInfo>();
            foreach (var ri in rooms) byName[ri.name] = ri;
            for (int i = from; i < from + 60; i++)
            {
                string n = SlotName(map, night, i);
                if (!byName.TryGetValue(n, out var ri)) return n;
                bool started = ri.props != null && (ri.props.ContainsKey("go") || (ri.props.TryGetValue("kind", out var k) && k.StartsWith("raid_started")));
                if (!started && ri.players + partySize <= QueueRules.MaxFor(map)) return n;
            }
            return SlotName(map, night, from);
        }

        static int Now32 => (int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() % 1000000000);

        public async void QueueRaid(string map, Action<QueueStatus> status, Action<RaidStart> start, Action<string> failed)
        {
            if (_queueing) return;
            _queueing = true; _cancel = false; _pendingStart = null;
            // (3.76) not connected right now (a dropped connection still retrying): try again straight away and give it up
            // to 8 s before giving up - DEPLOY used to just fail with "Can't reach the game server"
            if ((_link == null || !_link.Connected) && _wantOnline && !Banned && !_toldOutdated)
            {
                status?.Invoke(new QueueStatus { players = 1, max = QueueRules.MaxFor(map), text = "Reconnecting to the game server..." });
                if (_link == null || _link.Failed) { _retryT = Time.realtimeSinceStartup + 5f; Connect(); }
                float until = Time.realtimeSinceStartup + 8f;
                while ((_link == null || !_link.Connected) && Time.realtimeSinceStartup < until && !_cancel) await Task.Delay(250);
            }
            if (_link == null || !_link.Connected) { _queueing = false; failed?.Invoke(_cancel ? "Cancelled" : "Can't reach the game server"); return; }
            float pressedAt = Time.realtimeSinceStartup;
            try
            {
                status?.Invoke(new QueueStatus { players = 1, max = QueueRules.MaxFor(map), text = "Finding a raid..." });
                string sessionName = null; _queuePartySize = 1;
                bool night = RaidChoice.Night;
                _slotPve = RaidChoice.PveFor(map);   // (3.76) PvE players get their own raid rooms ("..._pve_N") - only on the PvE maps
                if (_pendingRaidSession != null)
                {
                    sessionName = _pendingRaidSession; _queuePartySize = _pendingPartySize; _pendingRaidSession = null;
                    night = _pendingNight; RaidChoice.Night = night;
                    _slotPve = sessionName.Contains("_pve_"); RaidChoice.Pve = _slotPve;   // the leader's pick (it's in the room's name)
                    Log("following the leader into " + sessionName);
                }
                else if (_partyCode != null && _inPartySession)
                {
                    if (!PartyLeader) { failed?.Invoke("Only the party leader can start the queue"); _queueing = false; return; }
                    _wasLeader = true;
                    _queuePartySize = _peers.Count + 1;
                    sessionName = await ChooseSlot(map, night, _queuePartySize, 1);
                    string go6 = map + "|" + sessionName + "|" + _queuePartySize + "|" + (night ? 1 : 0);
                    // tell the party: on the party room itself (can't get lost) and by message, until each one answers
                    SetProps(new Dictionary<string, string> { { "raid", go6 + "|" + DateTimeOffset.UtcNow.ToUnixTimeSeconds() } });
                    _acks.Clear();
                    var members = new List<ulong>(_peers);
                    float until = Time.realtimeSinceStartup + 5f;
                    while (Time.realtimeSinceStartup < until && InSession)
                    {
                        bool all = true;
                        foreach (var p in members) if (!_acks.Contains(p) && _peers.Contains(p)) { all = false; SendSys(p, 6, go6); }
                        FlushAll();
                        if (all) break;
                        await Task.Delay(500);
                    }
                    await Task.Delay(300);
                    Log("party of " + _queuePartySize + " heading for " + sessionName);
                }
                _queueNight = night;
                bool ok = false;
                if (sessionName == null) sessionName = await ChooseSlot(map, night, _queuePartySize, 1);
                for (int attempt = 0; attempt < 12 && !_cancel; attempt++)
                {
                    ok = await StartSession(sessionName, new Dictionary<string, string> { { "kind", "raid_" + map + (night ? "_n" : "") } }, QueueRules.MaxFor(map));
                    bool launched = ok && (Prop("go") != null || (Prop("kind") ?? "").StartsWith("raid_started"));
                    bool full = ok && _queuePartySize > 1 && _wasLeader && _peers.Count + _queuePartySize > QueueRules.MaxFor(map);
                    if (ok && !launched && !full) break;
                    if (ok) { Log(sessionName + (launched ? " already launched" : " too full for the party") + " - trying the next"); Shutdown(); ok = false; }
                    sessionName = SlotName(map, night, SlotOf(sessionName) + 1);
                }
                if (!ok) { failed?.Invoke(_status); _queueing = false; RejoinParty(); return; }
                if (_partyCode != null) foreach (var p in _peers) SendSys(p, 4, _partyCode);
                float atTarget = -1f, queuedAt = Time.realtimeSinceStartup;
                float cdAt = -1f;   // (3.76) when the countdown (re)started here (host: when 2+ were in / someone joined; others: when the host's "cd" changed)
                float cdLen = QueueRules.Countdown; int cdPlayers = 0; string cdSeen = "";
                while (!_cancel && InSession)
                {
                    // the host said go (message) or put "go" on the room (property - can't get lost)
                    if (_pendingStart == null && !IsHost && Prop("go") != null && int.TryParse(Prop("seed"), out var gs))
                        _pendingStart = new RaidStart { map = map, seed = gs, spawnIndex = -1, players = _peers.Count + 1, online = true, night = night };
                    if (_pendingStart != null)
                    {
                        var rs = _pendingStart; _pendingStart = null;
                        if (rs.spawnIndex < 0 && PlannedSpawn(out int psp, out int psl)) { rs.spawnIndex = psp; rs.partySlot = psl; }   // (3.84) the host's plan (on the room)
                        if (rs.spawnIndex < 0) { SpawnFor(MyName(), out int sp0, out int sl0); rs.spawnIndex = sp0; rs.partySlot = sl0; }
                        Launch(map, rs, start);
                        return;
                    }
                    if (IsHost && Prop("t0") == null)
                        SetProps(new Dictionary<string, string> { { "kind", "raid_" + map + (night ? "_n" : "") }, { "t0", Now32.ToString() }, { "seed", UnityEngine.Random.Range(1, 999999).ToString() } });
                    int t0 = int.TryParse(Prop("t0"), out var tp) ? tp : Now32;
                    float elapsed = Now32 - t0;
                    elapsed = Mathf.Max(elapsed, Time.realtimeSinceStartup - queuedAt, Time.realtimeSinceStartup - pressedAt);
                    int players = _peers.Count + 1;
                    if (players >= QueueRules.TargetFor(map)) { if (atTarget < 0) atTarget = Time.realtimeSinceStartup; } else atTarget = -1;
                    // (3.76) 2+ players in: the host starts a 5-second countdown and puts it on the room ("cd") so everyone
                    // sees it; if someone leaves and it drops below 2, the countdown is called off
                    // (3.77) 15 seconds, back to 15 whenever someone new joins, and 5 once the lobby's full. The host puts
                    // "cd" = "<when>|<seconds>" on the room; everyone restarts their own clock when it changes
                    if (IsHost)
                    {
                        bool ready = QueueRules.CountdownReady(players, _queuePartySize);
                        float want = QueueRules.CountdownFor(players, map);
                        bool restart = ready && (cdAt < 0f || players > cdPlayers && (want > QueueRules.FullCountdown || cdLen - (Time.realtimeSinceStartup - cdAt) > want));
                        if (restart) { cdAt = Time.realtimeSinceStartup; cdLen = want; SetProps(new Dictionary<string, string> { { "cd", Now32 + "|" + (int)want } }); }
                        else if (!ready && cdAt >= 0f) { cdAt = -1f; SetProps(new Dictionary<string, string> { { "cd", "" } }); }
                        cdPlayers = players;
                    }
                    else
                    {
                        string hc = Prop("cd") ?? "";
                        if (hc.Length == 0) { cdAt = -1f; cdSeen = ""; }
                        else if (hc != cdSeen)
                        {
                            cdSeen = hc; cdAt = Time.realtimeSinceStartup;
                            int bar = hc.IndexOf('|');
                            cdLen = bar > 0 && int.TryParse(hc.Substring(bar + 1), out var cl) ? cl : QueueRules.FullCountdown;   // an older host: 5
                        }
                    }
                    float cdFor = cdAt < 0f ? -1f : Time.realtimeSinceStartup - cdAt;
                    int cdLeft = cdAt < 0f ? 0 : Mathf.Clamp(Mathf.CeilToInt(cdLen - cdFor), 1, (int)cdLen);
                    status?.Invoke(new QueueStatus { players = players, max = QueueRules.MaxFor(map), target = QueueRules.TargetFor(map), elapsed = elapsed, maxWait = QueueRules.MaxWait, countdown = cdLeft,
                        text = cdLeft > 0 ? "Raid found! " + players + " operators - starting in " + cdLeft : QueueRules.Describe(players, elapsed, map) });
                    if (IsHost && QueueRules.ShouldStart(players, elapsed, atTarget < 0 ? 0 : Time.realtimeSinceStartup - atTarget, _queuePartySize, map, cdFor, cdLen))
                    {
                        int seed = int.TryParse(Prop("seed"), out var sp) ? sp : UnityEngine.Random.Range(1, 999999);
                        // (3.84) the host hands out EVERYONE's spawn spot (on the room and in each player's go). Each game used
                        // to work its own out from who it could see, and a game that hadn't heard someone's callsign or party
                        // yet counted differently - two players got the same spot and spawned inside each other
                        var plan = SpawnPlan();
                        var planText = new System.Text.StringBuilder();
                        foreach (var kv in plan) planText.Append(kv.Key).Append(':').Append(kv.Value.spot).Append(':').Append(kv.Value.slot).Append(',');
                        SetProps(new Dictionary<string, string> { { "seed", seed.ToString() }, { "go", players.ToString() }, { "kind", "raid_started_" + map }, { "map", map }, { "night", night ? "1" : "0" }, { "spawns", planText.ToString() } });
                        foreach (var p in _peers)
                        {
                            if (plan.TryGetValue(p, out var ps)) SendSys(p, 1, map + "|" + seed + "|" + ps.spot + "|" + players + "|" + ps.slot);
                            else SendSys(p, 1, map + "|" + seed + "|-1|" + players + "|0");
                        }
                        FlushAll();
                        int mySpot, mySlot;
                        if (plan.TryGetValue(LocalId, out var mine)) { mySpot = mine.spot; mySlot = mine.slot; } else SpawnFor(MyName(), out mySpot, out mySlot);
                        Launch(map, new RaidStart { map = map, seed = seed, spawnIndex = mySpot, players = players, online = true, partySlot = mySlot, night = night }, start);
                        return;
                    }
                    // the host's go never came: don't sit past 1:00 - go in with this room's seed
                    // (3.77) while the host's countdown is running, wait for it (it restarts at 15 when someone joins)
                    if (!IsHost && ((cdAt < 0f && elapsed >= QueueRules.MaxWait + 4f) || (cdAt >= 0f && cdFor >= cdLen + 6f) || elapsed >= QueueRules.MaxWait + 124f))
                    {
                        int seed = int.TryParse(Prop("seed"), out var sp2) ? sp2 : Fnv(_room) & 0x7fffff;
                        if (!PlannedSpawn(out int sp1, out int sl1)) SpawnFor(MyName(), out sp1, out sl1);
                        Log("no go from the host - starting anyway");
                        Launch(map, new RaidStart { map = map, seed = seed, spawnIndex = sp1, players = players, online = true, partySlot = sl1, night = night }, start);
                        return;
                    }
                    await Task.Delay(cdAt >= 0f ? 250 : 500);   // tick faster during the countdown so 5..1 shows on time
                }
                if (_cancel) { Log("queue cancelled"); Shutdown(); }
                else Log("lost the queue room", true);
            }
            catch (Exception e)
            {
                Log("queue failed: " + e.Message, true);
                failed?.Invoke(e.Message);
                Shutdown();
            }
            _queueing = false;
            RejoinParty();
        }

        void Launch(string map, RaidStart rs, Action<RaidStart> start)
        {
            _queueing = false;
            rs.pve = _room != null && _room.Contains("_pve_") && RaidChoice.PveOn(map);   // (3.76) a PvE raid room (on a PvE map)
            NetGame.Pve = rs.pve;
            _status = "Raid (" + rs.players + " players)";
            _lastRaidSession = _room; _lastRaidMap = map; _lastRaidAt = Time.realtimeSinceStartup;
            Log("raid starting: " + rs.players + " players, spawn " + rs.spawnIndex % 1000 + "/" + rs.partySlot);
            start?.Invoke(rs);
        }

        public void CancelQueue()
        {
            if (_partyCode != null && _wasLeader && InSession)
                foreach (var p in _peers) if (_peerParty.TryGetValue(p, out var pc) && pc == _partyCode) SendSys(p, 5, _partyCode);
            FlushAll();
            _cancel = true;
        }

        /// <summary>(3.84) The host's spawn plan: every player in the room (by id) -> (spot, slot). Groups (a party, or a
        /// player on their own) each get their own number; a player whose callsign hasn't arrived yet still gets one of their
        /// own instead of being left out (leaving someone out is what put two players on the same spot).</summary>
        Dictionary<ulong, (int spot, int slot)> SpawnPlan()
        {
            var groups = new SortedDictionary<string, List<(string who, ulong id)>>(StringComparer.Ordinal);
            void Add(ulong id, string name, string party)
            {
                string who = !string.IsNullOrEmpty(name) ? Key(name) : "~" + id;
                string g = !string.IsNullOrEmpty(party) ? "p:" + Key(party) : "s:" + who;
                if (!groups.TryGetValue(g, out var l)) groups[g] = l = new List<(string, ulong)>();
                if (!l.Exists(x => x.id == id)) l.Add((who, id));
            }
            Add(LocalId, MyName(), _partyCode);
            foreach (var p in _peers) Add(p, _names.TryGetValue(p, out var n) ? n : null, _peerParty.TryGetValue(p, out var pc) ? pc : null);
            var plan = new Dictionary<ulong, (int spot, int slot)>();
            int gi = 0;
            foreach (var kv in groups)
            {
                kv.Value.Sort((a, b) => { int c = string.CompareOrdinal(a.who, b.who); return c != 0 ? c : a.id.CompareTo(b.id); });
                for (int k = 0; k < kv.Value.Count; k++) plan[kv.Value[k].id] = (RaidStart.GroupSpawn + gi, k);
                gi++;
            }
            return plan;
        }

        /// <summary>(3.84) My spot from the host's plan on the room ("id:spot:slot,..."), if it's there.</summary>
        bool PlannedSpawn(out int spot, out int slot)
        {
            spot = -1; slot = 0;
            string all = Prop("spawns");
            if (string.IsNullOrEmpty(all) || LocalId == 0) return false;
            foreach (var e in all.Split(','))
            {
                var f = e.Split(':');
                if (f.Length == 3 && ulong.TryParse(f[0], out var id) && id == LocalId && int.TryParse(f[1], out spot) && int.TryParse(f[2], out slot)) return true;
            }
            spot = -1; slot = 0;
            return false;
        }

        /// <summary>Everyone's spawn worked out the same way on every machine (same as with Photon).</summary>
        void SpawnFor(string myName, out int spot, out int slot)
        {
            var groups = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
            void Add(string name, string party)
            {
                string g = !string.IsNullOrEmpty(party) ? "p:" + Key(party) : "s:" + Key(name);
                if (!groups.TryGetValue(g, out var l)) groups[g] = l = new List<string>();
                if (!l.Contains(Key(name))) l.Add(Key(name));
            }
            Add(myName, _partyCode);
            foreach (var p in _peers) if (_names.TryGetValue(p, out var n)) Add(n, _peerParty.TryGetValue(p, out var pc) ? pc : null);
            spot = 0; slot = 0;
            // (3.58) each group (a party, or a player on their own) gets its OWN number in the same sorted order on every
            // machine: 0, 1, 2... -> its own spawn point (RagoGame spreads them farthest-apart). It used to be a hash of
            // the group's name, and two teams' hashes could land on the same spawn point - right on top of each other.
            int gi = 0;
            foreach (var kv in groups)
            {
                kv.Value.Sort(StringComparer.Ordinal);
                int k = kv.Value.IndexOf(Key(myName));
                if (k >= 0) { spot = RaidStart.GroupSpawn + gi; slot = k; }
                gi++;
            }
        }

        public bool CanReconnect => _ready && _lastRaidSession != null && Time.realtimeSinceStartup - _lastRaidAt < 300f && !_queueing;
        public void ForgetRaid() { _lastRaidSession = null; }
        public async void Reconnect(Action<bool> done)
        {
            if (!CanReconnect) { done?.Invoke(false); return; }
            _status = "Reconnecting...";
            bool ok = false;
            for (int tryN = 0; tryN < 3 && !ok; tryN++)
            {
                if (tryN > 0) await Task.Delay(2500);
                ok = await StartSession(_lastRaidSession, new Dictionary<string, string>(), QueueRules.MaxFor(_lastRaidMap), false);
            }
            if (ok && _peers.Count == 0) { ok = false; Log("nobody left in that raid"); Shutdown(); }
            if (ok && _partyCode != null) foreach (var p in _peers) SendSys(p, 4, _partyCode);
            _status = ok ? "Raid (reconnected)" : "Online (Rago server)";
            if (ok) NetGame.Pve = _lastRaidSession != null && _lastRaidSession.Contains("_pve_") && RaidChoice.PveOn(_lastRaidMap);   // (3.76) back into a PvE raid: still PvE
            if (!ok) _lastRaidSession = null;
            done?.Invoke(ok);
            if (!ok) RejoinParty();
        }

        // =========================================================================================== party
        // A party is a small room "rago_party_<leader>" the members sit in while in their bunkers. Invites go straight to
        // the player through the server (by callsign) wherever they are; inside a raid or the Market they're also told
        // which party the people around them are in.
        string _partyCode;
        bool _inPartySession, _wasLeader;
        readonly List<string> _members = new List<string>();
        readonly List<string> _roster = new List<string>();
        readonly List<string> _sessionPlayers = new List<string>();
        readonly List<PartyInvite> _invites = new List<PartyInvite>();
        readonly HashSet<ulong> _acks = new HashSet<ulong>();
        string _pendingRaidSession, _lastRaid; int _pendingPartySize = 1; bool _pendingNight; float _lastFollowAt = -999f;
        // raid rooms reuse their names (slot 1 of a map...): "already followed" only counts for a moment, or after one raid the
        // party leader's next queue into the same slot was ignored and you couldn't go with them again until you restarted
        bool FollowedRecently(string session) => session == _lastRaid && Time.realtimeSinceStartup - _lastFollowAt < 30f;

        public string PartyCode => _partyCode;
        public bool PartyLeader
        {
            get
            {
                if (_partyCode == null) return false;
                if (Key(_partyCode) == Key(MyName())) return true;
                if (!_inPartySession) return _wasLeader;
                foreach (var p in _peers) if (_names.TryGetValue(p, out var n) && Key(n) == Key(_partyCode)) return false;
                return IsHost;   // the leader isn't here: the room's host leads
            }
        }
        public IReadOnlyList<PartyInvite> Invites { get { _invites.RemoveAll(i => Time.realtimeSinceStartup - i.time > 300f); return _invites; } }
        public IReadOnlyList<string> PartyMembers
        {
            get
            {
                _members.Clear();
                if (_partyCode == null) return _members;
                _members.Add(MyName() + (PartyLeader ? "  (leader)" : ""));
                if (_inPartySession)
                {
                    foreach (var p in _peers) _members.Add(_names.TryGetValue(p, out var n) ? n : "joining...");
                    if (_queueing || _pendingRaidSession != null) { foreach (var n in _roster) if (!_members.Exists(x => Key(x) == Key(n))) _members.Add(n); }
                    else { _roster.Clear(); foreach (var p in _peers) if (_names.TryGetValue(p, out var n2)) _roster.Add(n2); }
                }
                else
                {
                    foreach (var n in _roster) _members.Add(n);
                    if (InSession) foreach (var p in _peers) if (IsTeammate(p) && _names.TryGetValue(p, out var n) && !_roster.Exists(x => Key(x) == Key(n))) { _roster.Add(n); _members.Add(n); }
                }
                return _members;
            }
        }
        public IReadOnlyList<string> SessionPlayers
        {
            get { _sessionPlayers.Clear(); if (InSession) foreach (var p in _peers) if (_names.TryGetValue(p, out var n)) _sessionPlayers.Add(n); return _sessionPlayers; }
        }
        public bool IsTeammate(ulong peer) => _partyCode != null && _peerParty.TryGetValue(peer, out var pc) && pc == _partyCode;

        static string PartySession(string id)
        {
            var sb = new System.Text.StringBuilder("rago_party_");
            foreach (char c in Key(id)) sb.Append(char.IsLetterOrDigit(c) ? c : '_');
            return sb.Append(Ver).ToString();
        }

        void Whisper(string to, string text) { if (_link != null && _link.Connected) _link.Send(new W(P.Whisper).Str(to).Bytes(System.Text.Encoding.UTF8.GetBytes(text)).Frame()); }

        void OnWhisper(string from, string text)
        {
            var p = text.Split('|');
            if (p.Length >= 3 && p[0] == "inv")
            {
                string party = p[2];
                if (_invites.Exists(x => Key(x.party) == Key(party)) || Key(party) == Key(_partyCode)) return;
                _invites.Add(new PartyInvite { from = from, party = party, time = Time.realtimeSinceStartup });
                KnownPlayers.Add(from);
                Log("invite from " + from);
                RagoGame.I?.Player?.Toast(from + " invited you to their party - press the menu button to accept");
                OnPartyChanged?.Invoke();
            }
        }

        public async void InviteToParty(string callsign)
        {
            if (!_ready || string.IsNullOrWhiteSpace(callsign) || Key(callsign) == Key(MyName())) return;
            if (_partyCode != null && PartyMembers.Count >= QueueRules.PartyMax) { RagoGame.I?.Player?.Toast("Your party is full"); return; }
            if (_partyCode == null)
            {
                if (InSession && !_inPartySession) { _partyCode = MyName(); _wasLeader = true; OnPartyChanged?.Invoke(); }   // in a raid / the Market: the party room opens back home
                else if (!await EnterParty(MyName(), true)) return;
            }
            else if (!_inPartySession && !InSession) { if (!await EnterParty(_partyCode, true)) return; }
            Whisper(callsign.Trim(), "inv|" + MyName() + "|" + _partyCode);
            Log("invited " + callsign);
        }

        public async void AcceptInvite(PartyInvite inv)
        {
            if (inv == null || !_ready) return;
            _invites.Remove(inv);
            if (_queueing) return;
            if (InSession && !_inPartySession)
            {
                // accepted inside a raid: you join them when you're both back in your bunkers
                _partyCode = inv.party; _wasLeader = false;
                OnPartyChanged?.Invoke();
                return;
            }
            _partyCode = null;
            bool ok = await EnterParty(inv.party, false);
            if (!ok) ok = await EnterParty(inv.party, true);   // the leader isn't there right now: open it for them
            OnPartyChanged?.Invoke();
        }

        public void DeclineInvite(PartyInvite inv) { _invites.Remove(inv); OnPartyChanged?.Invoke(); }

        public void LeaveParty()
        {
            Log("left the party");
            _partyCode = null; _wasLeader = false; _roster.Clear();
            if (_inPartySession) { _inPartySession = false; Shutdown(); }
            if (_link != null && _link.Connected) _status = "Online (Rago server)";
            OnPartyChanged?.Invoke();
        }

        public async void RejoinParty()
        {
            if (!_ready || _queueing || _starting) return;
            if (InSession && !_inPartySession) return;   // in the Market / a raid: wait until you're back home
            if (_partyCode != null && !_inPartySession) await EnterParty(_partyCode, true);
        }

        async Task<bool> EnterParty(string id, bool create)
        {
            _status = (create ? "Starting" : "Joining") + " party...";
            bool ok = await StartSession(PartySession(id), new Dictionary<string, string> { { "kind", "party" }, { "lead", id } }, QueueRules.PartyMax, create);
            if (ok && !create && _peers.Count == 0) { ok = false; Log("that party is empty"); Shutdown(); }
            if (!ok) { if (_link != null && _link.Connected) _status = "Online (Rago server)"; OnPartyChanged?.Invoke(); return false; }
            _partyCode = id; _inPartySession = true;
            _pendingRaidSession = null;   // a follow left over from before the last raid
            _wasLeader = Key(id) == Key(MyName()) || IsHost;
            _status = "Party (" + (_peers.Count + 1) + ")";
            OnPartyChanged?.Invoke();
            return true;
        }

        void FollowLeader(string map, string session, string size, bool night)
        {
            _lastRaid = session; _lastFollowAt = Time.realtimeSinceStartup; _pendingRaidSession = session; int.TryParse(size, out _pendingPartySize); _pendingNight = night; _wasLeader = false;
            Log("leader queued for " + map);
            OnPartyQueue?.Invoke(map);
        }

        // =========================================================================================== data
        // Packets: [channel]...  1 = system [code][utf8 text], 2 = game messages [len u16][msg]... The server stamps
        // who sent each one.
        readonly Dictionary<ulong, System.IO.MemoryStream> _out = new Dictionary<ulong, System.IO.MemoryStream>();   // 0 = everyone
        readonly System.IO.MemoryStream _fastOut = new System.IO.MemoryStream(1200);
        float _rtt, _pingOut = -1f, _flushT, _lastFast;
        public float Rtt => !InSession || _peers.Count == 0 ? 0f : Mathf.Max(_rtt, _pingOut >= 0f ? Time.realtimeSinceStartup - _pingOut : 0f);
        public void FlushNow() { _flushT = 0f; }

        public void Send(byte[] data, bool reliable, ulong target = ulong.MaxValue)
        {
            if (!InSession || data == null || data.Length == 0 || data.Length > 60000) return;
            if (target != ulong.MaxValue && target == LocalId) return;
            if (!reliable && target == ulong.MaxValue && data.Length <= P.MaxUdp - 3)
            {
                if (_fastOut.Length + data.Length + 2 > P.MaxUdp) FlushFast();
                if (_fastOut.Length == 0) _fastOut.WriteByte(2);
                _fastOut.WriteByte((byte)(data.Length & 0xff)); _fastOut.WriteByte((byte)(data.Length >> 8));
                _fastOut.Write(data, 0, data.Length);
                return;
            }
            Queue(target == ulong.MaxValue ? 0UL : target, data);
        }

        void Queue(ulong dest, byte[] data)
        {
            if (!_out.TryGetValue(dest, out var ms)) _out[dest] = ms = new System.IO.MemoryStream(512);
            if (ms.Length == 0) ms.WriteByte(2);
            ms.WriteByte((byte)(data.Length & 0xff)); ms.WriteByte((byte)(data.Length >> 8));
            ms.Write(data, 0, data.Length);
            if (ms.Length > 16000) { SendData(dest, ms.ToArray()); ms.SetLength(0); }
        }

        void FlushFast()
        {
            if (_fastOut.Length == 0 || _link == null) return;
            var body = _fastOut.ToArray(); _fastOut.SetLength(0);
            _link.SendFast(body, body.Length);
        }

        void FlushAll()
        {
            FlushFast();
            foreach (var kv in _out) if (kv.Value.Length > 0) { if (kv.Key == 0 || _peers.Contains(kv.Key)) SendData(kv.Key, kv.Value.ToArray()); kv.Value.SetLength(0); }
        }

        void SendData(ulong dest, byte[] packet)
        {
            if (_link == null || !_link.Connected || _room == null) return;
            _link.Send(new W(P.Data).U64(dest).Bytes(packet).Frame());
        }

        void SendSys(ulong to, byte code, string text)
        {
            if (code == 3 && Spectator.Active) return;
            var t = System.Text.Encoding.UTF8.GetBytes(text ?? "");
            var packet = new byte[t.Length + 2];
            packet[0] = 1; packet[1] = code;
            Buffer.BlockCopy(t, 0, packet, 2, t.Length);
            SendData(to, packet);
        }

        void Got(ulong from, byte[] data)
        {
            if (from == LocalId || data == null || data.Length < 1 || !_peers.Contains(from)) return;
            _lastHeard[from] = Time.realtimeSinceStartup;
            byte channel = data[0];
            if (channel == 1) { if (data.Length >= 2) OnSys(from, data[1], System.Text.Encoding.UTF8.GetString(data, 2, data.Length - 2)); return; }
            if (channel != 2) return;
            int i = 1, end = data.Length;
            while (i + 2 <= end)
            {
                int len = data[i] | (data[i + 1] << 8); i += 2;
                if (len <= 0 || i + len > end) break;
                var msg = new byte[len];
                Buffer.BlockCopy(data, i, msg, 0, len); i += len;
                try { OnData?.Invoke(from, msg); } catch (Exception e) { Debug.LogWarning("[Rago] packet handler: " + e.Message); }
            }
        }

        // system codes (as with Photon): 1 go | 2 I'm the host | 3 my callsign | 4 my party | 5 leader cancelled
        // | 6 follow me into a raid | 9 who are you? | 10 ok | 11 ping | 12 pong
        void OnSys(ulong from, byte code, string text)
        {
            switch (code)
            {
                case 1:
                {
                    var p = text.Split('|');
                    if (p.Length >= 4 && int.TryParse(p[1], out int seed) && int.TryParse(p[2], out int sp) && int.TryParse(p[3], out int n))
                        _pendingStart = new RaidStart { map = p[0], seed = seed, spawnIndex = sp, players = n, online = true, partySlot = p.Length >= 5 && int.TryParse(p[4], out int sl) ? sl : 0, night = _queueNight };
                    break;
                }
                case 2: break;   // the server says who the host is
                case 3: if (!(ServerNamesOn && _srvNames.ContainsKey(from)) && !Rago.Relay.NameFilter.Hidden(text)) SetName(from, text); break;   // (3.84) the server's name wins
                case 4: _peerParty[from] = text; break;
                case 5: if (_queueing && text == _partyCode) { _cancel = true; OnPartyQueueCancelled?.Invoke(); } break;
                case 6:
                {
                    SendSys(from, 10, "ok");
                    if (!_inPartySession || _queueing) break;
                    var p = text.Split('|');
                    if (p.Length >= 3 && p[1] != _pendingRaidSession && !FollowedRecently(p[1])) FollowLeader(p[0], p[1], p[2], p.Length >= 4 && p[3] == "1");
                    break;
                }
                case 9: SendSys(from, 3, ShownName); if (_partyCode != null && !_inPartySession) SendSys(from, 4, _partyCode); break;   // (3.82) undercover: the made-up callsign, never the real one
                case 10: _acks.Add(from); break;
                case 11: SendSys(from, 12, text); break;
                case 12:
                    if (float.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sentAt))
                    {
                        float rtt = Time.realtimeSinceStartup - sentAt;
                        _rtt = rtt > _rtt ? rtt : Mathf.Lerp(_rtt, rtt, 0.3f);
                        _pingOut = -1f;
                    }
                    break;
            }
        }

        // =========================================================================================== frame
        float _scanT, _pingT, _hostAskT, _rejoinT;

        void Tick(float now)
        {
            _scanT -= Time.unscaledDeltaTime;
            if (_scanT <= 0f)
            {
                _scanT = 0.5f;
                // the party room's host should be the leader
                if (_inPartySession && _partyCode != null && Key(_partyCode) == Key(MyName()) && !IsHost && now > _hostAskT)
                { _hostAskT = now + 3f; _link.Send(new W(P.SetHost).U64(LocalId).Frame()); }
                // the leader queued: follow (read from the party room too, not only the message)
                var raid = Prop("raid");
                if (_inPartySession && !_queueing && _pendingRaidSession == null && raid != null)
                {
                    var rp = raid.Split('|');
                    if (rp.Length >= 5 && !FollowedRecently(rp[1]) && long.TryParse(rp[4], out var when) && DateTimeOffset.UtcNow.ToUnixTimeSeconds() - when < 25)
                        FollowLeader(rp[0], rp[1], rp[2], rp[3] == "1");
                }
                // home in the bunker but not back in the party room (a rejoin that failed after a raid / a death): keep trying
                if (_partyCode != null && !_inPartySession && !InSession && !_queueing && !_starting && _ready && now > _rejoinT
                    && RagoGame.I != null && RagoGame.I.Area == Area.Bunker && !RagoGame.Travelling)
                { _rejoinT = now + 10f; RejoinParty(); }
                // in a raid / the Market, tell everyone which party we're in (a message can arrive before they know us)
                if (_partyCode != null && !_inPartySession)
                    foreach (var p in _peers) if (!_peerParty.ContainsKey(p) || !_names.ContainsKey(p)) { SendSys(p, 4, _partyCode); SendSys(p, 9, "?"); }
            }
            _pingT -= Time.unscaledDeltaTime;
            if (_pingT <= 0f && _peers.Count > 0)
            {
                _pingT = 2f;
                string ts = now.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                SendSys(0, 11, ts);
                if (_pingOut < 0f) _pingOut = now;
            }
        }

        void LateUpdate()
        {
            if (!InSession) { _fastOut.SetLength(0); _out.Clear(); return; }
            // the fast lane goes out up to 30 times a second
            if (_fastOut.Length > 0 && Time.unscaledTime - _lastFast >= 1f / 30f) { _lastFast = Time.unscaledTime; FlushFast(); }
            // reliable batches: 30 a second (TCP keeps them in order and never loses them)
            _flushT -= Time.unscaledDeltaTime;
            if (_flushT > 0f) return;
            _flushT = 1f / 30f;
            FlushAll();
        }

        void OnApplicationQuit() { _wantOnline = false; _link?.Close(); }
    }
}

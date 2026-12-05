using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Rago.Relay;

namespace RagoServer
{
    /// <summary>
    /// (3.78) THE STORE CHECK - Meta's free Attestation API (Platform Integrity). When a 3.78+ game connects, the server sends
    /// it a one-time random code; the headset asks Meta for a signed token that contains that code, the game sends the token
    /// back, and the server has Meta verify it (graph.oculus.com/platform_integrity/verify). The answer says:
    ///  - app_integrity_state: "StoreRecognized" = the untouched APK the Meta store sells. A re-packed / modded copy (a mod menu)
    ///    is "NotRecognized" - its signature can't match the store's, and only Meta's key can sign the token.
    ///  - device_integrity_state: "Advanced" / "Basic" = a normal Quest; "NotTrusted" = rooted / tampered / not a real headset.
    /// The game never judges the answer itself, so a modded copy can't fake a pass.
    ///
    /// Setup (once, by the owner): Meta developer dashboard > Development > API > App Credentials gives the App ID and App
    /// Secret. Put "OC|APP_ID|APP_SECRET" in the RAGO_META_TOKEN environment variable or the data folder's meta_token.txt.
    /// Without it the check is OFF and nothing changes.
    ///
    /// Modes (owner panel, kept in attest_mode.txt): OFF; WATCH (default: checks everyone, only writes down who fails - no
    /// one is refused, so a mistake can't lock real players out); ENFORCE (a failed check, no answer within a minute, or a
    /// game too old to answer = no online play, with a message saying to reinstall / update from the Meta store). No answer
    /// means 90 seconds with nothing back while staying connected.
    /// Moderators and test accounts are checked but never refused (their builds may come straight from Unity).
    /// A pass is remembered for 12 hours per player (Meta allows a headset ~100 checks an hour).
    /// </summary>
    static partial class Program
    {
        enum AttestMode { Off, Watch, Enforce }
        static AttestMode _attestMode = AttestMode.Watch;
        static string _metaToken = "";
        static string _metaPackage = "com.rago.extract";
        static string _metaVerifyUrl = "https://graph.oculus.com/platform_integrity/verify";
        public const int AttestMinVer = 3078;
        // the game may wait up to ~25 s for the Meta platform to start, then 2 tries of up to 20 s: 90 s covers a slow headset
        const int AttestCacheSecs = 12 * 3600, AttestAnswerSecs = 90;
        static readonly HttpClient MetaHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        static readonly Dictionary<string, (long at, string device)> AttestPassed = new Dictionary<string, (long, string)>();
        static int _attPass, _attFail, _attNoAnswer, _attOld, _attUnknown;
        static readonly List<string> AttestRecent = new List<string>();   // the latest failures, for the owner panel

        static bool AttestConfigured => _metaToken.Length > 0;
        static bool AttestOn => AttestConfigured && _attestMode != AttestMode.Off;

        static void LoadAttest()
        {
            _metaToken = (Environment.GetEnvironmentVariable("RAGO_META_TOKEN") ?? "").Trim();
            if (_metaToken.Length == 0) _metaToken = (Lines("meta_token.txt").Select(f => f[0]).FirstOrDefault() ?? "").Trim();
            var pkg = Environment.GetEnvironmentVariable("RAGO_META_PACKAGE"); if (!string.IsNullOrWhiteSpace(pkg)) _metaPackage = pkg.Trim();
            var url = Environment.GetEnvironmentVariable("RAGO_META_VERIFY_URL"); if (!string.IsNullOrWhiteSpace(url)) _metaVerifyUrl = url.Trim();   // (testing only)
            var m = (Lines("attest_mode.txt").Select(f => f[0]).FirstOrDefault() ?? "watch").Trim().ToLowerInvariant();
            _attestMode = m == "off" ? AttestMode.Off : m == "enforce" ? AttestMode.Enforce : AttestMode.Watch;
            foreach (var f in Lines("attest.tsv")) if (f.Length >= 3 && long.TryParse(f[1], out var at)) AttestPassed[f[0]] = (at, f[2]);
            Log("store check (Meta attestation): " + (!AttestConfigured ? "OFF - no Meta app token (RAGO_META_TOKEN / meta_token.txt)" : _attestMode.ToString().ToUpperInvariant()));
        }

        static void SaveAttest()
        {
            long now = Now;
            Save("attest.tsv", AttestPassed.Where(kv => now - kv.Value.at < AttestCacheSecs).Select(kv => Clean(kv.Key) + "\t" + kv.Value.at + "\t" + Clean(kv.Value.device)));
        }

        static string SetAttestMode(string m)
        {
            m = (m ?? "").Trim().ToLowerInvariant();
            var mode = m == "off" ? AttestMode.Off : m == "enforce" ? AttestMode.Enforce : m == "watch" ? AttestMode.Watch : (AttestMode)(-1);
            if ((int)mode < 0) return "?";
            if (mode != AttestMode.Off && !AttestConfigured) return "Set the Meta app token first (RAGO_META_TOKEN or meta_token.txt in the data folder), then restart the server";
            _attestMode = mode; Save("attest_mode.txt", new[] { m });
            Note("store check is now " + m.ToUpperInvariant());
            return "Store check: " + m.ToUpperInvariant() + (mode == AttestMode.Enforce ? " - games that fail it, don't answer, or are older than " + VerText(AttestMinVer) + " can't play online" : "");
        }

        static bool AttestExempt(Client c) => Mods.ContainsKey(c.Key) || IsDev(c.Key);

        /// <summary>Just welcomed (first hello, under the lock): ask for the store check if it's on.</summary>
        static void AttestStart(Client c)
        {
            if (!AttestOn || c.Refused || c.Ver == "check" || string.IsNullOrEmpty(c.Key)) return;
            if (VerNum(c.Ver) < AttestMinVer)
            {
                _attOld++;
                if (_attestMode == AttestMode.Enforce && !AttestExempt(c))
                {
                    // too old to answer: the same "update" lock-out as the oldest-version setting
                    Send(c, new W(P.Outdated).Str(VerText(AttestMinVer)).Frame());
                    LeaveRoom(c); c.Refused = true; c.Out.Writer.TryComplete();
                    Log(c + " on " + c.Ver + " - too old for the store check - refused (needs " + VerText(AttestMinVer) + ")");
                }
                return;
            }
            if (AttestPassed.TryGetValue(c.Key, out var p) && Now - p.at < AttestCacheSecs && p.device == c.Device) { c.AttestState = 2; return; }
            var b = RandomNumberGenerator.GetBytes(24);
            c.AttestNonce = Convert.ToBase64String(b).Replace('+', '-').Replace('/', '_');   // base64url, 32 characters (24 bytes: no padding)
            c.AttestState = 1; c.AttestAskT = Now;
            Send(c, new W(P.AttestAsk).Str(c.AttestNonce).Frame());
        }

        /// <summary>The game's answer (under the lock). The check with Meta runs in the background.</summary>
        static void OnAttest(Client c, string token, string err)
        {
            if (c.AttestState != 1) return;   // not asked (or already answered)
            c.AttestState = 3;   // checking
            if (string.IsNullOrEmpty(token)) { AttestResult(c, false, "no token from the headset" + (string.IsNullOrEmpty(err) ? "" : " (" + Cut(err, 100) + ")")); return; }
            if (token.Length > 8000) { AttestResult(c, false, "bad token"); return; }
            string nonce = c.AttestNonce;
            _ = Task.Run(async () =>
            {
                var (ok, unknown, why, device, hw) = await AttestVerify(token, nonce);
                lock (Lock)
                {
                    if (c.Closed) return;
                    if (unknown) { _attUnknown++; c.AttestState = 4; Log("store check for " + c + " skipped: " + why); return; }
                    // (3.84) Meta's headset ID: the same after a reinstall (even a factory reset), so bans stick to the headset
                    if (hw.Length > 0 && !c.Refused)
                    {
                        c.Hw = hw;
                        if (Players.TryGetValue(c.Key, out var k) && k.Hw != hw) { k.Hw = hw; _playersDirty = true; }
                        var ban = BanFor(c);
                        if (ban != null) { c.AttestState = 5; RefuseBanned(c, ban); return; }
                    }
                    if (ok) { AttestPassed[c.Key] = (Now, c.Device); SaveAttest(); }
                    AttestResult(c, ok, why + (device.Length > 0 ? " [" + device + "]" : ""));
                }
            });
        }

        static string Cut(string s, int n) => s.Length > n ? s.Substring(0, n) + "..." : s;

        /// <summary>Under the lock: what happens after the check.</summary>
        static void AttestResult(Client c, bool ok, string why)
        {
            c.AttestState = ok ? 2 : 5;
            if (ok) { _attPass++; Log("store check passed: " + c + " (" + why + ")"); return; }
            if (why.StartsWith("no answer")) _attNoAnswer++; else _attFail++;
            string line = DateTime.UtcNow.ToString("MM-dd HH:mm") + "  " + c.Name + " (" + c.Ver + "): " + why;
            AttestRecent.Add(line); while (AttestRecent.Count > 25) AttestRecent.RemoveAt(0);
            Log("STORE CHECK failed: " + c + " - " + why);
            if (_attestMode != AttestMode.Enforce || AttestExempt(c)) return;
            Send(c, new W(P.Banned).Str("this copy of Rago Extract couldn't be confirmed as the official Meta store version (" + Cut(why, 60) + ") - reinstall it from the Meta store, connect to Wi-Fi and try again").Frame());
            LeaveRoom(c); c.Refused = true; c.Out.Writer.TryComplete();
        }

        /// <summary>Housekeeping (under the lock): asked, but no answer within 90 s = a game that ignores the check.</summary>
        static void AttestTimeouts()
        {
            if (!AttestOn) return;
            long now = Now;
            foreach (var c in Clients.Values.ToList())
                if (c.AttestState == 1 && now - c.AttestAskT > AttestAnswerSecs && !c.Refused) AttestResult(c, false, "no answer to the store check");
        }

        /// <summary>Meta's verdict. unknown = Meta couldn't be asked (network / Meta down / our token wrong): never held against the player.</summary>
        static async Task<(bool ok, bool unknown, string why, string device, string hw)> AttestVerify(string token, string nonce)
        {
            string body;
            try
            {
                string q = "token=" + Uri.EscapeDataString(token) + "&access_token=" + Uri.EscapeDataString(_metaToken);
                var resp = await MetaHttp.GetAsync(_metaVerifyUrl + "?" + q);
                if (!resp.IsSuccessStatusCode)
                {
                    // some Graph endpoints want POST: try once more as a form post
                    var post = await MetaHttp.PostAsync(_metaVerifyUrl, new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = token, ["access_token"] = _metaToken }));
                    body = await post.Content.ReadAsStringAsync();
                    if (!post.IsSuccessStatusCode && !body.Contains("\"data\"")) return (false, true, "Meta answered HTTP " + (int)post.StatusCode + ": " + Cut(body, 160), "", "");
                }
                else body = await resp.Content.ReadAsStringAsync();
            }
            catch (Exception e) { return (false, true, "couldn't reach Meta: " + Cut(e.Message, 120), "", ""); }

            try
            {
                var root = JsonNode.Parse(body);
                if (root?["error"] != null) return (false, true, "Meta error (check the app token): " + Cut(root["error"]?["message"]?.ToString() ?? body, 160), "", "");
                var d = root?["data"]?[0];
                string msg = d?["message"]?.ToString() ?? "";
                string claims = d?["claims"]?.ToString();
                if (string.IsNullOrEmpty(claims)) return (false, false, "Meta says: " + (msg.Length > 0 ? msg : "no claims"), "", "");   // invalid signature / token expired
                string b64 = claims.Replace('-', '+').Replace('_', '/'); while (b64.Length % 4 != 0) b64 += "=";
                var c = JsonNode.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(b64)));
                string gotNonce = c?["request_details"]?["nonce"]?.ToString() ?? "";
                long ts = long.TryParse(c?["request_details"]?["timestamp"]?.ToString(), out var t) ? t : 0;
                string appState = c?["app_state"]?["app_integrity_state"]?.ToString() ?? "";
                string pkg = c?["app_state"]?["package_id"]?.ToString() ?? "";
                string ver = c?["app_state"]?["version"]?.ToString() ?? "";
                string devState = c?["device_state"]?["device_integrity_state"]?.ToString() ?? "";
                bool banned = c?["device_ban"]?["is_banned"]?.ToString() == "true";
                string device = "app " + appState + ", device " + devState + (ver.Length > 0 ? ", v" + ver : "");
                // (3.84) the headset ID - only trusted once the code and app match (a genuine, fresh token from Meta)
                string uid = c?["device_state"]?["unique_id"]?.ToString() ?? "";
                string hw = uid.Length == 0 ? "" : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("rago-hw:" + uid))).Substring(0, 32).ToLowerInvariant();
                if (gotNonce != nonce) return (false, false, "token for a different code (replayed?)", device, "");
                if (ts > 0 && Math.Abs(Now - ts) > 600) return (false, false, "token is old (" + (Now - ts) + " s)", device, "");
                if (!string.Equals(pkg, _metaPackage, StringComparison.Ordinal)) return (false, false, "different app (" + Cut(pkg, 60) + ")", device, "");
                if (banned) return (false, false, "headset is banned by Meta", device, hw);
                if (appState != "StoreRecognized") return (false, false, "not the Meta store copy (" + appState + ") - modified or sideloaded", device, hw);
                if (devState != "Advanced" && devState != "Basic") return (false, false, "headset not trusted (" + devState + ")", device, hw);
                return (true, false, "store copy, " + devState + " headset", "", hw);
            }
            catch (Exception e) { return (false, true, "couldn't read Meta's answer: " + Cut(e.Message, 120), "", ""); }
        }

        /// <summary>The owner panel's STORE CHECK section.</summary>
        static void AttestPanel(System.Text.StringBuilder sb, string sess)
        {
            sb.Append("<h2>Store check (Meta attestation)</h2>");
            if (!AttestConfigured)
            {
                sb.Append("<p class=dim>OFF - no Meta app token. In the Meta developer dashboard (Development &gt; API &gt; App Credentials) copy the App ID and App Secret, put <code>OC|APP_ID|APP_SECRET</code> in <code>meta_token.txt</code> in the server's data folder (or the RAGO_META_TOKEN environment variable), and restart the server.</p>");
                return;
            }
            sb.Append("<p>Mode: <b>").Append(_attestMode.ToString().ToUpperInvariant()).Append("</b> &middot; since the server started: ")
              .Append(_attPass).Append(" passed, ").Append(_attFail).Append(" failed, ").Append(_attNoAnswer).Append(" didn't answer, ")
              .Append(_attOld).Append(" on games older than ").Append(VerText(AttestMinVer)).Append(", ").Append(_attUnknown).Append(" couldn't be checked (Meta didn't answer)</p>");
            sb.Append("<p class=dim>WATCH checks everyone but refuses no one. ENFORCE refuses games that fail, don't answer, or are older than ")
              .Append(VerText(AttestMinVer)).Append(" (moderators and test accounts are never refused). Switch to ENFORCE once most players are on ")
              .Append(VerText(AttestMinVer)).Append(" and the failures below are really cheaters.</p>");
            foreach (var m in new[] { "off", "watch", "enforce" })
                sb.Append(Btn(sess, "attest", "", m.ToUpperInvariant(), "<input type=hidden name=mode value='" + m + "'>", m == "enforce" ? "red" : m == "watch" ? "orange" : ""));
            if (AttestRecent.Count > 0)
            {
                sb.Append("<p class=dim>Latest failures:</p><pre>");
                for (int i = AttestRecent.Count - 1; i >= 0; i--) sb.Append(H(AttestRecent[i])).Append('\n');
                sb.Append("</pre>");
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Rago.Relay;

namespace RagoServer
{
    /// <summary>
    /// (3.76) SERVER ANTI-CHEAT. Anything checked only inside the game can be switched off by changing the game ("one line of
    /// code"). This runs on the server, where players can't change it: every cloud save a player uploads is opened and
    /// compared with the last one we accepted from them. Money, XP and raid stats can only go up as fast as playing can
    /// make them (a budget that refills over time, plus what their black-market sales really paid). Anything above that is
    /// undone - the save is corrected, re-sealed and sent back to the game, which loads it - and the player gets a strike on
    /// the owner panel's ANTI-CHEAT list. 3 strikes = frozen: their money and XP can't go up at all until the owner clears
    /// them. The game's own checks (speed hack, modified game) report here too. Nothing here bans by itself.
    /// </summary>
    static partial class Program
    {
        sealed class Ledger
        {
            public string Key, Name = "?";
            public long Money, Xp, Raids, Extracts, Kills, Items;
            public double BudMoney = MoneyBurst, BudXp = XpBurst, BudRaids = RaidBurst, BudKills = KillBurst, BudItems = ItemBurst;
            public long T;            // when the last save was accepted (unix seconds)
            public long Credit;       // black-market money paid to them since (real sales: always allowed)
            public int Strikes; public bool Frozen;
            public string Last = "";  // the last thing caught
            public long LastT;
        }

        // how fast each thing can really go up (per hour of real time), and how much can build up (offline play, a big sell-off)
        // (3.77) tighter: was 600k an hour / 1M at once - a cheater could give themselves that much with no raids at all. Now
        // money mostly comes from extracting: MoneyPerExtract for each real extract, plus a little over time (trader jobs,
        // bunker jobs, selling things you already had). Black-market sales are always allowed on top (Credit).
        // (3.83) money is checked again (mod menus and memory editors were giving people millions), but far more loosely
        // than in 3.76: 1.5M an hour builds up to 3M, plus 750k for every extract and 150k for every item that left their
        // stash / bunker since the last save (sold), plus black-market sales. A legit sell-off fits easily; anything over is
        // trimmed back (the rest of the save is kept) and only a jump of 5M+ over the limit is a strike. Money is never frozen.
        const double MoneyRate = 1500000, MoneyBurst = 3000000;
        const long MoneyPerExtract = 750000, MoneyPerItemGone = 150000, MoneyStrikeOver = 5000000;
        const double XpRate = 40000, XpBurst = 40000;
        const double RaidRate = 12, RaidBurst = 6;
        const double KillRate = 150, KillBurst = 60;
        const double ItemRate = 250, ItemBurst = 250;
        const int FreezeAt = 3;

        static readonly Dictionary<string, Ledger> Ledgers = new Dictionary<string, Ledger>();
        static bool _ledgersLoaded, _ledgersDirty;

        static void LoadLedgers()
        {
            if (_ledgersLoaded) return;
            _ledgersLoaded = true;
            foreach (var f in Lines("anticheat.tsv"))
            {
                if (f.Length < 18) continue;
                long L(int i) => long.TryParse(f[i], out var v) ? v : 0;
                double D(int i) => double.TryParse(f[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
                Ledgers[f[0]] = new Ledger
                {
                    Key = f[0], Name = f[1], Money = L(2), Xp = L(3), Raids = L(4), Extracts = L(5), Kills = L(6), Items = L(7),
                    BudMoney = D(8), BudXp = D(9), BudRaids = D(10), BudKills = D(11), BudItems = D(12),
                    T = L(13), Credit = L(14), Strikes = (int)L(15), Frozen = f[16] == "1", Last = f[17], LastT = f.Length > 18 ? L(18) : 0
                };
            }
            // (3.77) one-time amnesty: air drops gave everyone false "spawned a raider" strikes, and 3 strikes froze their
            // money (selling paid nothing, the save was put back and they were sent to the bunker). Clear them all, once.
            if (!Lines("ac_amnesty.txt").Any(f => f.Length > 0 && f[0] == "3.77"))
            {
                int n = 0;
                foreach (var l in Ledgers.Values) if (l.Strikes > 0 || l.Frozen) { l.Strikes = 0; l.Frozen = false; l.BudMoney = MoneyBurst; l.Last = "cleared (3.77: air drop false strikes)"; l.LastT = Now; n++; }
                Save("ac_amnesty.txt", new[] { "3.77" });
                if (n > 0) { _ledgersDirty = true; SaveLedgers(); }
                Log("anti-cheat: cleared the strikes of " + n + " player(s) (air drop false positives)");
            }
        }

        // (3.82) LAG FIX: this used to rewrite the whole anticheat.tsv (every player ever) on EVERY cloud save - many times a
        // second with 40+ online, while holding the lock every shot and pose waits on. Now it's only marked changed, and
        // Housekeeping writes it every 5 s, outside the lock (LedgerLines takes the snapshot).
        static void SaveLedgers() { }

        /// <summary>The ledger file's lines if anything changed since the last write (call under Lock), else null.</summary>
        static string[] LedgerLines()
        {
            if (!_ledgersDirty) return null;
            _ledgersDirty = false;
            string N(double d) => d.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            return Ledgers.Values.Select(l => string.Join("\t", Clean(l.Key), Clean(l.Name), l.Money, l.Xp, l.Raids, l.Extracts, l.Kills, l.Items,
                N(l.BudMoney), N(l.BudXp), N(l.BudRaids), N(l.BudKills), N(l.BudItems), l.T, l.Credit, l.Strikes, l.Frozen ? "1" : "0", Clean(l.Last), l.LastT)).ToArray();
        }

        static Ledger LedgerFor(string key) { LoadLedgers(); return Ledgers.TryGetValue(key, out var l) ? l : null; }

        /// <summary>A black-market sale paid this player real money: it's allowed on top of the budget.</summary>
        static void AcCredit(string key, int money)
        {
            if (string.IsNullOrEmpty(key) || money <= 0) return;
            var l = LedgerFor(key); if (l == null) return;
            l.Credit += money; _ledgersDirty = true;
        }

        /// <summary>Wiped: start them from scratch (and forget their strikes - the cheated progress is gone).</summary>
        static void AcForget(string key)
        {
            LoadLedgers();
            if (key != null && Ledgers.Remove(key)) { _ledgersDirty = true; SaveLedgers(); }
        }

        static void AcFlag(Ledger l, string what, bool strike)
        {
            l.Last = what; l.LastT = Now;
            if (strike) { l.Strikes++; if (l.Strikes >= FreezeAt && !l.Frozen) { l.Frozen = true; what += " - FROZEN (" + l.Strikes + " strikes)"; } }
            _ledgersDirty = true;
            Note("ANTI-CHEAT " + l.Name + ": " + what);
        }

        // ---- the save's seal (the same keys the game uses; the game's id differs on Quest and PC, so each is tried)
        static readonly string[] AppIds = { "com.rago.extract", "com.Rago.RagoExtract", "com.Rago.Rago-Extract", "com.Rago.Rago Extract", "com.DefaultCompany.RagoExtract", "rago" };
        static readonly byte[] SealMagic = { 0x52, 0x47, 0x58, 0x02 };
        static readonly Dictionary<string, (byte[] k1, byte[] k2)> SealKeys = new Dictionary<string, (byte[], byte[])>();
        static (byte[] k1, byte[] k2) KeysFor(string id)
        {
            if (SealKeys.TryGetValue(id, out var k)) return k;
            string a = "r4g0", b = "-xtr4ct-", c = "s4v3", d = "|" + id + "|";
            using var sha = SHA256.Create();
            k = (sha.ComputeHash(Encoding.UTF8.GetBytes(c + d + a + b + "enc#7741")), sha.ComputeHash(Encoding.UTF8.GetBytes(b + a + d + c + "mac#1309")));
            SealKeys[id] = k;
            return k;
        }

        /// <summary>The save's JSON and which game id sealed it, or null if it doesn't open with any of them.</summary>
        static (string json, string id)? Unseal(byte[] all)
        {
            if (all == null || all.Length < SealMagic.Length + 16 + 16 + 32) return null;
            for (int i = 0; i < SealMagic.Length; i++) if (all[i] != SealMagic[i]) return null;
            int bodyLen = all.Length - 32;
            foreach (var id in AppIds)
            {
                var (k1, k2) = KeysFor(id);
                byte[] mac; using (var h = new HMACSHA256(k2)) mac = h.ComputeHash(all, 0, bodyLen);
                if (!CryptographicOperations.FixedTimeEquals(mac, all.AsSpan(bodyLen, 32))) continue;
                try
                {
                    using var aes = Aes.Create();
                    aes.Key = k1; aes.IV = all.AsSpan(SealMagic.Length, 16).ToArray();
                    using var dec = aes.CreateDecryptor();
                    var plain = dec.TransformFinalBlock(all, SealMagic.Length + 16, bodyLen - SealMagic.Length - 16);
                    return (Encoding.UTF8.GetString(plain), id);
                }
                catch { return null; }
            }
            return null;
        }

        static byte[] Reseal(string json, string id)
        {
            var (k1, k2) = KeysFor(id);
            using var aes = Aes.Create();
            aes.Key = k1; aes.GenerateIV();
            byte[] plain = Encoding.UTF8.GetBytes(json), cipher;
            using (var enc = aes.CreateEncryptor()) cipher = enc.TransformFinalBlock(plain, 0, plain.Length);
            var body = new byte[SealMagic.Length + 16 + cipher.Length];
            Buffer.BlockCopy(SealMagic, 0, body, 0, SealMagic.Length);
            Buffer.BlockCopy(aes.IV, 0, body, SealMagic.Length, 16);
            Buffer.BlockCopy(cipher, 0, body, SealMagic.Length + 16, cipher.Length);
            byte[] mac; using (var h = new HMACSHA256(k2)) mac = h.ComputeHash(body);
            var outp = new byte[body.Length + 32];
            Buffer.BlockCopy(body, 0, outp, 0, body.Length); Buffer.BlockCopy(mac, 0, outp, body.Length, 32);
            return outp;
        }

        static long Num(JsonNode root, string f) { try { var v = root?[f]; return v == null ? 0 : (long)v.GetValue<double>(); } catch { return 0; } }
        static int Count(JsonNode root, string f) { try { return root?[f] is JsonArray a ? a.Count : 0; } catch { return 0; } }

        /// <summary>
        /// Check an upload before it's stored. Returns the blob to store (the same one, or a corrected one), the revision to
        /// store it under, and whether the player must be sent the corrected copy. Null = don't store it at all.
        /// </summary>
        static (byte[] blob, int rev, bool resend)? AcCheckSave(Client c, int rev, byte[] blob)
        {
            if (IsDev(c.Key)) { AcForget(c.Key); return (blob, rev, false); }   // the owner's test accounts spawn things on purpose
            var open = Unseal(blob);
            if (open == null)
            {
                // not sealed with any key we know: made by hand, or a game build with an id we don't know yet. Kept as it
                // was before (the real game won't load a forged one anyway) and noted, without a strike.
                var lb = LedgerFor(c.Key) ?? NewLedger(c);
                if (!lb.Last.StartsWith("save couldn't be checked") || Now - lb.LastT > 3600) { AcFlag(lb, "save couldn't be checked (unknown seal - forged, or a new game build)", false); SaveLedgers(); }
                return (blob, rev, false);
            }
            JsonNode root;
            try { root = JsonNode.Parse(open.Value.json); } catch { return null; }
            if (root == null) return null;

            long money = Num(root, "money"), xp = Num(root, "xp"), raids = Num(root, "raids"), extracts = Num(root, "extracts"), kills = Num(root, "kills");
            long items = Count(root, "stash") + Count(root, "bunkerFloor") + Count(root, "medCabinet") + Count(root, "mailbox");
            long now = Now;
            var l = LedgerFor(c.Key);
            var fixes = new List<string>();
            bool strike = false;

            if (l == null)
            {
                // the first save we've seen from them: it's their starting point. Only the impossible is undone - an account
                // with more than its own raid record could ever explain (the same rule the game uses on old saves).
                l = NewLedger(c);
                // (3.77) money and XP (level) have no limit any more - players can have as much as they want
                if (extracts > raids) { fixes.Add("extracts " + extracts + " > raids " + raids); extracts = raids; }
                if (fixes.Count > 0) strike = true;
            }
            else
            {
                // refill each budget for the time since the last save (capped), then spend it on what went up
                double hours = Math.Clamp((now - l.T) / 3600.0, 0, 72);
                l.BudMoney = Math.Min(MoneyBurst, l.BudMoney + MoneyRate * hours);
                l.BudXp = Math.Min(XpBurst, l.BudXp + XpRate * hours);
                l.BudRaids = Math.Min(RaidBurst, l.BudRaids + RaidRate * hours);
                l.BudKills = Math.Min(KillBurst, l.BudKills + KillRate * hours);
                l.BudItems = Math.Min(ItemBurst, l.BudItems + ItemRate * hours);

                long Spend(string what, long had, long now_, ref double bud, long extra, bool frozen)
                {
                    long up = now_ - had;
                    if (up <= 0) return now_;
                    double room = frozen ? 0 : bud + extra;
                    if (up <= room) { bud = Math.Max(0, bud - Math.Max(0, up - extra)); return now_; }
                    long ok = had + (long)room;
                    fixes.Add(what + " +" + up + " (allowed +" + (long)room + ")");
                    // (3.77) a little over the money limit is put right quietly; only a big jump is a strike
                    if (what != "money" || up - (long)room >= 500000) strike = true;
                    bud = 0;
                    return ok;
                }
                // raids and extracts first: (3.77) each real extract since the last save lets more money in (you sell what you brought out)
                raids = Spend("raids", l.Raids, raids, ref l.BudRaids, 0, false);
                if (extracts > raids) { fixes.Add("extracts " + extracts + " > raids " + raids); extracts = raids; }
                if (extracts - l.Extracts > raids - l.Raids && extracts > l.Extracts) { fixes.Add("extracts jumped"); extracts = l.Extracts + Math.Max(0, raids - l.Raids); }
                // (3.83) money: limited again (generously) - see MoneyRate. XP is still unlimited.
                long moneyExtra = Math.Max(0, extracts - l.Extracts) * MoneyPerExtract + Math.Max(0, l.Items - items) * MoneyPerItemGone + Math.Max(0, l.Credit);
                {
                    long had = l.Money, up = money - had;
                    double room = l.BudMoney + moneyExtra;
                    if (up > 0 && up > room)
                    {
                        long ok = had + (long)room;
                        fixes.Add("money +" + up.ToString("N0") + " (allowed +" + ((long)room).ToString("N0") + ")");
                        if (up - (long)room >= MoneyStrikeOver) strike = true;
                        money = ok; l.BudMoney = 0;
                    }
                    else if (up > 0) l.BudMoney = Math.Max(0, l.BudMoney - Math.Max(0, up - moneyExtra));
                }
                l.Credit = 0;
                kills = Spend("kills", l.Kills, kills, ref l.BudKills, 0, false);
                // items: only flagged (a big haul is possible; the owner decides)
                long upItems = items - l.Items;
                if (upItems > 0)
                {
                    if (upItems > l.BudItems) AcFlag(l, "stash +" + upItems + " items in one go (allowed ~" + (long)l.BudItems + ") - check them", false);
                    l.BudItems = Math.Max(0, l.BudItems - upItems);
                }
            }

            money = Math.Clamp(money, 0, int.MaxValue); xp = Math.Clamp(xp, 0, int.MaxValue);
            l.Name = c.Name; l.Money = money; l.Xp = xp; l.Raids = raids; l.Extracts = extracts; l.Kills = kills; l.Items = items; l.T = now;
            _ledgersDirty = true;

            bool skinsFixed = false;
            try { skinsFixed = ApplySkinRules(c, root); } catch (Exception e) { Log("skin rules " + c + ": " + e.Message); }   // (3.82) SkinWipe.cs

            if (fixes.Count == 0 && !skinsFixed) { SaveLedgers(); return (blob, rev, false); }

            // caught (or skins taken): put the save right, seal it again and make it newer than theirs, so the game loads it
            if (fixes.Count > 0) AcFlag(l, "impossible gain undone: " + string.Join(", ", fixes), strike);
            SaveLedgers();
            int newRev = Math.Max(rev, 0) + 1;
            root["money"] = (int)money; root["xp"] = (int)xp; root["raids"] = (int)raids; root["extracts"] = (int)extracts; root["kills"] = (int)kills;
            root["cloudRev"] = newRev;
            try { return (Reseal(root.ToJsonString(PlainJson), open.Value.id), newRev, true); }   // (3.82) plain escaping, like the game writes
            catch (Exception e) { Log("anti-cheat reseal: " + e.Message); return null; }
        }

        static Ledger NewLedger(Client c)
        {
            var l = new Ledger { Key = c.Key, Name = c.Name, T = Now };
            Ledgers[c.Key] = l; _ledgersDirty = true;
            return l;
        }

        /// <summary>The game's own checks caught something on this device.</summary>
        static void OnAcReport(Client c, string what, string detail)
        {
            if (string.IsNullOrEmpty(c.Key)) return;
            what = Clean(what); detail = Clean(detail);
            if (what.Length > 40) what = what.Substring(0, 40);
            if (detail.Length > 120) detail = detail.Substring(0, 120);
            var l = LedgerFor(c.Key) ?? NewLedger(c);
            l.Name = c.Name;
            // one note per kind every 10 minutes (a speed hack would report over and over)
            if (l.Last.StartsWith("game: " + what) && Now - l.LastT < 600) return;
            AcFlag(l, "game: " + what + (detail.Length > 0 ? " (" + detail + ")" : ""), false);
            SaveLedgers();
        }

        // ---- (3.76) TEST ACCOUNTS: the tester tools (god mode, spawning) used to unlock for whoever's callsign was
        // "test#1714" - something the game decided on its own, so anyone could fake it. Now the server says who's a test
        // account (owner panel: "Make test account"), in the Role message: U8 mod (1/0) then Bool test account.
        static readonly Dictionary<string, string> Devs = new Dictionary<string, string>();
        static bool _devsLoaded;
        static bool IsDev(string key)
        {
            if (!_devsLoaded) { _devsLoaded = true; foreach (var f in Lines("devs.tsv")) if (f.Length >= 2) Devs[f[0]] = f[1]; }
            return !string.IsNullOrEmpty(key) && Devs.ContainsKey(key);
        }
        // (3.81) then Bool spawn menu: the owner gives the SPAWN menu (items, ammo, raiders) to only the players they pick
        // (owner panel: "Give spawn menu"). Moderators no longer get spawning; test accounts still have it.
        static byte[] RoleFrame(string key) => new W(P.Role).U8((byte)(Mods.ContainsKey(key ?? "") ? 1 : 0)).Bool(IsDev(key)).Bool(IsSpawner(key)).Frame();

        static readonly Dictionary<string, string> Spawners = new Dictionary<string, string>();
        static bool _spawnersLoaded;
        static bool HasSpawnGrant(string key)
        {
            if (!_spawnersLoaded) { _spawnersLoaded = true; foreach (var f in Lines("spawners.tsv")) if (f.Length >= 2) Spawners[f[0]] = f[1]; }
            return !string.IsNullOrEmpty(key) && Spawners.ContainsKey(key);
        }
        /// <summary>May use the spawn menu: given it on the owner panel, or a test account.</summary>
        static bool IsSpawner(string key) => HasSpawnGrant(key) || IsDev(key);
        static string SetSpawner(string key, string name, bool on)
        {
            HasSpawnGrant(key);
            if (on) Spawners[key] = name; else if (!Spawners.Remove(key)) return name + " doesn't have the spawn menu";
            Save("spawners.tsv", Spawners.Select(kv => Clean(kv.Key) + "\t" + Clean(kv.Value)));
            var c = Clients.Values.FirstOrDefault(x => x.Key == key); if (c != null) Send(c, RoleFrame(key));
            Note(name + (on ? " was given the spawn menu" : " no longer has the spawn menu"));
            return name + (on ? " has the spawn menu now" : " no longer has the spawn menu");
        }
        static string SetDev(string key, string name, bool on)
        {
            IsDev(key);
            if (on) Devs[key] = name; else if (!Devs.Remove(key)) return name + " isn't a test account";
            Save("devs.tsv", Devs.Select(kv => Clean(kv.Key) + "\t" + Clean(kv.Value)));
            var c = Clients.Values.FirstOrDefault(x => x.Key == key); if (c != null) Send(c, RoleFrame(key));
            Note(name + (on ? " is now a test account (tester tools)" : " is no longer a test account"));
            return name + (on ? " is now a test account" : " is no longer a test account");
        }

        // ---- (3.76) RELAY FILTER. Everything players do in a raid goes through this server, so the server can refuse the
        // tester-only actions (spawning raiders, carts, going invisible to AI, spawning loads of items) from anyone who isn't a
        // moderator or test account - however the game on their headset has been modded. Game messages are batches:
        // [2][len lo][len hi][msg type][...]... (channel 1 = system text, passed on). Msg types are NetGame.Msg.
        const byte MsgPose = 2, MsgItemSpawned = 7, MsgHidden = 18, MsgNpcSpawnAsk = 19, MsgNpcSpawned = 20, MsgCartSpawn = 31;

        // ---- (3.77) MOVEMENT CHECK. A pose is [type][flags][flags2][float clock]([short cart] when riding)[float x, y, z]....
        // Over each second of real time (server clock - packets bunching up don't matter) a player on foot can't cover more
        // than about 5 m (sprinting + a stim). Anything over MaxSpeed, or rising faster than MaxRise, is a too-fast second.
        // One-off jumps happen (spawning, the game putting you back on solid ground), so only a run of them counts:
        // SpeedHitsToCatch too-fast seconds within 30 s = caught (noted on the owner panel's log; the third time in one
        // connection they're kicked out of the raid). No strike: a false alarm can never freeze anyone's money.
        const float MaxSpeed = 12f, MaxRise = 9f;
        const int SpeedHitsToCatch = 4;

        static void AcCheckMove(Client c, byte[] data, int at, int len)
        {
            int end = at + 2 + len;
            if (len < 1 + 1 + 1 + 4 + 12) return;
            byte f = data[at + 3], f2 = data[at + 4];
            long now = Environment.TickCount64;
            if (!ReferenceEquals(c.PoseRoom, c.Room)) { c.PoseRoom = c.Room; c.PoseHas = false; c.SpeedHits.Clear(); }
            bool dead = (f & 1) != 0, riding = (f2 & 8) != 0, knocked = (f2 & 16) != 0;   // (3.82) 16: knocked down (a ragdoll, flying)
            if (dead || riding || knocked) { c.PoseHas = false; return; }   // carts are fast and their poses are seat-relative; dead / knocked bodies get flung
            int p = at + 2 + 1 + 1 + 1 + 4;
            if (p + 12 > end) return;
            float x = BitConverter.ToSingle(data, p), y = BitConverter.ToSingle(data, p + 4), z = BitConverter.ToSingle(data, p + 8);
            if (float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(z) || float.IsInfinity(x) || float.IsInfinity(y) || float.IsInfinity(z)) return;
            if (!c.PoseHas) { c.PoseHas = true; c.PoseX = x; c.PoseY = y; c.PoseZ = z; c.PoseT = now; return; }
            long dtMs = now - c.PoseT;
            if (dtMs < 1000) return;
            float dt = dtMs / 1000f, dx = x - c.PoseX, dz = z - c.PoseZ, dy = y - c.PoseY;
            float flat = (float)Math.Sqrt(dx * dx + dz * dz) / dt, rise = dy / dt;
            c.PoseX = x; c.PoseY = y; c.PoseZ = z; c.PoseT = now;
            if (dtMs > 5000) return;   // a long gap (lag, a pause): can't tell how they got there
            if (flat <= MaxSpeed && rise <= MaxRise) return;
            c.SpeedHits.Add(now);
            c.SpeedHits.RemoveAll(t => now - t > 30000);
            if (c.SpeedHits.Count >= SpeedHitsToCatch)
            {
                c.SpeedHits.Clear();
                AcCaught(c, flat > MaxSpeed ? "moving too fast (speed / fly hack)" : "flying upward (fly hack)", false);
                Note("SPEED " + c.Name + ": " + flat.ToString("0.0") + " m/s across, " + rise.ToString("0.0") + " m/s up");
            }
        }
        const int ItemsPerMinFlag = 80, ItemsPerMinMax = 160;   // (3.77) was 150 / 300: dropping things you carry is a few dozen a minute at most
        const int AirDropNpcCap = 15;   // 3 per air drop: the random one plus a few radio calls

        static bool Trusted(Client c) => !string.IsNullOrEmpty(c.Key) && (Mods.ContainsKey(c.Key) || IsSpawner(c.Key));   // (3.81) + the spawn menu

        // ---- (3.80) VERIFIED BADGES. The name-tape badge (owner crown, MOD, CC) used to be whatever a player's own game
        // claimed - a hacked copy just wore one. Now the server keeps who really has each badge and tells everyone in a raid /
        // the Market (P.Badges); games only draw a badge the server backs up. Moderators come from mods.tsv; owner / CC badges
        // are recorded in badges.tsv when the owner panel gives them (and switched on / off there).
        const byte BadgeOwn = 1, BadgeMod = 2, BadgeCc = 4;
        static readonly Dictionary<string, byte> BadgeKeys = new Dictionary<string, byte>();
        static bool _badgesLoaded;
        static void LoadBadges()
        {
            if (_badgesLoaded) return; _badgesLoaded = true;
            foreach (var f in Lines("badges.tsv")) if (f.Length >= 2 && byte.TryParse(f[1], out var b)) BadgeKeys[f[0]] = b;
        }
        static byte BadgeBitsOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0;
            LoadBadges();
            byte b = BadgeKeys.TryGetValue(key, out var v) ? (byte)(v & (BadgeOwn | BadgeCc)) : (byte)0;
            if (Mods.ContainsKey(key)) b |= BadgeMod;
            return b;
        }
        static void SetBadge(string key, byte bit, bool on)
        {
            if (string.IsNullOrEmpty(key)) return;
            LoadBadges();
            byte b = BadgeKeys.TryGetValue(key, out var v) ? v : (byte)0;
            byte nb = on ? (byte)(b | bit) : (byte)(b & ~bit);
            if (nb == b) return;
            if (nb == 0) BadgeKeys.Remove(key); else BadgeKeys[key] = nb;
            Save("badges.tsv", BadgeKeys.Select(kv => Clean(kv.Key) + "\t" + kv.Value + "\t" + Clean(Players.TryGetValue(kv.Key, out var k) ? k.Name : "")));
            BadgesChangedFor(key);
        }
        /// <summary>Someone's badges changed: everyone in their room gets the new list.</summary>
        static void BadgesChangedFor(string key) { foreach (var c in Clients.Values.ToList()) if (c.Key == key && c.Room != null) SendBadges(c.Room); }
        /// <summary>The room's list of who really has a badge: count, then [u64 id][u8 bits] (sent when anyone joins).</summary>
        static void SendBadges(Room room)
        {
            if (room == null) return;
            var list = room.Members.Where(m => Pub(m) == m.Name).Select(m => (m.Id, b: BadgeBitsOf(m.Key))).Where(x => x.b != 0).ToList();   // (3.82) undercover: no badge
            var w = new W(P.Badges).U16(list.Count);
            foreach (var (id, b) in list) w.U64(id).U8(b);
            var f = w.Frame();
            foreach (var o in room.Members) Send(o, f);
        }

        /// <summary>(3.81) Once: CC and owner badges given BEFORE the server kept badges.tsv (3.80) were never recorded, so
        /// other players' games hid them. Every known player's stored cloud save is opened; one that says creator / owner
        /// gets that badge on the list. Runs a single time (marker badges_backfill.txt); the owner panel can switch any off.</summary>
        static void BackfillBadges()
        {
            if (Lines("badges_backfill.txt").Any()) return;
            int cc = 0, own = 0;
            foreach (var kv in Players.ToList())
            {
                try
                {
                    var path = CloudPath(kv.Key);
                    if (!File.Exists(path)) continue;
                    var all = File.ReadAllBytes(path);
                    if (all.Length < 5) continue;
                    var open = Unseal(all.Skip(4).ToArray());
                    if (open == null) continue;
                    var root = JsonNode.Parse(open.Value.json);
                    bool Flag(string f) { try { return root?[f] != null && root[f].GetValue<bool>(); } catch { return false; } }
                    if (Flag("creator")) { SetBadge(kv.Key, BadgeCc, true); cc++; Log("badge backfill: " + kv.Value.Name + " CC"); }
                    if (Flag("owner")) { SetBadge(kv.Key, BadgeOwn, true); own++; Log("badge backfill: " + kv.Value.Name + " owner"); }
                }
                catch (Exception e) { Log("badge backfill " + kv.Value.Name + ": " + e.Message); }
            }
            Save("badges_backfill.txt", new[] { DateTime.UtcNow.ToString("u") + "\t" + cc + " CC\t" + own + " owner" });
            Log("BADGES: recorded " + cc + " CC and " + own + " owner badge(s) from existing saves");
        }

        // ---- (3.80) INVISIBLE PLAYERS. A hacked copy can switch on the editor-only spectator mode: it stops sending its
        // body (nobody sees it) but keeps sending everything else - shooting, hitting, looting. Every real player in a raid /
        // the Market sends its pose many times a second (alive or dead), so: in the room 20 s+ and no body for 10 s, their
        // shots, hits and looting are thrown away, it's noted on the panel, and if it keeps up they're kicked from the raid.
        // (Moderators and test accounts can still spectate.) No strike: it can never freeze anyone's money.
        const byte MsgFire = 3, MsgHitPlayer = 4, MsgItemTaken = 6, MsgNpcHit = 9, MsgBlast = 16, MsgCrateOpen = 23, MsgLockBroken = 27;
        static bool NeedsBody(byte type) => type == MsgFire || type == MsgHitPlayer || type == MsgItemTaken || type == MsgNpcHit || type == MsgBlast || type == MsgCrateOpen || type == MsgLockBroken;
        static bool Bodiless(Client c, long now) => now - c.RoomSinceMs > 20000 && now - Math.Max(c.LastPoseMs, c.RoomSinceMs) > 10000;

        /// <summary>The data with any forbidden messages taken out (the same array if nothing was), or null if nothing's left.</summary>
        static byte[] AcFilterRelay(Client c, byte[] data)
        {
            if (data == null || data.Length < 4 || data[0] != 2) return data;
            bool trusted = Trusted(c);
            List<(int at, int len)> keep = null;
            int i = 1, end = data.Length, n = 0;
            while (i + 2 <= end)
            {
                int len = data[i] | (data[i + 1] << 8);
                if (len <= 0 || i + 2 + len > end) break;   // malformed: the game stops reading here too
                int at = i; i += 2 + len; n++;
                byte type = data[at + 2];
                string bad = null;
                if (!trusted && NeedsBody(type) && Bodiless(c, Environment.TickCount64))
                {
                    // (3.80) an invisible player: drop it, note it now and then, kick from the raid if it carries on
                    if (keep == null) { keep = new List<(int, int)>(); ScanKeep(data, at, keep); }
                    long nowMs = Environment.TickCount64;
                    if (nowMs - c.GhostNoteMs > 5000) { c.GhostNoteMs = nowMs; AcCaught(c, "acting while invisible (sending no body - spectator hack)", false); }
                    if (c.Room == null) return null;   // just kicked
                    continue;
                }
                switch (type)
                {
                    case MsgPose:
                        c.LastPoseMs = Environment.TickCount64;   // (3.80) they have a body
                        if (!trusted) AcCheckMove(c, data, at, len);   // (3.77) speed / fly hacks (only noted and kicked - the pose still goes out)
                        break;
                    case MsgNpcSpawnAsk:
                        if (trusted && IsSpawner(c.Key)) { if (c.Room != null) c.Room.TrustedAskT = Environment.TickCount64; }   // (3.81) only the spawn menu, not every moderator
                        else bad = "spawned a raider (tester tool)";
                        break;
                    case MsgNpcSpawned:
                        // a raider spawned by a tester tool: fine from a moderator / test account, or from the raid's host
                        // straight after one of them asked it to
                        // (3.77) or by the game itself: an air drop lands with The Courier and two guards, spawned by one player
                        // for everyone. That used to count as the tester tool - a strike each, kicked to the bunker on the third,
                        // and after 3 strikes the player's money was frozen (selling paid nothing and reset them). A raid gets
                        // AirDropNpcCap of these (a few drops' worth); only past that is it the cheat.
                        if (!trusted && !(c.Room != null && c.Room.Host == c && Environment.TickCount64 - c.Room.TrustedAskT < 10000))
                        {
                            if (c.Room != null && c.Room.GameNpcSpawns < AirDropNpcCap) c.Room.GameNpcSpawns++;
                            else bad = "spawned a raider (tester tool)";
                        }
                        break;
                    case MsgCartSpawn:
                        if (!trusted) bad = "spawned a vehicle (tester tool)";
                        break;
                    case MsgHidden:
                        // (3.82) invisible is for test accounts only now: from a moderator / spawn-menu player (an older game
                        // still showed them the button) it's just dropped, no strike; from anyone else it's the cheat
                        if (len >= 2 && data[at + 3] != 0 && !IsDev(c.Key))
                        {
                            if (!trusted) bad = "made themselves invisible to raiders (tester tool)";
                            else { if (keep == null) { keep = new List<(int, int)>(); ScanKeep(data, at, keep); } continue; }
                        }
                        break;
                    case MsgItemSpawned:
                        if (trusted) break;
                        long min = Environment.TickCount64 / 60000;
                        if (c.ItemMin != min) { c.ItemMin = min; c.ItemN = 0; c.ItemFlagged = false; }
                        c.ItemN++;
                        if (c.ItemN > ItemsPerMinFlag && !c.ItemFlagged) { c.ItemFlagged = true; AcCaught(c, "spawned " + c.ItemN + "+ items in a minute", c.ItemN > ItemsPerMinMax); }
                        if (c.ItemN > ItemsPerMinMax) bad = "spawning items (over " + ItemsPerMinMax + " a minute)";
                        break;
                }
                if (bad != null)
                {
                    if (keep == null) { keep = new List<(int, int)>(); ScanKeep(data, at, keep); }
                    AcCaught(c, bad, true);
                    continue;
                }
                keep?.Add((at, 2 + len));
            }
            if (keep == null) return data;
            if (keep.Count == 0) return null;
            var outp = new byte[1 + keep.Sum(k => k.len)];
            outp[0] = 2; int o = 1;
            foreach (var (at, len) in keep) { Buffer.BlockCopy(data, at, outp, o, len); o += len; }
            return outp;
        }

        /// <summary>The messages before <paramref name="upTo"/> (all allowed, or we'd have started the list sooner).</summary>
        static void ScanKeep(byte[] data, int upTo, List<(int at, int len)> keep)
        {
            int i = 1;
            while (i < upTo && i + 2 <= data.Length)
            {
                int len = data[i] | (data[i + 1] << 8);
                if (len <= 0) break;
                keep.Add((i, 2 + len)); i += 2 + len;
            }
        }

        /// <summary>Someone used a cheat the server can see. A strike (at most one per kind every 10 minutes), and the third
        /// time this connection does it they're kicked out of the raid / Market.</summary>
        static void AcCaught(Client c, string what, bool strike)
        {
            if (string.IsNullOrEmpty(c.Key)) return;
            long now = Now;
            if (c.AcLastStrike.TryGetValue(what, out var t) && now - t < 600) { c.AcHits++; }
            else
            {
                c.AcLastStrike[what] = now;
                c.AcHits++;
                var l = LedgerFor(c.Key) ?? NewLedger(c);
                l.Name = c.Name;
                AcFlag(l, "caught by the server: " + what, strike);
                SaveLedgers();
            }
            if (c.AcHits == 3 && c.Room != null)
            {
                Note("ANTI-CHEAT kicked " + c.Name + " out of " + c.Room.Name + " (" + what + ")");
                LeaveRoom(c);
                Send(c, new W(P.Kicked).Str("kicked by the anti-cheat: " + what).Frame());
                c.AcHits = 0;
            }
        }

        static string AcClear(string key)
        {
            var l = LedgerFor(key); if (l == null) return "Not on the list";
            l.Strikes = 0; l.Frozen = false; l.Last = ""; l.LastT = 0; _ledgersDirty = true; SaveLedgers();
            Note("anti-cheat cleared for " + l.Name);
            return "Cleared " + l.Name;
        }

        /// <summary>The owner panel's ANTI-CHEAT list: everyone caught, newest first.</summary>
        static void AcPanel(StringBuilder sb, string sess)
        {
            LoadLedgers();
            var caught = Ledgers.Values.Where(l => l.Strikes > 0 || l.Frozen || l.Last.Length > 0).OrderByDescending(l => l.LastT).Take(100).ToList();
            sb.Append("<h2>Anti-cheat (").Append(caught.Count).Append(")</h2><p class=dim>Every save is checked here on the server: money, XP and raid stats can only go up as fast as playing can make them. ")
              .Append("Impossible gains are undone by themselves and give a strike; ").Append(FreezeAt).Append(" strikes freeze their money and XP until you clear them. ")
              .Append("\"game:\" lines are the game's own checks (speed hack, modified game) - look before you ban.</p>");
            if (caught.Count == 0) { sb.Append("<p class=dim>Nobody caught.</p>"); return; }
            sb.Append("<table><tr><th>Player</th><th>Strikes</th><th>Last caught</th><th>Now has</th><th></th></tr>");
            foreach (var l in caught)
                sb.Append("<tr><td>").Append(H(l.Name)).Append(l.Frozen ? " <b class=err>FROZEN</b>" : "").Append("</td><td>").Append(l.Strikes)
                  .Append("</td><td>").Append(H(l.Last)).Append("<br><span class=dim>").Append(l.LastT > 0 ? DateTimeOffset.FromUnixTimeSeconds(l.LastT).UtcDateTime.ToString("MM-dd HH:mm") + " UTC" : "").Append("</span></td><td>$")
                  .Append(l.Money.ToString("N0")).Append(", ").Append(l.Xp.ToString("N0")).Append(" xp, ").Append(l.Raids).Append(" raids</td><td>")
                  .Append(Btn(sess, "acclear", l.Key, "Clear")).Append(Btn(sess, "wipe", l.Key, "Wipe", "", "orange")).Append(BanForm(sess, l.Key)).Append("</td></tr>");
            sb.Append("</table>");
        }
    }
}

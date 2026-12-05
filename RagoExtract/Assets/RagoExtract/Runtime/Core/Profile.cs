using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Rago
{
    /// <summary>An item left on the bunker floor (or a table, a shelf top...) and exactly where it was.</summary>
    [System.Serializable]
    public class FloorItem { public ItemData item; public Vector3 pos; public Quaternion rot = Quaternion.identity; }
    [System.Serializable] public class MailItem { public ItemData item; public string note = ""; public long time; }   // the bunker's DELIVERIES screen (item null = just a message, e.g. "SOLD ... for $")

    /// <summary>Persistent player progress: money, stash, loadout, stats, settings. Saved as JSON.</summary>
    [System.Serializable]
    public class Profile : ISerializationCallbackReceiver
    {
        // (3.83) MONEY IS SCRAMBLED IN MEMORY. Memory editors (GameGuardian, Cheat Engine) find your money by searching for
        // the number you see and changing it. The real amount is now kept XOR'd with a key that changes every time it's set,
        // plus a check value - the number on screen is never in memory as-is. `money` is only filled in while the save is
        // being written (the cloud save and the server still read "money"): changing it does nothing.
        [SerializeField] int money = 6000;
        [System.NonSerialized] int _mk, _mv, _mc; [System.NonSerialized] bool _mSet;
        static int _mSeed = System.Environment.TickCount;
        /// <summary>The player's money (the only way to read or change it).</summary>
        public int Money
        {
            get
            {
                if (!_mSet) StoreMoney(money);
                int v = _mv ^ _mk;
                if (MoneyCheck(v, _mk) != _mc) { MoneyEdited = true; StoreMoney(v); }   // the scrambled value was changed from outside
                return v;
            }
            set => StoreMoney(value);
        }
        /// <summary>(3.83) Something outside the game changed the scrambled money (GameGuard reports it).</summary>
        [System.NonSerialized] public static bool MoneyEdited;
        static int MoneyCheck(int v, int k) { unchecked { return (v * 0x2C1B3C6D + 0x297A2D39) ^ (k * 0x5BD1E995) ^ 0x68E31DA4; } }
        void StoreMoney(int v)
        {
            unchecked { _mSeed = _mSeed * 1103515245 + 12345; _mk = _mSeed ^ (int)System.Diagnostics.Stopwatch.GetTimestamp(); }
            _mv = v ^ _mk; _mc = MoneyCheck(v, _mk); _mSet = true;
            money = 0;   // nothing to find in memory between saves
        }
        public void OnBeforeSerialize() { if (_mSet) money = _mv ^ _mk; }
        public void OnAfterDeserialize() { StoreMoney(money); }

        public static Profile Current;
        /// <summary>The current season (1 = the first real one; everything before it was the test period). Raise it to wipe
        /// every account (money, level, stash, gear, bunker) the next time each player opens the game - paid DLC, callsign,
        /// friends and settings are kept. Saves from the test period have season 0.</summary>
        public const int Season = 5;   // 2: full wipe in 3.06; 3: full wipe + skins (except the beta skin) in 3.22; 4: loot, level and money in 3.81 (skins, DLC, pets and badges kept); 5: the same again in 3.84
        public int season;
        public int dlcPaidCheck;   // 1 = packs claimed for free in the test period were taken back (bought ones come back from the store)
        public static bool SeasonWiped;   // this launch wiped the account: say so once you're in
        public string name = "Operator";
        public int outfitSeed;
        public bool colorLocked;
        public int quality = 1;    // graphics: 0 low, 1 medium, 2 high (how far grass, bushes and trees are drawn, shadows)   // your colour was fixed when you picked your callsign: it never changes after that
        public int raids, extracts, deaths, kills, xp;
        public string look = "";   // clothes picked at the bunker wardrobe (Cosmetics.Encode)
        public List<ItemData> stash = new List<ItemData>();
        public List<FloorItem> bunkerFloor = new List<FloorItem>();
        public int deliverN;   // how many things have been delivered: each lands on the next spot of the Armory floor   // things left lying around the bunker: they stay exactly where you put them
        public int[] stashAmmo = new int[System.Enum.GetValues(typeof(Caliber)).Length];
        public int[] stashAp = new int[System.Enum.GetValues(typeof(Caliber)).Length], stashInc = new int[System.Enum.GetValues(typeof(Caliber)).Length];
        public Loadout loadout = new Loadout();
        public float gripPitch = 0f;
        public int aimVersion;   // 1 = guns follow the controller's aim pose (old grip-angle tweaks reset)
        public bool smoothTurn;
        public bool autoSprint, seated, autoMag, bodyLookDown, virtualStock, turnOff;   // virtualStock / turnOff: 3.55   // bodyLookDown (3.52): keep your own body shown when you look down   // autoMag (3.51): a mag held near the magwell loads itself          // comfort: sprint on its own when you push fully forward; play sitting down
        public float heightCal, seatCal = -1f;   // height calibration (metres added to your view): standing, and seated (-1 = not done: a default lift)
        public float snapAngle = 45f;
        public float volume = 1f, volEffects = 1f, volAmbience = 1f, volVoice = 1f;   // master, effects, weather & ambience, voice chat
        public int version = 1;
        public bool freeArmor;
        public float pugBowl = 0.5f;
        public bool oliverKicks;   // (3.66) put on a pair of Oliver Kicks: the wardrobe has them as SHOES
        public bool swampUnlocked;   // (3.70) a Swamp Keycard was turned in: THE SWAMP can be queued
        public bool capybara;   // (3.65) the Swamp King's crown was turned in: Manda is a capybara now
        public List<string> questProg = new List<string>();   // (3.65) TURN-IN board: "questId=count" for quests under way
        public List<string> questDone = new List<string>();   // ...and the ids of the ones finished
        public List<ShopEntry> shop = new List<ShopEntry>(); public int shopNextId; public bool shopOpen;   // your black market shop (items listed, with a price or what you want)   // how full the bunker pug's bowl is (0..1)
        // callsign: name + a 4-digit tag, so no two operators ever show the same name (Discord-style)
        public int tag;
        public bool nameSet, tutorialDone;
        public bool needsTraining;   // (3.82) wiped: the training map comes first (TrainingMap), then the bunker
        public bool inRaid;   // set while a raid is on: still set at the next launch = you quit mid-raid, which counts as dying
        public int tutorialStep;
        public List<MailItem> mailbox = new List<MailItem>();   // DELIVERIES screen in the bunker: bought / traded / sold
        public bool creator;   // a content creator: the owner gave them the CC trophy (red name tape and a CC badge)
        public bool owner;     // (3.78) the OWNER badge (owner panel gift): gold name tape with a crown, gold dog tag
        public List<string> pets = new List<string>();   // (3.78) extra bunker pets given by the owner ("giraffe"); kept through wipes
        public string pet = "auto";   // (3.80) the bunker pet that's out: "pug" / "capybara" (Manda) or one of pets; "auto" = not picked yet (BunkerPets.Current)
        public List<string> skins = new List<string>();      // gun skins won on the Market's Skin Wheel
        public List<string> dlc = new List<string>();       // DLC STORE packs bought (and "northpole": the South Pole vault)
        public List<string> friends = new List<string>();   // callsigns you added (menu > FRIENDS)
        public List<string> pendingFriends = new List<string>();   // typed in but not seen online yet: "CALLSIGN#1234|day added"
        public List<string> recent = new List<string>();    // people you've raided with, newest first
        public bool friendsChecked, friendsChecked2;   // drop typed-in friends nobody has ever met (made-up names)
        public string DisplayName => tag > 0 ? name + "#" + tag.ToString("0000") : name;
        /// <summary>(3.77) Not a callsign someone picked: empty, the default, not allowed, or the wrong length / characters.</summary>
        public static bool NeedsName(string n)
        {
            n = (n ?? "").Trim();
            if (n.Length < IdTerminal.MinLen || n.Length > IdTerminal.MaxLen) return true;
            if (n.ToUpperInvariant().StartsWith("OPERATOR")) return true;
            foreach (var ch in n) if (!(ch >= 'A' && ch <= 'Z') && !(ch >= 'a' && ch <= 'z') && !(ch >= '0' && ch <= '9') && ch != '_') return true;
            if (n.Trim('_').Length == 0) return true;
            return Rago.Relay.NameFilter.Bad(n);
        }
        public static int NewTagFor(int avoid = -1) { int t; do t = Random.Range(1000, 10000); while (t == avoid); return t; }
        // bunker expansions (Foreman jobs in the Market)
        public int bunkerLevel;                              // how many expansions are built
        public List<int> jobProgress = new List<int>();      // items turned in for the current job, per requirement
        public int genCash;                                  // generator earnings waiting to be collected
        public List<ItemData> medCabinet = new List<ItemData>(); public bool medStocked;   // the Med Bay cabinet's own contents
        public long supplyNext;   // (3.76) when the bunker's free supply crate restocks (unix seconds) - it used to refill every visit (med dupe)
        public int medRestockRaid;                           // raid count when the Med Bay was last restocked   // set when you die: a basic helmet + vest wait in the Armor Room if you own none

        static string PathFile => Path.Combine(SaveDir, "rago_profile.json");

        static string BackupFile => PathFile + ".bak";
        // (3.72) the save is encrypted and signed: an edited or made-up file doesn't load
        static string SavFile => Path.Combine(SaveDir, "rago_profile.sav");

        // (3.76) WHERE the save lives. On the Quest (Android) Application.persistentDataPath is shared storage
        // (/sdcard/Android/data/<app>/files) - anyone can browse it by plugging the headset into a PC. The save now lives in
        // the app's PRIVATE storage instead (Context.getFilesDir(): /data/data/<app>/files), which other apps and a USB
        // cable can't read or write. Everywhere else it's persistentDataPath as before.
        static string _saveDir;
        public static string SaveDir
        {
            get
            {
                if (_saveDir != null) return _saveDir;
                _saveDir = Application.persistentDataPath;
                if (Application.platform == RuntimePlatform.Android)
                {
                    try
                    {
                        using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                        using (var act = up.GetStatic<AndroidJavaObject>("currentActivity"))
                        using (var dir = act.Call<AndroidJavaObject>("getFilesDir"))
                        {
                            var p = dir.Call<string>("getAbsolutePath");
                            if (!string.IsNullOrEmpty(p)) _saveDir = p;
                        }
                    }
                    catch (System.Exception e) { Debug.LogWarning("[Rago] private save folder: " + e.Message); }
                }
                return _saveDir;
            }
        }

        /// <summary>(3.76) Move a save left in shared storage by an older version into private storage, and remove every
        /// copy (sealed, backups, old plain-text JSON, rejected / damaged leftovers) from shared storage.</summary>
        static void MoveSaveToPrivate()
        {
            string old = Application.persistentDataPath;
            if (string.IsNullOrEmpty(old) || string.Equals(Path.GetFullPath(old).TrimEnd('/', '\\'), Path.GetFullPath(SaveDir).TrimEnd('/', '\\'), System.StringComparison.OrdinalIgnoreCase)) return;
            foreach (var n in new[] { "rago_profile.sav", "rago_profile.sav.bak", "rago_profile.json", "rago_profile.json.bak" })
            {
                try
                {
                    string from = Path.Combine(old, n), to = Path.Combine(SaveDir, n);
                    if (!File.Exists(from)) continue;
                    if (!File.Exists(to)) File.Copy(from, to);
                    File.Delete(from);
                }
                catch (System.Exception e) { Debug.LogWarning("[Rago] moving " + n + ": " + e.Message); }
            }
            foreach (var n in new[] { "rago_profile.sav.rejected", "rago_profile.sav.tmp", "rago_profile.json.damaged" })
                try { var f = Path.Combine(old, n); if (File.Exists(f)) File.Delete(f); } catch { }
        }

        /// <summary>(3.76) Set once this install has written an encrypted save: from then on a plain-text JSON save is
        /// never loaded (it can only have been made by hand) - it's deleted unread.</summary>
        const string SealedKey = "rago_sealed_save";
        static bool HasSealedBefore { get { try { return PlayerPrefs.GetInt(SealedKey, 0) == 1; } catch { return false; } } }
        static void MarkSealed() { try { if (!HasSealedBefore) { PlayerPrefs.SetInt(SealedKey, 1); PlayerPrefs.Save(); } } catch { } }
        static void DeletePlain() { foreach (var f in new[] { PathFile, BackupFile, PathFile + ".damaged" }) try { if (File.Exists(f)) File.Delete(f); } catch { } }
        static string SavBackup => SavFile + ".bak";
        static readonly byte[] Magic = { 0x52, 0x47, 0x58, 0x02 };
        static byte[] _k1, _k2;
        static void Keys()
        {
            if (_k1 != null) return;
            // built at run time from scattered parts, not one string you can search the game for
            string a = "r4g0", b = "-xtr4ct-", c = "s4v3", d = "|" + (Application.identifier ?? "rago") + "|";
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                _k1 = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(c + d + a + b + "enc#7741"));
                _k2 = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(b + a + d + c + "mac#1309"));
            }
        }

        static byte[] Seal(string json)
        {
            Keys();
            using (var aes = System.Security.Cryptography.Aes.Create())
            {
                aes.Key = _k1; aes.GenerateIV();
                byte[] plain = System.Text.Encoding.UTF8.GetBytes(json), cipher;
                using (var enc = aes.CreateEncryptor()) cipher = enc.TransformFinalBlock(plain, 0, plain.Length);
                var body = new byte[Magic.Length + 16 + cipher.Length];
                System.Buffer.BlockCopy(Magic, 0, body, 0, Magic.Length);
                System.Buffer.BlockCopy(aes.IV, 0, body, Magic.Length, 16);
                System.Buffer.BlockCopy(cipher, 0, body, Magic.Length + 16, cipher.Length);
                byte[] mac; using (var h = new System.Security.Cryptography.HMACSHA256(_k2)) mac = h.ComputeHash(body);
                var all = new byte[body.Length + mac.Length];
                System.Buffer.BlockCopy(body, 0, all, 0, body.Length); System.Buffer.BlockCopy(mac, 0, all, body.Length, mac.Length);
                return all;
            }
        }

        /// <summary>The json in a sealed save, or null if it's missing, damaged or was edited.</summary>
        static string Open(byte[] all)
        {
            Keys();
            if (all == null || all.Length < Magic.Length + 16 + 16 + 32) return null;
            for (int i = 0; i < Magic.Length; i++) if (all[i] != Magic[i]) return null;
            int bodyLen = all.Length - 32;
            byte[] mac; using (var h = new System.Security.Cryptography.HMACSHA256(_k2)) mac = h.ComputeHash(all, 0, bodyLen);
            int diff = 0; for (int i = 0; i < 32; i++) diff |= mac[i] ^ all[bodyLen + i];
            if (diff != 0) return null;   // edited
            using (var aes = System.Security.Cryptography.Aes.Create())
            {
                aes.Key = _k1;
                var iv = new byte[16]; System.Buffer.BlockCopy(all, Magic.Length, iv, 0, 16); aes.IV = iv;
                using (var dec = aes.CreateDecryptor())
                {
                    var plain = dec.TransformFinalBlock(all, Magic.Length + 16, bodyLen - Magic.Length - 16);
                    return System.Text.Encoding.UTF8.GetString(plain);
                }
            }
        }

        static Profile TryReadSealed(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var json = Open(File.ReadAllBytes(path));
                if (string.IsNullOrWhiteSpace(json)) { Debug.LogWarning("[Rago] " + path + " failed its check (edited or damaged)"); return null; }
                var p = JsonUtility.FromJson<Profile>(json);
                return p != null && p.stash != null ? p : null;
            }
            catch (System.Exception e) { Debug.LogWarning("[Rago] couldn't read " + path + ": " + e.Message); return null; }
        }

        /// <summary>(3.72) Set when the save had been edited (and so couldn't be used): the bunker says so.</summary>
        public static bool SaveWasTampered;

        /// <summary>(3.72) An old plain-text save being converted: anything nobody could have earned with their raid record
        /// (it was trivially editable) is brought back down.</summary>
        void Sanity()
        {
            // (3.76) the 3.72 caps are back: a plain-text save is untrusted (anyone could have typed it), so nothing more than
            // its own raid record could explain is kept
            // (3.77) money and XP (level) have no limit any more
            if (Money < 0) Money = 0;
            if (xp < 0) xp = 0;
            if (extracts > raids) { extracts = raids; SaveWasTampered = true; }
            // and it never counts as newer than the copy on the server: online, the server's copy wins if there is one
            cloudRev = 0;
            fromPlainText = true;
        }

        /// <summary>(3.76) This profile came from an old plain-text save: the first time we're online, the server's copy (if
        /// it has one) replaces it whatever the revision numbers say.</summary>
        public bool fromPlainText;

        // (3.73) CLOUD SAVE: the real profile lives on the game server, keyed by the player. The local file is only an
        // offline cache. cloudRev goes up every save so the server (and other devices) know which copy is newest.
        public int cloudRev;
        public static bool CloudDirty;   // a save happened: push it to the server when online

        public byte[] ToSealed() { try { return Seal(ToJson()); } catch { return null; } }
        /// <summary>(3.83) The save as JSON; the money copy used for it is wiped from memory again straight after.</summary>
        string ToJson() { var j = JsonUtility.ToJson(this, false); if (_mSet) money = 0; return j; }
        /// <summary>(3.73) The server's copy of this profile is newer: switch to it and rebuild the bunker so it shows.</summary>
        public static void AdoptFromCloud(Profile cloud)
        {
            if (cloud == null) return;
            cloud.Fix();
            Current = cloud;
            CloudDirty = false;
            // (3.81) the server's copy is from an older season: wipe it here (that saves with a newer rev and marks it to upload)
            if (!NewSeason(cloud))
                try { cloud.SaveLocalOnly(); } catch { }   // keep the offline cache in step (without bumping the rev)
            var g = RagoGame.I;
            if (g != null && !RagoGame.Travelling && (g.Area == Area.Bunker || g.Area == Area.Market || g.Area == Area.Welcome))
            {
                RagoGame.SkipHubSave = true;   // don't write our old (now replaced) bunker back over it
                g.GoTo(cloud.nameSet ? Area.Bunker : Area.Welcome);   // (3.77) no callsign yet: pick one first
            }
        }

        public static Profile FromSealed(byte[] b)
        {
            try { var json = Open(b); if (string.IsNullOrWhiteSpace(json)) return null; var p = JsonUtility.FromJson<Profile>(json); return p != null && p.stash != null ? p : null; }
            catch { return null; }
        }

        static Profile TryRead(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var text = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(text)) return null;
                var p = JsonUtility.FromJson<Profile>(text);
                return p != null && p.stash != null ? p : null;
            }
            catch (System.Exception e) { Debug.LogWarning("[Rago] couldn't read " + path + ": " + e.Message); return null; }
        }

        /// <summary>A save from an older season: wipe it (once) and save. Used on the local save at start-up AND on a copy
        /// that comes from the cloud (a reinstall or another headset), so the server's old copy can't bring the progress back.
        /// Returns true if it wiped.</summary>
        public static bool NewSeason(Profile p)
        {
            if (p == null || p.season >= Season) return false;
            // a new season: everyone starts over with the starter kit (money, level, stash, gear). Each step on its own: one
            // going wrong never stops the game
            try { p.Wipe(); SeasonWiped = true; }
            catch (System.Exception e) { Debug.LogError("[Rago] season wipe: " + e); }
            if (p.season < 3)
            {
                // season 3 (3.22) also took the gun skins (Skin Wheel wins, DLC / South Pole unlocks) - except the BETA TESTER
                // and creator skins. Packs bought with real money come straight back from the store (Dlc.Restore).
                // Seasons 4 and 5 keep every skin, pack, pet and badge.
                try
                {
                    if (p.skins != null) p.skins.RemoveAll(sk => sk != "beta" && sk != "creator");
                    if (p.dlc != null) p.dlc.RemoveAll(d => d != "beta" && d != "cc");
                }
                catch (System.Exception e) { Debug.LogError("[Rago] season wipe: " + e); }
            }
            // (3.81) bundles bought with real money keep their money and levels: given again on top of the fresh start
            try
            {
                if (p.dlc != null)
                    foreach (var pk in Dlc.Packs)
                    {
                        if (pk.cash > 0 || !p.dlc.Contains(pk.id)) continue;
                        if (pk.money > 0) p.Money += pk.money;
                        if (pk.levels > 0)
                        {
                            int l = Levels.LevelOf(p.xp);
                            long add = Levels.XpFor(l + pk.levels) - Levels.XpFor(l);
                            p.xp = (int)System.Math.Min(int.MaxValue, p.xp + add);
                        }
                    }
            }
            catch (System.Exception e) { Debug.LogError("[Rago] season wipe (bundles): " + e); }
            p.season = Season;
            try { p.Save(); } catch { }
            return true;
        }

        /// <summary>Moderation / season WIPE: progress back to a fresh start (money, stash, gear, level, bunker). Your callsign,
        /// clothes, settings, friends, DLC packs and ALL your gun skins (packs, Skin Wheel, South Pole vault) stay - keep it
        /// that way: never clear <c>skins</c> or <c>dlc</c> here.</summary>
        public void Wipe()
        {
            Money = 6000; xp = 0; raids = extracts = deaths = kills = 0;
            stash = new List<ItemData>(); bunkerFloor = new List<FloorItem>(); deliverN = 0;
            int n = System.Enum.GetValues(typeof(Caliber)).Length;
            stashAmmo = new int[n]; stashAp = new int[n]; stashInc = new int[n];
            loadout = new Loadout(); freeArmor = false;
            shop = new List<ShopEntry>(); shopNextId = 0; shopOpen = false;
            bunkerLevel = 0; jobProgress = new List<int>(); genCash = 0;
            medCabinet = new List<ItemData>(); medStocked = false; medRestockRaid = 0;
            mailbox = new List<MailItem>();
            inRaid = false;
            needsTraining = true;   // (3.82) everyone who's wiped goes through the training map (their callsign stays)
            // the same starter kit a brand-new account gets (guns, meds, armour on the stands, ammo) - not an empty bunker
            var fresh = NewProfile();
            loadout = fresh.loadout;
            stash = fresh.stash;
            stashAmmo = fresh.stashAmmo; stashAp = fresh.stashAp; stashInc = fresh.stashInc;
            version = fresh.version;
            Fix();
            Save();
        }

        public static Profile LoadOrCreate()
        {
            MoveSaveToPrivate();   // (3.76) out of shared storage, where anyone could get at it
            // the profile, or if that's damaged (the game was closed mid-save), the backup - never a silent reset
            var p = TryReadSealed(SavFile) ?? TryReadSealed(SavBackup);
            if (p != null) MarkSealed();
            bool sealedExists = File.Exists(SavFile) || File.Exists(SavBackup);
            if (p == null && sealedExists)
            {
                // there IS a sealed save, but it doesn't pass its check: it was edited (or swapped for something made up)
                SaveWasTampered = true;
                try { if (File.Exists(SavFile)) File.Copy(SavFile, SavFile + ".rejected", true); } catch { }
            }
            else if (p == null && HasSealedBefore)
            {
                // (3.76) this install has had an encrypted save, so a plain-text one can only have been made by hand: ignored
                Debug.LogWarning("[Rago] a plain-text save turned up after an encrypted one - ignored");
                DeletePlain();
            }
            else if (p == null)
            {
                // an older version's plain-text save: converted once (with a sanity check), then the plain file goes
                p = TryRead(PathFile) ?? TryRead(BackupFile);
                if (p != null)
                {
                    try { p.Sanity(); } catch (System.Exception e) { Debug.LogWarning("[Rago] save check: " + e.Message); }
                    try { p.Save(); if (File.Exists(SavFile)) { File.Delete(PathFile); if (File.Exists(BackupFile)) File.Delete(BackupFile); } } catch (System.Exception e) { Debug.LogWarning("[Rago] save convert: " + e.Message); }
                }
            }
            if (p != null)
            {
                p.Fix(); Current = p;
                // each one-time fix is marked done even if it goes wrong, so it can never block start-up again
                NewSeason(p);
                if (p.dlcPaidCheck < 1)
                {
                    // the packs were free during the test period: those claims go. Packs really bought come straight back from
                    // the store at start-up (Dlc.Restore), so nobody loses one they paid for
                    try { p.dlc?.RemoveAll(id => Dlc.Get(id) != null); } catch (System.Exception e) { Debug.LogError("[Rago] dlc check: " + e); }
                    p.dlcPaidCheck = 1;
                    try { p.Save(); } catch { }
                }
                return p;
            }
            if (File.Exists(PathFile))
                try { File.Copy(PathFile, PathFile + ".damaged", true); } catch { }   // keep the broken one, just in case
            if (SaveWasTampered) Debug.LogWarning("[Rago] the save had been edited - starting a fresh profile");
            Current = NewProfile();
            Current.Save();
            return Current;
        }

        void Fix()
        {
            int n = System.Enum.GetValues(typeof(Caliber)).Length;
            if (stashAmmo == null || stashAmmo.Length != n) { var a = new int[n]; if (stashAmmo != null) System.Array.Copy(stashAmmo, a, Mathf.Min(n, stashAmmo.Length)); stashAmmo = a; }
            if (stashAp == null || stashAp.Length != n) { var a = new int[n]; if (stashAp != null) System.Array.Copy(stashAp, a, Mathf.Min(n, stashAp.Length)); stashAp = a; }
            if (stashInc == null || stashInc.Length != n) { var a = new int[n]; if (stashInc != null) System.Array.Copy(stashInc, a, Mathf.Min(n, stashInc.Length)); stashInc = a; }
            if (stash == null) stash = new List<ItemData>();
            if (skins == null) skins = new List<string>();
            if (pets == null) pets = new List<string>();
            // given the CC trophy before the badge existed: still a creator
            if (!creator && (stash.Exists(d => d != null && d.id == "cc_trophy") || (mailbox != null && mailbox.Exists(m => m != null && m.item != null && m.item.id == "cc_trophy")) || (bunkerFloor != null && bunkerFloor.Exists(f => f != null && f.item != null && f.item.id == "cc_trophy")))) creator = true;
            if (loadout == null) loadout = new Loadout();
            if (jobProgress == null) jobProgress = new List<int>();
            if (tag <= 0) tag = NewTagFor();
            if (loadout.pack == null) loadout.pack = new List<ItemData>();
            if (friends == null) friends = new List<string>();
            if (pendingFriends == null) pendingFriends = new List<string>();
            if (recent == null) recent = new List<string>();
            if (!friendsChecked || !friendsChecked2)
            {
                friendsChecked = friendsChecked2 = true;
                friends.RemoveAll(f => !recent.Exists(r => r.Trim().ToLowerInvariant() == f.Trim().ToLowerInvariant()));
            }
            // the game was closed in the middle of a raid: the ammo packed for it goes back to the reserve
            if (loadout.ammo != null) ReturnAmmoToStash();
            loadout.ammo = null;
            stash.RemoveAll(d => d == null || Db.Get(d.id) == null);
            loadout.pack.RemoveAll(d => d == null || Db.Get(d.id) == null);
            if (version < 2)
            {
                // older saves had a single bag type and armour built into the body
                if (loadout.hasPack && string.IsNullOrEmpty(loadout.packId)) loadout.packId = "pack_assault";
                version = 2;
            }
            if (loadout.hasPack && Db.Get<BackpackDef>(loadout.packId) == null) loadout.packId = "pack_assault";
            if (!string.IsNullOrEmpty(loadout.helmet) && Db.Get<ArmorDef>(loadout.helmet) == null) loadout.helmet = "";
            if (!string.IsNullOrEmpty(loadout.vest) && Db.Get<ArmorDef>(loadout.vest) == null) loadout.vest = "";
            // (3.77) everyone needs a real callsign: no name, the default "Operator", one that isn't allowed, or one with odd
            // characters (a hand-edited save) = you're sent to the welcome screen to pick one before you can play (your #tag
            // stays). Names the owner gives out are fine even if they look reserved - only these are checked
            if (nameSet && NeedsName(name)) { nameSet = false; name = "Operator"; }
            if (!colorLocked && nameSet) LockColor();   // players from before: their colour is fixed now, from their callsign
            if (version < 3)
            {
                // players from before the training existed don't have to sit through it
                if (raids > 0 || extracts > 0) tutorialDone = true;
                version = 3;
            }
        }

        /// <summary>
        /// Give this operator their own colour, for good: worked out from their callsign (name + tag), which nobody
        /// else has, so every operator gets a different shade - and everyone sees the same colour for them.
        /// </summary>
        public void LockColor()
        {
            unchecked
            {
                int h = (int)2166136261;
                foreach (char c in DisplayName.ToLowerInvariant()) h = (h ^ c) * 16777619;
                outfitSeed = (h & 0x7fffffff) % 9999991 + 1;
            }
            colorLocked = true;
        }

        public static Profile NewProfile()
        {
            var p = new Profile();
            p.season = Season; p.dlcPaidCheck = 1;
            p.outfitSeed = Random.Range(1, 99999);
            p.name = "Operator-" + Random.Range(100, 999);
            p.loadout = new Loadout
            {
                pistol = new ItemData("p9"),
                primary = new ItemData("vostok74"),
                util1 = new ItemData("bandage"),
                util2 = new ItemData("medkit"),
                hasPack = true,
                packId = "pack_day",
                pack = new List<ItemData> { new ItemData("bandage") },
                helmet = "", vest = "",   // no armour to start: find it in raids
                tablet = new ItemData(TabletItem.Id)   // (3.84) a map tablet in your MAP pouch...
            };
            p.stash.Add(new ItemData(TabletItem.Id));   // ...and two spare: three each season (Wipe gives this same kit)
            p.stash.Add(new ItemData(TabletItem.Id));
            p.version = 3;
            p.tag = NewTagFor();
            // a beat-up helmet and a soft vest wait on the stands in the Armor Room
            p.stash.Add(new ItemData("helm_bump"));
            p.stash.Add(new ItemData("vest_soft"));
            p.stash.Add(new ItemData("painkillers"));
            p.stash.Add(new ItemData("breacher"));
            p.stash.Add(new ItemData("vanguard"));
            p.stash.Add(new ItemData("micro_dot"));
            p.stash.Add(new ItemData("reflex_pan"));
            p.stash.Add(new ItemData("stim"));
            p.stashAmmo[(int)Caliber.C9mm] = 240;
            p.stashAmmo[(int)Caliber.C545] = 300;
            p.stashAmmo[(int)Caliber.C556] = 240;
            p.stashAmmo[(int)Caliber.C12g] = 64;
            return p;
        }

        public static event System.Action MailChanged;

        /// <summary>
        /// Something you bought, traded for or got back: it waits on the DELIVERIES screen in your bunker (west wall of the
        /// main hall) until you press TAKE there.
        /// </summary>
        public static void Deliver(ItemData d, string note = null)
        {
            var p = Current;
            if (p == null || d == null) return;
            p.mailbox ??= new List<MailItem>();
            p.mailbox.Add(new MailItem { item = d, note = note ?? "Delivered", time = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds() });
            p.Save();
            MailChanged?.Invoke();
        }

        /// <summary>Just a message on the DELIVERIES screen (a sale: the money is already yours).</summary>
        public static void Notify(string note)
        {
            var p = Current; if (p == null) return;
            p.mailbox ??= new List<MailItem>();
            p.mailbox.Add(new MailItem { item = null, note = note, time = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds() });
            while (p.mailbox.FindAll(m => m.item == null).Count > 20) p.mailbox.Remove(p.mailbox.Find(m => m.item == null));
            p.Save();
            MailChanged?.Invoke();
        }

        /// <summary>The old way (before 2.62): on the Armory floor.</summary>
        public static void DeliverToFloor(ItemData d)
        {
            var p = Current;
            if (p == null || d == null) return;
            int i = p.deliverN++ % 20;
            var pos = new Vector3(-1.1f + (i % 5) * 0.55f, 0.35f, 8.6f + (i / 5) * 0.55f);   // Armory: x -6..6, z 6..13
            var g = RagoGame.I;
            if (g != null && g.Area == Area.Bunker && g.Map is BunkerMap bm && Application.isPlaying)
            {
                try { ItemFactory.Spawn(d, bm.transform.TransformPoint(pos), Quaternion.Euler(0, 90, 0)); return; }
                catch (System.Exception e) { Debug.LogWarning("[Rago] delivery: " + e.Message); }
            }
            if (p.bunkerFloor == null) p.bunkerFloor = new List<FloorItem>();
            p.bunkerFloor.Add(new FloorItem { item = d, pos = pos, rot = Quaternion.Euler(0, 90, 0) });
        }

        public void Save()
        {
            cloudRev++;
            CloudDirty = true;
            SaveLocalOnly();
        }

        /// <summary>(3.73) Write the sealed local cache without bumping the revision (used when adopting the cloud copy).</summary>
        public void SaveLocalOnly()
        {
            // write a temp file and swap it in, keeping the last good one as a backup: a save cut off half way (the app
            // closed, the headset slept) can never leave a broken profile that loads as a brand-new one
            try
            {
                // (3.72) encrypted + signed (rago_profile.sav): editing it by hand makes it unreadable
                string tmp = SavFile + ".tmp";
                File.WriteAllBytes(tmp, Seal(ToJson()));
                if (File.Exists(SavFile)) { File.Copy(SavFile, SavBackup, true); File.Delete(SavFile); }
                File.Move(tmp, SavFile);
                MarkSealed();
            }
            catch (System.Exception e) { Debug.LogWarning("[Rago] profile save failed: " + e.Message); }
        }

        /// <summary>Pack ammo from the stash for the guns you're bringing: ALL of it for each gun's calibre (it used to be
        /// only 5 mags' worth). What you don't use comes home with you when you extract.</summary>
        public void PackAmmoForLoadout()
        {
            if (loadout.ammo == null || loadout.ammo.Length != stashAmmo.Length) loadout.ammo = new int[stashAmmo.Length];
            // (3.60) every gun you take: in your slots AND in your backpack (a gun in the pack used to go in with no rounds)
            var guns = new List<ItemData> { loadout.primary, loadout.secondary, loadout.pistol };
            if (loadout.pack != null) guns.AddRange(loadout.pack);
            foreach (var d in guns)
            {
                var g = d != null ? Db.Get<GunDef>(d.id) : null;
                if (g == null) continue;
                int c = (int)g.cal;
                int take = Mathf.Max(0, stashAmmo[c]);
                stashAmmo[c] -= take;
                loadout.ammo[c] += take;
            }
        }

        public void ReturnAmmoToStash()
        {
            if (loadout.ammo == null) return;
            for (int i = 0; i < Mathf.Min(stashAmmo.Length, loadout.ammo.Length); i++) { stashAmmo[i] += loadout.ammo[i]; loadout.ammo[i] = 0; }
        }
    }
}

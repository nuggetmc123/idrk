using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Text;
using Rago.Relay;

namespace RagoServer
{
    /// <summary>
    /// (3.73) CLOUD SAVES: each player's profile lives here on the server, not in an editable file on their headset. The
    /// game uploads a sealed (encrypted + signed) blob keyed by the player's key; we store it as an opaque file and hand it
    /// back on request. We never read inside it - it's the game's own sealed save - we just keep the newest copy per player.
    /// A player who edits their local file, or crafts their own upload, is held to the newest revision we've seen: an older
    /// revision can't overwrite a newer one.
    /// </summary>
    static partial class Program
    {
        const int MaxCloud = 512 * 1024;   // a profile is a few KB; cap well above that
        static string CloudDir => Path.Combine(_dataDir, "profiles");

        static string CloudPath(string key)
        {
            // the key hashed to a safe filename (a player's key never becomes a path)
            using var sha = SHA256.Create();
            string h = Convert.ToHexString(sha.ComputeHash(Encoding.UTF8.GetBytes(key ?? ""))).ToLowerInvariant();
            return Path.Combine(CloudDir, h + ".sav");
        }

        // (3.82) LAG FIX: save files used to be read and written right there while holding the lock every shot and pose
        // waits on (a save comes in every few seconds per player). Now the newest copy waits in CloudPending and
        // CloudWriter puts it on disk in the background; the revision check uses CloudRevs instead of reading the file.
        static readonly Dictionary<string, byte[]> CloudPending = new Dictionary<string, byte[]>();   // path -> file bytes (lock CloudPending)
        static readonly Dictionary<string, int> CloudRevs = new Dictionary<string, int>();            // path -> stored rev (under Lock)
        static readonly object CloudIoLock = new object();

        /// <summary>The stored file's bytes: the copy waiting to be written, else the one on disk (null = none).</summary>
        static byte[] CloudRead(string path)
        {
            lock (CloudPending) if (CloudPending.TryGetValue(path, out var p)) return p;
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }

        static int CloudRevOf(string path)
        {
            if (CloudRevs.TryGetValue(path, out var r)) return r;
            r = -1;
            try { var cur = CloudRead(path); if (cur != null && cur.Length >= 4) r = BitConverter.ToInt32(cur, 0); } catch { }
            CloudRevs[path] = r;
            return r;
        }

        /// <summary>Background: writes the waiting saves to disk, outside the game's lock.</summary>
        static async Task CloudWriter()
        {
            while (true)
            {
                await Task.Delay(1000);
                try { CloudFlush(); } catch (Exception e) { Log("cloud writer: " + e.Message); }
            }
        }

        static void CloudFlush()
        {
            List<KeyValuePair<string, byte[]>> todo;
            lock (CloudPending) { if (CloudPending.Count == 0) return; todo = CloudPending.ToList(); }
            Directory.CreateDirectory(CloudDir);
            foreach (var kv in todo)
            {
                lock (CloudIoLock)
                {
                    lock (CloudPending) if (!CloudPending.TryGetValue(kv.Key, out var still) || !ReferenceEquals(still, kv.Value)) continue;   // deleted, or a newer one came: next round
                    try
                    {
                        var tmp = kv.Key + ".tmp";
                        File.WriteAllBytes(tmp, kv.Value);
                        File.Move(tmp, kv.Key, true);
                    }
                    catch (Exception e) { Log("cloud write: " + e.Message); continue; }
                    // written: drop it from the queue unless a newer copy arrived meanwhile
                    lock (CloudPending) if (CloudPending.TryGetValue(kv.Key, out var now) && ReferenceEquals(now, kv.Value)) CloudPending.Remove(kv.Key);
                }
            }
        }

        /// <summary>Send the player their saved profile (or "none").</summary>
        static void CloudSend(Client c)
        {
            int rev = 0; byte[] blob = null;
            if (!string.IsNullOrEmpty(c.Key))
            {
                try
                {
                    var all = CloudRead(CloudPath(c.Key));
                    if (all != null && all.Length >= 4) { rev = BitConverter.ToInt32(all, 0); blob = all.Skip(4).ToArray(); }
                }
                catch (Exception e) { Log("cloud read " + c + ": " + e.Message); }
            }
            var w = new W(P.CloudData).Bool(blob != null).I32(rev).Bytes(blob ?? Array.Empty<byte>());
            Send(c, w.Frame());
        }

        /// <summary>Store the player's uploaded profile - but never let an older revision overwrite a newer one.</summary>
        static void CloudStore(Client c, int rev, byte[] blob)
        {
            if (string.IsNullOrEmpty(c.Key) || blob == null || blob.Length == 0 || blob.Length > MaxCloud) return;
            bool resend = false;
            try
            {
                // (3.76) anti-cheat: the save is opened and checked first; impossible gains are undone (AntiCheat.cs)
                var chk = AcCheckSave(c, rev, blob);
                if (chk == null) { CloudSend(c); return; }   // refused: they get the last good copy back
                blob = chk.Value.blob; rev = chk.Value.rev; resend = chk.Value.resend;
            }
            catch (Exception e) { Log("anti-cheat " + c + ": " + e.Message); }
            try
            {
                var path = CloudPath(c.Key);
                if (CloudRevOf(path) > rev) { Log(c + " cloud save ignored (older rev " + rev + ")"); return; }
                var outp = new byte[4 + blob.Length];
                Buffer.BlockCopy(BitConverter.GetBytes(rev), 0, outp, 0, 4);
                Buffer.BlockCopy(blob, 0, outp, 4, blob.Length);
                lock (CloudPending) CloudPending[path] = outp;   // CloudWriter puts it on disk within a second
                CloudRevs[path] = rev;
            }
            catch (Exception e) { Log("cloud write " + c + ": " + e.Message); }
            if (resend) CloudSend(c);   // the corrected copy is newer than theirs: the game loads it
        }

        /// <summary>Delete a player's cloud save (the owner wiped them: the cloud must not restore the old profile).</summary>
        static void CloudDelete(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            AcForget(key);   // (3.76) a fresh start for the anti-cheat too
            try
            {
                var path = CloudPath(key);
                CloudRevs.Remove(path);
                lock (CloudIoLock)
                {
                    lock (CloudPending) CloudPending.Remove(path);
                    if (File.Exists(path)) File.Delete(path);
                }
            }
            catch (Exception e) { Log("cloud delete: " + e.Message); }
        }

        /// <summary>How many cloud saves are stored (owner panel).</summary>
        static int CloudCount()
        {
            try { return Directory.Exists(CloudDir) ? Directory.GetFiles(CloudDir, "*.sav").Length : 0; }
            catch { return 0; }
        }
    }
}

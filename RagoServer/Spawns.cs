using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Rago.Relay;

namespace RagoServer
{
    /// <summary>
    /// (3.81) SPAWN ALERTS. Every time someone uses the tester spawn tools - an item, ammo (even one +AMMO press), a raider
    /// or boss, a golf cart, a present - their game tells the server (P.SpawnLog). It's kept in spawns.tsv (newest 500),
    /// shown at the top of the owner panel, written to the server log ("SPAWN ...") and sent as a message to the owner
    /// (anyone with the owner badge) if they're in the game. Only players given the spawn menu (and test accounts) can
    /// spawn; a spawn from anyone else is marked NOT ALLOWED - that's a hacked copy.
    /// </summary>
    static partial class Program
    {
        static readonly List<string[]> SpawnRows = new List<string[]>();   // time, name, what, where, role
        static bool _spawnsLoaded;
        static readonly Dictionary<string, (long t, int n)> SpawnRate = new Dictionary<string, (long, int)>();

        static void LoadSpawns()
        {
            if (_spawnsLoaded) return; _spawnsLoaded = true;
            foreach (var f in Lines("spawns.tsv")) if (f.Length >= 5) SpawnRows.Add(f);
        }

        static void OnSpawnReport(Client c, string what, string where)
        {
            if (string.IsNullOrEmpty(c.Key)) return;
            what = Clean(what ?? ""); where = Clean(where ?? "");
            if (what.Length == 0) return;
            if (what.Length > 80) what = what.Substring(0, 80);
            if (where.Length > 40) where = where.Substring(0, 40);
            // at most 40 a minute per player (someone mashing +AMMO still shows, a flood doesn't fill the disk)
            long now = Now;
            SpawnRate.TryGetValue(c.Key, out var r);
            if (now - r.t >= 60) r = (now, 0);
            r.n++; SpawnRate[c.Key] = r;
            if (r.n > 40) { if (r.n == 41) Log("SPAWN " + c.Name + ": more than 40 spawns this minute - the rest aren't listed"); return; }

            string role = IsDev(c.Key) ? "test account" : HasSpawnGrant(c.Key) ? "spawn menu" : "NOT ALLOWED";
            LoadSpawns();
            SpawnRows.Add(new[] { DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss"), Clean(c.Name), what, where, role });
            while (SpawnRows.Count > 500) SpawnRows.RemoveAt(0);
            Save("spawns.tsv", SpawnRows.Select(f => string.Join("\t", f)));
            Log("SPAWN " + c.Name + " (" + role + ") spawned " + what + (where.Length > 0 ? " in " + where : ""));

            // the owner gets a message in the game (not for their own spawns)
            string msg = (role == "NOT ALLOWED" ? "HACKED SPAWN: " : "SPAWN: ") + c.Name + " spawned " + what + (where.Length > 0 ? " (" + where + ")" : "");
            var f2 = new W(P.ModReply).Str(msg).Frame();
            foreach (var o in Clients.Values.ToList())
                if (o != c && !o.Refused && !string.IsNullOrEmpty(o.Key) && o.Key != c.Key && (BadgeBitsOf(o.Key) & BadgeOwn) != 0) Send(o, f2);
        }

        /// <summary>The owner panel's SPAWNS list: the newest 60, newest first.</summary>
        static void SpawnPanel(StringBuilder sb)
        {
            LoadSpawns();
            sb.Append("<h2>Spawns (").Append(SpawnRows.Count).Append(")</h2><p class=dim>Everything made with the tester tools - items, ammo, raiders, bosses, carts, presents. Times are UTC. <b>NOT ALLOWED</b> = they weren't given the spawn menu (a hacked game).</p>");
            if (SpawnRows.Count == 0) { sb.Append("<p class=dim>Nothing spawned yet.</p>"); return; }
            sb.Append("<table><tr><th>When</th><th>Who</th><th>What</th><th>Where</th><th>Account</th></tr>");
            foreach (var f in Enumerable.Reverse(SpawnRows).Take(60))
            {
                bool bad = f[4] == "NOT ALLOWED";
                sb.Append("<tr><td>").Append(H(f[0])).Append("</td><td>").Append(H(f[1])).Append("</td><td>").Append(H(f[2])).Append("</td><td>").Append(H(f[3]))
                  .Append("</td><td>").Append(bad ? "<b style='color:#f55'>NOT ALLOWED</b>" : H(f[4])).Append("</td></tr>");
            }
            sb.Append("</table>");
        }
    }
}

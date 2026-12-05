using System;
using System.Linq;
using Rago.Relay;

namespace RagoServer
{
    /// <summary>
    /// (3.82) UNDERCOVER moderators. The game already shows a made-up callsign, body and clothes on an undercover mod; now
    /// the server hands out that made-up callsign too, everywhere it used to send the real one to other players: the room
    /// lists (so nobody's RECENT tab shows who it really is), party invites, whispers and callsign search. No name-tape
    /// badge is backed up for them, and a moderator's pointer gets a made-up (but steady) level, money and raid record.
    /// The real name still goes on every log, ban and the owner panel.
    /// </summary>
    static partial class Program
    {
        /// <summary>The callsign other players see: an undercover moderator's made-up one, or their own.</summary>
        static string Pub(Client c) => c.Shown.Length > 0 && !string.IsNullOrEmpty(c.Key) && (Mods.ContainsKey(c.Key) || IsDev(c.Key)) ? c.Shown : c.Name;

        static void OnUndercover(Client c, string shown)
        {
            if (string.IsNullOrEmpty(c.Key) || !(Mods.ContainsKey(c.Key) || IsDev(c.Key))) return;   // moderators and test accounts only
            shown = (shown ?? "").Trim();
            string was = c.Shown;
            if (shown.Length == 0) c.Shown = "";
            else
            {
                int h = shown.IndexOf('#');
                bool ok = shown.Length <= 24 && h >= 2 && h == shown.Length - 5 && shown.Substring(h + 1).All(char.IsDigit)
                          && shown.Take(h).All(ch => char.IsLetterOrDigit(ch) || ch == '_') && !NameFilter.Bad(shown) && !NameFilter.Hidden(shown);
                // never someone else's callsign
                if (ok && Players.Values.Any(k => k.Key != c.Key && string.Equals(k.Name, shown, StringComparison.OrdinalIgnoreCase))) ok = false;
                if (ok && Clients.Values.Any(x => x != c && string.Equals(Pub(x), shown, StringComparison.OrdinalIgnoreCase))) ok = false;
                if (!ok) { Log("undercover name refused for " + c.Name + ": " + shown); return; }
                c.Shown = shown;
            }
            if (was == c.Shown) return;
            Log(c.Shown.Length > 0 ? "UNDERCOVER " + c.Name + " as " + c.Shown : "UNDERCOVER off: " + c.Name);
            if (c.Room != null) SendBadges(c.Room);   // the badge goes (or comes back) for everyone in the room
            SendPeerName(c);   // (3.84) and the name everyone's game shows for them
        }

        /// <summary>(3.84) Tell everyone in this player's room (them too) the callsign the server has for them.</summary>
        static void SendPeerName(Client c)
        {
            var room = c.Room; if (room == null) return;
            var f = new W(P.PeerName).U64(c.Id).Str(Pub(c)).Frame();
            foreach (var o in room.Members) Send(o, f);
        }

        /// <summary>The moderator's pointer on an undercover moderator: a made-up level, money and record that stay the
        /// same for that disguise (so pointing twice doesn't give it away).</summary>
        static void SendCoverInfo(Client to, string target, string shown, string where)
        {
            uint s = 2166136261;
            foreach (char ch in shown.ToUpperInvariant()) { s ^= ch; s *= 16777619; }
            var rng = new Random((int)(s & 0x7fffffff));
            int level = rng.Next(4, 46);
            long n = level - 1;
            long xp = 400L * n + 125L * n * (n - 1) + rng.Next(0, 400 + 250 * level);   // somewhere inside that level
            int money = rng.Next(4, 180) * 1000 + rng.Next(0, 1000);
            int raids = level * rng.Next(3, 9) + rng.Next(0, 10);
            int kills = (int)(raids * (0.4 + rng.NextDouble() * 2.2));
            int ago = 60 + new Random().Next(0, 1500);
            int played = raids * rng.Next(900, 1800) + rng.Next(0, 3600);   // (3.84) a made-up playtime to match the made-up record
            Send(to, new W(P.ModInfoIn).Str(target).Bool(true).I32(money).I32((int)Math.Min(int.MaxValue, xp)).I32(raids).I32(kills).I32(ago).I32(played).Str(where).Frame());
        }
    }
}

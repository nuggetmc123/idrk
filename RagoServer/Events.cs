using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using Rago.Relay;

namespace RagoServer
{
    /// <summary>
    /// LIVE EVENTS: one at a time, for everyone on the server (every room, the hub, raids, the Market). A moderator starts
    /// one from the MOD tab in the game, or the owner from the panel; it runs for a set time, survives a restart, and
    /// players who connect while it's on are told about it straight away.
    /// </summary>
    static partial class Program
    {
        public static readonly string[] EventNames = { "", "Double XP", "Double Cash", "Boss Hunt", "Air Drop Rain", "Present Rain", "Concert", "Nuke" };
        static byte EvKind; static long EvUntil; static string EvBy = "";
        static bool EventOn => EvKind != 0 && Now < EvUntil;

        static void LoadEvent()
        {
            foreach (var f in Lines("event.tsv"))
                if (f.Length >= 3 && byte.TryParse(f[0], out var k) && long.TryParse(f[1], out var u) && k < EventNames.Length) { EvKind = k; EvUntil = u; EvBy = f[2]; }
            if (!EventOn) EvKind = 0;
        }

        static W EventFrame() => new W(P.EventIn).U8(EventOn ? EvKind : (byte)0).I32(EventOn ? (int)(EvUntil - Now) : 0).Str(EventOn ? EvBy : "");

        static void SendEvent(Client c) { if (EventOn) Send(c, EventFrame().Frame()); }

        /// <summary>Start (kind 1..) or stop (kind 0) the live event (under the lock). Tells everyone.</summary>
        static string StartEvent(byte kind, int minutes, string by, string shown = null)
        {
            // shown: the name players see on the event (an undercover mod's events say "a moderator"); the owner's
            // activity list always has the real name
            if (kind >= EventNames.Length) return "Unknown event";
            if (kind == 0)
            {
                if (!EventOn) return "No event running";
                Note("live event " + EventNames[EvKind] + " stopped (by " + by + (shown != null ? ", undercover" : "") + ")");
                EvKind = 0; EvUntil = 0; EvBy = shown ?? by;
            }
            else
            {
                // the nuke: a ONE-minute countdown (the event runs a minute more, for the blast), then every raid is hit
                if (kind == 7) minutes = 2;
                else minutes = Math.Clamp(minutes, 3, 1440);
                EvKind = kind; EvUntil = Now + minutes * 60L; EvBy = shown ?? by;
                Note("live event " + EventNames[kind] + " started for " + minutes + " min (by " + by + (shown != null ? ", undercover" : "") + ")");
            }
            Save("event.tsv", new[] { EvKind + "\t" + EvUntil + "\t" + Clean(EvBy) });
            var frame = EventFrame().Frame();
            foreach (var c in Clients.Values.Where(x => !x.Refused && x.Name != "?").ToList()) Send(c, frame);
            return kind == 0 ? "Event stopped" : EventNames[kind] + " is on for everyone for " + minutes + " min";
        }

        static void OnEventRequest(Client c, byte kind, int minutes, bool undercover = false)
        {
            if (string.IsNullOrEmpty(c.Key) || !Mods.ContainsKey(c.Key)) { Send(c, new W(P.ModReply).Str("You're not a moderator.").Frame()); return; }
            Send(c, new W(P.ModReply).Str(StartEvent(kind, minutes, c.Name, undercover ? "a moderator" : null)).Frame());
        }
    
        // ------------------------------------------------------------------ gifts from the owner (e.g. the CC trophy)
        static void SendGift(Client c, string item, string note) => Send(c, new W(P.Gift).Str(item).Str(note).Frame());

        /// <summary>(3.78) Gifts only 3.78+ games understand (an older game would just drop them): they wait on the server
        /// until that player is on 3.78.</summary>
        static bool GiftNeeds378(string item) => item == "skin_uwu" || item == "skin_owner" || item == "badge_owner" || item == "pet_giraffe" || item == "skins_all";
        static bool CanTakeGift(Client c, string item) => !GiftNeeds378(item) || VerNum(c.Ver) >= 3078;

        static string GiveItem(string key, string name, string item, string label, string note)
        {
            var on = Clients.Values.FirstOrDefault(x => x.Key == key && !x.Refused);
            if (on != null && !CanTakeGift(on, item)) on = null;   // online on an older game: kept for when they update
            if (on != null) SendGift(on, item, note);
            else
            {
                var all = Lines("gifts.tsv").Select(f => string.Join("\t", f)).ToList();
                all.Add(Clean(key) + "\t" + Clean(item) + "\t" + Clean(note));
                Save("gifts.tsv", all);
            }
            Note("gave " + name + " a " + label + (on != null ? "" : " (waiting for them to log in" + (GiftNeeds378(item) ? " on 3.78+" : "") + ")"));
            return "Gave " + name + " a " + label + (on != null ? " - they have it now" : " - they get it next time they play" + (GiftNeeds378(item) ? " on 3.78 or newer" : ""));
        }

        static void DeliverGifts(Client c)
        {
            var all = Lines("gifts.tsv").Where(f => f.Length >= 3).ToList();
            var mine = all.Where(f => f[0] == c.Key && CanTakeGift(c, f[1])).ToList();
            if (mine.Count == 0) return;
            foreach (var f in mine) SendGift(c, f[1], f[2]);
            Save("gifts.tsv", all.Where(f => !mine.Contains(f)).Select(f => string.Join("\t", f)));
        }
    
        // ------------------------------------------------------------------ renames (owner panel)
        /// <summary>A callsign the game would accept: 3-14 of A-Z, 0-9 and _ (upper-cased here).</summary>
        static string CleanCallsign(string n)
        {
            n = (n ?? "").Trim().ToUpperInvariant();
            if (n.Length < 3 || n.Length > 14) return null;
            foreach (var ch in n) if (!(ch >= 'A' && ch <= 'Z') && !(ch >= '0' && ch <= '9') && ch != '_') return null;
            if (n.Trim('_').Length == 0) return null;
            return n;
        }

        static string WithTag(string oldDisplay, string newName)
        {
            int h = (oldDisplay ?? "").IndexOf('#');
            return h >= 0 ? newName + oldDisplay.Substring(h) : newName;
        }

        /// <summary>The owner renames a player: their callsign changes on the server now, and in their game straight away (or
        /// the next time they connect). Their #tag stays the same.</summary>
        static string RenamePlayer(string key, string newName)
        {
            if (!Players.TryGetValue(key, out var k)) return "Unknown player";
            var n = CleanCallsign(newName);
            if (n == null) return "Callsign must be 3-14 letters, numbers or _";
            string old = k.Name, shown = WithTag(old, n);
            if (Players.Values.Any(o => o.Key != key && BaseName(o.Name) == BaseName(shown))) return n + " is already taken";   // (3.77) callsigns are one per player
            k.Name = shown; _playersDirty = true;
            if (Mods.ContainsKey(key)) { Mods[key] = shown; SaveMods(); }
            var on = Clients.Values.FirstOrDefault(x => x.Key == key && !x.Refused);
            if (on != null) { on.Name = shown; Send(on, new W(P.Rename).Str(n).Frame()); }
            else
            {
                var all = Lines("renames.tsv").Where(f => f.Length >= 2 && f[0] != key).Select(f => string.Join("\t", f)).ToList();
                all.Add(Clean(key) + "\t" + n);
                Save("renames.tsv", all);
            }
            Note("renamed " + old + " to " + shown + (on != null ? "" : " (when they next log in)"));
            return "Renamed " + old + " to " + shown + (on != null ? "" : " - it changes in their game next time they play");
        }

        static void DeliverRename(Client c)
        {
            var all = Lines("renames.tsv").Where(f => f.Length >= 2).ToList();
            var mine = all.LastOrDefault(f => f[0] == c.Key);
            if (mine == null) return;
            Send(c, new W(P.Rename).Str(mine[1]).Frame());
            Save("renames.tsv", all.Where(f => f[0] != c.Key).Select(f => string.Join("\t", f)));
        }
    }
}

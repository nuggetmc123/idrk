using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;

namespace RagoServer
{
    /// <summary>
    /// (3.84) WHO HAD WHAT + DELETED USERS (the owner's call). Once, on the first start with this update, every player
    /// with something special - the owner / MOD / CC badges, the owner's gift pets, and every gun skin that ISN'T from the
    /// Skin Wheel (gifts, quest and South Pole skins, DLC packs) - is listed, read from the badges, the mod list and each
    /// player's cloud save, and written to who_had_what.txt in the data folder (for the owner). Then (once - deleted_users.txt):
    ///  - every player's callsign becomes DELETED_USER1, DELETED_USER2... (callsigns are one per player, so each gets a
    ///    number; the #tag stays). The owner's account (NUGGIE) is skipped. Nobody is online at startup, so each player is renamed
    ///    the next time they connect (DeliverRename). Ban records keep the name the player was banned under.
    ///  - everyone's old callsign and what they had is kept in deleted_users_backup.tsv (key, old, new, what they had), and
    ///    who_had_what.txt is the readable copy.
    ///  - the Skin Wheel skins are taken off every player, once each (wheelwipe.tsv), the next time their save comes in;
    ///    guns painted with one go back to the factory finish (SkinWipe.cs). The owner and test accounts keep theirs.
    /// </summary>
    static partial class Program
    {
        // the Skin Wheel's skins (GunSkins.cs: every skin with no pack)
        static readonly HashSet<string> WheelSkinIds = new HashSet<string> { "desert", "woodland", "multi", "arctic", "urban", "tiger", "crimson", "goldrush", "carbon" };

        static readonly Dictionary<string, string> SkinNames = new Dictionary<string, string>
        {
            ["candy"] = "Candy Cane", ["festive"] = "Ugly Sweater", ["frost"] = "Frostbite", ["neon"] = "Neon Circuit", ["toxic"] = "Hazard",
            ["graffiti"] = "Graffiti", ["rust"] = "Rust Bucket", ["dragon"] = "Dragon Scale", ["galaxy"] = "Galaxy", ["damascus"] = "Damascus Steel",
            ["bone"] = "Bone", ["ocean"] = "Deep Ocean", ["cherry"] = "Cherry Blossom", ["gold"] = "Solid Gold", ["blackgold"] = "Black Gold",
            ["chrome"] = "Mirror Chrome", ["synth"] = "Synthwave", ["vapor"] = "Vaporwave", ["lasergrid"] = "Laser Grid", ["zebra"] = "Zebra",
            ["leopard"] = "Leopard", ["python"] = "Python", ["lava"] = "Lava", ["ice"] = "Ice Crystal", ["lightning"] = "Lightning",
            ["slime"] = "Toxic Slime", ["ranger"] = "Ranger Green", ["shards"] = "Mountain Shards", ["digidesert"] = "Desert Digital",
            ["cybercircuit"] = "Cyber Circuit", ["plasmacore"] = "Plasma Core", ["hologram"] = "Hologram", ["moltencore"] = "Molten Core",
            ["hellfire"] = "Hellfire", ["obsidian"] = "Obsidian Ember", ["filigree"] = "Royal Filigree", ["pearlgold"] = "Pearl & Gold",
            ["diamondcut"] = "Diamond Cut", ["beta"] = "Beta Tester", ["creator"] = "CC (Creator)", ["uwu"] = "UwU", ["owner"] = "Owner",
            ["crochide"] = "Croc Hide", ["bayou"] = "Bayou", ["goldtooth"] = "Gold Tooth", ["aurora"] = "Aurora", ["giftwrap"] = "Gift Wrap",
            ["gingerbread"] = "Gingerbread", ["northstar"] = "North Star",
        };

        // unlocks in the save's "dlc" list (DLC packs bought, and gifts kept there)
        static readonly Dictionary<string, string> UnlockNames = new Dictionary<string, string>
        {
            ["holiday"] = "Holiday pack", ["street"] = "Street pack", ["survivor"] = "Survivor pack", ["collector"] = "Collector pack",
            ["gold"] = "Gold pack", ["synthwave"] = "Synthwave pack", ["predator"] = "Predator pack", ["elements"] = "Elements pack",
            ["operator"] = "Operator pack", ["neonops"] = "Neon Ops pack", ["inferno"] = "Inferno pack", ["prestige"] = "Prestige pack",
            ["beta"] = "Beta Tester", ["cc"] = "CC (Creator)", ["uwu"] = "UwU", ["owner"] = "Owner", ["northpole"] = "South Pole vault skins",
            ["quest"] = "quest skins",
        };

        /// <summary>The player's cloud save, opened (null if there isn't one or it won't open).</summary>
        static JsonNode SaveOf(string key)
        {
            try
            {
                var all = CloudRead(CloudPath(key));
                if (all == null || all.Length < 5) return null;
                var open = Unseal(all.Skip(4).ToArray());
                return open == null ? null : JsonNode.Parse(open.Value.json);
            }
            catch { return null; }
        }

        static IEnumerable<string> Strs(JsonNode root, string field)
        {
            JsonArray a = null;
            try { a = root?[field] as JsonArray; } catch { }
            if (a == null) yield break;
            foreach (var x in a) { var s = Str(x); if (!string.IsNullOrEmpty(s)) yield return s; }
        }

        /// <summary>What's special about this player: badges, gift pets, and skins that aren't from the Skin Wheel.</summary>
        static List<string> PerksOf(Known k)
        {
            var res = new List<string>();
            byte b = BadgeBitsOf(k.Key);
            if ((b & BadgeOwn) != 0) res.Add("owner badge");
            if ((b & BadgeMod) != 0) res.Add("MOD");
            if ((b & BadgeCc) != 0) res.Add("CC badge");
            var root = SaveOf(k.Key);
            if (root == null) return res;
            var pets = Strs(root, "pets").Distinct().ToList();
            if (pets.Count > 0) res.Add("pets: " + string.Join(", ", pets));
            var skins = new List<string>();
            foreach (var id in Strs(root, "skins"))
                if (!WheelSkinIds.Contains(id)) skins.Add(SkinNames.TryGetValue(id, out var nm) ? nm : id);
            foreach (var id in Strs(root, "dlc"))
                skins.Add(UnlockNames.TryGetValue(id, out var nm) ? nm : id);
            skins = skins.Distinct().ToList();
            if (skins.Count > 0) res.Add("skins: " + string.Join(", ", skins));
            return res;
        }

        // ---- the one-time wheel skin wipe (switched on by RenameEveryoneOnce; SkinWipe.cs applies it)
        static bool? _wheelWipeOn;
        static bool WheelWipeOn() => _wheelWipeOn ??= Lines("wheelwipe_on.txt").Any();
        static readonly HashSet<string> WheelWiped = new HashSet<string>();
        static bool _wheelWipedLoaded;
        static bool IsWheelWiped(string key)
        {
            if (!_wheelWipedLoaded) { _wheelWipedLoaded = true; foreach (var f in Lines("wheelwipe.tsv")) if (f.Length >= 1) WheelWiped.Add(f[0]); }
            return WheelWiped.Contains(key);
        }
        static void MarkWheelWiped(string key)
        {
            IsWheelWiped(key);
            WheelWiped.Add(key);
            Save("wheelwipe.tsv", WheelWiped.Select(x => Clean(x)));
        }

        /// <summary>Runs once, the first time the server starts with this update (deleted_users.txt marks it done).</summary>
        static void RenameEveryoneOnce()
        {
            if (Lines("deleted_users.txt").Any()) return;
            var owner = NameOwner(OwnerCallsign);
            var backup = new List<string>();
            var report = new List<string> { "WHO HAD WHAT - " + DateTime.UtcNow.ToString("u") + " (callsign before the rename -> after: what they had)" };
            var pending = Lines("renames.tsv").Where(f => f.Length >= 2).Select(f => string.Join("\t", f)).ToList();
            var taken = new HashSet<string>(Players.Values.Select(p => BaseName(p.Name)));
            int i = 0, n = 0;
            if (owner != null) { var op = PerksOf(owner); if (op.Count > 0) report.Add(owner.Name + " (kept): " + string.Join(", ", op)); }
            foreach (var k in Players.Values.ToList())
            {
                if (owner != null && k.Key == owner.Key) continue;
                string nn;
                do
                {
                    i++;
                    nn = "DELETED_USER" + i;
                    if (nn.Length > 14) nn = "DELETEDUSER" + i;
                    if (nn.Length > 14) nn = "DELETED" + i;
                } while (taken.Contains(nn));
                taken.Add(nn);
                string old = k.Name, shown = WithTag(old, nn);
                var perks = PerksOf(k);
                backup.Add(Clean(k.Key) + "\t" + Clean(old) + "\t" + Clean(shown) + "\t" + Clean(string.Join(", ", perks)));
                if (perks.Count > 0) report.Add(old + " -> " + shown + ": " + string.Join(", ", perks));
                k.Name = shown;
                if (Mods.ContainsKey(k.Key)) Mods[k.Key] = shown;
                pending.RemoveAll(l => l.StartsWith(k.Key + "\t"));
                pending.Add(Clean(k.Key) + "\t" + nn);   // (nobody is online at startup: each game gets it when it connects)
                n++;
            }
            if (report.Count == 1) report.Add("(nobody had a badge, a gift pet or a non-wheel skin)");
            Save("who_had_what.txt", report);
            Save("deleted_users_backup.tsv", backup);
            Save("renames.tsv", pending);
            Save("players.tsv", PlayerLines());
            SaveMods();
            Save("wheelwipe_on.txt", new[] { "on " + DateTime.UtcNow.ToString("u") });
            _wheelWipeOn = true;
            Save("deleted_users.txt", new[] { "done " + DateTime.UtcNow.ToString("u") + " - " + n + " renamed" });
            Note("DELETED USERS: " + n + " player(s) renamed DELETED_USER1-" + i + (owner != null ? " (" + owner.Name + " kept)" : " (no NUGGIE account found - nobody kept)")
                + "; who had what is in who_had_what.txt; Skin Wheel skins come off each player the next time their game saves");
        }
    }
}

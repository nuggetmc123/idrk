using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace RagoServer
{
    /// <summary>
    /// (3.82) GUN SKIN CLEAN-UP, done on the server when a player's save comes in (AcCheckSave), so it needs no new game
    /// build: the fixed save is sealed again and sent back, and the game loads it.
    ///  - The OWNER skin is only for the owner (the player who has the callsign NUGGIE): taken off everyone else, every
    ///    save (so the all-skins gift can never hand it out again).
    ///  - ONCE per player (skinwipe.tsv): every gun skin is taken away except the UwU skin, the CC (Creator) skin and DLC
    ///    pack skins. Guns painted with a skin that was taken go back to the factory finish. Skins won or given after
    ///    that are theirs to keep. The owner and test accounts are left alone.
    /// </summary>
    static partial class Program
    {
        const string OwnerCallsign = "NUGGIE";

        // skins in a DLC pack (GunSkins.cs, packs in Dlc.cs) - kept
        static readonly HashSet<string> DlcSkinIds = new HashSet<string>
        {
            "candy", "festive", "frost",                                  // holiday
            "neon", "toxic", "graffiti",                                  // street
            "rust", "ocean", "cherry",                                    // survivor
            "dragon", "galaxy", "damascus", "bone",                       // collector
            "gold", "blackgold", "chrome",                                // gold
            "synth", "vapor", "lasergrid",                                // synthwave
            "zebra", "leopard", "python",                                 // predator
            "lava", "ice", "lightning", "slime",                          // elements
            "ranger", "shards", "digidesert",                             // operator
            "cybercircuit", "plasmacore", "hologram",                     // neon ops
            "moltencore", "hellfire", "obsidian",                         // inferno
            "filigree", "pearlgold", "diamondcut",                        // prestige
        };
        static readonly HashSet<string> GiftSkinIds = new HashSet<string> { "uwu", "creator" };   // the UwU skin and the CC skin - kept
        // every other gun skin (Skin Wheel, beta, quest, South Pole vault, owner) - taken in the one-time wipe
        static readonly HashSet<string> WipedSkinIds = new HashSet<string>
        {
            "desert", "woodland", "multi", "arctic", "urban", "tiger", "crimson", "goldrush", "carbon",
            "beta", "owner", "crochide", "bayou", "goldtooth", "aurora", "giftwrap", "gingerbread", "northstar",
        };
        // skin unlocks kept in the save's "dlc" list that aren't DLC packs (the beta skin, the South Pole vault, the owner's)
        static readonly string[] WipedDlcUnlocks = { "beta", "northpole", "owner" };

        static readonly HashSet<string> SkinWiped = new HashSet<string>();
        static bool _skinWipedLoaded;
        static bool IsSkinWiped(string key)
        {
            if (!_skinWipedLoaded) { _skinWipedLoaded = true; foreach (var f in Lines("skinwipe.tsv")) if (f.Length >= 1) SkinWiped.Add(f[0]); }
            return SkinWiped.Contains(key);
        }

        /// <summary>The owner: the first player the server met with the callsign NUGGIE (callsigns are one per player).</summary>
        static bool IsOwnerAccount(string key)
        {
            var k = NameOwner(OwnerCallsign);
            return k != null && !string.IsNullOrEmpty(key) && k.Key == key;
        }

        /// <summary>Applies the skin rules to a save. True if anything was changed.</summary>
        static bool ApplySkinRules(Client c, JsonNode root)
        {
            if (root is not JsonObject obj || string.IsNullOrEmpty(c.Key) || IsDev(c.Key) || IsOwnerAccount(c.Key)) return false;
            bool wipe = !IsSkinWiped(c.Key);
            bool wheel = WheelWipeOn() && !IsWheelWiped(c.Key);   // (3.84) the Skin Wheel skins, once (Perks.cs)
            int took = 0;

            // the owner skin, always; on the one-time wipe, every skin that isn't UwU, CC or DLC
            bool Gone(string id) => id == "owner" || (wipe && !DlcSkinIds.Contains(id) && !GiftSkinIds.Contains(id)) || (wheel && WheelSkinIds.Contains(id));
            bool PaintGone(string id) => id == "owner" || (wipe && WipedSkinIds.Contains(id)) || (wheel && WheelSkinIds.Contains(id));

            if (obj["skins"] is JsonArray skins)
                for (int i = skins.Count - 1; i >= 0; i--)
                {
                    string id = Str(skins[i]);
                    if (id != null && Gone(id)) { skins.RemoveAt(i); took++; }
                }
            if (obj["dlc"] is JsonArray dlc)
                for (int i = dlc.Count - 1; i >= 0; i--)
                {
                    string id = Str(dlc[i]);
                    if (id == "owner" || (wipe && id != null && WipedDlcUnlocks.Contains(id))) { dlc.RemoveAt(i); took++; }
                }
            int repainted = Repaint(obj, PaintGone);

            if (wipe)
            {
                SkinWiped.Add(c.Key);
                Save("skinwipe.tsv", SkinWiped.Select(k => Clean(k)));
            }
            if (wheel) MarkWheelWiped(c.Key);
            if (took + repainted == 0) return false;
            Log("SKINS " + c.Name + ": took " + took + " skin unlock(s), " + repainted + " gun(s) back to factory finish" + (wipe ? " (one-time wipe)" : wheel ? " (Skin Wheel skins)" : " (owner skin)"));
            return true;
        }

        static string Str(JsonNode n) { try { return n?.GetValue<string>(); } catch { return null; } }

        /// <summary>JSON written the plain way (quotes as \" - not "), the way the game's own saves are written, so
        /// Unity's reader takes it back without trouble.</summary>
        static readonly System.Text.Json.JsonSerializerOptions PlainJson = new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        /// <summary>Every item anywhere in the save (stash, bunker, loadout, inside bags...) painted with a skin that was
        /// taken goes back to the factory finish.</summary>
        static int Repaint(JsonNode n, Func<string, bool> gone)
        {
            int k = 0;
            if (n is JsonObject o)
            {
                if (o["skin"] is JsonValue v && o.ContainsKey("id"))
                {
                    string s = Str(v);
                    if (!string.IsNullOrEmpty(s) && gone(s)) { o["skin"] = ""; k++; }
                }
                // a backpack keeps what's inside it as a JSON string ("contents"): open it, fix it, put it back
                if (o["contents"] is JsonValue cv && o.ContainsKey("id"))
                {
                    string inner = Str(cv);
                    if (!string.IsNullOrEmpty(inner) && inner.Contains("\"skin\""))
                    {
                        try
                        {
                            var node = JsonNode.Parse(inner);
                            int n2 = Repaint(node, gone);
                            if (n2 > 0) { o["contents"] = node.ToJsonString(PlainJson); k += n2; }
                        }
                        catch { }
                    }
                }
                foreach (var kv in o.ToList()) if (kv.Value is JsonObject || kv.Value is JsonArray) k += Repaint(kv.Value, gone);
            }
            else if (n is JsonArray a) foreach (var x in a.ToList()) k += Repaint(x, gone);
            return k;
        }
    }
}

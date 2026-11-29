using System.Collections.Generic;
using UnityEngine;

namespace Rago
{
    /// <summary>
    /// (3.76) Every Market trader has their own QUEST LINE: an ordered chain of jobs, each with several objectives shown
    /// as a checklist ("Turn in 2 Tin Cans  0/2", "Open an air drop  0/1", "Sell a T2 Light Plate Carrier  1/1").
    /// Only a trader's current job counts; finish every objective and the reward is paid straight away and the next job
    /// in that trader's line opens. TURN-IN objectives are handed over at the trader (put the items on their red SELL
    /// tray and press HAND IN on the quest clipboard); everything else counts by itself, wherever it happens.
    ///
    /// Saved in Profile.questProg ("tq.&lt;quest&gt;.&lt;objective&gt;=n") and Profile.questDone ("tq.&lt;quest&gt;").
    /// </summary>
    public static class TraderQuests
    {
        public enum Obj { TurnIn, Sell, AirDrop, Kill, Headshot, Boss, Extract }

        public class Goal
        {
            public Obj kind;
            public string what;   // TurnIn: item id. Sell: item id or "kind:Gun" / "kind:Valuable" / "kind:Armor" / "any". Extract: map id or "".
            public int count = 1;
        }

        public class Quest
        {
            public string id, title, blurb;
            public Goal[] goals;
            public int money, xp;
            public string item;   // an item reward (sent to your Deliveries), or null
        }

        static Goal G(Obj k, string what, int n = 1) => new Goal { kind = k, what = what, count = n };

        /// <summary>The quest lines, by trader name (TraderDef.name).</summary>
        public static readonly Dictionary<string, Quest[]> Lines = new Dictionary<string, Quest[]>
        {
            ["Mara"] = new[]
            {
                new Quest { id = "mara1", title = "Getting Started", blurb = "Show me you can find your way around out there.",
                    goals = new[] { G(Obj.TurnIn, "junk_tin", 2), G(Obj.AirDrop, null), G(Obj.Sell, "vest_carrier") }, money = 3000, xp = 300, item = "pack_assault" },
                new Quest { id = "mara2", title = "Supply Run", blurb = "My shelves are empty. Fill them.",
                    goals = new[] { G(Obj.TurnIn, "junk_battery", 2), G(Obj.TurnIn, "val_radio"), G(Obj.Extract, "", 2) }, money = 6000, xp = 500 },
                new Quest { id = "mara3", title = "Armor Up", blurb = "Strip it off them and bring it in.",
                    goals = new[] { G(Obj.Kill, null, 8), G(Obj.Sell, "kind:Armor", 2), G(Obj.AirDrop, null, 2) }, money = 12000, xp = 800, item = "helm_fast" },
                new Quest { id = "mara4", title = "Quartermaster's Favour", blurb = "Someone's paying a fortune for what's on these drives.",
                    goals = new[] { G(Obj.TurnIn, "val_drive", 2), G(Obj.Extract, "underground") }, money = 20000, xp = 1200 },
            },
            ["Viktor"] = new[]
            {
                new Quest { id = "vik1", title = "Getting Started", blurb = "Prove you know which end the bullet comes out of.",
                    goals = new[] { G(Obj.TurnIn, "junk_tin", 2), G(Obj.Kill, null, 3), G(Obj.Sell, "kind:Gun") }, money = 2500, xp = 300 },
                new Quest { id = "vik2", title = "Range Day", blurb = "Anyone can spray. I want precision.",
                    goals = new[] { G(Obj.Headshot, null, 3), G(Obj.Extract, "pinewood") }, money = 5000, xp = 500, item = "vostok74" },
                new Quest { id = "vik3", title = "Heavy Metal", blurb = "I need parts for the workshop - and fewer raiders.",
                    goals = new[] { G(Obj.TurnIn, "junk_scrap", 3), G(Obj.TurnIn, "junk_bolts", 2), G(Obj.Kill, null, 10) }, money = 9000, xp = 800 },
                new Quest { id = "vik4", title = "Big Game", blurb = "Bring down one of the big names.",
                    goals = new[] { G(Obj.Boss, null), G(Obj.TurnIn, "val_gpu") }, money = 25000, xp = 1500 },
            },
            ["Doc Hale"] = new[]
            {
                new Quest { id = "doc1", title = "Getting Started", blurb = "Bring me supplies and come back breathing.",
                    goals = new[] { G(Obj.TurnIn, "bandage", 2), G(Obj.Extract, ""), G(Obj.Sell, "kind:Valuable") }, money = 2000, xp = 300 },
                new Quest { id = "doc2", title = "Field Medicine", blurb = "The clinic's running dry.",
                    goals = new[] { G(Obj.TurnIn, "ifak"), G(Obj.TurnIn, "painkillers", 2), G(Obj.Kill, null, 5) }, money = 5000, xp = 500, item = "trauma_kit" },
                new Quest { id = "doc3", title = "Swamp Fever", blurb = "I need samples from the bayou. Croc teeth will do.",
                    goals = new[] { G(Obj.TurnIn, "croc_tooth", 3), G(Obj.Extract, "swamp") }, money = 12000, xp = 900 },
                new Quest { id = "doc4", title = "Doctor's Orders", blurb = "Take one of them down and bring me something shiny.",
                    goals = new[] { G(Obj.Boss, null), G(Obj.TurnIn, "val_watch") }, money = 18000, xp = 1200 },
            },
            ["Silas"] = new[]
            {
                new Quest { id = "sil1", title = "Getting Started", blurb = "Small stuff first. Let's see if you're reliable.",
                    goals = new[] { G(Obj.TurnIn, "junk_lighter"), G(Obj.TurnIn, "junk_cigs", 2), G(Obj.Sell, "any", 3) }, money = 2500, xp = 300 },
                new Quest { id = "sil2", title = "Hot Goods", blurb = "Tags, drops, and a trip to town.",
                    goals = new[] { G(Obj.TurnIn, "junk_tags", 2), G(Obj.AirDrop, null), G(Obj.Extract, "oldtown") }, money = 7000, xp = 600, item = "key_vault" },
                new Quest { id = "sil3", title = "Inside Job", blurb = "Clean work only. One shot, one problem solved.",
                    goals = new[] { G(Obj.TurnIn, "val_intel"), G(Obj.TurnIn, "val_chain"), G(Obj.Headshot, null, 3) }, money = 14000, xp = 900 },
                new Quest { id = "sil4", title = "Jackpot", blurb = "The kind of score you retire on.",
                    goals = new[] { G(Obj.TurnIn, "val_idol"), G(Obj.TurnIn, "val_wallet") }, money = 35000, xp = 2000 },
            },
        };

        // ------------------------------------------------------------------ progress
        static string Key(Quest q, int i) => "tq." + q.id + "." + i;
        static string DoneKey(Quest q) => "tq." + q.id;

        static void Ensure(Profile p) { p.questProg ??= new List<string>(); p.questDone ??= new List<string>(); }

        public static int Prog(Profile p, Quest q, int i)
        {
            if (p == null) return 0; Ensure(p);
            string k = Key(q, i) + "=";
            foreach (var s in p.questProg) if (s.StartsWith(k) && int.TryParse(s.Substring(k.Length), out int n)) return n;
            return 0;
        }
        static void SetProg(Profile p, Quest q, int i, int n) { Ensure(p); string k = Key(q, i) + "="; p.questProg.RemoveAll(s => s.StartsWith(k)); if (n > 0) p.questProg.Add(k + n); }

        public static bool Done(Profile p, Quest q) { if (p == null) return false; Ensure(p); return p.questDone.Contains(DoneKey(q)); }

        /// <summary>The trader's current job (null: the whole line is done, or no line for this trader).</summary>
        public static Quest Current(Profile p, string trader)
        {
            if (p == null || trader == null || !Lines.TryGetValue(trader, out var line)) return null;
            foreach (var q in line) if (!Done(p, q)) return q;
            return null;
        }
        public static int Step(Profile p, string trader)
        {
            if (!Lines.TryGetValue(trader ?? "", out var line)) return 0;
            int n = 0; foreach (var q in line) if (Done(p, q)) n++; return n;
        }

        /// <summary>How many more of this item the trader's current job wants handed in (0 = none).</summary>
        public static int Wants(Profile p, string trader, string itemId)
        {
            var q = Current(p, trader); if (q == null || itemId == null) return 0;
            int need = 0;
            for (int i = 0; i < q.goals.Length; i++)
                if (q.goals[i].kind == Obj.TurnIn && q.goals[i].what == itemId) need += Mathf.Max(0, q.goals[i].count - Prog(p, q, i));
            return need;
        }

        /// <summary>Hand one item in to the trader's current job. True if it was wanted (the caller removes the item).</summary>
        public static bool HandIn(Profile p, string trader, string itemId)
        {
            var q = Current(p, trader); if (q == null) return false;
            for (int i = 0; i < q.goals.Length; i++)
            {
                var g = q.goals[i];
                if (g.kind != Obj.TurnIn || g.what != itemId) continue;
                int n = Prog(p, q, i); if (n >= g.count) continue;
                SetProg(p, q, i, n + 1);
                Check(p, trader, q);
                return true;
            }
            return false;
        }

        /// <summary>Something happened (a kill, an air drop opened, an extract, a sale): every trader's current job that
        /// wants it counts it.</summary>
        public static void Report(Obj kind, string what = null, ItemDef sold = null, int n = 1)
        {
            var p = Profile.Current; if (p == null) return;
            bool changed = false;
            foreach (var kv in Lines)
            {
                var q = Current(p, kv.Key); if (q == null) continue;
                for (int i = 0; i < q.goals.Length; i++)
                {
                    var g = q.goals[i];
                    if (g.kind != kind || !Matches(g, what, sold)) continue;
                    int have = Prog(p, q, i); if (have >= g.count) continue;
                    have = Mathf.Min(g.count, have + n);
                    SetProg(p, q, i, have);
                    changed = true;
                    RagoGame.I?.Player?.Toast(kv.Key + ": " + Describe(g) + "  " + have + "/" + g.count);
                }
                Check(p, kv.Key, q);
            }
            if (changed) p.Save();
        }

        static bool Matches(Goal g, string what, ItemDef sold)
        {
            switch (g.kind)
            {
                case Obj.Extract: return string.IsNullOrEmpty(g.what) || g.what == what;
                case Obj.Sell:
                    if (sold == null) return false;
                    if (g.what == "any") return true;
                    if (g.what != null && g.what.StartsWith("kind:")) return sold.kind.ToString() == g.what.Substring(5);
                    return sold.id == g.what;
                default: return true;
            }
        }

        static void Check(Profile p, string trader, Quest q)
        {
            if (q == null || Done(p, q)) return;
            for (int i = 0; i < q.goals.Length; i++) if (Prog(p, q, i) < q.goals[i].count) return;
            // every objective met: pay out and open the next job
            for (int i = 0; i < q.goals.Length; i++) SetProg(p, q, i, 0);
            p.questDone.Add(DoneKey(q));
            p.money += q.money;
            if (q.xp > 0) Levels.Award(q.xp, trader + " job done");
            if (!string.IsNullOrEmpty(q.item) && Db.Get(q.item) != null) Profile.Deliver(new ItemData(q.item), trader + ": " + q.title);
            p.Save();
            Sfx.UI(Synth.QueueFound(), 0.6f);
            var next = Current(p, trader);
            RagoGame.I?.Player?.Hud?.Center(trader.ToUpper() + " - JOB DONE\n<size=40>" + q.title + "</size>\n<size=34>" + RewardText(q)
                + (next != null ? "\nNext job: " + next.title : "\nThat's every job " + trader + " has") + "</size>", 6f);
        }

        public static string RewardText(Quest q)
        {
            var s = "$" + q.money.ToString("N0");
            if (q.xp > 0) s += " + " + q.xp + " XP";
            if (!string.IsNullOrEmpty(q.item)) { var d = Db.Get(q.item); if (d != null) s += " + " + d.name; }
            return s;
        }

        public static string Describe(Goal g)
        {
            string Name(string id) { var d = Db.Get(id); return d != null ? d.name : id; }
            string Plural(string s, int n) => n > 1 && !s.EndsWith("s") ? s + "s" : s;
            switch (g.kind)
            {
                case Obj.TurnIn: return "Turn in " + (g.count > 1 ? g.count + " " + Plural(Name(g.what), g.count) : "a " + Name(g.what));
                case Obj.Sell:
                    string what = g.what == "any" ? "item" : g.what.StartsWith("kind:") ? g.what.Substring(5).ToLower() + (g.what == "kind:Armor" ? " piece" : "") : Name(g.what);
                    return "Sell " + (g.count > 1 ? g.count + " " + Plural(what, g.count) : (g.what.StartsWith("kind:") || g.what == "any" ? (what.StartsWith("a") || what.StartsWith("i") ? "an " : "a ") : "a ") + what);
                case Obj.AirDrop: return g.count > 1 ? "Open " + g.count + " air drops" : "Open an air drop";
                case Obj.Kill: return "Kill " + g.count + " raider" + (g.count > 1 ? "s" : "");
                case Obj.Headshot: return "Get " + g.count + " headshot kill" + (g.count > 1 ? "s" : "");
                case Obj.Boss: return "Kill a boss";
                case Obj.Extract:
                    string map = string.IsNullOrEmpty(g.what) ? "" : " from " + Maps.Name(g.what);
                    return g.count > 1 ? "Extract" + map + " " + g.count + " times" : "Extract" + map;
            }
            return "?";
        }

        /// <summary>The checklist for a trader's clipboard.</summary>
        public static string Checklist(Profile p, string trader)
        {
            if (!Lines.TryGetValue(trader ?? "", out var line)) return "";
            var q = Current(p, trader);
            var sb = new System.Text.StringBuilder();
            sb.Append("JOB ").Append(Mathf.Min(Step(p, trader) + 1, line.Length)).Append(" OF ").Append(line.Length).Append('\n');
            if (q == null) { sb.Append("<b>ALL JOBS DONE</b>\n\nNothing more for now.\nGood work."); return sb.ToString(); }
            sb.Append("<b>").Append(q.title.ToUpper()).Append("</b>\n<i>").Append(q.blurb).Append("</i>\n\n");
            for (int i = 0; i < q.goals.Length; i++)
            {
                int have = Prog(p, q, i), need = q.goals[i].count; bool ok = have >= need;
                sb.Append(ok ? "<color=#1d6b2a>[x] " : "[ ] ").Append(Describe(q.goals[i])).Append("   ").Append(Mathf.Min(have, need)).Append('/').Append(need).Append(ok ? "</color>" : "").Append('\n');
            }
            sb.Append("\nReward: <color=#8a4a00>").Append(RewardText(q)).Append("</color>");
            return sb.ToString();
        }
    }
}

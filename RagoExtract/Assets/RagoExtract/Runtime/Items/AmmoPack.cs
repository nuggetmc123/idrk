using System.Text;
using UnityEngine;

namespace Rago
{
    /// <summary>
    /// (3.76) The AMMO PACK: when a player dies in a raid, most of the loose ammo they were carrying (their pouch reserve,
    /// standard + AP + incendiary, every calibre) drops with their body in one canvas pouch. Grab it to see exactly what's
    /// inside, then let go of it at either yellow AMMO pouch on your belt and every round goes into your reserve.
    /// The player who died keeps <see cref="KeepShare"/> of it (back to their stash).
    ///
    /// What's inside travels in <see cref="ItemData.contents"/>: "cal:std:ap:inc|cal:std:ap:inc|..." (cal = Caliber index).
    /// </summary>
    public class AmmoPackItem : LootItem
    {
        public const string Id = "ammo_pack";
        /// <summary>The share of their ammo the player who died keeps (the rest goes in the pack).</summary>
        public const float KeepShare = 0.4f;

        public int[] std, ap, inc;

        static int N => System.Enum.GetValues(typeof(Caliber)).Length;

        // ------------------------------------------------------------------ encoding
        public static string Encode(int[] s, int[] a, int[] i)
        {
            var sb = new StringBuilder();
            for (int c = 0; c < N; c++)
            {
                int x = At(s, c), y = At(a, c), z = At(i, c);
                if (x + y + z <= 0) continue;
                if (sb.Length > 0) sb.Append('|');
                sb.Append(c).Append(':').Append(x).Append(':').Append(y).Append(':').Append(z);
            }
            return sb.ToString();
        }
        static int At(int[] a, int c) => a != null && c < a.Length ? Mathf.Max(0, a[c]) : 0;

        public static void Decode(string s, out int[] std, out int[] ap, out int[] inc)
        {
            std = new int[N]; ap = new int[N]; inc = new int[N];
            if (string.IsNullOrEmpty(s)) return;
            foreach (var part in s.Split('|'))
            {
                var f = part.Split(':');
                if (f.Length < 4 || !int.TryParse(f[0], out int c) || c < 0 || c >= N) continue;
                int.TryParse(f[1], out std[c]); int.TryParse(f[2], out ap[c]); int.TryParse(f[3], out inc[c]);
                // never trust a pack from the network with silly numbers
                std[c] = Mathf.Clamp(std[c], 0, 5000); ap[c] = Mathf.Clamp(ap[c], 0, 5000); inc[c] = Mathf.Clamp(inc[c], 0, 5000);
            }
        }

        public int Total { get { int t = 0; for (int c = 0; c < N; c++) t += At(std, c) + At(ap, c) + At(inc, c); return t; } }

        /// <summary>One line per calibre: "5.56x45mm  120  (+30 AP)".</summary>
        public string Contents()
        {
            var sb = new StringBuilder();
            for (int c = 0; c < N; c++)
            {
                int x = At(std, c), y = At(ap, c), z = At(inc, c);
                if (x + y + z <= 0) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(Db.CalName((Caliber)c)).Append("  x").Append(x);
                if (y > 0) sb.Append("  +").Append(y).Append(" AP");
                if (z > 0) sb.Append("  +").Append(z).Append(" INC");
            }
            return sb.Length > 0 ? sb.ToString() : "empty";
        }

        // ------------------------------------------------------------------ item
        public override ItemData Save() => new ItemData(Id) { contents = Encode(std, ap, inc) };
        public override void Load(ItemData d) => Decode(d != null ? d.contents : "", out std, out ap, out inc);
        public override string Label => "Ammo Pack (" + Total + " rds)";
        public override int Value => Mathf.Max(1, Total * 2);

        public override void OnGrab(Hand h)
        {
            base.OnGrab(h);
            // show exactly what's inside
            RagoGame.I?.Player?.Hud?.Center("AMMO PACK\n<size=34>" + Contents() + "</size>\n<size=26>let go of it at your yellow AMMO pouch to take it all</size>", 4f);
        }

        protected override bool TrySlot(Hand h)
        {
            var pl = RagoGame.I != null ? RagoGame.I.Player : null;
            if (pl != null && pl.Gear.NearMagPouch(transform.position))
            {
                for (int c = 0; c < N; c++)
                {
                    if (At(std, c) > 0) pl.Gear.Reserve(AmmoType.Standard)[c] += std[c];
                    if (At(ap, c) > 0) pl.Gear.Reserve(AmmoType.AP)[c] += ap[c];
                    if (At(inc, c) > 0) pl.Gear.Reserve(AmmoType.Incendiary)[c] += inc[c];
                }
                pl.Hud?.Center("+ AMMO\n<size=34>" + Contents() + "</size>", 3f);
                Sfx.Play(Synth.Zipper(), transform.position, 0.5f, 1.2f, 0.5f, 6f);
                Consumed = true;
                Destroy(gameObject);
                return true;
            }
            return base.TrySlot(h);
        }

        /// <summary>On a raid death: take the share that drops out of the dead player's reserve (what's left stays theirs).
        /// Null when they had no ammo.</summary>
        public static ItemData TakeFrom(Gear g)
        {
            if (g == null) return null;
            var s = new int[N]; var a = new int[N]; var i = new int[N];
            bool any = false;
            for (int c = 0; c < N; c++)
            {
                s[c] = Drop(g.Ammo, c); a[c] = Drop(g.ApAmmo, c); i[c] = Drop(g.IncAmmo, c);
                any |= s[c] + a[c] + i[c] > 0;
            }
            return any ? new ItemData(Id) { contents = Encode(s, a, i) } : null;
        }
        static int Drop(int[] r, int c)
        {
            if (r == null || c >= r.Length || r[c] <= 0) return 0;
            int keep = Mathf.FloorToInt(r[c] * KeepShare);
            int drop = r[c] - keep;
            r[c] = keep;
            return drop;
        }
    }
}

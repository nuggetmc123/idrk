using UnityEngine;

namespace Rago
{
    /// <summary>
    /// Player level. XP comes from raids: every raider you kill (bosses are worth a lot), getting out alive, and how
    /// much loot you bring out. Better gear at the traders unlocks as you level up (Required), and costs more.
    /// </summary>
    public static class Levels
    {
        // (3.77) no top level any more (it was 30): you keep levelling up
        public const int KillXp = 60, BossXp = 600, ExtractXp = 250, HeadshotXp = 50;
        /// <summary>This player's id in kill credit (1 offline; their network id + 1 online).</summary>
        public static int MyKillerId => NetGame.Live ? (int)(NetHub.Backend.LocalId % 100000) + 1 : 1;

        /// <summary>Total XP needed to reach a level (level 1 = 0): 400, 650, 900 ... per level.</summary>
        public static long XpFor(int level)
        {
            long n = System.Math.Max(0, level - 1);
            return 400L * n + 125L * n * (n - 1);
        }

        public static int LevelOf(int xp)
        {
            if (xp <= 0) return 1;
            // solve 125n^2 + 275n = xp for n (levels gained), then step to the exact level
            int l = 1 + (int)((-275.0 + System.Math.Sqrt(275.0 * 275.0 + 500.0 * xp)) / 250.0);
            if (l < 1) l = 1;
            while (l > 1 && XpFor(l) > xp) l--;
            while (XpFor(l + 1) <= xp) l++;
            return l;
        }

        public static int Current => Profile.Current == null ? 1 : Spectator.IsTestAccount ? 9999 : LevelOf(Profile.Current.xp);   // the test account is level 9999

        /// <summary>"Level 4  (1,230 / 1,950 XP)"</summary>
        public static string Describe(int xp)
        {
            int l = LevelOf(xp);
            return "Level " + l + "  (" + xp.ToString("N0") + " / " + XpFor(l + 1).ToString("N0") + " XP)";
        }

        /// <summary>(3.80) XP for selling to a trader or the sell station: 1 per $200 (at least 1 an item), up to 300 a sale.
        /// Buying something back costs far more than the XP is worth, so it can't be farmed.</summary>
        public static int SellXp(int dollars, int items) => Mathf.Clamp(dollars / 200, Mathf.Min(items, 300), 300);

        /// <summary>Give XP; announces a level up.</summary>
        public static void Award(int amount, string why = null)
        {
            var p = Profile.Current;
            if (p == null || amount <= 0) return;
            amount *= LiveEvent.Mult(LiveEvent.DoubleXp);   // live event
            int before = LevelOf(p.xp);
            p.xp += amount;
            int after = LevelOf(p.xp);
            var pl = RagoGame.I != null ? RagoGame.I.Player : null;
            if (pl == null) return;
            if (after > before)
            {
                Sfx.UI(Synth.Extracted(), 0.6f);
                pl.Toast("LEVEL UP!  Level " + after);
            }
            else if (why != null) pl.Toast("+" + amount + " XP  " + why);
        }

        /// <summary>The level a trader wants before they'll sell you this: one ladder for guns, sights, attachments,
        /// armour, bags and NVGs - common at level 1, then every rarity 5 levels further. Ammo, meds, grenades and
        /// knives are always for sale. (The better it is, the more it costs too: TraderStall.Price.)</summary>
        public static int Required(ItemDef d)
        {
            if (d == null) return 1;
            if (d is GunDef || d.kind == ItemKind.Sight || d.kind == ItemKind.Attachment || d.kind == ItemKind.Backpack || d.kind == ItemKind.Armor || d.id == "nvg")
                return d.rarity == Rarity.Common ? 1 : d.rarity == Rarity.Uncommon ? 5 : d.rarity == Rarity.Rare ? 10 : d.rarity == Rarity.Epic ? 15 : 20;
            return 1;
        }

    }
}

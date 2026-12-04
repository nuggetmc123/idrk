using UnityEngine;

namespace Rago
{
    /// <summary>
    /// (3.76) A PLAYER'S DOG TAG: when another player kills you in a raid, your dog tag drops on your body with everything
    /// you carried. It's stamped with your name, who killed you and with what. Tags of moderators, admins (test accounts)
    /// and content creators have their own look:
    ///   0 normal  - plain stainless steel, black letters
    ///   1 CC      - red with a gold rim and the CC camera badge
    ///   2 MOD     - blue with a silver rim and a MOD shield
    ///   3 ADMIN   - gold with a crown
    /// What's on it travels in <see cref="ItemData.contents"/>: "T1|victim|killer|weapon|style|map".
    /// </summary>
    public class DogTagItem : LootItem
    {
        public const string Id = "dogtag";
        // (3.82) 4 OWNER - polished gold, a gold rim and a crown, "OWNER" stamped across it (an older game shows it as ADMIN gold)
        public const int Normal = 0, Creator = 1, Mod = 2, Admin = 3, Owner = 4;
        static readonly string[] StyleName = { "", "CONTENT CREATOR", "MODERATOR", "ADMIN", "OWNER" };

        public string victim = "", killer = "", weapon = "", map = "";
        public int style;

        // ------------------------------------------------------------------ encoding
        static string Clean(string s, int max) { s = (s ?? "").Replace("|", "/").Replace("\n", " ").Trim(); return s.Length > max ? s.Substring(0, max) : s; }

        public static ItemData Make(string victim, string killer, string weapon, int style, string map) =>
            new ItemData(Id) { contents = "T1|" + Clean(victim, 24) + "|" + Clean(killer, 24) + "|" + Clean(weapon, 40) + "|" + Mathf.Clamp(style, 0, 4) + "|" + Clean(map, 30) };

        public override ItemData Save() => Make(victim, killer, weapon, style, map);
        public override void Load(ItemData d)
        {
            var f = (d != null ? d.contents ?? "" : "").Split('|');
            string F(int i) => f.Length > i ? f[i] : "";
            victim = Clean(F(1), 24); killer = Clean(F(2), 24); weapon = Clean(F(3), 40); map = Clean(F(5), 30);
            style = int.TryParse(F(4), out var s) ? Mathf.Clamp(s, 0, 4) : 0;
        }

        /// <summary>The style for the local player's own tag: admin (test account) > moderator > content creator > normal.</summary>
        public static int MyStyle()
        {
            if (RelayBackend.Undercover) return Normal;   // (3.79) undercover: a plain steel tag like everyone else's
            if (Profile.Current != null && Profile.Current.owner) return Owner;   // (3.82) the owner's gold tag
            if (RelayBackend.IsDev) return Admin;
            if (RelayBackend.IsMod) return Mod;
            if (Profile.Current != null && Profile.Current.creator) return Creator;
            return Normal;
        }

        static string Short(string callsign) { int i = (callsign ?? "").IndexOf('#'); return i > 0 ? callsign.Substring(0, i) : callsign ?? ""; }

        public override string Label => (style > 0 ? StyleName[style] + " " : "") + "Dog Tag: " + Short(victim);
        // a special operator's tag is worth more to collectors
        public override int Value => style == Owner ? 6000 : style == Admin ? 4000 : style == Mod ? 3000 : style == Creator ? 2500 : 900;

        public override void OnGrab(Hand h)
        {
            base.OnGrab(h);
            string head = style > 0 ? StyleName[style] + " DOG TAG" : "DOG TAG";
            RagoGame.I?.Player?.Hud?.Center(head + "\n<size=40>" + Short(victim) + "</size>\n<size=30>Killed by " + (string.IsNullOrEmpty(killer) ? "?" : killer)
                + (string.IsNullOrEmpty(weapon) ? "" : " - " + weapon) + (string.IsNullOrEmpty(map) ? "" : "\non " + map) + "</size>", 4f);
        }

        // ------------------------------------------------------------------ model
        public static DogTagItem Create(SimpleDef d, ItemData data, Vector3 pos, Quaternion rot)
        {
            var go = new GameObject(d.name);
            go.transform.SetPositionAndRotation(pos, rot);
            var it = go.AddComponent<DogTagItem>();
            it.def = d;
            it.Load(data);
            Model(go.transform, it);
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0, 0.004f, 0) * Big; col.size = new Vector3(0.056f, 0.04f, 0.008f) * Big;
            it.localBounds = new Bounds(col.center, col.size);
            go.AddComponent<SurfaceTag>().surface = Synth.Surface.Metal;
            it.SetupPhysics(0.05f);
            return it;
        }

        static void Model(Transform parent, DogTagItem t)
        {
            // a classic tag: a rounded plate 50 x 29 mm with a rolled rim, a hole at one end and a short ball chain.
            // Faces +Z (the letters read from the front)
            Color plate, rim, ink;
            switch (t.style)
            {
                case Creator: plate = new Color(0.78f, 0.08f, 0.07f); rim = new Color(0.95f, 0.8f, 0.25f); ink = Color.white; break;
                case Mod:     plate = new Color(0.12f, 0.3f, 0.75f); rim = new Color(0.82f, 0.84f, 0.88f); ink = Color.white; break;
                case Admin:   plate = new Color(1f, 0.78f, 0.25f); rim = new Color(0.75f, 0.55f, 0.12f); ink = new Color(0.12f, 0.08f, 0.02f); break;
                case Owner:   plate = new Color(1f, 0.8f, 0.22f); rim = new Color(1f, 0.9f, 0.45f); ink = new Color(0.1f, 0.06f, 0.01f); break;   // (3.82) bright polished gold
                default:      plate = new Color(0.72f, 0.73f, 0.76f); rim = new Color(0.6f, 0.61f, 0.64f); ink = new Color(0.08f, 0.08f, 0.09f); break;
            }
            var mb = new MB(2);
            mb.Sub(0).Box(Vector3.zero, new Vector3(0.05f, 0.029f, 0.0016f), plate, 0.006f, 3);
            mb.Sub(0).Box(new Vector3(0, 0, 0.0004f), new Vector3(0.044f, 0.023f, 0.0014f), plate * 0.92f + rim * 0.08f, 0.004f, 2);   // the raised inner panel
            // rolled rim
            for (int i = 0; i < 4; i++)
            {
                bool hz = i < 2; float s = i % 2 == 0 ? 1f : -1f;
                var c = hz ? new Vector3(0, s * 0.0138f, 0) : new Vector3(s * 0.0238f, 0, 0);
                mb.Sub(0).Box(c, hz ? new Vector3(0.042f, 0.0014f, 0.002f) : new Vector3(0.0014f, 0.022f, 0.002f), rim, 0.0006f);
            }
            // the hole (a dark ring) and a short ball chain through it
            // (seen from the front, +X is on your LEFT: the hole is at your left, the badge at your right)
            var hole = new Vector3(0.0205f, 0.0085f, 0);
            mb.Sub(0).Tube(hole + new Vector3(0, 0, -0.0011f), hole + new Vector3(0, 0, 0.0011f), 0.0026f, 0.0015f, 12, rim);
            var cc0 = hole + new Vector3(0.004f, 0.012f, 0);   // a loop of ball chain out of the hole, up and over
            for (int i = 0; i < 14; i++)
            {
                float a = Mathf.Lerp(250f, 470f, i / 13f) * Mathf.Deg2Rad;
                mb.Sub(0).Sphere(cc0 + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * 0.012f, Vector3.one * 0.0011f, 6, new Color(0.7f, 0.71f, 0.73f));
            }
            // the badge at the right end (as you look at it)
            var bc = new Vector3(-0.0165f, 0.003f, 0.0013f);
            if (t.style == Creator)
            {
                mb.Sub(1).Cyl(bc + new Vector3(0, 0, -0.0005f), bc + new Vector3(0, 0, 0.0008f), 0.0068f, 0.0068f, 20, rim);                      // gold rim
                mb.Sub(1).Cyl(bc + new Vector3(0, 0, -0.0004f), bc + new Vector3(0, 0, 0.0011f), 0.0056f, 0.0056f, 20, new Color(0.78f, 0.08f, 0.07f));   // red patch
                mb.Sub(1).Box(bc + new Vector3(-0.0006f, 0.0018f, 0.0013f), new Vector3(0.005f, 0.003f, 0.0006f), Color.white, 0.0003f);           // camera body
                mb.Sub(1).Cyl(bc + new Vector3(0.002f, 0.0018f, 0.0013f), bc + new Vector3(0.002f, 0.0018f, 0.0018f), 0.001f, 0.001f, 8, new Color(0.78f, 0.08f, 0.07f));   // lens
            }
            else if (t.style == Mod)
            {
                // a shield: a box with a pointed bottom, silver edge, white star
                mb.Sub(1).Box(bc + new Vector3(0, 0.0012f, 0), new Vector3(0.0105f, 0.007f, 0.0012f), rim, 0.0008f);
                mb.Sub(1).Box(bc + new Vector3(0, -0.0028f, 0), new Vector3(0.0074f, 0.0074f, 0.0012f), rim, 0.0006f, 1, Quaternion.Euler(0, 0, 45f));
                mb.Sub(1).Box(bc + new Vector3(0, 0.0012f, 0.0005f), new Vector3(0.0085f, 0.0055f, 0.0012f), new Color(0.1f, 0.22f, 0.6f), 0.0006f);
                mb.Sub(1).Box(bc + new Vector3(0, -0.0024f, 0.0005f), new Vector3(0.0058f, 0.0058f, 0.0012f), new Color(0.1f, 0.22f, 0.6f), 0.0005f, 1, Quaternion.Euler(0, 0, 45f));
            }
            else if (t.style == Admin || t.style == Owner)
            {
                // a crown: a band with three points and little balls
                var dark = new Color(0.55f, 0.38f, 0.06f);
                mb.Sub(1).Box(bc + new Vector3(0, -0.002f, 0), new Vector3(0.011f, 0.0028f, 0.0014f), dark, 0.0004f);
                for (int k = -1; k <= 1; k++)
                {
                    mb.Sub(1).Box(bc + new Vector3(k * 0.0042f, 0.0012f, 0), new Vector3(0.0024f, 0.0048f, 0.0014f), dark, 0.0003f, 1, Quaternion.Euler(0, 0, k * -12f));
                    mb.Sub(1).Sphere(bc + new Vector3(k * 0.0046f, 0.0042f, 0), Vector3.one * 0.0011f, 6, dark);
                }
            }
            var model = mb.Build("Tag", parent,
                Mats.Lit("dogtag_metal", Color.white, 0.85f, 0.72f, Mats.Metal, null, 0.06f, 0.15f),
                Mats.Lit("dogtag_badge", Color.white, 0.2f, 0.7f, null, null, 0f, 0f));
            // the stamped letters: name big, then KILLED BY, then the weapon; the role across the bottom
            // centred a little to the left of the middle (as you look at it), clear of the badge; long names are cut short
            float xm = t.style > 0 ? 0.003f : 0f;
            string Cut(string s, int n) => s.Length > n ? s.Substring(0, n) : s;
            Stamp(model.transform, Cut(Short(t.victim).ToUpper(), 14), new Vector3(xm, 0.0055f, 0.0013f), 0.0042f, ink, TextAnchor.MiddleCenter);
            Stamp(model.transform, Cut("KIA: " + (string.IsNullOrEmpty(t.killer) ? "UNKNOWN" : Short(t.killer).ToUpper()), 22), new Vector3(xm, 0.0f, 0.0013f), 0.0026f, ink, TextAnchor.MiddleCenter);
            if (!string.IsNullOrEmpty(t.weapon)) Stamp(model.transform, Cut(t.weapon.ToUpper(), 26), new Vector3(xm, -0.0045f, 0.0013f), 0.0021f, ink, TextAnchor.MiddleCenter);
            if (t.style > 0) Stamp(model.transform, StyleName[t.style], new Vector3(0, -0.0095f, 0.0013f), 0.0023f, ink, TextAnchor.MiddleCenter);
            if (t.style == Creator) Stamp(model.transform, "CC", new Vector3(bc.x, bc.y - 0.0022f, 0.0021f), 0.0024f, Color.white, TextAnchor.MiddleCenter);
            if (t.style == Mod) Stamp(model.transform, "MOD", new Vector3(bc.x, bc.y + 0.0008f, 0.0019f), 0.0018f, Color.white, TextAnchor.MiddleCenter);
            model.transform.localScale = Vector3.one * Big;   // (3.81) bigger: easy to spot on a body and to read in the hand
        }

        /// <summary>(3.81) The tag is drawn this many times real size (about 9 x 5 cm), so it's easy to find and read.</summary>
        const float Big = 1.8f;

        static void Stamp(Transform parent, string s, Vector3 at, float size, Color col, TextAnchor anchor)
        {
            var tm = UI.Text(parent, s, Vector3.zero, size, col, anchor, FontStyle.Bold);
            tm.transform.localPosition = at;
            tm.transform.localRotation = Quaternion.Euler(0, 180f, 0);   // read from in front (+Z), like the figurines' plates
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Rago
{
    /// <summary>
    /// (3.79) Each raid map's own LOOK. Every map used to sit in the same green island - the same grass, woods, rocks, hills
    /// and beaches, and (whatever the map) the same plain blue sky on a clear day - so once you were out of town they all
    /// looked alike. Now:
    ///   DOCKYARD   - a windswept coast at sunset: pale dry sea grass, low dunes, chalk-white cliffs, white sand, few trees,
    ///                a red-and-white lighthouse with a keeper's cottage, and rowboats pulled up on the beaches
    ///   PINEWOOD   - deep, dark pine forest in the mountains: high hills, mossy rocks, dark granite, ferns everywhere,
    ///                fallen logs, stumps and red toadstools, grey shingle shores
    ///   OLD TOWN   - autumn farmland: golden grass, orange / red / yellow trees, fallen leaves, brown bracken, wheat fields
    ///                with scarecrows, pumpkin patches, ochre and brick-red houses
    ///   THE SWAMP  - a murky bayou: olive grass, dead grey trees, reeds and cattails, stagnant puddles with lily pads,
    ///                black mud shores, flat as a pancake
    ///   NORTH POLE - winter: bare black trees among the pines, frosty rocks
    /// The towns, places, roads and loot spots stay where they were. Tints are worked out from a TARGET colour (what it
    /// should look like) over the colour of the texture it multiplies, so they're readable: vertex colours are linear
    /// (the ratio squared-ish), material colours are converted by Unity (the plain ratio).
    /// </summary>
    public class Biome
    {
        public string id = "";
        public Color grass = Color.white;                                                 // the ground grass material's colour
        public Color tuftA = new Color(0.95f, 1f, 0.8f), tuftB = new Color(0.85f, 0.8f, 0.55f);   // grass tufts (vertex, linear)
        public Color leafMul = Color.white, bushMul = Color.white, pineMul = Color.white, fernMul = Color.white;
        public Color[] autumn;           // broad-leaf trees pick one of these each (per tree) instead of leafMul
        public bool autumnBushes;        // ...and the bushes too
        public Color rock = new Color(0.55f, 0.53f, 0.5f), cliff = new Color(0.5f, 0.48f, 0.45f), wall = new Color(0.6f, 0.58f, 0.52f);
        public Color deadBark = new Color(0.6f, 0.57f, 0.52f);
        public Color sandDry = new Color(0.9f, 0.82f, 0.64f), sandWet = new Color(0.6f, 0.53f, 0.41f), sandBed = new Color(0.4f, 0.38f, 0.32f);
        public float pines = -1f;        // share of pines (-1: the map's usual mix)
        public float trees = 1f;         // how many trees, x the usual
        public float dead = 0f;          // share of broad-leaf trees that are bare and dead
        public float hills = 1f;         // hill height, x the usual
        public Color overcast = new Color(0.52f, 0.55f, 0.58f);   // the haze in rain and fog
        public Color[] paint;            // house colours (null: the usual)

        public static readonly Biome Default = new Biome();
        /// <summary>The look of the map being built / played (Maps.GroundGrass uses it).</summary>
        public static Biome Current = Default;

        // what the textures look like on their own (sRGB), to work the tints out from
        static readonly Color LeafTex = new Color(0.23f, 0.415f, 0.12f), TuftTex = new Color(0.28f, 0.39f, 0.12f),
            FernTex = new Color(0.144f, 0.324f, 0.117f), GroundTex = new Color(0.3f, 0.37f, 0.16f);
        /// <summary>Vertex-colour multiplier (linear) that turns a texture of colour `tex` into the sRGB colour (r, g, b).</summary>
        static Color V(float r, float g, float b, Color tex) => new Color(Mathf.Pow(r / tex.r, 2.2f), Mathf.Pow(g / tex.g, 2.2f), Mathf.Pow(b / tex.b, 2.2f), 1f);
        /// <summary>Material colour that turns the grass texture into (r, g, b).</summary>
        static Color M(float r, float g, float b) => new Color(r / GroundTex.r, g / GroundTex.g, b / GroundTex.b, 1f);

        public static Biome For(string id)
        {
            switch (id)
            {
                case "dockyard":
                    return new Biome
                    {
                        id = id,
                        grass = M(0.44f, 0.42f, 0.25f),
                        tuftA = V(0.64f, 0.6f, 0.38f, TuftTex), tuftB = V(0.52f, 0.5f, 0.3f, TuftTex),
                        leafMul = V(0.3f, 0.42f, 0.14f, LeafTex), bushMul = V(0.32f, 0.42f, 0.17f, LeafTex), pineMul = new Color(1.15f, 1.05f, 0.9f),
                        fernMul = V(0.26f, 0.38f, 0.16f, FernTex),
                        rock = new Color(0.66f, 0.67f, 0.7f), cliff = new Color(0.8f, 0.78f, 0.73f), wall = new Color(0.72f, 0.7f, 0.66f),
                        sandDry = new Color(0.97f, 0.93f, 0.8f), sandWet = new Color(0.7f, 0.65f, 0.53f), sandBed = new Color(0.46f, 0.45f, 0.41f),
                        pines = 0.45f, trees = 0.5f, hills = 0.5f,
                        overcast = new Color(0.5f, 0.56f, 0.62f),
                        paint = new[] { new Color(0.62f, 0.78f, 0.86f), new Color(0.92f, 0.92f, 0.88f), new Color(0.55f, 0.72f, 0.64f), new Color(0.92f, 0.78f, 0.56f), new Color(0.86f, 0.56f, 0.5f), new Color(0.62f, 0.67f, 0.82f) },
                    };
                case "pinewood":
                    return new Biome
                    {
                        id = id,
                        grass = M(0.2f, 0.31f, 0.15f),
                        tuftA = V(0.2f, 0.36f, 0.12f, TuftTex), tuftB = V(0.25f, 0.34f, 0.11f, TuftTex),
                        leafMul = V(0.18f, 0.36f, 0.1f, LeafTex), bushMul = V(0.17f, 0.33f, 0.1f, LeafTex), pineMul = new Color(0.78f, 0.9f, 1f),
                        fernMul = V(0.17f, 0.4f, 0.14f, FernTex),
                        rock = new Color(0.42f, 0.5f, 0.38f), cliff = new Color(0.4f, 0.42f, 0.42f), wall = new Color(0.45f, 0.5f, 0.42f),
                        deadBark = new Color(0.5f, 0.45f, 0.4f),
                        sandDry = new Color(0.62f, 0.61f, 0.58f), sandWet = new Color(0.44f, 0.43f, 0.41f), sandBed = new Color(0.33f, 0.33f, 0.31f),
                        pines = 0.92f, trees = 1.4f, hills = 1.3f,
                        overcast = new Color(0.44f, 0.52f, 0.5f),
                    };
                case "oldtown":
                    return new Biome
                    {
                        id = id,
                        grass = M(0.47f, 0.38f, 0.17f),
                        tuftA = V(0.64f, 0.5f, 0.2f, TuftTex), tuftB = V(0.55f, 0.37f, 0.15f, TuftTex),
                        autumn = new[] {
                            V(0.8f, 0.42f, 0.08f, LeafTex),    // orange
                            V(0.7f, 0.17f, 0.07f, LeafTex),    // red
                            V(0.84f, 0.68f, 0.12f, LeafTex),   // yellow
                            V(0.56f, 0.31f, 0.1f, LeafTex),    // rust brown
                            V(0.78f, 0.52f, 0.1f, LeafTex),    // amber
                            V(0.36f, 0.44f, 0.12f, LeafTex),   // still a bit green
                        },
                        autumnBushes = true,
                        fernMul = V(0.52f, 0.34f, 0.12f, FernTex),   // dead bracken
                        rock = new Color(0.66f, 0.6f, 0.52f), cliff = new Color(0.62f, 0.55f, 0.46f), wall = new Color(0.66f, 0.6f, 0.5f),
                        pines = 0.15f, trees = 0.9f, hills = 0.8f, dead = 0.05f,
                        overcast = new Color(0.6f, 0.56f, 0.5f),
                        paint = new[] { new Color(0.84f, 0.68f, 0.48f), new Color(0.72f, 0.44f, 0.34f), new Color(0.9f, 0.85f, 0.74f), new Color(0.62f, 0.56f, 0.4f), new Color(0.78f, 0.6f, 0.44f), new Color(0.58f, 0.4f, 0.32f) },
                    };
                case "swamp":
                    return new Biome
                    {
                        id = id,
                        grass = M(0.28f, 0.3f, 0.15f),
                        tuftA = V(0.38f, 0.38f, 0.15f, TuftTex), tuftB = V(0.42f, 0.36f, 0.18f, TuftTex),
                        leafMul = V(0.24f, 0.33f, 0.1f, LeafTex), bushMul = V(0.26f, 0.32f, 0.11f, LeafTex), pineMul = new Color(1.1f, 0.95f, 0.8f),
                        rock = new Color(0.4f, 0.41f, 0.35f), cliff = new Color(0.38f, 0.37f, 0.33f), wall = new Color(0.42f, 0.42f, 0.36f),
                        deadBark = new Color(0.52f, 0.5f, 0.46f),
                        sandDry = new Color(0.42f, 0.37f, 0.27f), sandWet = new Color(0.3f, 0.26f, 0.19f), sandBed = new Color(0.22f, 0.2f, 0.15f),
                        pines = 0.2f, trees = 1f, hills = 0.3f, dead = 0.45f,
                        overcast = new Color(0.5f, 0.54f, 0.4f),
                    };
                case "northpole":
                    return new Biome
                    {
                        id = id,
                        tuftA = V(0.6f, 0.55f, 0.38f, TuftTex), tuftB = V(0.5f, 0.46f, 0.32f, TuftTex),
                        rock = new Color(0.72f, 0.75f, 0.8f), cliff = new Color(0.62f, 0.65f, 0.7f), wall = new Color(0.7f, 0.72f, 0.76f),
                        deadBark = new Color(0.42f, 0.38f, 0.34f),
                        pines = 0.85f, dead = 0.55f,
                        overcast = new Color(0.75f, 0.78f, 0.82f),
                    };
            }
            return Default;
        }

        /// <summary>The ground grass for this look.</summary>
        public Material GrassMat => Mats.Lit(id.Length == 0 ? "w_grass" : "w_grass_" + id, id.Length == 0 ? Color.white : grass, 0f, 0.12f, Mats.Grass, null, 0.3f, 0f, true, 0.25f);

        /// <summary>The leaf colour for a broad-leaf tree standing at p (autumn: one of the autumn colours, the same tree always the same).</summary>
        public Color LeavesAt(Vector3 p) => autumn != null && autumn.Length > 0 ? autumn[Mathf.Min(autumn.Length - 1, (int)(Hash(p, 5) * autumn.Length))] : leafMul;
        public Color BushAt(Vector3 p) => autumnBushes && autumn != null && autumn.Length > 0 ? autumn[Mathf.Min(autumn.Length - 1, (int)(Hash(p, 9) * autumn.Length))] * 0.85f : bushMul;

        /// <summary>A number 0..1 from a place on the map (and a salt): the same on every headset, and it doesn't use up the
        /// map's random numbers.</summary>
        public static float Hash(Vector3 p, int salt)
        {
            unchecked
            {
                uint h = (uint)Mathf.FloorToInt(p.x * 4.3f) * 73856093u ^ (uint)Mathf.FloorToInt(p.z * 4.3f) * 19349663u ^ (uint)(salt + 1) * 83492791u;
                h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }
    }

    public abstract partial class MapBase
    {
        /// <summary>(3.79) This map's look (Biome.For(Id)).</summary>
        public Biome Look = Biome.Default;
        /// <summary>(3.79) This map's own sky (from Lighting): the weather keeps it on a clear day instead of a stock blue one.</summary>
        public Color SkyTop, SkyHorizon;
        public float SkyClouds = 0.5f;
        public bool HasSky;

        /// <summary>
        /// (3.79) What only this map has out in the country. Uses its own random numbers, so everything else on the map
        /// (places, roads, spawns, loot spots) is exactly where it was.
        /// </summary>
        void BiomeExtras(Rect core, float land, List<Vector3> spots, List<(Vector3, Vector3)> roads, List<Vector3> sites, bool seaEast)
        {
            var look = Look;
            if (look == null || look.id.Length == 0) return;
            var b = B;
            var keep = b.Rng;
            b.Rng = new Rng(Seed * 31 + 3079);
            try
            {
                float area = Mathf.Clamp((Half * Half) / (500f * 500f), 1f, 4f);
                bool Free(Vector3 t, float poi, float road)
                {
                    if (t.x > core.xMin - 10 && t.x < core.xMax + 10 && t.z > core.yMin - 10 && t.z < core.yMax + 10) return false;
                    if (seaEast && t.x > core.xMax - 6) return false;
                    if (Near(t, sites, 22f)) return false;   // the player spawn places are built after this
                    foreach (var e in Extracts) if (e != null && (e.transform.position - t).sqrMagnitude < 20f * 20f) return false;
                    return !Near(t, spots, poi) && !NearRoad(t, roads, road) && OnLand(t, 8f);
                }
                Vector3 Any() => new Vector3(b.Rng.Range(-land + 6, land - 6), 0, b.Rng.Range(-land + 6, land - 6));
                // how level the ground is round p (the biggest difference in height out to r)
                float Bump(Vector3 p, float r)
                {
                    float y = HillY(p), d = 0f;
                    foreach (var o in new[] { new Vector3(r, 0, 0), new Vector3(-r, 0, 0), new Vector3(0, 0, r), new Vector3(0, 0, -r) }) d = Mathf.Max(d, Mathf.Abs(HillY(p + o) - y));
                    return d;
                }
                Vector3 OnGround(Vector3 p) { p.y = HillY(p); return p; }

                switch (look.id)
                {
                    case "dockyard": CoastExtras(land, seaEast, area, Free); break;
                    case "pinewood": ForestExtras(area, Free, Any, Bump, OnGround); break;
                    case "oldtown": AutumnExtras(area, Free, Any, Bump, OnGround); break;
                    case "swamp": SwampExtras(area, Free, Any, Bump, OnGround); break;
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[Rago] map extras skipped: " + e.Message); }
            finally { b.Rng = keep; }
        }

        // ------------------------------------------------------------------------------------------- the Dockyard coast
        void CoastExtras(float land, bool seaEast, float area, System.Func<Vector3, float, float, bool> free)
        {
            var b = B;
            // a shore point: `offset` metres out from where the grass meets the sand (negative: inland)
            Vector3 Shore(float ang, float offset)
            {
                var u = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                float r = (ShoreAt(u.x * 100f, u.z * 100f, land) + offset) / Mathf.Max(0.001f, IslandD(u.x, u.z));
                return u * r;
            }
            bool OffMap(Vector3 p) => Mathf.Abs(p.x) > Half - 4f || Mathf.Abs(p.z) > Half - 4f || (seaEast && p.x > 40f);
            // the lighthouse: on the grass just back from the beach, its door facing inland
            for (int k = 0; k < 120; k++)
            {
                float ang = b.Rng.Range(0f, Mathf.PI * 2f);
                var p = Shore(ang, -16f);
                if (OffMap(p) || !free(p, 70f, 12f)) continue;
                var inland = -new Vector3(p.x, 0, p.z).normalized;
                var cottage = p + Vector3.Cross(Vector3.up, inland).normalized * 9f + inland * 4f;
                if (!free(cottage, 60f, 10f)) continue;
                // level ground only (near the corners of the island the hills can reach this far out)
                float y0 = HillY(p), worst = 0f;
                foreach (var o in new[] { new Vector3(4, 0, 0), new Vector3(-4, 0, 0), new Vector3(0, 0, 4), new Vector3(0, 0, -4), cottage - p })
                    worst = Mathf.Max(worst, Mathf.Abs(HillY(p + o) - y0));
                if (worst > 0.2f) continue;
                p.y = Mathf.Max(y0, -0.06f);
                Lighthouse(p, inland);
                break;
            }
            // rowboats pulled up on the beaches, upside down
            Color[] boat = { new Color(0.85f, 0.85f, 0.82f), new Color(0.18f, 0.32f, 0.58f), new Color(0.6f, 0.14f, 0.1f), new Color(0.2f, 0.42f, 0.3f), new Color(0.85f, 0.66f, 0.18f) };
            for (int i = 0; i < 30; i++)
            {
                float ang = b.Rng.Range(0f, Mathf.PI * 2f);
                var p = Shore(ang, b.Rng.Range(3f, 12f));
                float yaw = Mathf.Atan2(p.x, p.z) * Mathf.Rad2Deg + 90f + b.Rng.Range(-35f, 35f);   // lying along the shore
                var col = b.Rng.Pick(boat);
                if (OffMap(p)) continue;
                p.y = b.TerrainTop(p);
                if (p.y < -1.35f || float.IsInfinity(p.y)) continue;   // in the water
                Rowboat(p, yaw, col);
            }
            // dune grass: tall pale clumps along the top of the beaches
            int clumps = Mathf.RoundToInt(240 * area);
            for (int i = 0; i < clumps; i++)
            {
                var c = Shore(b.Rng.Range(0f, Mathf.PI * 2f), b.Rng.Range(-30f, 6f));
                if (OffMap(c)) continue;
                int n = b.Rng.Range(5, 12);
                for (int k = 0; k < n; k++)
                {
                    var o = b.Rng.InCircle() * 3.5f;
                    var p = c + new Vector3(o.x, 0, o.y);
                    float y = b.TerrainTop(p);
                    if (float.IsInfinity(y)) y = 0f;
                    if (y < -1.3f) continue;
                    p.y = Mathf.Max(y, HillY(p) - 0.02f);
                    b.GrassTuft(p, b.Rng.Range(0.75f, 1.25f));
                }
            }
        }

        void Lighthouse(Vector3 p, Vector3 inland)
        {
            var b = B;
            var paint = Mats.Lit("lighthouse_paint", Color.white, 0f, 0.3f, Mats.Plaster, null, 0.35f, 0.05f, true, 0.5f);
            var metal = Maps.Metal;
            Color white = new Color(0.9f, 0.9f, 0.88f), red = new Color(0.66f, 0.1f, 0.08f), dark = new Color(0.12f, 0.12f, 0.12f);
            var q = Quaternion.LookRotation(inland);
            Vector3 up = Vector3.up;
            // a low stone plinth (a step up - its collider is the square inside it), then the tower in five bands, red and
            // white, narrowing as it goes up
            const float B0 = 0.32f;
            b.Cyl(p - up * 0.6f, p + up * B0, 3.4f, 3.3f, 22, Maps.ConcreteDark, new Color(0.62f, 0.62f, 0.6f), false);
            b.Collider(p + up * (B0 - 0.45f), new Vector3(4.7f, 0.9f, 4.7f), q, Synth.Surface.Concrete);
            const float H = 22f; const int bands = 5;
            for (int i = 0; i < bands; i++)
            {
                float y0 = B0 + H * i / bands, y1 = B0 + H * (i + 1) / bands;
                float r0 = Mathf.Lerp(2.5f, 1.7f, (float)i / bands), r1 = Mathf.Lerp(2.5f, 1.7f, (float)(i + 1) / bands);
                b.Cyl(p + up * y0, p + up * y1, r0, r1, 22, paint, i % 2 == 0 ? white : red, true, Synth.Surface.Concrete);
            }
            // a door and a few small windows up the tower, facing inland
            b.Box(p + inland * 2.47f + up * (B0 + 1.1f), new Vector3(1.1f, 2.1f, 0.14f), Maps.WoodPlank, new Color(0.3f, 0.22f, 0.16f), q, false);
            for (int w = 0; w < 3; w++)
            {
                float y = 7f + w * 5.5f, r = Mathf.Lerp(2.5f, 1.7f, (y - B0) / H);
                b.Box(p + inland * (r + 0.03f) + up * y, new Vector3(0.5f, 0.8f, 0.1f), metal, dark, q, false);
            }
            float top = B0 + H;
            // the gallery: a round deck with a railing
            b.Cyl(p + up * top, p + up * (top + 0.3f), 2.5f, 2.5f, 22, metal, dark, true, Synth.Surface.Metal);
            for (int k = 0; k < 18; k++)
            {
                float a0 = k / 18f * Mathf.PI * 2f, a1 = (k + 1) / 18f * Mathf.PI * 2f;
                Vector3 o0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * 2.4f, o1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * 2.4f;
                b.Cyl(p + o0 + up * (top + 0.3f), p + o0 + up * (top + 1.35f), 0.035f, 0.035f, 5, metal, dark, false);
                b.Box(p + (o0 + o1) * 0.5f + up * (top + 1.35f), new Vector3(0.06f, 0.06f, (o1 - o0).magnitude + 0.04f), metal, dark, Quaternion.LookRotation(o1 - o0), false);
            }
            // the lantern room: glowing glass, a red roof and a weather vane
            var glass = Mats.Lit("lighthouse_lamp", new Color(1f, 0.9f, 0.6f), 0f, 0.9f, null, null, 0f, 0f, false, 0.5f, new Color(2.6f, 2.1f, 1.1f));
            b.Raw(glass, p).Cyl(p + up * (top + 0.3f), p + up * (top + 2.4f), 1.3f, 1.3f, 18, Color.white, true);
            for (int k = 0; k < 6; k++) { float a = k / 6f * Mathf.PI * 2f; var o = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 1.32f; b.Cyl(p + o + up * (top + 0.3f), p + o + up * (top + 2.4f), 0.04f, 0.04f, 4, metal, dark, false); }
            b.Cyl(p + up * (top + 2.4f), p + up * (top + 2.58f), 1.6f, 1.6f, 18, paint, red, false);
            b.Cyl(p + up * (top + 2.58f), p + up * (top + 3.8f), 1.5f, 0.12f, 18, paint, red, false);
            b.Cyl(p + up * (top + 3.8f), p + up * (top + 4.6f), 0.05f, 0.02f, 5, metal, dark, false);
            b.Box(p + up * (top + 4.35f), new Vector3(0.04f, 0.18f, 0.5f), metal, dark, q, false);
            b.AddLight(p + up * (top + 1.4f), new Color(1f, 0.85f, 0.55f), 26f, 2f);
            // the keeper's cottage beside it, with loot
            var side = Vector3.Cross(Vector3.up, inland).normalized;
            var cp = p + side * 9f + inland * 4f;
            float cy = Mathf.Atan2(-inland.x, -inland.z) * Mathf.Rad2Deg;   // its door (local -z) faces inland too
            var pts = b.Building(cp, cy, new Vector2(7f, 5.5f), 1, Maps.Plaster, new Color(0.93f, 0.92f, 0.88f), Maps.WoodPlank, Maps.WoodPlank, 0, true);
            ScatterLoot(pts, 0.9f);
        }

        void Rowboat(Vector3 p, float yaw, Color paint)
        {
            var b = B;
            var q = Quaternion.Euler(0, yaw, 0);
            var mb = b.Raw(Maps.WoodPlank, p);
            mb.Push(p + Vector3.up * 0.04f, q);
            mb.Sphere(Vector3.zero, new Vector3(0.72f, 0.42f, 2.05f), 14, paint, 0f, 0.5f);                   // the upturned hull
            mb.Box(new Vector3(0, 0.42f, 0), new Vector3(0.09f, 0.07f, 3.7f), new Color(0.32f, 0.24f, 0.17f), 0.01f);   // keel
            mb.Box(new Vector3(0, 0.02f, 0), new Vector3(1.46f, 0.05f, 3.2f), paint * 0.6f, 0.02f);            // gunwale on the sand
            mb.Pop();
            b.Collider(p + Vector3.up * 0.22f, new Vector3(1.3f, 0.45f, 3.6f), q, Synth.Surface.Wood);
            // an oar left beside it
            var side = q * Vector3.right;
            Vector3 o = p + side * 1.1f + Vector3.up * 0.04f;
            b.Raw(Maps.WoodPlank, p).Cyl(o - q * Vector3.forward * 1.2f, o + q * Vector3.forward * 1.0f, 0.03f, 0.03f, 5, new Color(0.55f, 0.42f, 0.28f), true);
        }

        // ------------------------------------------------------------------------------------------- Pinewood forest
        void ForestExtras(float area, System.Func<Vector3, float, float, bool> free, System.Func<Vector3> any, System.Func<Vector3, float, float> bump, System.Func<Vector3, Vector3> ground)
        {
            var b = B;
            // fallen logs (along the slope)
            for (int i = 0; i < Mathf.RoundToInt(70 * area); i++)
            {
                var t = any();
                if (!free(t, 32f, 5f)) continue;
                float yaw = b.Rng.Range(0f, 360f), len = b.Rng.Range(4f, 8.5f), r = b.Rng.Range(0.22f, 0.4f);
                var d = Quaternion.Euler(0, yaw, 0) * Vector3.forward * len * 0.5f;
                Vector3 a = ground(t - d), c = ground(t + d);
                if (Mathf.Abs(a.y - c.y) > 1.4f || bump(t, 1.5f) > 0.5f) continue;
                b.Log(a, c, r);
            }
            // old stumps
            for (int i = 0; i < Mathf.RoundToInt(90 * area); i++)
            {
                var t = any();
                if (!free(t, 30f, 4f)) continue;
                t = ground(t);
                b.Stump(t, b.Rng.Range(0.22f, 0.45f), b.Rng.Range(0.3f, 0.75f));
                if (b.Rng.Chance(0.35f)) b.Toadstools(t + new Vector3(b.Rng.Range(-0.8f, 0.8f), 0, b.Rng.Range(-0.8f, 0.8f)), b.Rng.Range(2, 5));
            }
            // red toadstools and thick ferns on the forest floor
            for (int i = 0; i < Mathf.RoundToInt(90 * area); i++)
            {
                var t = any();
                if (!free(t, 26f, 3f)) continue;
                b.Toadstools(ground(t), b.Rng.Range(3, 8));
            }
            for (int i = 0; i < Mathf.RoundToInt(150 * area); i++)
            {
                var c = any();
                if (!free(c, 26f, 3f)) continue;
                int n = b.Rng.Range(3, 7);
                for (int k = 0; k < n; k++) { var o = b.Rng.InCircle() * 3f; b.Fern(ground(c + new Vector3(o.x, 0, o.y)) + Vector3.up * -0.02f, b.Rng.Range(0.7f, 1.2f)); }
            }
            // a few fire lookout towers where the ground is level enough
            int towers = 0;
            for (int i = 0; i < 200 && towers < 4; i++)
            {
                var t = any();
                if (!free(t, 50f, 10f) || bump(t, 8f) > 0.35f) continue;
                b.Watchtower(ground(t) - Vector3.up * 0.05f, 6f);
                towers++;
            }
        }

        // ------------------------------------------------------------------------------------------- Old Town autumn
        void AutumnExtras(float area, System.Func<Vector3, float, float, bool> free, System.Func<Vector3> any, System.Func<Vector3, float, float> bump, System.Func<Vector3, Vector3> ground)
        {
            var b = B;
            // wheat fields: a golden stubble patch with rows of tall wheat on it, and a scarecrow
            var stubble = Mats.Lit("wheat_stubble", new Color(1.7f, 1.3f, 0.85f), 0f, 0.1f, Mats.Grass, null, 0.3f, 0f, true, 0.3f);
            int fields = 0;
            for (int i = 0; i < 400 && fields < 8; i++)
            {
                var t = any();
                if (!free(t, 48f, 9f) || !free(t + new Vector3(14, 0, 14), 40f, 6f) || !free(t + new Vector3(-14, 0, -14), 40f, 6f)
                    || !free(t + new Vector3(14, 0, -14), 40f, 6f) || !free(t + new Vector3(-14, 0, 14), 40f, 6f)) continue;
                if (bump(t, 13f) > 1.2f) continue;
                fields++;
                const float S = 26f;
                var origin = t - new Vector3(S / 2, 0, S / 2);
                b.Terrain(origin, S, 13, (x, z) => HillY(new Vector3(x, 0, z)) + 0.08f, stubble, (x, z) => Color.white, Synth.Surface.Grass);
                for (float x = 1f; x < S - 0.5f; x += 1.15f)
                    for (float z = 1f; z < S - 0.5f; z += 0.95f)
                    {
                        var p = origin + new Vector3(x + b.Rng.Range(-0.2f, 0.2f), 0, z + b.Rng.Range(-0.25f, 0.25f));
                        b.GrassTuft(ground(p), b.Rng.Range(0.95f, 1.3f));
                    }
                Scarecrow(ground(t + new Vector3(b.Rng.Range(-5f, 5f), 0, b.Rng.Range(-5f, 5f))), b.Rng.Range(0f, 360f));
                // pumpkins along one edge
                PumpkinPatch(ground(origin + new Vector3(S * b.Rng.Range(0.2f, 0.8f), 0, -2.5f)));
            }
            for (int i = 0; i < Mathf.RoundToInt(10 * area); i++)
            {
                var t = any();
                if (!free(t, 34f, 5f) || bump(t, 3f) > 0.4f) continue;
                PumpkinPatch(ground(t));
            }
            // fallen leaves on the ground everywhere in the country
            for (int i = 0; i < Mathf.RoundToInt(320 * area); i++)
            {
                var t = any();
                if (!free(t, 24f, 3f)) continue;
                b.LeafLitter(ground(t), b.Rng.Range(1.8f, 3.5f), b.Rng.Range(4, 8), q => HillY(q));
            }
        }

        void Scarecrow(Vector3 p, float yaw)
        {
            var b = B; var q = Quaternion.Euler(0, yaw, 0);
            var wood = Maps.WoodPlank;
            var cloth = Mats.Lit("furn_fabric", Color.white, 0f, 0.12f, Mats.Fabric, Mats.FabricN, 0.45f, 0.05f);
            Vector3 up = Vector3.up, right = q * Vector3.right;
            b.Cyl(p - up * 0.3f, p + up * 2.1f, 0.05f, 0.045f, 6, wood, new Color(0.45f, 0.34f, 0.24f), true, Synth.Surface.Wood);
            b.Cyl(p + up * 1.62f - right * 0.75f, p + up * 1.62f + right * 0.75f, 0.035f, 0.035f, 6, wood, new Color(0.45f, 0.34f, 0.24f), false);
            b.Box(p + up * 1.42f, new Vector3(0.52f, 0.62f, 0.22f), cloth, new Color(0.55f, 0.16f, 0.12f), q, false);   // red shirt
            foreach (float s in new[] { -1f, 1f }) b.Box(p + up * 1.58f + right * s * 0.5f, new Vector3(0.5f, 0.15f, 0.15f), cloth, new Color(0.5f, 0.15f, 0.11f), q, false);   // sleeves
            b.Box(p + up * 0.95f, new Vector3(0.46f, 0.38f, 0.2f), cloth, new Color(0.25f, 0.3f, 0.42f), q, false);   // dungarees
            b.Sphere(p + up * 2.02f, new Vector3(0.17f, 0.19f, 0.16f), 10, cloth, new Color(0.7f, 0.58f, 0.38f), false);   // sack head
            b.Cyl(p + up * 2.13f, p + up * 2.15f, 0.32f, 0.32f, 12, cloth, new Color(0.45f, 0.36f, 0.2f), false);   // straw hat
            b.Cyl(p + up * 2.15f, p + up * 2.33f, 0.15f, 0.12f, 12, cloth, new Color(0.45f, 0.36f, 0.2f), false);
            // straw sticking out of the cuffs
            foreach (float s in new[] { -1f, 1f }) b.Cyl(p + up * 1.58f + right * s * 0.75f, p + up * 1.5f + right * s * 0.88f, 0.04f, 0.01f, 5, cloth, new Color(0.85f, 0.72f, 0.36f), false);
        }

        void PumpkinPatch(Vector3 c)
        {
            var b = B;
            var m = Mats.Lit("pumpkin", Color.white, 0f, 0.35f);
            int n = b.Rng.Range(4, 9);
            for (int i = 0; i < n; i++)
            {
                var o = b.Rng.InCircle() * 2.2f;
                var p = new Vector3(c.x + o.x, 0, c.z + o.y); p.y = HillY(p);
                float r = b.Rng.Range(0.16f, 0.36f);
                Color col = new Color(0.78f, 0.22f, 0.02f) * b.Rng.Range(0.85f, 1.1f);
                var mb = b.Raw(m, p);
                // ribbed: a few overlapping squashed balls round the middle
                for (int k = 0; k < 5; k++)
                {
                    float a = k / 5f * Mathf.PI * 2f;
                    mb.Sphere(p + new Vector3(Mathf.Cos(a) * r * 0.32f, r * 0.72f, Mathf.Sin(a) * r * 0.32f), new Vector3(r * 0.72f, r * 0.72f, r * 0.72f), 10, col);
                }
                mb.Cyl(p + Vector3.up * r * 1.3f, p + new Vector3(0.03f, r * 1.3f + 0.1f, 0.01f), 0.025f, 0.018f, 5, new Color(0.18f, 0.2f, 0.06f), true);
                if (r > 0.25f) b.Collider(p + Vector3.up * r * 0.7f, new Vector3(r * 1.7f, r * 1.4f, r * 1.7f), Quaternion.identity, Synth.Surface.Dirt);
            }
        }

        // ------------------------------------------------------------------------------------------- the Swamp
        void SwampExtras(float area, System.Func<Vector3, float, float, bool> free, System.Func<Vector3> any, System.Func<Vector3, float, float> bump, System.Func<Vector3, Vector3> ground)
        {
            var b = B;
            // stagnant puddles with lily pads and reeds round the edge
            var murk = Mats.Lit("swamp_puddle_water", new Color(0.07f, 0.09f, 0.05f), 0f, 0.93f);
            var pad = Mats.Lit("lily_pad", Color.white, 0f, 0.4f);
            for (int i = 0; i < Mathf.RoundToInt(110 * area); i++)
            {
                var t = any();
                float r = b.Rng.Range(1.5f, 4.2f);
                if (!free(t, 30f, r + 3f) || bump(t, r) > 0.06f) continue;
                t = ground(t);
                b.Raw(murk, t).Cyl(t + Vector3.up * 0.01f, t + Vector3.up * 0.04f, r, r * 0.97f, 22, Color.white, true);
                int pads = b.Rng.Range(0, 6);
                for (int k = 0; k < pads; k++)
                {
                    var o = b.Rng.InCircle() * r * 0.75f;
                    var pp = t + new Vector3(o.x, 0.045f, o.y);
                    float pr = b.Rng.Range(0.12f, 0.24f);
                    b.Raw(pad, t).Cyl(pp, pp + Vector3.up * 0.008f, pr, pr, 10, new Color(0.13f, 0.3f, 0.06f), true, b.Rng.Range(0f, 6f));
                    if (b.Rng.Chance(0.2f)) b.Raw(pad, t).Sphere(pp + Vector3.up * 0.04f, new Vector3(0.05f, 0.035f, 0.05f), 6, new Color(0.9f, 0.6f, 0.7f));   // a flower
                }
                int reeds = b.Rng.Range(2, 6);
                for (int k = 0; k < reeds; k++)
                {
                    float a = b.Rng.Range(0f, Mathf.PI * 2f);
                    b.Reeds(ground(t + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (r + b.Rng.Range(0.1f, 0.8f))), b.Rng.Range(0.9f, 1.3f));
                }
            }
            // reed beds out in the grass
            for (int i = 0; i < Mathf.RoundToInt(200 * area); i++)
            {
                var c = any();
                if (!free(c, 26f, 3f)) continue;
                int n = b.Rng.Range(2, 7);
                for (int k = 0; k < n; k++) { var o = b.Rng.InCircle() * 2.5f; b.Reeds(ground(c + new Vector3(o.x, 0, o.y)), b.Rng.Range(0.8f, 1.3f)); }
            }
            // rotting logs
            for (int i = 0; i < Mathf.RoundToInt(40 * area); i++)
            {
                var t = any();
                if (!free(t, 30f, 5f)) continue;
                float yaw = b.Rng.Range(0f, 360f), len = b.Rng.Range(3f, 7f);
                var d = Quaternion.Euler(0, yaw, 0) * Vector3.forward * len * 0.5f;
                b.Log(ground(t - d), ground(t + d), b.Rng.Range(0.2f, 0.35f));
            }
        }
    }
}

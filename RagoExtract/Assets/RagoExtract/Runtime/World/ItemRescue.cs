using System.Collections.Generic;
using UnityEngine;

namespace Rago
{
    /// <summary>
    /// Safety net for loose loot: anything that ends up under the terrain (dropped by a raider on a slope, spawned a
    /// little low, knocked through a thin edge) or falling with nothing at all beneath it is put back on the ground -
    /// at the last place it was resting, or on top of the terrain. Checks a few dozen items a frame, so it costs nothing.
    /// </summary>
    public class ItemRescue : MonoBehaviour
    {
        public MapBase map;
        readonly Dictionary<Item, Vector3> _safe = new Dictionary<Item, Vector3>();
        readonly Dictionary<Item, float> _void = new Dictionary<Item, float>();
        readonly Dictionary<Item, float> _stuck = new Dictionary<Item, float>();   // seconds a loose item has hung frozen in mid-air
        static readonly RaycastHit[] _hits = new RaycastHit[8];
        int _next;
        float _t;

        void Update()
        {
            _t += Time.deltaTime;
            if (_t < 0.1f) return;
            float dt = _t; _t = 0f;
            var all = Item.All;
            if (all.Count == 0) return;
            int mask = Ballistics.WallMask;
            int n = Mathf.Min(all.Count, 40);
            for (int k = 0; k < n; k++)
            {
                if (_next >= all.Count) _next = 0;
                var it = all[_next++];
                if (it == null || it.Held || it.slot != null || it.rb == null || !it.gameObject.activeInHierarchy) continue;
                if (it is DroneItem dr && dr.Busy) { _stuck.Remove(it); _void.Remove(it); continue; }   // (3.84) a drone in the air is meant to be there
                // frozen in mid-air: a loose item left kinematic (a distance-grab pull that got cut short, a mag that came
                // off a gun the wrong way) hung there for good and couldn't be picked up - after a second it just drops
                if (it.rb.isKinematic)
                {
                    bool loose = it.MountedOn == null && (it.transform.parent == null || (RagoGame.I != null && it.transform.parent == RagoGame.I.MapRoot));
                    var pl = RagoGame.I != null ? RagoGame.I.Player : null;
                    bool pulled = pl != null && ((pl.HandL != null && pl.HandL.Pulling == it) || (pl.HandR != null && pl.HandR.Pulling == it));
                    if (!loose || pulled) { _stuck.Remove(it); continue; }
                    float st = (_stuck.TryGetValue(it, out var s0) ? s0 : 0f) + dt * (all.Count / (float)n);
                    if (st > 1f) { _stuck.Remove(it); it.Drop(Vector3.zero, Vector3.zero); } else _stuck[it] = st;
                    continue;
                }
                Vector3 p = it.transform.position;
                // under the terrain: straight back up on top of it
                float tt = map != null && map.B != null ? map.B.TerrainTop(p) : float.NegativeInfinity;
                if (tt > p.y + 0.12f && tt < p.y + 25f) { Put(it, new Vector3(p.x, tt + 0.25f, p.z)); continue; }
                // buried in a floor / wall / table (let go deep inside one): straight up onto the top of it
                Vector3 c = it.transform.TransformPoint(it.localBounds.center);
                if (Physics.CheckSphere(c, 0.015f, mask, QueryTriggerInteraction.Ignore))
                {
                    int hn = Physics.RaycastNonAlloc(c + Vector3.up * 1.2f, Vector3.down, _hits, 1.25f, mask, QueryTriggerInteraction.Ignore);
                    float top = float.NaN;
                    for (int i = 0; i < hn; i++) { var h = _hits[i]; if (h.collider.attachedRigidbody != null || h.normal.y < 0.5f || h.point.y < c.y) continue; if (float.IsNaN(top) || h.point.y < top) top = h.point.y; }
                    if (!float.IsNaN(top)) { Put(it, it.transform.position + Vector3.up * (top - c.y + Mathf.Max(0.05f, it.localBounds.extents.y) + 0.02f)); continue; }
                }
                // resting on something solid: remember the spot
                if (it.rb.Vel().sqrMagnitude < 0.04f && Physics.Raycast(p + Vector3.up * 0.1f, Vector3.down, 0.6f, mask, QueryTriggerInteraction.Ignore))
                { _safe[it] = p + Vector3.up * 0.05f; _void.Remove(it); continue; }
                // falling with nothing at all below it (through the world), or far below where it last rested
                bool nothingBelow = !Physics.Raycast(p + Vector3.up * 0.1f, Vector3.down, 120f, mask, QueryTriggerInteraction.Ignore);
                bool hasSafe = _safe.TryGetValue(it, out var sp);
                float v = nothingBelow ? (_void.TryGetValue(it, out var vt) ? vt : 0f) + dt * (all.Count / (float)n) : 0f;
                if (nothingBelow) _void[it] = v; else _void.Remove(it);
                if (v > 0.5f || hasSafe && p.y < sp.y - 20f)
                {
                    if (hasSafe) Put(it, sp);
                    else if (tt > float.NegativeInfinity) Put(it, new Vector3(p.x, tt + 0.25f, p.z));
                    _void.Remove(it);
                }
            }
            if (_safe.Count > 600) { var dead = new List<Item>(); foreach (var kv in _safe) if (kv.Key == null) dead.Add(kv.Key); foreach (var d in dead) _safe.Remove(d); }
        }

        static void Put(Item it, Vector3 at)
        {
            it.rb.SetVel(Vector3.zero); it.rb.angularVelocity = Vector3.zero;
            it.rb.position = at; it.transform.position = at;
            Physics.SyncTransforms();
        }
    }
}

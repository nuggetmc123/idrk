using UnityEngine;

namespace Rago
{
    /// <summary>
    /// (3.84) MAP TABLET. The raid map lives on this now: no tablet on you, no map. Hold it in either hand and the screen
    /// shows the map (extracts, you, the floor you're on), turned towards your eyes; with one on you (the MAP pouch on the
    /// left of your chest, a pouch, your bag) Y / M still brings the map up above your hand. Bought from Mara; everyone
    /// starts each season with three. It's on your body like anything else: die and it's lost.
    /// </summary>
    public class TabletItem : Item
    {
        public const string Id = "map_tablet";
        /// <summary>The tablet is the field map's screen (FieldMap.TabletBody) at this size.</summary>
        public const float Scale = 0.4f;
        GameObject _model;

        public static TabletItem Create(SimpleDef d, Vector3 pos, Quaternion rot)
        {
            var go = new GameObject(d.name);
            go.transform.SetPositionAndRotation(pos, rot);
            var it = go.AddComponent<TabletItem>();
            it.def = d;
            it._model = FieldMap.TabletModel(go.transform, Scale);
            Vector3 c = FieldMap.BodyCenter * Scale, s = FieldMap.BodySize * Scale;
            var col = go.AddComponent<BoxCollider>(); col.center = c; col.size = s;
            it.localBounds = new Bounds(c, s);
            go.AddComponent<SurfaceTag>().surface = Synth.Surface.Metal;
            it.SetupPhysics(0.6f);
            return it;
        }

        /// <summary>Hidden while the field map is drawn in its place (the map has the same tablet around it).</summary>
        public void ShowModel(bool on) { if (_model != null && _model.activeSelf != on) _model.SetActive(on); }

        /// <summary>Held up in front of you, screen to your eyes, your hand on its bottom edge.</summary>
        public override void GetHeldPose(out Vector3 pos, out Quaternion rot)
        {
            var a = primaryHand.Anchor;
            var pl = RagoGame.I != null ? RagoGame.I.Player : null;
            Vector3 look = pl != null ? a.position - pl.Head.position : a.forward;
            if (look.sqrMagnitude < 0.0004f) look = pl != null ? pl.Head.forward : Vector3.forward;
            rot = Quaternion.LookRotation(look.normalized, Vector3.up);
            pos = a.position + rot * new Vector3(0f, 0.11f, 0f);
        }

        public override void OnRelease(Hand h, Vector3 vel, Vector3 angVel) { ShowModel(true); base.OnRelease(h, vel, angVel); }

        /// <summary>Is there a map tablet on this player: in a hand, the MAP pouch, a pouch, or the bag on their back?</summary>
        public static bool OnPlayer(PlayerRig p)
        {
            if (p == null) return false;
            if (Held(p) != null) return true;
            var g = p.Gear;
            if (g == null) return false;
            foreach (var s in new[] { g.TabletSlot, g.Util1, g.Util2 }) if (s != null && s.item is TabletItem) return true;
            var bag = g.PackSlot != null ? g.PackSlot.item as Backpack : null;
            return bag != null && bag.GetComponentInChildren<TabletItem>(true) != null;
        }

        /// <summary>The tablet in one of this player's hands (null = none).</summary>
        public static TabletItem Held(PlayerRig p)
        {
            if (p == null) return null;
            foreach (var h in new[] { p.HandL, p.HandR })
                if (h != null && !h.HeldAsSecondary && h.Held is TabletItem t) return t;
            return null;
        }
    }
}

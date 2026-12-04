using UnityEngine;

namespace Rago
{
    /// <summary>
    /// A magnified scope's picture: a small camera at the front of the scope renders into the eyepiece while the
    /// local player holds the gun with their eye near it. Its field of view is set from how big the eyepiece looks
    /// to you, so the picture is exactly 3x / 4x / 8x whatever your eye relief. Costs nothing when not in use.
    /// </summary>
    public class ScopeView : MonoBehaviour
    {
        SightItem _sight;
        float _mag;
        Camera _cam;
        RenderTexture _rt;
        Material _mat;
        Transform _obj;
        float _lensR;
        bool _live;

        public void Init(SightItem s, float mag)
        {
            _sight = s; _mag = mag;
            _obj = transform.Find("SightBody/Objective");
            var mr = s.Lens != null ? s.Lens.GetComponent<MeshRenderer>() : null;
            _mat = mr != null ? mr.sharedMaterial : null;
            _lensR = _mat != null && _mat.HasProperty("_LensR") ? _mat.GetFloat("_LensR") : 0.015f;
            // (3.76) until you look through it, the lens shows its coated glass (the shared material's default; each
            // scope switches its own copy to the live picture once you do)
            if (_mat != null && _mat.HasProperty("_Active")) _mat.SetFloat("_Active", 0f);
        }

        void Make()
        {
            // (3.76) SHARPER SCOPES: the picture was 512x512 with no anti-aliasing, so at 4x / 8x everything far away was
            // soft and jaggy. Now its size follows the graphics setting (Low 640, Medium 896, High 1152) with 4x MSAA -
            // the scope only draws while you're looking through it, so it costs nothing the rest of the time
            int ql = Profile.Current != null ? Mathf.Clamp(Profile.Current.quality, 0, 2) : 1;
            int res = ql == 0 ? 640 : ql == 1 ? 896 : 1152;
            _rt = new RenderTexture(res, res, 24) { name = "ScopeRT", antiAliasing = 4, useMipMap = false, filterMode = FilterMode.Bilinear, anisoLevel = 0 };
            _cam = new GameObject("ScopeCam").AddComponent<Camera>();
            _cam.allowMSAA = true; _cam.allowHDR = false;
            _cam.transform.SetParent(_obj != null ? _obj : transform, false);
            _cam.targetTexture = _rt;
            _cam.stereoTargetEye = StereoTargetEyeMask.None;
            _cam.nearClipPlane = 0.05f; _cam.farClipPlane = 1500f;
            _cam.enabled = false;   // switched on (Unity draws it before your eyes' cameras) only while you look through it
            _cam.depth = -50f;
            _rt.Create();
            int mask = ~0;
            if (Layers.Hands >= 0) mask &= ~(1 << Layers.Hands);
            if (Layers.LocalBody >= 0) mask &= ~(1 << Layers.LocalBody);
            _cam.cullingMask = mask;
            var main = Camera.main;
            if (main != null) { _cam.clearFlags = main.clearFlags; _cam.backgroundColor = main.backgroundColor; }
            // the scope shader didn't build on this device: fall back to a plain textured lens (zoom, no reticle)
            if (_mat != null && (_mat.shader == null || !_mat.shader.isSupported || _mat.shader.name != "Rago/ScopeLens"))
            {
                {
                    var m = Mats.UnlitTexture(_rt);
                    var mr = _sight.Lens.GetComponent<MeshRenderer>();
                    if (mr != null) mr.sharedMaterial = m;
                    _mat = m;
                    Debug.LogWarning("[Rago] scope shader unavailable - using a plain lens");
                }
            }
            else if (_mat != null)
            {
                // our own copy of the lens material: the shared one belongs to every scope of this kind (each needs its own
                // picture, and destroying the shared one when this scope went away broke the others)
                _mat = new Material(_mat);
                var mr = _sight.Lens != null ? _sight.Lens.GetComponent<MeshRenderer>() : null;
                if (mr != null) mr.sharedMaterial = _mat;
            }
            _ownMat = _mat != null;
            if (_mat != null) _mat.SetTexture("_MainTex", _rt);
        }
        bool _ownMat;

        void LateUpdate()
        {
            if (_sight == null || _sight.Lens == null || _mat == null) return;
            var pl = RagoGame.I != null ? RagoGame.I.Player : null;
            bool want = false; float dist = 1f;
            if (pl != null && _sight.onGun != null && _sight.onGun.primaryHand != null)
            {
                dist = Vector3.Distance(pl.Head.position, _sight.Lens.position);
                want = dist < 0.4f;
            }
            if (want)
            {
                if (_cam == null) Make();
                // fixed zoom: worked out for a normal eye relief (8 cm), not your head's distance this frame - that moved
                // with every step you took and the picture kept zooming in and out
                float apparent = 2f * Mathf.Atan(_lensR / 0.08f) * Mathf.Rad2Deg;
                _cam.fieldOfView = Mathf.Clamp(apparent / _mag, 0.5f, 30f);
                if (!_cam.enabled) _cam.enabled = true;   // (calling Render() by hand drew nothing under VR on some headsets)
            }
            else if (_cam != null && _cam.enabled) _cam.enabled = false;
            if (want != _live) { _live = want; if (_mat.HasProperty("_Active")) _mat.SetFloat("_Active", want ? 1f : 0f); }
        }

        void OnDestroy()
        {
            if (_rt != null) { _rt.Release(); Destroy(_rt); }
            if (_mat != null && _ownMat) Destroy(_mat);   // only the copy we made
        }
    }
}

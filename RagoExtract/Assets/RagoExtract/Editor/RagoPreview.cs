using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Rago.EditorTools
{
    /// <summary>
    /// Editor-only: renders every gun and every helmet / vest to PNG contact sheets, so their looks can be checked
    /// without the headset. Menu: Rago Extract > Render Gun + Armor Previews (saves to the project's Previews folder).
    /// It also answers a request file (Temp/rago_preview_request.txt: line 1 = output folder, line 2 = optional ids,
    /// comma separated) - it refreshes the scripts first, so a code change is picked up before the pictures are taken.
    /// </summary>
    [InitializeOnLoad]
    public static class RagoPreview
    {
        static double _next;
        static string ReqPath => Path.Combine(Directory.GetCurrentDirectory(), "Temp", "rago_preview_request.txt");

        static RagoPreview() { EditorApplication.update += Poll; }

        [MenuItem("Rago Extract/Render Gun + Armor Previews", priority = 40)]
        static void Menu()
        {
            string dir = Path.Combine(Directory.GetCurrentDirectory(), "Previews");
            string log = Render(dir, null);
            EditorUtility.RevealInFinder(dir);
            Debug.Log("Rago previews: " + log);
        }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next) return;
            _next = EditorApplication.timeSinceStartup + 1.5;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            string req = ReqPath;
            if (!File.Exists(req)) return;
            string[] lines;
            try { lines = File.ReadAllLines(req); } catch { return; }
            if (lines.Length == 0) { File.Delete(req); return; }
            string outDir = lines[0].Trim();
            string ids = lines.Length > 1 ? lines[1].Trim() : "";
            bool refreshed = lines.Length > 2 && lines[2].Trim() == "refreshed";
            if (!refreshed)
            {
                // pick up any code changes first (they recompile and reload, then this runs again)
                File.WriteAllLines(req, new[] { outDir, ids, "refreshed" });
                AssetDatabase.Refresh();
                return;
            }
            File.Delete(req);
            string result;
            try
            {
                HashSet<string> only = null;
                if (ids.Length > 0) { only = new HashSet<string>(); foreach (var s in ids.Split(',')) if (s.Trim().Length > 0) only.Add(s.Trim()); }
                result = Render(outDir, only);
            }
            catch (System.Exception e) { result = "FAILED: " + e; }
            try { Directory.CreateDirectory(outDir); File.WriteAllText(Path.Combine(outDir, "done.txt"), result); } catch { }
        }

        static bool _gripFocus;
        static int CellW = 480, CellH = 270, Cols = 3, PerSheet = 12;

        /// <summary>Renders the sheets; returns a short log (what is on which sheet, any errors).</summary>
        public static string Render(string outDir, HashSet<string> only)
        {
            Directory.CreateDirectory(outDir);
            // a short list gets big pictures, one per row, to check the detail
            // "@grip" in the list: close-ups of each gun's grip instead of the whole gun
            _gripFocus = only != null && only.Remove("@grip");
            bool big = only != null && only.Count <= 4;
            CellW = big ? 1440 : 480; CellH = big ? 640 : 270; Cols = big ? 1 : 3; PerSheet = big ? 4 : 12;
            Db.Init();
            Mats.Init();
            var log = new System.Text.StringBuilder();
            var pru = new PreviewRenderUtility();
            try
            {
                pru.camera.fieldOfView = 24f;
                pru.camera.nearClipPlane = 0.01f;
                pru.camera.farClipPlane = 30f;
                pru.camera.clearFlags = CameraClearFlags.SolidColor;
                pru.camera.backgroundColor = new Color(0.46f, 0.48f, 0.5f);
                pru.lights[0].intensity = 1.15f;
                pru.lights[0].transform.rotation = Quaternion.Euler(35f, -35f, 0f);
                pru.lights[1].intensity = 0.55f;
                pru.lights[1].transform.rotation = Quaternion.Euler(-20f, 150f, 0f);
                pru.ambientColor = new Color(0.32f, 0.33f, 0.36f);

                // guns: from their right side, and from the front-right a little above
                var guns = new List<GunDef>();
                foreach (var g in Db.Guns) if (only == null || only.Contains(g.id)) guns.Add(g);
                Sheets(pru, outDir, "guns_side", guns, g => g.id, g => BuildGun(g), new[] { new Vector3(1f, 0.05f, 0f) }, log);
                Sheets(pru, outDir, "guns_34", guns, g => g.id, g => BuildGun(g), new[] { new Vector3(0.75f, 0.45f, 0.55f) }, log);
                // armour: from the front and the back (left half / right half of each cell)
                var armor = new List<ArmorDef>();
                foreach (var a in Db.Armor) if (only == null || only.Contains(a.id)) armor.Add(a);
                Sheets(pru, outDir, "armor", armor, a => a.id, a => BuildArmor(a), new[] { new Vector3(0.45f, 0.25f, 1f), new Vector3(-0.45f, 0.25f, -1f) }, log);
                // gun attachments (muzzle devices, lights / lasers, foregrips): from the side and from the front-right
                var att = new List<AttachDef>();
                foreach (var a in Db.Attachments) if (only == null || only.Contains(a.id)) att.Add(a);
                Sheets(pru, outDir, "attach", att, a => a.id, a => { var h = new GameObject("preview_" + a.id); GunBuilder.BuildAttachment(a, h.transform); return h; }, new[] { new Vector3(1f, 0.05f, 0f), new Vector3(0.6f, 0.3f, 0.75f) }, log);
            }
            finally { pru.Cleanup(); }
            return log.ToString();
        }

        static GameObject BuildGun(GunDef g)
        {
            var holder = new GameObject("preview_" + g.id);
            var rig = GunBuilder.Build(g, holder.transform);
            // with its magazine in, the way it's carried (like an NPC's gun)
            if (rig.magwell != null && rig.magStyle != MagStyle.Speedloader && rig.magStyle != MagStyle.ShellCaddy && rig.magStyle != MagStyle.Clip) GunBuilder.BuildMag(rig.magStyle, rig.magwell, g.furniture, out _);
            return holder;
        }

        static GameObject BuildArmor(ArmorDef a)
        {
            var holder = new GameObject("preview_" + a.id);
            var mb = a.slot == ArmorSlot.Helmet ? ArmorBuilder.Helmet(a) : ArmorBuilder.Vest(a);
            mb.Build("Model", holder.transform, ArmorBuilder.Materials);
            return holder;
        }

        static void Sheets<T>(PreviewRenderUtility pru, string outDir, string name, List<T> items, System.Func<T, string> id, System.Func<T, GameObject> build, Vector3[] views, System.Text.StringBuilder log)
        {
            int sheets = (items.Count + PerSheet - 1) / PerSheet;
            for (int s = 0; s < sheets; s++)
            {
                int rows = Mathf.Min(PerSheet, items.Count - s * PerSheet);
                rows = (rows + Cols - 1) / Cols;
                var sheet = new Texture2D(CellW * Cols, CellH * rows, TextureFormat.RGB24, false);
                var fill = new Color32[sheet.width * sheet.height];
                for (int i = 0; i < fill.Length; i++) fill[i] = new Color32(40, 42, 46, 255);
                sheet.SetPixels32(fill);
                log.Append(name).Append('_').Append(s + 1).Append(".png:");
                for (int k = 0; k < PerSheet && s * PerSheet + k < items.Count; k++)
                {
                    var it = items[s * PerSheet + k];
                    log.Append(' ').Append(k + 1).Append('=').Append(id(it));
                    GameObject go = null;
                    try
                    {
                        go = build(it);
                        pru.AddSingleGO(go);
                        var b = _gripFocus && name.StartsWith("guns") ? new Bounds(new Vector3(0, -0.02f, -0.01f), Vector3.one * 0.13f) : WorldBounds(go);
                        int cw = CellW / views.Length;
                        for (int v = 0; v < views.Length; v++)
                        {
                            var tex = Shot(pru, b, views[v].normalized, cw, CellH);
                            int col = k % Cols, row = rows - 1 - k / Cols;
                            sheet.SetPixels(col * CellW + v * cw, row * CellH, cw, CellH, tex.GetPixels());
                            Object.DestroyImmediate(tex);
                        }
                    }
                    catch (System.Exception e) { log.Append("(ERROR ").Append(e.Message).Append(')'); }
                    finally { if (go != null) Object.DestroyImmediate(go); }
                }
                log.Append('\n');
                sheet.Apply();
                File.WriteAllBytes(Path.Combine(outDir, name + "_" + (s + 1) + ".png"), sheet.EncodeToPNG());
                Object.DestroyImmediate(sheet);
            }
        }

        static Bounds WorldBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.3f);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        static Texture2D Shot(PreviewRenderUtility pru, Bounds b, Vector3 dir, int w, int h)
        {
            var cam = pru.camera;
            float aspect = w / (float)h;
            float r = b.extents.magnitude;
            float vfov = cam.fieldOfView * Mathf.Deg2Rad * 0.5f;
            float hfov = Mathf.Atan(Mathf.Tan(vfov) * aspect);
            float dist = r / Mathf.Sin(Mathf.Min(vfov, hfov)) * 0.92f;
            cam.transform.position = b.center + dir * dist;
            cam.transform.rotation = Quaternion.LookRotation(-dir, Vector3.up);
            cam.aspect = aspect;
            pru.BeginStaticPreview(new Rect(0, 0, w, h));
            pru.Render(true);
            var t = pru.EndStaticPreview();
            // EndStaticPreview gives a texture sized for the screen's DPI: bring it to exactly w x h
            if (t.width != w || t.height != h)
            {
                var rt = RenderTexture.GetTemporary(w, h, 0);
                Graphics.Blit(t, rt);
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var t2 = new Texture2D(w, h, TextureFormat.RGB24, false);
                t2.ReadPixels(new Rect(0, 0, w, h), 0, 0); t2.Apply();
                RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(t);
                return t2;
            }
            return t;
        }
    }
}

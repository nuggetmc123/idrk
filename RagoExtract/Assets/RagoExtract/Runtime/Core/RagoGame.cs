using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Rago
{
    public enum Area { None, Bunker, Market, Raid, Welcome, Training }   // (3.82) Training: the training map after a wipe

    /// <summary>
    /// Rago Extract entry point. Created automatically when any scene starts, builds the player and the world,
    /// and runs the Bunker -> Market -> Raid loop.
    /// </summary>
    public class RagoGame : MonoBehaviour
    {
        public static RagoGame I;
        public PlayerRig Player;
        public Transform MapRoot;
        public MapBase Map;
        public Area Area;
        public bool SafeZone;
        public RaidResult LastResult;
        bool _travelling; float _travelStart;
        public static bool Travelling => I != null && I._travelling;
        static bool _soundsReady;
        public bool ElevatorArrival;   // set by a lift: the next arrival starts inside the destination lift

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I != null) return;
            new GameObject("RagoGame").AddComponent<RagoGame>();
        }

        /// <summary>Reset statics so Play works even with "Enter Play Mode Options" (no domain reload) turned on.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            I = null;
            Item.All.Clear(); Slot.Active.Clear(); Elevator.All.Clear(); Backpack.AllBags.Clear();
            Kiosk.AnyQueued = false;
        }

        void Awake()
        {
            if (I != null && I != this) { Destroy(gameObject); return; }
            I = this;
            DontDestroyOnLoad(gameObject);
            Application.runInBackground = true;   // the Quest menu / a lost focus doesn't stop the game (and its connection) ticking
            try { Boot2(); }
            catch (System.Exception e) { Debug.LogError("[Rago Extract] startup failed - please send this error:\n" + e); }
        }

        /// <summary>
        /// In VR the headset paces the frames: don't force a frame rate (a mismatch with the display = judder), and run
        /// physics at the display's refresh rate so hands and held guns move in step with every rendered frame.
        /// Quest (Android) also gets lighter shadows so it holds its frame rate on the big maps.
        /// </summary>
        void ConfigureFramePacing()
        {
            if (!XRInputs.VR) return;
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            float hz = 72f;
            try
            {
                var subs = new List<UnityEngine.XR.XRDisplaySubsystem>();
                SubsystemManager.GetSubsystems(subs);
                foreach (var d in subs) if (d.running && d.TryGetDisplayRefreshRate(out float r) && r > 1f) { hz = r; break; }
            }
            catch { }
            Time.fixedDeltaTime = 1f / Mathf.Clamp(hz, 60f, 120f);
            Time.maximumDeltaTime = 1f / 20f;   // after a slow frame, never run a pile of catch-up physics steps (that snowballs into stutter)
            if (Application.platform == RuntimePlatform.Android)
            {
                QualitySettings.shadows = ShadowQuality.HardOnly;
                QualitySettings.shadowResolution = ShadowResolution.Low;
                QualitySettings.shadowDistance = 25f;
                QualitySettings.pixelLightCount = 1;
            }
            Debug.Log("[Rago Extract] VR at " + hz + " Hz");
        }

        void Boot2()
        {
            DisableSceneCameras();
            Application.targetFrameRate = 90;
            QualitySettings.vSyncCount = 0;
            QualitySettings.shadowDistance = 35f;
            QualitySettings.shadowCascades = 1;
            QualitySettings.pixelLightCount = 3;
            QualitySettings.antiAliasing = 4;
            QualitySettings.lodBias = 1.5f;
            ConfigureFramePacing();   // after the defaults, so the lighter Quest settings aren't overwritten
            if (!XRInputs.VR) Time.fixedDeltaTime = 1f / 72f;
            Physics.defaultSolverIterations = 10;
            Physics.defaultSolverVelocityIterations = 4;
            Layers.Init();
            Db.Init();
            Mats.Init();
            // first launch on a headset compiles every shader the first time it's drawn, which shows up as hitches and
            // lag once you're in: do it all now, during startup (cached afterwards), plus the leaf textures
            try { Mats.Foliage("_warm", Mats.LeafCard, Color.white); Shader.WarmupAllShaders(); }
            catch (System.Exception e) { Debug.LogWarning("[Rago Extract] shader warm-up skipped: " + e.Message); }
            var prof = Profile.LoadOrCreate();
            // (no "SEASON" pop-up after a wipe any more: the account is just fresh)
            MetaPlatform.Init();   // Quest store: ownership check, then age group and owned DLC
            if (Application.platform != RuntimePlatform.Android) AgeGate.Check();   // (on the headset these follow the ownership check)
            try { if (Application.platform != RuntimePlatform.Android) Dlc.Restore(); } catch (System.Exception e) { Debug.LogWarning("[Rago] restore purchases: " + e.Message); }   // paid packs come back after a reinstall
            bool leftRaid = prof.inRaid;
            if (leftRaid) RaidManager.LoseRaidGear(prof);   // the game was closed mid-raid: like dying, everything you took in is gone
            if (prof.aimVersion < 1) { prof.gripPitch = 0f; prof.aimVersion = 1; prof.Save(); }   // the old tweak would now double the aim correction
            Hand.GripPitch = prof.gripPitch;
            PlayerRig.SmoothTurn = prof.smoothTurn;
            PlayerRig.SnapAngle = prof.snapAngle;
            PlayerRig.TurnOff = prof.turnOff;
            Sfx.MasterVolume = prof.volume; Sfx.Effects = prof.volEffects; Sfx.Ambience = prof.volAmbience; Sfx.Voices = prof.volVoice; Sfx.ApplyVolumes();
            Player = PlayerRig.Create();
            NetGame.Ensure();
            Player.Gear.LoadLoadout(prof.loadout);
            Player.Gear.Ammo = prof.stashAmmo; // in the hub you shoot from your stash ammo
            Player.Gear.ApAmmo = prof.stashAp; Player.Gear.IncAmmo = prof.stashInc;
            if (NetHub.Backend != null) NetHub.Backend.Init(ok => { if (ok && NetHub.Voice != null) NetHub.Voice.Init(prof.DisplayName, null); });
            Vitals.OnLocalDeath = OnLocalDeath;
            // first launch: the welcome screen, where you pick your (permanent) callsign
            GoTo(prof.nameSet ? Area.Bunker : Area.Welcome);
            if (leftRaid) LastResult = new RaidResult { extracted = false, map = "Raid", killer = "You left the raid - everything you took in was lost", kills = 0, time = 0 };
        }

        public const string PreviewName = "Rago World (editor preview)";

        /// <summary>
        /// Deletes the editor's preview copy of the world. It is marked "don't save", so after entering Play it no longer
        /// counts as part of the scene - it has to be found by name, otherwise it lingers (you'd see bunker signs in the Market).
        /// </summary>
        public static void RemoveEditorPreview()
        {
            foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>())
                if (go != null && go.transform.parent == null && go.name == PreviewName) Destroy(go);
        }

        void DisableSceneCameras()
        {
            // the editor's imported world preview is replaced by the real, generated world when the game runs
            RemoveEditorPreview();
            foreach (var c in Resources.FindObjectsOfTypeAll<Camera>())
                if (c != null && c.gameObject.scene.IsValid() && c.transform.root.GetComponent<PlayerRig>() == null) c.gameObject.SetActive(false);
            foreach (var l in Resources.FindObjectsOfTypeAll<AudioListener>())
                if (l != null && l.gameObject.scene.IsValid() && l.transform.root.GetComponent<PlayerRig>() == null) l.enabled = false;
            foreach (var l in Resources.FindObjectsOfTypeAll<Light>())
                if (l != null && l.gameObject.scene.IsValid() && l.type == LightType.Directional && l.transform.root != transform) l.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------------------------------ travel
        /// <summary>Leave the hub WITHOUT saving what's lying in it (after a moderation wipe).</summary>
        public static bool SkipHubSave;
        /// <summary>(3.58) The raid's spawn points in farthest-apart order: the first picked by the seed, each next one as far
        /// as possible from all the ones before it. The same on every machine, so group 0, 1, 2... never share a spot.</summary>
        static List<int> SpreadSpawns(List<Pose> spots, int seed)
        {
            var order = new List<int> { (int)((uint)seed % (uint)spots.Count) };
            while (order.Count < spots.Count)
            {
                int best = -1; float bd = -1f;
                for (int i = 0; i < spots.Count; i++)
                {
                    if (order.Contains(i)) continue;
                    float d = float.MaxValue;
                    foreach (int j in order) d = Mathf.Min(d, (spots[i].position - spots[j].position).sqrMagnitude);
                    if (d > bd) { bd = d; best = i; }
                }
                order.Add(best);
            }
            return order;
        }

        /// <summary>(3.84) A second (third...) group on the same spawn spot: clear, level ground beside it instead of the same
        /// spot. Every game picks the same one (same map, same order), and each lap skips the places earlier laps took.</summary>
        static Vector3 BesideSpawn(Pose spot, int lap)
        {
            Physics.SyncTransforms();   // the map was just built
            Vector3 right = spot.rotation * Vector3.right, fwd = spot.rotation * Vector3.forward;
            var tries = new[] { new Vector2(6, 0), new Vector2(-6, 0), new Vector2(11, 0), new Vector2(-11, 0), new Vector2(6, -6), new Vector2(-6, -6),
                                new Vector2(0, -8), new Vector2(6, 6), new Vector2(-6, 6), new Vector2(0, 9), new Vector2(15, 0), new Vector2(-15, 0) };
            var taken = new List<int>();
            Vector3 got = spot.position + right * (3f * lap);   // nothing clear anywhere: at least not the same spot
            for (int l = 1; l <= lap; l++)
            {
                int pick = -1;
                for (int i = 0; i < tries.Length && pick < 0; i++)
                {
                    if (taken.Contains(i)) continue;
                    Vector3 p = spot.position + right * tries[i].x + fwd * tries[i].y;
                    if (!Physics.Raycast(p + Vector3.up * 4f, Vector3.down, out var hit, 10f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (Mathf.Abs(hit.point.y - spot.position.y) > 2.5f || hit.normal.y < 0.8f) continue;   // a roof, a cliff, a steep slope
                    Vector3 feet = hit.point + Vector3.up * 0.1f;
                    if (Physics.CheckCapsule(feet + Vector3.up * 0.5f, feet + Vector3.up * 1.6f, 0.35f, ~0, QueryTriggerInteraction.Ignore)) continue;   // a wall, a car, a tree
                    pick = i; got = feet;
                }
                if (pick < 0) { got = spot.position + right * (3f * lap); break; }
                taken.Add(pick);
            }
            return got;
        }

        public void GoTo(Area a) { if (a == Area.Market && Locked()) return; if (!_travelling) StartCoroutine(Safe(Travel(a, null))); }
        public void StartRaid(RaidStart rs) { if (rs != null && !rs.reconnect) NetGame.Pve = rs.online && rs.pve && RaidChoice.PveOn(rs.map); if (!_travelling) StartCoroutine(Safe(Travel(Area.Raid, rs))); else StartCoroutine(RaidAfterTravel(rs)); }

        // (3.58) an old version the server no longer takes. (3.76) It isn't locked any more: you play OFFLINE (your bunker and
        // solo raids with AI) and are told you're on an outdated version - only the online parts (the Market, other players)
        // need the update. The server refuses the connection, so the raid queue is the offline one by itself.
        static string OutdatedText => "OUTDATED VERSION\n<size=34>You're on an outdated version (" + PatchNotes.All[0].version + ")" + (Rago.RelayBackend.NeedVersion.Length > 0 ? " - the latest is " + Rago.RelayBackend.NeedVersion + " or newer" : "") + ".\nYou're playing OFFLINE: your bunker and solo raids with AI work.\nUpdate Rago Extract to play online.</size>";
        bool Locked()
        {
            if (!Rago.RelayBackend.Outdated) return false;
            Player?.Hud?.Center(OutdatedText, 8f);
            Player?.Toast("OUTDATED VERSION - offline only, update to play online");
            Sfx.UI(Synth.UiError(), 0.4f);
            return true;
        }
        float _lockNagT;
        /// <summary>The server just said this version is too old.</summary>
        public void OutdatedLock()
        {
            Player?.Hud?.Center(OutdatedText, 10f);
            if (Area == Area.Market && !_travelling) StartCoroutine(Safe(Travel(Area.Bunker, null)));
        }
        // a raid start that comes in during another loading screen (the lift, a party member's queue) used to be dropped:
        // you stayed put with "JOINING RAID" stuck in the corner. Now it waits for that load and then goes.
        IEnumerator RaidAfterTravel(RaidStart rs)
        {
            float t = 0f;
            while (_travelling && t < 30f) { t += Time.unscaledDeltaTime; yield return null; }
            if (!_travelling && Area != Area.Raid) StartCoroutine(Safe(Travel(Area.Raid, rs)));
            else Player?.Hud?.Queue("");
        }

        /// <summary>The map's spawn points, farthest-apart first, starting from one picked by the seed (same on every machine).</summary>
        static List<Pose> SpawnOrder(List<Pose> spots, int seed)
        {
            var left = new List<Pose>(spots);
            var order = new List<Pose>();
            if (left.Count == 0) return order;
            int first = Mathf.Abs(seed) % left.Count;
            order.Add(left[first]); left.RemoveAt(first);
            while (left.Count > 0)
            {
                int best = 0; float bestD = -1f;
                for (int i = 0; i < left.Count; i++)
                {
                    float d = float.MaxValue;
                    foreach (var o in order) d = Mathf.Min(d, (o.position - left[i].position).sqrMagnitude);
                    if (d > bestD) { bestD = d; best = i; }
                }
                order.Add(left[best]); left.RemoveAt(best);
            }
            return order;
        }
        Vector3? _rejoinPos; float _rejoinYaw;
        /// <summary>Back into the raid you dropped out of (RECONNECT on the raid terminal).</summary>
        public void Rejoin()
        {
            var info = RaidReconnect.Info;
            if (info == null || _travelling) return;
            _rejoinPos = info.pos; _rejoinYaw = info.yaw;
            var rs = new RaidStart { map = info.rs.map, seed = info.rs.seed, spawnIndex = info.rs.spawnIndex, players = info.rs.players, online = true, partySlot = info.rs.partySlot, night = info.rs.night, reconnect = true };
            StartRaid(rs);
        }

        /// <summary>Runs a travel step by step; if any step throws, the screen fades back in instead of staying black.</summary>
        IEnumerator Safe(IEnumerator inner)
        {
            while (true)
            {
                object cur;
                try { if (!inner.MoveNext()) yield break; cur = inner.Current; }
                catch (System.Exception e)
                {
                    Debug.LogError("[Rago Extract] loading failed: " + e);
                    RecoverFromLoading("Loading hit an error: " + e.GetType().Name + " - " + e.Message);
                    yield break;
                }
                if (_travelling == false && _recovered) yield break;   // the watchdog already gave up on this load
                yield return cur;
            }
        }

        bool _recovered;

        /// <summary>Never leave the player on a black screen: unfreeze, fade back in and say what happened.</summary>
        void RecoverFromLoading(string why)
        {
            _travelling = false; _recovered = true;
            if (Player == null) return;
            Player.Frozen = false;
            Player.Hud.Center("", 0.01f);
            Player.Hud.Queue("");
            Player.Hud.FadeTo(0f);
            Player.Toast(why);
        }

        void Update()
        {
            if (Profile.SaveWasTampered && Player != null && !_travelling && Area == Area.Bunker && Time.unscaledTime > 6f)
            {
                Profile.SaveWasTampered = false;
                Player.Hud?.Center("SAVE FILE CHECK\n<size=34>Your save had been edited by hand, so the edited parts were undone.\nSaves are protected now - edited saves don't load.</size>", 10f);
            }
            if (Rago.RelayBackend.Outdated && Area == Area.Bunker && !_travelling && Time.unscaledTime > _lockNagT) { _lockNagT = Time.unscaledTime + 300f; Player?.Hud?.Center(OutdatedText, 10f); }
            // watchdog: dead for 15 seconds and nothing has taken you home - go home now
            if (Player != null && Player.Dead && !_travelling)
            {
                if (_deadSince < 0f) _deadSince = Time.unscaledTime;
                else if (Time.unscaledTime - _deadSince > 15f) { Debug.LogError("[Rago Extract] still dead after 15 s - respawning in the bunker"); _deadSince = Time.unscaledTime; StartCoroutine(Respawn(Profile.Current != null && Area == Area.Raid ? Profile.Current.loadout : null)); }
            }
            // watchdog: no load may keep the screen black for more than a minute
            if (_travelling && Time.unscaledTime - _travelStart > 60f) { Debug.LogError("[Rago Extract] loading took over 60 s - fading back in"); RecoverFromLoading("Loading took too long"); }
            // the bunker saves itself every 20 s, so quitting the app (or the headset killing it) never loses your stash
            if (!_travelling && Area == Area.Bunker && Time.unscaledTime > _autosaveT) { _autosaveT = Time.unscaledTime + 20f; AutosaveBunker(); }
        }

        float _autosaveT;
        /// <summary>Snapshot the bunker (racks, shelves, the paint booth, anything lying around) without moving anything.</summary>
        void AutosaveBunker()
        {
            var prof = Profile.Current;
            var bunker = Map as BunkerMap;
            if (prof == null || bunker == null || Player == null || Player.Gear == null || MapRoot == null) return;
            try
            {
                prof.stash = bunker.SaveStash();
                prof.bunkerFloor = bunker.SaveFloor(MapRoot);
                var lo = Player.Gear.SaveLoadout(); lo.ammo = null; prof.loadout = lo;
                prof.Save();
            }
            catch (System.Exception e) { Debug.LogWarning("[Rago Extract] autosave failed: " + e.Message); }
        }

        IEnumerator Travel(Area to, RaidStart rs)
        {
            _travelling = true; _recovered = false; _travelStart = Time.unscaledTime;
            // (3.77) no callsign (never picked, or the server said someone else already has it): the ID terminal first
            if (to == Area.Bunker && Profile.Current != null && !Profile.Current.nameSet) to = Area.Welcome;
            // (3.82) wiped (by a moderator or a new season): the training map first, then the bunker. Your callsign stays.
            else if (to == Area.Bunker && Profile.Current != null && Profile.Current.needsTraining) to = Area.Training;
            // a recording that was following the camera around (handed to someone / taken off) ends with the raid
            if (CreatorCamRecorder.Active && Player != null && Player.Gear != null && !Player.Gear.CamWorn) CreatorCamRecorder.Stop(Player);
            RemoveEditorPreview();
            ConfigureFramePacing();   // the headset may have come up after boot
            GameMenu.Close();
            Player.Hud.FadeTo(1f);
            Player.Frozen = true;
            float t = 0;
            while (!Player.Hud.FadeDone && t < 1.5f) { t += Time.deltaTime; yield return null; }
            Player.Hud.Center("LOADING\n<size=40>" + (to == Area.Raid ? Maps.Name(rs.map) : to == Area.Welcome ? "Rago Extract" : to == Area.Training ? "Training" : to.ToString()) + "</size>", 60f);
            yield return null;
            // first load: make the sounds you'll hear all the time now (footsteps, impacts...) rather than mid-game
            if (!_soundsReady) { _soundsReady = true; try { Synth.Prewarm(); } catch (System.Exception e) { Debug.LogWarning("[Rago Extract] sound warm-up: " + e.Message); } yield return null; }
            // leave the old area
            var from = Area;
            if ((from == Area.Bunker || from == Area.Market) && !SkipHubSave) SaveHubState();
            SkipHubSave = false;
            if (from == Area.Market && to != Area.Market) { NetGame.I.End(); if (to != Area.Raid || rs == null || !rs.online) NetHub.Backend?.Leave(); }
            if (from == Area.Raid) { NetGame.I.End(); NetHub.Backend?.Leave(); }
            Kiosk.AnyQueued = false;
            NightVision.Reset(Player); if (Player != null && Player.Gear != null) Player.Gear.NvgOn = false;   // goggles up when you leave
            if (MapRoot != null) { Fx.ClearMapEffects(); Destroy(MapRoot.gameObject); }
            yield return null;
            // free the old area's meshes, colliders, textures and materials: they're built in code, and destroying the
            // objects left all of that in memory - every trip between the bunker, the Market and a raid added more until
            // the headset ran out and closed the game ("random" crashes after a few raids)
            var unload = Resources.UnloadUnusedAssets();
            float unloadStart = Time.realtimeSinceStartup;
            while (!unload.isDone && Time.realtimeSinceStartup - unloadStart < 10f) yield return null;
            System.GC.Collect();
            // build the new one
            MapRoot = new GameObject("World").transform;
            Area = to;
            string id = to == Area.Bunker ? "bunker" : to == Area.Market ? "market" : to == Area.Welcome ? "welcome" : to == Area.Training ? TrainingMap.MapId : rs.map;
            int seed = to == Area.Raid ? rs.seed : 1234;
            float buildT = Time.realtimeSinceStartup;
            Map = Maps.Create(id, MapRoot, seed);
            if (to == Area.Raid) { Physics.SyncTransforms(); try { GolfCart.SpawnFor(Map); } catch (System.Exception e) { Debug.LogWarning("[Rago] carts: " + e.Message); } }   // a golf cart by every spawn
            if (Festive.On) { Physics.SyncTransforms(); Festive.Decorate(Map); }   // Christmas trees
            Debug.Log("[Rago] built " + id + " in " + (Time.realtimeSinceStartup - buildT).ToString("0.0") + " s");
            SafeZone = Map.Safe;
            // raids: the world is merged into big 100 m chunks, so a per-pixel lamp would redraw a whole chunk. Lamps are
            // cheap vertex lights there, and on Quest the sun casts no shadows in raids (hubs keep both).
            if (to == Area.Raid) foreach (var l in MapRoot.GetComponentsInChildren<Light>(true)) if (l.type != LightType.Directional) l.renderMode = LightRenderMode.ForceVertex;
            // bunker / Market: every room lamp is a full (pixel) light. With Quest's one-pixel-light limit each wall and
            // object picked its own "most important" lamp, the pick changed as you turned your head (lights out of view
            // are dropped), and patches of wall and floor kept snapping dark and bright. Lamps only reach a few metres
            // in these small rooms, so it's a handful of lights per surface. (Flickering lamps stay cheap vertex lights.)
            if (to != Area.Raid)
                foreach (var l in MapRoot.GetComponentsInChildren<Light>(true))
                    if (l.type != LightType.Directional && l.GetComponent<Flicker>() == null)
                        l.renderMode = to == Area.Market ? (l.name == MarketMap.KeyLight ? LightRenderMode.ForcePixel : LightRenderMode.ForceVertex)   // (3.76) the Market: 2 key lights only (it had ~18 pixel lights - the lag)
                            : l.range >= 4f && l.intensity >= 0.6f ? LightRenderMode.ForcePixel : LightRenderMode.ForceVertex;   // small accent lights stay cheap
            QualitySettings.pixelLightCount = to == Area.Raid ? (Application.platform == RuntimePlatform.Android ? 1 : 3) : 4;
            if (Application.platform == RuntimePlatform.Android) QualitySettings.shadows = to == Area.Raid ? ShadowQuality.Disable : ShadowQuality.HardOnly;
            if (Player.Cam != null)
            {
                // raids: you can see the whole 1 km map - no draw-distance cut-off, and only a light haze instead of
                // thick fog (the far corner of the map is still about two-thirds visible)
                float far = 900f;
                if (to == Area.Raid && Map.KeepFog) far = 220f;   // indoors: its own murky air
                else if (to == Area.Raid)
                {
                    far = 2600f;   // the giant maps: see right across
                    if (RenderSettings.fog) RenderSettings.fogDensity = Mathf.Min(RenderSettings.fogDensity, 0.00045f);
                    // this raid's weather and time of day (night if picked; rain / fog by chance - the same for everyone)
                    Weather.Apply(Map, rs != null ? rs.seed : Random.Range(1, 99999), rs != null && rs.night);
                    if (Weather.Fog) far = 420f;          // you can't see past the fog anyway: don't draw it
                    else if (Weather.Night) far = 1200f;
                }
                else Weather.Clear();
                Player.Cam.farClipPlane = far;
                var cull = new float[32];
                if (Layers.Items > 0) cull[Layers.Items] = 70f;   // small loose items vanish past 70 m
                // (3.63) EVERYONE SEES THE SAME WORLD: the graphics setting used to decide how far grass, bushes, trees and
                // hills were drawn (Low: bushes gone past 70 m, trees past 320 m, hills past 800 m, plus a haze) - so players
                // on different settings saw different things, and you could be hiding in a bush someone else couldn't see.
                // Now those are the same for all; the setting changes only sharpness and shadows.
                int ql = Profile.Current != null ? Mathf.Clamp(Profile.Current.quality, 0, 2) : 1;
                cull[WorldBuilder.GroundCoverLayer] = 150f;
                cull[WorldBuilder.TreeLayer] = 0f;   // 0 = as far as the camera sees
                Player.Cam.farClipPlane = far;
                try { if (UnityEngine.XR.XRSettings.enabled) UnityEngine.XR.XRSettings.eyeTextureResolutionScale = ql == 0 ? 0.8f : ql == 1 ? 1f : 1.2f; } catch { }   // Low: a softer picture, faster
                if (to == Area.Raid) QualitySettings.shadows = ql == 0 || Application.platform == RuntimePlatform.Android ? ShadowQuality.Disable : ShadowQuality.HardOnly;
                Player.Cam.layerCullDistances = cull;
                Player.Cam.layerCullSpherical = true;
            }
            if (to == Area.Bunker) Sfx.SetAmbience(null, 0f);   // the bunker is quiet: no music, no hum or static
            else Sfx.SetAmbience(Synth.Ambience(Map.Ambience), to == Area.Welcome ? 0.06f : 0.12f);   // quiet background air / wind
            yield return null;
            if (to == Area.Raid)
            {
                yield return Map.BakeNavMeshAsync();
                RaidManager.Begin(this, Map, rs);
            }
            else
            {
                Player.Vitals.ResetFull();
                Player.Hud.RaidTimer = "";
                if (to == Area.Training || from == Area.Training)
                {
                    // (3.82) into / out of the training map: you carry exactly your saved kit (after a wipe, the starter kit),
                    // and nothing picked up there comes out. Fresh ammo arrays first: emptying your hands zeroes them, and in
                    // the bunker they ARE your stash ammo
                    int n = Profile.Current.stashAmmo.Length;
                    Player.Gear.Ammo = new int[n]; Player.Gear.ApAmmo = new int[n]; Player.Gear.IncAmmo = new int[n];
                    try { Player.Gear.LoadLoadout(Profile.Current.loadout); } catch (System.Exception e) { Debug.LogError("[Rago Extract] training kit: " + e); }
                }
                if (to == Area.Training)
                {
                    // training ammo: shooting here never uses up your own
                    int n = Profile.Current.stashAmmo.Length;
                    var tr = new int[n];
                    for (int i = 0; i < n; i++) tr[i] = Mathf.Max(120, Profile.Current.stashAmmo[i]);
                    Player.Gear.Ammo = tr; Player.Gear.ApAmmo = new int[n]; Player.Gear.IncAmmo = new int[n];
                }
                else
                {
                    Player.Gear.Ammo = Profile.Current.stashAmmo;
                    Player.Gear.ApAmmo = Profile.Current.stashAp; Player.Gear.IncAmmo = Profile.Current.stashInc;
                }
            }
            foreach (var sl in new[] { Player.Gear.Primary, Player.Gear.Secondary, Player.Gear.Pistol })
                if (sl.item is Gun pg) { Synth.Gunshot(pg.g); Synth.GunshotDistant(pg.g); }
            Synth.MagIn(); Synth.MagOut(); Synth.SlideForward(); Synth.SlideBack();
            // each player in a raid gets a different spawn spot; the raid seed shuffles which one
            // groups get spawn points in farthest-apart order (from a starting point picked by the raid seed): the 2nd group
            // as far as possible from the 1st, the 3rd as far as possible from both, ...
            var spots = Map.PlayerSpawns;
            var spawn = spots.Count > 0 ? spots[(int)(((long)(rs != null ? rs.spawnIndex : Random.Range(0, 99999)) + Mathf.Abs(rs != null ? rs.seed : 0)) % spots.Count)] : new Pose(Vector3.up * 0.1f, Quaternion.identity);
            if (rs != null && rs.spawnIndex >= RaidStart.GroupSpawn && spots.Count > 0)
            {
                int gi = rs.spawnIndex - RaidStart.GroupSpawn;
                spawn = spots[SpreadSpawns(spots, rs.seed)[gi % spots.Count]];   // (3.58) every group its own spot
                // (3.84) more groups than spots (16 players on a 10-spot map, 8 on Underground's 6): the extra groups used to get
                // the very same spot as an earlier one - inside each other. Now they get clear ground a few metres to one side
                if (gi >= spots.Count) spawn.position = BesideSpawn(spawn, gi / spots.Count);
            }
            // party members share a spawn spot: stand them side by side
            if (rs != null && rs.partySlot > 0)
            {
                int k = rs.partySlot;
                var side = spawn.rotation * Vector3.right * ((k % 2 == 1 ? 1 : -1) * ((k + 1) / 2) * 1.1f);
                spawn.position += side;
            }
            Player.Teleport(spawn.position, spawn.rotation.eulerAngles.y);
            if (to == Area.Raid && rs != null && rs.reconnect && _rejoinPos.HasValue) { Player.Teleport(_rejoinPos.Value + Vector3.up * 0.1f, _rejoinYaw); _rejoinPos = null; }
            if (ElevatorArrival)
            {
                ElevatorArrival = false;
                Elevator lift = null;
                foreach (var el in Elevator.All) if (el != null && el.transform.IsChildOf(MapRoot)) { lift = el; break; }
                // a little to one side or the other, so players arriving together don't land inside each other
                if (lift != null && to != Area.Raid) { var off = Random.insideUnitCircle * 0.9f; Player.Teleport(lift.ArrivePosition + new Vector3(off.x, 0, off.y), lift.ArriveYaw); lift.Arrive(); }
            }
            // back in your bunker: rejoin your party (it pauses while you're in the Market or a raid), or listen for invites
            if (to == Area.Bunker && NetHub.Online) NetHub.Backend.RejoinParty();
            if (to == Area.Market && NetHub.Online)
            {
                Player.Toast("Connecting to the Market...");
                NetHub.Backend.JoinMarket(ok =>
                {
                    if (ok) { NetGame.I.Begin(false); Player.Toast("Market online - " + (NetHub.Backend.Peers.Count + 1) + " operators here"); }
                    else Player.Toast("Market offline (could not connect)");
                });
            }
            if (to == Area.Bunker && LastResult != null) { ResultsBoard.Show(MapRoot, LastResult); LastResult = null; }
            // still black: look all the way round once so every shader the new area uses is compiled now, not as
            // stutters when you first turn your head; then wait for the frame rate to settle before fading in
            float spawnYaw = Player.LastTeleportYaw; Vector3 spawnPos = Player.LastTeleportPos;
            for (int k = 1; k <= 4; k++) { Player.Teleport(spawnPos, spawnYaw + k * 90f); yield return null; yield return null; }   // the last turn (360) puts you back facing the right way
            System.GC.Collect();
            yield return null;
            float budget = XRInputs.VR ? 1.6f / Mathf.Max(60f, 1f / Mathf.Max(0.001f, Time.fixedDeltaTime)) : 1f / 30f;
            int smooth = 0; float waited = 0;
            while (smooth < 20 && waited < 4f) { waited += Time.unscaledDeltaTime; smooth = Time.unscaledDeltaTime < budget ? smooth + 1 : 0; yield return null; }
            if (to != Area.Raid) Player.Hud.Center("", 0.01f);
            Player.Hud.Queue("");
            Player.Frozen = false;
            Player.Hud.FadeTo(0f);
            _travelling = false;
        }

        /// <summary>Save stash + loadout while in the bunker / market. leaving = we're about to tear the area down (or quit):
        /// in the Market that sends everything left out home; in the bunker nothing is ever moved - things on the floor
        /// are saved where they lie (only a loose mag is turned back into rounds, when you leave).</summary>
        public void SaveHubState() => SaveHubState(true);
        public void SaveHubState(bool leaving)
        {
            var prof = Profile.Current;
            if (prof == null || Player == null || Player.Gear == null) return; // the game didn't finish starting: nothing to save
            var bunker = Map as BunkerMap;
            var market = Map as MarketMap;
            var loose = new List<ItemData>();
            if (bunker != null)
            {
                // racks, shelves, med cabinet and the paint booth's clamp; then everything lying around, where it lies
                prof.stash = bunker.SaveStash();
                if (leaving && MapRoot != null)
                    foreach (var it in new List<Item>(Item.All))
                        if (it is Magazine lm && !it.Gone && lm.inGun == null && !it.Held && it.slot == null && it.transform.parent == null)
                        { (lm.ammoType == AmmoType.AP ? prof.stashAp : lm.ammoType == AmmoType.Incendiary ? prof.stashInc : prof.stashAmmo)[(int)lm.cal] += lm.rounds; Item.Discard(it); }   // a loose mag: its rounds go back to the reserve
                if (MapRoot != null) prof.bunkerFloor = bunker.SaveFloor(MapRoot);
            }
            else if (leaving)
            {
                if (market != null) { foreach (var s in market.Stalls) s.SweepToStash(loose); if (market.Foreman != null) market.Foreman.SweepToStash(loose); if (TradeTable.I != null) TradeTable.I.SweepToStash(loose); foreach (var sc in FindObjectsOfType<ShopScreen>()) sc.SweepToStash(loose); Shops.LeaveMarket(); }
                foreach (var ss in new List<SellStation>(SellStation.All)) if (ss != null) ss.SweepToStash(loose);   // unsold loot left in an Exchange bin
                // anything else lying around (not the Market floor - see below) goes back to the stash (swept items are already Gone: never saved twice)
                if (MapRoot != null)
                    foreach (var it in new List<Item>(Item.All))
                    {
                        if (it == null || it.Gone) continue;
                        // (3.56) the Market floor: what you drop there stays there (for anyone to pick up) - it used to be swept
                        // back into your stash when you left. Things on stalls, the trade table and the sell bins still come home.
                        if (market != null && !it.Held && it.slot == null && it.MountedOn == null && (it.transform.parent == null || it.transform.IsChildOf(MapRoot))) continue;
                        if (it is Magazine lm && lm.inGun == null && !it.Held && it.slot == null && it.transform.parent == null) { (lm.ammoType == AmmoType.AP ? prof.stashAp : lm.ammoType == AmmoType.Incendiary ? prof.stashInc : prof.stashAmmo)[(int)lm.cal] += lm.rounds; Item.Discard(it); continue; }
                        if (it.Held || it.slot != null || it is Magazine) continue;
                        if (it is SightItem si && si.onGun != null) continue;
                        if (it is AttachItem ai && ai.onGun != null) continue;
                        if (it is CamItem ci && ci.onGun != null) continue;
                        if (!it.transform.IsChildOf(MapRoot) && it.transform.parent != null) continue;
                        // shared drops: something another player dropped isn't yours to take home; your own drop goes home
                        // and vanishes for everyone else too (or it could be picked up again: a duplicate)
                        if (it.netId != 0 && NetGame.I != null && market != null)
                        {
                            if (!NetGame.I.MyDrop(it.netId)) { it.netId = 0; Item.Discard(it); continue; }   // theirs: it stays for them
                            if (NetGame.Live) NetGame.I.OnItemTaken(it);
                        }
                        loose.Add(it.Save());
                        Item.Discard(it);
                    }
            }
            prof.stash.AddRange(loose);
            if (loose.Count > 0 && bunker == null) Player.Toast(loose.Count + " item(s) sent to your stash");
            prof.loadout = Player.Gear.SaveLoadout();
            prof.loadout.ammo = null;
            // (3.60) a mag in your hand as you leave (for a raid): its rounds go back to your ammo - they used to vanish (the
            // saved loadout keeps guns, not loose mags), so you went into the raid short of the rounds you'd just loaded
            if (leaving)
                foreach (var hand in new[] { Player.HandL, Player.HandR })
                    if (hand != null && !hand.HeldAsSecondary && hand.Held is Magazine hm)
                    {
                        var arr = hm.ammoType == AmmoType.AP ? prof.stashAp : hm.ammoType == AmmoType.Incendiary ? prof.stashInc : prof.stashAmmo;
                        if ((int)hm.cal < arr.Length) arr[(int)hm.cal] += hm.rounds;
                        hand.ForceRelease(); Item.Discard(hm);
                    }
            prof.Save();
        }

        System.Collections.IEnumerator SeasonMessage()
        {
            float t = 0f;
            while ((Player == null || _travelling) && t < 60f) { t += Time.unscaledDeltaTime; yield return null; }
            yield return new WaitForSecondsRealtime(2f);
            Player?.Hud.Center("SEASON " + Profile.Season + "\n<size=40>New season - every account has been reset.\nEveryone starts fresh with $6,000 and the starter kit. Gun skins were reset too - the Beta Tester skin stays, and DLC packs you paid for come back.</size>", 8f);
        }

        void OnLocalDeath(int killer)
        {
            _deadSince = Time.unscaledTime;
            bool handled = false;
            // in a raid that's still going: the raid handles it (drops your gear, shows who got you, back to the bunker)
            try { if (Area == Area.Raid && RaidManager.I != null && !RaidManager.I.Done) { RaidManager.I.Died(killer); handled = true; } }
            catch (System.Exception e) { Debug.LogError("[Rago Extract] death in raid: " + e); }
            // anywhere else - or dying just as a raid finished (extracting, the clock running out, the nuke) - straight home
            if (!handled) StartCoroutine(HubRespawn());
        }

        IEnumerator HubRespawn()
        {
            yield return new WaitForSeconds(3f);
            yield return Respawn(null);
        }

        /// <summary>Back on your feet in your bunker - whatever goes wrong on the way (each step guarded, and it waits for any
        /// load already under way), so a death can never leave you stuck.</summary>
        public IEnumerator Respawn(Loadout l)
        {
            float wait = 0f;
            while (_travelling && wait < 70f) { wait += Time.unscaledDeltaTime; yield return null; }
            try { Player.Revive(); } catch (System.Exception e) { Debug.LogError("[Rago Extract] revive: " + e); }
            try { Player.Vitals.ResetFull(); } catch (System.Exception e) { Debug.LogError("[Rago Extract] reset vitals: " + e); }
            if (l != null) try { Player.Gear.LoadLoadout(l); } catch (System.Exception e) { Debug.LogError("[Rago Extract] loadout after death: " + e); }
            _deadSince = -1f;
            _travelling = false;   // (a stuck load can't block the way home)
            GoTo(Area.Bunker);
        }
        float _deadSince = -1f;

        void OnApplicationPause(bool paused) { if (paused && (Area == Area.Bunker || Area == Area.Market)) SaveHubState(Area == Area.Market); }   // the bunker: just a snapshot (you might come back to it)
        void OnApplicationQuit() { if (Area == Area.Bunker || Area == Area.Market) SaveHubState(); }
    }

    public class RaidResult
    {
        public bool extracted, lost;   // lost = the connection to the raid dropped
        public string map, exit, killer, weapon;
        public int value, kills;
        public List<string> killNames = new List<string>();   // everyone you killed, in order
        public float time;
    }

    /// <summary>Raid timer, spawning NPCs, extraction and death handling.</summary>
    public class RaidManager : MonoBehaviour
    {
        public static RaidManager I;
        public float TimeLeft = 40 * 60f;   // the maps are huge now
        public bool Done;
        RagoGame _g;
        MapBase _map;
        RaidStart _rs;
        float _start;
        public float Elapsed => Time.time - _start;
        int _startValue;
        string _startHelmet, _startVest;   // the armour you wore in

        public static void Begin(RagoGame g, MapBase map, RaidStart rs)
        {
            var go = new GameObject("RaidManager");
            go.transform.SetParent(map.transform, false);
            I = go.AddComponent<RaidManager>();
            I._g = g; I._map = map; I._rs = rs; I._start = Time.time;
            var back = rs.reconnect ? RaidReconnect.Info : null;
            if (back != null) { I.TimeLeft = back.timeLeft; I._start = Time.time - back.elapsed; }
            var prof = Profile.Current;
            if (back == null) prof.raids++;
            prof.inRaid = true;   // quitting the game before you extract or die = you lose what you took in
            RaidReconnect.Clear();
            // pack ammo from the stash for the guns you brought
            prof.loadout = g.Player.Gear.SaveLoadout();
            prof.loadout.ammo = new int[prof.stashAmmo.Length];
            prof.PackAmmoForLoadout();
            g.Player.Gear.Ammo = (int[])prof.loadout.ammo.Clone();
            // AP / incendiary rounds you've found all come with you (and are lost if you die)
            g.Player.Gear.ApAmmo = (int[])prof.stashAp.Clone(); g.Player.Gear.IncAmmo = (int[])prof.stashInc.Clone();
            System.Array.Clear(prof.stashAp, 0, prof.stashAp.Length); System.Array.Clear(prof.stashInc, 0, prof.stashInc.Length);
            I._startHelmet = prof.loadout.helmet; I._startVest = prof.loadout.vest;
            prof.Save();
            g.Player.Vitals.ResetFull();
            I._startValue = Value(g.Player.Gear);
            bool online = rs.online && NetGame.I != null && NetHub.Backend != null && NetHub.Backend.InSession;
            if (online) NetGame.I.Begin(true);
            // every extract opens 5-10 minutes into the raid (from the raid seed, so it's the same for everyone)
            var er = new Rng(rs.seed * 7 + 13);
            foreach (var ex in map.Extracts) if (ex != null) ex.OpensAt = er.Range(300f, 600f);
            FieldMap.Create(map, map.DisplayName);   // photographed now, while the screen is still black
            // a random air drop in 15% of raids (not the Underground): same time, place and boss for everyone (raid seed)
            AirDrop.ResetCount();
            var ar = new Rng(rs.seed * 31 + 5);
            if (map.Id != "underground" && ar.Chance(AirDrop.RandomChance) && AirDrop.PickSpot(map, ar, out var dz))
            {
                float when = ar.Range(150f, 480f) - (back != null ? back.elapsed : 0f), hd = ar.Range(0f, 360f);
                if (when > 0f) I.StartCoroutine(I.DropLater(when, dz, hd));
            }
            var dir = NpcDirector.Create(map.transform);
            dir.SpawnSquads(map.NpcSpawns, rs.seed, false, map.PlayerSpawns, map.NpcSafeRadius, map.MaxRaiders);
            string wx = Weather.Describe();
            if (back != null) { g.Player.Hud.Center("RECONNECTED\n<size=40>" + map.DisplayName + " - " + Mathf.FloorToInt(back.timeLeft / 60f) + " min left</size>", 5f); return; }
            g.Player.Hud.Center(map.DisplayName.ToUpper() + (wx.Length > 0 ? "  -  " + wx : "") + "\n<size=40>" + (rs.players > 1 ? rs.players + " operators deployed" : "Solo deployment") + " - find an extract</size>" + WhoIsHere(online), 8f);
        }

        /// <summary>The callsigns of everyone in this raid (so you can tell straight away whether your friends are in it).</summary>
        static string WhoIsHere(bool online)
        {
            if (!online || NetHub.Backend == null) return "";
            var names = NetHub.Backend.SessionPlayers;
            if (names == null || names.Count == 0) return "";
            return "\n<size=34>in this raid with you: " + string.Join(", ", names) + "</size>";
        }

        System.Collections.IEnumerator DropLater(float after, Vector3 zone, float heading)
        {
            yield return new WaitForSeconds(after);
            if (!Done) AirDrop.Call(zone, heading, true, false, 1400);
        }

        static int Value(Gear gear) { int v = 0; foreach (var d in gear.AllCarried()) v += Backpack.DataValue(d); return v; }

        void OnDestroy() { if (I == this) I = null; }

        void Update()
        {
            if (Done) return;
            TimeLeft -= Time.deltaTime;
            int m = Mathf.FloorToInt(Mathf.Max(0, TimeLeft) / 60f), s = Mathf.FloorToInt(Mathf.Max(0, TimeLeft) % 60f);
            _g.Player.Hud.RaidTimer = m.ToString("00") + ":" + s.ToString("00");
            if (TimeLeft <= 0) { _g.Player.Vitals.Kill("Missing in action - raid time expired"); }
        }

        public void Extract(string exit)
        {
            if (Done) return;
            Done = true;
            RaidReconnect.Clear(); NetHub.Backend?.ForgetRaid();
            var prof = Profile.Current;
            prof.inRaid = false;
            prof.extracts++;
            BunkerJobs.RaidFinished(prof);
            var gear = _g.Player.Gear;
            prof.loadout = gear.SaveLoadout();
            // ammo you carried comes back to the stash
            var heldRounds = gear.HeldMagRounds();   // a mag in your hand (its rounds used to sneak into your reserve on every save - a dupe)
            for (int i = 0; i < prof.stashAmmo.Length; i++) { prof.stashAmmo[i] += gear.Ammo[i] + (i < heldRounds.Length ? heldRounds[i] : 0); prof.stashAp[i] += gear.ApAmmo[i]; prof.stashInc[i] += gear.IncAmmo[i]; }
            prof.loadout.ammo = null;
            int lootXp = Mathf.Clamp((Value(gear) - _startValue) / 100, 0, 500);   // $100 of loot brought out = 1 XP, up to 500
            Levels.Award(Levels.ExtractXp + lootXp, "extracted");   // kills already paid out as they happened
            TraderQuests.Report(TraderQuests.Obj.Extract, _map != null ? _map.Id : "");   // (3.76) trader quest lines
            prof.Save();
            Sfx.UI(Synth.Extracted(), 0.7f);
            _g.LastResult = new RaidResult { extracted = true, map = _map.DisplayName, exit = exit, value = Value(gear) - _startValue, kills = NpcDirector.I != null ? NpcDirector.I.Kills : 0, killNames = NpcDirector.I != null ? new List<string>(NpcDirector.I.KillNames) : new List<string>(), time = Time.time - _start };
            _g.GoTo(Area.Bunker);
        }

        /// <summary>The connection to the raid dropped: back to your bunker with everything you're carrying. For 5 minutes
        /// the raid terminal offers RECONNECT, which puts you back where you were with the same raid clock.</summary>
        public void Disconnected()
        {
            if (Done) return;
            Done = true;
            var prof = Profile.Current;
            var gear = _g.Player.Gear;
            var p = _g.Player.transform.position;
            RaidReconnect.Info = new RaidReconnect { rs = _rs, pos = p, yaw = _g.Player.Cam != null ? _g.Player.Cam.transform.eulerAngles.y : 0f, timeLeft = TimeLeft, elapsed = Elapsed, at = Time.realtimeSinceStartup };
            prof.inRaid = false;
            prof.loadout = gear.SaveLoadout();
            var heldRounds = gear.HeldMagRounds();   // a mag in your hand (its rounds used to sneak into your reserve on every save - a dupe)
            for (int i = 0; i < prof.stashAmmo.Length; i++) { prof.stashAmmo[i] += gear.Ammo[i] + (i < heldRounds.Length ? heldRounds[i] : 0); prof.stashAp[i] += gear.ApAmmo[i]; prof.stashInc[i] += gear.IncAmmo[i]; }
            prof.loadout.ammo = null;
            prof.Save();
            _g.LastResult = new RaidResult { lost = true, exit = NetHub.Backend != null ? NetHub.Backend.Status : null, map = _map.DisplayName, kills = NpcDirector.I != null ? NpcDirector.I.Kills : 0, killNames = NpcDirector.I != null ? new List<string>(NpcDirector.I.KillNames) : new List<string>(), time = Time.time - _start };
            _g.Player.Hud.Center("CONNECTION LOST\n<size=40>Returning to your bunker - you keep your gear.\nPress RECONNECT on the raid terminal to get back in.</size>", 5f);
            StartCoroutine(LostToBunker());
        }

        IEnumerator LostToBunker()
        {
            yield return new WaitForSeconds(3f);
            _g.GoTo(Area.Bunker);
        }

        /// <summary>Leaving a raid without extracting: the same as dying - what you carried in is gone, you start again
        /// with a day pack (and a free pistol and basic armour if you're broke).</summary>
        public static void LoseRaidGear(Profile prof)
        {
            prof.inRaid = false;
            prof.deaths++;
            prof.loadout = new Loadout { hasPack = true, packId = "pack_day" };   // raid armour is lost too
            bool hasGun = prof.stash.Exists(d => Db.Get<GunDef>(d.id) != null);
            if (!hasGun) prof.loadout.pistol = new ItemData("p9");
            if (prof.stashAmmo[(int)Caliber.C9mm] < 34) prof.stashAmmo[(int)Caliber.C9mm] = 34;
            prof.Save();
            Debug.Log("[Rago] the game was closed mid-raid: raid gear lost");
        }

        public void Died(int killer)
        {
            if (Done) return;
            Done = true;
            try { DiedInner(killer); } catch (System.Exception e) { Debug.LogError("[Rago Extract] raid death: " + e); }
            StartCoroutine(BackToBunker());
        }

        void DiedInner(int killer)
        {
            RaidReconnect.Clear(); NetHub.Backend?.ForgetRaid();
            var prof = Profile.Current;
            prof.inRaid = false;
            prof.deaths++;
            BunkerJobs.RaidFinished(prof);
            var gear = _g.Player.Gear;
            var carried = gear.AllCarried();
            // (3.76) your loose ammo: most of it drops in an AMMO PACK on your body (it shows what's inside when grabbed),
            // and you keep the rest (AmmoPackItem.KeepShare) - it goes back to your stash
            var ammoPack = AmmoPackItem.TakeFrom(gear);
            if (ammoPack != null) carried.Add(ammoPack);
            // (3.76) killed by another PLAYER: your dog tag drops too - your name, who killed you and with what (moderators',
            // admins' and content creators' tags look different)
            if (killer > 0 && killer < 1000)
            {
                DeathCause(killer, out string tagBy, out string tagWith);
                carried.Add(DogTagItem.Make(RelayBackend.ShownName, tagBy, tagWith, DogTagItem.MyStyle(), _map != null ? _map.DisplayName : ""));   // (3.80) undercover: the disguise's name
            }
            int kept = 0;
            for (int i = 0; i < prof.stashAmmo.Length && i < gear.Ammo.Length; i++)
            {
                prof.stashAmmo[i] += gear.Ammo[i]; prof.stashAp[i] += gear.ApAmmo[i]; prof.stashInc[i] += gear.IncAmmo[i];
                kept += gear.Ammo[i] + gear.ApAmmo[i] + gear.IncAmmo[i];
            }
            // drop everything you carried as lootable items around your body
            var pos = _g.Player.Body.Rig.chest.position;
            NetGame.I?.LocalDied(pos, carried);
            if (!NetGame.Live)
                foreach (var d in carried) ItemFactory.Spawn(d, pos + Vector3.up * 0.4f + Random.insideUnitSphere * 0.4f, Random.rotation);
            gear.ClearAll();
            // everything you took in is lost, armour included (it drops on your body for whoever finds it)
            prof.loadout = new Loadout { hasPack = true, packId = "pack_day" };
            bool hasGun = prof.stash.Exists(d => Db.Get<GunDef>(d.id) != null);
            if (!hasGun) prof.loadout.pistol = new ItemData("p9");
            if (prof.stashAmmo[(int)Caliber.C9mm] < 34) prof.stashAmmo[(int)Caliber.C9mm] = 34;
            prof.Save();
            DeathCause(killer, out string by, out string with);
            _g.LastResult = new RaidResult { extracted = false, map = _map.DisplayName, killer = by, weapon = with, kills = NpcDirector.I != null ? NpcDirector.I.Kills : 0, killNames = NpcDirector.I != null ? new List<string>(NpcDirector.I.KillNames) : new List<string>(), time = Time.time - _start };
            _g.Player.Hud.Center("DIED IN ACTION\n<size=40>" + (with != null ? "Killed by " + by + " - " + with : by) + "</size>"
                + (kept > 0 ? "\n<size=30>You kept " + kept + " rounds of your ammo</size>" : ""), 6f);
        }

        /// <summary>Who or what killed you, and with what: "Scav" / "The Courier" / a player's callsign, and the gun's name.</summary>
        static void DeathCause(int killer, out string by, out string with)
        {
            var h = Vitals.LastKillHit;
            with = null;
            if (killer < 0) { by = Vitals.LastDeathReason ?? "Died"; return; }
            var def = !string.IsNullOrEmpty(h.gunId) ? Db.Get(h.gunId) : null;
            if (killer >= 1000)
            {
                var npc = NpcDirector.I != null ? NpcDirector.I.Get(killer - 1000) : null;
                by = npc == null ? "Scav" : npc.IsBoss ? npc.BossName : (npc.Heavy ? "Heavy Scav " : "Scav ") + (npc.DisplayName ?? "");   // with the name on their chest
                if (def == null && npc != null) def = npc.Weapon;
            }
            else if (killer > 0)
            {
                RemotePlayer rp = null;
                if (NetGame.I != null) NetGame.I.Remotes.TryGetValue((ulong)(killer - 1), out rp);
                by = rp != null && !string.IsNullOrEmpty(rp.DisplayName) ? rp.DisplayName : "another operator";
            }
            else by = "yourself";
            if (def != null) with = def.name + (h.part == BodyPart.Head ? " (headshot)" : "");
            else if (h.gunId == "fist") with = "bare fists" + (h.part == BodyPart.Head ? " (to the head)" : "");
            else if (h.gunId == "cart") with = "a golf cart (run over)";
        }

        IEnumerator BackToBunker()
        {
            yield return new WaitForSeconds(6f);
            yield return _g.Respawn(Profile.Current != null ? Profile.Current.loadout : null);
        }
    }

    /// <summary>Where you were when your connection to a raid dropped, so RECONNECT can put you back.</summary>
    public class RaidReconnect
    {
        public static RaidReconnect Info;
        public RaidStart rs; public Vector3 pos; public float yaw, timeLeft, elapsed, at;
        public static bool Valid => Info != null && Time.realtimeSinceStartup - Info.at < 300f && Info.timeLeft > 30f;
        public static void Clear() { Info = null; }
    }

    /// <summary>Post-raid summary board in the bunker.</summary>
    public static class ResultsBoard
    {
        public static void Show(Transform parent, RaidResult r)
        {
            var root = new GameObject("Results").transform;
            root.SetParent(parent, false);
            root.position = new Vector3(0, 1.6f, 1.2f);
            var p = UI.Panel(root, "Panel", Vector3.zero, Quaternion.identity, new Vector2(1.7f, 0.95f));
            UI.Text(p, r.lost ? "CONNECTION LOST" : r.extracted ? "EXTRACTED" : "DIED IN ACTION", new Vector3(0, 0.38f, 0), 0.075f, r.lost ? new Color(1f, 0.8f, 0.3f) : r.extracted ? new Color(0.4f, 1f, 0.5f) : new Color(1f, 0.3f, 0.25f), TextAnchor.MiddleCenter, FontStyle.Bold);
            // left: the raid - where, how it ended (who killed you and with what), loot, time
            string clock = Mathf.FloorToInt(r.time / 60) + "m " + Mathf.FloorToInt(r.time % 60) + "s";
            string left = r.lost ? r.map + "\n" + (r.exit ?? "") + "\nYou kept everything you were carrying.\nRECONNECT on the raid terminal (5 min)"
                : r.map + "\n\n" + (r.extracted ? "Exit:  " + r.exit + "\nLoot gained:  $" + r.value.ToString("N0") : "Your gear was lost") + "\nTime:  " + clock;
            UI.Text(p, left, new Vector3(-0.8f, 0.24f, 0), 0.03f, Color.white, TextAnchor.UpperLeft);
            if (!r.extracted && !r.lost)
            {
                UI.Text(p, "KILLED BY", new Vector3(-0.8f, -0.06f, 0), 0.03f, new Color(1f, 0.45f, 0.4f), TextAnchor.UpperLeft, FontStyle.Bold);
                UI.Text(p, (r.killer ?? "unknown") + (r.weapon != null ? "\nwith " + r.weapon : ""), new Vector3(-0.8f, -0.12f, 0), 0.034f, Color.white, TextAnchor.UpperLeft, FontStyle.Bold);
            }
            // right: everyone you killed
            var names = r.killNames ?? new List<string>();
            int shown = Mathf.Min(names.Count, 11);
            UI.Text(p, "YOU KILLED  (" + Mathf.Max(r.kills, names.Count) + ")", new Vector3(0.05f, 0.24f, 0), 0.03f, new Color(0.5f, 1f, 0.55f), TextAnchor.UpperLeft, FontStyle.Bold);
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < shown; i++) sb.Append(i + 1).Append(".  ").Append(names[i]).Append('\n');
            if (names.Count > shown) sb.Append("... and ").Append(names.Count - shown).Append(" more");
            if (names.Count == 0) sb.Append("nobody this time");
            UI.Text(p, sb.ToString(), new Vector3(0.05f, 0.18f, 0), 0.027f, Color.white, TextAnchor.UpperLeft);
            UI.Button(p, "OK", new Vector3(0, -0.38f, 0), new Vector2(0.3f, 0.1f), () => Object.Destroy(root.gameObject));
        }
    }
}

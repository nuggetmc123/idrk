using UnityEngine;

namespace Rago
{
    /// <summary>
    /// The Meta Quest platform (store) connection: started once at boot with the App ID in Resources/Rago/meta_app_id.txt.
    /// - Ownership check (a store requirement): a copy of the game the player doesn't own shows a message and closes.
    /// - Then DLC purchases (MetaPayments) and the age group (AgeGate) use it.
    /// Only active when the Meta XR Platform SDK package (com.meta.xr.sdk.platform) is installed - the RAGO_META_IAP
    /// define is set automatically by the assembly's version defines - and only on the headset (Android).
    /// </summary>
    public class MetaPlatform : MonoBehaviour
    {
        public static bool Ready { get; private set; }
        static bool _started;
        static MetaPlatform _i;

        public static string AppId
        {
            get { var t = Resources.Load<TextAsset>("Rago/meta_app_id"); return t != null ? t.text.Trim() : null; }
        }

        static int _tries;
        static string _lastError;
        static bool _coreUp;          // (3.78) the Meta platform started (the store check's token needs it)
        static string _coreError;

        /// <summary>(3.78) The STORE CHECK: ask the headset for Meta's signed attestation token for this one-time code from
        /// the game server. done(token, error): token "" = couldn't get one (error says why). The game itself never judges
        /// the answer - only the server can (with Meta), so a modded copy can't fake a pass.</summary>
        public static void IntegrityToken(string nonce, System.Action<string, string> done)
        {
#if RAGO_META_IAP
            if (Application.platform != RuntimePlatform.Android) { done("", "not a Quest (" + Application.platform + ")"); return; }
            if (_i == null) { done("", "Meta platform not started"); return; }
            _i.StartCoroutine(_i.GetToken(nonce, done));
#else
            done("", "this build has no Meta platform");
#endif
        }

#if RAGO_META_IAP
        System.Collections.IEnumerator GetToken(string nonce, System.Action<string, string> done)
        {
            // the platform can still be starting (the server asks as soon as we connect): wait for it a little
            float t = 0f;
            while (!_coreUp && _coreError == null && t < 25f) { t += Time.unscaledDeltaTime; yield return null; }
            if (!_coreUp) { done("", "Meta platform didn't start: " + (_coreError ?? "timed out")); yield break; }
            // one retry after a short wait: the token service can be slow to wake up
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                bool finished = false; string tok = "", err = "";
                try
                {
                    Oculus.Platform.DeviceApplicationIntegrity.GetIntegrityToken(nonce).OnComplete(msg =>
                    {
                        if (msg == null) err = "no answer";
                        else if (msg.IsError) err = msg.GetError()?.Message ?? "error";
                        else tok = msg.Data ?? "";
                        finished = true;
                    });
                }
                catch (System.Exception e) { err = e.Message; finished = true; }
                float w = 0f;
                while (!finished && w < 20f) { w += Time.unscaledDeltaTime; yield return null; }
                if (!finished) err = "timed out";
                if (tok.Length > 0) { done(tok, ""); yield break; }
                if (attempt == 2) { if (err.Length > 160) err = err.Substring(0, 160); done("", err); yield break; }
                yield return new WaitForSecondsRealtime(3f);
            }
        }
#endif

        /// <summary>What the store check is using, to find out why it fails: the App ID, the package, the version and who
        /// installed this copy (the Meta store, or a cable / file manager).</summary>
        public static string Diagnostics()
        {
            string inst = "?";
            try { inst = Application.installerName; } catch { }
            string from = string.IsNullOrEmpty(inst) ? "a cable / adb (not the store)" : inst.Contains("oculus") || inst.Contains("horizon") || inst.Contains("meta") ? "the Meta store (" + inst + ")" : inst;
            return "App ID " + (AppId ?? "none") + "\nPackage " + Application.identifier + "  v" + Application.version + "\nInstalled by " + from;
        }

        public static void Init()
        {
            if (_started) return;
            _started = true;
#if RAGO_META_IAP
            if (Application.platform != RuntimePlatform.Android) return;
            try
            {
                var go = new GameObject("MetaPlatform"); DontDestroyOnLoad(go); _i = go.AddComponent<MetaPlatform>();
                var id = AppId;
                if (string.IsNullOrEmpty(id)) { Debug.LogWarning("[Rago] no Meta App ID (Resources/Rago/meta_app_id.txt)"); return; }
                Oculus.Platform.Core.AsyncInitialize(id).OnComplete(init =>
                {
                    if (init == null || init.IsError) { _coreError = init?.GetError()?.Message ?? "?"; Debug.LogWarning("[Rago] Meta platform didn't start: " + _coreError + " - playing on without store features"); return; }
                    Debug.Log("[Rago] Meta platform started");
                    _coreUp = true;
                    CheckOwned();
                    FetchAccount();
                });
            }
            catch (System.Exception e) { Debug.LogWarning("[Rago] Meta platform: " + e); }
#endif
        }

        /// <summary>(3.84) A one-way code of the player's Meta account ID ("" until Meta answers, or off the headset). The game
        /// server uses it only so a ban stays on the account when the game is reinstalled; the ID itself never leaves the
        /// headset. Never saved on the device.</summary>
        public static string AccountCode { get; private set; } = "";

#if RAGO_META_IAP
        static void FetchAccount()
        {
            try
            {
                Oculus.Platform.Users.GetLoggedInUser().OnComplete(msg =>
                {
                    if (msg == null || msg.IsError || msg.Data == null || msg.Data.ID == 0) { Debug.LogWarning("[Rago] Meta account: " + (msg?.GetError()?.Message ?? "no answer")); return; }
                    using (var sha = System.Security.Cryptography.SHA256.Create())
                        AccountCode = System.BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes("rago-meta:" + msg.Data.ID))).Replace("-", "").Substring(0, 32).ToLowerInvariant();
                });
            }
            catch (System.Exception e) { Debug.LogWarning("[Rago] Meta account: " + e.Message); }
        }

        /// <summary>The store's ownership check. A failed answer is asked again (it can be a slow network or the store
        /// still waking up); only after several failures in a row is the copy treated as not owned.</summary>
        static void CheckOwned()
        {
            try
            {
                Oculus.Platform.Entitlements.IsUserEntitledToApplication().OnComplete(msg =>
                {
                    if (msg != null && !msg.IsError)
                    {
                        Ready = true;
                        Debug.Log("[Rago] Meta ownership check: ok");
                        try { AgeGate.Check(); } catch (System.Exception e) { Debug.LogWarning("[Rago] age group: " + e.Message); }
                        try { Dlc.Restore(); } catch (System.Exception e) { Debug.LogWarning("[Rago] restore purchases: " + e.Message); }
                        return;
                    }
                    _tries++;
                    _lastError = msg?.GetError()?.Message;
                    if (_lastError != null && _lastError.Length > 160) _lastError = _lastError.Substring(0, 160) + "...";
                    Debug.LogWarning("[Rago] Meta ownership check failed (" + _tries + "/4): " + (msg?.GetError()?.Message ?? "?"));
                    if (_tries < 4) { if (_i != null) _i.Invoke(nameof(Retry), 5f); return; }
                    if (_i != null) _i.StartCoroutine(_i.NotOwned());
                });
            }
            catch (System.Exception e) { Debug.LogWarning("[Rago] ownership check: " + e); }
        }
        void Retry() => CheckOwned();
#endif

        /// <summary>
        /// Close the game when the store says this copy isn't owned. OFF while the game is being tested: friends playing a
        /// copy installed straight from the APK (not through a Meta release channel) fail the check, and closing the game
        /// on them 30 seconds in looked like a crash / being kicked from the server. Turn it on (true) for the build you
        /// submit to the store, if Meta's review asks for it (VRC.Quest.Security.1).
        /// </summary>
        public const bool EnforceOwnership = false;

        System.Collections.IEnumerator NotOwned()
        {
            float t = 0f;
            while ((RagoGame.I == null || RagoGame.I.Player == null) && t < 30f) { t += Time.unscaledDeltaTime; yield return null; }
            var pl = RagoGame.I != null ? RagoGame.I.Player : null;
            if (!EnforceOwnership)
            {
                // testing: just say so (once) and carry on - DLC purchases need a store copy, everything else works
                Debug.LogWarning("[Rago] not a Meta store copy - playing on (ownership not enforced)");
                if (pl != null) pl.Toast("This copy isn't from the Meta store - DLC purchases are off, everything else works");
                if (pl != null) pl.Hud.Center("STORE CHECK FAILED\n<size=30>" + Diagnostics() + "\n" + (_lastError ?? "") + "</size>", 20f);
                yield break;
            }
            // store builds: give the player time to read it (so it isn't mistaken for a crash), then close as the store requires
            if (pl != null) pl.Hud.Center("RAGO EXTRACT\n<size=40>Couldn't confirm this copy with the Meta store.\nCheck you're signed in and online, then start the game again.</size>", 15f);
            yield return new WaitForSecondsRealtime(15f);
            Application.Quit();
        }
    }
}

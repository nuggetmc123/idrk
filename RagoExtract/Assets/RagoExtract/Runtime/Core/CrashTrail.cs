using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Rago
{
    /// <summary>
    /// (3.76) Finding out why the game closed by itself. A crash (or the headset killing the app for using too much memory)
    /// can't be logged when it happens, so while the game runs this keeps a small "last seen" file up to date every few
    /// seconds: where you were (bunker / Market / which raid, how long in), the frame rate, memory, and the last warnings
    /// and errors. If the game didn't close properly last time, the next start shows it under menu > SETTINGS
    /// ("Recent errors") as LAST SESSION CLOSED UNEXPECTEDLY ..., and keeps it in rago_crash.txt - so it can be sent in.
    /// </summary>
    public class CrashTrail : MonoBehaviour
    {
        const string OpenKey = "rago_session_open";
        static string TrailPath => Path.Combine(Application.persistentDataPath, "rago_lastsession.txt");
        static string CrashPath => Path.Combine(Application.persistentDataPath, "rago_crash.txt");
        static readonly Queue<string> _recentLog = new Queue<string>();
        static CrashTrail _i;
        float _writeT;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_i != null || Application.isEditor) return;
            // the last run never closed properly: what was it doing?
            try
            {
                if (PlayerPrefs.GetInt(OpenKey, 0) == 1 && File.Exists(TrailPath))
                {
                    string trail = File.ReadAllText(TrailPath);
                    File.AppendAllText(CrashPath, "=== " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " the last session closed unexpectedly ===\n" + trail + "\n");
                    string first = trail.Split('\n')[0];
                    ErrorLog.Recent.Add("LAST SESSION CLOSED UNEXPECTEDLY - " + first);
                    Debug.LogWarning("[Rago] the last session closed unexpectedly:\n" + trail);
                }
            }
            catch { }
            var go = new GameObject("RagoCrashTrail");
            DontDestroyOnLoad(go);
            _i = go.AddComponent<CrashTrail>();
            Application.logMessageReceivedThreaded += OnLog;
            Mark(true);
        }

        static void Mark(bool open) { try { PlayerPrefs.SetInt(OpenKey, open ? 1 : 0); PlayerPrefs.Save(); } catch { } }

        static void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Log) return;
            string first = (msg ?? "").Split('\n')[0];
            if (first.Length > 140) first = first.Substring(0, 140);
            lock (_recentLog) { _recentLog.Enqueue(type + ": " + first); while (_recentLog.Count > 12) _recentLog.Dequeue(); }
        }

        void Update()
        {
            if ((_writeT -= Time.unscaledDeltaTime) > 0f) return;
            _writeT = 4f;
            try { File.WriteAllText(TrailPath, Describe()); } catch { }
        }

        static string Describe()
        {
            var sb = new StringBuilder();
            var g = RagoGame.I;
            string where = g == null ? "starting up" : g.Area == Area.Raid ? "in a raid on " + (g.Map != null ? g.Map.DisplayName : "?") + (RagoGame.Travelling ? " (loading)" : "")
                : g.Area.ToString().ToLower() + (RagoGame.Travelling ? " (loading)" : "");
            long mem = 0; try { mem = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024); } catch { }
            long mono = System.GC.GetTotalMemory(false) / (1024 * 1024);
            sb.Append(where).Append(", ").Append(Mathf.RoundToInt(Time.realtimeSinceStartup / 60f)).Append(" min after start, ")
              .Append(Mathf.RoundToInt(Perf.Fps)).Append(" fps (worst ").Append(Mathf.RoundToInt(Perf.WorstMs)).Append(" ms), memory ").Append(mem).Append(" MB (+")
              .Append(mono).Append(" MB scripts), version ").Append(Application.version).Append('\n');
            sb.Append("players here: ").Append(NetGame.I != null ? NetGame.I.Remotes.Count : 0).Append(", air drops/radios this raid: ").Append(Object.FindObjectsByType<AirDrop>(FindObjectsSortMode.None).Length).Append('\n');
            lock (_recentLog) foreach (var l in _recentLog) sb.Append("  ").Append(l).Append('\n');
            return sb.ToString();
        }

        // closing properly (or put to sleep - the headset may close a sleeping app quietly, that's not a crash)
        void OnApplicationPause(bool paused) => Mark(!paused);
        void OnApplicationFocus(bool focus) { if (focus) Mark(true); }
        void OnApplicationQuit() => Mark(false);
    }
}

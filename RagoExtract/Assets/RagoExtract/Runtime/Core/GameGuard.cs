using UnityEngine;

namespace Rago
{
    /// <summary>
    /// (3.76) The game's own cheat checks. On their own these can be switched off by someone who changes the game, so they
    /// only REPORT to the server (RelayBackend.ReportCheat -> the owner panel's ANTI-CHEAT list); the real protection is the
    /// server checking every save (RagoServer/AntiCheat.cs). Checks:
    ///  - SPEED HACK: game time running faster than the real clock (Cheat Engine / GameGuardian "speed").
    ///  - MODIFIED GAME: Unity says the installed game was changed after it was built.
    ///  - GOD MODE: your health above its maximum (memory editing).
    ///  - MONEY JUMP: money going up by a huge amount in a second (memory editing).
    /// </summary>
    public class GameGuard : MonoBehaviour
    {
        // (the APK signature check and incoming-hit checks are in AntiCheat.cs)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Application.isEditor) return;
            var go = new GameObject("RagoGuard") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<GameGuard>();
        }

        double _realT0, _gameT0;
        System.DateTime _wall0;
        int _fastStreak, _hpStreak;
        long _lastMoney = -1;
        float _nextT;
        bool _toldModified, _toldSpeed, _toldHp, _toldMoney;

        void Start()
        {
            _realT0 = System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
            _gameT0 = Time.realtimeSinceStartupAsDouble;
            _wall0 = System.DateTime.UtcNow;
            _nextT = Time.unscaledTime + 30f;
        }

        void Update()
        {
            try { CheckMoney(); } catch { }   // (3.83) reported again: memory editing to give yourself money
            if (Time.unscaledTime < _nextT) return;
            _nextT = Time.unscaledTime + 10f;
            try { CheckModified(); CheckSpeed(); CheckHealth(); } catch { }
        }

        void CheckModified()
        {
            if (_toldModified) return;
            if (Application.genuineCheckAvailable && !Application.genuine) { _toldModified = true; Report("modified game", "the installed game was changed after it was built"); }
            else if (AntiCheat.Tampered) { _toldModified = true; Report("modified game", AntiCheat.Why); }
        }

        void CheckSpeed()
        {
            double real = System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency, game = Time.realtimeSinceStartupAsDouble;
            var wall = System.DateTime.UtcNow;
            double dReal = real - _realT0, dGame = game - _gameT0, dWall = (wall - _wall0).TotalSeconds;
            _realT0 = real; _gameT0 = game; _wall0 = wall;
            if (dReal < 5 || dWall < 5 || dWall > 60) return;   // a pause, sleep or clock change: skip this window
            double ratio = dGame / System.Math.Min(dReal, dWall);
            if (ratio > 1.2) _fastStreak++; else _fastStreak = 0;
            if (_fastStreak >= 3 && !_toldSpeed) { _toldSpeed = true; Report("speed hack", "game time running x" + ratio.ToString("0.00")); }
        }

        void CheckHealth()
        {
            var b = RagoGame.I != null && RagoGame.I.Player != null ? RagoGame.I.Player.Vitals : null;
            if (b == null) return;
            // the tester tools are only for the server's test accounts and moderators: switched on by anyone else = cheating
            bool allowed = Spectator.IsTestAccount;   // (3.81) moderators no longer have god mode / invisibility (the spawn menu is given out separately)
            if (!allowed && (b.God || Tester.Invisible))
            {
                Report(b.God ? "god mode" : "invisible to AI", "tester tool switched on without being a test account or moderator");
                b.God = false; Tester.Invisible = false;
            }
            if (b.Health > b.MaxHealth + 1f || b.MaxHealth > 150f) _hpStreak++; else _hpStreak = 0;
            if (_hpStreak >= 3 && !_toldHp) { _toldHp = true; Report("god mode", "health " + b.Health.ToString("0") + "/" + b.MaxHealth.ToString("0")); }
        }

        float _moneyT;
        void CheckMoney()
        {
            var p = Profile.Current; if (p == null) { _lastMoney = -1; return; }
            if (Time.unscaledTime < _moneyT) return;
            _moneyT = Time.unscaledTime + 1f;
            long m = p.Money;
            if (_lastMoney >= 0 && m - _lastMoney > 5000000) Report("money jump", "+" + (m - _lastMoney) + " in a second");
            _lastMoney = m;
            if (Profile.MoneyEdited && !_toldMoney) { _toldMoney = true; Report("money edited", "the scrambled money in memory was changed from outside the game"); }
        }

        static void Report(string what, string detail)
        {
            Debug.LogWarning("[Rago] guard: " + what + " - " + detail);
            RelayBackend.ReportCheat(what, detail);
        }
    }
}

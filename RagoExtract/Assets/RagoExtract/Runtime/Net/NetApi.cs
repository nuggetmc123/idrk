using System;
using System.Collections.Generic;
using UnityEngine;

namespace Rago
{
    public struct QueueStatus
    {
        public int players, max, target;
        public float elapsed, maxWait;
        public string text;
        public int countdown;   // (3.76) 5..1: the raid is about to start (2+ players are in); 0 = still searching
    }

    public class RaidStart
    {
        public string map;
        public int seed;
        public int spawnIndex;
        /// <summary>(3.58) spawnIndex at or above this: the group's number in the raid (each gets a different spawn point).</summary>
        public const int GroupSpawn = 1000000;
        public int players;
        public bool online;
        public int partySlot;   // 0 = first of your party at that spawn spot, 1 = next to them, ...
        public bool night;      // a night raid (picked on the raid terminal)
        public bool reconnect;  // getting back into a raid you dropped out of: same place, same clock
        public bool pve;        // (3.76) a PvE raid: players can't hurt each other
    }

    /// <summary>
    /// Matchmaking rules for raids: up to 16 players per raid. (3.76) As soon as 2 players are in the queue (together or
    /// one after the other) a 5-second countdown starts and the raid launches; anyone else who joins in those seconds
    /// comes too. On your own, the queue waits up to 30 seconds and then puts you in.
    /// </summary>
    public static class QueueRules
    {
        public const int Min = 4, Target = 12, Max = 16;   // bigger maps, bigger raids
        public const float MaxWait = 30f;      // (3.76) was 1 minute: "make it so players don't wait 1 minute ... wait 30 seconds"
        public const float TargetGrace = 5f;   // once 8+ are in, wait a few seconds for stragglers
        public const int AutoStartPlayers = 2; // (3.76) 2 players in the queue: start the countdown
        public const float Countdown = 15f;    // (3.76) 2+ in: count down from 15 - and back to 15 each time someone else joins
        public const float FullCountdown = 5f; // ... until the lobby is full: then from 5 to START
        /// <summary>How long the countdown runs with this many players in.</summary>
        public static float CountdownFor(int players, string map) => players >= MaxFor(map) ? FullCountdown : Countdown;

        /// <summary>(3.76) Is the queue ready to count down? 2+ players, and the whole party is in.</summary>
        public static bool CountdownReady(int players, int partySize = 1) => players >= Mathf.Max(AutoStartPlayers, partySize);

        // per map: the Underground Sector is a tight 6-player raid with squads of up to 2
        public static int MaxFor(string map) => map == "underground" ? 8 : Max;
        public static int MinFor(string map) => map == "underground" ? 2 : Min;
        public static int TargetFor(string map) => map == "underground" ? 8 : Target;
        public const int PartyMax = 3;         // a party is you + up to 2 friends
        public static int PartyMaxFor(string map) => map == "underground" ? 2 : PartyMax;

        /// <summary>Should the host start the raid now?</summary>
        /// <param name="countdownFor">how long the current countdown has run (-1: none)</param>
        /// <param name="countdownLen">how long it runs (15, or 5 once the lobby is full)</param>
        public static bool ShouldStart(int players, float elapsed, float timeAtTarget, int partySize = 1, string map = null, float countdownFor = -1f, float countdownLen = Countdown)
        {
            if (players < partySize && elapsed < MaxWait) return false;   // wait for the rest of the party (up to the 0:30 limit)
            if (countdownFor >= countdownLen && CountdownReady(players, partySize)) return true;   // the countdown ran out
            // on your own (or a party still missing someone) the queue gives up waiting after 0:30; with 2+ in, the
            // countdown decides (it resets to 15 for each new player, so a lobby filling up isn't cut short)
            if (elapsed >= MaxWait && players >= 1 && !CountdownReady(players, partySize)) return true;
            if (elapsed >= MaxWait + 120f) return true;   // never stuck: 2:30 at most
            return false;
        }

        public static string Describe(int players, float elapsed, string map = null)
        {
            float left = Mathf.Max(0, MaxWait - elapsed);
            if (players >= TargetFor(map)) return "Raid found! Launching...";
            if (players >= AutoStartPlayers) return "Raid found! " + players + " operators - starting...";
            return "Searching for operators  " + players + "/" + MaxFor(map) + "   (launch in " + Mathf.CeilToInt(left) + "s)";
        }
    }

    /// <summary>Transport + matchmaking backend. The real implementation (Photon Fusion 2, shared mode) lives in the
    /// RagoExtract.Fusion assembly and registers itself once Fusion is imported from the Rago Extract tab.</summary>
    /// <summary>
    /// Callsigns of real players this game has seen online this session: people in your sessions, and party
    /// leaders listed by Photon while you're in your bunker. Used to check a typed-in friend actually exists.
    /// </summary>
    public static class KnownPlayers
    {
        static readonly Dictionary<string, string> _names = new Dictionary<string, string>();
        static string Key(string n) => (n ?? "").Trim().ToLowerInvariant();
        public static void Add(string callsign) { if (!string.IsNullOrWhiteSpace(callsign) && callsign.Contains("#")) _names[Key(callsign)] = callsign.Trim(); }
        public static string Find(string callsign) => _names.TryGetValue(Key(callsign), out var n) ? n : null;
    }

    public interface INetBackend
    {
        /// <summary>Send whatever is queued right now (used right after a pose, so it doesn't wait for the next batch).</summary>
        void FlushNow();
        /// <summary>True when frequent updates (movement, voice, raiders) can go out ONCE to everyone, unreliably, and the
        /// server copies them (Photon RPCs). Then there's no point sending per-player copies.</summary>
        bool FastBroadcast { get; }
        string Status { get; }
        bool Ready { get; }
        bool InSession { get; }
        bool IsHost { get; }
        ulong LocalId { get; }
        ulong HostId { get; }
        string SessionId { get; }
        IReadOnlyList<ulong> Peers { get; }
        /// <summary>Players connected to the game right now (all regions' servers this client can see), or -1 if unknown.</summary>
        int OnlineCount { get; }
        /// <summary>You dropped out of a raid in the last 5 minutes and can try to get back into it.</summary>
        bool CanReconnect { get; }
        void Reconnect(Action<bool> done);
        void ForgetRaid();
        /// <summary>A few lines on who this machine can hear (menu > RECENT, for testing).</summary>
        string DebugInfo { get; }
        /// <summary>Round trip to the other players in seconds (0 = unknown / alone). High = the line is backed up: send less.</summary>
        float Rtt { get; }
        void Init(Action<bool> done);
        void JoinMarket(Action<bool> done);
        void QueueRaid(string map, Action<QueueStatus> status, Action<RaidStart> start, Action<string> failed);
        void CancelQueue();
        void Leave();
        void Send(byte[] data, bool reliable, ulong target = ulong.MaxValue);
        event Action<ulong, byte[]> OnData;
        event Action<ulong> OnPeerJoined;
        event Action<ulong> OnPeerLeft;
        event Action OnDisconnected;

        // ---- party: play with friends. Invite people by callsign (friends, or players you've raided with); they
        // accept from their menu. The party waits together in their own bunkers, the leader queues, and the whole
        // party lands in the same raid at the same spawn.
        string PartyCode { get; }               // the party's id (its leader's callsign); null when not in a party
        bool PartyLeader { get; }
        IReadOnlyList<string> PartyMembers { get; }
        IReadOnlyList<PartyInvite> Invites { get; }
        void InviteToParty(string callsign);    // from the bunker or from inside a raid
        void AcceptInvite(PartyInvite inv);
        void DeclineInvite(PartyInvite inv);
        void LeaveParty();
        void RejoinParty();                     // back in the bunker: rejoin your party, or listen for invites
        bool IsTeammate(ulong peer);            // in your party (raid: green dot over their head)
        IReadOnlyList<string> SessionPlayers { get; }   // callsigns of everyone else in your current session
        event Action OnPartyChanged;
        event Action<string> OnPartyQueue;      // the leader started queueing for this map: follow them
        event Action OnPartyQueueCancelled;
        event Action<string> OnMetPlayer;       // someone in your raid told you their callsign (recent players)
    }

    public class PartyInvite
    {
        public string from;       // who invited you
        public string party;      // the party's id (its leader)
        public float time;
    }

    /// <summary>Voice chat backend. The built-in implementation (VoiceChat) streams your microphone over the game connection.</summary>
    public interface IVoiceBackend
    {
        bool Ready { get; }
        string Status { get; }
        void Init(string displayName, Action<bool> done);
        void Join(string channel, bool positional);
        void Leave();
        void SetMuted(bool muted);
        bool Muted { get; }
        void UpdatePosition(Transform listener);
        bool IsSpeaking(string participantName);
    }

    public static class NetHub
    {
        public static INetBackend Backend;
        public static IVoiceBackend Voice;
        public static bool Online => Backend != null && Backend.Ready;

        /// <summary>Plain-language multiplayer status for the raid terminal / settings, saying exactly what's missing.</summary>
        public static string StatusText
        {
            get
            {
                if (Backend != null) return Backend.Ready ? "ONLINE - " + (RelayBackend.Configured ? "RAGO SERVER" : "PHOTON FUSION") + " (" + (Backend.Status ?? "") + ")" : "NOT ONLINE: " + (Backend.Status ?? "connecting...");
#if RAGO_DISABLE_NET
                return "MULTIPLAYER SWITCHED OFF: THE FUSION MODULE HAD A COMPILE ERROR.\nOPEN RAGO EXTRACT > MULTIPLAYER AND PRESS FINISH.";
#elif RAGO_FUSION
                return "MULTIPLAYER IS ON BUT DIDN'T START.\nCHECK THE UNITY CONSOLE FOR [RAGO] ERRORS.";
#else
                return "MULTIPLAYER NOT SET UP - SOLO RAIDS WITH AI.\nIN UNITY: RAGO EXTRACT > MULTIPLAYER (3 STEPS).";
#endif
            }
        }
    }
}

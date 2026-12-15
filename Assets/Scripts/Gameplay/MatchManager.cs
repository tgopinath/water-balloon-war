using System;
using System.Collections.Generic;
using System.Linq;
using Fusion;
using WaterBalloonWar.Characters;
using UnityEngine;

namespace WaterBalloonWar.Gameplay
{
    /// <summary>
    /// Round flow, run by the host: (online) wait for players → countdown → 3 minutes of team water-balloon war →
    /// results → next round. Two teams of three (Blue Wave vs Red Splash); every soak scores a point for the thrower's team,
    /// first to <see cref="TargetScore"/> or the higher score at the whistle wins. Bots fill empty seats.
    /// Also runs the super bucket on top of the slide tower (back every 30 s after someone grabs it).
    /// Phase, timer, scores and the bucket are networked; every phone keeps a local list of fighters for HUD/camera/VFX.
    /// Offline play runs the same code in Fusion Single mode.
    /// </summary>
    public class MatchManager : NetworkBehaviour, IPlayerJoined, IPlayerLeft
    {
        public static MatchManager Instance { get; private set; }

        public enum Phase { Waiting, Countdown, Playing, Results }

        public NetworkFighter[] SeatPrefabs;     // seat 0..5: Blue, Red, Blue, Red, Blue, Red (different characters)
        public int ArenaSize = 6;
        public float WaitSeconds = 8f;
        public float CountdownSeconds = 3f;
        public float ResultsSeconds = 7f;
        public float RoundSeconds = 180f;
        public int TargetScore = 15;
        public Vector3 ArenaCentre;
        public GameObject BucketView;            // the bucket waiting on the tower deck

        [Networked] public Phase State { get; set; }
        [Networked] public TickTimer Timer { get; set; }
        [Networked] public int Round { get; set; }
        [Networked] public int PlayingStartTick { get; set; }
        [Networked] public int ScoreBlue { get; set; }
        [Networked] public int ScoreRed { get; set; }
        [Networked] public int WinnerTeam { get; set; }      // -1 = draw
        [Networked] public NetworkBool BucketUp { get; set; }
        [Networked] public TickTimer BucketTimer { get; set; }
        [Networked] public NetworkId TopScorerId { get; set; }

        public float ElapsedAt(float time)
        {
            if (!IsReady || PlayingStartTick <= 0 || State is Phase.Waiting or Phase.Countdown) return 0f;
            return Mathf.Max(0f, time - PlayingStartTick * Runner.DeltaTime);
        }
        public float Elapsed => IsReady && Runner != null ? ElapsedAt(Runner.Tick * Runner.DeltaTime) : 0f;
        public float TimeLeft => Mathf.Max(0, RoundSeconds - Elapsed);
        public int Score(int team) => team == ParkLayout.Blue ? ScoreBlue : ScoreRed;
        public bool IsDraw => IsReady && State == Phase.Results && WinnerTeam < 0;
        /// <summary>This phone's team won the round.</summary>
        public bool LocalWon => IsReady && State == Phase.Results && Player != null && WinnerTeam == Player.Team;

        public bool IsReady => Object != null && Object.IsValid;
        public float CountdownLeft => IsReady ? (Timer.RemainingTime(Runner) ?? 0f) : 0f;
        public float BucketIn => IsReady ? (BucketTimer.RemainingTime(Runner) ?? 0f) : 0f;
        public Fighter Player => _fighters.FirstOrDefault(f => f != null && f.IsLocalPlayer);
        public Fighter TopScorer { get; private set; }
        public bool IsPlaying => IsReady && State == Phase.Playing;
        public IReadOnlyList<Fighter> Fighters => _fighters;
        public int HumanCount => Runner != null ? Runner.ActivePlayers.Count() : 1;
        public bool IsHost => Runner != null && Runner.IsServer;

        public event Action<Fighter> FighterSpawned;
        public event Action<int> RoundOver;                 // winning team, -1 = draw
        public event Action<int> Scored;                    // team (fires on every phone)

        static readonly List<Fighter> _fighters = new();
        static readonly string[] BotNames = { "Splash", "Drizzle", "Puddle", "Soaky", "Squirt", "Bubbles", "Ripple", "Wavey" };
        Phase _lastPhase = (Phase)(-1);
        int _lastBlue, _lastRed;
        bool _restartRequested;

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            _fighters.Clear();
        }

        // -------------------------------------------------------------- fighter registry (every peer)
        public static void Register(NetworkFighter nf)
        {
            if (!_fighters.Contains(nf.Fighter)) _fighters.Add(nf.Fighter);
            if (Instance != null) Instance.FighterSpawned?.Invoke(nf.Fighter);
        }

        public static void Unregister(NetworkFighter nf) => _fighters.Remove(nf.Fighter);

        // -------------------------------------------------------------- host
        public override void Spawned()
        {
            if (!HasStateAuthority) return;
            if (Runner.IsSinglePlayer) StartRound();
            else { State = Phase.Waiting; Timer = TickTimer.CreateFromSeconds(Runner, WaitSeconds); }
        }

        public void PlayerJoined(PlayerRef player)
        {
            if (!HasStateAuthority) return;
            Debug.Log($"[WB] Player joined: {player} (humans now {HumanCount})");
        }

        public void PlayerLeft(PlayerRef player)
        {
            if (!HasStateAuthority) return;
            Debug.Log($"[WB] Player left: {player}");
            foreach (var f in _fighters)
                if (f != null && f.Net != null && f.Net.Object.InputAuthority == player)
                {
                    f.Net.Object.RemoveInputAuthority();
                    f.Net.MakeBot(0.55f);
                }
        }

        /// <summary>Host: start the next round now (Play again button).</summary>
        public void RequestRestart() { if (HasStateAuthority) _restartRequested = true; }

        /// <summary>Host: a soak scores for the thrower's team.</summary>
        public void AddPoint(int team, Fighter by, Fighter soaked)
        {
            if (!HasStateAuthority || State != Phase.Playing) return;
            if (team == ParkLayout.Blue) ScoreBlue++; else ScoreRed++;
            if (Debug.isDebugBuild) Debug.Log($"[WB] Soaked: {soaked.Net.Name} by {by.Net.Name} at {Elapsed:0.0}s — Blue {ScoreBlue} : {ScoreRed} Red");
        }

        /// <summary>Host: someone grabbed the super bucket.</summary>
        public void TakeBucket()
        {
            if (!HasStateAuthority || !BucketUp) return;
            BucketUp = false;
            BucketTimer = TickTimer.CreateFromSeconds(Runner, ParkLayout.BucketEvery);
        }

        void StartRound()
        {
            foreach (var f in _fighters.ToArray())
                if (f != null && f.Net != null) Runner.Despawn(f.Net.Object);

            // humans first (alternating teams as they join), bots fill up to six
            var seats = new List<(PlayerRef owner, string name, bool bot)>();
            foreach (var p in Runner.ActivePlayers.OrderBy(p => p.RawEncoded))
                if (seats.Count < ArenaSize) seats.Add((p, $"Player {seats.Count + 1}", false));
            int botIndex = UnityEngine.Random.Range(0, BotNames.Length);
            while (seats.Count < ArenaSize) seats.Add((PlayerRef.None, BotNames[botIndex++ % BotNames.Length], true));
            for (int slot = 0; slot < seats.Count; slot++)
                Spawn(SeatPrefabs[slot % SeatPrefabs.Length], seats[slot].owner, seats[slot].name, seats[slot].bot, slot);

            ScoreBlue = ScoreRed = 0; WinnerTeam = -1; TopScorerId = default;
            PlayingStartTick = 0;
            BucketUp = false; BucketTimer = TickTimer.CreateFromSeconds(Runner, CountdownSeconds + 15f);
            Round++;
            State = Phase.Countdown;
            Timer = TickTimer.CreateFromSeconds(Runner, CountdownSeconds);
            Debug.Log($"[WB] Round {Round}: {HumanCount} player(s) + {ArenaSize - Mathf.Min(HumanCount, ArenaSize)} bot(s)");
        }

        void Spawn(NetworkFighter prefab, PlayerRef owner, string name, bool bot, int slot)
        {
            int team = slot % 2;
            Vector3 at = ParkLayout.Spawn(team, slot / 2);
            var rot = Quaternion.LookRotation(new Vector3(-at.x, 0, 0));
            PlayerRef? input = owner == PlayerRef.None ? null : owner;
            Runner.Spawn(prefab, at, rot, input, (r, o) =>
            {
                var nf = o.GetComponent<NetworkFighter>();
                nf.Name = name; nf.IsBot = bot; nf.Slot = slot;
                nf.State = new FighterState { Team = team, Ammo = ParkLayout.MaxAmmo };
            });
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;
            switch (State)
            {
                case Phase.Waiting:
                    if ((Timer.ExpiredOrNotRunning(Runner) && HumanCount >= WaterBalloonWar.Net.NetSession.RequiredHumans) || HumanCount >= ArenaSize) StartRound();
                    break;
                case Phase.Countdown:
                    if (Timer.Expired(Runner)) { State = Phase.Playing; PlayingStartTick = Runner.Tick; }
                    break;
                case Phase.Playing:
                    if (!BucketUp && BucketTimer.Expired(Runner)) BucketUp = true;
                    if (ScoreBlue >= TargetScore || ScoreRed >= TargetScore || Elapsed >= RoundSeconds)
                    {
                        WinnerTeam = ScoreBlue == ScoreRed ? -1 : ScoreBlue > ScoreRed ? ParkLayout.Blue : ParkLayout.Red;
                        var top = _fighters.Where(f => f != null).OrderByDescending(f => f.S.SoakedOthers).ThenByDescending(f => f.S.Splats).FirstOrDefault();
                        TopScorerId = top != null && top.S.SoakedOthers > 0 ? top.Net.Object.Id : default;
                        BucketUp = false;
                        State = Phase.Results;
                        Timer = TickTimer.CreateFromSeconds(Runner, ResultsSeconds);
                        Debug.Log($"[WB] Round {Round} over after {Elapsed:0} s: Blue {ScoreBlue} : {ScoreRed} Red — {(WinnerTeam < 0 ? "draw" : ParkLayout.TeamNames[WinnerTeam] + " wins")}");
                    }
                    break;
                case Phase.Results:
                    if (_restartRequested || (!Runner.IsSinglePlayer && Timer.Expired(Runner))) { _restartRequested = false; StartRound(); }
                    break;
            }
        }

        // -------------------------------------------------------------- every peer
        public override void Render()
        {
            if (BucketView != null)
            {
                bool show = BucketUp && State == Phase.Playing;
                if (BucketView.activeSelf != show) BucketView.SetActive(show);
                if (show)
                {
                    float t = Time.time;
                    BucketView.transform.SetPositionAndRotation(ParkLayout.BucketSpot + Vector3.up * (0.35f + Mathf.Sin(t * 3f) * 0.12f), Quaternion.Euler(0, t * 90f, 0));
                }
            }

            if (State == Phase.Countdown) { _lastBlue = 0; _lastRed = 0; }
            if (ScoreBlue > _lastBlue) { _lastBlue = ScoreBlue; Scored?.Invoke(ParkLayout.Blue); }
            if (ScoreRed > _lastRed) { _lastRed = ScoreRed; Scored?.Invoke(ParkLayout.Red); }

            if (State == _lastPhase) return;
            _lastPhase = State;
            if (State != Phase.Results) { TopScorer = null; return; }
            TopScorer = TopScorerId.IsValid && Runner.TryFindObject(TopScorerId, out var o) ? o.GetComponent<Fighter>() : null;
            foreach (var f in _fighters)
            {
                if (f == null) continue;
                var anim = f.GetComponentInChildren<FighterAnimator>();
                if (anim == null) continue;
                if (WinnerTeam < 0 || f.Team == WinnerTeam) anim.PlayVictory(); else anim.PlayDefeat();
            }
            RoundOver?.Invoke(WinnerTeam);
        }
    }
}

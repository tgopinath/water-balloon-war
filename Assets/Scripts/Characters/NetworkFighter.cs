using Fusion;
using WaterBalloonWar.Gameplay;
using UnityEngine;

namespace WaterBalloonWar.Characters
{
    /// <summary>Per-tick player input sent to the host. Move is world-space (camera already applied).</summary>
    public struct KKInput : INetworkInput
    {
        public const int Dodge = 0, Throw = 1;
        public Vector2 Move;
        public NetworkButtons Buttons;
    }

    /// <summary>
    /// Fusion side of a character. The host simulates everyone (bots too); a player's own phone predicts its character.
    /// Fires one-shot events (throw, dodge, hit, soaked, refill, slide, bucket) from replicated counters on every phone,
    /// and shows the super bucket in hand.
    /// </summary>
    [RequireComponent(typeof(Fighter))]
    public class NetworkFighter : NetworkBehaviour
    {
        [Networked] public FighterState State { get; set; }
        [Networked] public NetworkButtons PrevButtons { get; set; }
        [Networked] public NetworkString<_16> Name { get; set; }
        [Networked] public NetworkBool IsBot { get; set; }
        [Networked] public int Slot { get; set; }

        public Fighter Fighter { get; private set; }
        public BotBrain Bot { get; set; }
        /// <summary>Host-side scripted controller (tests, tutorials); overrides player input and the bot when set.</summary>
        public IFighterInput ScriptedInput { get; set; }

        public Transform Visual;          // character model
        public GameObject TeamRing;
        public GameObject HeldBucket;     // shown while carrying the super bucket

        FighterState _seen;

        void Awake()
        {
            Fighter = GetComponent<Fighter>();
            Fighter.Net = this;
        }

        public override void Spawned()
        {
            Fighter.S = State;
            _seen = State;
            Fighter.DisplayName = Object.HasInputAuthority ? "You" : Name.ToString();
            Fighter.TeamColour = ParkLayout.TeamColours[State.Team];
            if (HasStateAuthority && IsBot && Bot == null) MakeBot(Random.Range(0.45f, 0.85f));
            MatchManager.Register(this);
        }

        public override void Despawned(NetworkRunner runner, bool hasState) => MatchManager.Unregister(this);

        public void MakeBot(float skill)
        {
            IsBot = true;
            Bot = GetComponent<BotBrain>();
            if (Bot == null) Bot = gameObject.AddComponent<BotBrain>();
            Bot.Skill = skill;
        }

        public override void FixedUpdateNetwork()
        {
            var match = MatchManager.Instance;
            ArenaSync.PoseForTick(Runner);

            var s = State;
            FighterCommand cmd = default;
            if (HasStateAuthority && ScriptedInput != null)
            {
                Fighter.S = s;
                cmd = ScriptedInput.Read(Fighter, Runner.DeltaTime);
            }
            else if (GetInput(out KKInput input))
            {
                cmd.Move = Vector2.ClampMagnitude(input.Move, 1f);
                cmd.Dash = input.Buttons.WasPressed(PrevButtons, KKInput.Dodge);
                cmd.Throw = input.Buttons.IsSet(KKInput.Throw);
                PrevButtons = input.Buttons;
            }
            else if (HasStateAuthority && Bot != null)
            {
                Fighter.S = s;
                cmd = Bot.Read(Fighter, Runner.DeltaTime);
            }

            if (match == null || !match.IsPlaying) { Fighter.S = s; return; }

            Fighter.S = s;
            Fighter.Simulate(cmd, Runner.DeltaTime, HasStateAuthority, Runner.Tick * Runner.DeltaTime);
            State = Fighter.S;
        }

        public override void Render()
        {
            var s = State;
            Fighter.S = s;
            string want = Object.HasInputAuthority ? "You" : Name.ToString();
            if (Fighter.DisplayName != want) Fighter.DisplayName = want;

            if (s.Throws > _seen.Throws) Fighter.RaiseThrew();
            if (s.Dodges > _seen.Dodges) Fighter.RaiseDodged();
            if (s.Hits > _seen.Hits) Fighter.RaiseHit();
            if (s.Soaks > _seen.Soaks) Fighter.RaiseSoaked();
            if (s.Respawns > _seen.Respawns) Fighter.RaiseRespawned();
            if (s.Refills > _seen.Refills) Fighter.RaiseRefilled();
            if (s.Slides > _seen.Slides) Fighter.RaiseSlide();
            if (s.Buckets > _seen.Buckets) Fighter.RaiseBucket();
            _seen.Throws = Mathf.Max(_seen.Throws, s.Throws);
            _seen.Dodges = Mathf.Max(_seen.Dodges, s.Dodges);
            _seen.Hits = Mathf.Max(_seen.Hits, s.Hits);
            _seen.Soaks = Mathf.Max(_seen.Soaks, s.Soaks);
            _seen.Respawns = Mathf.Max(_seen.Respawns, s.Respawns);
            _seen.Refills = Mathf.Max(_seen.Refills, s.Refills);
            _seen.Slides = Mathf.Max(_seen.Slides, s.Slides);
            _seen.Buckets = Mathf.Max(_seen.Buckets, s.Buckets);

            if (HeldBucket != null && HeldBucket.activeSelf != s.HasBucket) HeldBucket.SetActive(s.HasBucket);
        }
    }
}

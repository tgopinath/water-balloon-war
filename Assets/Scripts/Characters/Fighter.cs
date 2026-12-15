using System;
using Fusion;
using WaterBalloonWar.Gameplay;
using UnityEngine;

namespace WaterBalloonWar.Characters
{
    /// <summary>What a controller (player or bot) wants this tick.</summary>
    public struct FighterCommand
    {
        public Vector2 Move;   // world-space (x = right, y = forward), camera already applied
        public bool Dash;      // DODGE: pressed this tick
        public bool Throw;     // THROW: held (throws whenever the arm is ready)
    }

    public interface IFighterInput
    {
        FighterCommand Read(Fighter self, float dt);
    }

    /// <summary>
    /// Everything that changes while a player plays, networked as one struct (the host is the authority; the local player's
    /// own character is predicted). Counters drive animation, effects and sound on every phone.
    /// </summary>
    public struct FighterState : INetworkStruct
    {
        public Vector3 MoveVel, KnockVel, DodgeDir;
        public float VerticalVel, Stun, DodgeTimer, DodgeCooldown, ThrowCooldown, Ammo, Soaked, Shield, SlideT, GroundedGrace;
        public int Team, Wet, Slide;
        public NetworkBool Grounded, HasBucket;
        public int Throws, Dodges, Hits, Soaks, Splats, SoakedOthers, Refills, Slides, Buckets, Respawns;
    }

    /// <summary>
    /// One Water Balloon War character. Runs, rolls (dodge), throws water balloons in an arc with soft auto-aim, gets wetter
    /// with each hit, and is soaked after three: out for 3 s, then back at the team base. Refills at the team's station or,
    /// slowly, by wading in the pool. Rides the tower slides; fountain jets push it around. Driven once per network tick by
    /// <see cref="NetworkFighter"/>.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class Fighter : MonoBehaviour
    {
        public const int PlayerLayer = 8;
        public const int HitsToSoak = 3;

        [Header("Movement")]
        public float RunSpeed = 5.4f;
        public float WadeFactor = 0.62f;
        public float Acceleration = 40f;
        public float Gravity = -26f;
        public float TurnSpeed = 720f;

        [Header("Dodge roll")]
        public float DodgeSpeed = 10.5f;
        public float DodgeSeconds = 0.38f;
        public float DodgeCooldownSeconds = 2.4f;

        [Header("Balloons")]
        public float ThrowCooldownSeconds = 0.42f;
        public float StationRefill = 0.3f;     // seconds per balloon at your team's refill station
        public float PoolRefill = 1.4f;        // seconds per balloon while wading
        public float AimRange = 15f, AimHalfAngle = 75f;
        public float SoakedSeconds = 3f, ShieldSeconds = 1.5f;

        public string DisplayName = "Player";
        public Color TeamColour = Color.white;

        public FighterState S;
        public NetworkFighter Net { get; internal set; }

        public int Team => S.Team;
        public bool IsSoaked => S.Soaked > 0;
        public bool IsEliminated => S.Soaked > 0;
        public bool IsDodging => S.DodgeTimer > 0;
        public bool IsSliding => S.Slide > 0;
        public bool CanBeHit => S.Soaked <= 0 && S.Shield <= 0 && S.DodgeTimer <= 0;
        public bool IsGrounded => S.Grounded || S.GroundedGrace > 0f;
        public bool InWater => ParkLayout.InWater(transform.position);
        public float MoveSpeed => RunSpeed * (InWater ? WadeFactor : 1f) * (S.HasBucket ? 0.85f : 1f);
        public float PlanarSpeed => IsSliding ? ParkLayout.SlideSpeed : new Vector2(S.MoveVel.x, S.MoveVel.z).magnitude;
        public float StunRemaining => S.Stun;
        public int AmmoCount => Mathf.FloorToInt(S.Ammo + 0.001f);
        public bool IsLocalPlayer => Net != null && Net.Object != null && Net.Object.HasInputAuthority;

        // Fired on every phone from replicated counters (see NetworkFighter.Render)
        public event Action<Fighter> Threw, Dodged, Hit, Soaked, Respawned, Refilled, SlideStarted, BucketGrabbed;
        public static event Action<Fighter> AnySoaked;

        CharacterController _cc;
        NetworkCharacterController _ncc;
        static readonly Collider[] Hits = new Collider[16];

        void Awake() { _cc = GetComponent<CharacterController>(); _ncc = GetComponent<NetworkCharacterController>(); }

        /// <summary>One tick. 'time' is network time (fountain jets); 'authority' = host (launches balloons, picks up the bucket).</summary>
        public void Simulate(FighterCommand cmd, float dt, bool authority, float time)
        {
            S.Stun = Mathf.Max(0, S.Stun - dt);
            S.DodgeCooldown = Mathf.Max(0, S.DodgeCooldown - dt);
            S.DodgeTimer = Mathf.Max(0, S.DodgeTimer - dt);
            S.ThrowCooldown = Mathf.Max(0, S.ThrowCooldown - dt);
            S.Shield = Mathf.Max(0, S.Shield - dt);
            S.GroundedGrace = S.Grounded ? 0.1f : Mathf.Max(0, S.GroundedGrace - dt);

            // ---- soaked: sit out, then come back at the team base, dry and fully loaded
            if (S.Soaked > 0)
            {
                S.Soaked -= dt;
                S.MoveVel = Vector3.zero; S.KnockVel = Vector3.zero;
                if (S.Soaked <= 0) Respawn();
                else Fall(dt);
                return;
            }

            // ---- riding a slide: follow the path, can still throw
            if (S.Slide > 0)
            {
                int sl = S.Slide - 1;
                S.SlideT += dt * ParkLayout.SlideSpeed / ParkLayout.SlideLength(sl);
                Vector3 tan = ParkLayout.SlideTangent(sl, Mathf.Min(S.SlideT, 1f));
                if (S.SlideT >= 1f)
                {
                    S.Slide = 0; S.SlideT = 0;
                    S.MoveVel = new Vector3(tan.x, 0, tan.z).normalized * RunSpeed;
                    S.VerticalVel = -2f;
                }
                else
                {
                    Place(ParkLayout.SlidePoint(sl, S.SlideT));   // smooth: interpolated like normal movement
                    Vector3 flat = new Vector3(tan.x, 0, tan.z);
                    if (flat.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(flat);
                    S.MoveVel = Vector3.zero; S.VerticalVel = 0; S.Grounded = true;
                    TryThrow(cmd, authority);
                    return;
                }
            }

            bool stunned = S.Stun > 0;

            // ---- movement
            Vector3 wish = new Vector3(cmd.Move.x, 0, cmd.Move.y);
            if (wish.sqrMagnitude > 1f) wish.Normalize();
            if (stunned) wish = Vector3.zero;
            S.MoveVel = Vector3.MoveTowards(S.MoveVel, wish * MoveSpeed, Acceleration * dt);
            if (wish.sqrMagnitude > 0.01f && S.DodgeTimer <= 0)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(wish, Vector3.up), TurnSpeed * dt);

            // ---- dodge roll (dodges balloons while rolling)
            if (cmd.Dash && S.DodgeCooldown <= 0 && !stunned)
            {
                Vector3 dir = wish.sqrMagnitude > 0.01f ? wish.normalized : transform.forward;
                S.DodgeDir = new Vector3(dir.x, 0, dir.z).normalized;
                S.DodgeTimer = DodgeSeconds; S.DodgeCooldown = DodgeCooldownSeconds; S.Dodges++;
                transform.rotation = Quaternion.LookRotation(S.DodgeDir);
            }
            Vector3 roll = S.DodgeTimer > 0 ? S.DodgeDir * DodgeSpeed * (InWater ? 0.7f : 1f) : Vector3.zero;

            // ---- throwing
            if (!stunned) TryThrow(cmd, authority);

            // ---- refill: fast at your own station, slow in the pool
            float before = S.Ammo;
            if ((transform.position - ParkLayout.RefillStation(S.Team)).sqrMagnitude < ParkLayout.RefillRadius * ParkLayout.RefillRadius)
                S.Ammo = Mathf.Min(ParkLayout.MaxAmmo, S.Ammo + dt / StationRefill);
            else if (InWater)
                S.Ammo = Mathf.Min(ParkLayout.MaxAmmo, S.Ammo + dt / PoolRefill);
            if (Mathf.FloorToInt(S.Ammo + 0.001f) > Mathf.FloorToInt(before + 0.001f)) S.Refills++;

            // ---- fountain jets
            for (int i = 0; i < ParkLayout.Jets.Length; i++)
            {
                if (!ParkLayout.JetActive(i, time)) continue;
                Vector3 d = transform.position - ParkLayout.Jets[i]; d.y = 0;
                if (d.sqrMagnitude > ParkLayout.JetRadius * ParkLayout.JetRadius) continue;
                Vector3 away = d.sqrMagnitude > 0.01f ? d.normalized : transform.forward;
                if (Vector3.Dot(S.KnockVel, away) < ParkLayout.JetPush * 0.5f) S.KnockVel = away * ParkLayout.JetPush;
            }

            S.KnockVel = Vector3.MoveTowards(S.KnockVel, Vector3.zero, (4f * S.KnockVel.magnitude + 1f) * dt);
            if (IsGrounded && S.VerticalVel < 0) S.VerticalVel = -2f;
            S.VerticalVel += Gravity * dt;
            _cc.Move((S.MoveVel + roll + S.KnockVel + Vector3.up * S.VerticalVel) * dt);
            S.Grounded = _cc.isGrounded;

            // ---- climb onto a slide from the tower deck
            if (S.Grounded && transform.position.y > ParkLayout.DeckY - 0.5f)
                for (int sl = 0; sl < ParkLayout.SlideCount; sl++)
                {
                    Vector3 d = transform.position - ParkLayout.SlideStart(sl); d.y = 0;
                    if (d.sqrMagnitude < ParkLayout.SlideEntryRadius * ParkLayout.SlideEntryRadius) { S.Slide = sl + 1; S.SlideT = 0; S.Slides++; break; }
                }

            // ---- super bucket on the tower deck (host decides who got it)
            if (authority && !S.HasBucket)
            {
                var m = MatchManager.Instance;
                if (m != null && m.BucketUp && (transform.position + Vector3.up * 0.8f - ParkLayout.BucketSpot).sqrMagnitude < 1.4f * 1.4f)
                {
                    m.TakeBucket();
                    S.HasBucket = true; S.Buckets++;
                }
            }
        }

        void Fall(float dt)
        {
            if (S.Slide > 0) { S.Slide = 0; S.SlideT = 0; }
            if (IsGrounded && S.VerticalVel < 0) S.VerticalVel = -2f;
            S.VerticalVel += Gravity * dt;
            _cc.Move(Vector3.up * S.VerticalVel * dt);
            S.Grounded = _cc.isGrounded;
        }

        void TryThrow(FighterCommand cmd, bool authority)
        {
            if (!cmd.Throw || S.ThrowCooldown > 0 || S.DodgeTimer > 0) return;
            bool big = S.HasBucket;
            if (!big && S.Ammo < 1f) return;
            S.ThrowCooldown = ThrowCooldownSeconds;
            if (big) S.HasBucket = false; else S.Ammo -= 1f;
            S.Throws++;

            var target = FindTarget(cmd.Move);
            Vector3 from = transform.position + Vector3.up * 1.45f;
            Vector3 aim; float T;
            if (target != null)
            {
                Vector3 tp = target.transform.position;
                float dist = Vector3.Distance(new Vector3(tp.x, 0, tp.z), new Vector3(from.x, 0, from.z));
                T = Mathf.Clamp(dist / 13f, 0.35f, 0.95f);
                Vector3 lead = target.IsSliding ? Vector3.zero : target.S.MoveVel * T * 0.85f;
                aim = tp + lead + Vector3.up * 0.9f;
            }
            else
            {
                Vector3 fwd = transform.forward; fwd.y = 0; fwd.Normalize();
                aim = transform.position + fwd * 9f;
                aim.y = Mathf.Max(ParkLayout.GroundHeight(aim.x, aim.z), ParkLayout.OverPool(aim.x, aim.z) ? ParkLayout.WaterY : 0f);
                T = 0.75f;
            }
            Vector3 flat = aim - transform.position; flat.y = 0;
            if (flat.sqrMagnitude > 0.01f && !IsSliding) transform.rotation = Quaternion.LookRotation(flat);
            from += new Vector3(flat.x, 0, flat.z).normalized * 0.35f;
            Vector3 vel = (aim - from - 0.5f * new Vector3(0, ParkLayout.BalloonGravity, 0) * T * T) / T;
            if (authority) BalloonSystem.Instance?.Launch(this, from, vel, big);
        }

        /// <summary>Soft auto-aim: the nearest opponent roughly in front (stick direction, else facing); failing that, anyone close.</summary>
        public Fighter FindTarget(Vector2 stick)
        {
            var m = MatchManager.Instance;
            if (m == null) return null;
            Vector3 look = stick.sqrMagnitude > 0.04f ? new Vector3(stick.x, 0, stick.y) : transform.forward;
            look.y = 0;
            Fighter best = null, near = null; float bestScore = float.MaxValue, nearD = 8f;
            foreach (var f in m.Fighters)
            {
                if (f == null || f == this || f.Team == Team || f.IsSoaked) continue;
                Vector3 to = f.transform.position - transform.position; to.y = 0;
                float d = to.magnitude;
                if (d < nearD) { nearD = d; near = f; }
                if (d > AimRange) continue;
                float ang = Vector3.Angle(look, to);
                if (ang > AimHalfAngle) continue;
                float score = d + ang * 0.06f;
                if (score < bestScore) { bestScore = score; best = f; }
            }
            return best != null ? best : near;
        }

        /// <summary>Host: a balloon reached this character. Returns true if it counted.</summary>
        public bool TakeHit(int amount, Fighter by, Vector3 from)
        {
            if (!CanBeHit) return false;
            bool soaked = false;
            Vector3 push = transform.position - from; push.y = 0;
            push = push.sqrMagnitude > 0.01f ? push.normalized : -transform.forward;
            int hits = HitsToSoak;
            float soakTime = SoakedSeconds;
            Edit((ref FighterState s) =>
            {
                s.Wet = Mathf.Min(hits, s.Wet + amount); s.Hits++;
                s.KnockVel += push * 2.5f; s.Stun = Mathf.Max(s.Stun, 0.15f);
                if (s.Wet >= hits) { s.Soaked = soakTime; s.Soaks++; s.HasBucket = false; s.Slide = 0; s.SlideT = 0; s.DodgeTimer = 0; soaked = true; }
            });
            if (by != null && by != this)
            {
                bool counted = soaked;
                by.Edit((ref FighterState s) => { s.Splats++; if (counted) s.SoakedOthers++; });
                if (soaked) MatchManager.Instance?.AddPoint(by.Team, by, this);
            }
            return true;
        }

        void Respawn()
        {
            int idx = Net != null ? Net.Slot / 2 : 0;
            var p = ParkLayout.Spawn(S.Team, idx);
            Vector3 face = new Vector3(-p.x, 0, 0);
            S.Soaked = 0; S.Wet = 0; S.Ammo = ParkLayout.MaxAmmo; S.Shield = ShieldSeconds; S.Respawns++;
            S.MoveVel = Vector3.zero; S.KnockVel = Vector3.zero; S.VerticalVel = 0; S.Stun = 0;
            SetPosition(p, Quaternion.LookRotation(face));
            if (Debug.isDebugBuild && Net != null && Net.HasStateAuthority) Debug.Log($"[WB] Respawn {DisplayName} -> {p}, now {transform.position}, ncc {_ncc != null}");
        }

        void SetPosition(Vector3 p, Quaternion? rot = null)
        {
            if (_ncc != null && Net != null && Net.Object != null && Net.Object.IsValid) _ncc.Teleport(p, rot ?? transform.rotation);
            else { _cc.enabled = false; transform.position = p; if (rot.HasValue) transform.rotation = rot.Value; _cc.enabled = true; }
        }

        void Place(Vector3 p) { _cc.enabled = false; transform.position = p; _cc.enabled = true; }

        delegate void StateEdit(ref FighterState s);

        // Writes straight through to the networked state, so a change made after this character already ticked isn't lost.
        void Edit(StateEdit edit)
        {
            bool net = Net != null && Net.Object != null && Net.Object.IsValid;
            if (net) S = Net.State;
            edit(ref S);
            if (net) Net.State = S;
        }

        // ---- replicated events (called by NetworkFighter.Render on every peer)
        internal void RaiseThrew() => Threw?.Invoke(this);
        internal void RaiseDodged() => Dodged?.Invoke(this);
        internal void RaiseHit() => Hit?.Invoke(this);
        internal void RaiseSoaked() { Soaked?.Invoke(this); AnySoaked?.Invoke(this); }
        internal void RaiseRespawned() => Respawned?.Invoke(this);
        internal void RaiseRefilled() => Refilled?.Invoke(this);
        internal void RaiseSlide() => SlideStarted?.Invoke(this);
        internal void RaiseBucket() => BucketGrabbed?.Invoke(this);
    }
}

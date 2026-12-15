using System;
using System.Collections.Generic;
using Fusion;
using WaterBalloonWar.Characters;
using UnityEngine;

namespace WaterBalloonWar.Gameplay
{
    /// <summary>One balloon in flight: a pure arc from its launch, so every phone can draw it without position updates.</summary>
    public struct BalloonData : INetworkStruct
    {
        public Vector3 From, Vel;
        public int LaunchTick;
        public byte Team, Owner;    // Owner = slot + 1
        public NetworkBool Big, Active;
    }

    /// <summary>Where a balloon burst (ring buffer of recent bursts, replayed as splash effects and sounds).</summary>
    public struct BurstData : INetworkStruct
    {
        public Vector3 Pos;
        public byte Team;
        public NetworkBool Big, Water, OnPlayer;
    }

    /// <summary>
    /// All water balloons in the match, in one networked object. The host launches them, moves them along their arcs and
    /// checks hits each tick: a direct hit wets that player, every burst also splashes opponents close by
    /// (the super bucket soaks everyone in a big radius). Phones draw balloons from the arc and play bursts from the ring.
    /// </summary>
    public class BalloonSystem : NetworkBehaviour
    {
        public const int Capacity = 32, BurstCapacity = 16;
        public static BalloonSystem Instance { get; private set; }

        [Networked, Capacity(Capacity)] public NetworkArray<BalloonData> Balloons => default;
        [Networked, Capacity(BurstCapacity)] public NetworkArray<BurstData> Bursts => default;
        [Networked] public int BurstCount { get; set; }

        public GameObject BalloonPrefab;     // WB_Balloon visual (no collider)
        public GameObject BucketWavePrefab;  // the super bucket's flying blob
        public Material[] TeamMaterials;     // shiny balloon colours per team
        public float HitRadius = 0.55f, SplashRadius = 1.0f, BigSplashRadius = 3.8f, MaxFlight = 3f;

        public static event Action<BurstData> Burst;
        public static int Launched;          // tests

        readonly List<Transform> _views = new();
        readonly List<Renderer> _viewRenderers = new();
        int _seenBursts;
        static readonly Collider[] Near = new Collider[16];
        int _envMask;

        void Awake()
        {
            Instance = this;
            _envMask = ~((1 << Fighter.PlayerLayer) | (1 << 2));   // characters and "Ignore Raycast" (water, triggers) aren't walls
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        public override void Spawned() => _seenBursts = BurstCount;

        /// <summary>Host: throw a balloon.</summary>
        public void Launch(Fighter by, Vector3 from, Vector3 vel, bool big)
        {
            if (!HasStateAuthority) return;
            for (int i = 0; i < Capacity; i++)
            {
                if (Balloons[i].Active) continue;
                Balloons.Set(i, new BalloonData
                {
                    From = from, Vel = vel, LaunchTick = Runner.Tick, Team = (byte)by.Team,
                    Owner = (byte)(by.Net != null ? by.Net.Slot + 1 : 0), Big = big, Active = true
                });
                Launched++;
                return;
            }
        }

        public static Vector3 PositionAt(in BalloonData b, float t) => b.From + b.Vel * t + 0.5f * new Vector3(0, ParkLayout.BalloonGravity, 0) * t * t;

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;
            var m = MatchManager.Instance;
            float dt = Runner.DeltaTime;
            for (int i = 0; i < Capacity; i++)
            {
                var b = Balloons[i];
                if (!b.Active) continue;
                float t1 = (Runner.Tick - b.LaunchTick) * dt, t0 = Mathf.Max(0, t1 - dt);
                Vector3 p0 = PositionAt(b, t0), p1 = PositionAt(b, t1);
                Fighter owner = FindOwner(m, b.Owner);

                // direct hit on an opponent
                Fighter hit = null; float best = float.MaxValue;
                if (m != null)
                    foreach (var f in m.Fighters)
                    {
                        if (f == null || f.Team == b.Team || !f.CanBeHit) continue;
                        Vector3 c = f.transform.position + Vector3.up * 0.9f;
                        float d = DistanceToSegment(c, p0, p1);
                        float r = HitRadius + (b.Big ? 0.3f : 0f);
                        if (d < r && d < best) { best = d; hit = f; }
                    }
                if (hit != null)
                {
                    Pop(i, b, hit.transform.position + Vector3.up * 1.1f, false, hit, owner);
                    continue;
                }

                // walls, props, the ground, the water surface
                if (Physics.Linecast(p0, p1, out var wall, _envMask, QueryTriggerInteraction.Ignore))
                {
                    Pop(i, b, wall.point, false, null, owner);
                    continue;
                }
                float floor = ParkLayout.OverPool(p1.x, p1.z) ? ParkLayout.WaterY : ParkLayout.GroundHeight(p1.x, p1.z);
                if (p1.y <= floor && b.Vel.y + ParkLayout.BalloonGravity * t1 < 0)
                {
                    Pop(i, b, new Vector3(p1.x, floor, p1.z), ParkLayout.OverPool(p1.x, p1.z), null, owner);
                    continue;
                }
                if (t1 > MaxFlight) { var c = b; c.Active = false; Balloons.Set(i, c); }
            }
        }

        void Pop(int i, BalloonData b, Vector3 at, bool water, Fighter direct, Fighter owner)
        {
            var c = b; c.Active = false; Balloons.Set(i, c);
            var m = MatchManager.Instance;
            int wet = b.Big ? Fighter.HitsToSoak : 1;
            if (direct != null) direct.TakeHit(wet, owner, at - Vector3.up);
            float radius = b.Big ? BigSplashRadius : SplashRadius;
            if (m != null)
                foreach (var f in m.Fighters)
                {
                    if (f == null || f == direct || f.Team == b.Team || !f.CanBeHit) continue;
                    Vector3 d = f.transform.position + Vector3.up * 0.8f - at;
                    if (d.magnitude < radius) f.TakeHit(wet, owner, at);
                }
            Bursts.Set(BurstCount % BurstCapacity, new BurstData { Pos = at, Team = b.Team, Big = b.Big, Water = water, OnPlayer = direct != null });
            BurstCount++;
        }

        static Fighter FindOwner(MatchManager m, byte owner)
        {
            if (m == null || owner == 0) return null;
            foreach (var f in m.Fighters) if (f != null && f.Net != null && f.Net.Slot + 1 == owner) return f;
            return null;
        }

        static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a; float len = ab.sqrMagnitude;
            float t = len > 1e-6f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / len) : 0f;
            return Vector3.Distance(p, a + ab * t);
        }

        // ------------------------------------------------------------ every phone: draw balloons, replay bursts
        public override void Render()
        {
            float now = Runner.LocalRenderTime;
            int used = 0;
            for (int i = 0; i < Capacity; i++)
            {
                var b = Balloons[i];
                if (!b.Active) continue;
                float t = now - b.LaunchTick * Runner.DeltaTime;
                if (t < 0 || t > MaxFlight) continue;
                Vector3 p = PositionAt(b, t);
                if (p.y < ParkLayout.GroundHeight(p.x, p.z) - 0.2f) continue;   // already burst on the host
                var v = View(used++, b.Big);
                v.gameObject.SetActive(true);
                v.position = p;
                Vector3 vel = b.Vel + new Vector3(0, ParkLayout.BalloonGravity, 0) * t;
                v.rotation = Quaternion.LookRotation(vel.sqrMagnitude > 0.01f ? vel : Vector3.forward) * Quaternion.Euler(90, 0, 0);
                float wobble = 1f + Mathf.Sin(t * 30f) * 0.08f;
                v.localScale = (b.Big ? new Vector3(3f, 3f, 3f) : Vector3.one) * wobble;
                var r = _viewRenderers[used - 1];
                if (TeamMaterials != null && b.Team < TeamMaterials.Length && r.sharedMaterial != TeamMaterials[b.Team]) r.sharedMaterial = TeamMaterials[b.Team];
            }
            for (int i = used; i < _views.Count; i++) if (_views[i].gameObject.activeSelf) _views[i].gameObject.SetActive(false);

            int count = BurstCount;
            if (count - _seenBursts > BurstCapacity) _seenBursts = count - BurstCapacity;
            while (_seenBursts < count)
            {
                var bd = Bursts[_seenBursts % BurstCapacity];
                _seenBursts++;
                Burst?.Invoke(bd);
            }
        }

        Transform View(int i, bool big)
        {
            while (_views.Count <= i)
            {
                var go = BalloonPrefab != null ? Instantiate(BalloonPrefab, transform) : GameObject.CreatePrimitive(PrimitiveType.Sphere);
                foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
                go.name = "Balloon";
                _views.Add(go.transform);
                _viewRenderers.Add(go.GetComponentInChildren<Renderer>());
            }
            return _views[i];
        }
    }
}

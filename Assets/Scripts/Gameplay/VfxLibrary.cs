using System.Collections.Generic;
using WaterBalloonWar.Characters;
using UnityEngine;

namespace WaterBalloonWar.Gameplay
{
    public enum Vfx { Pop, BigSplash, Ripple, Mist, Dust, Confetti, Sparkle, Soak }

    /// <summary>
    /// Pooled particle effects, built from code so they stay tiny and mobile-friendly (unlit particles, small bursts,
    /// no lights): balloon pops and splashes, ripples on the pool, dodge dust, soak bursts, sparkles and confetti.
    /// Hooks itself to balloon bursts and fighter events.
    /// </summary>
    public class VfxLibrary : MonoBehaviour
    {
        public Material StarMaterial;   // Kenney Particle Pack star (or soft dot fallback)
        public Material SmokeMaterial;  // Kenney Particle Pack smoke
        public Material SparkMaterial;  // Kenney Particle Pack circle (droplets)
        public Material RingMaterial;   // ring for ripples
        public int PoolSize = 8;

        readonly Dictionary<Vfx, List<ParticleSystem>> _pools = new();
        readonly Dictionary<Vfx, int> _next = new();

        public static VfxLibrary Instance { get; private set; }
        static readonly Color Water = new(0.75f, 0.93f, 1f), Foam = Color.white;

        void Awake()
        {
            Instance = this;
            foreach (Vfx v in System.Enum.GetValues(typeof(Vfx)))
            {
                var list = new List<ParticleSystem>();
                int n = v == Vfx.Confetti ? 3 : v == Vfx.BigSplash ? 3 : PoolSize;
                for (int i = 0; i < n; i++) list.Add(Build(v));
                _pools[v] = list; _next[v] = 0;
            }
            BalloonSystem.Burst += OnBurst;
        }

        void OnDestroy()
        {
            BalloonSystem.Burst -= OnBurst;
            if (Instance == this) Instance = null;
        }

        void OnBurst(BurstData b)
        {
            var tint = Color.Lerp(Water, ParkLayout.TeamColours[b.Team], 0.25f);
            if (b.Big) { Play(Vfx.BigSplash, b.Pos, tint); Play(Vfx.Mist, b.Pos + Vector3.up * 0.5f, Water); }
            else Play(Vfx.Pop, b.Pos, tint);
            if (b.Water) Play(Vfx.Ripple, new Vector3(b.Pos.x, ParkLayout.WaterY + 0.03f, b.Pos.z), Foam);
            else if (!b.OnPlayer && b.Pos.y < 0.3f) Play(Vfx.Ripple, new Vector3(b.Pos.x, b.Pos.y + 0.03f, b.Pos.z), new Color(0.7f, 0.9f, 1f, 0.8f));
        }

        void Start()
        {
            var m = MatchManager.Instance;
            if (m == null) return;
            m.FighterSpawned += Hook;
            foreach (var f in m.Fighters) Hook(f);
            m.RoundOver += team => { foreach (var f in m.Fighters) if (f != null && (team < 0 || f.Team == team)) Play(Vfx.Confetti, f.transform.position + Vector3.up * 3f); };
        }

        void Hook(Fighter f)
        {
            f.Dodged += x => Play(Vfx.Dust, x.transform.position);
            f.Soaked += x => { Play(Vfx.Soak, x.transform.position + Vector3.up * 1.6f, Water); Play(Vfx.Mist, x.transform.position + Vector3.up * 0.8f, Water); };
            f.Respawned += x => Play(Vfx.Sparkle, x.transform.position + Vector3.up * 1f, new Color(1f, 1f, 0.7f));
            f.BucketGrabbed += x => Play(Vfx.Sparkle, x.transform.position + Vector3.up * 1.5f, new Color(1f, 0.85f, 0.3f));
            f.SlideStarted += x => Play(Vfx.Mist, x.transform.position + Vector3.up * 0.5f, Water);
            f.Refilled += x => { if (x.IsLocalPlayer) Play(Vfx.Sparkle, x.transform.position + Vector3.up * 1.8f, Water); };
        }

        public void Play(Vfx v, Vector3 pos, Color? tint = null)
        {
            var list = _pools[v];
            var ps = list[_next[v]];
            _next[v] = (_next[v] + 1) % list.Count;
            ps.transform.position = pos;
            if (tint.HasValue) { var main = ps.main; main.startColor = tint.Value; }
            ps.Clear(true);
            ps.Play(true);
        }

        ParticleSystem Build(Vfx v)
        {
            var go = new GameObject("VFX_" + v);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; var em = ps.emission; var sh = ps.shape; var col = ps.colorOverLifetime; var size = ps.sizeOverLifetime;
            var r = go.GetComponent<ParticleSystemRenderer>();
            main.playOnAwake = false; main.loop = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
            em.rateOverTime = 0; col.enabled = true; size.enabled = true;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            Gradient fade = Fade(Color.white);

            switch (v)
            {
                case Vfx.Pop:   // balloon burst: droplets fly out and fall
                    r.sharedMaterial = SparkMaterial;
                    main.duration = 0.6f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 7f); main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.32f);
                    main.gravityModifier = 1.8f;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 24) });
                    sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.15f;
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 0.4f));
                    col.color = fade;
                    break;
                case Vfx.BigSplash:   // super bucket: a wall of water
                    r.sharedMaterial = SparkMaterial;
                    main.duration = 1f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 12f); main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
                    main.gravityModifier = 1.6f; main.maxParticles = 200;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 110), new ParticleSystem.Burst(0.08f, 50) });
                    sh.shapeType = ParticleSystemShapeType.Hemisphere; sh.radius = 1.2f; sh.rotation = new Vector3(-90, 0, 0);
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 0.4f));
                    col.color = fade;
                    break;
                case Vfx.Ripple:   // expanding ring on the water / a wet patch on the deck
                    r.sharedMaterial = RingMaterial != null ? RingMaterial : SparkMaterial;
                    r.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
                    main.duration = 0.9f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 0.9f);
                    main.startSpeed = 0; main.startSize = new ParticleSystem.MinMaxCurve(1.6f, 2.2f);
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 1), new ParticleSystem.Burst(0.18f, 1) });
                    sh.enabled = false;
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.25f, 1, 1.4f));
                    col.color = fade;
                    break;
                case Vfx.Mist:
                    r.sharedMaterial = SmokeMaterial;
                    main.duration = 0.8f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1f, 3f); main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
                    main.startColor = new Color(1, 1, 1, 0.5f); main.gravityModifier = -0.05f;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 12) });
                    sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.5f;
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.6f, 1, 1.5f));
                    col.color = fade;
                    break;
                case Vfx.Dust:
                    r.sharedMaterial = SmokeMaterial;
                    main.duration = 0.5f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.7f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1f, 2.5f); main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
                    main.startColor = new Color(0.95f, 0.93f, 0.85f, 0.8f); main.gravityModifier = -0.05f;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 8) });
                    sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.4f; sh.rotation = new Vector3(-90, 0, 0);
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.6f, 1, 1.4f));
                    col.color = fade;
                    break;
                case Vfx.Confetti:
                    r.sharedMaterial = SparkMaterial;
                    main.duration = 2f; main.startLifetime = new ParticleSystem.MinMaxCurve(2f, 3f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(5f, 10f); main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.3f);
                    main.gravityModifier = 0.4f;
                    var g = new Gradient();
                    g.SetKeys(new[] { new GradientColorKey(new Color(0.95f, 0.27f, 0.24f), 0), new GradientColorKey(new Color(0.97f, 0.77f, 0.19f), 0.33f),
                                      new GradientColorKey(new Color(0.25f, 0.66f, 0.96f), 0.66f), new GradientColorKey(new Color(0.36f, 0.73f, 0.27f), 1) },
                              new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
                    main.startColor = new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 60), new ParticleSystem.Burst(0.4f, 40) });
                    sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 40; sh.rotation = new Vector3(-90, 0, 0);
                    size.enabled = false;
                    break;
                case Vfx.Sparkle:
                    r.sharedMaterial = StarMaterial;
                    main.duration = 0.6f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.7f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.5f); main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
                    main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2); main.gravityModifier = -0.2f;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 12) });
                    sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.4f;
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 1, 1, 0));
                    col.color = fade;
                    break;
                case Vfx.Soak:   // soaked: a fountain of water over the head
                    r.sharedMaterial = SparkMaterial;
                    main.duration = 0.9f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 8f); main.startSize = new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
                    main.gravityModifier = 1.7f;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 40), new ParticleSystem.Burst(0.15f, 20) });
                    sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 30; sh.radius = 0.3f; sh.rotation = new Vector3(-90, 0, 0);
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 0.3f));
                    col.color = fade;
                    break;
            }
            return ps;
        }

        static Gradient Fade(Color c)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0), new GradientColorKey(c, 1) },
                      new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 0.6f), new GradientAlphaKey(0, 1) });
            return g;
        }
    }
}

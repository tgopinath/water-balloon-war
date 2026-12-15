using UnityEngine;

namespace WaterBalloonWar.Gameplay
{
    /// <summary>
    /// Splash Lagoon's shape as pure functions and constants, shared by the scene builder (editor) and the game rules
    /// (every phone), so the pool depth, slide paths, fountain jets and team bases always agree without network traffic.
    /// x: west (Blue Wave base) to east (Red Splash base); z: south (beach) to north (slide tower).
    /// </summary>
    public static class ParkLayout
    {
        // ---- arena
        public const float MinX = -25f, MaxX = 25f, MinZ = -15f, MaxZ = 21f;

        // ---- pool: an ellipse with a gentle "beach entry" slope all round (no steps, so everyone can wade in and out)
        public static readonly Vector2 PoolCentre = new(0f, -1f);
        public const float PoolA = 9.5f, PoolB = 6f, PoolDepth = 0.85f, PoolSlope = 2.2f;
        public const float WaterY = -0.15f;

        public static float GroundHeight(float x, float z)
        {
            float nx = (x - PoolCentre.x) / PoolA, nz = (z - PoolCentre.y) / PoolB;
            float r = Mathf.Sqrt(nx * nx + nz * nz);
            if (r >= 1f) return 0f;
            float inset = (1f - r) * PoolB;                       // ≈ metres in from the pool edge
            float t = Mathf.Clamp01(inset / PoolSlope); t = t * t * (3f - 2f * t);
            return -PoolDepth * t;
        }

        /// <summary>Wading: slower, and slowly refills balloons.</summary>
        public static bool InWater(Vector3 p) => p.y < WaterY + 0.25f && GroundHeight(p.x, p.z) < -0.3f;
        public static bool OverPool(float x, float z) => GroundHeight(x, z) < -0.02f;

        // ---- slide tower (castle): body 4.4 m square, deck at 4 m, stairs run north
        public static readonly Vector3 TowerCentre = new(0f, 0f, 8.5f);
        public const float TowerHalf = 2.2f, DeckY = 4f, StairRun = 8f, StairHalfWidth = 0.9f;
        public static Vector3 BucketSpot => TowerCentre + new Vector3(0, DeckY, 0.3f);

        // ---- two curvy slides from the deck's south corners down into the pool (right slide; the left one is mirrored)
        static readonly Vector3[] SlideRight =
        {
            new(1.25f, 4.0f, 6.55f), new(1.4f, 3.75f, 5.3f), new(3.5f, 3.05f, 4.4f), new(5.8f, 2.3f, 5.3f),
            new(7.3f, 1.5f, 4.1f), new(6.8f, 0.7f, 1.9f), new(5.0f, -0.15f, 0.5f), new(3.4f, -0.55f, -0.4f),
        };
        public const int SlideCount = 2;
        public const float SlideSpeed = 9f;
        public const float SlideEntryRadius = 0.85f;
        /// <summary>Physics layer of the slides: balloons burst on them, characters pass under/through them.</summary>
        public const int SlideLayer = 9;

        public static Vector3 SlideControl(int slide, int i)
        {
            var p = SlideRight[i] + new Vector3(0, 0, TowerCentre.z - 8.5f);
            if (slide == 0) p.x = -p.x;
            return p;
        }
        public static int SlideControlCount => SlideRight.Length;
        public static Vector3 SlideStart(int slide) => SlideControl(slide, 0);

        static float[] _len;
        public static float SlideLength(int slide)
        {
            if (_len == null)
            {
                _len = new float[SlideCount];
                for (int s = 0; s < SlideCount; s++)
                {
                    Vector3 prev = SlidePoint(s, 0); float sum = 0;
                    for (int k = 1; k <= 200; k++) { var p = SlidePoint(s, k / 200f); sum += Vector3.Distance(prev, p); prev = p; }
                    _len[s] = sum;
                }
            }
            return _len[slide];
        }

        /// <summary>Centripetal-ish Catmull-Rom through the control points; u in 0..1 over the whole slide.</summary>
        public static Vector3 SlidePoint(int slide, float u)
        {
            int n = SlideRight.Length;
            float f = Mathf.Clamp01(u) * (n - 1);
            int i = Mathf.Min((int)f, n - 2);
            float t = f - i;
            Vector3 p0 = SlideControl(slide, Mathf.Max(i - 1, 0)), p1 = SlideControl(slide, i), p2 = SlideControl(slide, i + 1), p3 = SlideControl(slide, Mathf.Min(i + 2, n - 1));
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        public static Vector3 SlideTangent(int slide, float u)
        {
            var d = SlidePoint(slide, Mathf.Min(1f, u + 0.01f)) - SlidePoint(slide, Mathf.Max(0f, u - 0.01f));
            return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.forward;
        }

        // ---- team bases: Blue Wave west, Red Splash east
        public const int Blue = 0, Red = 1;
        public static readonly string[] TeamNames = { "BLUE WAVE", "RED SPLASH" };
        public static readonly Color[] TeamColours = { new(0.19f, 0.55f, 0.96f), new(0.93f, 0.28f, 0.24f) };
        public static Vector3 RefillStation(int team) => new(team == Blue ? -20.5f : 20.5f, 0f, 1.5f);
        public const float RefillRadius = 2.3f;

        static readonly Vector3[] BlueSpawns = { new(-19f, 0.1f, -3.5f), new(-21.5f, 0.1f, 5.5f), new(-18f, 0.1f, 6.5f), new(-22f, 0.1f, -1.5f) };
        public static Vector3 Spawn(int team, int index)
        {
            var p = BlueSpawns[((index % BlueSpawns.Length) + BlueSpawns.Length) % BlueSpawns.Length];
            if (team == Red) p.x = -p.x;
            return p;
        }

        // ---- fountain jets: pulse on a fixed timetable (network time), pushing away anyone standing on them
        public static readonly Vector3[] Jets = { new(-12f, 0f, 9f), new(12f, 0f, 9f), new(-12.5f, 0f, -9f), new(12.5f, 0f, -9f) };
        public const float JetPeriod = 4.5f, JetOn = 1.3f, JetRadius = 1.35f, JetPush = 9f;
        public static float JetPhase(int i) => i * 1.1f;
        public static bool JetActive(int i, float time) => time >= 0 && Mathf.Repeat(time + JetPhase(i), JetPeriod) < JetOn;

        // ---- balloons
        public const float BalloonGravity = -18f;
        public const int MaxAmmo = 4;
        public const float BucketEvery = 30f;
    }
}

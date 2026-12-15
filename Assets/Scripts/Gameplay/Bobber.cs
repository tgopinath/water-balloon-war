using UnityEngine;

namespace WaterBalloonWar.Gameplay
{
    /// <summary>Pool toys and rings floating on the water: a gentle bob and drift (pure function of time).</summary>
    public class Bobber : MonoBehaviour, ITimePosed
    {
        public float Seed;
        Vector3 _rest; bool _init;
        public void Pose(float time)
        {
            if (!_init) { _rest = transform.position; _init = true; }
            float t = time + Seed * 10f;
            transform.position = _rest + new Vector3(Mathf.Sin(t * 0.3f) * 0.4f, Mathf.Sin(t * 1.7f) * 0.05f, Mathf.Cos(t * 0.23f) * 0.4f);
            transform.rotation = Quaternion.Euler(Mathf.Sin(t * 1.3f) * 4f, Seed * 90f + t * 6f, Mathf.Cos(t * 1.1f) * 4f);
        }
    }
}

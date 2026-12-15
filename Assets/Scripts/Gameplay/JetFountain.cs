using UnityEngine;

namespace WaterBalloonWar.Gameplay
{
    /// <summary>
    /// A fountain jet in the floor: a water column that shoots up on the shared timetable (<see cref="ParkLayout.JetActive"/>).
    /// The push itself is in the character rules; this is only the look, identical on every phone.
    /// </summary>
    public class JetFountain : MonoBehaviour, ITimePosed
    {
        public int Index;
        public ParticleSystem Column;
        public ParticleSystem Spray;
        public Transform Core;          // solid-looking water pillar, scaled up and down
        bool _on;

        public static event System.Action<JetFountain> Fired;

        public void Pose(float time)
        {
            bool on = ParkLayout.JetActive(Index, time);
            float k = Mathf.Repeat(time + ParkLayout.JetPhase(Index), ParkLayout.JetPeriod);
            float h = on ? Mathf.Clamp01(k / 0.15f) * Mathf.Clamp01((ParkLayout.JetOn - k) / 0.2f) : 0f;
            if (Core != null)
            {
                Core.localScale = new Vector3(0.55f, Mathf.Max(0.001f, h * 3.2f), 0.55f);
                Core.gameObject.SetActive(h > 0.01f);
            }
            if (on == _on) return;
            _on = on;
            if (on) { Column?.Play(); Spray?.Play(); Fired?.Invoke(this); }
            else { Column?.Stop(); Spray?.Stop(); }
        }
    }
}

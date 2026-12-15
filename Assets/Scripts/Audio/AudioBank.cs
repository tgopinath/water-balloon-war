using UnityEngine;

namespace WaterBalloonWar.Audio
{
    /// <summary>All game sounds in one asset (Resources/WB_AudioBank), so any scene can play them.</summary>
    [CreateAssetMenu(menuName = "Water Balloon War/Audio Bank")]
    public class AudioBank : ScriptableObject
    {
        public AudioClip Throw, Pop, Splash, BigSplash, Hit, Soaked, Dodge, Refill, Slide, Bucket, Jet, Ambience, Gull;
        public AudioClip Count, Go, Victory, Defeat, Click;
        public AudioClip MenuMusic, BattleMusic;
        [Range(0, 1)] public float MusicVolume = 0.45f;
    }
}

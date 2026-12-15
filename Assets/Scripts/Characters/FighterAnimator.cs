using UnityEngine;

namespace WaterBalloonWar.Characters
{
    /// <summary>
    /// Drives the model's Animator (Speed, Punch = throw, Scared = hit, Down = soaked, Sit = sliding, Victory, Defeat) and adds
    /// procedural touches: a forward roll while dodging, a lean into runs, a blink while protected after coming back,
    /// and the wet look — darker, shinier and dripping more with every hit.
    /// </summary>
    public class FighterAnimator : MonoBehaviour
    {
        public Fighter Fighter;
        public Animator Animator;
        public Transform VisualRoot;
        public ParticleSystem Drips;
        public Transform SwimRing;

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int GroundedId = Animator.StringToHash("Grounded");
        static readonly int PunchId = Animator.StringToHash("Punch");
        static readonly int ScaredId = Animator.StringToHash("Scared");
        static readonly int DownId = Animator.StringToHash("Down");
        static readonly int SitId = Animator.StringToHash("Sit");
        static readonly int VictoryId = Animator.StringToHash("Victory");
        static readonly int DefeatId = Animator.StringToHash("Defeat");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int SmoothId = Shader.PropertyToID("_Smoothness");

        Renderer[] _renderers;
        MaterialPropertyBlock _mpb;
        Color[] _baseColours;
        float _wetShown = -1, _phase;
        Vector3 _ringPos;

        void Awake()
        {
            if (Fighter == null) Fighter = GetComponentInParent<Fighter>();
            if (Animator == null && VisualRoot != null) Animator = VisualRoot.GetComponentInChildren<Animator>(true);
            Fighter.Threw += _ => Trigger(PunchId);
            Fighter.Hit += f => { if (!f.IsSoaked) Trigger(ScaredId); };
            _phase = Random.value * 10f;
            _mpb = new MaterialPropertyBlock();
            _renderers = VisualRoot != null ? VisualRoot.GetComponentsInChildren<Renderer>(true) : new Renderer[0];
            _baseColours = new Color[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                var m = _renderers[i].sharedMaterial;
                _baseColours[i] = m != null && m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId) : Color.white;
            }
            if (SwimRing != null) _ringPos = SwimRing.localPosition;
        }

        public void PlayVictory() => Trigger(VictoryId);
        public void PlayDefeat() => Trigger(DefeatId);

        void Trigger(int id)
        {
            if (Animator != null && Animator.isActiveAndEnabled && Animator.runtimeAnimatorController != null && Has(id)) Animator.SetTrigger(id);
        }

        bool Has(int id)
        {
            foreach (var p in Animator.parameters) if (p.nameHash == id) return true;
            return false;
        }

        void LateUpdate()
        {
            var s = Fighter.S;
            if (Animator != null && Animator.isActiveAndEnabled && Animator.runtimeAnimatorController != null)
            {
                if (Has(SpeedId)) Animator.SetFloat(SpeedId, Fighter.IsSliding ? 0f : Fighter.PlanarSpeed / Mathf.Max(0.01f, Fighter.RunSpeed));
                if (Has(GroundedId)) Animator.SetBool(GroundedId, Fighter.IsGrounded || Fighter.IsSliding || Fighter.IsSoaked);
                if (Has(DownId)) Animator.SetBool(DownId, Fighter.IsSoaked);
                if (Has(SitId)) Animator.SetBool(SitId, Fighter.IsSliding);
            }
            if (VisualRoot == null) return;

            // dodge: a quick forward roll
            if (s.DodgeTimer > 0)
            {
                float k = 1f - s.DodgeTimer / Fighter.DodgeSeconds;
                VisualRoot.localPosition = new Vector3(0, 0.55f + Mathf.Sin(k * Mathf.PI) * 0.15f, 0);
                VisualRoot.localRotation = Quaternion.AngleAxis(k * 360f, Vector3.right);
                VisualRoot.localPosition -= VisualRoot.localRotation * new Vector3(0, 0.55f, 0);
            }
            else
            {
                VisualRoot.localPosition = Vector3.zero;
                float lean = Fighter.IsSliding ? -18f : Mathf.Clamp01(Fighter.PlanarSpeed / Fighter.RunSpeed) * 8f;
                VisualRoot.localRotation = Quaternion.Euler(lean, 0, 0);
            }

            // protected after coming back: blink
            bool show = s.Shield <= 0 || Mathf.Repeat(Time.time * 8f, 1f) < 0.6f;
            foreach (var r in _renderers) if (r != null && r.enabled != show) r.enabled = show;

            // swim ring bobs in the water
            if (SwimRing != null)
            {
                float bob = Fighter.InWater ? Mathf.Sin((Time.time + _phase) * 3f) * 0.05f + 0.12f : 0f;
                SwimRing.localPosition = _ringPos + Vector3.up * bob;
            }

            // wet look
            float wet = Mathf.Clamp01(s.Wet / (float)Fighter.HitsToSoak + (Fighter.InWater ? 0.34f : 0f));
            if (Mathf.Abs(wet - _wetShown) > 0.01f)
            {
                _wetShown = Mathf.MoveTowards(_wetShown < 0 ? wet : _wetShown, wet, Time.deltaTime * 2f);
                for (int i = 0; i < _renderers.Length; i++)
                {
                    var r = _renderers[i]; if (r == null) continue;
                    r.GetPropertyBlock(_mpb);
                    _mpb.SetColor(BaseColorId, Color.Lerp(_baseColours[i], _baseColours[i] * new Color(0.72f, 0.8f, 0.95f, 1f), _wetShown));
                    _mpb.SetFloat(SmoothId, Mathf.Lerp(0.15f, 0.85f, _wetShown));
                    r.SetPropertyBlock(_mpb);
                }
            }
            if (Drips != null)
            {
                var em = Drips.emission;
                em.rateOverTime = s.Wet <= 0 ? 0f : 5f + s.Wet * 9f;
                if (s.Wet > 0 && !Drips.isPlaying) Drips.Play();
            }
        }
    }
}

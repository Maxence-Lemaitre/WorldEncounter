using UnityEngine;

namespace DarkWater
{
    /// <summary>
    /// Fond l'eau vers un autre profil (calme -> tempête, zone maudite...).
    /// Exemple : GetComponent&lt;WaterMoodBlender&gt;().TransitionTo(stormProfile, 8f);
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(WaterSurface))]
    public sealed class WaterMoodBlender : MonoBehaviour
    {
        [SerializeField] private AnimationCurve easing = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        private WaterSurface _surface;
        private WaterState _from;
        private WaterState _to;
        private float _duration;
        private float _elapsed;
        private bool _running;

        public bool IsTransitioning => _running;

        private void Awake() => _surface = GetComponent<WaterSurface>();

        public void TransitionTo(WaterProfile target, float seconds)
        {
            if (target == null) return;
            if (_surface == null) _surface = GetComponent<WaterSurface>();
            if (seconds <= 0.01f) { _surface.Apply(target.state); _running = false; return; }
            _from = _surface.CurrentState;
            _to = target.state;
            _duration = seconds;
            _elapsed = 0f;
            _running = true;
        }

        private void Update()
        {
            if (!_running) return;
            _elapsed += Time.deltaTime;
            float t = easing.Evaluate(Mathf.Clamp01(_elapsed / _duration));
            WaterState s = WaterState.Lerp(_from, _to, t);
            _surface.Apply(s);
            if (_elapsed >= _duration) _running = false;
        }
    }
}

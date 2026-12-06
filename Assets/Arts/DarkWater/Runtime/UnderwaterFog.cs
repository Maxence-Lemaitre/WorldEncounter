using UnityEngine;

namespace DarkWater
{
    /// <summary>
    /// Quand la caméra passe sous la surface : brouillard dense teinté par l'eau.
    /// À mettre sur la caméra. Restaure le brouillard d'origine en sortant de l'eau.
    /// </summary>
    // Exécuté après ProceduralDistanceFog et DayNightCycle (qui réécrivent le brouillard à chaque frame) : sous l'eau, c'est lui qui gagne.
    [DefaultExecutionOrder(500)]
    [RequireComponent(typeof(Camera))]
    public sealed class UnderwaterFog : MonoBehaviour
    {
        [SerializeField, Min(0.001f)] private float density = 0.09f;
        [SerializeField, Range(0f, 1f)] private float colorMix = 0.7f;

        private bool _underwater;
        private bool _savedFog;
        private Color _savedColor;
        private FogMode _savedMode;
        private float _savedDensity;

        private void LateUpdate()
        {
            WaterSurface water = WaterSurface.Instance;
            if (water == null) return;

            Vector3 p = transform.position;
            bool under = p.y < water.SampleHeight(p.x, p.z) - 0.05f;
            if (under) Enter(water.CurrentState);
            else if (_underwater) Exit();
        }

        private void Enter(in WaterState s)
        {
            if (!_underwater)
            {
                _underwater = true;
                _savedFog = RenderSettings.fog;
                _savedColor = RenderSettings.fogColor;
                _savedMode = RenderSettings.fogMode;
                _savedDensity = RenderSettings.fogDensity;
            }
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = density;
            RenderSettings.fogColor = Color.Lerp(s.deepColor, s.shallowColor, colorMix);
        }

        private void Exit()
        {
            _underwater = false;
            RenderSettings.fog = _savedFog;
            RenderSettings.fogColor = _savedColor;
            RenderSettings.fogMode = _savedMode;
            RenderSettings.fogDensity = _savedDensity;
        }

        private void OnDisable()
        {
            if (_underwater) Exit();
        }
    }
}

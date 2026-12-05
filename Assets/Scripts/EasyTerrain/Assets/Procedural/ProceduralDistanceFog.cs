using UnityEngine;

namespace EasyTerrain.Procedural
{
    /// <summary>
    /// Masque la limite d'affichage du monde : brume exponentielle qui devient opaque juste avant le bord des
    /// chunks chargés, et plan de coupe de la caméra aligné sur ce bord. Ajouté automatiquement par le streamer.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProceduralDistanceFog : MonoBehaviour
    {
        #region Données
        [SerializeField] private ProceduralWorldSettings settings;
        [SerializeField] private Camera targetCamera;

        private float _lastRadius = -1f;
        private Color _lastColor;
        private Material _skyInstance;
        #endregion

        #region Cycle de vie
        private void Awake()
        {
            if (settings == null)
            {
                var streamer = GetComponent<ProceduralTerrainStreamer>();
                if (streamer != null) settings = streamer.Settings;
            }
        }

        private void LateUpdate() => Apply();

        public void Configure(ProceduralWorldSettings worldSettings) { settings = worldSettings; Apply(); }
        #endregion

        #region Application
        private void Apply()
        {
            if (settings == null || !settings.distanceFog) return;

            // Distance garantie : le joueur est au pire dans le coin de son chunk, donc le bord chargé est au moins à N chunks.
            float loadedRadius = settings.viewDistanceChunks * settings.chunkSize;
            if (Mathf.Approximately(loadedRadius, _lastRadius) && settings.fogColor == _lastColor) { ApplyCamera(loadedRadius); return; }
            _lastRadius = loadedRadius;
            _lastColor = settings.fogColor;

            // Brume exp² : opacité ~98 % à la distance "fogFullDistanceRatio" du rayon chargé.
            float fullDistance = Mathf.Max(50f, loadedRadius * Mathf.Clamp(settings.fogFullDistanceRatio, 0.3f, 1f));
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 1.98f / fullDistance;
            RenderSettings.fogColor = settings.fogColor;
            ApplySkyGround();
            ApplyCamera(loadedRadius);
        }

        /// <summary>Le sol du ciel procédural (sous l'horizon) prend la couleur de la brume : plus de bande sombre à la jonction.</summary>
        private void ApplySkyGround()
        {
            Material sky = RenderSettings.skybox;
            if (sky == null || !sky.HasProperty("_GroundColor")) return;
            if (_skyInstance == null)
            {
                _skyInstance = new Material(sky) { name = sky.name + " (brume)" };
                RenderSettings.skybox = _skyInstance;
            }
            _skyInstance.SetColor("_GroundColor", settings.fogColor);
        }

        private void OnDestroy()
        {
            if (_skyInstance != null) Destroy(_skyInstance);
        }

        private void ApplyCamera(float loadedRadius)
        {
            Camera cam = targetCamera != null ? targetCamera : Camera.main;
            if (cam == null) return;
            targetCamera = cam;
            cam.farClipPlane = loadedRadius;
        }
        #endregion
    }
}

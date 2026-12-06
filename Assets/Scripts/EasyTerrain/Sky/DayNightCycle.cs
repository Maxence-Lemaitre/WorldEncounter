using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace EasyTerrain.Sky
{
    /// <summary>États possibles du cycle. Ajouter une valeur ici ne suffit pas : il faut aussi un look associé dans DayNightCycle.</summary>
    public enum DayNightState { Day, Night }

    /// <summary>
    /// Système jour / nuit : deux panoramas fondus (shader EasyTerrain/DayNightSkybox), lumière directionnelle,
    /// ambiance, brume et post-process pilotés ensemble. Le passage d'un état à l'autre se fait en fondu, en traversant
    /// un look intermédiaire "crépuscule". Une touche de debug (N par défaut) bascule l'état.
    /// </summary>
    [DefaultExecutionOrder(200)]   // après ProceduralDistanceFog : c'est ce script qui décide de la couleur de brume
    [DisallowMultipleComponent]
    public sealed class DayNightCycle : MonoBehaviour
    {
        #region Types
        /// <summary>Tout ce qui change entre le jour, le crépuscule et la nuit.</summary>
        [Serializable]
        public sealed class Look
        {
            [Header("Lumière directionnelle (soleil ou lune)")]
            public Color lightColor = Color.white;
            [Min(0f)] public float lightIntensity = 1f;
            [Tooltip("Azimut de la source (degrés). 0 = vers +Z. Doit correspondre à la position du soleil / de la lune dans le panorama.")]
            [Range(-180f, 180f)] public float sourceAzimuth = -145f;
            [Tooltip("Hauteur de la source au-dessus de l'horizon (degrés).")]
            [Range(-10f, 90f)] public float sourceElevation = 32f;

            [Header("Ambiance")]
            public Color ambientSky = new Color(0.45f, 0.55f, 0.70f);
            public Color ambientEquator = new Color(0.45f, 0.47f, 0.45f);
            public Color ambientGround = new Color(0.22f, 0.20f, 0.17f);
            [Tooltip("Couleur de la brume : à régler proche de la couleur du ciel à l'horizon.")]
            public Color fogColor = new Color(0.72f, 0.72f, 0.68f);

            [Header("Post-process")]
            public float postExposure = 0f;
            [Range(-100f, 100f)] public float saturation = 0f;
            [Range(-100f, 100f)] public float contrast = 0f;
            public Color colorFilter = Color.white;
            [Range(-100f, 100f)] public float temperature = 0f;
            [Min(0f)] public float bloomIntensity = 0.3f;
            public Color bloomTint = Color.white;
            [Range(0f, 1f)] public float vignetteIntensity = 0.2f;

            public Look Clone() => (Look)MemberwiseClone();

            /// <summary>Interpole deux looks dans "into" (aucune allocation).</summary>
            public static void Lerp(Look a, Look b, float t, Look into)
            {
                into.lightColor = Color.Lerp(a.lightColor, b.lightColor, t);
                into.lightIntensity = Mathf.Lerp(a.lightIntensity, b.lightIntensity, t);
                into.sourceAzimuth = Mathf.LerpAngle(a.sourceAzimuth, b.sourceAzimuth, t);
                into.sourceElevation = Mathf.Lerp(a.sourceElevation, b.sourceElevation, t);
                into.ambientSky = Color.Lerp(a.ambientSky, b.ambientSky, t);
                into.ambientEquator = Color.Lerp(a.ambientEquator, b.ambientEquator, t);
                into.ambientGround = Color.Lerp(a.ambientGround, b.ambientGround, t);
                into.fogColor = Color.Lerp(a.fogColor, b.fogColor, t);
                into.postExposure = Mathf.Lerp(a.postExposure, b.postExposure, t);
                into.saturation = Mathf.Lerp(a.saturation, b.saturation, t);
                into.contrast = Mathf.Lerp(a.contrast, b.contrast, t);
                into.colorFilter = Color.Lerp(a.colorFilter, b.colorFilter, t);
                into.temperature = Mathf.Lerp(a.temperature, b.temperature, t);
                into.bloomIntensity = Mathf.Lerp(a.bloomIntensity, b.bloomIntensity, t);
                into.bloomTint = Color.Lerp(a.bloomTint, b.bloomTint, t);
                into.vignetteIntensity = Mathf.Lerp(a.vignetteIntensity, b.vignetteIntensity, t);
            }
        }
        #endregion

        #region Références
        [Header("Références")]
        [Tooltip("Matériau du ciel (shader EasyTerrain/DayNightSkybox).")]
        [SerializeField] private Material skyMaterial;
        [Tooltip("Lumière directionnelle principale. Vide : la première lumière directionnelle de la scène.")]
        [SerializeField] private Light sun;
        [Tooltip("Volume global du post-process (profil : Bloom, Tonemapping, Color Adjustments, Vignette...).")]
        [SerializeField] private Volume postProcessVolume;
        #endregion

        #region Réglages
        [Header("États")]
        [SerializeField] private DayNightState startState = DayNightState.Day;
        [Tooltip("Durée du fondu entre deux états, en secondes.")]
        [SerializeField, Min(0.1f)] private float fadeDuration = 8f;
        [Tooltip("Rotation du ciel (degrés). Fait tourner les deux panoramas et la direction de la lumière.")]
        [SerializeField, Range(0f, 360f)] private float skyRotation = 0f;

        [Header("Looks")]
        [SerializeField] private Look day = new Look { lightColor = new Color(1f, 0.957f, 0.84f), lightIntensity = 1.1f, saturation = 8f, contrast = 8f, bloomIntensity = 0.35f, vignetteIntensity = 0.18f };
        [Tooltip("Look intermédiaire, atteint au milieu du fondu (aube / crépuscule).")]
        [SerializeField] private Look twilight = new Look
        {
            lightColor = new Color(1f, 0.52f, 0.28f), lightIntensity = 0.55f, sourceAzimuth = -145f, sourceElevation = 10f,
            ambientSky = new Color(0.30f, 0.26f, 0.38f), ambientEquator = new Color(0.34f, 0.24f, 0.22f), ambientGround = new Color(0.12f, 0.09f, 0.09f),
            fogColor = new Color(0.52f, 0.34f, 0.30f),
            postExposure = -0.2f, saturation = 12f, contrast = 12f, colorFilter = new Color(1f, 0.9f, 0.85f), temperature = 18f,
            bloomIntensity = 0.6f, bloomTint = new Color(1f, 0.75f, 0.55f), vignetteIntensity = 0.28f
        };
        [SerializeField] private Look night = new Look
        {
            lightColor = new Color(0.45f, 0.55f, 0.95f), lightIntensity = 0.35f, sourceAzimuth = -143f, sourceElevation = 35f,
            ambientSky = new Color(0.09f, 0.12f, 0.26f), ambientEquator = new Color(0.07f, 0.09f, 0.17f), ambientGround = new Color(0.03f, 0.035f, 0.06f),
            fogColor = new Color(0.04f, 0.04f, 0.09f),
            postExposure = 0.5f, saturation = -15f, contrast = 18f, colorFilter = new Color(0.8f, 0.88f, 1f), temperature = -22f,
            bloomIntensity = 0.9f, bloomTint = new Color(0.6f, 0.7f, 1f), vignetteIntensity = 0.38f
        };

        [Header("Ciel")]
        [SerializeField, Range(0f, 4f)] private float dayExposure = 1f;
        [SerializeField, Range(0f, 4f)] private float nightExposure = 1.2f;

        [Header("Cycle automatique (optionnel)")]
        [SerializeField] private bool autoCycle = false;
        [Tooltip("Temps passé dans chaque état avant de repartir (secondes), fondu non compris.")]
        [SerializeField, Min(1f)] private float holdDuration = 120f;

        [Header("Debug")]
        [SerializeField] private bool debugKeyEnabled = true;
        [SerializeField] private Key debugToggleKey = Key.N;
        [Tooltip("Affiche l'état et le fondu en haut à gauche (éditeur et builds de développement).")]
        [SerializeField] private bool showDebugLabel = true;
        #endregion

        #region État interne
        private static readonly int BlendId = Shader.PropertyToID("_Blend");
        private static readonly int RotationId = Shader.PropertyToID("_Rotation");
        private static readonly int DayExposureId = Shader.PropertyToID("_DayExposure");
        private static readonly int NightExposureId = Shader.PropertyToID("_NightExposure");

        private readonly Look _current = new Look();
        private Material _skyInstance;
        private float _blend;                       // 0 = jour, 1 = nuit
        private float _targetBlend;
        private float _holdTimer;
        private DayNightState _state;
        private ColorAdjustments _colorAdjustments;
        private Bloom _bloom;
        private Vignette _vignette;
        private WhiteBalance _whiteBalance;
        #endregion

        #region API
        /// <summary>État visé (pendant un fondu, l'état d'arrivée).</summary>
        public DayNightState State => _state;
        /// <summary>0 = plein jour, 1 = pleine nuit.</summary>
        public float NightBlend => _blend;
        public bool IsFading => !Mathf.Approximately(_blend, _targetBlend);
        public event Action<DayNightState> StateChanged;

        /// <summary>Passe à un état, en fondu (ou immédiatement).</summary>
        public void SetState(DayNightState state, bool instant = false)
        {
            _state = state;
            _targetBlend = state == DayNightState.Night ? 1f : 0f;
            _holdTimer = 0f;
            if (instant) _blend = _targetBlend;
            StateChanged?.Invoke(state);
        }

        public void Toggle() => SetState(_state == DayNightState.Day ? DayNightState.Night : DayNightState.Day);
        #endregion

        #region Cycle de vie Unity
        private void Awake()
        {
            if (sun == null) sun = FindSun();
            if (skyMaterial != null)
            {
                _skyInstance = new Material(skyMaterial) { name = skyMaterial.name + " (runtime)" };
                RenderSettings.skybox = _skyInstance;
            }
            CachePostProcess();
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            SetState(startState, true);
        }

        private void OnDestroy()
        {
            if (_skyInstance != null) Destroy(_skyInstance);
        }

#if !UNITY_EDITOR
        private float _lastAppliedBlend = -1f;
#endif

        private void Update()
        {
            HandleInput();
            Advance(Time.unscaledDeltaTime);
#if UNITY_EDITOR
            Apply();   // éditeur : les réglages se retouchent en direct dans l'Inspector
#else
            // Build : rien à recalculer quand le ciel est stable (économise la lumière, la brume, le ciel et le post-process).
            if (!Mathf.Approximately(_blend, _lastAppliedBlend)) { Apply(); _lastAppliedBlend = _blend; }
#endif
        }
        #endregion

        #region Logique
        private void HandleInput()
        {
            if (!debugKeyEnabled) return;
            Keyboard kb = Keyboard.current;
            if (kb != null && kb[debugToggleKey].wasPressedThisFrame) Toggle();
        }

        private void Advance(float dt)
        {
            if (IsFading)
            {
                _blend = Mathf.MoveTowards(_blend, _targetBlend, dt / fadeDuration);
                return;
            }
            if (!autoCycle) return;
            _holdTimer += dt;
            if (_holdTimer >= holdDuration) Toggle();
        }

        /// <summary>Applique le look courant à la lumière, à l'ambiance, à la brume, au ciel et au post-process.</summary>
        private void Apply()
        {
            // Courbe douce : le fondu accélère au milieu puis ralentit près des états stables.
            float t = Mathf.SmoothStep(0f, 1f, _blend);
            if (t < 0.5f) Look.Lerp(day, twilight, t * 2f, _current);
            else Look.Lerp(twilight, night, t * 2f - 1f, _current);

            ApplyLight();
            ApplyEnvironment();
            ApplySky(t);
            ApplyPostProcess();
        }

        private void ApplyLight()
        {
            if (sun == null) return;
            float az = (_current.sourceAzimuth + skyRotation) * Mathf.Deg2Rad;
            float el = _current.sourceElevation * Mathf.Deg2Rad;
            var towardSource = new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el));
            sun.transform.rotation = Quaternion.LookRotation(-towardSource);
            sun.color = _current.lightColor;
            sun.intensity = _current.lightIntensity;
            sun.enabled = _current.lightIntensity > 0.001f;
        }

        private void ApplyEnvironment()
        {
            RenderSettings.ambientSkyColor = _current.ambientSky;
            RenderSettings.ambientEquatorColor = _current.ambientEquator;
            RenderSettings.ambientGroundColor = _current.ambientGround;
            RenderSettings.fogColor = _current.fogColor;
        }

        private void ApplySky(float t)
        {
            Material m = _skyInstance != null ? _skyInstance : skyMaterial;
            if (m == null) return;
            m.SetFloat(BlendId, t);
            m.SetFloat(RotationId, skyRotation);
            m.SetFloat(DayExposureId, dayExposure);
            m.SetFloat(NightExposureId, nightExposure);
        }

        private void ApplyPostProcess()
        {
            if (_colorAdjustments != null)
            {
                _colorAdjustments.postExposure.Override(_current.postExposure);
                _colorAdjustments.saturation.Override(_current.saturation);
                _colorAdjustments.contrast.Override(_current.contrast);
                _colorAdjustments.colorFilter.Override(_current.colorFilter);
            }
            if (_whiteBalance != null) _whiteBalance.temperature.Override(_current.temperature);
            if (_bloom != null)
            {
                _bloom.intensity.Override(_current.bloomIntensity);
                _bloom.tint.Override(_current.bloomTint);
            }
            if (_vignette != null) _vignette.intensity.Override(_current.vignetteIntensity);
        }

        private void CachePostProcess()
        {
            if (postProcessVolume == null) return;
            VolumeProfile profile = postProcessVolume.profile;   // copie d'exécution : l'asset du projet n'est jamais modifié
            profile.TryGet(out _colorAdjustments);
            profile.TryGet(out _whiteBalance);
            profile.TryGet(out _bloom);
            profile.TryGet(out _vignette);
        }

        private static Light FindSun()
        {
            foreach (Light l in FindObjectsByType<Light>())
                if (l.type == LightType.Directional) return l;
            return null;
        }
        #endregion

        #region Debug
#if UNITY_EDITOR || UNITY_ENABLE_CHECKS
        private void OnGUI()
        {
            if (!showDebugLabel) return;
            string fade = IsFading ? " (fondu " + Mathf.RoundToInt(_blend * 100f) + " % nuit)" : "";
            GUI.Label(new Rect(10f, 10f, 420f, 24f), "Jour/Nuit : " + _state + fade + "   [" + debugToggleKey + "]");
        }
#endif
        #endregion
    }
}

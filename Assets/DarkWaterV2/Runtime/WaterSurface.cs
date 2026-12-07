using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace DarkWater
{
    /// <summary>
    /// Pilote le matériau de l'océan : instancie le matériau, pousse l'état (WaterState) dans le shader
    /// et écrit l'horloge globale. Le Y du transform = niveau de la mer.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class WaterSurface : MonoBehaviour
    {
        private static readonly int TimeId = Shader.PropertyToID("_DarkWaterTime");
        private static readonly int ShallowId = Shader.PropertyToID("_ShallowColor");
        private static readonly int DeepId = Shader.PropertyToID("_DeepColor");
        private static readonly int ScatterId = Shader.PropertyToID("_ScatterColor");
        private static readonly int CrestId = Shader.PropertyToID("_CrestColor");
        private static readonly int FoamColId = Shader.PropertyToID("_FoamColor");
        private static readonly int GlowColId = Shader.PropertyToID("_GlowColor");
        private static readonly int WaveAId = Shader.PropertyToID("_WaveA");
        private static readonly int WaveBId = Shader.PropertyToID("_WaveB");
        private static readonly int WaveCId = Shader.PropertyToID("_WaveC");
        private static readonly int WaveDId = Shader.PropertyToID("_WaveD");
        private static readonly int AmplitudeId = Shader.PropertyToID("_Amplitude");
        private static readonly int SpeedId = Shader.PropertyToID("_WaveSpeed");
        private static readonly int AbsDepthId = Shader.PropertyToID("_AbsorptionDepth");
        private static readonly int ClarityId = Shader.PropertyToID("_Clarity");
        private static readonly int DetailId = Shader.PropertyToID("_DetailStrength");
        private static readonly int CausticsId = Shader.PropertyToID("_CausticsIntensity");
        private static readonly int FoamIntId = Shader.PropertyToID("_FoamIntensity");
        private static readonly int CrestThrId = Shader.PropertyToID("_CrestFoamThreshold");
        private static readonly int GlowIntId = Shader.PropertyToID("_GlowIntensity");

        /// <summary>Océan actif (pour la flottaison, le brouillard sous-marin...).</summary>
        public static WaterSurface Instance { get; private set; }

        [SerializeField] private Material sourceMaterial;
        [SerializeField] private WaterProfile profile;

        private Material _runtimeMaterial;
        private WaterState _state;
        private bool _hasState;

        /// <summary>Matériau instancié, partagé par tous les niveaux du clipmap.</summary>
        public Material RuntimeMaterial => _runtimeMaterial;
        public WaterState CurrentState => _state;
        public float SeaLevel => transform.position.y;

        public void SetProfile(WaterProfile newProfile)
        {
            profile = newProfile;
            if (profile != null) Apply(profile.state);
        }

        /// <summary>Pousse un état dans le matériau (appelé aussi par WaterMoodBlender à chaque frame de fondu).</summary>
        public void Apply(in WaterState s)
        {
            _state = s;
            _hasState = true;
            if (_runtimeMaterial == null) return;
            Material m = _runtimeMaterial;
            m.SetColor(ShallowId, s.shallowColor);
            m.SetColor(DeepId, s.deepColor);
            m.SetColor(ScatterId, s.scatterColor);
            m.SetColor(CrestId, s.crestColor);
            m.SetColor(FoamColId, s.foamColor);
            m.SetColor(GlowColId, s.glowColor);
            m.SetVector(WaveAId, s.waveA);
            m.SetVector(WaveBId, s.waveB);
            m.SetVector(WaveCId, s.waveC);
            m.SetVector(WaveDId, s.waveD);
            m.SetFloat(AmplitudeId, s.amplitude);
            m.SetFloat(SpeedId, s.waveSpeed);
            m.SetFloat(AbsDepthId, s.absorptionDepth);
            m.SetFloat(ClarityId, s.clarity);
            m.SetFloat(DetailId, s.detailStrength);
            m.SetFloat(CausticsId, s.causticsIntensity);
            m.SetFloat(FoamIntId, s.foamIntensity);
            m.SetFloat(CrestThrId, s.crestFoamThreshold);
            m.SetFloat(GlowIntId, s.glowIntensity);
        }

        /// <summary>Hauteur monde de la surface en (x, z), même calcul que le shader.</summary>
        public float SampleHeight(float x, float z)
        {
            WaterState s = _state;
            s.amplitude *= WaterZoneManager.WaveScaleAt(x, z);
            return SeaLevel + GerstnerWaves.SampleHeight(s, x, z, WaterClock.Now);
        }

        private void OnEnable()
        {
            Instance = this;
            BuildMaterial();
            if (profile != null) Apply(profile.state);
            else if (!_hasState) Apply(WaterPresets.DarkSea());
#if UNITY_EDITOR
            EditorApplication.update += EditorTick;
#endif
        }

        private void OnDisable()
        {
#if UNITY_EDITOR
            EditorApplication.update -= EditorTick;
#endif
            if (Instance == this) Instance = null;
            if (_runtimeMaterial != null)
            {
                if (Application.isPlaying) Destroy(_runtimeMaterial); else DestroyImmediate(_runtimeMaterial);
                _runtimeMaterial = null;
            }
        }

        private void BuildMaterial()
        {
            if (sourceMaterial == null) { Debug.LogWarning("[DarkWater] WaterSurface : sourceMaterial manquant.", this); return; }
            _runtimeMaterial = new Material(sourceMaterial) { name = sourceMaterial.name + " (Runtime)", hideFlags = HideFlags.HideAndDontSave };
        }

        private void Update()
        {
            Shader.SetGlobalFloat(TimeId, WaterClock.Now);
        }

#if UNITY_EDITOR
        // Anime l'eau dans la Scene view hors Play.
        private double _lastRepaint;
        private void EditorTick()
        {
            if (Application.isPlaying) return;
            Shader.SetGlobalFloat(TimeId, WaterClock.Now);
            double now = EditorApplication.timeSinceStartup;
            if (now - _lastRepaint > 0.033) { _lastRepaint = now; SceneView.RepaintAll(); }
        }

        private void OnValidate()
        {
            if (_runtimeMaterial != null && profile != null) Apply(profile.state);
        }
#endif
    }
}

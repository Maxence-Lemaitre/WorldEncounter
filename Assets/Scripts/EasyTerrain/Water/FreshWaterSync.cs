using DarkWater;
using UnityEngine;

namespace EasyTerrain.Water
{
    /// <summary>
    /// Une seule eau pour tout le monde : le matériau de l'eau douce (rivières, étangs, lacs : maillages posés par le streamer
    /// sur le relief) reprend les couleurs et le rendu de l'océan DarkWater, mais en variante "courant" (_FLOW_ON) :
    /// pas de houle, ondulations et écume qui suivent le courant (direction et vitesse lues dans les couleurs de sommets).
    /// La recopie se fait quelques fois par seconde seulement : le fondu d'ambiance de l'océan est lent.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class FreshWaterSync : MonoBehaviour
    {
        private static readonly int[] ColorIds =
        {
            Shader.PropertyToID("_ShallowColor"), Shader.PropertyToID("_DeepColor"), Shader.PropertyToID("_ScatterColor"),
            Shader.PropertyToID("_CrestColor"), Shader.PropertyToID("_FoamColor")
        };
        private static readonly int[] FloatIds =
        {
            Shader.PropertyToID("_Smoothness"), Shader.PropertyToID("_ReflectionStrength"), Shader.PropertyToID("_DetailStrength"),
            Shader.PropertyToID("_FoamIntensity"), Shader.PropertyToID("_RefractionStrength")
        };
        private static readonly int ClarityId = Shader.PropertyToID("_Clarity");
        private static readonly int AbsorptionDepthId = Shader.PropertyToID("_AbsorptionDepth");
        private static readonly int EdgeSoftnessId = Shader.PropertyToID("_EdgeSoftness");
        private static readonly int UseFlowId = Shader.PropertyToID("_UseFlow");
        private static readonly int FlowSpeedId = Shader.PropertyToID("_FlowSpeed");
        private const string FlowKeyword = "_FLOW_ON";

        [Tooltip("Matériau d'eau douce (même shader DarkWater/Ocean). C'est celui assigné au streamer (freshWaterMaterial).")]
        [SerializeField] private Material freshWaterMaterial;
        [Tooltip("Visibilité dans l'eau douce (m) : plus petit = eau plus opaque et plus colorée.")]
        [SerializeField, Min(0.2f)] private float clarity = 0.9f;
        [Tooltip("Profondeur (m) à laquelle l'eau douce atteint sa couleur profonde.")]
        [SerializeField, Min(0.2f)] private float absorptionDepth = 8f;
        [Tooltip("Vitesse du courant pour une vitesse relative de 1 (m/s). Les rivières lentes (plaine) sont plus lentes automatiquement.")]
        [SerializeField, Range(0.5f, 10f)] private float flowSpeed = 3.5f;
        [Tooltip("Douceur du bord de l'eau (m) : plus grand = rive qui se fond progressivement, sans dents de scie.")]
        [SerializeField, Range(0.05f, 2f)] private float edgeSoftness = 0.7f;
        [Tooltip("Intervalle de recopie des réglages de l'océan (s).")]
        [SerializeField, Min(0.02f)] private float syncInterval = 0.15f;

        private WaterSurface _ocean;
        private float _nextSync;

        private void OnEnable() => _nextSync = 0f;

        private void LateUpdate()
        {
            if (freshWaterMaterial == null || Time.unscaledTime < _nextSync) return;
            if (_ocean == null) _ocean = GetComponent<WaterSurface>();
            Material source = _ocean != null ? _ocean.RuntimeMaterial : null;
            if (source == null || source.shader != freshWaterMaterial.shader) return;
            _nextSync = Time.unscaledTime + syncInterval;

            Material m = freshWaterMaterial;
            for (int i = 0; i < ColorIds.Length; i++) m.SetColor(ColorIds[i], source.GetColor(ColorIds[i]));
            for (int i = 0; i < FloatIds.Length; i++) m.SetFloat(FloatIds[i], source.GetFloat(FloatIds[i]));
            m.SetFloat(ClarityId, clarity);
            m.SetFloat(AbsorptionDepthId, absorptionDepth);
            m.SetFloat(FlowSpeedId, flowSpeed);
            m.SetFloat(EdgeSoftnessId, edgeSoftness);
            m.SetFloat(UseFlowId, 1f);
            if (!m.IsKeywordEnabled(FlowKeyword)) m.EnableKeyword(FlowKeyword);
        }
    }
}

using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace DarkWater
{
    /// <summary>
    /// Envoie les WaterZone au shader (8 max : les plus proches de la caméra, triées par priorité).
    /// À mettre sur l'objet Ocean.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class WaterZoneManager : MonoBehaviour
    {
        private const int MaxZones = 8;
        private static readonly int CountId = Shader.PropertyToID("_DarkWaterZoneCount");
        private static readonly int ShapeId = Shader.PropertyToID("_DarkWaterZoneShape");
        private static readonly int ParamId = Shader.PropertyToID("_DarkWaterZoneParam");
        private static readonly int ShallowId = Shader.PropertyToID("_DarkWaterZoneShallow");
        private static readonly int DeepId = Shader.PropertyToID("_DarkWaterZoneDeep");
        private static readonly int MiscId = Shader.PropertyToID("_DarkWaterZoneMisc");
        private static readonly int GlowId = Shader.PropertyToID("_DarkWaterZoneGlow");

        [Tooltip("Zones plus loin que ça de la caméra sont ignorées.")]
        [SerializeField, Min(10f)] private float maxDistance = 1500f;
        [Tooltip("Caméra de référence. Vide = Camera.main (Scene view hors Play).")]
        [SerializeField] private Camera referenceCamera;

        private static readonly Vector4[] Shape = new Vector4[MaxZones];
        private static readonly Vector4[] Param = new Vector4[MaxZones];
        private static readonly Vector4[] Shallow = new Vector4[MaxZones];
        private static readonly Vector4[] Deep = new Vector4[MaxZones];
        private static readonly Vector4[] Misc = new Vector4[MaxZones];
        private static readonly Vector4[] Glow = new Vector4[MaxZones];

        // Sélection de la frame courante (réutilisée pour éviter toute allocation).
        private static readonly WaterZone[] Picked = new WaterZone[MaxZones];
        private static readonly float[] PickedDist = new float[MaxZones];
        private static int _pickedCount;

        private void OnDisable()
        {
            _pickedCount = 0;
            Shader.SetGlobalFloat(CountId, 0f);
        }

        private void LateUpdate()
        {
            Vector3 camPos = ResolveCameraPosition();
            SelectNearest(camPos);
            SortByPriority();

            for (int i = 0; i < _pickedCount; i++)
                Picked[i].Pack(i, Shape, Param, Shallow, Deep, Misc, Glow);

            Shader.SetGlobalFloat(CountId, _pickedCount);
            Shader.SetGlobalVectorArray(ShapeId, Shape);
            Shader.SetGlobalVectorArray(ParamId, Param);
            Shader.SetGlobalVectorArray(ShallowId, Shallow);
            Shader.SetGlobalVectorArray(DeepId, Deep);
            Shader.SetGlobalVectorArray(MiscId, Misc);
            Shader.SetGlobalVectorArray(GlowId, Glow);
        }

        /// <summary>Facteur de hauteur de vagues à la position (x, z) (même logique que le vertex shader).</summary>
        public static float WaveScaleAt(float x, float z)
        {
            float scale = 1f;
            for (int i = 0; i < _pickedCount; i++)
                scale = Mathf.Lerp(scale, Picked[i].WaveScale, Picked[i].Influence(x, z));
            return scale;
        }

        private Vector3 ResolveCameraPosition()
        {
            if (referenceCamera != null) return referenceCamera.transform.position;
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                SceneView sv = SceneView.lastActiveSceneView;
                if (sv != null && sv.camera != null) return sv.camera.transform.position;
            }
#endif
            Camera main = Camera.main;
            return main != null ? main.transform.position : transform.position;
        }

        // Garde les MaxZones zones les plus proches (insertion simple, sans allocation).
        private void SelectNearest(Vector3 camPos)
        {
            _pickedCount = 0;
            var zones = WaterZone.Active;
            float maxSqr = maxDistance * maxDistance;
            for (int i = 0; i < zones.Count; i++)
            {
                WaterZone z = zones[i];
                if (z == null || !z.isActiveAndEnabled || z.Intensity <= 0.001f) continue;
                Vector3 d = z.transform.position - camPos;
                d.y = 0f;
                float sqr = d.sqrMagnitude;
                if (sqr > maxSqr) continue;

                int slot;
                if (_pickedCount < MaxZones) slot = _pickedCount++;
                else
                {
                    int farthest = 0;
                    for (int k = 1; k < MaxZones; k++) if (PickedDist[k] > PickedDist[farthest]) farthest = k;
                    if (sqr >= PickedDist[farthest]) continue;
                    slot = farthest;
                }
                Picked[slot] = z;
                PickedDist[slot] = sqr;
            }
        }

        // Priorité croissante : la zone la plus prioritaire est appliquée en dernier (elle gagne).
        private static void SortByPriority()
        {
            for (int i = 1; i < _pickedCount; i++)
            {
                WaterZone z = Picked[i];
                float dist = PickedDist[i];
                int j = i - 1;
                while (j >= 0 && Picked[j].Priority > z.Priority)
                {
                    Picked[j + 1] = Picked[j];
                    PickedDist[j + 1] = PickedDist[j];
                    j--;
                }
                Picked[j + 1] = z;
                PickedDist[j + 1] = dist;
            }
        }
    }
}

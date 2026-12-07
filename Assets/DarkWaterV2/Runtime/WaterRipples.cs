using UnityEngine;

namespace DarkWater
{
    /// <summary>
    /// Ondulations interactives : simulation d'ondes 2D sur une fenêtre qui suit une cible (joueur ou caméra).
    ///
    ///   WaterRippleEmitter (joueur, barque...) ──► [équation d'onde, RenderTexture 256²] ──► shader de l'eau
    ///                                              fenêtre carrée centrée sur la cible, calée sur les texels
    ///
    /// Actif en Play uniquement. Le shader lit _DarkWaterRipples (normales + écume).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WaterRipples : MonoBehaviour
    {
        private const int MaxEmitters = 8;
        private static readonly int RipplesId = Shader.PropertyToID("_DarkWaterRipples");
        private static readonly int AreaId = Shader.PropertyToID("_DarkWaterRippleArea");

        [Tooltip("Shader Hidden/DarkWater/RippleSim (assigné par le menu de setup ; garde-le assigné pour les builds).")]
        [SerializeField] private Shader simShader;
        [SerializeField] private Transform target;
        [SerializeField, Range(128, 512)] private int resolution = 256;
        [Tooltip("Côté de la fenêtre simulée en mètres. 64 m / 256 px = 0.25 m par texel.")]
        [SerializeField, Min(8f)] private float areaSize = 64f;
        [SerializeField, Range(0.9f, 0.999f)] private float damping = 0.985f;
        [Tooltip("Vitesse de propagation (c², stable jusqu'à 0.5).")]
        [SerializeField, Range(0.05f, 0.5f)] private float waveC2 = 0.35f;
        [SerializeField, Range(30, 120)] private int stepsPerSecond = 60;

        private static readonly int ShiftId = Shader.PropertyToID("_ShiftUV");
        private static readonly int TexelId = Shader.PropertyToID("_Texel");
        private static readonly int C2Id = Shader.PropertyToID("_WaveC2");
        private static readonly int DampId = Shader.PropertyToID("_Damping");
        private static readonly int EmitCountId = Shader.PropertyToID("_EmitCount");
        private static readonly int EmitId = Shader.PropertyToID("_Emit");

        private RenderTexture _a, _b;
        private Material _mat;
        private readonly Vector4[] _emit = new Vector4[MaxEmitters];
        private Vector2Int _centerTexel;
        private bool _hasCenter;
        private float _accum;

        private void OnEnable()
        {
            if (simShader == null) simShader = Shader.Find("Hidden/DarkWater/RippleSim");
            if (simShader == null) { Debug.LogWarning("[DarkWater] WaterRipples : shader RippleSim introuvable.", this); enabled = false; return; }
            _mat = new Material(simShader) { hideFlags = HideFlags.HideAndDontSave };
            _a = CreateRT();
            _b = CreateRT();
            _hasCenter = false;
            _accum = 0f;
        }

        private void OnDisable()
        {
            Shader.SetGlobalVector(AreaId, Vector4.zero);
            if (_a != null) { _a.Release(); Destroy(_a); _a = null; }
            if (_b != null) { _b.Release(); Destroy(_b); _b = null; }
            if (_mat != null) { Destroy(_mat); _mat = null; }
        }

        private RenderTexture CreateRT()
        {
            var rt = new RenderTexture(resolution, resolution, 0, RenderTextureFormat.RGHalf, RenderTextureReadWrite.Linear)
            {
                name = "DarkWaterRipples", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                useMipMap = false, hideFlags = HideFlags.HideAndDontSave
            };
            rt.Create();
            Clear(rt);
            return rt;
        }

        private static void Clear(RenderTexture rt)
        {
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = prev;
        }

        private void LateUpdate()
        {
            WaterSurface water = WaterSurface.Instance;
            if (_mat == null || water == null) return;

            Transform t = target != null ? target : (Camera.main != null ? Camera.main.transform : null);
            if (t == null) return;

            float texelWorld = areaSize / resolution;
            Vector2Int center = new Vector2Int(Mathf.RoundToInt(t.position.x / texelWorld), Mathf.RoundToInt(t.position.z / texelWorld));
            Vector2Int shift = _hasCenter ? center - _centerTexel : Vector2Int.zero;
            _centerTexel = center;
            _hasCenter = true;
            if (Mathf.Abs(shift.x) >= resolution / 2 || Mathf.Abs(shift.y) >= resolution / 2)
            {
                Clear(_a); Clear(_b);
                shift = Vector2Int.zero;
            }

            Vector2 centerWorld = new Vector2(center.x * texelWorld, center.y * texelWorld);
            int emitCount = GatherEmitters(water, centerWorld);

            float texelUV = 1f / resolution;
            _mat.SetFloat(TexelId, texelUV);
            _mat.SetFloat(C2Id, waveC2);
            _mat.SetFloat(DampId, damping);

            _accum = Mathf.Min(_accum + Time.deltaTime * stepsPerSecond, 3f);
            int steps = Mathf.Max(1, Mathf.FloorToInt(_accum));
            _accum -= Mathf.FloorToInt(_accum);

            for (int i = 0; i < steps; i++)
            {
                _mat.SetVector(ShiftId, i == 0 ? new Vector4(shift.x * texelUV, shift.y * texelUV, 0f, 0f) : Vector4.zero);
                int count = i == 0 ? emitCount : 0;
                _mat.SetFloat(EmitCountId, count);
                if (count > 0) _mat.SetVectorArray(EmitId, _emit);
                Graphics.Blit(_a, _b, _mat);
                (_a, _b) = (_b, _a);
            }

            Shader.SetGlobalTexture(RipplesId, _a);
            Shader.SetGlobalVector(AreaId, new Vector4(centerWorld.x, centerWorld.y, areaSize, texelUV));
        }

        private int GatherEmitters(WaterSurface water, Vector2 centerWorld)
        {
            var list = WaterRippleEmitter.Active;
            int n = 0;
            for (int i = 0; i < list.Count && n < MaxEmitters; i++)
            {
                if (!list[i].TryGetImpulse(water, Time.deltaTime, out Vector3 pos, out float radius, out float strength)) continue;
                Vector2 uv = new Vector2((pos.x - centerWorld.x) / areaSize + 0.5f, (pos.z - centerWorld.y) / areaSize + 0.5f);
                if (uv.x < 0f || uv.x > 1f || uv.y < 0f || uv.y > 1f) continue;
                _emit[n++] = new Vector4(uv.x, uv.y, radius / areaSize, strength);
            }
            return n;
        }
    }
}

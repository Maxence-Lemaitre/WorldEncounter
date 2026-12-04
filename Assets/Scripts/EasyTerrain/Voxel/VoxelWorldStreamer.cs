using System;
using EasyTerrain.Procedural;
using UnityEngine;

namespace EasyTerrain.Voxel
{
    /// <summary>
    /// Chef d'orchestre du monde voxel. Aucun singleton : tout est composé ici et injecté.
    ///
    ///   Joueur ──► Update() ──► VoxelLayer[0]  anneau proche, voxels fins, arbres, grottes, colliders
    ///                      └──► VoxelLayer[1]  anneau lointain, voxels x2, jupes anti-fissures
    ///
    ///   Chaque VoxelLayer :
    ///     colonnes (threads, WorldModel) ─► VoxelColumnData (hauteurs, biomes, arbres)
    ///        └► file de chunks triée par distance (versions : un résultat périmé est jeté)
    ///             └► Burst : DensityJob (parallèle) ─► SurfaceNetsJob ─► CopyMeshJob ─► MeshData
    ///                  └► budget ms/image ─► VoxelChunk (pool) ─► VoxelColliderBaker (LOD 0, 1 cuisson/image)
    ///
    /// Changer le style (blockiness, marche...) re-maille sans échantillonner à nouveau. Changer la génération
    /// (voxelSize, grottes, arbres, LOD) régénère le monde.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VoxelWorldStreamer : MonoBehaviour
    {
        [SerializeField] private ProceduralWorldSettings worldSettings;
        [SerializeField] private VoxelWorldSettings voxelSettings;
        [SerializeField] private Material material;
        [Tooltip("Objet suivi (joueur). Vide = caméra principale.")]
        [SerializeField] private Transform target;

        private WorldModel _model;
        private VoxelMaterialSet _materials;
        private VoxelChunkPool _pool;
        private VoxelColliderBaker _baker;
        private VoxelLayer[] _layers;
        private Material _runtimeMaterial;
        private bool _styleDirty;
        private int _generationKey;
        private bool _fogSaved, _savedFog;
        private Color _savedFogColor;
        private FogMode _savedFogMode;
        private float _savedFogStart, _savedFogEnd;

        public int PendingChunks { get { int n = 0; for (int i = 0; i < _layers.Length; i++) n += _layers[i].PendingChunks; return n; } }
        public int LoadedChunks { get { int n = 0; for (int i = 0; i < _layers.Length; i++) n += _layers[i].LoadedChunks; return n; } }
        public WorldModel Model => _model;

        #region Cycle de vie
        private void OnEnable()
        {
            if (worldSettings == null || voxelSettings == null)
            {
                UnityEngine.Debug.LogError("VoxelWorldStreamer : assignez ProceduralWorldSettings et VoxelWorldSettings.", this);
                enabled = false;
                return;
            }
            Setup();
            voxelSettings.Changed += OnStyleChanged;
        }

        private void Start()
        {
            if (target == null && Camera.main != null) target = Camera.main.transform;
        }

        private void OnDisable()
        {
            if (voxelSettings != null) voxelSettings.Changed -= OnStyleChanged;
            Teardown();
        }

        private int GenerationKey()
        {
            VoxelWorldSettings s = voxelSettings;
            int a = HashCode.Combine(s.voxelSize, s.enableCaves, s.caveRadius, s.caveScale, s.caveMaxDepth, s.enableTrees, s.treeCellMeters, s.treeChance);
            int b = HashCode.Combine(s.treeMaxAltitude, s.treeMaxSlope, s.treeHeightMin, s.treeHeightMax, s.enableLod, s.samplerThreads);
            return HashCode.Combine(a, b);
        }

        private void Setup()
        {
            _model = new WorldModel(worldSettings);
            _materials = VoxelMaterialSet.Create(voxelSettings, _model);
            _runtimeMaterial = material != null ? new Material(material) : new Material(Shader.Find("EasyTerrain/Voxel/Lit"));
            _materials.ApplyTo(_runtimeMaterial, voxelSettings);
            _pool = new VoxelChunkPool(transform, _runtimeMaterial);
            _baker = new VoxelColliderBaker();
            _layers = voxelSettings.enableLod
                ? new[] { new VoxelLayer(voxelSettings, _model, _materials, _pool, _baker, 0), new VoxelLayer(voxelSettings, _model, _materials, _pool, null, 1) }
                : new[] { new VoxelLayer(voxelSettings, _model, _materials, _pool, _baker, 0) };
            _generationKey = GenerationKey();
            ApplyRanges();
            ApplyFog();
        }

        private void Teardown()
        {
            if (_pool == null) return;
            for (int i = 0; i < _layers.Length; i++) _layers[i].Dispose();
            _baker.Dispose();
            _pool.Dispose();
            _materials.Dispose();
            if (_runtimeMaterial != null) Destroy(_runtimeMaterial);
            _layers = null;
            _pool = null;
            RestoreFog();
        }

        private void OnStyleChanged() => _styleDirty = true;

        /// <summary>Brouillard linéaire calé sur la distance de vue : le bord du monde chargé disparaît dedans.</summary>
        private void ApplyFog()
        {
            if (!voxelSettings.enableFog) { RestoreFog(); return; }
            if (!_fogSaved)
            {
                _fogSaved = true;
                _savedFog = RenderSettings.fog; _savedFogColor = RenderSettings.fogColor; _savedFogMode = RenderSettings.fogMode;
                _savedFogStart = RenderSettings.fogStartDistance; _savedFogEnd = RenderSettings.fogEndDistance;
            }
            float view = voxelSettings.viewDistanceChunks * voxelSettings.ChunkSizeMeters;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = voxelSettings.fogColor;
            RenderSettings.fogStartDistance = view * voxelSettings.fogStart;
            RenderSettings.fogEndDistance = view * voxelSettings.fogEnd;
        }

        private void RestoreFog()
        {
            if (!_fogSaved) return;
            _fogSaved = false;
            RenderSettings.fog = _savedFog; RenderSettings.fogColor = _savedFogColor; RenderSettings.fogMode = _savedFogMode;
            RenderSettings.fogStartDistance = _savedFogStart; RenderSettings.fogEndDistance = _savedFogEnd;
        }

        /// <summary>Anneaux : couche 0 = [0, near], couche 1 = [near/2 - 1, view/2] en chunks doublés.</summary>
        private void ApplyRanges()
        {
            int view = voxelSettings.viewDistanceChunks;
            if (_layers.Length == 1) { _layers[0].SetRange(0f, view, false); return; }
            int near = Mathf.Min(voxelSettings.lodNearChunks, view);
            _layers[0].SetRange(0f, near, false);
            _layers[1].SetRange(Mathf.Max(0f, near * 0.5f - 1f), Mathf.CeilToInt(view * 0.5f), true);
        }
        #endregion

        private void Update()
        {
            if (_pool == null) return;
            if (_styleDirty)
            {
                _styleDirty = false;
                if (GenerationKey() != _generationKey) { Teardown(); Setup(); }
                else
                {
                    _materials.ApplyTo(_runtimeMaterial, voxelSettings);
                    ApplyRanges();
                    ApplyFog();
                    for (int i = 0; i < _layers.Length; i++) _layers[i].RestyleAll();
                }
            }

            Vector3 p = target != null ? target.position : Vector3.zero;
            for (int i = 0; i < _layers.Length; i++) _layers[i].Tick(p);
            _baker.Tick();
        }

        #region API publique
        /// <summary>Hauteur du relief en mètres (le maillage voxel peut différer d'une demi-marche).</summary>
        public float SampleHeight(double worldX, double worldZ) => _model != null ? _model.SampleHeightMeters(worldX, worldZ) : 0f;

        /// <summary>Vrai quand tous les chunks du rayon sont maillés et les colliders proches cuits.</summary>
        public bool IsAreaReady(Vector3 worldPosition, int radiusChunks = 1) => _pool != null && _layers[0].IsAreaReady(worldPosition, radiusChunks);
        #endregion
    }
}

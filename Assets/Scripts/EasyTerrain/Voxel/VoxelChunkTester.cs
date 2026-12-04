using System.Collections.Generic;
using EasyTerrain.Procedural;
using UnityEngine;

namespace EasyTerrain.Voxel
{
    /// <summary>
    /// Scène de test (synchrone). Construit une grille de chunks autour de "centerChunk" (un seul chunk = gridSize 1) avec le
    /// biome unique de la palette. Les curseurs de VoxelWorldSettings (blockiness, terraceStep, edgeSoftness...) se règlent
    /// en Play : l'évènement Changed re-maille tout, sans toucher au monde.
    /// </summary>
    public sealed class VoxelChunkTester : MonoBehaviour
    {
        [SerializeField] private ProceduralWorldSettings worldSettings;
        [SerializeField] private VoxelWorldSettings voxelSettings;
        [SerializeField] private Material material;

        [Header("Test")]
        [Tooltip("Chunk central en X et Z (Y est choisi pour couvrir la surface).")]
        [SerializeField] private Vector2Int centerChunk = Vector2Int.zero;
        [Tooltip("1 = un seul chunk. 3 ou 5 = grille pour vérifier l'absence de coutures.")]
        [SerializeField, Range(1, 7)] private int gridSize = 3;
        [Tooltip("Nombre de chunks empilés en hauteur autour de la surface.")]
        [SerializeField, Range(1, 5)] private int verticalChunks = 3;

        private readonly List<VoxelChunk> _chunks = new List<VoxelChunk>(64);
        private VoxelChunkPool _pool;
        private VoxelChunkBuilder _builder;
        private VoxelMaterialSet _materials;
        private VoxelColumnSampler _sampler;
        private readonly Dictionary<Vector2Int, VoxelColumnData> _columns = new Dictionary<Vector2Int, VoxelColumnData>();
        private WorldModel _model;
        private Material _runtimeMaterial;
        private bool _dirty = true;

        private void OnEnable()
        {
            if (worldSettings == null || voxelSettings == null)
            {
                Debug.LogError("VoxelChunkTester : assignez ProceduralWorldSettings et VoxelWorldSettings (avec une palette par défaut).", this);
                enabled = false;
                return;
            }

            _model = new WorldModel(worldSettings);
            _runtimeMaterial = material != null ? new Material(material) : new Material(Shader.Find("EasyTerrain/Voxel/Lit"));
            _materials = VoxelMaterialSet.Create(voxelSettings, _model);
            _materials.ApplyTo(_runtimeMaterial, voxelSettings);
            _sampler = new VoxelColumnSampler(_model);
            _pool = new VoxelChunkPool(transform, _runtimeMaterial);
            _builder = new VoxelChunkBuilder(voxelSettings, _materials, _model.Seed, _pool);
            voxelSettings.Changed += MarkDirty;
            _dirty = true;
        }

        private void OnDisable()
        {
            if (voxelSettings != null) voxelSettings.Changed -= MarkDirty;
            ClearChunks();
            _pool?.Dispose();
            _pool = null;
            _materials?.Dispose();
            _columns.Clear();
            if (_runtimeMaterial != null) Destroy(_runtimeMaterial);
        }

        private void MarkDirty() => _dirty = true;

        private void LateUpdate()
        {
            if (!_dirty) return;
            _dirty = false;
            Rebuild();
        }

        [ContextMenu("Rebuild")]
        private void Rebuild()
        {
            if (_pool == null) return;
            ClearChunks();
            _materials.ApplyTo(_runtimeMaterial, voxelSettings);

            float size = voxelSettings.ChunkSizeMeters;
            int half = gridSize / 2;
            for (int gz = 0; gz < gridSize; gz++)
            for (int gx = 0; gx < gridSize; gx++)
            {
                int cx = centerChunk.x + gx - half, cz = centerChunk.y + gz - half;
                float surface = _model.SampleHeightMeters((cx + 0.5) * size, (cz + 0.5) * size);
                int cyBase = Mathf.FloorToInt(surface / size);
                for (int v = 0; v < verticalChunks; v++)
                    BuildChunk(new Vector3Int(cx, cyBase + v - verticalChunks / 2, cz));
            }
        }

        private void BuildChunk(Vector3Int coord)
        {
            var cc = new Vector2Int(coord.x, coord.z);
            if (!_columns.TryGetValue(cc, out VoxelColumnData col))
            {
                col = new VoxelColumnData();
                col.Reset(cc);
                _sampler.Fill(col, voxelSettings.voxelSize, voxelSettings, true);
                _columns[cc] = col;
            }
            VoxelChunkBuilder.Build build = _builder.Begin(coord, col, 0);
            VoxelUpload upload = _builder.BeginUpload(ref build);

            VoxelChunk chunk = _pool.RentChunk();
            chunk.Place(coord, _builder.ChunkOrigin(coord));
            _builder.End(ref upload, chunk);
            if (chunk.Mesh.vertexCount == 0) { _pool.ReturnChunk(chunk); return; }
            chunk.Show();
            _chunks.Add(chunk);
        }

        private void ClearChunks()
        {
            if (_pool == null) return;
            for (int i = 0; i < _chunks.Count; i++) _pool.ReturnChunk(_chunks[i]);
            _chunks.Clear();
        }
    }
}

using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace EasyTerrain.Voxel
{
    /// <summary>
    /// Orchestre la fabrication d'un chunk : données de colonne -> densité (Burst parallèle) -> Surface Nets (Burst) -> upload.
    /// Les paramètres de style (blockiness...) sont relus à chaque Begin : aucun cache à invalider, le monde ne change pas.
    /// </summary>
    public sealed class VoxelChunkBuilder
    {
        public struct Build
        {
            public VoxelChunkBuffers Buffers;
            public JobHandle Handle;
            public Vector3Int Coord;
            public int Version;
        }

        private readonly VoxelWorldSettings _settings;
        private readonly NativeArray<BiomeMaterial> _biomes;
        private readonly int _biomeCount;
        private readonly int _seed;
        private readonly VoxelChunkPool _pool;
        private readonly int _lod;

        public VoxelChunkBuilder(VoxelWorldSettings settings, VoxelMaterialSet materials, int worldSeed, VoxelChunkPool pool, int lod = 0)
        {
            _settings = settings;
            _biomes = materials.Biomes;
            _biomeCount = materials.BiomeCount;
            _seed = worldSeed;
            _pool = pool;
            _lod = lod;
        }

        /// <summary>Taille de voxel de ce niveau de LOD (x2 par niveau).</summary>
        public float VoxelSize => _settings.voxelSize * (1 << _lod);
        public float ChunkSizeMeters => VoxelConstants.ChunkCells * VoxelSize;

        /// <summary>Lance densité + maillage (asynchrone). "column" doit rester valide jusqu'à cet appel seulement (les données sont copiées).</summary>
        public Build Begin(Vector3Int coord, VoxelColumnData column, int version, bool skirt = false)
        {
            float vs = VoxelSize;
            bool detail = _lod == 0;
            float bk = detail ? _settings.blockiness : 0f;      // au loin, moins de marches : pas de moiré
            float step = _settings.terraceStep * (1 << _lod);
            int treeCount = detail && _settings.enableTrees ? column.TreeCount : 0;
            VoxelChunkBuffers b = _pool.RentBuffers();
            if (treeCount > 0) NativeArray<VoxelTree>.Copy(column.Trees, 0, b.Trees, 0, treeCount);
            b.ColumnHeights.CopyFrom(column.Heights);
            b.ColumnBiomeWeights.CopyFrom(column.BiomeWeights);

            var density = new DensityJob
            {
                ColumnHeights = b.ColumnHeights,
                Trees = b.Trees,
                Density = b.Density,
                P = new DensityParams
                {
                    Chunk = new int3(coord.x, coord.y, coord.z),
                    VoxelSize = vs,
                    Blockiness = bk,
                    TerraceStep = step,
                    EdgeSoftness = _settings.edgeSoftness,
                    OverhangAmplitude = detail ? _settings.overhangAmplitude : 0f,     // même amplitude en mètres à tous les niveaux de LOD
                    OverhangScale = _settings.overhangScale,
                    CaveRadius = detail && _settings.enableCaves ? _settings.caveRadius : 0f,
                    CaveScale = _settings.caveScale,
                    CaveMaxDepth = _settings.caveMaxDepth,
                    TreeCount = treeCount,
                    Seed = _seed
                }
            };
            JobHandle h = density.Schedule(VoxelConstants.SampleColumns, 17);

            var mesher = new SurfaceNetsJob
            {
                Density = b.Density,
                ColumnBiomeWeights = b.ColumnBiomeWeights,
                Biomes = _biomes,
                ColumnHeights = b.ColumnHeights,
                Trees = b.Trees,
                CellVertex = b.CellVertex,
                Vertices = b.Vertices,
                Indices = b.Indices,
                P = new MeshParams
                {
                    VoxelSize = vs,
                    ChunkOrigin = ChunkOrigin(coord),
                    Blockiness = bk,
                    TerraceStep = step,
                    BiomeCount = _biomeCount,
                    TreeCount = treeCount,
                    Skirt = skirt,
                    SkirtDepth = vs * 2f
                }
            };
            return new Build { Buffers = b, Handle = mesher.Schedule(h), Coord = coord, Version = version };
        }

        /// <summary>Attend la fin du maillage (si besoin) et lance la copie vers le MeshData. Les tampons restent loués jusqu'à End.</summary>
        public VoxelUpload BeginUpload(ref Build build)
        {
            build.Handle.Complete();
            return VoxelMeshUploader.Begin(build.Buffers);
        }

        public Vector3 ChunkOrigin(Vector3Int coord) => (Vector3)coord * ChunkSizeMeters;

        public Bounds ChunkBounds()
        {
            float size = (VoxelConstants.ChunkCells + 2) * VoxelSize + 2f * VoxelSize;
            float c = size * 0.5f - VoxelSize * 2f;
            return new Bounds(new Vector3(c, c, c), new Vector3(size, size, size));
        }

        /// <summary>Applique le résultat sur le chunk (main thread) et rend les tampons au pool.</summary>
        public void End(ref VoxelUpload upload, VoxelChunk chunk)
        {
            VoxelChunkBuffers buffers = upload.Buffers;
            VoxelMeshUploader.End(ref upload, chunk.Mesh, ChunkBounds());
            _pool.ReturnBuffers(buffers);
        }

        /// <summary>Abandonne un maillage en cours (attend la fin du job) et libère les tampons.</summary>
        public void Abort(ref Build build)
        {
            build.Handle.Complete();
            _pool.ReturnBuffers(build.Buffers);
            build.Buffers = null;
        }

        /// <summary>Abandonne un résultat périmé : termine la copie éventuelle et libère tout sans toucher à un chunk.</summary>
        public void Discard(ref VoxelUpload upload)
        {
            VoxelChunkBuffers buffers = upload.Buffers;
            VoxelMeshUploader.Discard(ref upload);
            _pool.ReturnBuffers(buffers);
        }
    }
}

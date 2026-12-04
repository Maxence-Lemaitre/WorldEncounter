using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace EasyTerrain.Voxel
{
    /// <summary>Tampons natifs d'un chunk (réutilisés : zéro allocation en régime établi).</summary>
    public sealed class VoxelChunkBuffers
    {
        public NativeArray<float> ColumnHeights;
        public NativeArray<float> ColumnBiomeWeights;
        public NativeArray<float> Density;
        public NativeArray<VoxelTree> Trees;
        public NativeArray<int> CellVertex;
        public NativeList<VoxelVertex> Vertices;
        public NativeList<int> Indices;

        public VoxelChunkBuffers()
        {
            ColumnHeights = new NativeArray<float>(VoxelConstants.SampleColumns, Allocator.Persistent);
            ColumnBiomeWeights = new NativeArray<float>(VoxelConstants.SampleColumns * VoxelConstants.MaxBiomes, Allocator.Persistent);
            Density = new NativeArray<float>(VoxelConstants.SampleVolume, Allocator.Persistent);
            Trees = new NativeArray<VoxelTree>(VoxelConstants.MaxTrees, Allocator.Persistent);
            CellVertex = new NativeArray<int>(VoxelConstants.CellVolume, Allocator.Persistent);
            Vertices = new NativeList<VoxelVertex>(8192, Allocator.Persistent);
            Indices = new NativeList<int>(32768, Allocator.Persistent);
        }

        public void Dispose()
        {
            if (ColumnHeights.IsCreated) ColumnHeights.Dispose();
            if (ColumnBiomeWeights.IsCreated) ColumnBiomeWeights.Dispose();
            if (Density.IsCreated) Density.Dispose();
            if (Trees.IsCreated) Trees.Dispose();
            if (CellVertex.IsCreated) CellVertex.Dispose();
            if (Vertices.IsCreated) Vertices.Dispose();
            if (Indices.IsCreated) Indices.Dispose();
        }
    }

    /// <summary>Pool de tampons natifs et de chunks (GameObject + Mesh). Appeler Dispose() à la fin (OnDestroy du propriétaire).</summary>
    public sealed class VoxelChunkPool
    {
        private readonly Stack<VoxelChunkBuffers> _buffers = new Stack<VoxelChunkBuffers>();
        private readonly Stack<VoxelChunk> _chunks = new Stack<VoxelChunk>();
        private readonly Transform _parent;
        private readonly Material _material;

        public VoxelChunkPool(Transform parent, Material material)
        {
            _parent = parent;
            _material = material;
        }

        public VoxelChunkBuffers RentBuffers() => _buffers.Count > 0 ? _buffers.Pop() : new VoxelChunkBuffers();
        public void ReturnBuffers(VoxelChunkBuffers b) => _buffers.Push(b);

        public VoxelChunk RentChunk()
        {
            if (_chunks.Count > 0) return _chunks.Pop();
            var go = new GameObject("VoxelChunk");
            go.transform.SetParent(_parent, false);
            var chunk = go.AddComponent<VoxelChunk>();
            chunk.Initialize(_material);
            return chunk;
        }

        public void ReturnChunk(VoxelChunk chunk)
        {
            chunk.Hide();
            _chunks.Push(chunk);
        }

        public void Dispose()
        {
            while (_buffers.Count > 0) _buffers.Pop().Dispose();
            while (_chunks.Count > 0)
            {
                VoxelChunk c = _chunks.Pop();
                if (c != null) c.Release();
            }
        }
    }
}

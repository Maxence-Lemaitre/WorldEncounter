using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace EasyTerrain.Voxel
{
    /// <summary>Copie sommets/indices dans un MeshData à la taille exacte (hors thread principal).</summary>
    [BurstCompile]
    public struct CopyMeshJob : IJob
    {
        [ReadOnly] public NativeArray<VoxelVertex> Vertices;
        [ReadOnly] public NativeArray<int> Indices;
        [WriteOnly, NativeDisableContainerSafetyRestriction] public NativeArray<VoxelVertex> OutVertices;
        [WriteOnly, NativeDisableContainerSafetyRestriction] public NativeArray<ushort> OutIndices;

        public void Execute()
        {
            OutVertices.CopyFrom(Vertices);
            for (int i = 0; i < Indices.Length; i++) OutIndices[i] = (ushort)Indices[i];
        }
    }

    /// <summary>Transfert en deux temps : Begin (alloue + lance la copie) puis End (applique sur le Mesh, main thread).</summary>
    public struct VoxelUpload
    {
        public Mesh.MeshDataArray Data;
        public JobHandle Handle;
        public bool Empty;
        public VoxelChunkBuffers Buffers;     // rendus au pool après la copie
    }

    public static class VoxelMeshUploader
    {
        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.UNorm8, 4)
        };

        private const MeshUpdateFlags Flags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontResetBoneBounds;

        /// <summary>À appeler quand le job de maillage est terminé (les listes sont lisibles).</summary>
        public static VoxelUpload Begin(VoxelChunkBuffers buffers)
        {
            int vc = buffers.Vertices.Length, ic = buffers.Indices.Length;
            if (vc == 0 || ic == 0) return new VoxelUpload { Empty = true, Buffers = buffers };

            Mesh.MeshDataArray array = Mesh.AllocateWritableMeshData(1);
            Mesh.MeshData data = array[0];
            data.SetVertexBufferParams(vc, Layout);
            data.SetIndexBufferParams(ic, IndexFormat.UInt16);
            data.subMeshCount = 1;
            data.SetSubMesh(0, new SubMeshDescriptor(0, ic), Flags);

            JobHandle h = new CopyMeshJob
            {
                Vertices = buffers.Vertices.AsArray(),
                Indices = buffers.Indices.AsArray(),
                OutVertices = data.GetVertexData<VoxelVertex>(),
                OutIndices = data.GetIndexData<ushort>()
            }.Schedule();
            return new VoxelUpload { Data = array, Handle = h, Buffers = buffers };
        }

        public static void Discard(ref VoxelUpload upload)
        {
            if (upload.Empty) return;
            upload.Handle.Complete();
            upload.Data.Dispose();
        }

        public static void End(ref VoxelUpload upload, Mesh mesh, Bounds bounds)
        {
            if (upload.Empty) { mesh.Clear(); return; }
            upload.Handle.Complete();
            Mesh.ApplyAndDisposeWritableMeshData(upload.Data, mesh, Flags);
            mesh.bounds = bounds;
        }
    }
}

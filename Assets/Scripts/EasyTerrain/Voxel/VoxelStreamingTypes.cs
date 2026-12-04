using System;
using System.Collections.Generic;
using UnityEngine;

namespace EasyTerrain.Voxel
{
    /// <summary>État d'un chunk suivi par le streamer (recyclé : aucune allocation en régime établi).</summary>
    public sealed class VoxelChunkEntry
    {
        public Vector3Int Coord;
        public VoxelColumnData Column;
        public VoxelChunk Chunk;       // null tant qu'il n'y a pas de maillage (ou si le chunk est vide)
        public int Version = -1;       // version unique de la dernière demande : un résultat d'une autre version est périmé
        public bool Queued;
        public bool Built;             // au moins un résultat appliqué (maillage ou "vide")
        public float Priority;         // distance au joueur (plus petit = plus urgent)
    }

    public struct VoxelColumnRequest
    {
        public Vector2Int Coord;
        public float Priority;
    }

    public struct VoxelBuildSlot
    {
        public VoxelChunkEntry Entry;
        public VoxelChunkBuilder.Build Build;
    }

    public struct VoxelUploadSlot
    {
        public VoxelChunkEntry Entry;
        public int Version;
        public VoxelUpload Upload;
    }

    public static class VoxelSort
    {
        public static readonly Comparison<VoxelChunkEntry> EntryDesc = (a, b) => b.Priority.CompareTo(a.Priority);
        public static readonly Comparison<VoxelColumnRequest> ColumnDesc = (a, b) => b.Priority.CompareTo(a.Priority);
    }
}

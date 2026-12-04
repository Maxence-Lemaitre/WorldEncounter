using UnityEngine;

namespace EasyTerrain.Voxel
{
    /// <summary>
    /// Données 2D d'une colonne de chunks (même x, z, tous les y) : hauteurs et poids de biomes de 34x34 échantillons.
    /// Calculées une seule fois par colonne et réutilisées par tous les chunks verticaux et à chaque remaillage de style.
    /// </summary>
    public sealed class VoxelColumnData
    {
        public Vector2Int Coord;
        public readonly float[] Heights = new float[VoxelConstants.SampleColumns];
        public readonly float[] BiomeWeights = new float[VoxelConstants.SampleColumns * VoxelConstants.MaxBiomes];
        public float MinHeight, MaxHeight;
        public readonly VoxelTree[] Trees = new VoxelTree[VoxelConstants.MaxTrees];
        public int TreeCount;
        public volatile bool Cancelled;
        public volatile bool Ready;
        public int ActiveChunks;

        public void Reset(Vector2Int coord)
        {
            Coord = coord;
            Cancelled = false;
            Ready = false;
            TreeCount = 0;
            ActiveChunks = 0;
        }
    }
}

using EasyTerrain.Procedural;
using Unity.Mathematics;
using UnityEngine;

namespace EasyTerrain.Voxel
{
    /// <summary>
    /// Échantillonne hauteurs et poids de biomes avec WorldModel (managé, donc hors Burst). Une instance par thread :
    /// elle garde son tableau de poids (aucune allocation par colonne).
    /// </summary>
    public sealed class VoxelColumnSampler
    {
        private readonly WorldModel _model;
        private readonly float[] _weights;

        public VoxelColumnSampler(WorldModel model)
        {
            _model = model;
            _weights = new float[Mathf.Max(1, model.Biomes.Length)];
        }

        public WorldModel Model => _model;

        /// <summary>
        /// Un arbre candidat par cellule d une grille (hash déterministe). Chaque colonne garde les arbres de sa zone + 8 m de marge,
        /// donc deux colonnes voisines recalculent le même arbre avec les mêmes valeurs : aucune couture.
        /// </summary>
        private void GenerateTrees(VoxelColumnData data, float voxelSize, VoxelWorldSettings s)
        {
            const float margin = 8f;
            float size = VoxelConstants.ChunkCells * voxelSize;
            float x0 = data.Coord.x * size, z0 = data.Coord.y * size;
            float cell = s.treeCellMeters;
            int i0 = Mathf.FloorToInt((x0 - margin) / cell), i1 = Mathf.FloorToInt((x0 + size + margin) / cell);
            int j0 = Mathf.FloorToInt((z0 - margin) / cell), j1 = Mathf.FloorToInt((z0 + size + margin) / cell);
            float seaY = _model.SeaLevel * _model.WorldHeight + 2f;

            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                uint h = math.hash(new int3(i, j, _model.Seed));
                if ((h & 1023) / 1023f > s.treeChance) continue;
                float fx = ((h >> 10) & 1023) / 1023f, fz = ((h >> 20) & 1023) / 1023f;
                float px = (i + 0.15f + 0.7f * fx) * cell, pz = (j + 0.15f + 0.7f * fz) * cell;
                if (px < x0 - margin || px > x0 + size + margin || pz < z0 - margin || pz > z0 + size + margin) continue;

                float y = _model.SampleHeightMeters(px, pz);
                if (y < seaY || y > s.treeMaxAltitude) continue;
                float sx = _model.SampleHeightMeters(px + 2.0, pz) - y, sz = _model.SampleHeightMeters(px, pz + 2.0) - y;
                if (Mathf.Sqrt(sx * sx + sz * sz) / 2f > s.treeMaxSlope) continue;

                uint h2 = math.hash(new int3(j, i, _model.Seed + 7));
                float height = Mathf.Lerp(s.treeHeightMin, s.treeHeightMax, (h2 & 1023) / 1023f);
                data.Trees[data.TreeCount++] = new VoxelTree
                {
                    Base = new float3(px, y, pz),
                    Height = height,
                    Radius = height * Mathf.Lerp(0.3f, 0.42f, ((h2 >> 10) & 1023) / 1023f),
                    TrunkRadius = 0.5f + height * 0.03f
                };
                if (data.TreeCount >= VoxelConstants.MaxTrees) return;
            }
        }

        /// <summary>Remplit les 34x34 hauteurs (mètres) et poids de biomes d'une colonne, bordure comprise, en coordonnées MONDE.</summary>
        public void Fill(VoxelColumnData data, float voxelSize, VoxelWorldSettings settings, bool withTrees)
        {
            const int S = VoxelConstants.SampleCount;
            const int N = VoxelConstants.ChunkCells;
            const int B = VoxelConstants.MaxBiomes;
            int biomeCount = Mathf.Min(_weights.Length, B);
            float min = float.MaxValue, max = float.MinValue;

            for (int sz = 0; sz < S; sz++)
            {
                double wz = (data.Coord.y * N + (sz - 1)) * (double)voxelSize;
                for (int sx = 0; sx < S; sx++)
                {
                    double wx = (data.Coord.x * N + (sx - 1)) * (double)voxelSize;
                    _model.SampleColumn(wx, wz, _weights, out ColumnSample col);
                    int c = sx + S * sz;
                    float h = col.Height01 * _model.WorldHeight;
                    data.Heights[c] = h;
                    if (h < min) min = h;
                    if (h > max) max = h;
                    for (int b = 0; b < B; b++) data.BiomeWeights[c * B + b] = b < biomeCount ? _weights[b] : 0f;
                }
            }
            data.MinHeight = min;
            data.MaxHeight = max;
            data.TreeCount = 0;
            if (withTrees && settings.enableTrees) GenerateTrees(data, voxelSize, settings);
        }
    }
}

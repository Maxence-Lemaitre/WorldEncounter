using System.Runtime.InteropServices;
using Unity.Mathematics;
using UnityEngine;

namespace EasyTerrain.Voxel
{
    /// <summary>
    /// Constantes de grille partagées par la densité et le maillage.
    ///
    /// Un chunk = 32 x 32 x 32 cellules. Les jobs travaillent sur 34 échantillons par axe (coordonnées locales -1..32) :
    /// 1 de bordure côté "bas" et 1 côté "haut", ce qui permet à chaque chunk de calculer SEUL les quads de son bord
    /// avec exactement les mêmes sommets que son voisin (aucune couture).
    /// </summary>
    public static class VoxelConstants
    {
        public const int ChunkCells = 32;
        /// <summary>Échantillons de densité par axe : coordonnées locales -1..ChunkCells.</summary>
        public const int SampleCount = ChunkCells + 2;
        /// <summary>Cellules par axe qui peuvent porter un sommet : coordonnées locales -1..ChunkCells-1.</summary>
        public const int CellCount = ChunkCells + 1;

        public const int SampleVolume = SampleCount * SampleCount * SampleCount;
        public const int SampleColumns = SampleCount * SampleCount;
        public const int CellVolume = CellCount * CellCount * CellCount;
        /// <summary>Plafond de sommets (1 par cellule) : tient dans des index 16 bits.</summary>
        public const int MaxVertices = CellVolume;

        /// <summary>Nombre maximal de biomes pris en compte par colonne (poids stockés avec ce pas).</summary>
        public const int MaxBiomes = 8;

        /// <summary>Nombre maximal d arbres pris en compte par colonne de chunks.</summary>
        public const int MaxTrees = 32;
    }

    /// <summary>Paramètres du job de densité (struct blittable).</summary>
    public struct DensityParams
    {
        public int3 Chunk;
        public float VoxelSize;
        public float Blockiness;
        public float TerraceStep;
        public float EdgeSoftness;
        public float OverhangAmplitude;     // en voxels
        public float OverhangScale;         // en mètres
        public float CaveRadius;            // 0 = pas de grottes (unités du bruit : ~0.05 à 0.25)
        public float CaveScale;             // mètres
        public float CaveMaxDepth;          // mètres sous la surface
        public int TreeCount;
        public int Seed;
    }

    /// <summary>Paramètres du job de maillage (struct blittable).</summary>
    public struct MeshParams
    {
        public float VoxelSize;
        public float3 ChunkOrigin;          // position monde du coin du chunk
        public float Blockiness;
        public float TerraceStep;
        public int BiomeCount;
        public int TreeCount;
        public bool Skirt;                  // jupe verticale sur les bords ouverts (cache les fissures entre niveaux de LOD)
        public float SkirtDepth;
    }

    /// <summary>Arbre (coordonnées monde, mètres). Généré de façon déterministe par colonne : tous les chunks voisins voient le même arbre.</summary>
    public struct VoxelTree
    {
        public float3 Base;
        public float Height;
        public float Radius;                // rayon de la couronne
        public float TrunkRadius;
    }

    /// <summary>Matériaux d'un biome (une entrée par biome du WorldModel). Indices = tranches de la Texture2DArray.</summary>
    public struct BiomeMaterial
    {
        public byte Surface, Sub, Deep, Accent;
        public float SurfaceThickness;      // mètres
        public float SubThickness;          // mètres
        public float AccentStart;           // altitude monde où commence l'accent (neige)
        public float AccentFade;
    }

    /// <summary>
    /// Sommet : position, normale, poids de type de bloc (Color) et poids de 8 biomes (TexCoord0/1) : 36 octets.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct VoxelVertex
    {
        public float3 Position;
        public float3 Normal;
        public Color32 Slots;          // poids : surface, sous-couche, roche, accent
        public Color32 BiomesLow;      // poids des biomes 0..3
        public Color32 BiomesHigh;     // poids des biomes 4..7
    }
}

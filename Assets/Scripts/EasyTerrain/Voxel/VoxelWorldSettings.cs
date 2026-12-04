using System;
using System.Collections.Generic;
using EasyTerrain.Procedural;
using UnityEngine;

namespace EasyTerrain.Voxel
{
    /// <summary>Association biome (WorldModel) -> palette de matériaux voxel.</summary>
    [Serializable]
    public struct BiomePaletteEntry
    {
        public BiomeDefinition biome;
        public VoxelPalette palette;
    }

    /// <summary>Réglages du mode VoxelWorld. Toute modification de style déclenche Changed (les chunks se remaillent).</summary>
    [CreateAssetMenu(menuName = "Easy Terrain/Voxel/World Settings", fileName = "VoxelWorldSettings")]
    public sealed class VoxelWorldSettings : ScriptableObject
    {
        [Header("Grille")]
        [Tooltip("Taille d'un voxel en mètres. Un chunk fait 32 voxels de côté.")]
        [Range(0.25f, 4f)] public float voxelSize = 1f;

        [Header("Style bloc adouci (changer ces valeurs ne régénère pas le monde, seulement les maillages)")]
        [Tooltip("0 = terrain lisse, 1 = terrasses franches (monde presque cubique, angles légèrement arrondis).")]
        [Range(0f, 1f)] public float blockiness = 0.85f;
        [Tooltip("Hauteur d'une marche, en mètres.")]
        [Range(0.25f, 8f)] public float terraceStep = 2f;
        [Tooltip("Arrondi des arêtes : 0 = arêtes vives (limitées par la résolution), 1 = très doux.")]
        [Range(0f, 1f)] public float edgeSoftness = 0.25f;

        [Header("Surplombs et falaises")]
        [Tooltip("Amplitude du bruit 3D près de la surface, en voxels. 0 = relief pur hauteur.")]
        [Range(0f, 8f)] public float overhangAmplitude = 2.5f;
        [Tooltip("Taille des formes du bruit 3D, en mètres.")]
        [Range(4f, 64f)] public float overhangScale = 18f;

        [Header("Matériaux")]
        [Tooltip("Palette de secours (biome sans entrée ci-dessous).")]
        public VoxelPalette defaultPalette;
        public List<BiomePaletteEntry> biomePalettes = new List<BiomePaletteEntry>();
        [Tooltip("Taille en mètres d'une répétition de texture (triplanar).")]
        [Range(1f, 16f)] public float textureTileSize = 4f;
        [Tooltip("Filtrage point (pixel art) ou lisse (trilinéaire + anisotrope).")]
        public bool pixelArt;

        [Header("Grottes (génération : un changement régénère le monde)")]
        public bool enableCaves = true;
        [Tooltip("Rayon des tunnels, en unités de bruit.")]
        [Range(0.03f, 0.3f)] public float caveRadius = 0.11f;
        [Range(15f, 120f)] public float caveScale = 45f;
        [Tooltip("Profondeur maximale des grottes sous la surface, en mètres.")]
        [Range(8f, 120f)] public float caveMaxDepth = 48f;

        [Header("Arbres voxel (génération)")]
        public bool enableTrees = true;
        [Range(6f, 30f)] public float treeCellMeters = 11f;
        [Range(0f, 1f)] public float treeChance = 0.55f;
        public float treeMaxAltitude = 200f;
        [Tooltip("Pente maximale (montée/distance).")]
        [Range(0.1f, 1.5f)] public float treeMaxSlope = 0.5f;
        [Range(3f, 20f)] public float treeHeightMin = 7f;
        [Range(3f, 30f)] public float treeHeightMax = 12f;

        [Header("Brouillard de distance (cache le bord du monde chargé)")]
        public bool enableFog = true;
        public Color fogColor = new Color(0.66f, 0.76f, 0.88f);
        [Tooltip("Début du brouillard, en fraction de la distance de vue.")]
        [Range(0.1f, 0.9f)] public float fogStart = 0.45f;
        [Tooltip("Fin (opaque), en fraction de la distance de vue.")]
        [Range(0.5f, 1.2f)] public float fogEnd = 0.95f;

        [Header("LOD")]
        [Tooltip("Au-delà de lodNearChunks, des chunks à voxels doublés (sans arbres ni grottes), raccordés par des jupes.")]
        public bool enableLod = true;
        [Range(2, 12)] public int lodNearChunks = 5;

        [Header("Streaming")]
        [Tooltip("Rayon d'affichage en chunks (horizontal).")]
        [Range(2, 16)] public int viewDistanceChunks = 8;
        [Tooltip("Marge avant de décharger un chunk (évite les va-et-vient).")]
        [Range(0, 3)] public int unloadMarginChunks = 1;
        [Tooltip("Chunks maillés en même temps (jobs Burst).")]
        [Range(1, 8)] public int maxJobsInFlight = 4;
        [Tooltip("Threads d'échantillonnage des hauteurs (WorldModel).")]
        [Range(1, 6)] public int samplerThreads = 2;
        [Tooltip("Temps maximal par image pour appliquer les maillages, en ms.")]
        [Range(0.5f, 8f)] public float applyBudgetMs = 2f;
        [Tooltip("Rayon (en chunks) où les chunks ont un collider. 1 cuisson de collider par image.")]
        [Range(0, 4)] public int colliderRadiusChunks = 1;

        public event Action Changed;

        public float ChunkSizeMeters => VoxelConstants.ChunkCells * voxelSize;

        private void OnValidate() => Changed?.Invoke();
    }
}

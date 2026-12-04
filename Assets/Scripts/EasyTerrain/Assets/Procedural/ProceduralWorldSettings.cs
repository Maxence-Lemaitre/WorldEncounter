using System.Collections.Generic;
using UnityEngine;

namespace EasyTerrain.Procedural
{
    /// <summary>
    /// Réglages du monde infini : graine, taille des chunks, streaming, formes du relief, climat, biomes, rendu.
    /// Un seul asset, réutilisable. Modifier une valeur puis "Régénérer" sur le streamer suffit.
    /// </summary>
    [CreateAssetMenu(menuName = "Easy Terrain/Procedural/Réglages du monde", fileName = "WorldSettings")]
    public sealed class ProceduralWorldSettings : ScriptableObject
    {
        [Header("Monde")]
        public int seed = 12345;

        [Header("Chunks")]
        [Tooltip("Côté d'un chunk en mètres.")]
        public float chunkSize = 256f;
        [Tooltip("2^n + 1. 129 sur 256 m = un échantillon tous les 2 m (léger). 257 = 1 m (détaillé, 4x plus cher en calcul et en mémoire).")]
        public int heightmapResolution = 129;
        [Tooltip("Puissance de 2. 128 sur 256 m = un pixel de texture tous les 2 m.")]
        public int alphamapResolution = 128;
        [Tooltip("Résolution de la texture utilisée au loin (basemap). Puissance de 2. Plus bas = moins de mémoire.")]
        public int baseMapResolution = 128;
        public int detailResolution = 128;
        [Tooltip("Taille d'un patch d'herbe. Plus gros = moins d'appels de rendu (8 à 32).")]
        public int detailPerPatch = 32;
        [Tooltip("Hauteur maximale du monde en mètres.")]
        public float worldHeight = 512f;

        [Header("Streaming")]
        [Tooltip("Rayon de chargement en chunks.")]
        [Range(2, 16)] public int viewDistanceChunks = 5;
        [Tooltip("Un chunk n'est déchargé qu'au-delà de (rayon + marge) : évite les va-et-vient.")]
        [Range(0, 4)] public int unloadMarginChunks = 1;
        [Range(1, 8)] public int maxParallelJobs = 3;
        [Tooltip("Temps maximal (ms) par image pour envoyer les chunks au terrain.")]
        [Range(0.5f, 12f)] public float applyBudgetMs = 4f;

        [Header("Relief : continents")]
        [Range(0f, 0.5f)] public float seaLevel = 0.12f;
        [Range(0f, 0.3f)] public float oceanFloor = 0.03f;
        [Range(0f, 0.5f)] public float landBase = 0.16f;
        [Range(0f, 0.3f)] public float inlandRise = 0.06f;
        public float continentScale = 5000f;
        [Range(0.2f, 0.8f)] public float landThreshold = 0.46f;

        [Header("Relief : formes")]
        public float erosionScale = 1400f;
        public float mountainScale = 3200f;
        public float hillScale = 450f;
        [Range(0f, 0.4f)] public float hillAmplitude = 0.10f;
        public float peakScale = 900f;
        [Range(0f, 1f)] public float mountainHeight = 0.5f;
        public float microScale = 25f;
        [Range(0f, 0.02f)] public float microAmplitude = 0.004f;
        public float warpScale = 700f;
        public float warpStrength = 120f;

        [Header("Climat et rareté")]
        public float temperatureScale = 4500f;
        public float humidityScale = 3600f;
        public float rarityScale = 2600f;
        [Tooltip("Plus l'altitude monte, plus il fait froid.")]
        [Range(0f, 1f)] public float temperatureLapse = 0.35f;
        [Tooltip("Plus c'est haut, plus la frontière entre deux biomes est nette.")]
        [Range(1f, 8f)] public float biomeSharpness = 3f;
        [Tooltip("Bonus de priorité par palier de rareté, quand le climat convient.")]
        [Range(0f, 1f)] public float rarityPriorityBonus = 0.35f;
        [Tooltip("Seuil de la carte de rareté pour chaque palier : Commun, Peu commun, Rare, Épique, Légendaire. Plus il est haut, plus le biome est rare.")]
        public float[] rarityThresholds = { 0f, 0.58f, 0.68f, 0.76f, 0.84f };

        [Header("Biomes (le premier sert de secours)")]
        public List<BiomeDefinition> biomes = new List<BiomeDefinition>();

        [Header("Végétation")]
        public bool generateTrees = true;
        public bool generateDetails = true;
        [Tooltip("Plafond d'arbres par chunk (profil : liste Trees).")]
        public int maxTreesPerChunk = 2000;
        [Tooltip("Plafond de feuillage par chunk (profil : liste Foliage : buissons, fougères...).")]
        public int maxFoliagePerChunk = 2500;
        [Tooltip("Rayon (en chunks) où arbres, feuillage et herbe sont générés. 0 = automatique : juste assez pour couvrir la distance d'affichage. Les chunks plus loin n'ont aucune végétation (gros gain de calcul et de rendu).")]
        [Range(0, 16)] public int vegetationRadiusChunks = 0;

        [Header("Rendu : relief et textures")]
        [Tooltip("Optionnel : le matériau anti-répétition d'EasyTerrain (Terrain_AntiTile).")]
        public Material terrainMaterial;
        [Tooltip("Nombre maximal de textures par chunk. 4 = une seule passe de rendu (le plus rapide). 8 = deux passes. 0 = pas de limite.")]
        [Range(0, 8)] public int maxLayersPerChunk = 4;
        [Tooltip("Précision du relief près du joueur (en pixels d'écran). Plus bas = plus de triangles.")]
        [Range(1f, 100f)] public float heightmapPixelError = 4f;
        [Tooltip("Précision du relief au loin. Plus haut = beaucoup moins de triangles.")]
        [Range(1f, 200f)] public float farPixelError = 24f;
        [Tooltip("Jusqu'à quelle distance (en chunks) la précision proche s'applique, avant de passer progressivement à la précision lointaine.")]
        [Range(0, 8)] public int qualityNearChunks = 1;
        [Tooltip("Au-delà de cette distance (m), le terrain utilise une seule texture pré-mélangée : beaucoup plus rapide.")]
        public float basemapDistance = 150f;

        [Header("Rendu : ombres, collisions, reflets")]
        [Tooltip("Rayon (en chunks) où le terrain projette des ombres. Plus loin : pas d'ombre du terrain (il en reçoit toujours).")]
        [Range(0, 8)] public int shadowRadiusChunks = 2;
        [Tooltip("Rayon (en chunks) où le terrain a un collider. Chaque collider activé coûte un calcul de physique.")]
        [Range(0, 4)] public int colliderRadiusChunks = 1;
        [Tooltip("Coupe l'influence des Reflection Probes sur le terrain (économise un passage de rendu).")]
        public bool disableReflectionProbes = true;

        [Header("Rendu : végétation")]
        public float treeDistance = 400f;
        public float treeBillboardDistance = 120f;
        [Tooltip("Longueur du fondu entre arbre 3D et billboard.")]
        public float treeCrossFadeLength = 15f;
        [Tooltip("Nombre maximal d'arbres affichés en pleine qualité (les autres passent en LOD).")]
        [Range(1, 200)] public int maxFullLodTrees = 40;
        public float detailObjectDistance = 80f;
        [Tooltip("Densité d'herbe affichée (0 à 1). 0.8 est à peine visible et soulage le rendu.")]
        [Range(0f, 1f)] public float detailObjectDensity = 0.8f;

        /// <summary>Rayon réel de génération de la végétation, en chunks.</summary>
        public int VegetationRadiusChunks =>
            vegetationRadiusChunks > 0
                ? vegetationRadiusChunks
                : Mathf.CeilToInt(Mathf.Max(treeDistance, detailObjectDistance) / Mathf.Max(1f, chunkSize)) + 1;

        public float RarityThreshold(BiomeRarity r)
        {
            int i = (int)r;
            return rarityThresholds != null && i < rarityThresholds.Length ? rarityThresholds[i] : 0f;
        }

        private void OnValidate()
        {
            chunkSize = Mathf.Max(32f, chunkSize);
            heightmapResolution = Mathf.Clamp(Mathf.ClosestPowerOfTwo(Mathf.Max(32, heightmapResolution - 1)) + 1, 33, 1025);
            alphamapResolution = Mathf.Clamp(Mathf.ClosestPowerOfTwo(alphamapResolution), 16, 1024);
            baseMapResolution = Mathf.Clamp(Mathf.ClosestPowerOfTwo(baseMapResolution), 16, 1024);
            detailPerPatch = Mathf.Clamp(detailPerPatch, 8, 32);
            detailResolution = Mathf.Max(detailPerPatch, detailResolution / detailPerPatch * detailPerPatch);
            worldHeight = Mathf.Max(32f, worldHeight);
            maxTreesPerChunk = Mathf.Max(0, maxTreesPerChunk);
            maxFoliagePerChunk = Mathf.Max(0, maxFoliagePerChunk);
            farPixelError = Mathf.Max(heightmapPixelError, farPixelError);
            if (rarityThresholds == null || rarityThresholds.Length != 5)
                rarityThresholds = new[] { 0f, 0.58f, 0.68f, 0.76f, 0.84f };
        }
    }
}

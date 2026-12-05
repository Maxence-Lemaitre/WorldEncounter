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

        [Header("Îles côtières (biome marqué 'Île')")]
        [Tooltip("Taille des archipels en mètres. Plus grand = îles plus grandes et plus espacées.")]
        public float islandScale = 700f;
        [Tooltip("Quantité d'îles (0 = très peu, 1 = beaucoup).")]
        [Range(0f, 1f)] public float islandCoverage = 0.5f;
        [Tooltip("Hauteur du plateau de l'île au-dessus de la mer, en fraction de la hauteur du monde (0.07 = environ 36 m pour 512 m).")]
        [Range(0.01f, 0.2f)] public float islandHeight = 0.07f;
        [Tooltip("Part du littoral en falaise (0 = que des plages, 1 = que des falaises).")]
        [Range(0f, 1f)] public float cliffRatio = 0.45f;

        [Header("Eau douce : rivières")]
        [Tooltip("Espacement (m) des points du réseau hydrographique : l'eau descend de point en point vers le voisin le plus bas. Plus petit = ruisseaux plus fins et plus nombreux.")]
        public float riverNodeSpacing = 220f;
        [Tooltip("Amplitude des méandres (0 = tracé droit, 1 = très sinueux).")]
        [Range(0f, 1f)] public float riverMeander = 0.55f;
        [Tooltip("Ancien réglage, remplacé par riverNodeSpacing. Non utilisé.")]
        public float riverScale = 1600f;
        [Tooltip("Demi-largeur (m) d'une rivière moyenne (9 = 18 m de large). Les ruisseaux sont plus fins, les grands cours d'eau jusqu'à ~1,9x. 0 = pas de rivières.")]
        public float riverWidth = 9f;
        [Tooltip("Profondeur du lit en mètres.")]
        public float riverDepth = 4f;
        [Tooltip("Largeur (m) de la vallée aplanie de chaque côté de la rivière.")]
        public float riverValley = 140f;
        [Tooltip("Plus haut = rivières qui naissent plus près des sommets (bassin versant minimal plus petit) et réseau plus dense.")]
        [Range(0f, 1f)] public float riverDensity = 1f;

        [Header("Eau douce : lacs de montagne")]
        [Tooltip("Taille de la grille de lacs en mètres : au plus un lac par case.")]
        public float lakeCellSize = 1400f;
        [Tooltip("Probabilité qu'une case contienne un lac (il n'apparaît que si le terrain y est assez haut). 0 = pas de lacs.")]
        [Range(0f, 1f)] public float lakeChance = 0.6f;
        [Tooltip("Rayon minimal et maximal des lacs, en mètres.")]
        public Vector2 lakeRadius = new Vector2(60f, 150f);
        [Tooltip("Profondeur des lacs en mètres.")]
        public float lakeDepth = 10f;
        [Tooltip("Altitude minimale du centre d'un lac, en fraction de la hauteur du monde (0.145 = environ 74 m pour 512 m, soit ~13 m au-dessus de la mer).")]
        [Range(0f, 0.6f)] public float lakeMinAltitude = 0.145f;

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
        [Tooltip("Plafond de textures par chunk. Chaque chunk n'en garde que ce qu'il montre vraiment, par groupes de 4 (4 = une seule passe de rendu, 8 = deux passes). Plus haut = plus de textures possibles sans coupure aux frontières. 0 = pas de limite.")]
        [Range(0, 16)] public int maxLayersPerChunk = 4;
        [Tooltip("Précision du relief près du joueur (en pixels d'écran). Plus bas = plus de triangles.")]
        [Range(1f, 100f)] public float heightmapPixelError = 4f;
        [Tooltip("Précision du relief au loin. Plus haut = beaucoup moins de triangles.")]
        [Range(1f, 200f)] public float farPixelError = 24f;
        [Tooltip("Jusqu'à quelle distance (en chunks) la précision proche s'applique, avant de passer progressivement à la précision lointaine.")]
        [Range(0, 8)] public int qualityNearChunks = 1;
        [Tooltip("Au-delà de cette distance (m), le terrain utilise une seule texture pré-mélangée : beaucoup plus rapide.")]
        public float basemapDistance = 450f;

        [Header("Rendu : ombres, collisions, reflets")]
        [Tooltip("Rayon (en chunks) où le terrain projette des ombres. Plus loin : pas d'ombre du terrain (il en reçoit toujours).")]
        [Range(0, 8)] public int shadowRadiusChunks = 2;
        [Tooltip("Rayon (en chunks) où le terrain a un collider. Chaque collider activé coûte un calcul de physique.")]
        [Range(0, 4)] public int colliderRadiusChunks = 1;
        [Tooltip("Coupe l'influence des Reflection Probes sur le terrain (économise un passage de rendu).")]
        public bool disableReflectionProbes = true;

        [Header("Rendu : brume de distance")]
        [Tooltip("Brume qui cache la limite du monde chargé, et plan de coupe de la caméra aligné sur cette limite.")]
        public bool distanceFog = true;
        [Tooltip("Couleur de l'horizon : à régler proche de la couleur du ciel à l'horizon.")]
        public Color fogColor = new Color(0.84f, 0.92f, 0.97f, 1f);
        [Tooltip("Fraction du rayon chargé à laquelle la brume est quasi opaque (0.85 = les chunks du bord sont invisibles).")]
        [Range(0.3f, 1f)] public float fogFullDistanceRatio = 0.85f;

        [Header("Rendu : végétation")]
        public float treeDistance = 600f;
        public float treeBillboardDistance = 600f;
        [Tooltip("Longueur du fondu entre arbre 3D et billboard.")]
        public float treeCrossFadeLength = 15f;
        [Tooltip("Nombre maximal d'arbres affichés en pleine qualité (les autres passent en LOD).")]
        [Range(1, 200)] public int maxFullLodTrees = 200;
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

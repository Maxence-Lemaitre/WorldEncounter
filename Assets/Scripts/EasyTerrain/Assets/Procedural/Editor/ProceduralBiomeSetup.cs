using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace EasyTerrain.Procedural.EditorTools
{
    /// <summary>
    /// Menu "Easy Terrain/Procedural/Créer biomes de base" : règle l'import des textures, crée ou met à jour
    /// les TerrainLayers, les profils, les trois biomes (Collines, Montagnes, Plateaux) et le ProceduralWorldSettings.
    /// Idempotent : un asset existant est mis à jour, jamais dupliqué. Les listes d'arbres, feuillage et détails
    /// des profils ne sont pas modifiées.
    /// </summary>
    public static class ProceduralBiomeSetup
    {
        #region Chemins
        private const string PlainsTextures = "Assets/Arts/Textures/Plains";
        private const string MountainTextures = "Assets/Arts/Textures/Mountain";
        private const string LayersFolder = "Assets/Arts/TerrainLayers";
        private const string ProfilesFolder = "Assets/Scripts/EasyTerrain/Data";
        private const string BiomesFolder = "Assets/Scripts/EasyTerrain/WorldData/Biomes";
        private const string SettingsPath = "Assets/Scripts/EasyTerrain/WorldData/WorldSettings_Base.asset";
        #endregion

        #region Définitions
        private sealed class LayerSpec
        {
            public string name; public string folder; public float tileSize;
            public LayerSpec(string name, string folder, float tileSize) { this.name = name; this.folder = folder; this.tileSize = tileSize; }
        }

        private static readonly LayerSpec Grass = new LayerSpec("Plains_Grass", PlainsTextures, 6f);
        private static readonly LayerSpec DryGrass = new LayerSpec("Plains_DryGrass", PlainsTextures, 6f);
        private static readonly LayerSpec Dirt = new LayerSpec("Plains_Dirt", PlainsTextures, 5f);
        private static readonly LayerSpec AlpineGrass = new LayerSpec("Mountain_AlpineGrass", MountainTextures, 6f);
        private static readonly LayerSpec Scree = new LayerSpec("Mountain_Scree", MountainTextures, 6f);
        private static readonly LayerSpec Rock = new LayerSpec("Mountain_Rock", MountainTextures, 12f);
        private static readonly LayerSpec Snow = new LayerSpec("Mountain_Snow", MountainTextures, 10f);

        private sealed class RuleSpec
        {
            public string label; public LayerSpec layer;
            public Vector2 height; public Vector2 slope;
            public float noiseScale = 35f, noiseAmount = 0.35f, weight = 1f;
        }

        private static RuleSpec Rule(string label, LayerSpec layer, float h0, float h1, float s0, float s1,
            float noiseScale = 35f, float noiseAmount = 0.35f) =>
            new RuleSpec { label = label, layer = layer, height = new Vector2(h0, h1), slope = new Vector2(s0, s1),
                           noiseScale = noiseScale, noiseAmount = noiseAmount };

        private static readonly RuleSpec[] HillsRules =
        {
            Rule("Herbe", Grass, 0, 250, 0, 22),
            Rule("Herbe sèche", DryGrass, 0, 250, 0, 20, 60f, 0.65f),
            Rule("Terre", Dirt, 0, 250, 15, 40),
        };

        private static readonly RuleSpec[] MountainRules =
        {
            Rule("Herbe alpine", AlpineGrass, 60, 230, 0, 28),
            Rule("Éboulis", Scree, 120, 420, 25, 45),
            Rule("Roche", Rock, 0, 1000, 38, 90),
            Rule("Neige", Snow, 270, 1000, 0, 48),
        };

        private static readonly RuleSpec[] PlateauRules =
        {
            Rule("Herbe sèche", DryGrass, 0, 1000, 0, 22, 60f, 0.5f),
            Rule("Terre", Dirt, 0, 1000, 15, 40),
            Rule("Roche", Rock, 0, 1000, 30, 90),
        };
        #endregion

        [MenuItem("Easy Terrain/Procedural/Créer biomes de base")]
        public static void CreateBaseBiomes()
        {
            EnsureFolder(LayersFolder);
            EnsureFolder(ProfilesFolder);
            EnsureFolder(BiomesFolder);

            var layers = new Dictionary<string, TerrainLayer>();
            foreach (var spec in new[] { Grass, DryGrass, Dirt, AlpineGrass, Scree, Rock, Snow })
            {
                var layer = SetupLayer(spec);
                if (layer != null) layers[spec.name] = layer;
            }
            if (layers.Count != 7)
            {
                Debug.LogError("[Biomes de base] Textures manquantes : création interrompue (voir erreurs ci-dessus).");
                return;
            }

            var hillsProfile = SetupProfile("ProfileHills", HillsRules, layers, 2);
            var mountainProfile = SetupProfile("ProfileMontains", MountainRules, layers, 3);
            var plateauProfile = SetupProfile("ProfilePlateaus", PlateauRules, layers, 4);

            var hills = SetupBiome("B_Collines", "Collines", ReliefStyle.Hills, BiomeRarity.Commun,
                new Vector2(0.2f, 0.85f), new Vector2(0f, 1f), hillsProfile);
            var mountains = SetupBiome("B_Montagnes", "Montagnes", ReliefStyle.Mountains, BiomeRarity.Commun,
                new Vector2(0f, 0.6f), new Vector2(0f, 1f), mountainProfile);
            var plateaus = SetupBiome("B_Plateaux", "Plateaux", ReliefStyle.Plateaus, BiomeRarity.PeuCommun,
                new Vector2(0.55f, 1f), new Vector2(0f, 0.7f), plateauProfile);

            SetupWorldSettings(hills, mountains, plateaus);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Biomes de base] 7 TerrainLayers, 3 profils, 3 biomes et " + SettingsPath + " prêts.");
        }

        #region Textures et couches
        private static TerrainLayer SetupLayer(LayerSpec spec)
        {
            var albedo = LoadTexture(spec.folder, spec.name + "_Albedo.png", TextureKind.Albedo);
            var normal = LoadTexture(spec.folder, spec.name + "_Normal.png", TextureKind.Normal);
            var mask = LoadTexture(spec.folder, spec.name + "_Mask.png", TextureKind.Mask);
            if (albedo == null || normal == null || mask == null) return null;

            string path = LayersFolder + "/" + spec.name + ".terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer == null)
            {
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, path);
            }
            layer.diffuseTexture = albedo;
            layer.normalMapTexture = normal;
            layer.maskMapTexture = mask;
            layer.normalScale = 1f;
            layer.tileSize = new Vector2(spec.tileSize, spec.tileSize);
            EditorUtility.SetDirty(layer);
            return layer;
        }

        private enum TextureKind { Albedo, Normal, Mask }

        private static Texture2D LoadTexture(string folder, string file, TextureKind kind)
        {
            string path = folder + "/" + file;
            if (!File.Exists(path))
            {
                Debug.LogError("[Biomes de base] Texture introuvable : " + path);
                return null;
            }

            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                bool changed = false;
                var wantedType = kind == TextureKind.Normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                bool wantedSrgb = kind == TextureKind.Albedo;
                if (importer.textureType != wantedType) { importer.textureType = wantedType; changed = true; }
                if (importer.sRGBTexture != wantedSrgb && kind != TextureKind.Normal) { importer.sRGBTexture = wantedSrgb; changed = true; }
                if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; changed = true; }
                if (importer.anisoLevel != 8) { importer.anisoLevel = 8; changed = true; }
                if (importer.textureCompression != TextureImporterCompression.Compressed)
                { importer.textureCompression = TextureImporterCompression.Compressed; changed = true; }
                if (changed) importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        #endregion

        #region Profils, biomes, réglages
        private static EasyTerrainProfile SetupProfile(string name, RuleSpec[] rules,
            Dictionary<string, TerrainLayer> layers, int seed)
        {
            string path = ProfilesFolder + "/" + name + ".asset";
            var profile = AssetDatabase.LoadAssetAtPath<EasyTerrainProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<EasyTerrainProfile>();
                profile.seed = seed;
                AssetDatabase.CreateAsset(profile, path);
            }

            var wanted = new List<LayerRule>();
            foreach (var spec in rules)
            {
                // Une règle existante (même libellé) garde ses réglages d'anti-répétition ; seules les valeurs du brief sont réappliquées.
                var rule = profile.layers.Find(r => r.label == spec.label) ?? new LayerRule();
                rule.label = spec.label;
                rule.layer = layers[spec.layer.name];
                rule.weight = spec.weight;
                rule.heightRange = spec.height;
                rule.slopeRange = spec.slope;
                rule.noiseScale = spec.noiseScale;
                rule.noiseAmount = spec.noiseAmount;
                wanted.Add(rule);
            }
            profile.layers = wanted;
            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static BiomeDefinition SetupBiome(string assetName, string displayName, ReliefStyle style,
            BiomeRarity rarity, Vector2 temperature, Vector2 humidity, EasyTerrainProfile profile)
        {
            string path = BiomesFolder + "/" + assetName + ".asset";
            var biome = AssetDatabase.LoadAssetAtPath<BiomeDefinition>(path);
            bool isNew = biome == null;
            if (isNew)
            {
                biome = ScriptableObject.CreateInstance<BiomeDefinition>();
                AssetDatabase.CreateAsset(biome, path);
            }

            biome.displayName = displayName;
            biome.rarity = rarity;
            biome.temperatureRange = temperature;
            biome.humidityRange = humidity;
            biome.profile = profile;
            if (isNew) biome.ApplyPreset(style); // relief réglable à la main ensuite : pas réécrasé au relancement
            EditorUtility.SetDirty(biome);
            return biome;
        }

        private static void SetupWorldSettings(BiomeDefinition hills, BiomeDefinition mountains, BiomeDefinition plateaus)
        {
            var settings = AssetDatabase.LoadAssetAtPath<ProceduralWorldSettings>(SettingsPath);
            bool isNew = settings == null;
            if (isNew)
            {
                settings = ScriptableObject.CreateInstance<ProceduralWorldSettings>();
                settings.worldHeight = 512f;
                settings.maxLayersPerChunk = 4;
                AssetDatabase.CreateAsset(settings, SettingsPath);
            }

            // Collines en premier : biome de secours. Les biomes ajoutés à la main restent en place.
            settings.biomes.RemoveAll(b => b == null);
            foreach (var biome in new[] { plateaus, mountains, hills })
            {
                settings.biomes.Remove(biome);
                if (biome == hills) settings.biomes.Insert(0, biome);
                else settings.biomes.Add(biome);
            }
            EditorUtility.SetDirty(settings);
        }
        #endregion

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}

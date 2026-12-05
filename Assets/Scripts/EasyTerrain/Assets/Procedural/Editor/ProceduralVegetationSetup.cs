using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace EasyTerrain.Procedural.EditorTools
{
    /// <summary>
    /// Branche les modèles de végétation (Assets/Arts/Vegetation) sur les profils de biomes :
    /// prefabs avec matériaux instanciés (et feuillage découpé), puis règles d'arbres, de buissons et d'herbe.
    ///
    /// Idempotent : une règle déjà présente (même nom) n'est jamais modifiée ni dupliquée, les réglages faits à la main sont gardés.
    /// </summary>
    public static class ProceduralVegetationSetup
    {
        #region Chemins
        private const string NatureKit = "Assets/Arts/Vegetation/NatureKit/Models/";
        private const string NatureExt = "Assets/Arts/Vegetation/NatureKitExtended/Models/";
        private const string PrefabFolder = "Assets/Arts/Vegetation/Prefabs";
        private const string MaterialFolder = "Assets/Arts/Vegetation/Materials";
        private const string ProfileFolder = "Assets/Scripts/EasyTerrain/Data/";
        private const string LayerFolder = "Assets/Arts/TerrainLayers/";
        private static readonly string[] SettingsPaths =
        {
            "Assets/Scripts/EasyTerrain/WorldData/WorldSettings.asset",
            "Assets/Scripts/EasyTerrain/WorldData/WorldSettings_Base.asset",
        };
        #endregion

        [MenuItem("Easy Terrain/Procedural/Brancher la végétation")]
        public static void WireVegetation()
        {
            EnsureFolder(PrefabFolder);
            EnsureFolder(MaterialFolder);

            WireHills();
            WirePlateaus();
            WireMountains();
            WireIslands();

            foreach (string path in SettingsPaths)
            {
                var settings = AssetDatabase.LoadAssetAtPath<ProceduralWorldSettings>(path);
                if (settings == null || settings.generateTrees) continue;
                settings.generateTrees = true;
                EditorUtility.SetDirty(settings);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Végétation] Profils branchés (arbres, buissons, herbe). Lance le Play pour voir le résultat.");
        }

        #region Biomes
        private static void WireHills()
        {
            var p = Profile("ProfileHills");
            if (p == null) return;
            var grass = Layer("Plains_Grass");

            for (int i = 1; i <= 5; i++)
                Tree(p.trees, "Chêne " + i, Prefab(NatureKit, "CommonTree_" + i), 6f, 6f, 64f, 230f, 24f, null, 1.3f, 2.0f, 0.65f, 70f);
            for (int i = 1; i <= 3; i++)
                Tree(p.trees, "Bouleau " + i, Prefab(NatureExt, "BirchTree_" + i), 2f, 6f, 64f, 230f, 24f, null, 1.5f, 2.2f, 0.7f, 60f);
            for (int i = 1; i <= 2; i++)
                Tree(p.trees, "Arbre mort " + i, Prefab(NatureKit, "DeadTree_" + i), 0.6f, 12f, 64f, 230f, 28f, null, 1.2f, 1.8f, 0.2f, 100f);

            Tree(p.foliage, "Buisson", Prefab(NatureKit, "Bush_Common"), 14f, 3f, 64f, 230f, 28f, grass, 1.1f, 1.8f, 0.7f, 35f);
            Tree(p.foliage, "Buisson fleuri", Prefab(NatureKit, "Bush_Common_Flowers"), 5f, 3f, 64f, 230f, 28f, grass, 1.1f, 1.7f, 0.8f, 30f);
            Tree(p.foliage, "Fougère", Prefab(NatureKit, "Fern_1"), 22f, 1.5f, 64f, 230f, 30f, grass, 1.2f, 2.0f, 0.8f, 25f);
            Tree(p.foliage, "Plante 1", Prefab(NatureKit, "Plant_1"), 10f, 2f, 64f, 230f, 30f, grass, 1.1f, 1.8f, 0.7f, 20f);
            Tree(p.foliage, "Plante 7", Prefab(NatureKit, "Plant_7"), 8f, 2f, 64f, 230f, 30f, grass, 1.1f, 1.8f, 0.7f, 20f);
            Tree(p.foliage, "Champignon", Prefab(NatureKit, "Mushroom_Common"), 3f, 3f, 64f, 230f, 30f, grass, 1.5f, 2.5f, 0.9f, 15f);
            for (int i = 1; i <= 3; i++)
                Tree(p.foliage, "Rocher " + i, Prefab(NatureKit, "Rock_Medium_" + i), 2.5f, 8f, 64f, 250f, 55f, null, 0.8f, 2.2f, 0.4f, 60f);

            Detail(p.details, "Herbe courte", Prefab(NatureKit, "Grass_Common_Short"), 12, 0.9f, 1.5f, grass, 0.65f, 14f, 30f);
            Detail(p.details, "Herbe haute", Prefab(NatureKit, "Grass_Common_Tall"), 6, 0.9f, 1.4f, grass, 0.7f, 18f, 25f);
            Detail(p.details, "Trèfle", Prefab(NatureKit, "Clover_1"), 3, 0.9f, 1.4f, grass, 0.8f, 10f, 25f);
            Detail(p.details, "Fleur 3", Prefab(NatureKit, "Flower_3_Single"), 2, 0.9f, 1.3f, grass, 0.9f, 10f, 25f);
            Detail(p.details, "Fleur 4", Prefab(NatureKit, "Flower_4_Single"), 2, 0.9f, 1.3f, grass, 0.9f, 10f, 25f);
            Save(p);
        }

        private static void WirePlateaus()
        {
            var p = Profile("ProfilePlateaus");
            if (p == null) return;
            var dry = Layer("Plains_DryGrass");

            for (int i = 1; i <= 5; i++)
                Tree(p.trees, "Arbre tordu " + i, Prefab(NatureKit, "TwistedTree_" + i), 2f, 8f, 64f, 400f, 26f, null, 1.3f, 2.0f, 0.6f, 80f);
            for (int i = 1; i <= 3; i++)
                Tree(p.trees, "Arbre mort " + i, Prefab(NatureKit, "DeadTree_" + i), 1.2f, 10f, 64f, 400f, 28f, null, 1.2f, 1.9f, 0.4f, 90f);

            Tree(p.foliage, "Buisson", Prefab(NatureKit, "Bush_Common"), 6f, 3f, 64f, 400f, 28f, dry, 1.0f, 1.6f, 0.7f, 40f);
            Tree(p.foliage, "Plante 1", Prefab(NatureKit, "Plant_1_Big"), 5f, 3f, 64f, 400f, 30f, dry, 1.0f, 1.6f, 0.7f, 30f);
            for (int i = 1; i <= 3; i++)
                Tree(p.foliage, "Rocher " + i, Prefab(NatureKit, "Rock_Medium_" + i), 5f, 6f, 64f, 450f, 60f, null, 0.9f, 2.6f, 0.5f, 70f);
            for (int i = 1; i <= 4; i++)
                Tree(p.foliage, "Rocher rond " + i, Prefab(NatureKit, "Pebble_Round_" + i), 4f, 2f, 64f, 450f, 45f, null, 1.5f, 4.0f, 0.5f, 40f);

            Detail(p.details, "Herbe folle courte", Prefab(NatureKit, "Grass_Wispy_Short"), 12, 0.9f, 1.5f, dry, 0.6f, 16f, 30f);
            Detail(p.details, "Herbe folle haute", Prefab(NatureKit, "Grass_Wispy_Tall"), 6, 0.9f, 1.4f, dry, 0.7f, 20f, 25f);
            Save(p);
        }

        private static void WireMountains()
        {
            var p = Profile("ProfileMontains");
            if (p == null) return;
            var alpine = Layer("Mountain_AlpineGrass");

            for (int i = 1; i <= 5; i++)
                Tree(p.trees, "Pin " + i, Prefab(NatureKit, "Pine_" + i), 5f, 5f, 64f, 215f, 28f, null, 1.5f, 2.4f, 0.65f, 70f);
            for (int i = 1; i <= 3; i++)
                Tree(p.trees, "Pin enneigé " + i, Prefab(NatureExt, "PineTree_Snow_" + i), 2f, 7f, 200f, 330f, 28f, null, 1.5f, 2.4f, 0.65f, 80f);
            for (int i = 1; i <= 2; i++)
                Tree(p.trees, "Arbre mort " + i, Prefab(NatureKit, "DeadTree_" + i), 0.8f, 10f, 64f, 330f, 30f, null, 1.2f, 1.9f, 0.3f, 100f);

            Tree(p.foliage, "Fougère", Prefab(NatureKit, "Fern_1"), 10f, 2f, 64f, 230f, 32f, alpine, 1.2f, 2.0f, 0.8f, 25f);
            Tree(p.foliage, "Champignon", Prefab(NatureKit, "Mushroom_Laetiporus"), 1.5f, 4f, 64f, 230f, 32f, alpine, 1.5f, 2.5f, 0.9f, 15f);
            for (int i = 1; i <= 3; i++)
                Tree(p.foliage, "Rocher " + i, Prefab(NatureKit, "Rock_Medium_" + i), 7f, 6f, 64f, 600f, 75f, null, 1.0f, 3.0f, 0.5f, 60f);

            Detail(p.details, "Herbe folle courte", Prefab(NatureKit, "Grass_Wispy_Short"), 8, 0.9f, 1.4f, alpine, 0.7f, 16f, 30f);
            Save(p);
        }

        private static void WireIslands()
        {
            var p = Profile("ProfileIslands");
            if (p == null) return;
            var sand = Layer("Island_Sand");
            var grass = Layer("Plains_Grass");

            for (int i = 1; i <= 4; i++)
                Tree(p.trees, "Palmier " + i, Prefab(NatureExt, "PalmTree_" + i), 3f, 6f, 63f, 120f, 22f, null, 1.6f, 2.6f, 0.6f, 50f);

            Tree(p.foliage, "Buisson", Prefab(NatureKit, "Bush_Common"), 5f, 3f, 63f, 120f, 28f, grass, 1.0f, 1.6f, 0.7f, 30f);
            Tree(p.foliage, "Fougère", Prefab(NatureKit, "Fern_1"), 8f, 2f, 63f, 120f, 30f, grass, 1.2f, 2.0f, 0.8f, 25f);
            for (int i = 1; i <= 3; i++)
                Tree(p.foliage, "Galet " + i, Prefab(NatureKit, "Pebble_Round_" + i), 6f, 2f, 61f, 80f, 40f, sand, 1.5f, 3.5f, 0.5f, 30f);

            Detail(p.details, "Herbe folle courte", Prefab(NatureKit, "Grass_Wispy_Short"), 8, 0.9f, 1.4f, grass, 0.65f, 14f, 28f);
            Save(p);
        }
        #endregion

        #region Règles
        private static void Tree(List<TreeRule> list, string label, GameObject prefab, float perHectare, float spacing,
            float h0, float h1, float maxSlope, TerrainLayer onlyOn, float scaleMin, float scaleMax, float clumping, float clumpScale)
        {
            if (prefab == null) return;
            foreach (TreeRule r in list) if (r.label == label) return;     // déjà là : on ne touche pas aux réglages manuels
            list.Add(new TreeRule
            {
                label = label, prefab = prefab, treesPerHectare = perHectare, minSpacing = spacing,
                heightRange = new Vector2(h0, h1), maxSlope = maxSlope,
                onlyOnLayer = onlyOn, minLayerWeight = onlyOn != null ? 0.45f : 0.5f,
                scaleRange = new Vector2(scaleMin, scaleMax), colorVariation = 0.15f,
                clumping = clumping, clumpScale = clumpScale
            });
        }

        private static void Detail(List<DetailRule> list, string label, GameObject prefab, int density, float widthMin, float widthMax,
            TerrainLayer onlyOn, float clumping, float clumpScale, float maxSlope)
        {
            if (prefab == null) return;
            MakeMeshReadable(prefab);
            foreach (DetailRule r in list) if (r.label == label) return;
            list.Add(new DetailRule
            {
                label = label, useMesh = true, prefab = prefab, density = density,
                widthRange = new Vector2(widthMin, widthMax), heightRange = new Vector2(widthMin, widthMax),
                healthyColor = Color.white, dryColor = new Color(0.85f, 0.8f, 0.65f, 1f),
                altitudeRange = new Vector2(0f, 1000f), maxSlope = maxSlope,
                onlyOnLayer = onlyOn, clumping = clumping, clumpScale = clumpScale
            });
        }

        /// <summary>Le Terrain lit le maillage des détails côté CPU : sans Read/Write sur le FBX source, l'herbe n'apparaît pas.</summary>
        private static void MakeMeshReadable(GameObject prefab)
        {
            foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                string meshPath = AssetDatabase.GetAssetPath(mf.sharedMesh);
                if (AssetImporter.GetAtPath(meshPath) is ModelImporter importer && !importer.isReadable)
                {
                    importer.isReadable = true;
                    importer.SaveAndReimport();
                }
            }
        }

        private static EasyTerrainProfile Profile(string name)
        {
            var p = AssetDatabase.LoadAssetAtPath<EasyTerrainProfile>(ProfileFolder + name + ".asset");
            if (p == null) Debug.LogWarning("[Végétation] Profil introuvable : " + name + " (lance d'abord 'Créer biomes de base').");
            return p;
        }

        private static TerrainLayer Layer(string name) => AssetDatabase.LoadAssetAtPath<TerrainLayer>(LayerFolder + name + ".terrainlayer");

        private static void Save(Object o) { EditorUtility.SetDirty(o); }
        #endregion

        #region Prefabs et matériaux
        /// <summary>Prefab du modèle (créé au besoin) : matériaux instanciés, feuillage découpé, ombres.</summary>
        private static GameObject Prefab(string modelFolder, string modelName)
        {
            string pack = modelFolder.Contains("Extended") ? "Ext" : "Kit";
            string path = PrefabFolder + "/" + pack + "_" + modelName + ".prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelFolder + modelName + ".fbx");
            if (model == null) { Debug.LogWarning("[Végétation] Modèle introuvable : " + modelFolder + modelName); return null; }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>())
            {
                Material[] source = renderer.sharedMaterials;
                var result = new Material[source.Length];
                for (int i = 0; i < source.Length; i++) result[i] = VegetationMaterial(pack, source[i]);
                renderer.sharedMaterials = result;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            var prefab = PrefabUtility.SaveAsPrefabAsset(instance, path);
            Object.DestroyImmediate(instance);
            return prefab;
        }

        private static Material VegetationMaterial(string pack, Material source)
        {
            if (source == null) return null;
            string path = MaterialFolder + "/" + pack + "_" + source.name + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            var m = new Material(source) { name = pack + "_" + source.name, enableInstancing = true };
            string n = source.name;
            bool cutout = n.StartsWith("Leaves") || n.StartsWith("Leaf") || n == "Grass" || n == "Flowers";
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.08f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (cutout)
            {
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", 0.45f);
                m.SetFloat("_Cull", 0f);
                m.EnableKeyword("_ALPHATEST_ON");
                m.SetOverrideTag("RenderType", "TransparentCutout");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        private static void EnsureFolder(string path)
        {
            string[] parts = path.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
        #endregion
    }
}

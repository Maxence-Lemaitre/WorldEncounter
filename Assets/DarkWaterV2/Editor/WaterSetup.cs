using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DarkWater.EditorTools
{
    /// <summary>Menu Tools > DarkWater : crée le matériau, les profils et l'objet Ocean en un clic.</summary>
    public static class WaterSetup
    {
        private const string ShaderName = "DarkWater/Ocean";

        [MenuItem("Tools/DarkWater/1 - Activer Depth + Opaque Texture (URP)")]
        public static void EnableUrpTextures()
        {
            RenderPipelineAsset rp = GraphicsSettings.currentRenderPipeline;
            if (rp == null)
            {
                EditorUtility.DisplayDialog("DarkWater", "Aucun URP Asset actif dans Project Settings > Graphics.", "OK");
                return;
            }
            var so = new SerializedObject(rp);
            SerializedProperty depth = so.FindProperty("m_RequireDepthTexture");
            SerializedProperty opaque = so.FindProperty("m_RequireOpaqueTexture");
            if (depth == null || opaque == null)
            {
                EditorUtility.DisplayDialog("DarkWater", "Propriétés URP introuvables. Active-les à la main dans l'URP Asset : Depth Texture + Opaque Texture.", "OK");
                return;
            }
            depth.boolValue = true;
            opaque.boolValue = true;
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(rp);
            AssetDatabase.SaveAssets();
            Debug.Log("[DarkWater] Depth Texture et Opaque Texture activés sur " + rp.name);
        }

        [MenuItem("Tools/DarkWater/2 - Créer l'océan dans la scène")]
        public static void CreateOcean()
        {
            string root = FindPackRoot();
            if (root == null)
            {
                EditorUtility.DisplayDialog("DarkWater", "Shader " + ShaderName + " introuvable (erreur de compilation du shader ? regarde la Console).", "OK");
                return;
            }

            string matDir = EnsureFolder(root, "Materials");
            string profDir = EnsureFolder(root, "Profiles");
            Material mat = CreateMaterial(root, matDir);

            WaterProfile dark = CreateProfile(profDir, "Water_DarkSea", WaterPresets.DarkSea());
            CreateProfile(profDir, "Water_CursedSwamp", WaterPresets.CursedSwamp());
            CreateProfile(profDir, "Water_Storm", WaterPresets.Storm());
            CreateProfile(profDir, "Water_Spectral", WaterPresets.Spectral());

            var go = new GameObject("Ocean");
            Undo.RegisterCreatedObjectUndo(go, "Create Ocean");
            var surface = go.AddComponent<WaterSurface>();
            go.AddComponent<WaterClipmap>();
            go.AddComponent<WaterMoodBlender>();
            go.AddComponent<WaterZoneManager>();
            var ripples = go.AddComponent<WaterRipples>();

            var so = new SerializedObject(surface);
            so.FindProperty("sourceMaterial").objectReferenceValue = mat;
            so.FindProperty("profile").objectReferenceValue = dark;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Le shader de simulation doit rester référencé pour être inclus dans les builds.
            var ro = new SerializedObject(ripples);
            ro.FindProperty("simShader").objectReferenceValue = Shader.Find("Hidden/DarkWater/RippleSim");
            ro.ApplyModifiedPropertiesWithoutUndo();

            Selection.activeGameObject = go;
            Debug.Log("[DarkWater] Océan créé. Règle le Y du transform sur ton niveau de la mer et la Far Clip Plane de la caméra à 3000+.");
        }

        [MenuItem("Tools/DarkWater/3 - Ajouter une zone d'eau (marais)")]
        public static void CreateZone()
        {
            var go = new GameObject("WaterZone_Marais");
            Undo.RegisterCreatedObjectUndo(go, "Create Water Zone");
            go.AddComponent<WaterZone>();

            SceneView sv = SceneView.lastActiveSceneView;
            if (sv != null)
            {
                Vector3 p = sv.pivot;
                WaterSurface ocean = Object.FindAnyObjectByType<WaterSurface>();
                if (ocean != null) p.y = ocean.transform.position.y;
                go.transform.position = p;
            }
            Selection.activeGameObject = go;
            Debug.Log("[DarkWater] Zone créée (preset marais). Clic droit sur le composant WaterZone pour changer de preset.");
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Dossier racine du pack = parent du dossier contenant le shader.</summary>
        private static string FindPackRoot()
        {
            foreach (string guid in AssetDatabase.FindAssets("DarkWaterOcean t:Shader"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Shader.Find(ShaderName) == null) continue;
                string shaders = Path.GetDirectoryName(path).Replace('\\', '/');
                return Path.GetDirectoryName(shaders).Replace('\\', '/');
            }
            return null;
        }

        private static string EnsureFolder(string parent, string name)
        {
            string path = parent + "/" + name;
            if (!AssetDatabase.IsValidFolder(path)) AssetDatabase.CreateFolder(parent, name);
            return path;
        }

        private static Material CreateMaterial(string root, string matDir)
        {
            string path = matDir + "/DarkWater_Ocean.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find(ShaderName)) { name = "DarkWater_Ocean" };
                AssetDatabase.CreateAsset(mat, path);
            }
            AssignTexture(mat, "_NormalA", "Water_Normal_A");
            AssignTexture(mat, "_NormalB", "Water_Normal_B");
            AssignTexture(mat, "_FoamTex", "Water_Foam");
            AssignTexture(mat, "_CausticsTex", "Water_Caustics");
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        private static void AssignTexture(Material mat, string property, string assetName)
        {
            foreach (string guid in AssetDatabase.FindAssets(assetName + " t:Texture2D"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) != assetName) continue;
                mat.SetTexture(property, AssetDatabase.LoadAssetAtPath<Texture2D>(path));
                return;
            }
            Debug.LogWarning("[DarkWater] Texture introuvable : " + assetName);
        }

        private static WaterProfile CreateProfile(string dir, string name, WaterState state)
        {
            string path = dir + "/" + name + ".asset";
            var profile = AssetDatabase.LoadAssetAtPath<WaterProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<WaterProfile>();
                profile.state = state;
                AssetDatabase.CreateAsset(profile, path);
            }
            return profile;
        }
    }
}

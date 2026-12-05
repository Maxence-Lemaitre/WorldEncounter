using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace EasyTerrain.Sky.EditorTools
{
    /// <summary>
    /// Menu "Easy Terrain/Jour-Nuit/Ajouter le cycle à la scène" : règle l'import des deux panoramas, crée le matériau de
    /// ciel et le profil de post-process, puis ajoute à la scène l'objet "DayNightCycle" (cycle + volume global) et active
    /// le post-process sur la caméra. Idempotent : un asset ou un objet existant est complété, jamais dupliqué, et les
    /// réglages déjà faits à la main ne sont pas écrasés.
    /// </summary>
    public static class DayNightSetup
    {
        #region Chemins
        private const string DayTexturePath = "Assets/Arts/Skybox/Skybox_DarkFantasy_Day.png";
        private const string NightTexturePath = "Assets/Arts/Skybox/Skybox_DarkFantasy_Night_1.png";
        private const string SkyMaterialPath = "Assets/Arts/Skybox/M_DayNightSkybox.mat";
        private const string VolumeProfilePath = "Assets/Settings/DayNightVolumeProfile.asset";
        private const string ShaderName = "EasyTerrain/DayNightSkybox";
        private const string ObjectName = "DayNightCycle";
        #endregion

        [MenuItem("Easy Terrain/Jour-Nuit/Ajouter le cycle à la scène")]
        public static void AddToScene()
        {
            Texture2D day = ConfigurePanorama(DayTexturePath);
            Texture2D night = ConfigurePanorama(NightTexturePath);
            if (day == null || night == null)
            {
                Debug.LogError("[Jour-Nuit] Panoramas introuvables : " + DayTexturePath + " / " + NightTexturePath);
                return;
            }

            Material sky = EnsureSkyMaterial(day, night);
            if (sky == null) return;
            VolumeProfile profile = EnsureVolumeProfile();
            EnsureSceneObject(sky, profile);
            EnableCameraPostProcessing();

            RenderSettings.skybox = sky;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("[Jour-Nuit] Cycle ajouté. Touche de debug : N (changer d'état, en fondu).");
        }

        #region Assets
        /// <summary>Panorama équirectangulaire : répétition horizontale (pas de couture), pas de répétition verticale.</summary>
        private static Texture2D ConfigurePanorama(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return null;

            bool changed = false;
            if (importer.wrapModeU != TextureWrapMode.Repeat) { importer.wrapModeU = TextureWrapMode.Repeat; changed = true; }
            if (importer.wrapModeV != TextureWrapMode.Clamp) { importer.wrapModeV = TextureWrapMode.Clamp; changed = true; }
            if (importer.maxTextureSize < 4096) { importer.maxTextureSize = 4096; changed = true; }
            if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; changed = true; }
            if (importer.filterMode != FilterMode.Trilinear) { importer.filterMode = FilterMode.Trilinear; changed = true; }
            if (changed) importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material EnsureSkyMaterial(Texture2D day, Texture2D night)
        {
            Shader shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                Debug.LogError("[Jour-Nuit] Shader introuvable : " + ShaderName + " (attends la fin de la compilation puis relance le menu).");
                return null;
            }

            var material = AssetDatabase.LoadAssetAtPath<Material>(SkyMaterialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, SkyMaterialPath);
            }
            if (material.GetTexture("_DayTex") == null) material.SetTexture("_DayTex", day);
            if (material.GetTexture("_NightTex") == null) material.SetTexture("_NightTex", night);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static VolumeProfile EnsureVolumeProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumeProfilePath);
            }

            // Réglages de base : DayNightCycle pilote ensuite exposition, saturation, bloom, vignette... selon l'état.
            if (Ensure(profile, out Tonemapping tonemapping))
                tonemapping.mode.Override(TonemappingMode.ACES);
            if (Ensure(profile, out Bloom bloom))
            {
                bloom.threshold.Override(0.9f);
                bloom.scatter.Override(0.7f);
                bloom.intensity.Override(0.3f);
            }
            if (Ensure(profile, out ColorAdjustments adjustments))
            {
                adjustments.postExposure.Override(0f);
                adjustments.contrast.Override(0f);
                adjustments.saturation.Override(0f);
                adjustments.colorFilter.Override(Color.white);
            }
            if (Ensure(profile, out WhiteBalance whiteBalance)) whiteBalance.temperature.Override(0f);
            if (Ensure(profile, out Vignette vignette))
            {
                vignette.intensity.Override(0.2f);
                vignette.smoothness.Override(0.45f);
            }
            if (Ensure(profile, out FilmGrain grain))
            {
                grain.type.Override(FilmGrainLookup.Thin1);
                grain.intensity.Override(0.12f);
                grain.response.Override(0.8f);
            }

            EditorUtility.SetDirty(profile);
            return profile;
        }

        /// <summary>Retourne le composant du profil, en le créant (comme sous-asset) s'il manque. true = il vient d'être créé.</summary>
        private static bool Ensure<T>(VolumeProfile profile, out T component) where T : VolumeComponent
        {
            if (profile.TryGet(out component)) return false;
            component = profile.Add<T>(true);
            component.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(component, profile);
            return true;
        }
        #endregion

        #region Scène
        private static void EnsureSceneObject(Material sky, VolumeProfile profile)
        {
            var cycle = Object.FindAnyObjectByType<DayNightCycle>();
            GameObject go;
            if (cycle != null) go = cycle.gameObject;
            else
            {
                go = new GameObject(ObjectName);
                Undo.RegisterCreatedObjectUndo(go, "Ajouter le cycle jour-nuit");
                cycle = go.AddComponent<DayNightCycle>();
            }

            var volume = go.GetComponent<Volume>();
            if (volume == null) volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            if (volume.sharedProfile == null) volume.sharedProfile = profile;

            Light sun = FindDirectionalLight();
            var so = new SerializedObject(cycle);
            Assign(so, "skyMaterial", sky);
            Assign(so, "postProcessVolume", volume);
            if (sun != null) Assign(so, "sun", sun);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>N'écrase pas une référence déjà posée à la main.</summary>
        private static void Assign(SerializedObject so, string property, Object value)
        {
            SerializedProperty p = so.FindProperty(property);
            if (p != null && p.objectReferenceValue == null) p.objectReferenceValue = value;
        }

        private static Light FindDirectionalLight()
        {
            if (RenderSettings.sun != null) return RenderSettings.sun;
            foreach (Light l in Object.FindObjectsByType<Light>())
                if (l.type == LightType.Directional) return l;
            return null;
        }

        private static void EnableCameraPostProcessing()
        {
            foreach (Camera cam in Object.FindObjectsByType<Camera>())
            {
                if (cam.targetTexture != null) continue;
                UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
                if (data == null || data.renderPostProcessing) continue;
                Undo.RecordObject(data, "Activer le post-process");
                data.renderPostProcessing = true;
                EditorUtility.SetDirty(data);
            }
        }
        #endregion
    }
}

using UnityEditor;
using UnityEngine;

namespace DarkWater.EditorTools
{
    /// <summary>
    /// Règle automatiquement les textures du pack à l'import :
    /// Water_Normal* = Normal Map, Water_Foam / Water_Caustics = linéaire (sRGB off).
    /// Ne s'applique qu'au premier import (n'écrase pas tes réglages ensuite).
    /// </summary>
    public sealed class WaterTextureImporter : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetImporter.importSettingsMissing) return;
            if (!assetPath.Contains("/DarkWater/Textures/")) return;

            var importer = (TextureImporter)assetImporter;
            string file = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;

            if (file.StartsWith("Water_Normal")) importer.textureType = TextureImporterType.NormalMap;
            else if (file.StartsWith("Water_Foam") || file.StartsWith("Water_Caustics")) importer.sRGBTexture = false;
        }
    }
}

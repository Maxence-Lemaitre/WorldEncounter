using UnityEngine;

namespace EasyTerrain.Voxel
{
    /// <summary>
    /// Palette de matériaux d'un biome : bloc de surface, sous-couche (+ épaisseur), roche profonde, et une couche d'accent
    /// (neige, sable...) qui apparaît au-dessus d'une altitude. Textures -> Texture2DArray (triplanar) ; les couleurs servent
    /// de repli (modèle de test sans texture).
    /// </summary>
    [CreateAssetMenu(menuName = "Easy Terrain/Voxel/Palette", fileName = "VoxelPalette")]
    public sealed class VoxelPalette : ScriptableObject
    {
        [Header("Textures (albedo)")]
        public Texture2D surfaceTexture;
        public Texture2D subTexture;
        public Texture2D deepTexture;
        public Texture2D accentTexture;

        [Header("Couleurs de repli (sans texture)")]
        public Color surfaceColor = new Color(0.36f, 0.60f, 0.22f);
        public Color subColor = new Color(0.45f, 0.33f, 0.20f);
        public Color deepColor = new Color(0.46f, 0.46f, 0.49f);
        public Color accentColor = new Color(0.94f, 0.96f, 1f);

        [Header("Épaisseurs (mètres)")]
        [Min(0.05f)] public float surfaceThickness = 0.8f;
        [Min(0.05f)] public float subThickness = 2.5f;

        [Header("Couche d'accent (neige)")]
        [Tooltip("Altitude monde où l'accent commence. Très grand = désactivé.")]
        public float accentStart = 1e6f;
        [Min(0.1f)] public float accentFade = 12f;
    }
}

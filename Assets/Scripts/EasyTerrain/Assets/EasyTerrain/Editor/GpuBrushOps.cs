using UnityEditor;
using UnityEngine;
using UnityEngine.TerrainTools;

namespace EasyTerrain.EditorTools
{
    /// <summary>
    /// Pinceaux relief + texture exécutés sur le GPU (TerrainPaintUtility / PaintContext), comme les outils natifs d'Unity :
    /// seule la zone sous le pinceau est touchée, plus aucune copie de tableaux CPU. Le masque d'overlay (taches) est
    /// calculé en CPU sur une petite texture couvrant uniquement le disque du pinceau, pour rester identique à la
    /// peinture automatique (même bruit).
    /// </summary>
    public static class GpuBrushOps
    {
        private const string ShaderName = "Hidden/EasyTerrain/PaintBrush";
        private const float NormalizedHeightScale = 32766f / 65535f;   // une heightmap Unity stocke hauteur normalisée * cette valeur
        private const float MaskTexelMeters = 0.25f;
        private const int MaskMinSize = 16, MaskMaxSize = 256;

        private const int PassRaise = 0, PassFlatten = 1, PassSmooth = 2, PassLayer = 3;

        private static Material material;
        private static Texture2D maskTexture;

        public static bool Available => GetMaterial() != null;

        private static Material GetMaterial()
        {
            if (material != null) return material;

            Shader shader = Shader.Find(ShaderName);
            if (shader == null) return null;
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            return material;
        }

        #region Relief
        public static void PaintHeight(Terrain terrain, Vector3 hitWorld, float radiusMeters, float strength, HeightBrushKind kind, float flattenHeightMeters)
        {
            Material mat = GetMaterial();
            if (mat == null) return;

            float sizeY = terrain.terrainData.size.y;
            BrushTransform xform = MakeTransform(terrain, hitWorld, radiusMeters);
            PaintContext ctx = TerrainPaintUtility.BeginPaintHeightmap(terrain, xform.GetBrushXYBounds());
            if (ctx == null) return;

            TerrainPaintUtility.SetupTerrainToolMaterialProperties(ctx, xform, mat);
            mat.SetFloat("_MaxHeight", NormalizedHeightScale);
            mat.SetFloat("_Strength", strength);

            int pass;
            switch (kind)
            {
                case HeightBrushKind.Raise:
                case HeightBrushKind.Lower:
                    // même échelle que l'ancien pinceau CPU : 0,4 m par coup à force 1
                    float meters = strength * 0.4f * (kind == HeightBrushKind.Raise ? 1f : -1f);
                    mat.SetFloat("_Amount", meters / sizeY * NormalizedHeightScale);
                    pass = PassRaise;
                    break;
                case HeightBrushKind.Flatten:
                    mat.SetFloat("_Target", Mathf.Clamp01(flattenHeightMeters / sizeY) * NormalizedHeightScale);
                    pass = PassFlatten;
                    break;
                default:
                    pass = PassSmooth;
                    break;
            }

            Graphics.Blit(ctx.sourceRenderTexture, ctx.destinationRenderTexture, mat, pass);
            TerrainPaintUtility.EndPaintHeightmap(ctx, "Easy Terrain : relief");
        }
        #endregion

        #region Texture
        /// <summary>Peint "layer" dans un disque ; avec un masque de bruit = taches seulement (overlay / variante).</summary>
        public static void PaintLayer(Terrain terrain, Vector3 hitWorld, float radiusMeters, float strength, TerrainLayer layer, MaskParams? mask)
        {
            Material mat = GetMaterial();
            if (mat == null || layer == null) return;

            BrushTransform xform = MakeTransform(terrain, hitWorld, radiusMeters);
            PaintContext ctx = TerrainPaintUtility.BeginPaintTexture(terrain, xform.GetBrushXYBounds(), layer);
            if (ctx == null) return;

            TerrainPaintUtility.SetupTerrainToolMaterialProperties(ctx, xform, mat);
            mat.SetFloat("_Strength", strength);
            mat.SetFloat("_UseMask", mask.HasValue ? 1f : 0f);
            mat.SetTexture("_MaskTex", mask.HasValue ? BakeMask(hitWorld, radiusMeters, mask.Value) : Texture2D.whiteTexture);

            Graphics.Blit(ctx.sourceRenderTexture, ctx.destinationRenderTexture, mat, PassLayer);
            TerrainPaintUtility.EndPaintTexture(ctx, "Easy Terrain : texture");
        }

        // Texture N x N couvrant le carré [centre +- rayon] : mêmes coordonnées monde que le pinceau (u -> x, v -> z).
        private static Texture2D BakeMask(Vector3 hitWorld, float radiusMeters, MaskParams p)
        {
            int n = Mathf.Clamp(Mathf.CeilToInt(2f * radiusMeters / MaskTexelMeters), MaskMinSize, MaskMaxSize);
            if (maskTexture == null || maskTexture.width != n)
            {
                if (maskTexture != null) Object.DestroyImmediate(maskTexture);
                maskTexture = new Texture2D(n, n, TextureFormat.R8, false, true)
                {
                    hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
            }

            var data = new byte[n * n];
            for (int j = 0; j < n; j++)
            {
                float wz = hitWorld.z + ((j + 0.5f) / n - 0.5f) * 2f * radiusMeters;
                for (int i = 0; i < n; i++)
                {
                    float wx = hitWorld.x + ((i + 0.5f) / n - 0.5f) * 2f * radiusMeters;
                    data[j * n + i] = (byte)Mathf.RoundToInt(NoiseUtil.Mask(wx, wz, p) * 255f);
                }
            }
            maskTexture.SetPixelData(data, 0);
            maskTexture.Apply(false);
            return maskTexture;
        }
        #endregion

        // brushSize = diamètre du carré du pinceau, en mètres.
        private static BrushTransform MakeTransform(Terrain terrain, Vector3 hitWorld, float radiusMeters)
        {
            Vector3 origin = terrain.transform.position, size = terrain.terrainData.size;
            var uv = new Vector2((hitWorld.x - origin.x) / size.x, (hitWorld.z - origin.z) / size.z);
            return TerrainPaintUtility.CalculateBrushTransform(terrain, uv, radiusMeters * 2f, 0f);
        }
    }
}

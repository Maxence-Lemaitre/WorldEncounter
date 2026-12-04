using System;
using System.Collections.Generic;
using EasyTerrain.Procedural;
using Unity.Collections;
using UnityEngine;

namespace EasyTerrain.Voxel
{
    /// <summary>
    /// Matériaux du monde : un BiomeMaterial par biome du WorldModel (indices de tranche) + la Texture2DArray qui contient
    /// toutes les textures des palettes. Une texture manquante est remplacée par un aplat de la couleur de repli.
    /// </summary>
    public sealed class VoxelMaterialSet : IDisposable
    {
        public NativeArray<BiomeMaterial> Biomes;
        public int BiomeCount { get; private set; }
        public Texture2DArray Textures { get; private set; }

        private readonly Vector4[] _biomeIds = new Vector4[VoxelConstants.MaxBiomes];
        private readonly List<Texture2D> _solids = new List<Texture2D>();

        public static VoxelMaterialSet Create(VoxelWorldSettings settings, WorldModel model)
        {
            var set = new VoxelMaterialSet();
            set.Build(settings, model);
            return set;
        }

        private void Build(VoxelWorldSettings s, WorldModel model)
        {
            BiomeCount = Mathf.Clamp(model.Biomes.Length, 1, VoxelConstants.MaxBiomes);
            Biomes = new NativeArray<BiomeMaterial>(VoxelConstants.MaxBiomes, Allocator.Persistent);

            var textures = new List<Texture2D>(16);
            var indexOf = new Dictionary<Texture2D, int>(16);

            for (int i = 0; i < VoxelConstants.MaxBiomes; i++)
            {
                VoxelPalette p = FindPalette(s, i < model.Biomes.Length ? model.Biomes[i].Source : null);
                if (p == null) p = ScriptableObject.CreateInstance<VoxelPalette>();
                var m = new BiomeMaterial
                {
                    Surface = Slice(p.surfaceTexture, p.surfaceColor, textures, indexOf),
                    Sub = Slice(p.subTexture, p.subColor, textures, indexOf),
                    Deep = Slice(p.deepTexture, p.deepColor, textures, indexOf),
                    Accent = Slice(p.accentTexture, p.accentColor, textures, indexOf),
                    SurfaceThickness = p.surfaceThickness,
                    SubThickness = p.subThickness,
                    AccentStart = p.accentStart,
                    AccentFade = p.accentFade
                };
                Biomes[i] = m;
                _biomeIds[i] = new Vector4(m.Surface, m.Sub, m.Deep, m.Accent);
            }
            BuildArray(textures, s);
        }

        private static VoxelPalette FindPalette(VoxelWorldSettings s, BiomeDefinition biome)
        {
            for (int i = 0; i < s.biomePalettes.Count; i++)
                if (s.biomePalettes[i].biome == biome && s.biomePalettes[i].palette != null) return s.biomePalettes[i].palette;
            return s.defaultPalette;
        }

        private byte Slice(Texture2D tex, Color fallback, List<Texture2D> textures, Dictionary<Texture2D, int> indexOf)
        {
            if (tex == null)
            {
                tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                var px = new Color[16];
                for (int i = 0; i < px.Length; i++) px[i] = fallback;
                tex.SetPixels(px);
                tex.Apply();
                _solids.Add(tex);
            }
            if (!indexOf.TryGetValue(tex, out int idx))
            {
                idx = textures.Count;
                indexOf[tex] = idx;
                textures.Add(tex);
            }
            return (byte)idx;
        }

        private void BuildArray(List<Texture2D> textures, VoxelWorldSettings s)
        {
            Texture2D first = textures[0];
            bool sameFormat = true;
            for (int i = 0; i < textures.Count; i++)
            {
                Texture2D t = textures[i];
                if (t.width != first.width || t.height != first.height || t.format != first.format || t.mipmapCount != first.mipmapCount) sameFormat = false;
            }

            if (sameFormat)
            {
                // Copie GPU directe (textures de même taille et format : ex. DXT1) : aucune lecture CPU.
                Textures = new Texture2DArray(first.width, first.height, textures.Count, first.format, first.mipmapCount > 1);
                for (int i = 0; i < textures.Count; i++)
                    for (int mip = 0; mip < first.mipmapCount; mip++)
                        Graphics.CopyTexture(textures[i], 0, mip, Textures, i, mip);
            }
            else
            {
                // Taille ou format différents : on passe par un RenderTexture commun.
                int size = 1024;
                Textures = new Texture2DArray(size, size, textures.Count, TextureFormat.RGBA32, true);
                var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                var readback = new Texture2D(size, size, TextureFormat.RGBA32, false);
                RenderTexture previous = RenderTexture.active;
                for (int i = 0; i < textures.Count; i++)
                {
                    Graphics.Blit(textures[i], rt);
                    RenderTexture.active = rt;
                    readback.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                    readback.Apply();
                    Textures.SetPixels32(readback.GetPixels32(), i, 0);
                }
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.Destroy(readback);
                Textures.Apply(true, false);
            }
            Textures.wrapMode = TextureWrapMode.Repeat;
            Textures.name = "VoxelTextures";
            ApplyFilter(s);
        }

        public void ApplyFilter(VoxelWorldSettings s)
        {
            Textures.filterMode = s.pixelArt ? FilterMode.Point : FilterMode.Trilinear;
            Textures.anisoLevel = s.pixelArt ? 0 : 8;
        }

        public void ApplyTo(Material material, VoxelWorldSettings s)
        {
            material.SetTexture("_Textures", Textures);
            material.SetVectorArray("_BiomeMats", _biomeIds);
            material.SetFloat("_TileSize", s.textureTileSize);
            ApplyFilter(s);
        }

        public void Dispose()
        {
            if (Biomes.IsCreated) Biomes.Dispose();
            if (Textures != null) UnityEngine.Object.Destroy(Textures);
            for (int i = 0; i < _solids.Count; i++) UnityEngine.Object.Destroy(_solids[i]);
            _solids.Clear();
        }
    }
}

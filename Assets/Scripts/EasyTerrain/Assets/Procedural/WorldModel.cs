using System;
using System.Collections.Generic;
using UnityEngine;

namespace EasyTerrain.Procedural
{
    #region Données runtime (copiées depuis les ScriptableObjects, lisibles depuis les threads)
    internal struct RuntimeLayerRule
    {
        public int Layer, Variant, Seed;
        public float Weight, HMin, HMax, HFall, SMin, SMax, SFall;
        public float NoiseScale, NoiseAmount, BrkScale, BrkAmount, BrkSharp;
    }

    internal struct RuntimeTreeRule
    {
        public int Biome, Prototype, OnlyLayer, Salt;
        public bool Foliage;                     // true = buissons, fougères... (plafond séparé des arbres)
        public float PerHectare, MinSpacing, HMin, HMax, MaxSlope, MinLayerWeight;
        public float ScaleMin, ScaleMax, ColorVariation, Clumping, ClumpScale;
    }

    internal struct RuntimeDetailRule
    {
        public int Biome, Prototype, OnlyLayer, Density, Salt;
        public float AltMin, AltMax, MaxSlope, Clumping, ClumpScale;
    }

    internal sealed class RuntimeBiome
    {
        public BiomeDefinition Source;
        public float TMin, TMax, HMin, HMax, Falloff;
        public float RarityMin, Priority;
        public float HeightOffset, Amplitude, RidgedMix;
        public RuntimeLayerRule[] Layers = new RuntimeLayerRule[0];
    }

    /// <summary>Résultat de l'échantillonnage d'une colonne du monde.</summary>
    public struct ColumnSample
    {
        public float Height01, Temperature, Humidity, Rarity;
    }
    #endregion

    /// <summary>
    /// Modèle du monde : toute la logique qui transforme (x, z) en altitude, climat et biome.
    /// Construit sur le thread principal depuis les réglages, puis utilisé en lecture seule par les threads.
    ///
    /// (x, z) ─ déformation ─┬─ continentalité ─┐
    ///                       ├─ érosion         ├─ altitude
    ///                       ├─ pics / vallées ─┘
    ///                       └─ température, humidité, rareté ─ poids des biomes
    /// </summary>
    public sealed class WorldModel
    {
        #region Champs
        public readonly int Seed;
        public readonly float ChunkSize, WorldHeight, SeaLevel;
        public readonly int HeightRes, AlphaRes, DetailRes, DetailPerPatch;
        public readonly bool GenerateTrees, GenerateDetails;
        public readonly int MaxTreesPerChunk, MaxFoliagePerChunk;

        /// <summary>Nombre de textures gardées par chunk (0 = aucune couche).</summary>
        public readonly int PaletteSize;
        /// <summary>Vrai quand chaque chunk n'utilise qu'une partie des couches (palette locale).</summary>
        public readonly bool UsePalette;
        /// <summary>Vrai s'il existe au moins une règle d'arbre ou d'herbe à générer.</summary>
        public readonly bool WantsVegetation;

        public readonly TerrainLayer[] Layers;
        public readonly TreePrototype[] TreePrototypes;
        public readonly DetailPrototype[] DetailPrototypes;

        internal readonly RuntimeBiome[] Biomes;
        internal readonly RuntimeTreeRule[] TreeRules;
        internal readonly RuntimeDetailRule[] DetailRules;
        internal readonly int FallbackBiome = 0;

        private readonly float _oceanFloor, _landBase, _inlandRise, _landThr;
        private readonly float _continentScale, _erosionScale, _mountainScale, _hillScale, _peakScale, _microScale, _warpScale;
        private readonly float _hillAmp, _mountainHeight, _microAmp, _warpStrength;
        private readonly float _tempScale, _humScale, _rarScale, _lapse, _sharpness;
        private readonly int _sWarpX, _sWarpZ, _sCont, _sEro, _sMtn, _sHill, _sRidge, _sMicro, _sTemp, _sHum, _sRar;

        [ThreadStatic] private static float[] _tlsWeights;
        #endregion

        #region Construction
        public WorldModel(ProceduralWorldSettings s)
        {
            Seed = s.seed;
            ChunkSize = s.chunkSize; WorldHeight = s.worldHeight; SeaLevel = s.seaLevel;
            HeightRes = s.heightmapResolution; AlphaRes = s.alphamapResolution;
            DetailRes = s.detailResolution; DetailPerPatch = s.detailPerPatch;
            GenerateTrees = s.generateTrees; GenerateDetails = s.generateDetails;
            MaxTreesPerChunk = s.maxTreesPerChunk; MaxFoliagePerChunk = s.maxFoliagePerChunk;

            _oceanFloor = s.oceanFloor; _landBase = s.landBase; _inlandRise = s.inlandRise; _landThr = s.landThreshold;
            _continentScale = Mathf.Max(1f, s.continentScale); _erosionScale = Mathf.Max(1f, s.erosionScale);
            _mountainScale = Mathf.Max(1f, s.mountainScale); _hillScale = Mathf.Max(1f, s.hillScale);
            _peakScale = Mathf.Max(1f, s.peakScale); _microScale = Mathf.Max(1f, s.microScale); _warpScale = Mathf.Max(1f, s.warpScale);
            _hillAmp = s.hillAmplitude; _mountainHeight = s.mountainHeight; _microAmp = s.microAmplitude; _warpStrength = s.warpStrength;
            _tempScale = Mathf.Max(1f, s.temperatureScale); _humScale = Mathf.Max(1f, s.humidityScale); _rarScale = Mathf.Max(1f, s.rarityScale);
            _lapse = s.temperatureLapse; _sharpness = s.biomeSharpness;

            _sWarpX = NoiseMath.SubSeed(Seed, 1); _sWarpZ = NoiseMath.SubSeed(Seed, 2); _sCont = NoiseMath.SubSeed(Seed, 3);
            _sEro = NoiseMath.SubSeed(Seed, 4); _sMtn = NoiseMath.SubSeed(Seed, 5); _sHill = NoiseMath.SubSeed(Seed, 6);
            _sRidge = NoiseMath.SubSeed(Seed, 7); _sMicro = NoiseMath.SubSeed(Seed, 8); _sTemp = NoiseMath.SubSeed(Seed, 9);
            _sHum = NoiseMath.SubSeed(Seed, 10); _sRar = NoiseMath.SubSeed(Seed, 11);

            var layerList = new List<TerrainLayer>();
            var layerIndex = new Dictionary<TerrainLayer, int>();
            var variantCache = new Dictionary<(TerrainLayer, int), TerrainLayer>();
            var treeObjects = new List<GameObject>();
            var detailKeys = new List<DetailRule>();
            var biomes = new List<RuntimeBiome>();
            var treeRules = new List<RuntimeTreeRule>();
            var detailRules = new List<RuntimeDetailRule>();
            var detailProtos = new List<DetailPrototype>();

            foreach (BiomeDefinition def in s.biomes)
            {
                if (def == null) continue;
                int biomeIndex = biomes.Count;
                var rb = new RuntimeBiome
                {
                    Source = def,
                    TMin = def.temperatureRange.x, TMax = def.temperatureRange.y,
                    HMin = def.humidityRange.x, HMax = def.humidityRange.y,
                    Falloff = Mathf.Max(0.01f, def.climateFalloff),
                    RarityMin = s.RarityThreshold(def.rarity),
                    Priority = 1f + (int)def.rarity * s.rarityPriorityBonus,
                    HeightOffset = def.heightOffset, Amplitude = def.amplitude, RidgedMix = def.ridgedMix
                };

                EasyTerrainProfile profile = def.profile;
                if (profile != null)
                {
                    var rules = new List<RuntimeLayerRule>();
                    for (int i = 0; i < profile.layers.Count; i++)
                    {
                        LayerRule rule = profile.layers[i];
                        if (rule.layer == null) continue;
                        int baseIdx = IndexOfLayer(rule.layer, layerList, layerIndex);
                        int variantIdx = -1;
                        if (rule.breakRepetition)
                        {
                            TerrainLayer variant = rule.variantLayer != null ? rule.variantLayer : RuntimeVariant(rule.layer, rule.variantTileScale, variantCache);
                            variantIdx = IndexOfLayer(variant, layerList, layerIndex);
                        }
                        rules.Add(new RuntimeLayerRule
                        {
                            Layer = baseIdx, Variant = variantIdx, Seed = Seed + profile.seed + i * 31,
                            Weight = rule.weight,
                            HMin = rule.heightRange.x, HMax = rule.heightRange.y, HFall = rule.heightFalloff,
                            SMin = rule.slopeRange.x, SMax = rule.slopeRange.y, SFall = rule.slopeFalloff,
                            NoiseScale = rule.noiseScale, NoiseAmount = rule.noiseAmount,
                            BrkScale = rule.breakupNoiseScale, BrkAmount = rule.breakupAmount, BrkSharp = rule.breakupSharpness
                        });
                    }
                    rb.Layers = rules.ToArray();

                    // Arbres (pass 0) puis feuillage (pass 1) : même règle, plafonds différents.
                    for (int pass = 0; pass < 2; pass++)
                    {
                        List<TreeRule> source = pass == 0 ? profile.trees : profile.foliage;
                        if (source == null) continue;
                        for (int i = 0; i < source.Count; i++)
                        {
                            TreeRule t = source[i];
                            if (t == null || t.prefab == null) continue;
                            int proto = treeObjects.IndexOf(t.prefab);
                            if (proto < 0) { treeObjects.Add(t.prefab); proto = treeObjects.Count - 1; }
                            treeRules.Add(new RuntimeTreeRule
                            {
                                Biome = biomeIndex, Prototype = proto, Salt = treeRules.Count + 1, Foliage = pass == 1,
                                OnlyLayer = t.onlyOnLayer != null ? IndexOfLayer(t.onlyOnLayer, layerList, layerIndex) : -1,
                                PerHectare = t.treesPerHectare, MinSpacing = t.minSpacing, HMin = t.heightRange.x, HMax = t.heightRange.y,
                                MaxSlope = t.maxSlope, MinLayerWeight = t.minLayerWeight, ScaleMin = t.scaleRange.x, ScaleMax = t.scaleRange.y,
                                ColorVariation = t.colorVariation, Clumping = t.clumping, ClumpScale = t.clumpScale
                            });
                        }
                    }

                    for (int i = 0; i < profile.details.Count; i++)
                    {
                        DetailRule d = profile.details[i];
                        if (d.useMesh ? d.prefab == null : d.texture == null) continue;
                        int proto = -1;
                        for (int k = 0; k < detailKeys.Count; k++)
                        {
                            DetailRule o = detailKeys[k];
                            if (o.useMesh == d.useMesh && (d.useMesh ? o.prefab == d.prefab : o.texture == d.texture)) { proto = k; break; }
                        }
                        if (proto < 0)
                        {
                            detailKeys.Add(d);
                            detailProtos.Add(MakeDetailPrototype(d));
                            proto = detailKeys.Count - 1;
                        }
                        detailRules.Add(new RuntimeDetailRule
                        {
                            Biome = biomeIndex, Prototype = proto, Salt = detailRules.Count + 1,
                            OnlyLayer = d.onlyOnLayer != null ? IndexOfLayer(d.onlyOnLayer, layerList, layerIndex) : -1,
                            Density = d.density, AltMin = d.altitudeRange.x, AltMax = d.altitudeRange.y, MaxSlope = d.maxSlope,
                            Clumping = d.clumping, ClumpScale = d.clumpScale
                        });
                    }
                }
                biomes.Add(rb);
            }

            if (biomes.Count == 0)
            {
                Debug.LogWarning("[EasyTerrain.Procedural] Aucun biome dans les réglages : un biome neutre sans texture est utilisé.");
                biomes.Add(new RuntimeBiome { TMin = 0f, TMax = 1f, HMin = 0f, HMax = 1f, Falloff = 1f, Priority = 1f, Amplitude = 1f });
            }

            Biomes = biomes.ToArray();
            TreeRules = treeRules.ToArray();
            DetailRules = detailRules.ToArray();
            Layers = layerList.ToArray();
            DetailPrototypes = detailProtos.ToArray();
            TreePrototypes = new TreePrototype[treeObjects.Count];
            for (int i = 0; i < treeObjects.Count; i++) TreePrototypes[i] = new TreePrototype { prefab = treeObjects[i] };

            // Palette locale : un chunk n'affiche que ses N textures les plus présentes (N = 4 -> une seule passe de rendu).
            int cap = s.maxLayersPerChunk;
            PaletteSize = Layers.Length == 0 ? 0 : (cap <= 0 || cap >= Layers.Length ? Layers.Length : cap);
            UsePalette = PaletteSize > 0 && PaletteSize < Layers.Length;
            WantsVegetation = (GenerateTrees && TreeRules.Length > 0) || (GenerateDetails && DetailRules.Length > 0);

            if (Layers.Length > 63)
                Debug.LogError("[EasyTerrain.Procedural] " + Layers.Length + " couches de texture : 63 maximum. Réduis le nombre de couches uniques dans les profils.");
            else if (!UsePalette && Layers.Length > 8)
                Debug.LogWarning("[EasyTerrain.Procedural] " + Layers.Length + " couches de texture sans limite par chunk : le rendu coûte une passe par 4 couches. Mets 'Max Layers Per Chunk' à 4 dans les réglages.");
        }

        private static int IndexOfLayer(TerrainLayer layer, List<TerrainLayer> list, Dictionary<TerrainLayer, int> index)
        {
            if (index.TryGetValue(layer, out int found)) return found;
            list.Add(layer);
            index[layer] = list.Count - 1;
            return list.Count - 1;
        }

        /// <summary>Variante anti-répétition créée en mémoire quand le profil n'en a pas encore (même texture, tuile de taille différente).</summary>
        private TerrainLayer RuntimeVariant(TerrainLayer source, float tileScale, Dictionary<(TerrainLayer, int), TerrainLayer> cache)
        {
            int key = Mathf.RoundToInt(tileScale * 100f);
            if (cache.TryGetValue((source, key), out TerrainLayer cached)) return cached;

            int hash = source.GetHashCode() ^ Seed;
            var variant = new TerrainLayer
            {
                name = source.name + "_runtimeVariant",
                diffuseTexture = source.diffuseTexture,
                normalMapTexture = source.normalMapTexture,
                maskMapTexture = source.maskMapTexture,
                normalScale = source.normalScale,
                smoothness = source.smoothness,
                metallic = source.metallic,
                tileSize = source.tileSize * Mathf.Max(tileScale, 0.05f),
                tileOffset = new Vector2(NoiseMath.Hash01(hash, 1, 5) * source.tileSize.x, NoiseMath.Hash01(hash, 2, 5) * source.tileSize.y)
            };
            cache[(source, key)] = variant;
            return variant;
        }

        private static DetailPrototype MakeDetailPrototype(DetailRule rule)
        {
            return new DetailPrototype
            {
                usePrototypeMesh = rule.useMesh,
                prototype = rule.useMesh ? rule.prefab : null,
                prototypeTexture = rule.useMesh ? null : rule.texture,
                renderMode = rule.useMesh ? DetailRenderMode.VertexLit : DetailRenderMode.GrassBillboard,
                useInstancing = rule.useMesh,
                minWidth = rule.widthRange.x, maxWidth = rule.widthRange.y,
                minHeight = rule.heightRange.x, maxHeight = rule.heightRange.y,
                healthyColor = rule.healthyColor, dryColor = rule.dryColor
            };
        }
        #endregion

        #region Échantillonnage (thread-safe)
        /// <summary>
        /// Calcule altitude (0..1) et climat en un point du monde. "weights" reçoit le poids de chaque biome (somme = 1).
        /// </summary>
        public void SampleColumn(double wx, double wz, float[] weights, out ColumnSample col)
        {
            // Déformation du domaine : casse l'aspect "bruit" des formes.
            float sx = (float)(wx / _warpScale), sz = (float)(wz / _warpScale);
            float px = (float)(wx + NoiseMath.Fbm(sx, sz, 3, _sWarpX) * _warpStrength);
            float pz = (float)(wz + NoiseMath.Fbm(sx + 71.3f, sz - 33.7f, 3, _sWarpZ) * _warpStrength);

            // Continents : océan -> côte -> intérieur des terres.
            float c = NoiseMath.Fbm01(px / _continentScale, pz / _continentScale, 4, _sCont);
            float land = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_landThr - 0.06f, _landThr + 0.06f, c));
            float inland = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_landThr, _landThr + 0.25f, c));
            float baseElev = Mathf.Lerp(_oceanFloor, _landBase, land) + inland * _inlandRise;

            // Climat : le froid monte avec l'altitude, la côte est plus humide.
            float temp = NoiseMath.Spread(NoiseMath.Fbm01(px / _tempScale + 12.7f, pz / _tempScale - 8.1f, 3, _sTemp));
            temp = Mathf.Clamp01(temp - _lapse * Mathf.Max(0f, baseElev - SeaLevel));
            float hum = NoiseMath.Spread(NoiseMath.Fbm01(px / _humScale - 5.9f, pz / _humScale + 43.3f, 3, _sHum));
            hum = Mathf.Clamp01(hum + (1f - inland) * 0.12f);
            float rar = NoiseMath.Fbm01(px / _rarScale + 91.1f, pz / _rarScale + 17.9f, 3, _sRar);

            EvaluateBiomeWeights(temp, hum, rar, weights);

            float offset = 0f, amp = 0f, ridgedMix = 0f;
            for (int i = 0; i < Biomes.Length; i++)
            {
                float w = weights[i];
                if (w < 0.001f) continue;
                RuntimeBiome b = Biomes[i];
                offset += b.HeightOffset * w; amp += b.Amplitude * w; ridgedMix += b.RidgedMix * w;
            }

            // Relief : érosion (plat <-> rugueux), massifs montagneux, collines et crêtes.
            float erosion = NoiseMath.Spread(NoiseMath.Fbm01(px / _erosionScale + 3.3f, pz / _erosionScale - 6.7f, 3, _sEro));
            float rugged = 1f - erosion;
            float mountainN = NoiseMath.Spread(NoiseMath.Fbm01(px / _mountainScale - 14.1f, pz / _mountainScale + 2.9f, 3, _sMtn));
            float mountainMask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.38f, 0.85f, mountainN)) * inland;
            // Massif : monte progressivement vers son centre, sans palier.
            float massif = Mathf.Pow(mountainMask, 1.3f);
            float hills = NoiseMath.Spread(NoiseMath.Fbm01(px / _hillScale, pz / _hillScale, 5, _sHill));
            // Arêtes multifractales : chaque octave n'existe que sur les crêtes de la précédente. Aucune base constante,
            // la hauteur vient uniquement des crêtes : ni plateau ni parcelle plate.
            float ridgeRaw = NoiseMath.RidgedMF(px / _peakScale, pz / _peakScale, 6, _sRidge);
            float ridge = SoftCap(Mathf.Pow(ridgeRaw, 1.5f) * 1.9f);
            float relief = Mathf.Lerp(hills, ridge, Mathf.Clamp01(ridgedMix + mountainMask * 0.6f));
            // Rugosité des vallées et des flancs : évite les fonds parfaitement plats.
            float valleyDetail = NoiseMath.Fbm(px / 80f, pz / 80f, 4, _sHill + 17) * 0.035f;

            float h = baseElev + offset
                + relief * _hillAmp * amp * (0.3f + 0.7f * rugged) * (0.2f + 0.8f * land)
                + massif * (ridge * 2.6f * _mountainHeight * amp * (0.4f + 0.6f * rugged) + valleyDetail * amp)
                + NoiseMath.Fbm(px / _microScale, pz / _microScale, 3, _sMicro) * _microAmp;

            col.Height01 = Mathf.Clamp01(h);
            col.Temperature = temp; col.Humidity = hum; col.Rarity = rar;
        }

        private static float SoftCap(float x)
        {
            const float start = 0.7f, range = 0.3f;
            return x <= start ? x : start + range * (float)System.Math.Tanh((x - start) / range);
        }

        /// <summary>Poids de chaque biome (somme = 1) selon climat et rareté, avec transitions douces.</summary>
        public void EvaluateBiomeWeights(float temp, float hum, float rar, float[] w)
        {
            float sum = 0f;
            for (int i = 0; i < Biomes.Length; i++)
            {
                RuntimeBiome b = Biomes[i];
                float fit = Fit(temp, b.TMin, b.TMax, b.Falloff) * Fit(hum, b.HMin, b.HMax, b.Falloff);
                float v = 0f;
                if (fit > 0.0001f)
                {
                    float gate = b.RarityMin <= 0f ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(b.RarityMin - 0.03f, b.RarityMin + 0.03f, rar));
                    v = Mathf.Pow(fit, _sharpness) * gate * b.Priority;
                }
                w[i] = v;
                sum += v;
            }

            if (sum < 1e-5f)
            {
                for (int i = 0; i < w.Length; i++) w[i] = 0f;
                w[FallbackBiome] = 1f;
                return;
            }
            float inv = 1f / sum;
            for (int i = 0; i < Biomes.Length; i++) w[i] *= inv;
        }

        private static float Fit(float v, float min, float max, float falloff)
        {
            float d = v < min ? min - v : (v > max ? v - max : 0f);
            return d <= 0f ? 1f : Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(d / falloff));
        }

        private float[] Scratch()
        {
            float[] w = _tlsWeights;
            if (w == null || w.Length != Biomes.Length) _tlsWeights = w = new float[Biomes.Length];
            return w;
        }

        /// <summary>Altitude en mètres en un point, sans générer de chunk (spawn du joueur, villages, quêtes).</summary>
        public float SampleHeightMeters(double wx, double wz)
        {
            SampleColumn(wx, wz, Scratch(), out ColumnSample col);
            return col.Height01 * WorldHeight;
        }

        /// <summary>Biome dominant en un point (UI, difficulté, quêtes).</summary>
        public BiomeDefinition GetBiomeAt(double wx, double wz)
        {
            float[] w = Scratch();
            SampleColumn(wx, wz, w, out _);
            int best = 0;
            for (int i = 1; i < w.Length; i++) if (w[i] > w[best]) best = i;
            return Biomes[best].Source;
        }
        #endregion
    }
}

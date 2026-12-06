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
        public bool IsIsland;
        public RuntimeLayerRule[] Layers = new RuntimeLayerRule[0];
    }

    /// <summary>Résultat de l'échantillonnage d'une colonne du monde.</summary>
    public struct ColumnSample
    {
        public float Height01, Temperature, Humidity, Rarity, Island;
        /// <summary>Niveau (0..1) de l'eau douce (rivière ou lac) à cet endroit, ou -1 s'il n'y en a pas.</summary>
        public float Water01;
        /// <summary>Courant de la rivière (direction unitaire et vitesse 0..1), nul pour un lac.</summary>
        public float FlowX, FlowZ, FlowSpeed;
        /// <summary>Continentalité 0..1 (0 = océan lointain) : sert de pente générale vers la côte pour le drainage.</summary>
        public float Continent;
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
        /// <summary>Indice du biome des îles côtières (-1 = aucun biome marqué "îles").</summary>
        internal readonly int IslandBiome = -1;

        private readonly RiverNetwork _rivers;
        private readonly float _lakeCell, _lakeChance, _lakeDepth01, _lakeMinAlt;
        private readonly Vector2 _lakeRadius;
        private readonly int _sLake;
        private readonly System.Collections.Concurrent.ConcurrentDictionary<long, float> _lakeLevels = new System.Collections.Concurrent.ConcurrentDictionary<long, float>();
        private readonly float _islandScale, _islandCoverage, _islandHeight, _cliffRatio;
        private readonly int _sIsland, _sCliff;
        private readonly float _oceanFloor, _landBase, _inlandRise, _landThr;
        private readonly float _continentScale, _erosionScale, _mountainScale, _hillScale, _peakScale, _microScale, _warpScale;
        private readonly float _hillAmp, _mountainHeight, _microAmp, _warpStrength;
        private readonly float _tempScale, _humScale, _rarScale, _lapse, _sharpness;
        private readonly int _sWarpX, _sWarpZ, _sCont, _sEro, _sMtn, _sHill, _sRidge, _sMicro, _sTemp, _sHum, _sRar;

        [ThreadStatic] private static float[] _tlsWeights;
        [ThreadStatic] private static float[] _tlsWeights2;
        [ThreadStatic] private static float[] _tlsWeights3;
        #endregion

        #region Construction
        public WorldModel(ProceduralWorldSettings s, int? seedOverride = null)
        {
            Seed = seedOverride ?? s.seed;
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
            _sIsland = NoiseMath.SubSeed(Seed, 12); _sCliff = NoiseMath.SubSeed(Seed, 13);
            _rivers = new RiverNetwork(this, s, Seed);
            _lakeCell = Mathf.Max(200f, s.lakeCellSize); _lakeChance = s.lakeChance;
            _lakeDepth01 = Mathf.Max(0f, s.lakeDepth) / Mathf.Max(1f, s.worldHeight); _lakeMinAlt = s.lakeMinAltitude;
            _lakeRadius = new Vector2(Mathf.Max(10f, s.lakeRadius.x), Mathf.Max(Mathf.Max(10f, s.lakeRadius.x), s.lakeRadius.y));
            _sLake = NoiseMath.SubSeed(Seed, 15);
            _islandScale = Mathf.Max(50f, s.islandScale); _islandCoverage = s.islandCoverage;
            _islandHeight = s.islandHeight; _cliffRatio = s.cliffRatio;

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
                    HeightOffset = def.heightOffset, Amplitude = def.amplitude, RidgedMix = def.ridgedMix,
                    IsIsland = def.isIslandBiome
                };
                if (def.isIslandBiome && IslandBiome < 0) IslandBiome = biomeIndex;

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

            // Palette locale : taille variable (multiple de 4) jusqu'à N textures (N = maxLayersPerChunk) ; 4 textures = une seule passe de rendu.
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
        public void SampleColumn(double wx, double wz, float[] weights, out ColumnSample col) =>
            SampleColumnCore(wx, wz, weights, out col, true);

        private void SampleColumnCore(double wx, double wz, float[] weights, out ColumnSample col, bool withWater)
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


            // Îles côtières : relief propre aux îles (plages douces ou falaises), puis poids du biome des îles.
            float islandMask = IslandMask(px, pz, c, land, out float islandHeight01);
            EvaluateBiomeWeights(temp, hum, rar, weights, islandMask);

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
            float hills = NoiseMath.Spread(NoiseMath.Fbm01(px / _hillScale, pz / _hillScale, 4, _sHill));
            // Arêtes multifractales : chaque octave n'existe que sur les crêtes de la précédente. Aucune base constante,
            // la hauteur vient uniquement des crêtes : ni plateau ni parcelle plate.
            float ridgeRaw = NoiseMath.RidgedMF(px / _peakScale, pz / _peakScale, 5, _sRidge);
            float ridge = SoftCap(Mathf.Pow(ridgeRaw, 1.5f) * 1.9f);
            float relief = Mathf.Lerp(hills, ridge, Mathf.Clamp01(ridgedMix + mountainMask * 0.6f));
            // Rugosité des vallées et des flancs : évite les fonds parfaitement plats.
            float valleyDetail = NoiseMath.Fbm(px / 80f, pz / 80f, 3, _sHill + 17) * 0.025f;

            float h = baseElev + offset
                + relief * _hillAmp * amp * (0.3f + 0.7f * rugged) * (0.2f + 0.8f * land)
                + massif * (ridge * 2.6f * _mountainHeight * amp * (0.4f + 0.6f * rugged) + valleyDetail * amp)
                + NoiseMath.Fbm(px / _microScale, pz / _microScale, 2, _sMicro) * _microAmp;

            if (islandMask > 0f)
            {
                // Intérieur de l'île : collines douces (grande échelle) + petites bosses, sans toucher au bord (plage ou falaise).
                float inner = Mathf.SmoothStep(0.35f, 0.9f, islandMask);
                float rolling = NoiseMath.Fbm(px / 170f, pz / 170f, 4, _sIsland + 9) * 0.05f * inner
                              + NoiseMath.Fbm(px / 55f, pz / 55f, 3, _sIsland + 5) * 0.008f * inner;
                h = Mathf.Lerp(h, islandHeight01 + rolling, Mathf.SmoothStep(0f, 0.12f, islandMask));
            }

            float water = -1f, flowX = 0f, flowZ = 0f, flowSpeed = 0f;
            if (withWater)
            {
                // Priorité : lac ; sinon l'étang (point bas d'un bassin) puis la rivière par-dessus : le chenal traverse la berge
                // de l'étang (même niveau d'eau), donc la rivière se jette bien dans l'étang.
                if (!ApplyLake(wx, wz, ref h, ref water) && islandMask < 0.02f && h > SeaLevel)
                {
                    ApplyPond(wx, wz, ref h, ref water);
                    ApplyRiver(wx, wz, ref h, ref water, ref flowX, ref flowZ, ref flowSpeed);
                }
            }

            col.Height01 = Mathf.Clamp01(h);
            col.Water01 = water;
            col.FlowX = flowX; col.FlowZ = flowZ; col.FlowSpeed = flowSpeed; col.Continent = c;
            col.Island = islandMask;
            col.Temperature = temp; col.Humidity = hum; col.Rarity = rar;
        }

        #region Eau douce
        /// <summary>Terrain nu (sans eau douce) : sert au réseau hydrographique pour connaître les altitudes.</summary>
        internal void SampleTerrainOnly(double wx, double wz, out float height01, out float island) =>
            SampleTerrainOnly(wx, wz, out height01, out island, out float _);

        internal void SampleTerrainOnly(double wx, double wz, out float height01, out float island, out float continent)
        {
            float[] w = _tlsWeights3;
            if (w == null || w.Length != Biomes.Length) _tlsWeights3 = w = new float[Biomes.Length];
            SampleColumnCore(wx, wz, w, out ColumnSample c, false);
            height01 = c.Height01; island = c.Island; continent = c.Continent;
        }

        /// <summary>
        /// Rivière du réseau hydrographique : creuse le lit, aplanit la vallée, relève les berges au-dessus de l'eau
        /// (l'eau ne flotte jamais au-dessus du terrain) et renvoie le niveau d'eau et le courant.
        /// </summary>
        private void ApplyRiver(double wx, double wz, ref float h, ref float water, ref float flowX, ref float flowZ, ref float flowSpeed)
        {
            if (!_rivers.Enabled || !_rivers.QueryRiver((float)wx, (float)wz, out RiverHit r)) return;
            float hBare = h;

            float w = r.HalfWidth, d = r.Distance, level = r.Level;
            if (d > w * 2.4f + r.Valley + 40f) return;

            // Vallée : plus étroite quand la pente est forte (pas de terrasse sur un versant).
            float steep = Mathf.Clamp01(r.Speed);
            float valleyWidth = r.Valley * Mathf.Lerp(1f, 0.3f, steep);
            float valley = 1f - Smooth(w * 1.2f, w * 1.2f + valleyWidth, d);
            float ground = Mathf.Lerp(h, level + 0.0006f, valley * 0.65f);
            // Près des berges, le sol est ramené quasi au niveau de l'eau : l'eau épouse le terrain, sans mur de terre autour.
            float near = 1f - Smooth(w * 1.2f, w * 1.2f + 16f, d);
            ground = Mathf.Lerp(ground, level + 0.0006f, near * 0.92f);

            // Berges : le sol voisin ne descend pas sous la surface (relevé progressif, sans marche).
            float raise = 1f - Smooth(w * 1.3f, w * 2.4f, d);
            float bankTop = Mathf.Lerp(ground, Mathf.Max(ground, level + 0.0008f), raise);

            // Chenal : profil analytique continu (parabole au centre, talus lisse vers la berge). La rive suit donc une courbe
            // régulière de la distance à l'axe, sans dépendre du bruit du terrain : bords lisses, pas de dents d'escalier.
            // Près de la mer, le lit est moins profond pour que la rivière débouche en douceur dans l'océan.
            float depth = r.Depth01 * Mathf.Lerp(0.3f, 1f, Smooth(SeaLevel, SeaLevel + 0.006f, hBare));
            float t = Mathf.Min(1f, d / (0.9f * w));
            float bed = level - depth * (1f - t * t);
            // Le talus s'étale sur au moins ~2 cases du relief (2 m) : sur une petite rivière, il tiendrait sinon dans une seule case
            // et la rive deviendrait un escalier.
            float bankIn = Mathf.Min(0.6f * w, w - 2.2f), bankOut = Mathf.Max(1.15f * w, w + 1.8f);
            h = Mathf.Lerp(bed, bankTop, Smooth(bankIn, bankOut, d));

            if (d < bankOut)
            {
                water = level; flowX = r.FlowX; flowZ = r.FlowZ; flowSpeed = r.Speed;
            }
        }

        /// <summary>Étang au point bas d'un grand bassin versant : la rivière s'y jette.</summary>
        private bool ApplyPond(double wx, double wz, ref float h, ref float water)
        {
            if (!_rivers.Enabled || !_rivers.QueryPond((float)wx, (float)wz, out PondHit p)) return false;
            return CarveBasin(wx, wz, p.X, p.Z, p.Radius, p.Level, Mathf.Max(_lakeDepth01 * 0.5f, 0.004f), 77, false, ref h, ref water);
        }

        /// <returns>true si ce point est sous l'influence d'un lac (cuvette, eau ou berge).</returns>
        private bool ApplyLake(double wx, double wz, ref float h, ref float water)
        {
            if (_lakeChance <= 0f) return false;
            int cx0 = Mathf.FloorToInt((float)(wx / _lakeCell)), cz0 = Mathf.FloorToInt((float)(wz / _lakeCell));
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int cx = cx0 + dx, cz = cz0 + dz;
                if (NoiseMath.Hash01(cx, cz, _sLake) > _lakeChance) continue;

                float lx = (cx + 0.15f + 0.7f * NoiseMath.Hash01(cx, cz, _sLake + 1)) * _lakeCell;
                float lz = (cz + 0.15f + 0.7f * NoiseMath.Hash01(cx, cz, _sLake + 2)) * _lakeCell;
                float radius = Mathf.Lerp(_lakeRadius.x, _lakeRadius.y, NoiseMath.Hash01(cx, cz, _sLake + 3));
                float ddx = (float)(wx - lx), ddz = (float)(wz - lz);
                if (ddx * ddx + ddz * ddz > radius * radius * 18f) continue;

                // Niveau = point le plus bas du pourtour ; lac refusé si le terrain est trop pentu autour (sinon il faudrait une digue).
                float lakeLevel = LakeLevel(cx, cz, lx, lz, radius);
                if (lakeLevel < 0f) continue;
                if (CarveBasin(wx, wz, lx, lz, radius, lakeLevel, _lakeDepth01, _sLake + 4 + cx * 7 + cz * 3, true, ref h, ref water)) return true;
            }
            return false;
        }

        /// <summary>Cuvette à bord irrégulier : creuse sous "level", relève un peu la berge, pose l'eau. irregular = lac (forme libre), sinon étang.</summary>
        private static bool CarveBasin(double wx, double wz, float lx, float lz, float radius, float level, float depth01, int shapeSeed, bool irregular, ref float h, ref float water)
        {
            float ddx = (float)(wx - lx), ddz = (float)(wz - lz);
            float dr;
            if (!irregular)
            {
                // Étang : contour circulaire légèrement ondulé.
                float d0 = Mathf.Sqrt(ddx * ddx + ddz * ddz);
                float ang0 = Mathf.Atan2(ddz, ddx);
                float wob0 = 1f + 0.3f * NoiseMath.Perlin(Mathf.Cos(ang0) * 1.4f + shapeSeed * 0.37f, Mathf.Sin(ang0) * 1.4f - shapeSeed * 0.11f, shapeSeed);
                dr = d0 / (radius * wob0);
            }
            else
            {
                // Lac : ellipse d'orientation et d'allongement aléatoires (de 1 à 1,6), puis deux niveaux d'ondulation du contour
                // (grandes baies et petites criques). La surface reste à peu près constante : un lac allongé est plus étroit.
                // Déformation du plan : baies et presqu'îles irrégulières, pas seulement une ellipse bosselée.
                float wsx = (float)wx / (radius * 0.8f), wsz = (float)wz / (radius * 0.8f);
                ddx += radius * 0.45f * NoiseMath.Perlin(wsx + shapeSeed * 0.13f, wsz, shapeSeed + 21);
                ddz += radius * 0.45f * NoiseMath.Perlin(wsx, wsz - shapeSeed * 0.17f, shapeSeed + 22);
                float phi = NoiseMath.Hash01(shapeSeed, 3, 5) * Mathf.PI;
                float stretch = Mathf.Lerp(1f, 1.6f, NoiseMath.Hash01(shapeSeed, 7, 9));
                float cp = Mathf.Cos(phi), sp = Mathf.Sin(phi);
                float u = (ddx * cp + ddz * sp) / stretch;
                float v = (-ddx * sp + ddz * cp) * stretch;
                float d = Mathf.Sqrt(u * u + v * v);
                float ang = Mathf.Atan2(v, u);
                float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                float wobble = 1f + 0.6f * NoiseMath.Perlin(ca * 1.2f + shapeSeed * 0.37f, sa * 1.2f - shapeSeed * 0.11f, shapeSeed)
                                  + 0.25f * NoiseMath.Perlin(ca * 3.3f - shapeSeed * 0.21f, sa * 3.3f + shapeSeed * 0.53f, shapeSeed + 11);
                wobble = Mathf.Clamp(wobble, 0.5f, 1.6f);
                dr = d / (radius * wobble);
            }
            if (dr >= 1.9f) return false;

            float bed = level - depth01 * (1f - Mathf.Min(1f, dr * dr));
            if (dr < 1f)
            {
                h = Mathf.Lerp(bed, Mathf.Max(h, level), Smooth(0.85f, 1f, dr));
            }
            else
            {
                float rim = level + 0.0045f * Smooth(1f, 1.25f, dr);
                float k = 1f - Smooth(1.25f, 1.9f, dr);
                h = Mathf.Lerp(h, Mathf.Max(h, rim), k);
            }
            if (dr < 1.05f && h < level - 0.0001f) water = level;
            return true;
        }

        /// <summary>Vrai smoothstep (comme HLSL) : 0 sous a, 1 au-dessus de b. Mathf.SmoothStep n'est pas équivalent.</summary>
        private static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        private float LakeLevel(int cx, int cz, float lx, float lz, float radius)
        {
            long key = ((long)cx << 32) ^ (uint)cz;
            if (_lakeLevels.TryGetValue(key, out float cached)) return cached;
            float[] w = _tlsWeights2;
            if (w == null || w.Length != Biomes.Length) _tlsWeights2 = w = new float[Biomes.Length];

            SampleColumnCore(lx, lz, w, out ColumnSample c, false);
            float lo = c.Height01, hi = c.Height01;
            float ring = radius * 1.35f;
            for (int i = 0; i < 8; i++)
            {
                float a = i * (Mathf.PI * 0.25f);
                SampleColumnCore(lx + Mathf.Cos(a) * ring, lz + Mathf.Sin(a) * ring, w, out ColumnSample p, false);
                lo = Mathf.Min(lo, p.Height01); hi = Mathf.Max(hi, p.Height01);
            }
            float level = (lo >= _lakeMinAlt && hi - lo <= 0.03f) ? lo - 0.001f : -1f;   // 0.03 ≈ 15 m de dénivelé max
            _lakeLevels[key] = level;
            return level;
        }
        #endregion

        private static float SoftCap(float x)
        {
            const float start = 0.7f, range = 0.3f;
            return x <= start ? x : start + range * (float)System.Math.Tanh((x - start) / range);
        }

        /// <summary>Poids de chaque biome (somme = 1) selon climat et rareté, avec transitions douces.</summary>
        public void EvaluateBiomeWeights(float temp, float hum, float rar, float[] w, float island = 0f)
        {
            EvaluateClimateWeights(temp, hum, rar, w);
            if (island <= 0f || IslandBiome < 0) return;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.2f, island));
            for (int i = 0; i < w.Length; i++) w[i] *= 1f - k;
            w[IslandBiome] += k;
        }

        /// <summary>
        /// Masque des îles (0 = mer ou continent, 1 = coeur d'île) et altitude 0..1 du relief d'île.
        /// Les îles n'existent que dans l'eau, près des côtes. Une partie du littoral est en falaise, le reste en plage.
        /// </summary>
        private float IslandMask(float px, float pz, float continent, float land, out float height01)
        {
            height01 = 0f;
            if (IslandBiome < 0 || land > 0.98f) return 0f;

            float coastBand = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_landThr - 0.32f, _landThr - 0.1f, continent));
            float blob = NoiseMath.Spread(NoiseMath.Fbm01(px / _islandScale + 40.3f, pz / _islandScale - 17.9f, 4, _sIsland));
            float v = blob + (coastBand - 1f) * 0.55f - (_islandCoverage - 0.5f) * 0.3f;
            float m = Mathf.Clamp01(Mathf.InverseLerp(0.55f, 0.88f, v)) * (1f - land);
            if (m <= 0f) return 0f;

            float cliffN = NoiseMath.Spread(NoiseMath.Fbm01(px / (_islandScale * 0.45f) - 63.1f, pz / (_islandScale * 0.45f) + 8.7f, 3, _sCliff));
            float t = 1f - _cliffRatio;
            float cliff = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(t - 0.08f, t + 0.08f, cliffN));

            float sea = SeaLevel, foot = sea - 0.04f;
            // Plage : pente très douce jusqu'au niveau de la mer puis remontée lente vers l'intérieur.
            float beach = foot + 0.055f * Mathf.SmoothStep(0f, 0.55f, m) + _islandHeight * Mathf.SmoothStep(0.45f, 1f, m);
            // Falaise : mur très raide sur le premier cinquième du masque, puis plateau.
            float cliffH = foot + (0.04f + _islandHeight) * Mathf.SmoothStep(0f, 0.22f, m) + 0.015f * m;
            height01 = Mathf.Lerp(beach, cliffH, cliff);
            return m;
        }

        private void EvaluateClimateWeights(float temp, float hum, float rar, float[] w)
        {
            float sum = 0f;
            for (int i = 0; i < Biomes.Length; i++)
            {
                RuntimeBiome b = Biomes[i];
                if (b.IsIsland) { w[i] = 0f; continue; }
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

        /// <summary>
        /// Vrai si le point (et un anneau de 8 m autour) est sur terre ferme : au-dessus de la mer d'au moins "minAboveSea" mètres
        /// et hors de toute eau douce (rivière, étang, lac). Sert à placer le joueur au démarrage.
        /// </summary>
        public bool IsDryLand(double wx, double wz, float minAboveSea)
        {
            float minHeight = SeaLevel + minAboveSea / WorldHeight;
            float[] w = Scratch();
            for (int i = -1; i < 8; i++)
            {
                double ax = i < 0 ? 0.0 : System.Math.Cos(i * System.Math.PI * 0.25) * 8.0;
                double az = i < 0 ? 0.0 : System.Math.Sin(i * System.Math.PI * 0.25) * 8.0;
                SampleColumn(wx + ax, wz + az, w, out ColumnSample col);
                if (col.Height01 < minHeight) return false;
                if (col.Water01 >= 0f && col.Water01 - col.Height01 > -0.0006f) return false;
            }
            return true;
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

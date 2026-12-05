using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace EasyTerrain.Procedural
{
    /// <summary>Tampons d'un chunk calculé en arrière-plan. Réutilisés via un pool : aucune allocation par chunk en régime établi.</summary>
    internal sealed class ChunkBuildResult
    {
        public readonly ChunkBuilder Owner;
        public readonly float[,] Heights;          // [z, x]
        public readonly float[,,] Alpha;           // [z, x, couche] : toutes les couches du monde (sert aux arbres et à l'herbe)
        public float[,,] Packed;                   // [z, x, palette] : ce qui part vers le terrain (= Alpha si pas de palette locale)
        public int[] Palette;                      // indices (triés) des couches gardées par ce chunk (taille variable : multiple de 4)
        private readonly Dictionary<int, float[,,]> _packedBySize = new Dictionary<int, float[,,]>();
        private readonly Dictionary<int, int[]> _paletteBySize = new Dictionary<int, int[]>();
        private readonly int _alphaRes;
        public ulong PaletteKey;                   // identifiant compact de la palette (cache de tableaux de couches)
        public readonly float[] LayerTotals;       // présence de chaque couche dans le chunk
        public readonly bool[] Used;
        public readonly float[] Temp, Hum, Rar, Island;    // climat par échantillon de hauteur (z * N + x)
        public readonly float[] Water;
        public readonly Color32[] WaterFlow;               // courant par échantillon : r,g = direction (0.5 = nul), b = vitesse
        public Color32[] WaterColors = new Color32[64];     // couleurs de sommets du maillage d'eau                     // niveau d'eau douce en mètres par échantillon, ou -1
        public Vector3[] WaterVertices = new Vector3[64];  // maillage d'eau (rivières, lacs) : seulement les cases mouillées, positions locales au chunk
        public int[] WaterIndices = new int[192];          // tableaux réutilisés : seuls les WaterVertexCount / WaterIndexCount premiers éléments sont valides
        public int WaterVertexCount, WaterIndexCount;
        public readonly int[] WaterRemap;                  // indice de sommet d'eau par échantillon de hauteur, ou -1
        public bool HasWater;
        public readonly List<TreeInstance> Trees = new List<TreeInstance>(256);
        public TreeInstance[] TreeArray = Array.Empty<TreeInstance>();   // copie prête pour Unity, créée hors du thread principal
        public readonly int[][,] Details;          // un tableau [z, x] par prototype d'herbe

        /// <summary>Choisit la taille de palette de ce chunk : tableaux réutilisés d'un chunk à l'autre (aucune allocation en régime établi).</summary>
        public void UsePaletteSize(int count)
        {
            if (!_packedBySize.TryGetValue(count, out float[,,] packed))
            {
                _packedBySize[count] = packed = new float[_alphaRes, _alphaRes, count];
                _paletteBySize[count] = new int[count];
            }
            Packed = packed;
            Palette = _paletteBySize[count];
        }

        public ChunkBuildResult(ChunkBuilder owner, WorldModel m)
        {
            Owner = owner;
            int n = m.HeightRes, a = m.AlphaRes, d = m.DetailRes;
            int layers = Math.Max(1, m.Layers.Length);
            Heights = new float[n, n];
            Alpha = new float[a, a, layers];
            _alphaRes = a;
            Packed = Alpha;
            Palette = new int[Math.Max(1, m.Layers.Length)];
            for (int i = 0; i < Palette.Length; i++) Palette[i] = i;         // palette identité : toutes les couches, dans l'ordre
            LayerTotals = new float[layers];
            Used = new bool[layers];
            Temp = new float[n * n]; Hum = new float[n * n]; Rar = new float[n * n]; Island = new float[n * n];
            Water = new float[n * n];
            WaterRemap = new int[n * n];
            WaterFlow = new Color32[n * n];
            Details = new int[m.DetailPrototypes.Length][,];
            for (int i = 0; i < Details.Length; i++) Details[i] = new int[d, d];
        }
    }

    /// <summary>
    /// Calcule un chunk complet hors du thread principal : relief, textures, arbres, herbe.
    /// Ne touche à aucun objet Unity (seulement des tableaux et des structs).
    ///
    /// Build ─ 1. relief + climat ─ 2. textures (altitude, pente, bruit) ─ 2b. palette locale (4 textures)
    ///       ─ 3. arbres + feuillage ─ 4. herbe        (3 et 4 seulement si "withVegetation")
    /// </summary>
    internal sealed class ChunkBuilder
    {
        private readonly WorldModel _m;
        private readonly ConcurrentBag<ChunkBuildResult> _pool = new ConcurrentBag<ChunkBuildResult>();

        public ChunkBuilder(WorldModel model) { _m = model; }

        public ChunkBuildResult Rent() => _pool.TryTake(out ChunkBuildResult r) ? r : new ChunkBuildResult(this, _m);
        public void Return(ChunkBuildResult r) => _pool.Add(r);

        #region Données de travail par thread
        private sealed class Scratch
        {
            public float[] Weights, LayerAcc;
            public readonly int[] Counts = new int[2];          // arbres placés, feuillage placé
            public readonly PointGrid Grid = new PointGrid();
        }

        [ThreadStatic] private static Scratch _scratch;

        private Scratch GetScratch()
        {
            Scratch s = _scratch;
            int layers = Math.Max(1, _m.Layers.Length);
            if (s == null || s.Weights.Length != _m.Biomes.Length || s.LayerAcc.Length != layers)
                _scratch = s = new Scratch { Weights = new float[_m.Biomes.Length], LayerAcc = new float[layers] };
            return s;
        }

        /// <summary>Grille spatiale (liste chaînée à plat) pour l'espacement minimal des arbres, sans allocation.</summary>
        private sealed class PointGrid
        {
            private int[] _head = new int[1], _next = new int[256];
            private float[] _px = new float[256], _pz = new float[256];
            private int _cells, _count;
            private float _spacing, _inv;

            public void Reset(float size, float spacing)
            {
                _spacing = spacing; _inv = 1f / spacing;
                _cells = Math.Max(1, Mathf.CeilToInt(size * _inv));
                int n = _cells * _cells;
                if (_head.Length < n) _head = new int[n];
                for (int i = 0; i < n; i++) _head[i] = -1;
                _count = 0;
            }

            public bool TryAdd(float x, float z)
            {
                int cx = Mathf.Clamp((int)(x * _inv), 0, _cells - 1), cz = Mathf.Clamp((int)(z * _inv), 0, _cells - 1);
                float min2 = _spacing * _spacing;
                for (int dz = -1; dz <= 1; dz++)
                {
                    int iz = cz + dz; if (iz < 0 || iz >= _cells) continue;
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int ix = cx + dx; if (ix < 0 || ix >= _cells) continue;
                        for (int i = _head[iz * _cells + ix]; i >= 0; i = _next[i])
                        {
                            float ddx = _px[i] - x, ddz = _pz[i] - z;
                            if (ddx * ddx + ddz * ddz < min2) return false;
                        }
                    }
                }
                if (_count == _px.Length)
                {
                    Array.Resize(ref _px, _count * 2); Array.Resize(ref _pz, _count * 2); Array.Resize(ref _next, _count * 2);
                }
                int cell = cz * _cells + cx;
                _px[_count] = x; _pz[_count] = z; _next[_count] = _head[cell]; _head[cell] = _count;
                _count++;
                return true;
            }
        }

        private struct Rng
        {
            private uint _s;
            public Rng(uint seed) { _s = seed == 0 ? 0x9E3779B9u : seed; }
            public float Next01()
            {
                unchecked { _s ^= _s << 13; _s ^= _s >> 17; _s ^= _s << 5; }
                return (_s & 0xFFFFFFu) / 16777216f;
            }
        }
        #endregion

        /// <summary>
        /// withVegetation = false : relief et textures seulement (chunks lointains). La végétation sera calculée plus tard
        /// si le joueur s'approche (le relief est recalculé à l'identique : il dépend uniquement des coordonnées monde).
        /// </summary>
        public void Build(ChunkBuildResult r, Vector2Int coord, bool withVegetation, CancellationToken ct)
        {
            Scratch sc = GetScratch();
            BuildHeights(r, coord, sc, ct);
            BuildWaterMesh(r);
            BuildSplat(r, coord, sc, ct);
            if (_m.UsePalette) PackPalette(r, ct);

            r.Trees.Clear();
            if (withVegetation && _m.GenerateTrees && _m.TreeRules.Length > 0) BuildTrees(r, coord, sc, ct);
            r.TreeArray = r.Trees.Count > 0 ? r.Trees.ToArray() : Array.Empty<TreeInstance>();

            if (withVegetation && _m.GenerateDetails && _m.DetailRules.Length > 0) BuildDetails(r, coord, sc, ct);
        }

        #region 1. Relief
        private void BuildHeights(ChunkBuildResult r, Vector2Int coord, Scratch sc, CancellationToken ct)
        {
            int n = _m.HeightRes;
            double cell = _m.ChunkSize / (n - 1);
            double ox = (double)coord.x * _m.ChunkSize, oz = (double)coord.y * _m.ChunkSize;

            for (int z = 0; z < n; z++)
            {
                ct.ThrowIfCancellationRequested();
                double wz = oz + z * cell;
                for (int x = 0; x < n; x++)
                {
                    _m.SampleColumn(ox + x * cell, wz, sc.Weights, out ColumnSample col);
                    int i = z * n + x;
                    r.Heights[z, x] = col.Height01;
                    r.Temp[i] = col.Temperature; r.Hum[i] = col.Humidity; r.Rar[i] = col.Rarity; r.Island[i] = col.Island;
                    // Eau seulement là où le sol est submergé : pas de rideau d'eau sur les berges.
                    bool wet = col.Water01 >= 0f && col.Water01 - col.Height01 > 0.0003f;
                    r.Water[i] = wet ? col.Water01 * _m.WorldHeight : -1f;
                    r.WaterFlow[i] = wet && col.FlowSpeed > 0f
                        ? new Color32((byte)((col.FlowX * 0.5f + 0.5f) * 255f), (byte)((col.FlowZ * 0.5f + 0.5f) * 255f), (byte)(col.FlowSpeed * 255f), 255)
                        : new Color32(128, 128, 0, 255);
                }
            }
        }

        /// <summary>Maillage plat de l'eau douce : une case est gardée si un de ses coins est dans l'eau. Les coins secs sont enfouis sous le sol.</summary>
        private void BuildWaterMesh(ChunkBuildResult r)
        {
            int n = _m.HeightRes;
            float cell = _m.ChunkSize / (n - 1);
            r.HasWater = false;
            for (int i = 0; i < r.Water.Length; i++) if (r.Water[i] >= 0f) { r.HasWater = true; break; }
            if (!r.HasWater) { r.WaterVertexCount = 0; r.WaterIndexCount = 0; return; }

            int[] remap = r.WaterRemap;
            for (int i = 0; i < remap.Length; i++) remap[i] = -1;
            int vc = 0, ic = 0;
            for (int z = 0; z < n - 1; z++)
                for (int x = 0; x < n - 1; x++)
                {
                    int i00 = z * n + x, i10 = i00 + 1, i01 = i00 + n, i11 = i01 + 1;
                    if (r.Water[i00] < 0f && r.Water[i10] < 0f && r.Water[i01] < 0f && r.Water[i11] < 0f) continue;
                    if (ic + 6 > r.WaterIndices.Length) Array.Resize(ref r.WaterIndices, r.WaterIndices.Length * 2);
                    int a0 = Vertex(r, i00, x, z, cell, n, ref vc), a1 = Vertex(r, i10, x + 1, z, cell, n, ref vc);
                    int a2 = Vertex(r, i01, x, z + 1, cell, n, ref vc), a3 = Vertex(r, i11, x + 1, z + 1, cell, n, ref vc);
                    r.WaterIndices[ic++] = a0; r.WaterIndices[ic++] = a2; r.WaterIndices[ic++] = a3;
                    r.WaterIndices[ic++] = a0; r.WaterIndices[ic++] = a3; r.WaterIndices[ic++] = a1;
                }
            r.WaterVertexCount = vc; r.WaterIndexCount = ic;
        }

        /// <summary>Sommet d'eau d'un échantillon (créé à la demande). Un coin sec est enfoui 1 m sous le sol.</summary>
        private int Vertex(ChunkBuildResult r, int idx, int x, int z, float cell, int n, ref int count)
        {
            int v = r.WaterRemap[idx];
            if (v >= 0) return v;
            if (count == r.WaterVertices.Length) { Array.Resize(ref r.WaterVertices, count * 2); }
            if (count >= r.WaterColors.Length) Array.Resize(ref r.WaterColors, r.WaterVertices.Length);
            float w = r.Water[idx];
            float y = w;
            if (w < 0f)
            {
                // Coin sec : le plan d'eau se prolonge à plat sous la berge (la rive est alors l'intersection lisse avec le sol,
                // pas le contour de la grille). Sans voisin mouillé, il est enfoui.
                float sum = 0f; int cnt = 0;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, nz = z + dz;
                        if (nx < 0 || nz < 0 || nx >= n || nz >= n) continue;
                        float nw = r.Water[nz * n + nx];
                        if (nw >= 0f) { sum += nw; cnt++; }
                    }
                y = cnt > 0 ? sum / cnt : r.Heights[z, x] * _m.WorldHeight - 1f;
            }
            r.WaterVertices[count] = new Vector3(x * cell, y, z * cell);
            r.WaterColors[count] = w >= 0f ? r.WaterFlow[idx] : new Color32(128, 128, 0, 255);
            r.WaterRemap[idx] = count;
            return count++;
        }

        private static float SlopeDegrees(float[,] h, int x, int z, int n, float worldHeight, float cell)
        {
            int x0 = x > 0 ? x - 1 : x, x1 = x < n - 1 ? x + 1 : x;
            int z0 = z > 0 ? z - 1 : z, z1 = z < n - 1 ? z + 1 : z;
            float dx = (h[z, x1] - h[z, x0]) * worldHeight / ((x1 - x0) * cell);
            float dz = (h[z1, x] - h[z0, x]) * worldHeight / ((z1 - z0) * cell);
            return Mathf.Atan(Mathf.Sqrt(dx * dx + dz * dz)) * Mathf.Rad2Deg;
        }
        #endregion

        #region 2. Textures
        private void BuildSplat(ChunkBuildResult r, Vector2Int coord, Scratch sc, CancellationToken ct)
        {
            if (_m.Layers.Length == 0) return;

            int n = _m.HeightRes, a = _m.AlphaRes, layers = _m.Layers.Length;
            float cell = _m.ChunkSize / (n - 1);
            double ox = (double)coord.x * _m.ChunkSize, oz = (double)coord.y * _m.ChunkSize;
            float[] weights = sc.Weights, acc = sc.LayerAcc, totals = r.LayerTotals;
            Array.Clear(totals, 0, totals.Length);

            for (int az = 0; az < a; az++)
            {
                ct.ThrowIfCancellationRequested();
                int hz = Mathf.RoundToInt(az * (n - 1) / (float)(a - 1));
                for (int ax = 0; ax < a; ax++)
                {
                    int hx = Mathf.RoundToInt(ax * (n - 1) / (float)(a - 1));
                    int idx = hz * n + hx;
                    _m.EvaluateBiomeWeights(r.Temp[idx], r.Hum[idx], r.Rar[idx], weights, r.Island[idx]);

                    float heightM = r.Heights[hz, hx] * _m.WorldHeight;
                    float slope = SlopeDegrees(r.Heights, hx, hz, n, _m.WorldHeight, cell);
                    double wx = ox + hx * (double)cell, wz = oz + hz * (double)cell;

                    Array.Clear(acc, 0, acc.Length);
                    float total = 0f;
                    for (int b = 0; b < _m.Biomes.Length; b++)
                    {
                        float bw = weights[b];
                        if (bw < 0.01f) continue;
                        RuntimeLayerRule[] rules = _m.Biomes[b].Layers;
                        for (int k = 0; k < rules.Length; k++)
                        {
                            float v = EvaluateRule(in rules[k], heightM, slope, wx, wz) * bw;
                            if (v <= 0f) continue;
                            total += v;
                            if (rules[k].Variant < 0) { acc[rules[k].Layer] += v; continue; }
                            float m = NoiseMath.Mask(wx, wz, rules[k].BrkScale, rules[k].BrkAmount, rules[k].BrkSharp, rules[k].Seed * 3 + 57);
                            acc[rules[k].Layer] += v * (1f - m);
                            acc[rules[k].Variant] += v * m;
                        }
                    }

                    if (total < 1e-4f)
                    {
                        for (int l = 0; l < layers; l++) r.Alpha[az, ax, l] = 0f;
                        r.Alpha[az, ax, 0] = 1f;
                        totals[0] += 1f;
                        continue;
                    }
                    float inv = 1f / total;
                    for (int l = 0; l < layers; l++)
                    {
                        float share = acc[l] * inv;
                        r.Alpha[az, ax, l] = share;
                        totals[l] += share;
                    }
                }
            }
        }

        private static float EvaluateRule(in RuntimeLayerRule rule, float heightM, float slope, double wx, double wz)
        {
            float w = rule.Weight
                * NoiseMath.RangeWeight(heightM, rule.HMin, rule.HMax, rule.HFall)
                * NoiseMath.RangeWeight(slope, rule.SMin, rule.SMax, rule.SFall);
            if (w <= 0f || rule.NoiseAmount <= 0f) return w;

            float s = Mathf.Max(rule.NoiseScale, 0.1f);
            float nz = NoiseMath.Contrast(NoiseMath.Fbm01((float)(wx / s) + rule.Seed * 0.21f, (float)(wz / s) - rule.Seed * 0.13f, 2, 4242));
            return w * Mathf.Lerp(1f, nz, rule.NoiseAmount);
        }

        /// <summary>
        /// Palette locale : garde les N couches les plus présentes du chunk (N = 4 -> une seule passe de rendu)
        /// et renormalise les poids. Les couches sont triées : deux chunks voisins avec les mêmes textures partagent le même tableau.
        /// </summary>
        private void PackPalette(ChunkBuildResult r, CancellationToken ct)
        {
            int layers = _m.Layers.Length, a = _m.AlphaRes;
            float[] totals = r.LayerTotals;
            bool[] used = r.Used;
            Array.Clear(used, 0, used.Length);

            // Taille de palette variable : on garde toutes les textures réellement visibles dans le chunk (plus de coupure
            // à la frontière entre deux chunks), arrondi au multiple de 4 (= une passe de rendu par groupe de 4).
            float minTotal = a * a * 0.0015f;
            int present = 0;
            for (int l = 0; l < layers; l++) if (totals[l] > minTotal) present++;
            int p = Mathf.Clamp(((Mathf.Max(present, 1) + 3) / 4) * 4, 4, _m.PaletteSize);
            p = Mathf.Min(p, layers);
            r.UsePaletteSize(p);
            int[] palette = r.Palette;

            for (int k = 0; k < p; k++)
            {
                int best = -1;
                float bestTotal = -1f;
                for (int l = 0; l < layers; l++)
                {
                    if (used[l] || totals[l] <= bestTotal) continue;
                    best = l; bestTotal = totals[l];
                }
                used[best] = true;
                palette[k] = best;
            }
            Array.Sort(palette);

            ulong key = 14695981039346656037UL;                           // hachage FNV-1a : la palette peut dépasser 10 couches (6 bits chacune)
            for (int k = 0; k < p; k++) key = (key ^ (uint)(palette[k] + 1)) * 1099511628211UL;
            key = (key ^ (uint)p) * 1099511628211UL;
            r.PaletteKey = key;

            for (int az = 0; az < a; az++)
            {
                if ((az & 15) == 0) ct.ThrowIfCancellationRequested();
                for (int ax = 0; ax < a; ax++)
                {
                    float sum = 0f;
                    for (int k = 0; k < p; k++) sum += r.Alpha[az, ax, palette[k]];
                    if (sum < 1e-4f)
                    {
                        for (int k = 0; k < p; k++) r.Packed[az, ax, k] = 0f;
                        r.Packed[az, ax, 0] = 1f;
                        continue;
                    }
                    float inv = 1f / sum;
                    for (int k = 0; k < p; k++) r.Packed[az, ax, k] = r.Alpha[az, ax, palette[k]] * inv;
                }
            }
        }
        #endregion

        #region 3. Arbres et feuillage
        private void BuildTrees(ChunkBuildResult r, Vector2Int coord, Scratch sc, CancellationToken ct)
        {
            int n = _m.HeightRes, a = _m.AlphaRes;
            float size = _m.ChunkSize, cell = size / (n - 1), areaHa = size * size / 10000f;
            double ox = (double)coord.x * size, oz = (double)coord.y * size;
            float seaMin = _m.SeaLevel + 0.003f;
            int[] counts = sc.Counts;
            counts[0] = 0; counts[1] = 0;

            for (int ri = 0; ri < _m.TreeRules.Length; ri++)
            {
                RuntimeTreeRule rule = _m.TreeRules[ri];
                int target = Mathf.RoundToInt(rule.PerHectare * areaHa);
                if (target <= 0) continue;

                int category = rule.Foliage ? 1 : 0;
                int cap = rule.Foliage ? _m.MaxFoliagePerChunk : _m.MaxTreesPerChunk;
                if (counts[category] >= cap) continue;

                int attempts = Math.Min(target * 6, 6000);
                sc.Grid.Reset(size, Mathf.Max(rule.MinSpacing, 0.5f));
                var rng = new Rng(NoiseMath.Hash(coord.x, coord.y, _m.Seed + rule.Salt * 7919));
                int placed = 0;

                for (int at = 0; at < attempts && placed < target && counts[category] < cap; at++)
                {
                    if ((at & 255) == 0) ct.ThrowIfCancellationRequested();

                    float nx = rng.Next01(), nz = rng.Next01();
                    int hx = Mathf.RoundToInt(nx * (n - 1)), hz = Mathf.RoundToInt(nz * (n - 1));
                    float h01 = r.Heights[hz, hx];
                    if (h01 <= seaMin) continue;
                    float heightM = h01 * _m.WorldHeight;
                    if (heightM < rule.HMin || heightM > rule.HMax) continue;
                    if (SlopeDegrees(r.Heights, hx, hz, n, _m.WorldHeight, cell) > rule.MaxSlope) continue;

                    int idx = hz * n + hx;
                    _m.EvaluateBiomeWeights(r.Temp[idx], r.Hum[idx], r.Rar[idx], sc.Weights, r.Island[idx]);
                    if (rng.Next01() > sc.Weights[rule.Biome]) continue;

                    if (rule.OnlyLayer >= 0)
                    {
                        int ax = Mathf.Min(a - 1, Mathf.RoundToInt(nx * (a - 1))), az = Mathf.Min(a - 1, Mathf.RoundToInt(nz * (a - 1)));
                        if (r.Alpha[az, ax, rule.OnlyLayer] < rule.MinLayerWeight) continue;
                    }

                    if (rule.Clumping > 0f)
                    {
                        float cs = Mathf.Max(rule.ClumpScale, 0.1f);
                        float clump = NoiseMath.Contrast(NoiseMath.Fbm01((float)((ox + nx * size) / cs) + rule.Salt * 3f, (float)((oz + nz * size) / cs), 2, 909));
                        if (rng.Next01() > Mathf.Lerp(1f, clump, rule.Clumping)) continue;
                    }

                    if (!sc.Grid.TryAdd(nx * size, nz * size)) continue;

                    float scale = Mathf.Lerp(rule.ScaleMin, rule.ScaleMax, rng.Next01());
                    byte tint = (byte)(255f * (1f - rule.ColorVariation * rng.Next01()));
                    r.Trees.Add(new TreeInstance
                    {
                        position = new Vector3(nx, h01, nz),                 // y normalisé : on connaît déjà la hauteur
                        widthScale = scale,
                        heightScale = scale * Mathf.Lerp(0.92f, 1.08f, rng.Next01()),
                        rotation = rng.Next01() * Mathf.PI * 2f,
                        color = new Color32(tint, tint, tint, 255),
                        lightmapColor = new Color32(255, 255, 255, 255),
                        prototypeIndex = rule.Prototype
                    });
                    placed++;
                    counts[category]++;
                }
            }
        }
        #endregion

        #region 4. Herbe et petits objets
        private void BuildDetails(ChunkBuildResult r, Vector2Int coord, Scratch sc, CancellationToken ct)
        {
            int n = _m.HeightRes, a = _m.AlphaRes, d = _m.DetailRes;
            float size = _m.ChunkSize, cell = size / (n - 1);
            double ox = (double)coord.x * size, oz = (double)coord.y * size;
            float seaMin = _m.SeaLevel + 0.002f;

            for (int p = 0; p < r.Details.Length; p++) Array.Clear(r.Details[p], 0, r.Details[p].Length);

            for (int dz = 0; dz < d; dz++)
            {
                ct.ThrowIfCancellationRequested();
                float v = dz / (float)(d - 1);
                int hz = Mathf.RoundToInt(v * (n - 1));
                int az = Mathf.Min(a - 1, Mathf.RoundToInt(v * (a - 1)));
                for (int dx = 0; dx < d; dx++)
                {
                    float u = dx / (float)(d - 1);
                    int hx = Mathf.RoundToInt(u * (n - 1));
                    float h01 = r.Heights[hz, hx];
                    if (h01 <= seaMin) continue;

                    int idx = hz * n + hx;
                    _m.EvaluateBiomeWeights(r.Temp[idx], r.Hum[idx], r.Rar[idx], sc.Weights, r.Island[idx]);
                    float heightM = h01 * _m.WorldHeight;
                    float slope = SlopeDegrees(r.Heights, hx, hz, n, _m.WorldHeight, cell);
                    int ax = Mathf.Min(a - 1, Mathf.RoundToInt(u * (a - 1)));

                    for (int k = 0; k < _m.DetailRules.Length; k++)
                    {
                        RuntimeDetailRule rule = _m.DetailRules[k];
                        float bw = sc.Weights[rule.Biome];
                        if (bw < 0.05f || slope > rule.MaxSlope) continue;

                        float pr = NoiseMath.RangeWeight(heightM, rule.AltMin, rule.AltMax, 3f) * bw;
                        if (pr <= 0f) continue;
                        if (rule.OnlyLayer >= 0 && _m.Layers.Length > 0)
                        {
                            pr *= r.Alpha[az, ax, rule.OnlyLayer];
                            if (pr <= 0.02f) continue;
                        }
                        if (rule.Clumping > 0f)
                        {
                            float cs = Mathf.Max(rule.ClumpScale, 0.1f);
                            float clump = NoiseMath.Contrast(NoiseMath.Fbm01((float)((ox + u * size) / cs) + rule.Salt * 5f, (float)((oz + v * size) / cs), 2, 616));
                            pr *= Mathf.Lerp(1f, clump, rule.Clumping);
                        }

                        int density = Mathf.RoundToInt(rule.Density * pr * (0.6f + 0.4f * NoiseMath.Hash01(dx + coord.x * d, dz + coord.y * d, rule.Salt)));
                        if (density > r.Details[rule.Prototype][dz, dx]) r.Details[rule.Prototype][dz, dx] = density;
                    }
                }
            }
        }
        #endregion
    }
}

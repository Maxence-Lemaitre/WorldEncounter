using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace EasyTerrain.Voxel
{
    /// <summary>
    /// Surface Nets : un sommet par cellule traversée par la surface (moyenne des points de croisement des arêtes),
    /// un quad par arête du champ qui change de signe. Les sommets moyennés donnent des angles adoucis, jamais des cubes.
    ///
    /// Coutures : ce chunk génère les quads des arêtes qui PARTENT de ses 32³ échantillons ; les 4 cellules de chaque quad
    /// sont dans la grille 33³ (bordure comprise). Le voisin calcule les mêmes sommets depuis les mêmes échantillons monde.
    /// </summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    public struct SurfaceNetsJob : IJob
    {
        [ReadOnly] public NativeArray<float> Density;
        [ReadOnly] public NativeArray<float> ColumnBiomeWeights;     // [colonne * MaxBiomes + biome]
        [ReadOnly] public NativeArray<BiomeMaterial> Biomes;
        [ReadOnly] public NativeArray<float> ColumnHeights;
        [ReadOnly] public NativeArray<VoxelTree> Trees;
        public NativeArray<int> CellVertex;                          // scratch, CellCount³
        public NativeList<VoxelVertex> Vertices;
        public NativeList<int> Indices;
        public MeshParams P;

        private const int S = VoxelConstants.SampleCount;
        private const int C = VoxelConstants.CellCount;
        private const int N = VoxelConstants.ChunkCells;
        private const int B = VoxelConstants.MaxBiomes;

        public void Execute()
        {
            Vertices.Clear();
            Indices.Clear();
            BuildVertices();
            BuildQuads();
            if (P.Skirt) BuildSkirts();
        }

        #region 1. Sommets
        private void BuildVertices()
        {
            var corner = new FixedList64Bytes<float>();
            corner.Length = 8;

            for (int cz = 0; cz < C; cz++)
            for (int cy = 0; cy < C; cy++)
            for (int cx = 0; cx < C; cx++)
            {
                int mask = 0;
                for (int i = 0; i < 8; i++)
                {
                    float d = Density[SampleIndex(cx + (i & 1), cy + ((i >> 1) & 1), cz + ((i >> 2) & 1))];
                    corner[i] = d;
                    if (d > 0f) mask |= 1 << i;
                }

                int cell = CellIndex(cx, cy, cz);
                if (mask == 0 || mask == 255) { CellVertex[cell] = -1; continue; }

                // Position : moyenne des croisements d'arêtes.
                float3 sum = float3.zero;
                int count = 0;
                for (int i = 0; i < 8; i++)
                {
                    for (int axis = 0; axis < 3; axis++)
                    {
                        if (((i >> axis) & 1) != 0) continue;
                        int j = i | (1 << axis);
                        float a = corner[i], b = corner[j];
                        if ((a > 0f) == (b > 0f)) continue;
                        float t = a / (a - b);
                        float3 p = new float3(i & 1, (i >> 1) & 1, (i >> 2) & 1);
                        p[axis] += t;
                        sum += p;
                        count++;
                    }
                }
                float3 local = sum / count;

                // Normale : gradient moyen de la densité dans la cellule (densité décroît vers le haut -> normale = -gradient).
                float gx = (corner[1] - corner[0]) + (corner[3] - corner[2]) + (corner[5] - corner[4]) + (corner[7] - corner[6]);
                float gy = (corner[2] - corner[0]) + (corner[3] - corner[1]) + (corner[6] - corner[4]) + (corner[7] - corner[5]);
                float gz = (corner[4] - corner[0]) + (corner[5] - corner[1]) + (corner[6] - corner[2]) + (corner[7] - corner[3]);
                float3 normal = -math.normalizesafe(new float3(gx, gy, gz), new float3(0f, 1f, 0f));

                float3 cellPos = new float3(cx, cy, cz) + local;                 // en échantillons (0..33)
                float3 position = (cellPos - 1f) * P.VoxelSize;
                MaterialMix(normal, P.ChunkOrigin + position, cellPos.x, cellPos.z, out Color32 slots, out Color32 bLow, out Color32 bHigh);
                CellVertex[cell] = Vertices.Length;
                Vertices.Add(new VoxelVertex { Position = position, Normal = normal, Slots = slots, BiomesLow = bLow, BiomesHigh = bHigh });
            }
        }
        #endregion

        #region 2. Quads
        private void BuildQuads()
        {
            for (int k = 0; k < N; k++)
            for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                bool solid = Density[SampleIndex(i + 1, j + 1, k + 1)] > 0f;

                // Arête X
                if (solid != (Density[SampleIndex(i + 2, j + 1, k + 1)] > 0f))
                    AddQuad(CellVertex[CellIndex(i + 1, j, k)], CellVertex[CellIndex(i + 1, j + 1, k)],
                            CellVertex[CellIndex(i + 1, j + 1, k + 1)], CellVertex[CellIndex(i + 1, j, k + 1)],
                            solid ? new float3(1, 0, 0) : new float3(-1, 0, 0));
                // Arête Y
                if (solid != (Density[SampleIndex(i + 1, j + 2, k + 1)] > 0f))
                    AddQuad(CellVertex[CellIndex(i, j + 1, k)], CellVertex[CellIndex(i + 1, j + 1, k)],
                            CellVertex[CellIndex(i + 1, j + 1, k + 1)], CellVertex[CellIndex(i, j + 1, k + 1)],
                            solid ? new float3(0, 1, 0) : new float3(0, -1, 0));
                // Arête Z
                if (solid != (Density[SampleIndex(i + 1, j + 1, k + 2)] > 0f))
                    AddQuad(CellVertex[CellIndex(i, j, k + 1)], CellVertex[CellIndex(i + 1, j, k + 1)],
                            CellVertex[CellIndex(i + 1, j + 1, k + 1)], CellVertex[CellIndex(i, j + 1, k + 1)],
                            solid ? new float3(0, 0, 1) : new float3(0, 0, -1));
            }
        }

        /// <summary>Deux triangles, diagonale la plus courte, orientés vers "outward" (Unity : face avant = sens horaire).</summary>
        private void AddQuad(int v0, int v1, int v2, int v3, float3 outward)
        {
            if ((v0 | v1 | v2 | v3) < 0) return;
            float3 p0 = Vertices[v0].Position, p1 = Vertices[v1].Position, p2 = Vertices[v2].Position, p3 = Vertices[v3].Position;

            if (math.dot(math.cross(p2 - p0, p3 - p1), outward) < 0f)
            {
                int t = v1; v1 = v3; v3 = t;
                float3 tp = p1; p1 = p3; p3 = tp;
            }

            if (math.lengthsq(p0 - p2) <= math.lengthsq(p1 - p3))
            {
                Indices.Add(v0); Indices.Add(v1); Indices.Add(v2);
                Indices.Add(v0); Indices.Add(v2); Indices.Add(v3);
            }
            else
            {
                Indices.Add(v1); Indices.Add(v2); Indices.Add(v3);
                Indices.Add(v1); Indices.Add(v3); Indices.Add(v0);
            }
        }
        #endregion

        #region 3. Matériaux (fondus entre biomes)
        /// <summary>
        /// Le sommet porte : 4 poids de type de bloc (surface, sous-couche, roche, accent) = moyenne pondérée des biomes,
        /// et les poids de 8 biomes. Le shader retrouve les textures de chaque biome (uniforme) et mélange : la transition
        /// entre biomes est donc continue dans le maillage, avec une interpolation exacte dans les triangles.
        /// </summary>
        private void MaterialMix(float3 normal, float3 worldPos, float sx, float sz, out Color32 slots, out Color32 biomesLow, out Color32 biomesHigh)
        {
            int x0 = math.clamp((int)sx, 0, S - 2), z0 = math.clamp((int)sz, 0, S - 2);
            float fx = math.saturate(sx - x0), fz = math.saturate(sz - z0);

            var bw = new FixedList64Bytes<float>();
            bw.Length = B;
            float4 slotSum = float4.zero;
            float total = 0f;

            int biomeCount = math.min(P.BiomeCount, B);
            for (int b = 0; b < B; b++)
            {
                float wb = 0f;
                if (b < biomeCount)
                    wb = math.lerp(
                        math.lerp(ColumnBiomeWeights[(x0 + S * z0) * B + b], ColumnBiomeWeights[(x0 + 1 + S * z0) * B + b], fx),
                        math.lerp(ColumnBiomeWeights[(x0 + S * (z0 + 1)) * B + b], ColumnBiomeWeights[(x0 + 1 + S * (z0 + 1)) * B + b], fx), fz);
                bw[b] = wb;
                if (wb > 0.001f) { slotSum += SlotWeights(normal, worldPos.y, Biomes[b]) * wb; total += wb; }
            }
            if (total < 1e-4f) { bw[0] = 1f; slotSum = SlotWeights(normal, worldPos.y, Biomes[0]); total = 1f; }
            float inv = 1f / total;
            slotSum *= inv;
            float4 slotN = slotSum / math.max(slotSum.x + slotSum.y + slotSum.z + slotSum.w, 1e-5f);

            // Sous le relief (grottes) : roche nue.
            float ground = math.lerp(
                math.lerp(ColumnHeights[x0 + S * z0], ColumnHeights[x0 + 1 + S * z0], fx),
                math.lerp(ColumnHeights[x0 + S * (z0 + 1)], ColumnHeights[x0 + 1 + S * (z0 + 1)], fx), fz);
            float under = math.smoothstep(P.TerraceStep + 1.5f, P.TerraceStep + 4f, ground - worldPos.y);
            slotN = math.lerp(slotN, new float4(0f, 0f, 1f, 0f), under);

            // Arbres : tronc = sous-couche (brun), feuillage = surface (vert).
            for (int i = 0; i < P.TreeCount; i++)
            {
                VoxelTree t = Trees[i];
                float dx = worldPos.x - t.Base.x, dz = worldPos.z - t.Base.z;
                float r = t.Radius * 1.3f + 2f;
                if (dx * dx + dz * dz > r * r) continue;
                DensityField.TreeSdf(t, worldPos, out float trunk, out float crown);
                float leaf = 1f - math.smoothstep(0f, 1.2f, crown + 0.6f);
                float wood = (1f - math.smoothstep(0f, 0.9f, trunk + 0.5f)) * (1f - leaf);
                slotN = math.lerp(slotN, new float4(1f, 0f, 0f, 0f), leaf);
                slotN = math.lerp(slotN, new float4(0f, 1f, 0f, 0f), wood);
            }

            slots = new Color32(ToByte(slotN.x), ToByte(slotN.y), ToByte(slotN.z), ToByte(slotN.w));
            biomesLow = new Color32(ToByte(bw[0] * inv), ToByte(bw[1] * inv), ToByte(bw[2] * inv), ToByte(bw[3] * inv));
            biomesHigh = new Color32(ToByte(bw[4] * inv), ToByte(bw[5] * inv), ToByte(bw[6] * inv), ToByte(bw[7] * inv));
        }

        private static byte ToByte(float v) => (byte)(math.saturate(v) * 255f + 0.5f);

        /// <summary>
        /// Poids (surface, sous-couche, roche, accent) d'un biome. Dessus plats = surface. Flancs : liseré de surface en haut de
        /// la marche, puis sous-couche, puis roche (bandes mesurées depuis le haut de la marche : identiques d'un chunk à l'autre).
        /// </summary>
        private float4 SlotWeights(float3 normal, float worldY, BiomeMaterial m)
        {
            float flat = math.smoothstep(0.4f, 0.9f, normal.y);
            float side = 1f - flat;

            float step = math.max(P.TerraceStep, 0.01f);
            float depth = math.ceil(worldY / step - 0.001f) * step - worldY;     // 0 en haut de la marche
            float bandGrass = 1f - math.smoothstep(m.SurfaceThickness * 0.8f, m.SurfaceThickness * 1.2f, depth);
            float lim = m.SurfaceThickness + m.SubThickness;
            float bandSub = 1f - math.smoothstep(lim * 0.8f, lim * 1.2f, depth);

            // Sans terrasses (blockiness bas) les bandes n'ont pas de sens : flancs = surtout roche.
            float g = bandGrass * P.Blockiness;
            float sub = math.lerp(0.25f, (1f - g) * bandSub, P.Blockiness);
            float rock = math.max(0f, 1f - g - sub);

            float accent = math.smoothstep(m.AccentStart, m.AccentStart + m.AccentFade, worldY) * flat;
            float k = 1f - accent;
            return new float4((flat + side * g) * k, side * sub * k, side * rock * k, accent);
        }
        #endregion

        #region 4. Jupes (LOD)
        /// <summary>Pour chaque arête ouverte du maillage (utilisée par un seul triangle), un rideau vertical double face.</summary>
        private void BuildSkirts()
        {
            int triCount = Indices.Length / 3;
            var edges = new NativeHashMap<ulong, int>(triCount * 2, Allocator.Temp);
            for (int t = 0; t < triCount; t++)
            for (int e = 0; e < 3; e++)
            {
                int a = Indices[t * 3 + e], b = Indices[t * 3 + (e + 1) % 3];
                ulong key = a < b ? ((ulong)a << 32) | (uint)b : ((ulong)b << 32) | (uint)a;
                edges.TryGetValue(key, out int c);
                edges[key] = c + 1;
            }
            for (int t = 0; t < triCount; t++)
            for (int e = 0; e < 3; e++)
            {
                int a = Indices[t * 3 + e], b = Indices[t * 3 + (e + 1) % 3];
                ulong key = a < b ? ((ulong)a << 32) | (uint)b : ((ulong)b << 32) | (uint)a;
                if (edges[key] != 1 || Vertices.Length > 65000) continue;
                VoxelVertex va = Vertices[a], vb = Vertices[b];
                VoxelVertex da = va, db = vb;
                da.Position.y -= P.SkirtDepth;
                db.Position.y -= P.SkirtDepth;
                int ia = Vertices.Length;
                Vertices.Add(va); Vertices.Add(vb); Vertices.Add(da); Vertices.Add(db);
                Indices.Add(ia); Indices.Add(ia + 1); Indices.Add(ia + 3);
                Indices.Add(ia); Indices.Add(ia + 3); Indices.Add(ia + 2);
                Indices.Add(ia + 1); Indices.Add(ia); Indices.Add(ia + 2);
                Indices.Add(ia + 1); Indices.Add(ia + 2); Indices.Add(ia + 3);
            }
            edges.Dispose();
        }
        #endregion

        private static int SampleIndex(int x, int y, int z) => x + S * (y + S * z);
        private static int CellIndex(int x, int y, int z) => x + C * (y + C * z);
    }
}

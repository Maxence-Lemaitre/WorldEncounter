using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace EasyTerrain.Voxel
{
    /// <summary>Fonctions de densité (pures, Burst-compatibles). Densité > 0 = solide, en unités de voxel.</summary>
    public static class DensityField
    {
        /// <summary>
        /// Hauteur en terrasses. blockiness 0 = hauteur d'origine. 1 = marches de "step" mètres ; la montée d'une marche
        /// se fait sur une bande de largeur "softness" (arêtes chanfreinées).
        /// </summary>
        public static float Terrace(float height, float step, float blockiness, float softness)
        {
            if (blockiness <= 0f || step <= 0.0001f) return height;
            float u = height / step;
            float f = math.floor(u);
            float t = u - f;
            float half = math.max(0.02f, math.lerp(0.5f, 0.5f * softness, blockiness));
            float s = math.smoothstep(0.5f - half, 0.5f + half, t);
            return math.lerp(height, step * (f + s), blockiness);
        }

        /// <summary>Distances signées (mètres) d'un point au tronc et à la couronne d'un arbre (négatif = dedans).</summary>
        public static void TreeSdf(in VoxelTree t, float3 p, out float trunk, out float crown)
        {
            float3 a = t.Base - new float3(0f, 2f, 0f);
            float3 b = t.Base + new float3(0f, t.Height * 0.72f, 0f);
            float3 ab = b - a;
            float h = math.saturate(math.dot(p - a, ab) / math.dot(ab, ab));
            trunk = math.length(p - (a + ab * h)) - t.TrunkRadius * (1f - 0.35f * h);

            float3 c = t.Base + new float3(0f, t.Height * 0.78f, 0f);
            float3 q = (p - c) / new float3(1f, 0.8f, 1f);
            float bump = noise.snoise(p * 0.45f) * 0.18f;
            crown = math.length(q) - t.Radius * (1f + bump);
        }

        /// <summary>Union lisse (mètres) de deux distances signées.</summary>
        public static float SmoothMin(float a, float b, float k)
        {
            float h = math.saturate(0.5f + 0.5f * (b - a) / k);
            return math.lerp(b, a, h) - k * h * (1f - h);
        }
    }

    /// <summary>Remplit le champ de densité 34³ d'un chunk à partir des hauteurs de colonnes (une itération = une colonne).</summary>
    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    public struct DensityJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<float> ColumnHeights;       // mètres, index x + S*z
        [ReadOnly] public NativeArray<VoxelTree> Trees;
        [NativeDisableParallelForRestriction, WriteOnly] public NativeArray<float> Density;   // index x + S*(y + S*z)
        public DensityParams P;

        public void Execute(int column)
        {
            const int S = VoxelConstants.SampleCount;
            int sx = column % S, sz = column / S;

            float inv = 1f / P.VoxelSize;

            // Pentes raides (montagnes) : terrasses atténuées, relief lisse. Les replats gardent le style bloc.
            int xl = math.max(sx - 1, 0), xr = math.min(sx + 1, S - 1), zl = math.max(sz - 1, 0), zr = math.min(sz + 1, S - 1);
            float gx = (ColumnHeights[xr + S * sz] - ColumnHeights[xl + S * sz]) * inv / (xr - xl);
            float gz = (ColumnHeights[sx + S * zr] - ColumnHeights[sx + S * zl]) * inv / (zr - zl);
            float slope = math.sqrt(gx * gx + gz * gz);
            float block = P.Blockiness * math.lerp(0.15f, 1f, 1f - math.smoothstep(0.2f, 0.7f, slope));
            float terraced = DensityField.Terrace(ColumnHeights[column], P.TerraceStep, block, P.EdgeSoftness);
            float wx = (P.Chunk.x * VoxelConstants.ChunkCells + (sx - 1)) * P.VoxelSize;
            float wz = (P.Chunk.z * VoxelConstants.ChunkCells + (sz - 1)) * P.VoxelSize;
            float invScale = 1f / P.OverhangScale;
            float amp = P.OverhangAmplitude * (1f + 3f * math.smoothstep(0.7f, 1.6f, slope));     // falaises : surplombs et renflements

            // Arbres proches de cette colonne (filtre horizontal : évite 32 tests par échantillon).
            var near = new FixedList128Bytes<byte>();
            for (int i = 0; i < P.TreeCount; i++)
            {
                VoxelTree t = Trees[i];
                float dx = wx - t.Base.x, dz = wz - t.Base.z;
                float r = t.Radius * 1.3f + 2f;
                if (dx * dx + dz * dz < r * r && near.Length < near.Capacity) near.Add((byte)i);
            }

            bool caves = P.CaveRadius > 0f;
            float3 caveOffset = new float3(P.Seed * 0.37f + 17.3f, 91.7f, 33.1f);

            for (int sy = 0; sy < S; sy++)
            {
                float wy = (P.Chunk.y * VoxelConstants.ChunkCells + (sy - 1)) * P.VoxelSize;
                float d = (terraced - wy) * inv;
                if (amp > 0f)
                {
                    // Le bruit 3D ne modifie que la zone proche de la surface : pas de blocs flottants lointains.
                    float mask = 1f - math.smoothstep(amp, amp * 2f, math.abs(d));
                    if (mask > 0f)
                        d += noise.snoise(new float3(wx, wy, wz) * invScale + P.Seed * 0.173f) * amp * mask;
                }

                if (caves && d > 0f)
                {
                    // Tunnels : intersection de deux bruits proches de 0 (vers sphériques allongés), plus larges en profondeur.
                    float depth = terraced - wy;
                    float fade = math.smoothstep(P.CaveMaxDepth, P.CaveMaxDepth * 0.6f, depth);
                    if (fade > 0f)
                    {
                        float r = P.CaveRadius * math.lerp(0.25f, 1f, math.smoothstep(0f, 10f, depth)) * fade;
                        float3 q = new float3(wx, wy * 1.6f, wz) / P.CaveScale;
                        float n1 = noise.snoise(q + caveOffset);
                        float n2 = noise.snoise(q * 1.07f - caveOffset);
                        float tube = math.sqrt(n1 * n1 + n2 * n2);
                        float dCave = (tube - r) * P.CaveScale * 0.35f * inv;
                        d = math.min(d, dCave);
                    }
                }

                for (int k = 0; k < near.Length; k++)
                {
                    VoxelTree t = Trees[near[k]];
                    DensityField.TreeSdf(t, new float3(wx, wy, wz), out float trunk, out float crown);
                    float dt = -DensityField.SmoothMin(trunk, crown, 1.2f) * inv;
                    d = math.max(d, dt);
                }
                Density[sx + S * (sy + S * sz)] = d;
            }
        }
    }
}

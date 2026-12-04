using System;
using UnityEngine;

namespace EasyTerrain.Procedural
{
    /// <summary>
    /// Bruits déterministes et thread-safe (aucun appel natif Unity, contrairement à Mathf.PerlinNoise).
    /// Tout est calculé en coordonnées monde : deux chunks voisins obtiennent exactement les mêmes valeurs
    /// sur leur bord commun, donc aucun raccord visible.
    /// </summary>
    public static class NoiseMath
    {
        #region Hash
        public static uint Hash(int x, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393) + (uint)(z * 668265263) + (uint)(seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                return h ^ (h >> 16);
            }
        }

        /// <summary>Valeur pseudo-aléatoire stable dans [0, 1[.</summary>
        public static float Hash01(int x, int z, int seed) => (Hash(x, z, seed) & 0xFFFFFFu) / 16777216f;

        /// <summary>Dérive une graine indépendante à partir de la graine du monde.</summary>
        public static int SubSeed(int seed, int salt) => unchecked((int)Hash(seed, salt, 0x5bd1e995));
        #endregion

        #region Bruit de gradient
        private static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        private static float Grad(uint h, float x, float z)
        {
            switch (h & 7u)
            {
                case 0: return x + z;
                case 1: return x - z;
                case 2: return -x + z;
                case 3: return -x - z;
                case 4: return x;
                case 5: return -x;
                case 6: return z;
                default: return -z;
            }
        }

        /// <summary>Bruit de Perlin 2D, environ dans [-1, 1].</summary>
        public static float Perlin(float x, float z, int seed)
        {
            int x0 = (int)Math.Floor(x), z0 = (int)Math.Floor(z);
            float fx = x - x0, fz = z - z0;
            float u = Fade(fx), v = Fade(fz);

            float a = Grad(Hash(x0, z0, seed), fx, fz);
            float b = Grad(Hash(x0 + 1, z0, seed), fx - 1f, fz);
            float c = Grad(Hash(x0, z0 + 1, seed), fx, fz - 1f);
            float d = Grad(Hash(x0 + 1, z0 + 1, seed), fx - 1f, fz - 1f);

            float r = a + u * (b - a) + v * (c - a) + u * v * (a - b - c + d);
            return Mathf.Clamp(r, -1f, 1f);
        }

        /// <summary>Somme d'octaves normalisée, environ dans [-1, 1].</summary>
        public static float Fbm(float x, float z, int octaves, int seed, float lacunarity = 2.03f, float gain = 0.5f)
        {
            float amplitude = 1f, frequency = 1f, sum = 0f, total = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += amplitude * Perlin(x * frequency + 17.3f * i, z * frequency - 9.1f * i, seed + i * 131);
                total += amplitude;
                amplitude *= gain;
                frequency *= lacunarity;
            }
            return sum / total;
        }

        /// <summary>Fbm remis dans [0, 1], centré sur 0.5.</summary>
        public static float Fbm01(float x, float z, int octaves, int seed) =>
            Mathf.Clamp01(0.5f + 0.8f * Fbm(x, z, octaves, seed));

        /// <summary>Étire un bruit [0,1] autour de 0.5 pour mieux utiliser toute la plage.</summary>
        public static float Spread(float n01) => Mathf.Clamp01((n01 - 0.5f) * 1.6f + 0.5f);

        /// <summary>Crêtes (montagnes, arêtes), environ dans [0, 0.7].</summary>
        public static float Ridged(float x, float z, int octaves, int seed, float lacunarity = 2.05f, float gain = 0.5f)
        {
            float amplitude = 0.5f, frequency = 1f, sum = 0f, total = 0f;
            for (int i = 0; i < octaves; i++)
            {
                float p = Perlin(x * frequency + 31.7f * i, z * frequency - 17.3f * i, seed + i * 197);
                float n = 1f - Mathf.Clamp01(Mathf.Abs(p) * 1.4f);
                sum += n * n * amplitude;
                total += amplitude;
                amplitude *= gain;
                frequency *= lacunarity;
            }
            return sum / total;
        }

        /// <summary>
        /// Crêtes multifractales : le poids d'une octave dépend de la crête de la précédente (arêtes nettes, vallées détaillées).
        /// Résultat environ dans [0, 1].
        /// </summary>
        public static float RidgedMF(float x, float z, int octaves, int seed, float lacunarity = 2.1f, float gain = 0.5f)
        {
            float amplitude = 0.5f, frequency = 1f, sum = 0f, total = 0f, weight = 1f;
            for (int i = 0; i < octaves; i++)
            {
                float p = Perlin(x * frequency + 31.7f * i, z * frequency - 17.3f * i, seed + i * 197);
                float n = 1f - Mathf.Clamp01(Mathf.Abs(p) * 1.4f);
                n *= n;
                n *= weight;
                weight = Mathf.Clamp01(n * 2f);
                sum += n * amplitude;
                total += amplitude;
                amplitude *= gain;
                frequency *= lacunarity;
            }
            return sum / total;
        }
        #endregion

        #region Pondérations (portage runtime de EasyTerrain.EditorTools.NoiseUtil)
        /// <summary>1 dans [min, max], décroît en douceur sur "falloff" de chaque côté.</summary>
        public static float RangeWeight(float value, float min, float max, float falloff)
        {
            float f = Mathf.Max(falloff, 0.0001f);
            float lo = Mathf.Clamp01((value - (min - f)) / f);
            float hi = Mathf.Clamp01(((max + f) - value) / f);
            return Mathf.SmoothStep(0f, 1f, lo) * Mathf.SmoothStep(0f, 1f, hi);
        }

        /// <summary>Masque 0..1 en taches (mêmes réglages que le pinceau overlay d'EasyTerrain).</summary>
        public static float Mask(double worldX, double worldZ, float scale, float amount, float sharpness, int seed)
        {
            float s = Mathf.Max(scale, 0.1f);
            float n = Fbm01((float)(worldX / s) + seed * 0.137f, (float)(worldZ / s) + seed * 0.311f, 3, 7331);
            float threshold = Mathf.Lerp(0.62f, 0.38f, Mathf.Clamp01(amount));
            float half = Mathf.Lerp(0.12f, 0.015f, Mathf.Clamp01(sharpness));
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(threshold - half, threshold + half, n));
        }

        /// <summary>Normalise un Fbm01 (centré ~0.5) vers 0..1.</summary>
        public static float Contrast(float n01) => Mathf.InverseLerp(0.3f, 0.7f, n01);
        #endregion
    }
}

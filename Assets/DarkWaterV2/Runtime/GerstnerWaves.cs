using UnityEngine;

namespace DarkWater
{
    /// <summary>
    /// Même formules que le vertex shader (DarkWaterOcean.shader). Sert à la physique (flottaison).
    /// </summary>
    public static class GerstnerWaves
    {
        private const float Gravity = 9.81f;

        private static void AddWave(Vector4 w, float x, float z, float t, float amplitude, ref Vector3 offset)
        {
            float k = 2f * Mathf.PI / Mathf.Max(w.w, 0.01f);
            float c = Mathf.Sqrt(Gravity / k);
            float dx = w.x + 1e-5f, dz = w.y + 1e-5f;
            float len = Mathf.Sqrt(dx * dx + dz * dz);
            dx /= len; dz /= len;
            float f = k * (dx * x + dz * z - c * t);
            float a = w.z / k * amplitude;
            float cos = Mathf.Cos(f);
            offset.x += dx * a * cos;
            offset.z += dz * a * cos;
            offset.y += a * Mathf.Sin(f);
        }

        /// <summary>Déplacement (x, y, z) du point d'eau dont la position AU REPOS est (x, z).</summary>
        public static Vector3 Displacement(in WaterState s, float x, float z, float time)
        {
            float t = time * s.waveSpeed;
            Vector3 o = Vector3.zero;
            AddWave(s.waveA, x, z, t, s.amplitude, ref o);
            AddWave(s.waveB, x, z, t, s.amplitude, ref o);
            AddWave(s.waveC, x, z, t, s.amplitude, ref o);
            AddWave(s.waveD, x, z, t, s.amplitude, ref o);
            return o;
        }

        /// <summary>
        /// Hauteur de la surface (relative au niveau de la mer) à la position monde (x, z).
        /// Gerstner déplace aussi horizontalement : on retrouve le point de repos par itération à point fixe.
        /// </summary>
        public static float SampleHeight(in WaterState s, float x, float z, float time)
        {
            float bx = x, bz = z;
            for (int i = 0; i < 3; i++)
            {
                Vector3 o = Displacement(s, bx, bz, time);
                bx = x - o.x;
                bz = z - o.z;
            }
            return Displacement(s, bx, bz, time).y;
        }
    }
}

using UnityEngine;

namespace DarkWater
{
    /// <summary>Ambiances prêtes à l'emploi (utilisées par le menu de setup et par WaterProfile.Reset).</summary>
    public static class WaterPresets
    {
        private static Color C(float r, float g, float b) => new Color(r, g, b, 1f);

        /// <summary>Mer sombre : houle lente, vert-gris froid, écume discrète.</summary>
        public static WaterState DarkSea() => new WaterState
        {
            shallowColor = C(0.10f, 0.19f, 0.18f), deepColor = C(0.004f, 0.018f, 0.028f),
            scatterColor = C(0.06f, 0.22f, 0.20f), crestColor = C(0.16f, 0.30f, 0.28f),
            foamColor = C(0.78f, 0.82f, 0.84f), glowColor = C(0.2f, 0.9f, 0.7f),
            waveA = new Vector4(0.34f, 0.94f, 0.10f, 60f), waveB = new Vector4(0.91f, 0.42f, 0.08f, 31f),
            waveC = new Vector4(-0.50f, 0.87f, 0.06f, 17f), waveD = new Vector4(0.94f, -0.34f, 0.04f, 9f),
            amplitude = 1f, waveSpeed = 1f, absorptionDepth = 10f, clarity = 5f,
            detailStrength = 0.55f, causticsIntensity = 1.2f,
            foamIntensity = 1f, crestFoamThreshold = 0.10f, glowIntensity = 0f
        };

        /// <summary>Marais maudit : presque plat, eau opaque brun-vert, brume phosphorescente.</summary>
        public static WaterState CursedSwamp() => new WaterState
        {
            shallowColor = C(0.13f, 0.15f, 0.06f), deepColor = C(0.02f, 0.035f, 0.015f),
            scatterColor = C(0.14f, 0.20f, 0.05f), crestColor = C(0.18f, 0.22f, 0.08f),
            foamColor = C(0.55f, 0.60f, 0.40f), glowColor = C(0.45f, 1.0f, 0.25f),
            waveA = new Vector4(0.34f, 0.94f, 0.03f, 22f), waveB = new Vector4(0.91f, 0.42f, 0.025f, 12f),
            waveC = new Vector4(-0.50f, 0.87f, 0.02f, 7f), waveD = new Vector4(0.94f, -0.34f, 0.015f, 4f),
            amplitude = 0.5f, waveSpeed = 0.5f, absorptionDepth = 2.5f, clarity = 0.9f,
            detailStrength = 0.35f, causticsIntensity = 0.2f,
            foamIntensity = 0.6f, crestFoamThreshold = 0.20f, glowIntensity = 0.9f
        };

        /// <summary>Tempête : grosses vagues raides, écume partout, eau plombée.</summary>
        public static WaterState Storm() => new WaterState
        {
            shallowColor = C(0.07f, 0.11f, 0.12f), deepColor = C(0.003f, 0.010f, 0.016f),
            scatterColor = C(0.05f, 0.14f, 0.14f), crestColor = C(0.14f, 0.22f, 0.22f),
            foamColor = C(0.85f, 0.88f, 0.90f), glowColor = C(0.2f, 0.9f, 0.7f),
            waveA = new Vector4(0.34f, 0.94f, 0.16f, 70f), waveB = new Vector4(0.91f, 0.42f, 0.14f, 38f),
            waveC = new Vector4(-0.50f, 0.87f, 0.10f, 21f), waveD = new Vector4(0.94f, -0.34f, 0.08f, 11f),
            amplitude = 2.2f, waveSpeed = 1.5f, absorptionDepth = 7f, clarity = 2.5f,
            detailStrength = 0.9f, causticsIntensity = 0.5f,
            foamIntensity = 1.6f, crestFoamThreshold = 0.04f, glowIntensity = 0f
        };

        /// <summary>Mer spectrale : eau noire traversée de veines turquoise lumineuses.</summary>
        public static WaterState Spectral() => new WaterState
        {
            shallowColor = C(0.03f, 0.12f, 0.16f), deepColor = C(0.002f, 0.006f, 0.020f),
            scatterColor = C(0.10f, 0.35f, 0.45f), crestColor = C(0.12f, 0.38f, 0.45f),
            foamColor = C(0.55f, 0.85f, 0.95f), glowColor = C(0.25f, 0.85f, 1.0f),
            waveA = new Vector4(0.34f, 0.94f, 0.09f, 55f), waveB = new Vector4(0.91f, 0.42f, 0.07f, 29f),
            waveC = new Vector4(-0.50f, 0.87f, 0.05f, 16f), waveD = new Vector4(0.94f, -0.34f, 0.035f, 8f),
            amplitude = 0.9f, waveSpeed = 0.8f, absorptionDepth = 12f, clarity = 7f,
            detailStrength = 0.5f, causticsIntensity = 1.8f,
            foamIntensity = 0.8f, crestFoamThreshold = 0.12f, glowIntensity = 2.2f
        };
    }
}

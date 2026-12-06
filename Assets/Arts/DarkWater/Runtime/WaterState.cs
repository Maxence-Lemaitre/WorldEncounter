using System;
using UnityEngine;

namespace DarkWater
{
    /// <summary>
    /// Tous les paramètres "d'ambiance" de l'eau. Une struct pour pouvoir interpoler entre deux états
    /// (mer calme -> tempête) sans allocation.
    /// Vagues : (dirX, dirZ, steepness, wavelength en mètres).
    /// </summary>
    [Serializable]
    public struct WaterState
    {
        [Header("Couleurs")]
        public Color shallowColor;
        public Color deepColor;
        public Color scatterColor;
        public Color crestColor;
        public Color foamColor;
        public Color glowColor;

        [Header("Vagues")]
        public Vector4 waveA;
        public Vector4 waveB;
        public Vector4 waveC;
        public Vector4 waveD;
        [Min(0f)] public float amplitude;
        [Min(0f)] public float waveSpeed;

        [Header("Eau")]
        [Min(0.2f)] public float absorptionDepth;
        [Min(0.2f)] public float clarity;
        [Min(0f)] public float detailStrength;
        [Min(0f)] public float causticsIntensity;

        [Header("Écume et lueur")]
        [Min(0f)] public float foamIntensity;
        [Range(0f, 0.5f)] public float crestFoamThreshold;
        [Min(0f)] public float glowIntensity;

        public static WaterState Lerp(in WaterState a, in WaterState b, float t)
        {
            t = Mathf.Clamp01(t);
            WaterState r;
            r.shallowColor = Color.Lerp(a.shallowColor, b.shallowColor, t);
            r.deepColor = Color.Lerp(a.deepColor, b.deepColor, t);
            r.scatterColor = Color.Lerp(a.scatterColor, b.scatterColor, t);
            r.crestColor = Color.Lerp(a.crestColor, b.crestColor, t);
            r.foamColor = Color.Lerp(a.foamColor, b.foamColor, t);
            r.glowColor = Color.Lerp(a.glowColor, b.glowColor, t);
            r.waveA = Vector4.Lerp(a.waveA, b.waveA, t);
            r.waveB = Vector4.Lerp(a.waveB, b.waveB, t);
            r.waveC = Vector4.Lerp(a.waveC, b.waveC, t);
            r.waveD = Vector4.Lerp(a.waveD, b.waveD, t);
            r.amplitude = Mathf.Lerp(a.amplitude, b.amplitude, t);
            r.waveSpeed = Mathf.Lerp(a.waveSpeed, b.waveSpeed, t);
            r.absorptionDepth = Mathf.Lerp(a.absorptionDepth, b.absorptionDepth, t);
            r.clarity = Mathf.Lerp(a.clarity, b.clarity, t);
            r.detailStrength = Mathf.Lerp(a.detailStrength, b.detailStrength, t);
            r.causticsIntensity = Mathf.Lerp(a.causticsIntensity, b.causticsIntensity, t);
            r.foamIntensity = Mathf.Lerp(a.foamIntensity, b.foamIntensity, t);
            r.crestFoamThreshold = Mathf.Lerp(a.crestFoamThreshold, b.crestFoamThreshold, t);
            r.glowIntensity = Mathf.Lerp(a.glowIntensity, b.glowIntensity, t);
            return r;
        }
    }
}

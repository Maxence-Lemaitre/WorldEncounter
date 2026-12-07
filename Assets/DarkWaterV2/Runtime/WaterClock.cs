using UnityEngine;

namespace DarkWater
{
    /// <summary>
    /// Horloge unique partagée par le shader (global _DarkWaterTime) et la physique C#.
    /// En Play : Time.time (respecte Time.timeScale). En Edit : temps réel, pour animer la Scene view.
    /// </summary>
    public static class WaterClock
    {
        public static float Now => Application.isPlaying ? Time.time : (float)(Time.realtimeSinceStartupAsDouble % 100000.0);
    }
}

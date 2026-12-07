using UnityEngine;

namespace DarkWater
{
    /// <summary>Asset d'ambiance d'eau. Assigné à WaterSurface, ou fondu via WaterMoodBlender.</summary>
    [CreateAssetMenu(fileName = "WaterProfile", menuName = "DarkWater/Water Profile")]
    public sealed class WaterProfile : ScriptableObject
    {
        public WaterState state = WaterPresets.DarkSea();

        [ContextMenu("Preset : Mer sombre")] private void SetDarkSea() => state = WaterPresets.DarkSea();
        [ContextMenu("Preset : Marais maudit")] private void SetSwamp() => state = WaterPresets.CursedSwamp();
        [ContextMenu("Preset : Tempête")] private void SetStorm() => state = WaterPresets.Storm();
        [ContextMenu("Preset : Mer spectrale")] private void SetSpectral() => state = WaterPresets.Spectral();
    }
}

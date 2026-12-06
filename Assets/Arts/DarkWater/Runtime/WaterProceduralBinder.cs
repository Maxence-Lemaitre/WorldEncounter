using System.Reflection;
using UnityEngine;

namespace DarkWater
{
    /// <summary>
    /// Cale l'océan sur le niveau de la mer du monde procédural EasyTerrain :
    /// Y = seaLevel * worldHeight (+ offset).
    /// Lit les champs "seaLevel" et "worldHeight" de ProceduralWorldSettings par réflexion
    /// (aucune dépendance de compilation avec ton module).
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class WaterProceduralBinder : MonoBehaviour
    {
        [Tooltip("Ton asset ProceduralWorldSettings.")]
        [SerializeField] private ScriptableObject worldSettings;
        [Tooltip("Décalage fin en mètres (mettre -0.3 pour que les plages soient mouillées).")]
        [SerializeField] private float yOffset = 0f;

        private void OnEnable() => Bind();
        private void OnValidate() { if (isActiveAndEnabled) Bind(); }

        [ContextMenu("Recaler l'océan")]
        public void Bind()
        {
            if (worldSettings == null) return;
            if (!TryReadFloat(worldSettings, "seaLevel", out float sea) ||
                !TryReadFloat(worldSettings, "worldHeight", out float height))
            {
                Debug.LogWarning("[DarkWater] Champs seaLevel / worldHeight introuvables dans " + worldSettings.name, this);
                return;
            }
            Vector3 p = transform.position;
            p.y = sea * height + yOffset;
            transform.position = p;
        }

        private static bool TryReadFloat(object target, string fieldName, out float value)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo f = target.GetType().GetField(fieldName, flags);
            if (f != null && f.FieldType == typeof(float)) { value = (float)f.GetValue(target); return true; }
            PropertyInfo p = target.GetType().GetProperty(fieldName, flags);
            if (p != null && p.PropertyType == typeof(float) && p.CanRead) { value = (float)p.GetValue(target); return true; }
            value = 0f;
            return false;
        }
    }
}

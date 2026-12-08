using UnityEngine;

namespace WorldEncounter.Characters
{
    public enum StatFormat { Number, Integer, Percentage }

    [CreateAssetMenu(menuName = "WorldEncounter/Personnage/Statistique")]
    public sealed class StatDefinition : Definition
    {
        [SerializeField] private float defaultValue;
        [SerializeField] private float minimum;
        [SerializeField] private float maximum = 9999f;
        [SerializeField] private StatFormat format;

        public float DefaultValue => defaultValue;
        public float Minimum => minimum;
        public float Maximum => maximum;
        public string Format(float value) => format switch
        {
            StatFormat.Integer => value.ToString("0"),
            StatFormat.Percentage => value.ToString("0.#%"),
            _ => value.ToString("0.##")
        };
    }
}

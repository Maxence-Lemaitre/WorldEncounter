using System;
using UnityEngine;

namespace WorldEncounter.Characters
{
    [CreateAssetMenu(menuName = "WorldEncounter/Personnage/Configuration des emplacements")]
    public sealed class EquipmentConfiguration : ScriptableObject
    {
        [Serializable]
        private struct Rule
        {
            public SlotCategory category;
            public AllowedSlot[] slots;
        }

        [Serializable]
        private struct AllowedSlot
        {
            public EquipmentSlot slot;
        }

        [SerializeField] private Rule[] rules = Array.Empty<Rule>();

        public bool Accepts(SlotCategory category, EquipmentSlot slot)
        {
            foreach (Rule rule in rules)
                if (rule.category == category && rule.slots != null)
                    foreach (AllowedSlot allowed in rule.slots)
                        if (allowed.slot == slot) return true;
            return false;
        }
    }
}

using System;
using UnityEngine;

namespace WorldEncounter.Characters
{
    public abstract class Definition : ScriptableObject
    {
        [SerializeField] private string id;
        [SerializeField] private string displayName;
        [TextArea, SerializeField] private string description;

        public string Id => id;
        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
        public string Description => description;

#if UNITY_EDITOR
        protected virtual void OnValidate()
        {
            if (string.IsNullOrWhiteSpace(id)) id = Guid.NewGuid().ToString("N");
        }
#endif
    }

    [Serializable]
    public struct StatValue
    {
        public StatDefinition stat;
        public float value;
    }

    [Serializable]
    public struct StatBonus
    {
        public StatDefinition stat;
        public ModifierKind kind;
        public float value;
    }

    [Serializable]
    public struct AbilityBonus
    {
        public AbilityDefinition ability;
        [Range(0, 8)] public int suggestedSlot;
    }

    [Serializable]
    public sealed class BenefitData
    {
        [SerializeField] private StatBonus[] modifiers = Array.Empty<StatBonus>();
        [SerializeField] private AbilityBonus[] abilities = Array.Empty<AbilityBonus>();

        public System.Collections.Generic.IReadOnlyList<AbilityBonus> Abilities => abilities;

        public Benefits Build()
        {
            var stats = new System.Collections.Generic.List<Modifier>();
            var grants = new System.Collections.Generic.List<Grant>();
            foreach (StatBonus modifier in modifiers)
                if (modifier.stat != null) stats.Add(new Modifier(modifier.stat.Id, modifier.kind, modifier.value));
            foreach (AbilityBonus bonus in abilities)
                if (bonus.ability != null) grants.Add(new Grant(bonus.ability.Id, bonus.suggestedSlot));
            return new Benefits(stats.ToArray(), grants.ToArray());
        }
    }
}

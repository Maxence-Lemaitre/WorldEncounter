using System;
using System.Collections.Generic;

namespace WorldEncounter.Characters
{
    public sealed class CharacterState
    {
        public StatCollection Stats { get; } = new StatCollection();
        public AbilitySet Abilities { get; } = new AbilitySet();
        public Inventory Inventory { get; }
        public Equipment Equipment { get; }
        public SkillTreeState SkillTree { get; }
        private readonly Dictionary<string, ResourcePool> resources = new Dictionary<string, ResourcePool>();
        private readonly Dictionary<string, float> defaultBases = new Dictionary<string, float>();
        public IReadOnlyDictionary<string, ResourcePool> Resources => resources;
        public int Level { get; internal set; }

        internal CharacterState(CharacterDefinition definition, IReadOnlyDictionary<string, ItemDefinition> items,
            IReadOnlyDictionary<string, EquipmentRules> equipment, IReadOnlyDictionary<string, SkillNodeRules> nodes,
            int level, int points)
        {
            Level = Math.Max(1, level);
            foreach (StatDefinition stat in definition.Stats)
                if (stat != null && !string.IsNullOrEmpty(stat.Id) && !Stats.Contains(stat.Id))
                    Stats.Add(stat.Id, stat.DefaultValue, stat.Minimum, stat.Maximum);
            foreach (StatValue entry in definition.BaseValues)
                if (entry.stat != null) Stats.SetBase(entry.stat.Id, entry.value);
            foreach (string id in Stats.Ids) defaultBases.Add(id, Stats.BaseValue(id));
            foreach (StatDefinition resource in definition.Resources)
                if (resource != null && Stats.Contains(resource.Id) && !resources.ContainsKey(resource.Id))
                    resources.Add(resource.Id, new ResourcePool(Stats, resource.Id));

            Inventory = new Inventory(definition.InventoryCapacity, id => items.TryGetValue(id, out ItemDefinition item) ? item.StackLimit : 0);
            Equipment = new Equipment(Inventory,
                id => !string.IsNullOrEmpty(id) && equipment.TryGetValue(id, out EquipmentRules rules) ? rules : null,
                (category, slot) => definition.EquipmentConfiguration != null && definition.EquipmentConfiguration.Accepts(category, slot),
                MeetsRequirements, ApplyBenefits);
            SkillTree = new SkillTreeState(nodes, points, ApplyBenefits);
            ApplyBenefits(Array.Empty<string>(), new Dictionary<string, Benefits> { { "character/base", definition.StartingBenefits } });
        }

        public ResourcePool Resource(string id) =>
            !string.IsNullOrEmpty(id) && resources.TryGetValue(id, out ResourcePool resource) ? resource : null;

        public bool IsBaseModified(string id) => defaultBases.TryGetValue(id, out float value) && Stats.BaseValue(id) != value;

        private bool MeetsRequirements(EquipmentRules rules)
        {
            if (Level < rules.MinimumLevel) return false;
            foreach (Modifier requirement in rules.Requirements)
                if (!Stats.Contains(requirement.StatId) || Stats.Get(requirement.StatId) < requirement.Value) return false;
            return true;
        }

        private void ApplyBenefits(IReadOnlyList<string> removed, IReadOnlyDictionary<string, Benefits> added)
        {
            foreach (string source in removed) Stats.RemoveSource(source);
            foreach (KeyValuePair<string, Benefits> source in added)
                Stats.AddModifiers(source.Key, source.Value.Modifiers);
            Abilities.ReplaceSources(removed, added);

            // Clamp at each transaction, even if nobody reads a resource between equipment changes.
            foreach (ResourcePool resource in resources.Values) resource.Set(resource.Current);
        }
    }
}

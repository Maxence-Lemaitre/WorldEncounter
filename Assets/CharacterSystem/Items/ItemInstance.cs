using System;

namespace WorldEncounter.Characters
{
    public sealed class ItemInstance
    {
        public string DefinitionId { get; }
        public string InstanceId { get; }
        public int Quantity { get; }

        public ItemInstance(string definitionId, int quantity, string instanceId = null)
        {
            DefinitionId = definitionId;
            Quantity = quantity;
            InstanceId = string.IsNullOrWhiteSpace(instanceId) ? Guid.NewGuid().ToString("N") : instanceId;
        }

        public ItemInstance WithQuantity(int quantity) => new ItemInstance(DefinitionId, quantity, InstanceId);
    }

    public sealed class EquipmentRules
    {
        public SlotCategory Category { get; }
        public bool TwoHanded { get; }
        public bool Unique { get; }
        public int MinimumLevel { get; }
        public Modifier[] Requirements { get; }
        public Benefits Benefits { get; }

        public EquipmentRules(SlotCategory category, bool twoHanded, bool unique, int minimumLevel,
            Modifier[] requirements, Benefits benefits)
        {
            Category = category;
            TwoHanded = twoHanded;
            Unique = unique;
            MinimumLevel = minimumLevel;
            Requirements = requirements;
            Benefits = benefits;
        }
    }
}

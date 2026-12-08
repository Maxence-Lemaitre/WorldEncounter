using System;
using System.Collections.Generic;

namespace WorldEncounter.Characters
{
    public sealed class Equipment
    {
        private readonly Inventory inventory;
        private readonly Func<string, EquipmentRules> lookup;
        private readonly Func<SlotCategory, EquipmentSlot, bool> compatible;
        private readonly Func<EquipmentRules, bool> meetsRequirements;
        private readonly Action<IReadOnlyList<string>, IReadOnlyDictionary<string, Benefits>> publish;
        private ItemInstance[] equipped = new ItemInstance[6];

        public event Action EquipmentChanged;
        public ItemInstance this[EquipmentSlot slot] => Valid(slot) ? equipped[(int)slot] : null;
        private bool Valid(EquipmentSlot slot) => (int)slot >= 0 && (int)slot < equipped.Length;
        private static bool IsHand(EquipmentSlot slot) => slot == EquipmentSlot.MainHandLeft || slot == EquipmentSlot.MainHandRight;

        public Equipment(Inventory inventory, Func<string, EquipmentRules> lookup,
            Func<SlotCategory, EquipmentSlot, bool> compatible, Func<EquipmentRules, bool> meetsRequirements,
            Action<IReadOnlyList<string>, IReadOnlyDictionary<string, Benefits>> publish)
        {
            this.inventory = inventory;
            this.lookup = lookup;
            this.compatible = compatible;
            this.meetsRequirements = meetsRequirements;
            this.publish = publish;
        }

        public bool Accepts(string itemId, EquipmentSlot slot)
        {
            EquipmentRules rules = lookup(itemId);
            return Valid(slot) && rules != null && compatible(rules.Category, slot) &&
                (!rules.TwoHanded || (IsHand(slot) && compatible(rules.Category, EquipmentSlot.MainHandLeft) &&
                    compatible(rules.Category, EquipmentSlot.MainHandRight)));
        }

        public Result Equip(int inventorySlot, EquipmentSlot target)
        {
            if (!Valid(target)) return Result.Invalid;
            ItemInstance item = inventory[inventorySlot];
            if (item == null) return Result.Empty;

            EquipmentRules rules = lookup(item.DefinitionId);
            if (rules == null || item.Quantity != 1 || !Accepts(item.DefinitionId, target))
                return Result.Incompatible;
            if (!meetsRequirements(rules)) return Result.Requirements;

            ItemInstance[] next = (ItemInstance[])equipped.Clone();
            var displaced = new List<ItemInstance>();
            RemoveItem(next, target, displaced);
            if (rules.TwoHanded)
            {
                RemoveItem(next, EquipmentSlot.MainHandLeft, displaced);
                RemoveItem(next, EquipmentSlot.MainHandRight, displaced);
            }
            if (rules.Unique && Array.Exists(next, entry => entry?.DefinitionId == item.DefinitionId))
                return Result.Requirements;

            ItemInstance[] bag = inventory.Snapshot();
            bag[inventorySlot] = null;
            foreach (ItemInstance old in displaced)
                if (!inventory.TryInsert(bag, old)) return Result.Full;

            Place(next, item, target, rules);
            Apply(next, bag);
            return Result.Success;
        }

        public Result Unequip(EquipmentSlot slot)
        {
            if (!Valid(slot)) return Result.Invalid;
            if (this[slot] == null) return Result.Empty;
            ItemInstance[] next = (ItemInstance[])equipped.Clone();
            ItemInstance[] bag = inventory.Snapshot();
            if (!inventory.TryInsert(bag, this[slot])) return Result.Full;

            RemoveItem(next, slot, null);
            Apply(next, bag);
            return Result.Success;
        }

        public bool Restore(EquipmentSlot slot, ItemInstance item)
        {
            if (item == null || item.Quantity != 1 || !Accepts(item.DefinitionId, slot) || this[slot] != null)
                return false;

            EquipmentRules rules = lookup(item.DefinitionId);
            if (rules.Unique && Array.Exists(equipped, entry => entry?.DefinitionId == item.DefinitionId))
                return false;
            if (rules.TwoHanded && (this[EquipmentSlot.MainHandLeft] != null || this[EquipmentSlot.MainHandRight] != null))
                return false;

            ItemInstance[] next = (ItemInstance[])equipped.Clone();
            Place(next, item, slot, rules);
            Apply(next, null);
            return true;
        }

        private static void Place(ItemInstance[] slots, ItemInstance item, EquipmentSlot slot, EquipmentRules rules)
        {
            slots[(int)slot] = item;
            if (!rules.TwoHanded) return;
            slots[(int)EquipmentSlot.MainHandLeft] = item;
            slots[(int)EquipmentSlot.MainHandRight] = item;
        }

        private static void RemoveItem(ItemInstance[] slots, EquipmentSlot slot, List<ItemInstance> displaced)
        {
            ItemInstance item = slots[(int)slot];
            if (item == null) return;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i]?.InstanceId == item.InstanceId) slots[i] = null;
            displaced?.Add(item);
        }

        private void Apply(ItemInstance[] next, ItemInstance[] bag)
        {
            var removed = new List<string>();
            var added = new Dictionary<string, Benefits>();
            foreach (ItemInstance item in equipped)
                if (item != null && !Array.Exists(next, entry => entry?.InstanceId == item.InstanceId))
                {
                    string source = "equip/" + item.InstanceId;
                    if (!removed.Contains(source)) removed.Add(source);
                }

            foreach (ItemInstance item in next)
                if (item != null && !Array.Exists(equipped, entry => entry?.InstanceId == item.InstanceId))
                    added.TryAdd("equip/" + item.InstanceId, lookup(item.DefinitionId).Benefits);

            if (bag != null) inventory.Commit(bag, false);
            equipped = next;
            publish(removed, added);
            if (bag != null) inventory.NotifyChanged();
            EquipmentChanged?.Invoke();
        }
    }
}

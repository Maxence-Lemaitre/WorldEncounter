using System;
using System.Collections.Generic;

namespace WorldEncounter.Characters
{
    public sealed class Inventory
    {
        private ItemInstance[] slots;
        private readonly Func<string, int> stackLimit;
        public int Capacity => slots.Length;
        public ItemInstance this[int index] => IsSlot(index) ? slots[index] : null;
        public event Action Changed;
        public event Action<string, int> Added;
        public event Action<string, int> Removed;
        public event Action<int, int> Moved;

        public Inventory(int capacity, Func<string, int> stackLimit)
        {
            slots = new ItemInstance[Math.Max(0, capacity)];
            this.stackLimit = stackLimit;
        }

        private bool IsSlot(int index) => index >= 0 && index < Capacity;
        public ItemInstance[] Snapshot() => (ItemInstance[])slots.Clone();

        public bool TryInsert(ItemInstance[] draft, ItemInstance item)
        {
            if (item == null || item.Quantity < 1 || string.IsNullOrEmpty(item.DefinitionId)) return false;
            int limit = stackLimit(item.DefinitionId);
            if (limit < 1) return false;

            int remaining = item.Quantity;
            long room = 0;
            foreach (ItemInstance entry in draft)
            {
                if (entry == null) room += limit;
                else if (entry.DefinitionId == item.DefinitionId) room += Math.Max(0, limit - entry.Quantity);
            }
            if (room < remaining) return false;

            if (limit > 1)
                for (int i = 0; i < draft.Length && remaining > 0; i++)
                {
                    ItemInstance entry = draft[i];
                    if (entry == null || entry.DefinitionId != item.DefinitionId || entry.Quantity >= limit) continue;
                    int moved = Math.Min(remaining, limit - entry.Quantity);
                    draft[i] = entry.WithQuantity(entry.Quantity + moved);
                    remaining -= moved;
                }

            bool first = true;
            for (int i = 0; i < draft.Length && remaining > 0; i++)
            {
                if (draft[i] != null) continue;
                int moved = Math.Min(remaining, limit);
                draft[i] = new ItemInstance(item.DefinitionId, moved, first ? item.InstanceId : null);
                first = false;
                remaining -= moved;
            }
            return true;
        }

        public void Commit(ItemInstance[] draft, bool notify = true)
        {
            if (draft.Length != Capacity) throw new ArgumentException("Unexpected inventory capacity.", nameof(draft));
            slots = (ItemInstance[])draft.Clone();
            if (notify) NotifyChanged();
        }

        public void NotifyChanged() => Changed?.Invoke();

        public Result Add(string definitionId, int quantity)
        {
            if (quantity <= 0 || string.IsNullOrEmpty(definitionId) || stackLimit(definitionId) <= 0)
                return Result.Invalid;
            ItemInstance[] draft = Snapshot();
            if (!TryInsert(draft, new ItemInstance(definitionId, quantity))) return Result.Full;
            Commit(draft, false);
            Added?.Invoke(definitionId, quantity);
            NotifyChanged();
            return Result.Success;
        }

        public Result Remove(int index, int quantity)
        {
            ItemInstance entry = this[index];
            if (entry == null) return Result.Empty;
            if (quantity < 1 || quantity > entry.Quantity) return Result.Invalid;
            slots[index] = quantity == entry.Quantity ? null : entry.WithQuantity(entry.Quantity - quantity);
            Removed?.Invoke(entry.DefinitionId, quantity);
            NotifyChanged();
            return Result.Success;
        }

        public Result Move(int from, int to)
        {
            if (!IsSlot(from) || !IsSlot(to) || from == to) return Result.Invalid;
            ItemInstance source = slots[from];
            if (source == null) return Result.Empty;
            ItemInstance destination = slots[to];
            int limit = stackLimit(source.DefinitionId);
            if (destination != null && source.DefinitionId == destination.DefinitionId && limit > 1)
            {
                int moved = Math.Min(source.Quantity, limit - destination.Quantity);
                if (moved <= 0) return Result.Full;
                slots[to] = destination.WithQuantity(destination.Quantity + moved);
                slots[from] = moved == source.Quantity ? null : source.WithQuantity(source.Quantity - moved);
            }
            else
            {
                slots[to] = source;
                slots[from] = destination;
            }
            Moved?.Invoke(from, to);
            NotifyChanged();
            return Result.Success;
        }
    }
}

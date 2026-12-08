using System;
using System.Collections.Generic;

namespace WorldEncounter.Characters
{
    public sealed class StatCollection
    {
        private sealed class Entry
        {
            public float Base, Minimum, Maximum, Value;
            public bool Dirty;
            public readonly Dictionary<string, List<Modifier>> Sources = new Dictionary<string, List<Modifier>>();
        }

        private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        public event Action<string, float, float> StatChanged;
        public IEnumerable<string> Ids => entries.Keys;
        public bool Contains(string id) => !string.IsNullOrEmpty(id) && entries.ContainsKey(id);
        public float BaseValue(string id) => Contains(id) ? entries[id].Base : 0f;

        public void Add(string id, float value, float minimum, float maximum)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("A stat needs an ID.", nameof(id));
            maximum = Math.Max(minimum, maximum);
            entries.Add(id, new Entry
            {
                Base = value, Minimum = minimum, Maximum = maximum,
                Value = Math.Max(minimum, Math.Min(maximum, value))
            });
        }

        public bool SetBase(string id, float value)
        {
            if (!Contains(id) || float.IsNaN(value) || float.IsInfinity(value)) return false;
            entries[id].Base = value;
            entries[id].Dirty = true;
            return true;
        }

        public void AddModifiers(string source, IReadOnlyList<Modifier> modifiers)
        {
            foreach (Modifier modifier in modifiers)
            {
                if (!Contains(modifier.StatId) || float.IsNaN(modifier.Value) || float.IsInfinity(modifier.Value)) continue;
                Entry entry = entries[modifier.StatId];
                if (!entry.Sources.TryGetValue(source, out List<Modifier> list))
                {
                    list = new List<Modifier>();
                    entry.Sources.Add(source, list);
                }
                list.Add(modifier);
                entry.Dirty = true;
            }
        }

        public void RemoveSource(string source)
        {
            foreach (Entry entry in entries.Values)
                if (entry.Sources.Remove(source)) entry.Dirty = true;
        }

        public float Get(string id)
        {
            if (!Contains(id)) return 0f;
            Entry entry = entries[id];
            if (!entry.Dirty) return entry.Value;

            double flat = 0, percent = 0, multiplier = 1;
            foreach (List<Modifier> source in entry.Sources.Values)
                foreach (Modifier modifier in source)
                    switch (modifier.Kind)
                    {
                        case ModifierKind.Flat: flat += modifier.Value; break;
                        case ModifierKind.AdditivePercent: percent += modifier.Value; break;
                        case ModifierKind.Multiplier: multiplier *= modifier.Value; break;
                    }

            float oldValue = entry.Value;
            double calculated = (entry.Base + flat) * (1 + percent) * multiplier;
            entry.Value = double.IsNaN(calculated)
                ? Math.Max(entry.Minimum, Math.Min(entry.Maximum, entry.Base))
                : (float)Math.Max(entry.Minimum, Math.Min(entry.Maximum, calculated));
            entry.Dirty = false;
            if (entry.Value != oldValue) StatChanged?.Invoke(id, oldValue, entry.Value);
            return entry.Value;
        }
    }

    public sealed class ResourcePool
    {
        private readonly StatCollection stats;
        public string MaximumId { get; }
        private float current;

        public float Maximum => Math.Max(0f, stats.Get(MaximumId));
        public float Current
        {
            get
            {
                current = Math.Min(current, Maximum);
                return current;
            }
        }

        public ResourcePool(StatCollection stats, string maximumId)
        {
            this.stats = stats;
            MaximumId = maximumId;
            stats.StatChanged += OnMaximumChanged;
            Fill();
        }

        private void OnMaximumChanged(string id, float oldValue, float newValue)
        {
            if (id == MaximumId) current = Math.Min(current, Math.Max(0f, newValue));
        }

        public void Fill() => current = Maximum;
        public void Set(float value)
        {
            if (!float.IsNaN(value)) current = Math.Max(0f, Math.Min(Maximum, value));
        }
        public bool CanSpend(float value) => value >= 0f && Current >= value;
        public bool Spend(float value)
        {
            if (!CanSpend(value)) return false;
            current -= value;
            return true;
        }
    }
}

using System;
using System.Collections.Generic;

namespace WorldEncounter.Characters
{
    public sealed class AbilityRuntime
    {
        public float ReadyAt { get; private set; }
        public float Remaining(float now) => Math.Max(0f, ReadyAt - now);
        public void StartCooldown(float now, float duration) => ReadyAt = now + Math.Max(0f, duration);
    }

    public sealed class AbilitySet
    {
        private sealed class Entry
        {
            public readonly AbilityRuntime Runtime = new AbilityRuntime();
            public readonly Dictionary<string, int> Sources = new Dictionary<string, int>();
        }

        private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        public event Action<string> AbilityGranted;
        public event Action<string> AbilityRevoked;

        public IEnumerable<string> Available
        {
            get
            {
                foreach (KeyValuePair<string, Entry> pair in entries)
                    if (pair.Value.Sources.Count > 0) yield return pair.Key;
            }
        }

        public bool Has(string id) => Runtime(id) != null;

        public IEnumerable<KeyValuePair<string, float>> Cooldowns(float now)
        {
            foreach (KeyValuePair<string, Entry> pair in entries)
            {
                float remaining = pair.Value.Runtime.Remaining(now);
                if (remaining > 0f) yield return new KeyValuePair<string, float>(pair.Key, remaining);
            }
        }

        public void RestoreCooldown(string id, float now, float remaining)
        {
            if (!entries.TryGetValue(id, out Entry entry))
            {
                entry = new Entry();
                entries.Add(id, entry);
            }
            entry.Runtime.StartCooldown(now, remaining);
        }

        public AbilityRuntime Runtime(string id)
        {
            return !string.IsNullOrEmpty(id) && entries.TryGetValue(id, out Entry entry) && entry.Sources.Count > 0
                ? entry.Runtime : null;
        }

        public int SuggestedSlot(string id)
        {
            int best = 0;
            if (!entries.TryGetValue(id, out Entry entry)) return best;
            foreach (int candidate in entry.Sources.Values)
                if (candidate > 0 && (best == 0 || candidate < best)) best = candidate;
            return best;
        }

        public void ReplaceSources(IReadOnlyList<string> removed, IReadOnlyDictionary<string, Benefits> added)
        {
            var changed = new Dictionary<string, bool>();
            foreach (KeyValuePair<string, Entry> pair in entries)
                foreach (string source in removed)
                    if (pair.Value.Sources.Remove(source)) changed.TryAdd(pair.Key, true);

            foreach (KeyValuePair<string, Benefits> source in added)
                foreach (Grant grant in source.Value.Grants)
                {
                    if (string.IsNullOrWhiteSpace(grant.AbilityId)) continue;
                    if (!entries.TryGetValue(grant.AbilityId, out Entry entry))
                    {
                        entry = new Entry();
                        entries.Add(grant.AbilityId, entry);
                    }
                    changed.TryAdd(grant.AbilityId, entry.Sources.Count > 0);
                    if (!entry.Sources.TryGetValue(source.Key, out int slot) ||
                        slot == 0 || (grant.SuggestedSlot > 0 && grant.SuggestedSlot < slot))
                        entry.Sources[source.Key] = grant.SuggestedSlot;
                }

            foreach (KeyValuePair<string, bool> pair in changed)
            {
                bool hasAbility = Has(pair.Key);
                if (hasAbility && !pair.Value) AbilityGranted?.Invoke(pair.Key);
                if (!hasAbility && pair.Value) AbilityRevoked?.Invoke(pair.Key);
            }
        }
    }
}

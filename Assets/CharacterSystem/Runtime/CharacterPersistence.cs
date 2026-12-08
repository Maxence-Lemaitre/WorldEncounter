using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace WorldEncounter.Characters
{
    internal static class CharacterPersistence
    {
        public static Result Save(Character character, string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return Result.Invalid;
            string temporary = null;
            try
            {
                string fullPath = Path.GetFullPath(path);
                Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
                temporary = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllText(temporary, JsonUtility.ToJson(Capture(character), true));
                if (File.Exists(fullPath)) File.Replace(temporary, fullPath, null);
                else File.Move(temporary, fullPath);
                temporary = null;
                return Result.Success;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Debug.LogWarning("Écriture de la sauvegarde impossible : " + exception.Message, character);
                return Result.FileError;
            }
            finally
            {
                if (temporary != null)
                {
                    try { File.Delete(temporary); }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        Debug.LogWarning("Fichier temporaire non supprimé : " + exception.Message, character);
                    }
                }
            }
        }

        public static Result Load(Character character, string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return Result.Invalid;
            string json;
            try { json = File.ReadAllText(path); }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                return Result.FileMissing;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Debug.LogWarning("Lecture de la sauvegarde impossible : " + exception.Message, character);
                return Result.FileError;
            }

            CharacterSave data;
            try { data = JsonUtility.FromJson<CharacterSave>(json); }
            catch (ArgumentException) { return Result.InvalidSave; }
            if (data == null || data.profileId != character.Definition.Id || !data.Upgrade() ||
                data.level < 1 || data.skillPoints < 0 || data.inventory == null || data.equipment == null || data.ranks == null)
                return Result.InvalidSave;

            CharacterState restored = character.CreateState(data.level, data.skillPoints);
            foreach (ValueSave stat in data.baseStats ?? Array.Empty<ValueSave>())
                if (stat != null && !restored.Stats.SetBase(stat.id, stat.value))
                    Warn(character, "stat", stat.id);

            RestoreItems(character, restored, data);
            RestoreRanks(character, restored, data.ranks);

            foreach (ResourcePool resource in restored.Resources.Values) resource.Fill();
            foreach (ValueSave resource in data.resources ?? Array.Empty<ValueSave>())
                if (resource != null && Finite(resource.value))
                    restored.Resource(resource.id)?.Set(resource.value);

            foreach (ValueSave cooldown in data.cooldowns ?? Array.Empty<ValueSave>())
                if (cooldown != null && character.Ability(cooldown.id) != null && Finite(cooldown.value))
                    restored.Abilities.RestoreCooldown(cooldown.id, Time.time, cooldown.value);

            character.ReplaceState(restored);
            return Result.Success;
        }

        private static CharacterSave Capture(Character character)
        {
            CharacterState state = character.State;
            var bag = new List<ItemSave>();
            var gear = new List<ItemSave>();
            var ranks = new List<RankSave>();
            var statValues = new List<ValueSave>();
            var resources = new List<ValueSave>();
            var cooldowns = new List<ValueSave>();
            var seen = new HashSet<string>();

            for (int i = 0; i < state.Inventory.Capacity; i++)
                if (state.Inventory[i] is ItemInstance item) bag.Add(ItemSave.Capture(i, item));
            foreach (EquipmentSlot slot in Enum.GetValues(typeof(EquipmentSlot)))
                if (state.Equipment[slot] is ItemInstance item && seen.Add(item.InstanceId))
                    gear.Add(ItemSave.Capture((int)slot, item));

            seen.Clear();
            foreach (SkillTreeDefinition tree in character.Definition.Trees)
                if (tree != null)
                    foreach (SkillNodeDefinition node in tree.Nodes)
                    {
                        if (node == null || !seen.Add(node.Id)) continue;
                        int rank = state.SkillTree.Rank(node.Id);
                        if (rank > 0)
                            ranks.Add(new RankSave { nodeId = node.Id, rank = rank, pointsSpent = (int)Math.Min(int.MaxValue, (long)node.Cost * rank) });
                    }

            foreach (string id in state.Stats.Ids)
                if (state.IsBaseModified(id)) statValues.Add(new ValueSave { id = id, value = state.Stats.BaseValue(id) });
            foreach (KeyValuePair<string, ResourcePool> entry in state.Resources)
                resources.Add(new ValueSave { id = entry.Key, value = entry.Value.Current });
            foreach (KeyValuePair<string, float> entry in state.Abilities.Cooldowns(Time.time))
                cooldowns.Add(new ValueSave { id = entry.Key, value = entry.Value });

            return new CharacterSave
            {
                version = CharacterSave.CurrentVersion, profileId = character.Definition.Id, level = state.Level,
                skillPoints = state.SkillTree.Points, inventory = bag.ToArray(), equipment = gear.ToArray(),
                ranks = ranks.ToArray(), baseStats = statValues.ToArray(), resources = resources.ToArray(), cooldowns = cooldowns.ToArray()
            };
        }

        private static void RestoreItems(Character character, CharacterState state, CharacterSave data)
        {
            var seen = new HashSet<string>();
            var displaced = new List<ItemInstance>();
            ItemInstance[] bag = state.Inventory.Snapshot();
            foreach (ItemSave entry in data.inventory)
            {
                ItemInstance item = ReadItem(character, entry, seen);
                if (item == null) continue;
                if (entry.slot >= 0 && entry.slot < bag.Length && bag[entry.slot] == null &&
                    item.Quantity <= character.Item(item.DefinitionId).StackLimit)
                    bag[entry.slot] = item;
                else displaced.Add(item);
            }

            state.Inventory.Commit(bag, false);
            foreach (ItemSave entry in data.equipment)
            {
                ItemInstance item = ReadItem(character, entry, seen);
                if (item != null && !state.Equipment.Restore((EquipmentSlot)entry.slot, item))
                    displaced.Add(item);
            }

            foreach (ItemInstance item in displaced)
                if (!state.Inventory.TryInsert(bag, item)) Warn(character, "objet sans emplacement", item.DefinitionId);

            state.Inventory.Commit(bag, false);
        }

        private static ItemInstance ReadItem(Character character, ItemSave entry, HashSet<string> seen)
        {
            if (entry == null || entry.quantity < 1) return null;
            if (character.Item(entry.definitionId) == null)
            {
                Warn(character, "objet", entry.definitionId);
                return null;
            }

            var item = new ItemInstance(entry.definitionId, entry.quantity, entry.instanceId);
            if (seen.Add(item.InstanceId)) return item;
            Warn(character, "instance en double", item.InstanceId);
            return null;
        }

        private static void RestoreRanks(Character character, CharacterState state, IEnumerable<RankSave> saved)
        {
            var pending = new Dictionary<string, RankSave>();
            foreach (RankSave entry in saved)
                if (entry != null && !string.IsNullOrWhiteSpace(entry.nodeId) && entry.rank > 0)
                    pending.TryAdd(entry.nodeId, entry);

            bool progress;
            do
            {
                progress = false;
                foreach (RankSave entry in pending.Values)
                    while (state.SkillTree.Rank(entry.nodeId) < entry.rank && state.SkillTree.RestoreRank(entry.nodeId))
                        progress = true;
            } while (progress);

            foreach (RankSave entry in pending.Values)
            {
                int missing = entry.rank - state.SkillTree.Rank(entry.nodeId);
                if (missing <= 0) continue;
                state.SkillTree.AddPoints(missing * (Math.Max(0, entry.pointsSpent) / entry.rank));
                Warn(character, "rang devenu indisponible", entry.nodeId);
            }
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static void Warn(Character character, string category, string id) =>
            Debug.LogWarning("Sauvegarde : " + category + " introuvable ou invalide (" + id + ").", character);
    }
}

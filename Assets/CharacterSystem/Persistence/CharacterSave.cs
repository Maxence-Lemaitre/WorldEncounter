using System;

namespace WorldEncounter.Characters
{
    [Serializable]
    public sealed class CharacterSave
    {
        public const int CurrentVersion = 1;

        public int version;
        public string profileId;
        public int level;
        public int skillPoints;
        public ItemSave[] inventory;
        public ItemSave[] equipment;
        public RankSave[] ranks;
        public ValueSave[] baseStats;
        public ValueSave[] resources;
        public ValueSave[] cooldowns;

        public bool Upgrade()
        {
            if (version < 0 || version > CurrentVersion) return false;
            if (version == 0)
            {
                if (level <= 0) level = 1;
                if (inventory != null)
                    for (int i = 0; i < inventory.Length; i++)
                        if (inventory[i] != null) inventory[i].slot = i;
                version = 1;
            }
            return true;
        }
    }

    [Serializable]
    public sealed class ItemSave
    {
        public int slot;
        public string definitionId;
        public string instanceId;
        public int quantity;

        public static ItemSave Capture(int slot, ItemInstance item)
        {
            return new ItemSave { slot = slot, definitionId = item.DefinitionId, instanceId = item.InstanceId, quantity = item.Quantity };
        }
    }

    [Serializable]
    public sealed class RankSave
    {
        public string nodeId;
        public int rank;
        public int pointsSpent;
    }

    [Serializable]
    public sealed class ValueSave
    {
        public string id;
        public float value;
    }
}

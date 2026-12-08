using System;
using System.Collections.Generic;
using UnityEngine;

namespace WorldEncounter.Characters
{
    [Serializable]
    public struct ItemStack
    {
        public ItemDefinition item;
        [Min(1)] public int quantity;
    }

    [Serializable]
    public struct StartingEquipment
    {
        public EquipmentDefinition item;
        public EquipmentSlot slot;
    }

    [CreateAssetMenu(menuName = "WorldEncounter/Personnage/Profil")]
    public sealed class CharacterDefinition : Definition
    {
        [SerializeField] private StatDefinition[] stats = Array.Empty<StatDefinition>();
        [SerializeField] private StatValue[] baseValues = Array.Empty<StatValue>();
        [SerializeField] private StatDefinition[] resources = Array.Empty<StatDefinition>();
        [SerializeField] private ItemDefinition[] items = Array.Empty<ItemDefinition>();
        [SerializeField] private AbilityDefinition[] abilities = Array.Empty<AbilityDefinition>();
        [SerializeField] private SkillTreeDefinition[] trees = Array.Empty<SkillTreeDefinition>();
        [SerializeField] private EquipmentConfiguration equipmentConfiguration;
        [Min(0), SerializeField] private int inventoryCapacity = 12;
        [Min(0), SerializeField] private int startingSkillPoints;
        [SerializeField] private AnimationCurve pointsPerLevel = AnimationCurve.Linear(1f, 1f, 50f, 1f);
        [SerializeField] private ItemStack[] startingInventory = Array.Empty<ItemStack>();
        [SerializeField] private StartingEquipment[] startingEquipment = Array.Empty<StartingEquipment>();
        [SerializeField] private BenefitData startingBenefits = new BenefitData();

        public IReadOnlyList<StatDefinition> Stats => stats;
        public IReadOnlyList<StatValue> BaseValues => baseValues;
        public IReadOnlyList<StatDefinition> Resources => resources;
        public IReadOnlyList<ItemDefinition> Items => items;
        public IReadOnlyList<AbilityDefinition> Abilities => abilities;
        public IReadOnlyList<SkillTreeDefinition> Trees => trees;
        public EquipmentConfiguration EquipmentConfiguration => equipmentConfiguration;
        public int InventoryCapacity => inventoryCapacity;
        public int StartingSkillPoints => startingSkillPoints;
        public IReadOnlyList<ItemStack> StartingInventory => startingInventory;
        public IReadOnlyList<StartingEquipment> InitialEquipment => startingEquipment;
        public Benefits StartingBenefits => startingBenefits.Build();
        public IReadOnlyList<AbilityBonus> StartingAbilities => startingBenefits.Abilities;

        public int PointsForLevel(int level) => Mathf.Max(0, Mathf.RoundToInt(pointsPerLevel.Evaluate(level)));
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace WorldEncounter.Characters
{
    [DisallowMultipleComponent]
    public sealed class Character : MonoBehaviour
    {
        [SerializeField] private CharacterDefinition definition;
        private readonly Dictionary<string, ItemDefinition> items = new Dictionary<string, ItemDefinition>();
        private readonly Dictionary<string, AbilityDefinition> abilities = new Dictionary<string, AbilityDefinition>();
        private readonly Dictionary<string, EquipmentRules> equipmentRules = new Dictionary<string, EquipmentRules>();
        private readonly Dictionary<string, SkillNodeRules> nodeRules = new Dictionary<string, SkillNodeRules>();

        public CharacterDefinition Definition => definition;
        public CharacterState State { get; private set; }
        public AbilityCaster Caster { get; private set; }
        public event Action StateReplaced;

        private void Awake()
        {
            Caster = GetComponent<AbilityCaster>();
            if (definition != null && State == null) Initialize(definition);
        }

        public void Initialize(CharacterDefinition profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));

            definition = profile;
            Caster = GetComponent<AbilityCaster>();
            items.Clear();
            abilities.Clear();
            equipmentRules.Clear();
            nodeRules.Clear();

            foreach (AbilityDefinition ability in profile.Abilities) Register(abilities, ability);
            RegisterGrants(profile.StartingAbilities);
            foreach (ItemDefinition item in profile.Items) RegisterItem(item);
            foreach (ItemStack stack in profile.StartingInventory) RegisterItem(stack.item);
            foreach (StartingEquipment entry in profile.InitialEquipment) RegisterItem(entry.item);
            foreach (SkillTreeDefinition tree in profile.Trees)
                if (tree != null)
                    foreach (SkillNodeDefinition node in tree.Nodes)
                    {
                        if (node == null) continue;
                        if (string.IsNullOrWhiteSpace(node.Id) || !nodeRules.TryAdd(node.Id, node.Build()))
                        {
                            Debug.LogWarning("ID de nœud vide ou dupliqué : " + node.name, node);
                            continue;
                        }
                        foreach (BenefitData rank in node.RankBenefits)
                            if (rank != null) RegisterGrants(rank.Abilities);
                    }

            ResetState();
        }

        private void RegisterItem(ItemDefinition item)
        {
            if (!Register(items, item) || item is not EquipmentDefinition equipment) return;
            equipmentRules.Add(equipment.Id, equipment.Build());
            RegisterGrants(equipment.GrantedAbilities);
        }

        private void RegisterGrants(IReadOnlyList<AbilityBonus> grants)
        {
            foreach (AbilityBonus grant in grants) Register(abilities, grant.ability);
        }

        private bool Register<T>(Dictionary<string, T> catalog, T asset) where T : Definition
        {
            if (asset == null) return false;
            if (!string.IsNullOrWhiteSpace(asset.Id) && catalog.TryAdd(asset.Id, asset)) return true;
            if (string.IsNullOrWhiteSpace(asset.Id) || catalog[asset.Id] != asset)
                Debug.LogWarning("ID de définition vide ou dupliqué : " + asset.name, asset);
            return false;
        }

        public void ResetState()
        {
            CharacterState state = CreateState(1, definition.StartingSkillPoints);
            foreach (StartingEquipment entry in definition.InitialEquipment)
                if (entry.item != null && !state.Equipment.Restore(entry.slot, new ItemInstance(entry.item.Id, 1)))
                    Debug.LogWarning("Équipement initial incompatible : " + entry.item.DisplayName, this);

            foreach (ItemStack stack in definition.StartingInventory)
                if (stack.item != null && state.Inventory.Add(stack.item.Id, stack.quantity) != Result.Success)
                    Debug.LogWarning("Objet initial refusé : " + stack.item.DisplayName, this);

            foreach (ResourcePool resource in state.Resources.Values) resource.Fill();
            ReplaceState(state);
        }

        internal CharacterState CreateState(int level, int points) =>
            new CharacterState(definition, items, equipmentRules, nodeRules, level, points);

        internal void ReplaceState(CharacterState state)
        {
            Caster?.CancelAction();
            State = state;
            StateReplaced?.Invoke();
        }

        public ItemDefinition Item(string id) => !string.IsNullOrEmpty(id) && items.TryGetValue(id, out ItemDefinition item) ? item : null;
        public AbilityDefinition Ability(string id) => !string.IsNullOrEmpty(id) && abilities.TryGetValue(id, out AbilityDefinition ability) ? ability : null;

        public Result Equip(int index, EquipmentSlot slot) =>
            Caster != null && Caster.IsBusy ? Result.Busy : State.Equipment.Equip(index, slot);

        public Result Unequip(EquipmentSlot slot) =>
            Caster != null && Caster.IsBusy ? Result.Busy : State.Equipment.Unequip(slot);

        public Result MoveItem(int from, int to) => State.Inventory.Move(from, to);
        public Result Unlock(string id) => State.SkillTree.Unlock(id);
        public Result RefundRank(string id) => State.SkillTree.RefundRank(id);
        public void RefundAll() => State.SkillTree.RefundAll();

        public void LevelUp()
        {
            if (State.Level == int.MaxValue) return;
            State.Level++;
            State.SkillTree.AddPoints(definition.PointsForLevel(State.Level));
        }

        public Result TryCast(string id, CastTarget target) => Caster == null ? Result.Invalid : Caster.TryCast(id, target);
        public Result Save(string path) => CharacterPersistence.Save(this, path);
        public Result Load(string path) => CharacterPersistence.Load(this, path);
    }
}

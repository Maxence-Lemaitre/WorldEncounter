using System;
using System.Collections.Generic;
using UnityEngine;

namespace WorldEncounter.Characters
{
    [CreateAssetMenu(menuName = "WorldEncounter/Personnage/Équipement")]
    public sealed class EquipmentDefinition : ItemDefinition
    {
        [SerializeField] private SlotCategory category;
        [SerializeField] private bool twoHanded;
        [SerializeField] private bool unique;
        [Min(1), SerializeField] private int minimumLevel = 1;
        [SerializeField] private StatValue[] requirements = Array.Empty<StatValue>();
        [SerializeField] private BenefitData benefits = new BenefitData();

        public override int StackLimit => 1;
        public System.Collections.Generic.IReadOnlyList<AbilityBonus> GrantedAbilities => benefits.Abilities;

        public EquipmentRules Build()
        {
            var limits = new List<Modifier>();
            foreach (StatValue requirement in requirements)
                if (requirement.stat != null)
                    limits.Add(new Modifier(requirement.stat.Id, ModifierKind.Flat, requirement.value));
            return new EquipmentRules(category, twoHanded, unique, Mathf.Max(1, minimumLevel), limits.ToArray(), benefits.Build());
        }
    }
}

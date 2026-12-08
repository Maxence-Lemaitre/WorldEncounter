using System;
using System.Collections.Generic;
using UnityEngine;

namespace WorldEncounter.Characters
{
    [CreateAssetMenu(menuName = "WorldEncounter/Personnage/Compétence")]
    public sealed class AbilityDefinition : Definition
    {
        [SerializeField] private Sprite icon;
        [Min(0), SerializeField] private float cooldown;
        [SerializeField] private StatDefinition costResource;
        [Min(0), SerializeField] private float cost;
        [SerializeField] private TargetKind targetKind;
        [Min(0), SerializeField] private float range;
        [SerializeField] private AbilityEffect[] effects = Array.Empty<AbilityEffect>();

        public Sprite Icon => icon;
        public float Cooldown => Mathf.Max(0f, cooldown);
        public string CostResourceId => costResource == null ? null : costResource.Id;
        public float Cost => Mathf.Max(0f, cost);
        public TargetKind TargetKind => targetKind;
        public float Range => Mathf.Max(0f, range);
        public IReadOnlyList<AbilityEffect> Effects => effects;
    }
}

using System;
using UnityEngine;

namespace WorldEncounter.Characters
{
    [Serializable]
    public struct SkillRequirement
    {
        public SkillNodeDefinition node;
        [Min(1)] public int rank;
    }

    [CreateAssetMenu(menuName = "WorldEncounter/Personnage/Nœud de compétences")]
    public sealed class SkillNodeDefinition : Definition
    {
        [SerializeField] private Vector2 position;
        [Min(1), SerializeField] private int cost = 1;
        [SerializeField] private bool anyPrerequisite;
        [SerializeField] private SkillRequirement[] prerequisites = Array.Empty<SkillRequirement>();
        [SerializeField] private BenefitData[] ranks = Array.Empty<BenefitData>();

        public Vector2 Position => position;
        public int Cost => Mathf.Max(1, cost);
        public int MaxRank => ranks.Length;
        public bool AnyPrerequisite => anyPrerequisite;
        public System.Collections.Generic.IReadOnlyList<SkillRequirement> Prerequisites => prerequisites;
        public System.Collections.Generic.IReadOnlyList<BenefitData> RankBenefits => ranks;

        public SkillNodeRules Build()
        {
            return new SkillNodeRules(Id, Cost, Array.ConvertAll(prerequisites, x =>
                new Prerequisite(x.node == null ? null : x.node.Id, x.rank)), anyPrerequisite,
                Array.ConvertAll(ranks, x => x == null ? Benefits.Empty : x.Build()));
        }
    }
}

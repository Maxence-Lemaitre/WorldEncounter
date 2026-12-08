using System;
using System.Collections.Generic;
using UnityEngine;

namespace WorldEncounter.Characters
{
    [CreateAssetMenu(menuName = "WorldEncounter/Personnage/Arbre de compétences")]
    public sealed class SkillTreeDefinition : Definition
    {
        [SerializeField] private SkillNodeDefinition[] nodes = Array.Empty<SkillNodeDefinition>();
        public IReadOnlyList<SkillNodeDefinition> Nodes => nodes;
    }
}

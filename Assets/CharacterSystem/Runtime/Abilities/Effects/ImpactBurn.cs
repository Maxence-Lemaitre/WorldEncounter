using UnityEngine;

namespace WorldEncounter.Characters
{
    [CreateAssetMenu(menuName = "WorldEncounter/Effets/Impact avec brûlure")]
    public sealed class ImpactBurn : ProjectileImpact
    {
        [Min(0), SerializeField] private float damagePerSecond = 6f;
        [Min(0), SerializeField] private float duration = 3f;
        public override void Apply(CombatBody target) => target.AddBurn(damagePerSecond, duration);
    }
}

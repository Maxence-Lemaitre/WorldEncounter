using UnityEngine;

namespace WorldEncounter.Characters
{
    [CreateAssetMenu(menuName = "WorldEncounter/Effets/Impact avec dégâts")]
    public sealed class ImpactDamage : ProjectileImpact
    {
        [Min(0), SerializeField] private float damage = 26f;
        public override void Apply(CombatBody target) => target.Damage(damage);
    }
}

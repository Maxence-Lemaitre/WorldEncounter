using UnityEngine;

namespace WorldEncounter.Characters
{
    [CreateAssetMenu(menuName = "WorldEncounter/Effets/Bouclier")]
    public sealed class BarrierEffect : AbilityEffect
    {
        [Min(0.01f), SerializeField] private float amount = 30f;
        [Min(0.01f), SerializeField] private float duration = 6f;
        public override bool CanApply(in CastContext context) => context.Caster.Body != null && amount > 0f && duration > 0f;
        public override void Apply(in CastContext context) => context.Caster.Body.AddBarrier(amount, duration);
    }
}

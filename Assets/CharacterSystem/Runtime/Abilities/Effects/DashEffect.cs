using UnityEngine;

namespace WorldEncounter.Characters
{
    [CreateAssetMenu(menuName = "WorldEncounter/Effets/Déplacement impulsif")]
    public sealed class DashEffect : AbilityEffect
    {
        [Min(0.01f), SerializeField] private float distance = 6f;
        [Min(0.01f), SerializeField] private float duration = 0.28f;

        public override bool CanApply(in CastContext context) =>
            context.Caster.CanMove && distance > 0f && duration > 0f &&
            Vector3.ProjectOnPlane(context.Target.Direction, Vector3.up).sqrMagnitude > 0.001f;

        public override void Apply(in CastContext context) =>
            context.Caster.BeginDash(context.Target.Direction, distance, duration);
    }
}

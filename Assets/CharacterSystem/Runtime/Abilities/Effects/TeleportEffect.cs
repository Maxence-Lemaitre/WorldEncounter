using UnityEngine;

namespace WorldEncounter.Characters
{
    [CreateAssetMenu(menuName = "WorldEncounter/Effets/Téléportation")]
    public sealed class TeleportEffect : AbilityEffect
    {
        public override bool CanApply(in CastContext context) => context.Caster.TryTeleportDestination(context.Target.Point, out _);

        public override void Apply(in CastContext context)
        {
            if (context.Caster.TryTeleportDestination(context.Target.Point, out Vector3 position))
                context.Caster.Teleport(position);
        }
    }
}

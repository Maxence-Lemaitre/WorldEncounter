using UnityEngine;

namespace WorldEncounter.Characters
{
    public readonly struct CastTarget
    {
        public readonly Vector3 Direction;
        public readonly Vector3 Point;
        public readonly Vector3 Normal;
        public readonly Collider Collider;

        public CastTarget(Vector3 direction, Vector3 point = default, Vector3 normal = default, Collider collider = null)
        {
            Direction = direction;
            Point = point;
            Normal = normal;
            Collider = collider;
        }
    }

    public readonly struct CastContext
    {
        public readonly AbilityCaster Caster;
        public readonly AbilityDefinition Ability;
        public readonly CastTarget Target;

        public CastContext(AbilityCaster caster, AbilityDefinition ability, CastTarget target)
        {
            Caster = caster;
            Ability = ability;
            Target = target;
        }
    }

    public abstract class AbilityEffect : ScriptableObject
    {
        public virtual bool CanApply(in CastContext context) => true;
        public abstract void Apply(in CastContext context);
    }
}

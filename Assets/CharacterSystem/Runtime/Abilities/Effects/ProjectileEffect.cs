using System;
using UnityEngine;

namespace WorldEncounter.Characters
{
    [CreateAssetMenu(menuName = "WorldEncounter/Effets/Projectile")]
    public sealed class ProjectileEffect : AbilityEffect
    {
        [Min(0.01f), SerializeField] private float speed = 20f;
        [Min(0.01f), SerializeField] private float radius = 0.18f;
        [SerializeField] private Color color = new Color(1f, 0.32f, 0.08f);
        [SerializeField] private ProjectileImpact[] impact = Array.Empty<ProjectileImpact>();

        public override bool CanApply(in CastContext context) => speed > 0f && radius > 0f &&
            context.Ability.Range > 0f && context.Target.Direction.sqrMagnitude > 0.001f;

        public override void Apply(in CastContext context)
        {
            GameObject shot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            shot.name = context.Ability.DisplayName;
            Collider collider = shot.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            shot.transform.localScale = Vector3.one * radius * 2f;
            CharacterProjectile.Tint(shot.GetComponent<Renderer>(), color);
            shot.AddComponent<CharacterProjectile>().Launch(context, speed, radius, impact);
        }
    }

    public abstract class ProjectileImpact : ScriptableObject
    {
        public abstract void Apply(CombatBody target);
    }
}

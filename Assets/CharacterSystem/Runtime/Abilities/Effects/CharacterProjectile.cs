using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WorldEncounter.Characters
{
    public sealed class CharacterProjectile : MonoBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorProperty = Shader.PropertyToID("_Color");
        private readonly RaycastHit[] hits = new RaycastHit[16];
        private IReadOnlyList<ProjectileImpact> effects;
        private Transform owner;
        private int layerMask;
        private Vector3 direction;
        private float speed, radius, remaining;

        public static void Tint(Renderer renderer, Color color)
        {
            RenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline;
            if (pipeline != null && pipeline.defaultMaterial != null) renderer.sharedMaterial = pipeline.defaultMaterial;
            var properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            properties.SetColor(BaseColor, color);
            properties.SetColor(ColorProperty, color);
            renderer.SetPropertyBlock(properties);
        }

        public void Launch(in CastContext context, float moveSpeed, float collisionRadius, IReadOnlyList<ProjectileImpact> impact)
        {
            owner = context.Caster.transform;
            layerMask = context.Caster.TargetingLayers;
            direction = context.Target.Direction.normalized;
            speed = moveSpeed;
            radius = collisionRadius;
            remaining = context.Ability.Range;
            effects = impact;
            transform.position = context.Caster.Origin;
        }

        private void Update()
        {
            float distance = Mathf.Min(remaining, speed * Time.deltaTime);
            int count = Physics.SphereCastNonAlloc(transform.position, radius, direction, hits,
                distance, layerMask, QueryTriggerInteraction.Ignore);

            Collider nearest = null;
            float closest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.distance >= closest || (owner != null && hit.collider.transform.IsChildOf(owner))) continue;
                closest = hit.distance;
                nearest = hit.collider;
            }
            if (nearest != null)
            {
                CombatBody target = nearest.GetComponentInParent<CombatBody>();
                if (target != null && target.IsAlive)
                    foreach (ProjectileImpact effect in effects)
                        if (effect != null) effect.Apply(target);
                Destroy(gameObject);
                return;
            }

            transform.position += direction * distance;
            remaining -= distance;
            if (remaining <= 0f) Destroy(gameObject);
        }
    }
}

using System;
using UnityEngine;

namespace WorldEncounter.Characters
{
    [DisallowMultipleComponent, RequireComponent(typeof(Character))]
    public sealed class AbilityCaster : MonoBehaviour
    {
        [SerializeField] private Transform aimOrigin;
        [SerializeField] private LayerMask targetingLayers = ~0;
        private Character character;
        private CharacterController controller;
        private float dashTime;
        private Vector3 dashVelocity;
        private CombatBody body;

        public event Action<string> AbilityCast;
        public Transform AimOrigin => aimOrigin == null ? transform : aimOrigin;
        public Vector3 Origin => AimOrigin.position;
        public CombatBody Body => body;
        public LayerMask TargetingLayers => targetingLayers;
        public bool IsBusy => dashTime > 0f;
        public bool IsStunned { get; set; }
        public bool CanMove => controller != null && controller.enabled;

        private void Awake()
        {
            character = GetComponent<Character>();
            controller = GetComponent<CharacterController>();
            body = GetComponent<CombatBody>();
        }

        public void SetAimOrigin(Transform origin) => aimOrigin = origin;

        private void Update()
        {
            if (!IsBusy) return;
            if (!CanMove || IsStunned || (body != null && !body.IsAlive))
            {
                CancelAction();
                return;
            }

            float step = Mathf.Min(dashTime, Time.deltaTime);
            dashTime -= step;
            if ((controller.Move(dashVelocity * step) & CollisionFlags.Sides) != 0) CancelAction();
        }

        private void OnDisable()
        {
            CancelAction();
            IsStunned = false;
        }

        public void CancelAction() => dashTime = 0f;

        public void BeginDash(Vector3 direction, float distance, float duration)
        {
            Vector3 planar = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            dashTime = duration;
            dashVelocity = planar * (distance / duration);
        }

        public CastTarget Aim(AbilityDefinition ability)
        {
            Vector3 direction = AimOrigin.forward;
            if (ability != null && (ability.TargetKind == TargetKind.Ground || ability.TargetKind == TargetKind.Target) &&
                Physics.Raycast(Origin, direction, out RaycastHit hit, ability.Range, targetingLayers, QueryTriggerInteraction.Ignore))
                return new CastTarget(direction, hit.point, hit.normal, hit.collider);
            return new CastTarget(direction);
        }

        public Result TryCast(string id, CastTarget target)
        {
            if (character.State == null) return Result.Invalid;
            AbilityDefinition ability = character.Ability(id);
            AbilityRuntime runtime = character.State.Abilities.Runtime(id);
            if (ability == null || runtime == null) return Result.NotGranted;
            if (runtime.Remaining(Time.time) > 0f) return Result.Cooldown;

            ResourcePool resource = character.State.Resource(ability.CostResourceId);
            if (ability.Cost > 0f && (resource == null || !resource.CanSpend(ability.Cost)))
                return Result.InsufficientResource;
            if (IsBusy || IsStunned || !isActiveAndEnabled || (body != null && !body.IsAlive)) return Result.Busy;

            if (!ValidateTarget(ability, ref target)) return Result.InvalidTarget;
            var context = new CastContext(this, ability, target);
            if (ability.Effects.Count == 0) return Result.Invalid;
            foreach (AbilityEffect effect in ability.Effects)
                if (effect == null || !effect.CanApply(context)) return Result.InvalidTarget;

            if (ability.Cost > 0f) resource.Spend(ability.Cost);
            runtime.StartCooldown(Time.time, ability.Cooldown);
            foreach (AbilityEffect effect in ability.Effects) effect.Apply(context);
            AbilityCast?.Invoke(id);
            return Result.Success;
        }

        private bool ValidateTarget(AbilityDefinition ability, ref CastTarget target)
        {
            if (ability.TargetKind == TargetKind.Self) return true;
            if (!Finite(target.Direction) || target.Direction.sqrMagnitude < 0.001f) return false;
            if (ability.TargetKind == TargetKind.Direction) return true;

            if (!Physics.Raycast(Origin, target.Direction.normalized, out RaycastHit hit, ability.Range,
                    targetingLayers, QueryTriggerInteraction.Ignore))
                return false;
            if (ability.TargetKind == TargetKind.Target)
            {
                CombatBody targetBody = hit.collider.GetComponentInParent<CombatBody>();
                if (targetBody == null || targetBody == body || !targetBody.IsAlive) return false;
            }
            else if (hit.normal.y < 0.65f) return false;

            target = new CastTarget(target.Direction, hit.point, hit.normal, hit.collider);
            return true;
        }

        public bool TryTeleportDestination(Vector3 point, out Vector3 position)
        {
            position = default;
            if (!CanMove || !Finite(point)) return false;

            Vector3 scale = transform.lossyScale;
            float radius = controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float height = Mathf.Max(radius * 2f, controller.height * Mathf.Abs(scale.y));
            Vector3 centerOffset = transform.TransformVector(controller.center);
            position = point + Vector3.up * (height * 0.5f + controller.skinWidth + 0.015f) - centerOffset;
            Vector3 center = position + centerOffset;
            Vector3 axis = Vector3.up * (height * 0.5f - radius);
            foreach (Collider obstacle in Physics.OverlapCapsule(center - axis, center + axis, radius,
                         targetingLayers, QueryTriggerInteraction.Ignore))
                if (!obstacle.transform.IsChildOf(transform)) return false;
            return true;
        }

        public void Teleport(Vector3 position)
        {
            controller.enabled = false;
            transform.position = position;
            controller.enabled = true;
        }

        private static bool Finite(Vector3 vector)
        {
            return !float.IsNaN(vector.sqrMagnitude) && !float.IsInfinity(vector.sqrMagnitude);
        }
    }
}

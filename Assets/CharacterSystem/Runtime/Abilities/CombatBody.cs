using System;
using System.Collections.Generic;
using UnityEngine;

namespace WorldEncounter.Characters
{
    public sealed class CombatBody : MonoBehaviour
    {
        private struct Burn
        {
            public float Remaining;
            public float DamagePerSecond;
        }

        [SerializeField] private Character character;
        [SerializeField] private StatDefinition healthStat;
        [Min(1), SerializeField] private float standaloneMaxHealth = 100f;

        private readonly List<Burn> burns = new List<Burn>();
        private float standaloneHealth;
        private float invulnerableUntil;
        private float barrierUntil;
        private float barrier;

        private ResourcePool Health => character == null || healthStat == null ? null : character.State?.Resource(healthStat.Id);
        public float CurrentHealth => Health?.Current ?? standaloneHealth;
        public float MaxHealth => Health?.Maximum ?? standaloneMaxHealth;
        public bool IsAlive => CurrentHealth > 0f;
        public float Barrier => Time.time < barrierUntil ? barrier : 0f;
        public bool IsInvulnerable => Time.time < invulnerableUntil;
        public bool IsBurning => burns.Count > 0 && IsAlive;

        public event Action<float> Damaged;

        private void Awake() => standaloneHealth = standaloneMaxHealth;

        private void OnEnable()
        {
            if (character != null) character.StateReplaced += ClearStatuses;
        }

        private void OnDisable()
        {
            if (character != null) character.StateReplaced -= ClearStatuses;
            ClearStatuses();
        }

        public void Configure(Character owner, StatDefinition maxHealth)
        {
            if (isActiveAndEnabled && character != null) character.StateReplaced -= ClearStatuses;
            character = owner;
            healthStat = maxHealth;
            if (isActiveAndEnabled && character != null) character.StateReplaced += ClearStatuses;
        }

        public void ResetBody()
        {
            standaloneHealth = standaloneMaxHealth;
            Health?.Fill();
            ClearStatuses();
        }

        private void ClearStatuses()
        {
            burns.Clear();
            invulnerableUntil = barrierUntil = barrier = 0f;
        }

        public void Damage(float damage)
        {
            if (!IsAlive || IsInvulnerable || !(damage > 0f)) return;
            float absorbed = Mathf.Min(Barrier, damage);
            barrier -= absorbed;
            float before = CurrentHealth;
            float health = Mathf.Max(0f, before - (damage - absorbed));
            ResourcePool resource = Health;
            if (resource != null) resource.Set(health);
            else standaloneHealth = health;
            Damaged?.Invoke(before - health);
        }

        public void AddInvulnerability(float duration) =>
            invulnerableUntil = Mathf.Max(invulnerableUntil, Time.time + duration);

        public void AddBarrier(float amount, float duration)
        {
            barrier = Mathf.Max(Barrier, amount);
            barrierUntil = Mathf.Max(Time.time + duration, barrierUntil);
        }

        public void AddBurn(float damagePerSecond, float duration)
        {
            if (IsAlive && damagePerSecond > 0f && duration > 0f)
                burns.Add(new Burn { DamagePerSecond = damagePerSecond, Remaining = duration });
        }

        private void Update()
        {
            float damage = 0f;
            for (int i = burns.Count - 1; i >= 0; i--)
            {
                Burn burn = burns[i];
                float step = Mathf.Min(Time.deltaTime, burn.Remaining);
                burn.Remaining -= step;
                if (burn.Remaining <= 0f) burns.RemoveAt(i);
                else burns[i] = burn;
                damage += burn.DamagePerSecond * step;
            }
            if (damage > 0f) Damage(damage);
        }
    }
}

using System.Collections.Generic;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.Gameplay
{
    /// <summary>
    /// Flame-Weaver signature "Ignite" (GDD Table 3.2): each stack burns for 4% of the caster's ATK per
    /// second over 4 seconds; stacks are independent so repeated hits ramp the burn.
    /// Added at runtime to whatever IDamageable gets ignited.
    /// </summary>
    [DisallowMultipleComponent]
    public class IgniteStatus : MonoBehaviour
    {
        public const float DamagePerSecondRatio = 0.04f;
        public const float Duration = 4f;
        public const float TickInterval = 1f;
        public const int MaxStacks = 10;

        private struct Stack
        {
            public float Remaining;
            public DamagePayload Payload;
        }

        private readonly List<Stack> stacks = new List<Stack>();
        private IDamageable target;
        private float tickTimer;

        public int StackCount => stacks.Count;

        public static void Apply(IDamageable target, DamagePayload casterPayload)
        {
            if (target == null || target.IsDead || !(target is Component component)) return;

            var status = component.GetComponent<IgniteStatus>();
            if (status == null) status = component.gameObject.AddComponent<IgniteStatus>();
            status.target = target;
            StatusVfxDriver.Ensure(component.gameObject);
            status.AddStack(casterPayload);
        }

        private void AddStack(DamagePayload casterPayload)
        {
            // One tick = 4% ATK × tick interval; burns never crit, never knock back, never add poise.
            DamagePayload burn = casterPayload;
            burn.SkillMultiplier = DamagePerSecondRatio * TickInterval;
            burn.CritChance = 0f;
            burn.PoiseDamage = 0f;
            burn.Type = DamageType.Fire;

            if (stacks.Count >= MaxStacks) stacks.RemoveAt(0);
            stacks.Add(new Stack { Remaining = Duration, Payload = burn });
            if (stacks.Count == 1) tickTimer = TickInterval;
            enabled = true;
        }

        private void Update()
        {
            if (target == null || target.IsDead || stacks.Count == 0)
            {
                stacks.Clear();
                enabled = false;
                return;
            }

            tickTimer -= Time.deltaTime;
            if (tickTimer > 0f) return;
            tickTimer += TickInterval;

            for (int i = stacks.Count - 1; i >= 0; i--)
            {
                Stack s = stacks[i];
                target.ReceiveDamageServer(s.Payload, out _, out _);
                s.Remaining -= TickInterval;
                if (s.Remaining <= 1e-3f) stacks.RemoveAt(i);
                else stacks[i] = s;
                if (target.IsDead) break;
            }
        }
    }
}

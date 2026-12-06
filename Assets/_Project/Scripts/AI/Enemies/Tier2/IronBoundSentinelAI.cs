using System.Collections.Generic;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Tier 2 Tank AI (GDD §3.4 &amp; Table 4.2):
    /// - 240 HP / 22 ATK.
    /// - Intercepts path along vector between player and allied ranged/healer units via A*.
    /// - 5m projectile sensor activates directional frontal shield blocking 70% of frontal damage.
    /// - Telegraphed frontal cone slam.
    /// </summary>
    public class IronBoundSentinelAI : EnemyBase
    {
        public const float ProjectileSensorRadius = 5.0f;
        public const float FrontalShieldDamageReduction = 0.70f;
        public const float ShieldDuration = 1.6f;

        private readonly List<EnemyBase> backlinersBuffer = new List<EnemyBase>(8);
        private SpriteRenderer shieldVisual;
        private GroundTelegraph2D activeTelegraph;
        private float shieldTimer;
        private float slamCooldown;
        private bool isSlamming;

        public bool IsShieldActive => shieldTimer > 0f;

        protected override EnemyData CreateDefaultData() => EnemyCatalogFactory.IronBoundSentinel();

        protected override void Awake()
        {
            base.Awake();
            CreateShieldVisual();
            fsm.SetState(new InterceptGuardState(this));
        }

        private void CreateShieldVisual()
        {
            var go = new GameObject("FrontalShield");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0.55f, 0f, 0f);
            go.transform.localScale = new Vector3(0.24f, 0.95f, 1f);
            shieldVisual = go.AddComponent<SpriteRenderer>();
            shieldVisual.sprite = CreateShieldSprite();
            shieldVisual.color = new Color32(0x00, 0xA8, 0xE8, 0xCC); // Azure & Soul Cyan
            M2VisualHelper.ApplySpriteSorting(shieldVisual, 12);
            go.SetActive(false);
        }

        protected override void TickAI(float dt)
        {
            if (slamCooldown > 0f) slamCooldown -= dt;
            if (shieldTimer > 0f)
            {
                shieldTimer -= dt;
                if (shieldTimer <= 0f && shieldVisual != null) shieldVisual.gameObject.SetActive(false);
            }

            if (Target == null)
            {
                motor?.SetMoveInput(Vector2.zero);
                return;
            }

            DetectIncomingProjectiles();
            UpdateShieldTransform();

            if (!isSlamming)
            {
                fsm.Tick(dt);
            }
        }

        private void DetectIncomingProjectiles()
        {
            int projLayer = PhysicsLayers.ProjectileLayer;
            if (projLayer < 0) return;

            Collider2D proj = Physics2D.OverlapCircle(transform.position, ProjectileSensorRadius, 1 << projLayer);
            if (proj != null)
            {
                Vector2 toProj = ((Vector2)proj.transform.position - (Vector2)transform.position).normalized;
                if (toProj.sqrMagnitude > 1e-4f) UpdateFacing(toProj);
                ActivateShield(ShieldDuration);
            }
        }

        public void ActivateShield(float duration)
        {
            shieldTimer = Mathf.Max(shieldTimer, duration);
            if (shieldVisual != null) shieldVisual.gameObject.SetActive(true);
        }

        private void UpdateShieldTransform()
        {
            if (shieldVisual == null || !IsShieldActive) return;
            Vector2 f = Facing.sqrMagnitude > 1e-4f ? Facing.normalized : Vector2.right;
            shieldVisual.transform.localPosition = f * 0.55f;
            float angle = Mathf.Atan2(f.y, f.x) * Mathf.Rad2Deg;
            shieldVisual.transform.rotation = Quaternion.Euler(0f, 0f, angle);

            if (M2VisualAssets.Active != null && M2VisualAssets.Active.ShieldAuraClip.IsValid)
            {
                Sprite[] sf = M2VisualAssets.Active.ShieldAuraClip.Frames;
                shieldVisual.sprite = sf[(int)(Time.time * 10f) % sf.Length];
                shieldVisual.transform.localScale = Vector3.one * 0.7f;
            }
        }

        public static Vector2 ComputeGuardPosition(Vector2 playerPos, Vector2 backlinerCentroid, float distanceFromBackliner = 2.4f)
        {
            Vector2 dir = playerPos - backlinerCentroid;
            if (dir.sqrMagnitude < 1e-4f) return playerPos;
            float dist = dir.magnitude;
            float step = Mathf.Min(distanceFromBackliner, dist * 0.55f);
            return backlinerCentroid + (dir / dist) * step;
        }

        public static float EvaluateShieldDamageMultiplier(bool shieldActive, Vector2 facing, Vector2 sentinelPos, Vector2 hitOrigin)
        {
            if (!shieldActive) return 1.0f;
            Vector2 toHit = hitOrigin - sentinelPos;
            if (toHit.sqrMagnitude < 1e-6f) return 1.0f;
            float dot = Vector2.Dot(toHit.normalized, facing.normalized);
            return dot > 0.25f ? (1f - FrontalShieldDamageReduction) : 1.0f;
        }

        protected override float ModifyIncomingDamage(in DamagePayload payload, float resolvedDamage)
        {
            Vector2 pos = motor != null ? motor.Position : (Vector2)transform.position;
            float mult = EvaluateShieldDamageMultiplier(IsShieldActive, Facing, pos, payload.HitOrigin);
            return resolvedDamage * mult;
        }

        private void BeginConeSlam(Vector2 targetPos)
        {
            isSlamming = true;
            motor?.SetMoveInput(Vector2.zero);
            Vector2 origin = motor != null ? motor.Position : (Vector2)transform.position;
            Vector2 dir = (targetPos - origin).normalized;
            UpdateFacing(dir);
            ActivateShield(ShieldDuration);

            float telegraph = Data.TelegraphTime / AttackRateMultiplier;
            activeTelegraph = GroundTelegraph2D.SpawnCone(origin, dir, Data.AttackRange + 0.35f, 90f, telegraph, GroundTelegraph2D.WarningRed, () =>
            {
                activeTelegraph = null;
                isSlamming = false;
                if (IsDead || IsStaggered || (motor != null && motor.IsStunned)) return;

                slamCooldown = Data.AttackCooldown / AttackRateMultiplier;
                M2VfxHelper.PlayPurpleSlam(origin + dir * 1.1f, 1.3f);
                DamagePayload payload = BuildEnemyPayload(1.1f, DamageType.Physical, 12f);
                EnemyHitQuery2D.Cone(origin, dir, Data.AttackRange + 0.35f, 90f, payload, Data.KnockbackImpulse, requireLoS: true,
                    (dmg, victim) => NotifyDamageDealt(dmg, Target));
            });
        }

        protected override void OnInterrupted()
        {
            isSlamming = false;
            if (activeTelegraph != null)
            {
                activeTelegraph.Cancel();
                activeTelegraph = null;
            }
        }

        private sealed class InterceptGuardState : AIStateBase
        {
            private readonly IronBoundSentinelAI owner;
            public override string Name => "InterceptGuard";

            public InterceptGuardState(IronBoundSentinelAI owner) { this.owner = owner; }

            public override void Tick(float dt)
            {
                if (owner.Target == null) return;
                Vector2 selfPos = owner.motor != null ? owner.motor.Position : (Vector2)owner.transform.position;
                Vector2 playerPos = owner.Target.position;
                float distToPlayer = Vector2.Distance(selfPos, playerPos);

                if (distToPlayer <= owner.Data.AttackRange && owner.slamCooldown <= 0f)
                {
                    owner.BeginConeSlam(playerPos);
                    return;
                }

                Vector2 goal = playerPos;
                if (owner.Squad != null)
                {
                    owner.Squad.GetLivingBackliners(owner.backlinersBuffer);
                    if (owner.backlinersBuffer.Count > 0)
                    {
                        Vector2 sum = Vector2.zero;
                        for (int i = 0; i < owner.backlinersBuffer.Count; i++)
                            sum += (Vector2)owner.backlinersBuffer[i].transform.position;
                        Vector2 centroid = sum / owner.backlinersBuffer.Count;
                        goal = ComputeGuardPosition(playerPos, centroid, 2.5f);

                        // If player pushes close to sentinel, engage directly
                        if (distToPlayer <= 3.2f) goal = playerPos;
                    }
                }

                if (Vector2.Distance(selfPos, goal) > 0.45f)
                {
                    owner.MoveTowardWithAStar(goal);
                }
                else
                {
                    owner.motor?.SetMoveInput(Vector2.zero);
                    owner.UpdateFacing(playerPos - selfPos);
                }
            }
        }

        private static Sprite shieldSprite;
        private static Sprite CreateShieldSprite()
        {
            if (shieldSprite != null) return shieldSprite;
            var tex = new Texture2D(8, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < 16; y++)
            for (int x = 0; x < 8; x++)
            {
                bool edge = x >= 5 || y == 0 || y == 15;
                tex.SetPixel(x, y, edge ? Color.white : new Color(1f, 1f, 1f, 0.55f));
            }
            tex.Apply();
            shieldSprite = Sprite.Create(tex, new Rect(0, 0, 8, 16), new Vector2(0.5f, 0.5f), 16f);
            return shieldSprite;
        }
    }
}

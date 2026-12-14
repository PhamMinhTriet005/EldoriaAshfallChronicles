using Eldoria.Combat;
using Eldoria.Core;
using Eldoria.Network;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.Integration
{
    /// <summary>
    /// Host/Peer-side hurtbox attached to a remote NGO teammate so M2 enemies/bosses can aggro and hit
    /// Client players, and PvP attacks (Alt+P) connect across clients without modifying M1/M2 scripts.
    /// Deliberately avoids attaching a kinematic Rigidbody2D so Box2D never drifts the collider away
    /// from the parent NetworkPlayerAvatar transform when Physics2D.autoSyncTransforms is disabled.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RemoteAllyHitboxProxy : MonoBehaviour, IDamageable, IMovementVelocityProvider
    {
        private NetworkPlayerAvatar targetAvatar;
        private CircleCollider2D hurtbox;
        private float hitFlashTimer;
        private SpriteRenderer linkedSprite;
        private bool isVisibleInZone = true;
        private Vector3 lastWorldPos;
        private bool hasLastWorldPos;
        private Vector2 estimatedVelocity;

        public Vector2 CurrentVelocity => estimatedVelocity;

        public ulong OwnerClientId => targetAvatar != null ? targetAvatar.NetworkOwnerClientId : 0UL;
        public int CurrentHP => targetAvatar != null ? targetAvatar.CurrentHP : 0;
        public int MaxHP => targetAvatar != null ? targetAvatar.MaxHP : 1;
        public bool IsDead => targetAvatar == null || targetAvatar.IsDead || targetAvatar.CurrentHP <= 0;
        public bool IsActiveInWorld => isVisibleInZone && gameObject.activeInHierarchy && !IsDead && hurtbox != null && hurtbox.enabled;
        public FactionType Faction => targetAvatar != null ? targetAvatar.Faction : FactionType.AshesOrder;
        public Transform Transform => targetAvatar != null ? targetAvatar.transform : transform;

        public void Bind(NetworkPlayerAvatar avatar, SpriteRenderer visualRenderer)
        {
            targetAvatar = avatar;
            linkedSprite = visualRenderer;
            transform.localPosition = Vector3.zero;

            int playerLayer = PhysicsLayers.PlayerLayer;
            if (playerLayer >= 0)
                gameObject.layer = playerLayer;

            // Remove any legacy Rigidbody2D so Box2D velocity integration cannot decouple collider position.
            if (TryGetComponent(out Rigidbody2D legacyBody))
            {
                if (Application.isPlaying)
                    Destroy(legacyBody);
                else
                    DestroyImmediate(legacyBody);
            }

            hurtbox = GetComponent<CircleCollider2D>();
            if (hurtbox == null)
                hurtbox = gameObject.AddComponent<CircleCollider2D>();
            hurtbox.isTrigger = false;
            hurtbox.radius = 0.42f;
            hurtbox.enabled = isVisibleInZone && gameObject.activeInHierarchy && !IsDead;
        }

        public void SetActiveInWorld(bool active)
        {
            isVisibleInZone = active;
            transform.localPosition = Vector3.zero;
            if (!active)
            {
                hasLastWorldPos = false;
                estimatedVelocity = Vector2.zero;
            }
            if (hurtbox != null)
                hurtbox.enabled = active && gameObject.activeInHierarchy && !IsDead;
        }

        private void Update()
        {
            if (transform.localPosition != Vector3.zero)
                transform.localPosition = Vector3.zero;

            SampleVelocityStep(transform.position, Time.deltaTime);

            bool aliveInWorld = isVisibleInZone && gameObject.activeInHierarchy && !IsDead;
            if (hurtbox != null)
                hurtbox.enabled = aliveInWorld;

            if (hitFlashTimer > 0f)
            {
                hitFlashTimer -= Time.deltaTime;
                if (linkedSprite != null && hitFlashTimer <= 0f)
                    linkedSprite.color = new Color(0.95f, 0.98f, 1f, 0.96f);
            }
        }

        public void SampleVelocityStep(Vector3 worldPos, float dt)
        {
            if (hasLastWorldPos && dt > 0.0001f && isVisibleInZone)
            {
                Vector2 rawVel = (worldPos - lastWorldPos) / dt;
                if (rawVel.sqrMagnitude > 144f) rawVel = Vector2.zero; // Ignore teleport spikes
                estimatedVelocity = Vector2.Lerp(estimatedVelocity, rawVel, Mathf.Clamp01(dt * 12f));
            }
            else
            {
                estimatedVelocity = Vector2.zero;
            }
            lastWorldPos = worldPos;
            hasLastWorldPos = true;
        }

        public void ReceiveDamageServer(DamagePayload payload, out int finalDamage, out bool isCrit)
        {
            finalDamage = 0;
            isCrit = false;

            if (targetAvatar == null || !targetAvatar.IsNetworkSpawned || !targetAvatar.IsRemoteProxy || IsDead)
                return;

            if (payload.AttackerClientId == targetAvatar.NetworkOwnerClientId && payload.AttackerClientId != 0UL)
                return;

            if (payload.IsPvP && (!targetAvatar.PvPEnabled || payload.AttackerFaction == targetAvatar.Faction))
                return;

            float approxArmor = 30f + targetAvatar.Level * 6f;
            finalDamage = CombatFormulas.ResolveDamage(payload, approxArmor, 0f, false, out isCrit);
            if (finalDamage <= 0)
                finalDamage = 1;

            hitFlashTimer = 0.08f;
            if (linkedSprite != null)
                linkedSprite.color = new Color(1f, 0.45f, 0.45f, 1f);

            if (!ServerWorldRelay.CanBroadcastFromServer)
                return;

            ServerWorldRelay.DispatchOrFallbackPlayerDamage(new NetworkIncomingDamagePacket
            {
                TargetClientId = targetAvatar.NetworkOwnerClientId,
                AttackerClientId = payload.AttackerClientId,
                AttackerFactionByte = (byte)payload.AttackerFaction,
                AttackerLevel = (byte)Mathf.Clamp(payload.AttackerLevel, 1, 20),
                WeaponDamage = payload.WeaponDamage,
                PrimaryAttribute = payload.PrimaryAttribute,
                SkillMultiplier = payload.SkillMultiplier,
                CritChance = payload.CritChance,
                CritDamageBonus = payload.CritDamageBonus,
                PoiseDamage = payload.PoiseDamage,
                DamageTypeByte = (byte)payload.Type,
                IsPvP = payload.IsPvP,
                HitOrigin = payload.HitOrigin
            });
        }
    }
}

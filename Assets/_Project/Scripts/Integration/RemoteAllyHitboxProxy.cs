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
    /// Includes a kinematic Rigidbody2D reporting live linearVelocity so Cinder-Archer target leading
    /// predicts Client movement accurately.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RemoteAllyHitboxProxy : MonoBehaviour, IDamageable
    {
        private NetworkPlayerAvatar targetAvatar;
        private CircleCollider2D hurtbox;
        private Rigidbody2D body;
        private float hitFlashTimer;
        private SpriteRenderer linkedSprite;
        private Vector2 prevWorldPos;
        private bool hasPrevPos;

        public ulong OwnerClientId => targetAvatar != null ? targetAvatar.NetworkOwnerClientId : 0UL;
        public int CurrentHP => targetAvatar != null ? targetAvatar.CurrentHP : 0;
        public int MaxHP => targetAvatar != null ? targetAvatar.MaxHP : 1;
        public bool IsDead => targetAvatar == null || targetAvatar.IsDead || targetAvatar.CurrentHP <= 0;
        public FactionType Faction => targetAvatar != null ? targetAvatar.Faction : FactionType.AshesOrder;
        public Transform Transform => targetAvatar != null ? targetAvatar.transform : transform;

        public void Bind(NetworkPlayerAvatar avatar, SpriteRenderer visualRenderer)
        {
            targetAvatar = avatar;
            linkedSprite = visualRenderer;

            int playerLayer = PhysicsLayers.PlayerLayer;
            if (playerLayer >= 0)
                gameObject.layer = playerLayer;

            body = GetComponent<Rigidbody2D>();
            if (body == null)
                body = gameObject.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.gravityScale = 0f;
            body.simulated = true;

            hurtbox = GetComponent<CircleCollider2D>();
            if (hurtbox == null)
                hurtbox = gameObject.AddComponent<CircleCollider2D>();
            hurtbox.isTrigger = false;
            hurtbox.radius = 0.42f;
            hasPrevPos = false;
        }

        public void SetActiveInWorld(bool active)
        {
            if (hurtbox != null)
                hurtbox.enabled = active && !IsDead;
            if (body != null)
                body.simulated = active && !IsDead;
            if (!active)
                hasPrevPos = false;
        }

        private void Update()
        {
            bool aliveInWorld = gameObject.activeInHierarchy && !IsDead;
            if (hurtbox != null)
                hurtbox.enabled = aliveInWorld;
            if (body != null)
            {
                body.simulated = aliveInWorld;
                if (aliveInWorld && targetAvatar != null)
                {
                    Vector2 cur = targetAvatar.transform.position;
                    float dt = Mathf.Max(0.001f, Time.deltaTime);
                    body.linearVelocity = hasPrevPos ? (cur - prevWorldPos) / dt : Vector2.zero;
                    prevWorldPos = cur;
                    hasPrevPos = true;
                }
                else
                {
                    body.linearVelocity = Vector2.zero;
                    hasPrevPos = false;
                }
            }

            if (hitFlashTimer > 0f)
            {
                hitFlashTimer -= Time.deltaTime;
                if (linkedSprite != null && hitFlashTimer <= 0f)
                    linkedSprite.color = new Color(0.95f, 0.98f, 1f, 0.96f);
            }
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

            NetworkPlayerAvatar sender = NetworkPlayerAvatar.LocalInstance;
            if (sender == null || !sender.IsNetworkSpawned)
                return;

            sender.SubmitPlayerDamage(new NetworkIncomingDamagePacket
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

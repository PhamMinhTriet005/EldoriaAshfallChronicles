using UnityEngine;
using UnityEngine.InputSystem;
using Eldoria.Core;

[RequireComponent(typeof(Rigidbody2D))]
public class PlayerCombat : MonoBehaviour, IDamageable, IKnockbackable
{
    [Header("Player Stats")]
    [SerializeField] private int level = 1;
    [SerializeField] private int maxHP = 100;
    [SerializeField] private int armor = 8;
    [SerializeField] private FactionType faction = FactionType.AshesOrder;
    [SerializeField] private float invulnerableDuration = 0.35f;

    [Header("Melee Attack")]
    [SerializeField] private float weaponDamage = 20f;
    [SerializeField] private float primaryAttribute = 5f;
    [SerializeField] private float critChance = 0.15f;
    [SerializeField] private float critDamageBonus = 0.25f;
    [SerializeField] private float poiseDamage = 15f;
    [SerializeField] private float knockbackForce = 6f;
    [SerializeField] private float attackRange = 1.6f;
    [SerializeField] private float attackRadius = 0.9f;
    [SerializeField] private float attackCooldown = 0.45f;

    [Header("Physics and Knockback")]
    [SerializeField] private float mass = 1.0f;
    [SerializeField] private float tenacity = 0.15f;
    [SerializeField] private float knockbackDuration = 0.15f;

    [Header("Layer and Visuals")]
    [SerializeField] private LayerMask enemyLayer;
    [SerializeField] private float hitFlashDuration = 0.2f;
    [SerializeField] private Color hitFlashColor = new Color(1f, 0.25f, 0.25f, 0.55f);

    // IDamageable & IKnockbackable properties
    public int CurrentHP => currentHP;
    public int MaxHP => maxHP;
    public bool IsDead => currentHP <= 0;
    public FactionType Faction => faction;
    public float Mass => mass;
    public float Tenacity => tenacity;
    public bool IsKnockedBack => knockbackTimer > 0f;

    private int currentHP;
    private float attackTimer = 0f;
    private float invulnTimer = 0f;
    private float knockbackTimer = 0f;
    private float hitFlashTimer = 0f;
    private bool isFlashing = false;

    private Rigidbody2D rb;
    private Camera mainCam;
    private SpriteRenderer[] spriteRenderers;
    private Color[] originColors;

    // Main entry point: initialize components, child sprite renderers, and default stats
    void Start()
    {
        rb = GetComponent<Rigidbody2D>();
        mainCam = Camera.main;

        spriteRenderers = GetComponentsInChildren<SpriteRenderer>();
        originColors = new Color[spriteRenderers.Length];
        for (int i = 0; i < spriteRenderers.Length; i++)
        {
            originColors[i] = spriteRenderers[i].color;
        }

        currentHP = maxHP;
        rb.mass = mass;
    }

    // Main loop: update combat timers and listen for New Input System mouse clicks
    void Update()
    {
        if (IsDead) return;

        if (attackTimer > 0f) attackTimer -= Time.deltaTime;
        if (invulnTimer > 0f) invulnTimer -= Time.deltaTime;
        if (knockbackTimer > 0f) knockbackTimer -= Time.deltaTime;

        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && attackTimer <= 0f)
        {
            PerformMeleeAttack();
            attackTimer = attackCooldown;
        }
    }

    // Apply hit flash after Animator evaluation so animation keyframes do not overwrite the tint
    void LateUpdate()
    {
        if (spriteRenderers == null || spriteRenderers.Length == 0) return;

        if (hitFlashTimer > 0f)
        {
            hitFlashTimer -= Time.deltaTime;
            isFlashing = true;

            for (int i = 0; i < spriteRenderers.Length; i++)
            {
                if (spriteRenderers[i] != null)
                    spriteRenderers[i].color = hitFlashColor;
            }
        }
        else if (isFlashing)
        {
            for (int i = 0; i < spriteRenderers.Length; i++)
            {
                if (spriteRenderers[i] != null)
                    spriteRenderers[i].color = originColors[i];
            }
            isFlashing = false;
        }
    }

    // --- HELPER METHODS ---

    // Perform melee sweep toward cursor and apply DamagePayload + knockback to enemies
    private void PerformMeleeAttack()
    {
        Vector2 attackDir = GetAimDirection();
        Vector2 hitCenter = rb.position + attackDir * (attackRange * 0.65f);

        Collider2D[] hits = Physics2D.OverlapCircleAll(hitCenter, attackRadius, enemyLayer);
        foreach (Collider2D hit in hits)
        {
            IDamageable target = hit.GetComponentInParent<IDamageable>();
            if (target != null && !target.IsDead && target.Faction != faction)
            {
                DamagePayload payload = new DamagePayload
                {
                    AttackerClientId = 0,
                    AttackerFaction = faction,
                    AttackerLevel = level,
                    WeaponDamage = weaponDamage,
                    PrimaryAttribute = primaryAttribute,
                    SkillMultiplier = 1f,
                    CritChance = critChance,
                    CritDamageBonus = critDamageBonus,
                    PoiseDamage = poiseDamage,
                    Type = DamageType.Physical,
                    IsPvP = false,
                    HitOrigin = rb.position
                };

                target.ReceiveDamageServer(payload, out int finalDamage, out bool isCrit);
                Debug.Log($"Player hit {hit.name} for {finalDamage} damage (Crit: {isCrit})");

                IKnockbackable knockbackTarget = hit.GetComponentInParent<IKnockbackable>();
                if (knockbackTarget != null)
                {
                    knockbackTarget.ApplyKnockbackServer(rb.position, knockbackForce);
                }
            }
        }
    }

    // Calculate normalized direction from Player to mouse cursor using New Input System
    private Vector2 GetAimDirection()
    {
        if (mainCam != null && Mouse.current != null)
        {
            Vector2 mouseScreenPos = Mouse.current.position.ReadValue();
            Vector3 mouseWorld = mainCam.ScreenToWorldPoint(new Vector3(mouseScreenPos.x, mouseScreenPos.y, mainCam.nearClipPlane));
            Vector2 dir = (Vector2)mouseWorld - rb.position;
            if (dir.sqrMagnitude > 0.01f)
                return dir.normalized;
        }

        if (spriteRenderers != null && spriteRenderers.Length > 0 && spriteRenderers[0].flipX)
            return Vector2.left;

        return transform.localScale.x < 0f ? Vector2.left : Vector2.right;
    }

    // Receive incoming damage from enemy attacks (IDamageable)
    public void ReceiveDamageServer(DamagePayload payload, out int finalDamage, out bool isCrit)
    {
        finalDamage = 0;
        isCrit = false;

        if (IsDead || invulnTimer > 0f) return;
        if (payload.AttackerFaction == faction && !payload.IsPvP) return;

        float rawDamage = payload.WeaponDamage * (1f + payload.PrimaryAttribute * 0.02f) * Mathf.Max(0.1f, payload.SkillMultiplier);

        if (Random.value < payload.CritChance)
        {
            isCrit = true;
            rawDamage *= (1.5f + payload.CritDamageBonus);
        }

        float mitigated = payload.Type == DamageType.TrueDamage ? rawDamage : Mathf.Max(1f, rawDamage - armor);
        finalDamage = Mathf.RoundToInt(mitigated);

        currentHP = Mathf.Max(0, currentHP - finalDamage);
        invulnTimer = invulnerableDuration;
        hitFlashTimer = hitFlashDuration;

        if (IsDead)
        {
            Die();
        }
    }

    // Apply knockback impulse scaled by mass and tenacity (IKnockbackable)
    public void ApplyKnockbackServer(Vector2 sourcePosition, float impulseMagnitude)
    {
        if (IsDead || mass <= 0f) return;

        float resistance = 1f - Mathf.Clamp01(tenacity);
        float finalImpulse = (impulseMagnitude / mass) * resistance;

        if (finalImpulse <= 0.05f) return;

        Vector2 pushDir = (rb.position - sourcePosition).normalized;
        rb.linearVelocity = pushDir * finalImpulse;
        knockbackTimer = knockbackDuration;
    }

    // Handle Player death
    private void Die()
    {
        rb.linearVelocity = Vector2.zero;
        hitFlashTimer = 0f;
        Debug.Log("Player has died.");

        MonoBehaviour movement = GetComponent<PlayerMovement>();
        if (movement != null) movement.enabled = false;
    }

    // Draw melee attack reach in Scene view
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, attackRange);
    }
}
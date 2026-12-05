using System.Collections;
using Pathfinding;
using UnityEngine;
using Eldoria.Core;
using Unity.Collections;
using Unity.VisualScripting;

public class AshHusk : MonoBehaviour, IDamageable, IKnockbackable 
{   
    private enum EnymeState  { Idle, Chase, Attack, Cooldown }
    [Header("Movement and Dectection")]
    [SerializeField] private float moveSpeed = 5f;
    [SerializeField] private float aggoRange = 10f;
    [SerializeField] private float attackRange = 5f;
    [SerializeField] private float obstacleDectectDist = 1f;
    [SerializeField] private float pathTimerInterval = 0.25f;
    [SerializeField] private float nextWaypointDistance = 0.4f;

    [Header("Combat Stats")]
    [SerializeField] private float attackCooldown = 1.2f;
    [SerializeField] private float telegraphTime = 0.45f;
    [SerializeField] private float attackDamage = 20f;
    private int maxHP = 60;
    private int armor = 5;
    private FactionType faction = FactionType.Neutral;
    private int level = 1;
    private float criteChange = 0.05f;
    private float poiseDamage = 10f;


    [Header("Physic and Knockback")]
    [SerializeField] private float mass = 1f;
    [SerializeField] private float tenacity = 0.1f;
    [SerializeField] private float knockbackDuration = 0.2f;

    [Header("Layer and Animation")]
    [SerializeField] private LayerMask playerLayer;
    [SerializeField] private LayerMask obstacleLayer;
    [SerializeField] private SpriteRenderer spriteRenderer;

    private Rigidbody2D rb;
    private Transform player;
    private EnymeState currentState = EnymeState.Idle;
    private Color originColor;
    private Seeker seeker;
    private Path path;
    private int currentWaypoint = 0;
    private float pathTimer = 0f;

    public int CurrentHP => currentHP;

    public int MaxHP => maxHP;

    public bool IsDead => currentHP <= 0;

    public FactionType Faction => faction;

    public float Mass => mass;

    public float Tenacity => tenacity;

    private int currentHP;
    private float knockbackTimer;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
        {
        rb = GetComponent<Rigidbody2D>();
        seeker = GetComponent<Seeker>();
        spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        originColor = spriteRenderer.color;
        currentHP = maxHP;
        rb.mass = mass;
        FindTarget();
        }

    // Update is called once per frame
    void Update()
    {
        if (IsDead) return;
        if (knockbackTimer>0)
        {
            knockbackTimer -= Time.deltaTime;
            return;
        }
        if (currentState == EnymeState.Attack || currentState == EnymeState.Cooldown) return;
        if (!player)
        {
            FindTarget();
            return;
        }
        float distToPlayer = Vector2.Distance(transform.position, player.position);
        if (distToPlayer <= attackRange)
        {
            StartCoroutine(StartAttack());
        }
        else if (distToPlayer <= aggoRange)
        {
            currentState = EnymeState.Chase;
            //MoveToTarget();
            pathTimer -= Time.deltaTime;
            if (pathTimer <= 0f)
            {
                UpdatePath();
                pathTimer = pathTimerInterval;
            }
            MoveAlongPath();
        }
        else
        {
            currentState = EnymeState.Idle;
            rb.linearVelocity = Vector2.zero;
        }
    }
    // Find target function 
    private void FindTarget()
    {
        Collider2D hit = Physics2D.OverlapCircle(transform.position, aggoRange, playerLayer);
        if(hit)
        {
            player = hit.transform;
        }
    }
    // Attack functon
    private IEnumerator StartAttack()
    {
        currentState = EnymeState.Attack;
        spriteRenderer.color = new Color(255f, 0f, 0f);
        rb.linearVelocity = Vector2.zero;
        //MoveToTarget();
        yield return new WaitForSeconds(telegraphTime);
        spriteRenderer.color = originColor;
            DealDamageToPlayer();
        currentState = EnymeState.Cooldown;
        yield return new WaitForSeconds(attackCooldown);
        currentState = EnymeState.Idle;

    }

    //  Update A* path
    private void UpdatePath()
    {
        if (seeker.IsDone() && player)
        {
            seeker.StartPath(rb.position, player.position, OnPathComplete);
        }
    }
    //  Callback update Path when completed
    private void OnPathComplete(Path p)
    {
        if (!p.error)
        {
            path = p;
            currentWaypoint = 0;

        }
    }
    private void MoveAlongPath()
    {
        if (path == null || currentWaypoint >= path.vectorPath.Count)
        {
            rb.linearVelocity = Vector2.zero;
            return;
        }
        Vector2 direction = ((Vector2)path.vectorPath[currentWaypoint] - rb.position).normalized;
        rb.linearVelocity = direction * moveSpeed;
        FlipSprite(direction.x);
        if (Vector2.Distance(rb.position, path.vectorPath[currentWaypoint]) < nextWaypointDistance)
        {
            currentWaypoint++;
        }
    }

    // Move to Player function
    //private void MoveToTarget()
    //{
    //    Vector2 desired = ((Vector2)player.position - rb.position).normalized;
    //    Vector2 finalized = AvoidObstacle(desired);
    //    rb.linearVelocity = finalized * moveSpeed;
    //    FlipSprite(finalized.x);
    //}
    ////Avoid Obstacle Object
    //private Vector2 AvoidObstacle(Vector2 forward)
    //{
    //    RaycastHit2D centerHit = Physics2D.Raycast(rb.position, forward, obstacleDectectDist, obstacleLayer);
    //    if (!centerHit) return forward;
    //    Vector2 leftDir = Quaternion.Euler(0, 0, 60f)*forward;
    //    Vector2 rightDir = Quaternion.Euler(0, 0, -60f) * forward;

    //    bool left = Physics2D.Raycast(rb.position, leftDir, obstacleDectectDist, obstacleLayer);
    //    bool right = Physics2D.Raycast(rb.position, rightDir, obstacleDectectDist, obstacleLayer);

    //    if (left) return leftDir;
    //    if (right) return rightDir;
    //    return Vector2.Perpendicular(forward);

    //}
    // Flip the Sprite
    void FlipSprite(float x)
    {
        if(spriteRenderer && x!=0)
        {
            spriteRenderer.flipX = x < 0;
        }
    }
    // Sight - Red And Range - Yellow Circle
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, aggoRange);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);

    }

    public void ReceiveDamageServer(DamagePayload payload, out int finalDamage, out bool isCrit)
    {
        finalDamage = 0;
        isCrit = false;
        if (IsDead) return;
        float rawDamage = payload.WeaponDamage * (1f + payload.PrimaryAttribute * 0.02f)*Mathf.Max(0.1f, payload.SkillMultiplier);
        if (Random.value < payload.CritChance)
        {
            isCrit = true;
            rawDamage = rawDamage * (1.5f + payload.CritDamageBonus);
        }
        float mitigated = payload.Type == DamageType.TrueDamage ? rawDamage : Mathf.Max(0.2f * rawDamage, rawDamage - armor);
        finalDamage = Mathf.RoundToInt(mitigated);
        currentHP = Mathf.Max(0, currentHP - finalDamage);
        StartCoroutine(HitFlashRoutine());
        if (IsDead)
        {
            Die();
        }

    }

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
    private void DealDamageToPlayer()
    {
        if (player && Vector2.Distance(transform.position, player.position) >= attackRange*1.15f)
        {
            return;
        }
        IDamageable target = player.GetComponentInParent<IDamageable>();
        if (target != null && !target.IsDead)
        {
            DamagePayload payload = new DamagePayload
            {
                AttackerClientId = 0,
                AttackerFaction = faction,
                AttackerLevel = level,
                CritChance = criteChange,
                PoiseDamage = poiseDamage,
                PrimaryAttribute = 0f,
                SkillMultiplier = 1f,
                CritDamageBonus = 0f,
                Type = DamageType.Physical,
                IsPvP = false,
                HitOrigin = rb.position,
                WeaponDamage = attackDamage



            };
            target.ReceiveDamageServer(payload, out int finalDamage, out bool isCrit);
            Debug.Log($"{gameObject.name} hit Player for {finalDamage} damage (Crit: {isCrit})");
        }
        
    }
    private IEnumerator HitFlashRoutine()
    {
        if (!spriteRenderer) yield break;
        spriteRenderer.color = Color.white;
        yield return new WaitForSeconds(0.5f);
        if (!IsDead && currentState != EnymeState.Attack)
        {
            spriteRenderer.color = originColor;
        }
    }
    private void Die()
    {
        StopAllCoroutines();
        rb.linearVelocity = Vector2.zero;
        Collider2D col = GetComponent<Collider2D>();
        if (col) col.enabled = false;
        Destroy(gameObject, 0.25f);
    }
}

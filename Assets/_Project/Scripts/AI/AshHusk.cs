using System.Collections;
using UnityEngine;

public class AshHusk : MonoBehaviour
{   
    private enum EnymeState  { Idle, Chase, Attack, Cooldown }
    [Header("Movement and Dectection")]
    [SerializeField] private float moveSpeed = 5f;
    [SerializeField] private float aggoRange = 10f;
    [SerializeField] private float attackRange = 5f;
    [SerializeField] private float obstacleDectectDist = 1f;

    [Header("Stats")]
    [SerializeField] private float attackCooldown = 1.2f;
    [SerializeField] private float telegraphTime = 0.45f;
    [SerializeField] private float attackDamage = 10f;

    [Header("Layer and Animation")]
    [SerializeField] private LayerMask playerLayer;
    [SerializeField] private LayerMask obstacleLayer;
    [SerializeField] private SpriteRenderer spriteRenderer;

    private Rigidbody2D rb;
    private Transform player;
    private EnymeState currentState = EnymeState.Idle;
    private Color originColor;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
        {
        rb = GetComponent<Rigidbody2D>();
        spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        originColor = spriteRenderer.color;
        FindTarget();
        }

    // Update is called once per frame
    void Update()
    {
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
            MoveToTarget();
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
        MoveToTarget();
        yield return new WaitForSeconds(telegraphTime);
        spriteRenderer.color = originColor;
        if (player && Vector2.Distance(transform.position,player.position) <= attackRange )
        {
            Debug.Log("Attack hit Player");
        }
        currentState = EnymeState.Cooldown;
        yield return new WaitForSeconds(attackCooldown);
        currentState = EnymeState.Idle;

    }
    // Move to Player function
    private void MoveToTarget()
    {
        Vector2 desired = ((Vector2)player.position - rb.position).normalized;
        Vector2 finalized = AvoidObstacle(desired);
        rb.linearVelocity = finalized * moveSpeed;
        FlipSprite(finalized.x);
    }
    //Avoid Obstacle Object
    private Vector2 AvoidObstacle(Vector2 forward)
    {
        RaycastHit2D centerHit = Physics2D.Raycast(rb.position, forward, obstacleDectectDist, obstacleLayer);
        if (!centerHit) return forward;
        Vector2 leftDir = Quaternion.Euler(0, 0, 60f)*forward;
        Vector2 rightDir = Quaternion.Euler(0, 0, -60f) * forward;

        bool left = Physics2D.Raycast(rb.position, leftDir, obstacleDectectDist, obstacleLayer);
        bool right = Physics2D.Raycast(rb.position, rightDir, obstacleDectectDist, obstacleLayer);

        if (left) return leftDir;
        if (right) return rightDir;
        return Vector2.Perpendicular(forward);

    }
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

}

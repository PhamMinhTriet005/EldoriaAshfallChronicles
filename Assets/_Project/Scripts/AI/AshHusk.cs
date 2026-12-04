using System.Collections;
using Pathfinding;
using UnityEngine;

public class AshHusk : MonoBehaviour
{   
    private enum EnymeState  { Idle, Chase, Attack, Cooldown }
    [Header("Movement and Dectection")]
    [SerializeField] private float moveSpeed = 5f;
    [SerializeField] private float aggoRange = 10f;
    [SerializeField] private float attackRange = 5f;
    [SerializeField] private float obstacleDectectDist = 1f;
    [SerializeField] private float pathTimerInterval = 0.25f;
    [SerializeField] private float nextWaypointDistance = 0.4f;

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
    private Seeker seeker;
    private Path path;
    private int currentWaypoint = 0;
    private float pathTimer = 0f;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
        {
        rb = GetComponent<Rigidbody2D>();
        seeker = GetComponent<Seeker>();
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
        //MoveToTarget();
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

}

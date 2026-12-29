using UnityEngine;
using UnityEngine.AI;

// Hand-written finite state machine. The agent only routes and moves to the chosen destination.
[RequireComponent(typeof(NavMeshAgent))]
[DisallowMultipleComponent]
public class EnemyStateMachine : MonoBehaviour
{
    public enum State { Idle, Walk, Chase, Search, Attack, FollowUp, Recovery, Stagger }

    [SerializeField] private Transform target;
    [Header("Perception")]
    [SerializeField, Min(0)] private float detectionRadius = 6.5f;
    [SerializeField, Range(0, 360)] private float fieldOfView = 135f;
    [SerializeField, Min(0)] private float nearbyRadius = 2.35f;
    [SerializeField, Min(0)] private float loseSightRadius = 9f;
    [SerializeField, Min(0)] private float searchSeconds = 3f;

    [Header("Patrol")]
    [SerializeField, Min(0)] private float patrolRadius = 2.6f;
    [SerializeField, Min(0)] private float idleSeconds = 4f;
    [SerializeField, Min(0.1f)] private float walkSpeed = 1.18f;

    [Header("Pathfinding")]
    [SerializeField, Min(0.05f)] private float repathInterval = 0.2f;
    [SerializeField, Min(0.1f)] private float targetSampleRadius = 2f;

    public State CurrentState { get; private set; }
    public bool AdjustingRange => stepping || retreating;
    public bool AttackInProgress => CurrentState == State.Attack || CurrentState == State.FollowUp;
    public Vector3 Velocity => OnMesh ? agent.velocity : Vector3.zero;
    public float MoveSpeed => Velocity.magnitude;
    public bool SeesTarget { get; private set; }
    public Transform Target
    {
        get => target;
        set { target = value; targetHealth = target ? target.GetComponent<PlayerHealth>() : null; }
    }

    private NavMeshAgent agent;
    private EnemyPoise poise;
    private EnemyHealth health;
    private PlayerHealth targetHealth;
    private WardenAttackAnimation weapon;
    private Vector3 home, lastSeen;
    private Quaternion homeFacing, scanFacing;
    private float chaseSpeed, chaseStop, nextRepath, enteredAt, scanStarted, alertedUntil;
    [Header("Duel spacing")]
    [SerializeField, Min(.5f)] private float crowdDistance = 1.26f;
    [SerializeField, Range(.05f,.4f)] private float plantTime = .14f;
    private int exchanges;
    private bool retreating, stepping;
    private float plantedAt, retreatUntil;
    private int patrolIndex;
    private bool returning, knowsPosition;
    private const float Arrival = 0.22f;
    private bool OnMesh => agent.isActiveAndEnabled && agent.isOnNavMesh;
    private bool Alive => target && target.gameObject.activeInHierarchy && (!targetHealth || targetHealth.CurrentHealth > 0);
    private bool Armed => weapon && weapon.isActiveAndEnabled && weapon.Configured;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        poise = GetComponent<EnemyPoise>();
        health = GetComponent<EnemyHealth>();
        weapon = GetComponent<WardenAttackAnimation>();
        chaseSpeed = agent.speed;
        chaseStop = agent.stoppingDistance;
        home = transform.position;
        homeFacing = transform.rotation;
        Target = target;
    }

    private void OnEnable()
    {
        if (health) health.OnHealthDamaged += Alert;
        agent.updateRotation = false;
        enteredAt = Time.time;
        CurrentState = State.Idle;
        SeesTarget = knowsPosition = returning = false;
        exchanges = 0;
        retreating = stepping = false;
        alertedUntil = -1f;
    }

    private void Start()
    {
        if (!target)
        {
            var player = FindAnyObjectByType<FirstPersonController>();
            if (player) Target = player.transform;
        }
        if (!OnMesh && agent.enabled && Sample(home, 2f, out var spawn)) agent.Warp(spawn);
        if (!OnMesh) Debug.LogWarning("Enemy needs a baked NavMesh under its feet.", this);
        else home = transform.position;
    }

    private void OnDisable()
    {
        if (health) health.OnHealthDamaged -= Alert;
        if (weapon) weapon.CancelSwing();
        StopMoving();
        agent.updateRotation = true;
        agent.speed = chaseSpeed;
        agent.stoppingDistance = chaseStop;
    }

    private void Alert(EnemyHealth.DamageResult hit) => alertedUntil = Time.time + 1.5f;

    private void Update()
    {
        if (poise && poise.Broken)
        {
            if (CurrentState != State.Stagger) Enter(State.Stagger);
            return;
        }
        if (CurrentState == State.Stagger) Enter(State.Recovery);

        if (!Alive)
        {
            knowsPosition = false;
            if (CurrentState != State.Idle && CurrentState != State.Walk) Enter(State.Idle);
        }

        bool visible = SeesTarget = Alive && CanSeePlayer();
        if (visible)
        {
            lastSeen = target.position;
            knowsPosition = true;
        }

        switch (CurrentState)
        {
            case State.Idle:
                if (visible) Enter(State.Chase);
                else if (Time.time - enteredAt >= idleSeconds) BeginPatrol();
                break;
            case State.Walk:
                if (visible) Enter(State.Chase);
                else if (ArrivedOrBlocked()) Enter(State.Idle);
                else FaceTravel();
                break;
            case State.Search:
                if (visible) Enter(State.Chase);
                else Search();
                break;
            case State.Chase:
                if (!visible) Enter(State.Search);
                else Pursue();
                break;
            case State.Attack:
            case State.FollowUp:
                if (Armed && weapon.Swinging) break;
                // Recheck sight, facing and reach after the committed opener.
                if (CurrentState == State.Attack && visible && Armed && weapon.CanFollowUp
                    && InReach() && Facing(target.position, 13f))
                    Enter(State.FollowUp);
                else Enter(State.Recovery);
                break;
            case State.Recovery:
                if (visible)
                {
                    TurnTo(target.position - transform.position);
                    // Leave a punish window, then take a short lateral step on alternate resets.
                    if (!stepping && Armed && !weapon.WasParried && exchanges % 2 == 0
                        && Time.time - enteredAt >= weapon.Recovery - .54f && InReach())
                    {
                        stepping = true;
                        TryStep((exchanges % 4 == 0 ? -1 : 1) * 14f);
                    }
                }
                else if (stepping) StopMoving();
                if (Time.time - enteredAt >= (Armed ? weapon.Recovery : 0f))
                    Enter(visible ? State.Chase : knowsPosition ? State.Search : State.Idle);
                break;
        }
    }

    private void Enter(State next)
    {
        if (next == State.Recovery && AttackInProgress) exchanges++;
        stepping = retreating = false;
        plantedAt = -1;
        CurrentState = next;
        enteredAt = Time.time;
        StopMoving();
        if (next != State.Attack && next != State.FollowUp && weapon && weapon.Swinging)
            weapon.CancelSwing();

        switch (next)
        {
            case State.Chase:
                nextRepath = 0f;
                break;
            case State.Search:
                scanStarted = -1f;
                if (!MoveTo(lastSeen, walkSpeed, Arrival)) BeginScan();
                break;
            case State.Attack:
            case State.FollowUp:
                weapon.BeginSwing(next == State.FollowUp);
                break;
            case State.Idle:
                knowsPosition = false;
                break;
        }
    }

    private bool CanSeePlayer()
    {
        Vector3 delta = target.position - transform.position;
        float range = knowsPosition ? Mathf.Max(loseSightRadius, detectionRadius) : detectionRadius;
        if (delta.sqrMagnitude > range * range) return false;
        if (delta.sqrMagnitude > nearbyRadius * nearbyRadius && Time.time > alertedUntil &&
            !Facing(target.position, fieldOfView * 0.5f)) return false;
        return !Physics.Linecast(transform.position + Vector3.up * 1.58f,
            target.position + Vector3.up * 1.1f, out var block, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore) || block.transform.IsChildOf(target);
    }

    private bool InReach() => (target.position - transform.position).sqrMagnitude <= weapon.Reach * weapon.Reach;

    // Only accept a short, clear path on the current surface. Never route a sidestep around a wall.
    private bool TryStep(float angle)
    {
        if (!OnMesh) return false;
        Vector3 away = Vector3.ProjectOnPlane(transform.position - target.position, Vector3.up);
        if (away.sqrMagnitude < .001f) away = -transform.forward;
        float radius = weapon.Reach - .14f;
        Vector3 goal = target.position + Quaternion.AngleAxis(angle, Vector3.up) * away.normalized * radius;
        if (!Sample(goal, .18f, out var point) || agent.Raycast(point, out _)
            || Physics.Linecast(transform.position + Vector3.up, point + Vector3.up,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
        agent.speed = walkSpeed;
        agent.stoppingDistance = .025f;
        agent.isStopped = false;
        return agent.SetDestination(point);
    }

    private void Pursue()
    {
        if (Armed && InReach())
        {
            TurnTo(target.position - transform.position);
            float range = Vector3.Distance(target.position, transform.position);
            if (plantedAt < 0 && !retreating && range < crowdDistance)
            {
                retreating = TryStep(0);
                retreatUntil = Time.time + .62f;
            }
            if (retreating && range < weapon.Reach - .27f && Time.time < retreatUntil) return;
            retreating = false;
            StopMoving();
            nextRepath = 0;
            if (plantedAt < 0) plantedAt = Time.time;
            if (Time.time - plantedAt >= plantTime && Facing(target.position, 4f)) Enter(State.Attack);
            return;
        }

        plantedAt = -1;
        if (retreating) { retreating = false; nextRepath = 0; }
        if (Time.time >= nextRepath)
        {
            nextRepath = Time.time + repathInterval;
            float stop = Armed ? Mathf.Min(chaseStop, Mathf.Max(0f, weapon.Reach - 0.15f)) : chaseStop;
            if (!MoveTo(lastSeen, chaseSpeed, stop)) StopMoving();
        }
        FaceTravel();
    }

    private void BeginPatrol()
    {
        enteredAt = Time.time;
        if (!OnMesh || patrolRadius <= 0f) return;
        // Alternate short sentry rounds with a return to the guard post.
        var point = home;
        if (!returning)
        {
            var direction = Quaternion.Euler(0f, 90f * (++patrolIndex % 4), 0f) * Vector3.forward;
            point += homeFacing * direction * patrolRadius;
        }
        returning = !returning;
        Enter(State.Walk);
        if (!MoveTo(point, walkSpeed, Arrival)) Enter(State.Idle);
    }

    private void Search()
    {
        if (scanStarted < 0f)
        {
            if (!ArrivedOrBlocked()) { FaceTravel(); return; }
            BeginScan();
        }

        float elapsed = Time.time - scanStarted;
        if (elapsed >= searchSeconds)
        {
            returning = true;
            Enter(State.Idle);
            return;
        }
        float yaw = 23f * Mathf.Sin(2f * Mathf.PI * elapsed / searchSeconds);
        transform.rotation = scanFacing * Quaternion.Euler(0, yaw, 0);
    }

    private void BeginScan()
    {
        StopMoving();
        scanStarted = Time.time;
        scanFacing = transform.rotation;
    }

    private bool Facing(Vector3 point, float angle) =>
        Vector3.Angle(transform.forward, Vector3.ProjectOnPlane(point - transform.position, Vector3.up)) <= angle;

    private void TurnTo(Vector3 direction)
    {
        direction.y = 0;
        if (direction.sqrMagnitude < 0.0001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction),
            agent.angularSpeed * Time.deltaTime);
    }

    private void FaceTravel() { if (OnMesh) TurnTo(agent.desiredVelocity); }

    private bool Sample(Vector3 point, float radius, out Vector3 result)
    {
        var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
        bool found = NavMesh.SamplePosition(point, out var hit, radius, filter);
        result = hit.position;
        return found;
    }

    private bool MoveTo(Vector3 point, float speed, float stop)
    {
        if (!OnMesh || !Sample(point, targetSampleRadius, out var destination)) return false;
        agent.speed = speed;
        agent.stoppingDistance = stop;
        agent.isStopped = false;
        return agent.SetDestination(destination);
    }

    private bool ArrivedOrBlocked()
    {
        if (!OnMesh || Time.time - enteredAt > 12f) return true;
        if (agent.pathPending) return false;
        return !agent.hasPath || agent.pathStatus == NavMeshPathStatus.PathInvalid ||
            agent.remainingDistance <= Arrival + 0.05f;
    }

    private void StopMoving()
    {
        if (!OnMesh) return;
        agent.isStopped = true;
        if (agent.hasPath || agent.pathPending) agent.ResetPath();
        agent.velocity = Vector3.zero;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRadius);
    }
}

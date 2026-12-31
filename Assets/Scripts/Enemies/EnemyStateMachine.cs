using UnityEngine;

[DisallowMultipleComponent]
public class EnemyStateMachine : MonoBehaviour
{
    public enum State { Idle, Walk, Chase, Search, Attack, FollowUp, Recovery, Stagger, Suspicious, Investigate, Return }

    [SerializeField] private Transform target;
    [Header("Perception")]
    [SerializeField, Min(0)] private float detectionRadius = 6.5f;
    [SerializeField, Range(0, 360)] private float fieldOfView = 135f;
    [SerializeField, Min(0)] private float nearbyRadius = 2.35f;
    [SerializeField, Min(0)] private float loseSightRadius = 9f;
    [SerializeField, Min(0)] private float searchSeconds = 3f;

    [SerializeField, Min(.05f)] private float confirmationSeconds = .65f;
    [SerializeField, Min(1)] private float memorySeconds = 16f;
    [SerializeField, Min(.5f)] private float searchRadius = 2.4f;
    [SerializeField, Range(0, 4)] private int extraSearchPoints = 2;

    [Header("Pursuit")]
    [SerializeField, Min(1)] private float leashDistance = 14f;
    [SerializeField, Min(.1f)] private float chaseSpeed = 4.6f;
    [SerializeField, Min(.1f)] private float sprintSpeed = 6.5f;
    [SerializeField, Min(.1f)] private float burstSpeed = 7.5f;
    [SerializeField, Min(0)] private float chaseStop = 1.8f;
    [SerializeField, Min(1)] private float angularSpeed = 360f;

    [Header("Stamina (out of 100)")]
    [SerializeField, Min(1)] private float sprintDrain = 24f;
    [SerializeField, Min(1)] private float staminaRegen = 14f;
    [SerializeField, Range(1, 35)] private float strikeCost = 18f;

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
    public Vector3 Velocity => navigator?.Velocity ?? Vector3.zero;
    public float MoveSpeed => Velocity.magnitude;
    public bool SeesTarget { get; private set; }
    public Transform Target
    {
        get => target;
        set { target = value; targetHealth = target ? target.GetComponent<PlayerHealth>() : null; }
    }

    private DungeonPathfinder navigator, retryProbe;
    private float moveSpeed;
    public float Stamina { get; private set; }
    public float Awareness { get; private set; }
    public bool Exhausted { get; private set; }
    private float regenAt, burstUntil, burstReady, memoryUntil, retryAt;
    private float lastProgress, sampledAt, nextReturnAttempt;
    private Vector3 progressPosition, sampledTarget, blockedTarget;
    private int failedPlans, searchPoint;
    private bool confirmed, returningHome;
    private readonly System.Random patrolRandom = new System.Random();
    private float patrolAngle, searchAngle;
    private EnemyPoise poise;
    private EnemyHealth health;
    private PlayerHealth targetHealth;
    private WardenAttackAnimation weapon;
    private Vector3 home, lastSeen;
    private Quaternion homeFacing, scanFacing;
    private float nextRepath, enteredAt, scanStarted, alertedUntil;
    [Header("Duel spacing")]
    [SerializeField, Min(.5f)] private float crowdDistance = 1.26f;
    [SerializeField, Range(.05f,.4f)] private float plantTime = .14f;
    private int exchanges;
    private bool retreating, stepping;
    private float plantedAt, retreatUntil;
    private bool knowsPosition;
    private const float Arrival = 0.22f;
    private bool Alive => target && target.gameObject.activeInHierarchy && (!targetHealth || targetHealth.CurrentHealth > 0);
    private bool Armed => weapon && weapon.isActiveAndEnabled && weapon.Configured;

    private void Awake()
    {
        navigator = new DungeonPathfinder(transform);
        poise = GetComponent<EnemyPoise>();
        health = GetComponent<EnemyHealth>();
        weapon = GetComponent<WardenAttackAnimation>();
        home = transform.position;
        homeFacing = transform.rotation;
        Target = target;
    }

    private void OnEnable()
    {
        if (health) health.OnHealthDamaged += Alert;
        enteredAt = Time.time;
        CurrentState = State.Idle;
        SeesTarget = knowsPosition = confirmed = returningHome = Exhausted = false;
        Stamina = 100;
        Awareness = 0;
        regenAt = retryAt = memoryUntil = burstUntil = burstReady = 0;
        patrolAngle = (float)patrolRandom.NextDouble() * 360f;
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
    }

    private void OnDisable()
    {
        if (health) health.OnHealthDamaged -= Alert;
        if (weapon) weapon.CancelSwing();
        StopMoving();
    }

    private void Alert(EnemyHealth.DamageResult hit) => alertedUntil = Time.time + 1.5f;

    private void Update()
    {
        if (Time.deltaTime <= 0) return;
        if (!AttackInProgress && Time.time >= regenAt)
            Stamina = Mathf.Min(100, Stamina + staminaRegen * Time.deltaTime);
        if (Stamina >= 40) Exhausted = false;
        UpdateState();
        navigator.Tick(moveSpeed, Time.deltaTime);
        if (CurrentState == State.Chase && MoveSpeed > chaseSpeed + .05f)
            Spend(sprintDrain * Time.deltaTime);
    }

    private void Spend(float amount)
    {
        Stamina = Mathf.Max(0, Stamina - amount);
        regenAt = Time.time + .8f;
        if (Stamina < strikeCost) Exhausted = true;
    }

    private void UpdateState()
    {
        if (poise && poise.Broken)
        {
            SeesTarget = false;
            if (CurrentState != State.Stagger) Enter(State.Stagger);
            return;
        }
        if (CurrentState == State.Stagger) Enter(State.Recovery);

        if (!Alive)
        {
            Forget();
            if (CurrentState != State.Idle && CurrentState != State.Walk && CurrentState != State.Return)
                Enter(State.Return);
        }

        bool visible = SeesTarget = Alive && CanSeePlayer();
        bool pursuing = CurrentState == State.Chase || CurrentState == State.Investigate ||
                        CurrentState == State.Search || CurrentState == State.Suspicious;
        // Finish committed strikes. A guard beyond its post boundary must disengage.
        if (pursuing && (!InsideLeash(transform.position) || (visible && !InsideLeash(target.position))))
        {
            Enter(State.Return);
            return;
        }

        bool canEngage = visible && CanEngage();
        bool detected = Observe(canEngage);
        switch (CurrentState)
        {
            case State.Idle:
            case State.Walk:
                if (detected) Enter(State.Chase);
                else if (canEngage) Enter(State.Suspicious);
                else if (CurrentState == State.Walk)
                {
                    if (ArrivedOrBlocked()) Enter(State.Idle);
                    else FaceTravel();
                }
                else if (Time.time - enteredAt >= idleSeconds) BeginPatrol();
                break;
            case State.Suspicious:
                if (detected) Enter(State.Chase);
                else if (!visible) Enter(State.Investigate);
                else TurnTo(lastSeen - transform.position);
                break;
            case State.Investigate:
                if (detected) Enter(State.Chase);
                else if (canEngage) Enter(State.Suspicious);
                else if (ArrivedOrBlocked()) Enter(State.Search);
                else FaceTravel();
                break;
            case State.Search:
                if (detected) Enter(State.Chase);
                else if (canEngage) Enter(State.Suspicious);
                else Search();
                break;
            case State.Return:
                if (detected) Enter(State.Chase);
                else if (canEngage) Enter(State.Suspicious);
                else ReturnHome();
                break;
            case State.Chase:
                if (!detected) Enter(State.Investigate);
                else Pursue();
                break;
            case State.Attack:
            case State.FollowUp:
                if (Armed && weapon.Swinging) break;
                // Recheck sight, facing and reach after the committed opener.
                if (CurrentState == State.Attack && visible && Armed && !Exhausted && weapon.CanFollowUp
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
                        stepping = TryStep((exchanges % 4 == 0 ? -1 : 1) * 14f);
                    }
                }
                else if (stepping) StopMoving();
                if (Time.time - enteredAt >= (Armed ? weapon.Recovery : 0f))
                    Enter(detected ? State.Chase : knowsPosition && InsideLeash(transform.position)
                        ? State.Investigate : State.Return);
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
                failedPlans = 0;
                lastProgress = sampledAt = Time.time;
                progressPosition = transform.position;
                sampledTarget = lastSeen;
                break;
            case State.Investigate:
                MoveTo(lastSeen, 2.2f, Arrival);
                break;
            case State.Search:
                searchPoint = 0;
                searchAngle = transform.eulerAngles.y;
                BeginScan();
                break;
            case State.Return:
                nextReturnAttempt = 0f;
                break;
            case State.Attack:
            case State.FollowUp:
                Spend(strikeCost);
                weapon.BeginSwing(next == State.FollowUp);
                break;
        }
    }

    private bool InsideLeash(Vector3 point) => (point - home).sqrMagnitude <= leashDistance * leashDistance;

    private void Forget()
    {
        knowsPosition = confirmed = false;
        Awareness = 0;
    }

    private bool CanEngage()
    {
        if (!InsideLeash(target.position) || !InsideLeash(transform.position)) return false;
        if (CurrentState == State.Return && Vector3.Distance(target.position, home) > leashDistance * .8f)
            return false;
        if (retryAt <= 0) return true;
        if ((target.position - blockedTarget).sqrMagnitude <= 1f)
        {
            if (Time.time < retryAt) return false;
            // Test whether a barrier has opened without overwriting a search or return route.
            retryAt = Time.time + 8f;
            retryProbe ??= new DungeonPathfinder(transform);
            if (!retryProbe.Plan(target.position, target, targetSampleRadius, 0)) return false;
        }
        retryAt = 0;
        return true;
    }

    private bool Observe(bool canEngage)
    {
        if (!canEngage)
        {
            if (Time.time >= memoryUntil) Forget();
            else Awareness = Mathf.MoveTowards(Awareness, 0, Time.deltaTime / memorySeconds);
            return false;
        }

        lastSeen = target.position;
        knowsPosition = true;
        memoryUntil = Time.time + memorySeconds;
        bool immediate = Time.time <= alertedUntil || (lastSeen - transform.position).sqrMagnitude <= nearbyRadius * nearbyRadius;
        Awareness = immediate || confirmed ? 1f : Mathf.Min(1f, Awareness + Time.deltaTime / confirmationSeconds);
        confirmed = Awareness >= 1f;
        return confirmed;
    }

    private bool CanSeePlayer()
    {
        Vector3 delta = target.position - transform.position;
        float range = confirmed ? Mathf.Max(loseSightRadius, detectionRadius) : detectionRadius;
        if (delta.sqrMagnitude > range * range) return false;
        if (Time.time > alertedUntil &&
            !Facing(target.position, fieldOfView * 0.5f)) return false;
        return !Physics.Linecast(transform.position + Vector3.up * 1.58f,
            target.position + Vector3.up * 1.1f, out var block, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore) || block.transform.IsChildOf(target);
    }

    private bool InReach() => (target.position - transform.position).sqrMagnitude <= weapon.Reach * weapon.Reach;

    // Only accept a short, clear path on the current surface. Never route a sidestep around a wall.
    private bool TryStep(float angle)
    {
        Vector3 away = Vector3.ProjectOnPlane(transform.position - target.position, Vector3.up);
        if (away.sqrMagnitude < .001f) away = -transform.forward;
        float radius = weapon.Reach - .14f;
        Vector3 goal = target.position + Quaternion.AngleAxis(angle, Vector3.up) * away.normalized * radius;
        if (Physics.Linecast(transform.position + Vector3.up, goal + Vector3.up,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
        moveSpeed = walkSpeed;
        return navigator.Plan(goal, target, .18f, .025f, directOnly: true);
    }

    private void Pursue()
    {
        if (!Armed && (target.position - transform.position).sqrMagnitude <= (chaseStop + .05f) * (chaseStop + .05f))
        {
            lastProgress = Time.time;
            StopMoving();
            TurnTo(target.position - transform.position);
            return;
        }
        if (Armed && InReach())
        {
            lastProgress = Time.time;
            TurnTo(target.position - transform.position);
            if (Exhausted) { StopMoving(); plantedAt = -1; return; }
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
            Vector3 here = transform.position;
            if ((here - progressPosition).sqrMagnitude > .04f)
            {
                lastProgress = Time.time;
                progressPosition = here;
            }
            float pace = PursuitSpeed(here);
            if (MoveTo(lastSeen, pace, stop)) failedPlans = 0;
            else
            {
                StopMoving();
                failedPlans++;
            }

            // A successful plan can still stall against a newly closed door.
            if (failedPlans >= 3 || Time.time - lastProgress > 1.6f)
            {
                blockedTarget = lastSeen;
                retryAt = Time.time + 8f;
                Enter(State.Search);
                return;
            }
        }
        FaceTravel();
    }

    private float PursuitSpeed(Vector3 here)
    {
        Vector3 offset = lastSeen - here;
        float elapsed = Time.time - sampledAt;
        float fleeing = elapsed > .01f ? Vector3.Dot(lastSeen - sampledTarget, offset.normalized) / elapsed : 0;
        sampledTarget = lastSeen;
        sampledAt = Time.time;
        if (Exhausted) return 2.6f;
        if (offset.magnitude < 3f || fleeing < 4.2f) return chaseSpeed;
        if (offset.magnitude >= 5f && Time.time >= burstReady && Stamina >= 55f)
        {
            burstUntil = Time.time + 1.25f;
            burstReady = Time.time + 5f;
        }
        return Time.time < burstUntil ? burstSpeed : sprintSpeed;
    }

    private void BeginPatrol()
    {
        enteredAt = Time.time;
        if (patrolRadius <= 0f) return;
        Enter(State.Walk);
        returningHome = !returningHome;
        if (!returningHome && MoveTo(home, walkSpeed, Arrival)) return;
        for (int i = 0; i < 4; i++)
        {
            patrolAngle += 60f + 120f * (float)patrolRandom.NextDouble();
            float radius = Mathf.Min(patrolRadius, leashDistance) * (.55f + .45f * (float)patrolRandom.NextDouble());
            var point = home + homeFacing * Quaternion.Euler(0, patrolAngle, 0) * Vector3.forward * radius;
            if (MoveTo(point, walkSpeed, Arrival)) return;
        }
        Enter(State.Idle);
    }

    private void ReturnHome()
    {
        if ((transform.position - home).sqrMagnitude < .36f)
        {
            StopMoving();
            transform.rotation = Quaternion.RotateTowards(transform.rotation, homeFacing, angularSpeed * Time.deltaTime);
            if (Quaternion.Angle(transform.rotation, homeFacing) < 1f)
            {
                returningHome = false;
                Enter(State.Idle);
            }
            return;
        }

        if (navigator.Moving) FaceTravel();
        else if (Time.time >= nextReturnAttempt)
        {
            nextReturnAttempt = Time.time + 2f;
            MoveTo(home, 2.2f, Arrival);
        }
    }

    private void Search()
    {
        if (!knowsPosition || Time.time - enteredAt > 14f)
        {
            Enter(State.Return);
            return;
        }
        if (scanStarted < 0f)
        {
            if (navigator.Moving) { FaceTravel(); return; }
            BeginScan();
        }

        float elapsed = Time.time - scanStarted;
        float duration = searchPoint == 0 ? searchSeconds : searchSeconds * .5f;
        if (elapsed < duration)
        {
            float yaw = 58f * Mathf.Sin(2f * Mathf.PI * elapsed / duration);
            transform.rotation = scanFacing * Quaternion.Euler(0, yaw, 0);
            return;
        }

        // Search the remembered location, never the hidden player's actual position.
        while (searchPoint < extraSearchPoints)
        {
            float angle = searchAngle + (searchPoint % 2 == 0 ? 1 : -1) * (55f + 30f * (searchPoint / 2));
            searchPoint++;
            var point = lastSeen + Quaternion.Euler(0, angle, 0) * Vector3.forward * searchRadius;
            if (!InsideLeash(point) || !MoveTo(point, 2.2f, Arrival)) continue;
            scanStarted = -1f;
            return;
        }
        Enter(State.Return);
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
            angularSpeed * Time.deltaTime);
    }

    private void FaceTravel() => TurnTo(navigator.Direction);

    private bool MoveTo(Vector3 point, float speed, float stop)
    {
        moveSpeed = speed;
        return navigator.Plan(point, target, targetSampleRadius, stop);
    }

    private bool ArrivedOrBlocked() => !navigator.Moving || Time.time - enteredAt > 12f;

    private void StopMoving() => navigator?.Stop();

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRadius);
    }
}

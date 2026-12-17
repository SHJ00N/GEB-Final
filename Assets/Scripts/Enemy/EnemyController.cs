using System.Collections;
using EnemyAI;
using UnityEngine;
using UnityEngine.AI;
using static EnemyAI.BehaviourTree;

[DisallowMultipleComponent]
[RequireComponent(typeof(NavMeshAgent), typeof(EnemyLockOnTarget), typeof(Collider))]
[RequireComponent(typeof(Health))]
public sealed class EnemyController : MonoBehaviour
{
    public enum Activity { Idle, Patrol, Chase, Attack, Return, Hit, Dead }

    private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");
    private static readonly int WalkState = Animator.StringToHash("Base Layer.Walk");
    internal static readonly int AttackState = Animator.StringToHash("Base Layer.Attack");
    internal const float AttackContactTime = 15f / 45f;
    private static readonly int HitState = Animator.StringToHash("Base Layer.Hit");
    private static readonly int DeathState = Animator.StringToHash("Base Layer.Death");
    private static readonly int WalkRate = Animator.StringToHash("WalkRate");
    private static readonly int ActionRate = Animator.StringToHash("ActionRate");

    // Both clips run at 30 fps. Preserve the initial recoil and the actual swing.
    private const float RecoilTime = 3f / 30f;
    private const float RecoveryTime = 9f / 30f;
    private const float WindupTime = 10f / 30f;
    private const float CorpseLifetime = 10f;

    [SerializeField] private Animator animator;
    [SerializeField] private MeleeTrigger sword;
    [SerializeField] private MeleeTrigger stomp;
    [SerializeField] private PlayerController player;
    [SerializeField, Min(1)] private int attackDamage = 20;
    [SerializeField, Min(0f)] private float sightDistance = 7f;
    [SerializeField, Range(0f, 360f)] private float viewAngle = 110f;
    [SerializeField, Min(0.1f)] private float forgetDelay = 4f;
    [SerializeField, Min(0.1f)] private float chaseSpeed = 2.6f;
    [SerializeField, Min(0.1f)] private float attackRange = 1.65f;
    [SerializeField, Min(0f)] private float attackCooldown = 0.5f;
    [SerializeField, Min(0.2f)] private float hitStunDuration = 0.85f;
    [SerializeField, Min(0.1f)] private float attackWindupDuration = 0.78f;

    [Header("Patrol (no points = stand guard or circle)")]
    [SerializeField] private Transform[] patrolPoints = System.Array.Empty<Transform>();
    [SerializeField, Min(0.1f)] private float patrolSpeed = 1.3f;
    [SerializeField, Min(0f)] private float waitAtPoint = 1.5f;
    [SerializeField] private bool patrolCircuit;
    [SerializeField, Min(1f)] private float circuitRadius = 6f;
    [SerializeField] private EnemyController patrolLeader;
    [SerializeField] private Vector3 formationOffset;
    [SerializeField, Min(0.1f)] private float walkClipSpeed = 1.5f;
    [SerializeField, Min(0f)] private float deathStartSeconds;

    internal Collider Body { get; private set; }
    internal EnemyController[] Group { private get; set; }
    public Activity CurrentActivity { get; private set; }
    public bool InCombat { get; private set; }
    public int Health => vitality.Current;
    internal Vector3 ActivationPosition => patrolLeader != null && patrolLeader.enabled && !InCombat
        ? patrolLeader.transform.position : transform.position;

    private Health vitality;
    private NavMeshAgent agent;
    private MeleeImpact impact;
    private Node root;
    private Vector3 home;
    private Quaternion homeFacing;
    private Vector3 lastKnownPosition;
    private float forgetAt;
    private float waitUntil;
    private float nextAttack;
    private float stepDistance;
    private int waypoint;
    private int animationState;
    private bool attacking;
    private bool hitResolved;
    private bool hitPending;

#if UNITY_EDITOR
    private readonly CombatDebug attackDebug = new CombatDebug(new Color(1f, 0.09f, 0.12f));

    private void LateUpdate()
    {
        var trigger = stomp != null ? stomp : sword;
        if (trigger != null)
            attackDebug.DrawBlade(trigger.Blade);
    }
#endif

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        Body = GetComponent<Collider>();
        impact = GetComponentInChildren<MeleeImpact>();
        agent.updateRotation = false;
        home = transform.position;
        homeFacing = transform.rotation;
        vitality = GetComponent<Health>();
        if (player == null)
            player = FindFirstObjectByType<PlayerController>();
    }

    private void OnEnable()
    {
        vitality.Died += Die;
        if (root != null)
            return;
        // Unity does not preserve behaviour tree delegates across a script reload.
        root = Selector(
            Sequence(Condition(() => CurrentActivity == Activity.Hit), RecoverFromHit),
            Sequence(Condition(() => attacking), FinishAttack),
            Sequence(Condition(TrackPlayer), Selector(
                Sequence(Condition(InReach), Engage),
                Chase)),
            Sequence(Condition(() => patrolLeader != null && patrolLeader.isActiveAndEnabled), FollowLeader),
            Sequence(Condition(() => patrolPoints.Length > 0), Patrol),
            Sequence(Condition(() => patrolCircuit), PatrolCircuit),
            StandGuard);
    }

    private void Update()
    {
        if (vitality.IsDead)
        {
            Die();
            return;
        }
        if (!agent.isOnNavMesh || Time.deltaTime <= 0f)
            return;

        root();
        if (!attacking && CurrentActivity != Activity.Hit)
        {
            float speed = agent.velocity.magnitude;
            if (stomp == null && !agent.isStopped && speed > 0.08f)
            {
                stepDistance += speed * Time.deltaTime;
                if (stepDistance >= 0.75f)
                {
                    stepDistance %= 0.75f;
                    CombatAudio.Play(Sound.SkeletonStep, transform.position);
                }
            }
            animator.SetFloat(WalkRate, Mathf.Clamp(speed / walkClipSpeed, patrolCircuit ? 0f : 0.5f, 1.85f));
            Play(speed > 0.08f && !agent.isStopped ? WalkState : IdleState);
        }
    }

    private void OnDisable()
    {
        vitality.Died -= Die;
        if (sword != null)
            sword.Close();
        if (stomp != null)
            stomp.Close();
#if UNITY_EDITOR
        attackDebug.Release();
#endif
        if (agent != null && agent.isOnNavMesh)
            agent.ResetPath();
        InCombat = false;
        attacking = false;
        animationState = 0;
        stepDistance = 0f;
    }

    private void OnDestroy() => EnemyPool.Forget(this);

    public void TakeDamage(int amount, PlayerController attacker, MeleeTrigger incoming = null)
    {
        if (amount <= 0 || attacker == null || !isActiveAndEnabled || Health <= 0)
            return;

        // Alert the group before a killing blow disables this controller.
        ReportPlayer(attacker);
        if (impact != null)
            impact.Play(MeleeImpact.Surface.Bone, Body, attacker.transform.position, incoming);
        vitality.TakeDamage(amount);
        if (vitality.IsDead)
            return;

        CombatAudio.Play(stomp == null ? Sound.SkeletonHit : Sound.DinoHit, transform.position);
        // A heavy stomp can only be interrupted by death.
        if (stomp != null)
            return;

        attacking = false;
        if (sword != null)
            sword.Close();
        if (agent.isOnNavMesh)
            Stop();

        CurrentActivity = Activity.Hit;
        hitPending = true;
    }

    private void Die()
    {
        if (CurrentActivity == Activity.Dead)
            return;

        CurrentActivity = Activity.Dead;
        CombatAudio.Play(stomp == null ? Sound.SkeletonDeath : Sound.DinoDeath, transform.position);
        GetComponent<EnemyLockOnTarget>().enabled = false;
        Body.enabled = false;
        EnemyPool.TrackCorpse(this);
        StartCoroutine(ReturnAfterDeath());
        enabled = false;
        agent.enabled = false;
        animator.CrossFadeInFixedTime(DeathState, 0.06f, 0, deathStartSeconds);
    }

    private IEnumerator ReturnAfterDeath()
    {
        yield return new WaitForSeconds(CorpseLifetime);
        EnemyPool.Return(this);
    }

    internal void Disengage()
    {
        if (!enabled || !(InCombat || CurrentActivity is Activity.Chase or Activity.Attack
                or Activity.Hit or Activity.Return))
            return;

        // Close active hitboxes and detach the agent before moving back to its post.
        // A distant group member can receive an alert before its first Awake.
        bool active = gameObject.activeSelf;
        if (active)
            gameObject.SetActive(false);
        ResetPost();
        if (active)
            gameObject.SetActive(true);
    }

    private void ResetPost()
    {
        if (agent != null)
            transform.SetPositionAndRotation(home, homeFacing);
        InCombat = attacking = false;
        CurrentActivity = Activity.Idle;
        lastKnownPosition = default;
        forgetAt = waitUntil = nextAttack = 0f;
        waypoint = 0;
        hitPending = hitResolved = false;
    }

    // Called while inactive, before OnEnable rebuilds the behaviour tree.
    internal void ResetForReuse()
    {
        ResetPost();
        vitality.ResetForReuse();
        Body.enabled = true;
        GetComponent<EnemyLockOnTarget>().enabled = true;
        agent.enabled = true;
        enabled = true;
    }

    private Status RecoverFromHit()
    {
        // The Animator still reports the interrupted pose until it evaluates the crossfade.
        if (hitPending)
        {
            hitPending = false;
            animator.SetFloat(ActionRate, 1f);
            animator.CrossFadeInFixedTime(HitState, 0.045f, 0, 0f);
            animationState = HitState;
            return Status.Running;
        }

        AnimatorStateInfo pose = ActivePose();
        if (pose.fullPathHash == HitState && pose.normalizedTime < 12f / 14f)
        {
            if (pose.normalizedTime >= 3f / 14f)
                animator.SetFloat(ActionRate, RecoveryTime / (hitStunDuration - RecoilTime));
            return Status.Running;
        }

        CurrentActivity = Activity.Idle;
        nextAttack = Mathf.Max(nextAttack, Time.time + 0.12f);
        return Status.Success;
    }

    private void ReportPlayer(PlayerController target)
    {
        RememberPlayer(target);
        if (Group == null)
            return;

        // Only direct sightings and hits refresh the group, never a received alert.
        foreach (var ally in Group)
        {
            if (ally != null && ally != this && ally.enabled)
                ally.RememberPlayer(target);
        }
    }

    private void RememberPlayer(PlayerController target)
    {
        player = target;
        InCombat = true;
        lastKnownPosition = player.transform.position;
        forgetAt = Time.time + forgetDelay;
        waitUntil = 0f;
    }

    private bool TrackPlayer()
    {
        if (player == null || !player.isActiveAndEnabled || player.AtCamp)
        {
            InCombat = false;
            return false;
        }

        Vector3 offset = player.transform.position - transform.position;
        float range = InCombat ? sightDistance * 1.5f : sightDistance;
        if (offset.sqrMagnitude <= range * range
            && (InCombat || Vector3.Angle(transform.forward, Horizontal(offset)) <= viewAngle * 0.5f)
            && CanSeePlayer())
        {
            ReportPlayer(player);
        }
        else if (Time.time >= forgetAt)
        {
            InCombat = false;
        }

        return InCombat;
    }

    private bool CanSeePlayer()
    {
        Vector3 eyes = transform.position + Vector3.up * 1.55f;
        Vector3 target = player.transform.position + Vector3.up * 0.9f;
        return !Physics.Linecast(eyes, target, out RaycastHit hit, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(player.transform);
    }

    private bool InReach() =>
        (player.transform.position - transform.position).sqrMagnitude <= attackRange * attackRange
        && CanSeePlayer();

    private Status Engage()
    {
        Stop();
        CurrentActivity = Activity.Attack;
        Vector3 direction = Horizontal(player.transform.position - transform.position);
        Face(direction);
        if (Time.time >= nextAttack && Vector3.Angle(transform.forward, direction) < 15f)
        {
            attacking = true;
            hitResolved = false;
            if (stomp == null)
                animator.SetFloat(ActionRate, WindupTime / attackWindupDuration);
            Play(AttackState);
        }

        return Status.Running;
    }

    private AnimatorStateInfo ActivePose() =>
        animator.IsInTransition(0)
            ? animator.GetNextAnimatorStateInfo(0)
            : animator.GetCurrentAnimatorStateInfo(0);

    private Status FinishAttack()
    {
        AnimatorStateInfo pose = ActivePose();
        if (pose.fullPathHash == AttackState && stomp == null)
        {
            // The arm reaches the top of the windup at frame 10, five frames before contact.
            if (pose.normalizedTime >= 10f / 45f)
                animator.SetFloat(ActionRate, 1f);

            // Keep frame 15 as the single impact marker, including contacts between physics ticks.
            if (!hitResolved && (AttackContactTime - pose.normalizedTime) * pose.length <= MeleeTrigger.ContactSeconds)
            {
                if (!sword.Blade.enabled)
                    CombatAudio.Play(Sound.SkeletonSwing, transform.position);
                sword.Sample(transform.position + Vector3.up * 1.2f);
            }

            if (!hitResolved && pose.normalizedTime >= AttackContactTime)
                ResolveContact(sword);
        }

        if (pose.fullPathHash == AttackState && pose.normalizedTime < 0.94f)
            return Status.Running;

        if (sword != null)
            sword.Close();
        attacking = false;
        nextAttack = Time.time + attackCooldown;
        return Status.Success;
    }

    // Called by the planted forefeet event. No sweep or contacts during the windup.
    internal bool TryStomp()
    {
        if (!isActiveAndEnabled || !attacking || hitResolved || stomp == null || Health <= 0)
            return false;

        CombatAudio.Play(Sound.DinoStomp, transform.position);
        stomp.Sample(transform.position);
        ResolveContact(stomp);
        return true;
    }

    private void ResolveContact(MeleeTrigger trigger)
    {
        hitResolved = true;
#if UNITY_EDITOR
        attackDebug.MarkContact(trigger.Blade);
#endif
        if (player != null && player.isActiveAndEnabled && CanSeePlayer())
            player.ReceiveHit(transform.position, trigger, attackDamage);
        trigger.Close();
    }

    private Status Chase()
    {
        CurrentActivity = Activity.Chase;
        MoveTo(lastKnownPosition, chaseSpeed, 0.6f);
        return Status.Running;
    }

    private Status FollowLeader()
    {
        // Escorts sharing the route continue the current leg if their leader dies.
        int leg = patrolLeader.waypoint;
        if (leg < patrolPoints.Length && leg < patrolLeader.patrolPoints.Length
            && patrolPoints[leg] == patrolLeader.patrolPoints[leg])
            waypoint = leg;

        var guide = patrolLeader.transform;
        Vector3 slot = guide.TransformPoint(formationOffset);
        Vector3 velocity = patrolLeader.agent.velocity;
        if (!NavMesh.SamplePosition(slot + velocity * 0.65f, out var target, 2f, agent.areaMask))
            return Status.Failure;

        float gap = Horizontal(target.position - transform.position).magnitude;
        float speed = Mathf.Clamp(velocity.magnitude + (gap - 0.8f) * 0.8f, patrolSpeed * 0.5f, chaseSpeed);
        CurrentActivity = Activity.Patrol;
        MoveTo(target.position, speed, 0.18f);
        return Status.Running;
    }

    private Status Patrol()
    {
        if (Time.time < waitUntil)
            return Wait();

        Transform point = patrolPoints[waypoint];
        // Continuous patrols steer toward the next leg before braking at the corner.
        float arrival = waitAtPoint > 0f ? 0.3f : 1.15f;
        if (point == null || Horizontal(point.position - transform.position).sqrMagnitude < arrival * arrival)
        {
            waypoint = (waypoint + 1) % patrolPoints.Length;
            if (waitAtPoint > 0f)
            {
                waitUntil = Time.time + waitAtPoint;
                return Wait();
            }
            point = patrolPoints[waypoint];
            if (point == null)
                return Status.Failure;
        }

        CurrentActivity = Activity.Patrol;
        MoveTo(point.position, patrolSpeed, 0.15f);
        return Status.Running;
    }

    // A standalone roaming prefab needs no scene waypoints. Look ahead on the
    // circle so a large animal can turn continuously without reversing in place.
    private Status PatrolCircuit()
    {
        CurrentActivity = Activity.Patrol;
        Vector3 center = home + homeFacing * Vector3.left * circuitRadius;
        Vector3 radial = Horizontal(transform.position - center).normalized;
        Vector3 next = center + Quaternion.AngleAxis(-18f, Vector3.up) * radial * circuitRadius;
        MoveTo(next, patrolSpeed, 0.15f);
        return Status.Running;
    }

    private Status StandGuard()
    {
        if (Horizontal(home - transform.position).sqrMagnitude > 0.09f)
        {
            CurrentActivity = Activity.Return;
            MoveTo(home, patrolSpeed, 0.15f);
            return Status.Running;
        }

        Face(homeFacing * Vector3.forward);
        return Wait();
    }

    private Status Wait()
    {
        CurrentActivity = Activity.Idle;
        Stop();
        return Status.Running;
    }

    private void MoveTo(Vector3 destination, float speed, float stopDistance)
    {
        agent.speed = speed;
        agent.stoppingDistance = stopDistance;
        agent.isStopped = false;
        if (!agent.pathPending && (!agent.hasPath || Horizontal(agent.destination - destination).sqrMagnitude > 0.04f))
            agent.SetDestination(destination);
        Face(agent.desiredVelocity);
    }

    private void Stop()
    {
        if (!agent.isStopped)
        {
            agent.ResetPath();
            agent.isStopped = true;
        }
    }

    private void Face(Vector3 direction)
    {
        if (direction.sqrMagnitude > 0.0001f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction),
                agent.angularSpeed * Time.deltaTime);
    }

    private void Play(int state)
    {
        if (animationState == state)
            return;
        animator.CrossFadeInFixedTime(state, 0.1f, 0, 0f);
        animationState = state;
    }

    private static Vector3 Horizontal(Vector3 v) => new Vector3(v.x, 0f, v.z);
}

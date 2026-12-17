using UnityEngine;

[RequireComponent(typeof(CharacterController), typeof(Health), typeof(PlayerStamina))]
public class PlayerController : MonoBehaviour
{
    private const float StrafeInputGrace = 0.06f;
    private const float StrafeStopDamping = 0.12f;

    private static readonly int MoveSpeed = Animator.StringToHash("MoveSpeed");
    private static readonly int LockOnStrafe = Animator.StringToHash("LockOnStrafe");
    private static readonly int LockOnStrafeWeight = Animator.StringToHash("LockOnStrafeWeight");
    private static readonly int LockOnBack = Animator.StringToHash("LockOnBack");
    private static readonly int Grounded = Animator.StringToHash("IsGrounded");
    private static readonly int Crouching = Animator.StringToHash("IsCrouching");
    private static readonly int Guarding = Animator.StringToHash("IsGuarding");
    private static readonly int Roll = Animator.StringToHash("Base Layer.Standing.Roll");
    private static readonly int Death = Animator.StringToHash("Base Layer.Death");
    private static readonly int HitTag = Animator.StringToHash("Hit");
    private static readonly int GuardHitTag = Animator.StringToHash("GuardHit");
    private static readonly int FrontHit = Animator.StringToHash("Base Layer.Standing.Front Hit");
    private static readonly int BackHit = Animator.StringToHash("Base Layer.Standing.Back Hit");
    private static readonly int GuardHit = Animator.StringToHash("Base Layer.Standing.Guard Hit");
    private static readonly int CrouchHit = Animator.StringToHash("Base Layer.Crouching.Crouch Hit");
    private static readonly int CrouchGuardHit = Animator.StringToHash("Base Layer.Crouching.Crouch Guard Hit");

    // Distance fraction over the clip. Push off, roll over the shoulder, then plant the feet.
    private static readonly AnimationCurve RollTravel = new AnimationCurve(
        new Keyframe(0f, 0f, 0f, 0f),
        new Keyframe(0.16f, 0.045f, 0.8f, 0.8f),
        new Keyframe(0.35f, 0.30f, 1.7f, 1.7f),
        new Keyframe(0.52f, 0.64f, 1.9f, 1.9f),
        new Keyframe(0.72f, 0.91f, 0.85f, 0.85f),
        new Keyframe(0.88f, 1f, 0f, 0f));

    [SerializeField] private Animator animator;
    [SerializeField, Min(0f)] private float walkSpeed = 1.5f;
    [SerializeField, Min(0f)] private float runSpeed = 4.1f;
    [SerializeField, Min(0f)] private float crouchSpeed = 0.65f;
    [SerializeField, Min(0f)] private float turnSpeed = 720f;
    [SerializeField, Min(0.1f)] private float crouchHeight = 1.2f;
    [SerializeField, Min(0f)] private float movingCrouchAutoStandDelay = 0.4f;
    [SerializeField, Min(0f)] private float rollDistance = 3.2f;
    [SerializeField, Range(0f, 1f), Tooltip("Fraction of the roll clip protected from hits, starting at push-off.")]
    private float rollInvulnerabilityEnd = 0.625f;
    [SerializeField, Min(0f)] private float jumpHeight = 1f;
    [SerializeField, Min(0.01f)] private float gravity = 9.81f;

    [Header("Attacks")]
    [SerializeField, Min(0.05f)] private float forceAttackHoldTime = 0.45f;

    [Header("Third Person Camera")]
    [SerializeField] private Transform cameraTarget;
    [SerializeField, Min(0f)] private float mouseLookSensitivity = 1f;
    [SerializeField, Min(0f)] private float stickLookSpeed = 180f;
    [SerializeField] private float cameraBottomClamp = -30f;
    [SerializeField] private float cameraTopClamp = 70f;
    [SerializeField] private float lockOnCameraPitch = 14f;

    private CharacterController characterController;
    private Health health;
    private PlayerStamina stamina;
    private PlayerRest rest;
    private SessionMenu sessionMenu;
    private PlayerLockOn lockOn;
    private PlayerCombat combat;
    private PlayerLandingDust landingDust;
    private MeleeImpact impact;
    private bool isGuarding;
    private int pendingHit;
    private bool hasLockOnStrafeParameters;
    private float strafeGraceRemaining;
    private float standingHeight;
    private Vector3 standingCenter;
    private float verticalSpeed;
    private float stepDistance;
    private bool isCrouching;
    private float movingCrouchTimeRemaining;
    private Vector3 rollDirection;
    private bool rollInvulnerable;
    private float previousRollTravel;
    private float cameraYaw;
    private float cameraPitch;
    private Vector3 cameraTargetOffset;
    private bool ownsCursorLock;
    private bool wasJumpHeld;
    private bool wasCrouchHeld;
    private bool wasAttackHeld;
    private bool wasMouseAttackHeld;
    private bool attackUsesMouse;
    private bool wasCursorReleaseHeld;
    private Collider[] standingOverlaps = new Collider[8];
    private PlayerAttacks attacks = new PlayerAttacks();

    // An unblocked hit still counts when the current attack resists stagger.
    public event System.Action<Vector3> HitReceived;
    internal bool AtTitle => rest != null && rest.AtTitle;
    internal bool AtCamp => rest != null && rest.AtCamp;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        health = GetComponent<Health>();
        stamina = GetComponent<PlayerStamina>();
        rest = GetComponent<PlayerRest>();
        sessionMenu = GetComponent<SessionMenu>();
        lockOn = GetComponent<PlayerLockOn>();
        combat = GetComponent<PlayerCombat>();
        landingDust = GetComponentInChildren<PlayerLandingDust>();
        impact = GetComponentInChildren<MeleeImpact>();
        standingHeight = characterController.height;
        standingCenter = characterController.center;

        if (lockOn != null && animator != null && animator.runtimeAnimatorController != null)
        {
            bool hasStrafeDirection = false;
            bool hasStrafeWeight = false;
            bool hasBack = false;
            foreach (AnimatorControllerParameter parameter in animator.parameters)
            {
                if (parameter.type != AnimatorControllerParameterType.Float)
                    continue;

                hasStrafeDirection |= parameter.nameHash == LockOnStrafe;
                hasStrafeWeight |= parameter.nameHash == LockOnStrafeWeight;
                hasBack |= parameter.nameHash == LockOnBack;
            }

            hasLockOnStrafeParameters = hasStrafeDirection && hasStrafeWeight && hasBack;
        }

        if (cameraTarget == null)
            cameraTarget = transform.Find("PlayerCameraRoot");
        if (cameraTarget != null)
        {
            Vector3 initialAngles = cameraTarget.eulerAngles;
            cameraYaw = initialAngles.y;
            cameraPitch = Mathf.Clamp(Mathf.DeltaAngle(0f, initialAngles.x), cameraBottomClamp, cameraTopClamp);
            Quaternion yawRotation = Quaternion.Euler(0f, cameraYaw, 0f);
            cameraTargetOffset = Quaternion.Inverse(yawRotation) * (cameraTarget.position - transform.position);
        }
    }

    private void Start()
    {
        if (rest != null && rest.isActiveAndEnabled && rest.EnterCheckpoint(true, BeginGame))
        {
            SetCursorLock(false);
            animator.SetBool(Grounded, true);
            ApplyCameraTargetPose(0f);
            return;
        }
        BeginGame();
    }

    private void BeginGame()
    {
        if (cameraTarget != null && Application.isFocused)
            SetCursorLock(true);
    }

    internal void ReturnToCheckpoint(bool showTitle)
    {
        StopAllCoroutines();
        rest.Cancel();
        ClearActions();
        attacks = new PlayerAttacks();
        isCrouching = false;
        characterController.height = standingHeight;
        characterController.center = standingCenter;
        verticalSpeed = -2f;
        health.ResetForReuse();
        stamina.RestoreFull();
        animator.Rebind();
        animator.SetBool(Grounded, true);
        enabled = true;
        EnemyPool.ResetEncounters();
        if (!rest.EnterCheckpoint(showTitle, BeginGame))
            BeginGame();
        cameraYaw = transform.eulerAngles.y;
        cameraPitch = Mathf.Clamp(12f, cameraBottomClamp, cameraTopClamp);
        ApplyCameraTargetPose(0f);
    }

    private void OnEnable() => health.Died += Die;

    private void Die()
    {
        CombatAudio.Play(Sound.Death);
        rest?.Cancel();
        if (CanAnimate && animator.HasState(0, Death))
        {
            animator.SetBool(Grounded, true);
            animator.SetBool(Guarding, false);
            animator.CrossFadeInFixedTime(Death, 0.08f, 0, 0f);
        }
        if (!characterController.isGrounded)
            StartCoroutine(FallAfterDeath());
        enabled = false;
        sessionMenu?.ShowDeath();
    }

    // Input stops on death, but a lethal hit during a jump must still reach the floor.
    private System.Collections.IEnumerator FallAfterDeath()
    {
        verticalSpeed = Mathf.Min(0f, verticalSpeed);
        while (characterController.enabled && !characterController.isGrounded)
        {
            yield return null;
            if (Time.deltaTime <= 0f)
                continue;
            verticalSpeed -= gravity * Time.deltaTime;
            characterController.Move(Vector3.up * (verticalSpeed * Time.deltaTime));
            ApplyCameraTargetPose(Time.deltaTime);
        }
    }

    private void OnDisable()
    {
        rest?.Cancel();
        health.Died -= Die;
        ClearActions();
        if (ownsCursorLock)
            SetCursorLock(false);
    }

    private void ClearActions()
    {
        if (landingDust != null)
            landingDust.IsRunning = false;
        if (combat != null)
            combat.ResetTriggers();
        attacks.CancelInput();
        isGuarding = false;
        stepDistance = 0f;
        pendingHit = 0;
        rollInvulnerable = false;
        strafeGraceRemaining = 0f;
        movingCrouchTimeRemaining = 0f;
        if (lockOn != null)
            lockOn.ClearTarget();
    }

    private void Update()
    {
        if (sessionMenu != null && sessionMenu.BlocksInput)
        {
            rest?.SetPrompt(false);
            return;
        }

        if (health.IsDead)
        {
            Die();
            return;
        }
        float deltaTime = Time.deltaTime;
        float rawHorizontal = Input.GetAxisRaw("Horizontal");
        float rawVertical = Input.GetAxisRaw("Vertical");
        bool moveRequested = Mathf.Abs(rawHorizontal) > 0.01f || Mathf.Abs(rawVertical) > 0.01f;
        if (rest != null && rest.isActiveAndEnabled && UpdateRest(Input.GetKeyDown(KeyCode.G), moveRequested))
        {
            ApplyCameraTargetPose(deltaTime);
            return;
        }
        if (lockOn != null && lockOn.isActiveAndEnabled)
            lockOn.UpdateTarget(Input.GetButtonDown("Player Lock On"), Input.GetButtonDown("Player Switch Target"));

        bool mouseAttackHeld = AxisHeld("Player Attack Mouse");
        bool mouseAttackPressed = Pressed(mouseAttackHeld, ref wasMouseAttackHeld);
        bool acceptsMouseActions = ReadCameraInput(deltaTime, mouseAttackPressed);
        bool lockedOn = lockOn != null && lockOn.CurrentTarget != null;
        bool rollPressed = Input.GetButtonDown("Player Roll");
        var moveInput = lockedOn || rollPressed
            ? new Vector2(rawHorizontal, rawVertical)
            : new Vector2(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical"));
        bool toggleCrouch = Pressed(AxisHeld("Crouch"), ref wasCrouchHeld);
        bool jumpPressed = Pressed(AxisHeld("Jump"), ref wasJumpHeld);
        bool keyboardAttackHeld = AxisHeld("Player Attack");
        bool keyboardAttackPressed = Pressed(keyboardAttackHeld, ref wasAttackHeld);
        bool attackPressed = keyboardAttackPressed || (acceptsMouseActions && mouseAttackPressed);
        if (attackPressed && !attacks.IsHolding)
            attackUsesMouse = !keyboardAttackPressed;
        if (attackUsesMouse && !acceptsMouseActions)
            attacks.CancelInput();

        bool attackHeld = attackUsesMouse ? acceptsMouseActions && mouseAttackHeld : keyboardAttackHeld;
        bool guardHeld = AxisHeld("Player Guard") || (acceptsMouseActions && AxisHeld("Player Guard Mouse"));
        Tick(moveInput, moveRequested, toggleCrouch, jumpPressed, guardHeld, attackPressed, attackHeld,
            AxisHeld("Sprint"), rollPressed, deltaTime);
        if (lockedOn)
            lockOn.RetargetIfLost();
        ApplyCameraTargetPose(deltaTime);
    }

    private bool UpdateRest(bool interactPressed, bool moving)
    {
        if (rest.Active)
        {
            rest.Tick(moving);
            return true;
        }

        bool canInteract = CanAnimate && characterController.isGrounded && pendingHit == 0
            && !attacks.IsHolding && PlayerRest.CanRest(ActivePose());
        if (!rest.TryBegin(canInteract, interactPressed))
            return false;

        lockOn?.ClearTarget();
        combat?.ResetTriggers();
        attacks.CancelInput();
        if (landingDust != null)
            landingDust.IsRunning = false;
        isGuarding = rollInvulnerable = false;
        stepDistance = 0f;
        verticalSpeed = -2f;
        animator.SetFloat(MoveSpeed, 0f);
        animator.SetBool(Grounded, true);
        if (hasLockOnStrafeParameters)
        {
            animator.SetFloat(LockOnStrafeWeight, 0f);
            animator.SetFloat(LockOnBack, 0f);
        }
        return true;
    }

    private static bool AxisHeld(string axisName) => Input.GetAxisRaw(axisName) > 0.5f;

    private static bool Pressed(bool held, ref bool wasHeld)
    {
        bool pressed = held && !wasHeld;
        wasHeld = held;
        return pressed;
    }

    private bool ReadCameraInput(float deltaTime, bool capturePressed)
    {
        if (cameraTarget == null)
            return true;

        bool releasePressed = sessionMenu == null &&
            Pressed(AxisHeld("Player Cursor Release"), ref wasCursorReleaseHeld);
        if (releasePressed)
            SetCursorLock(false);

        bool mouseCaptured = Cursor.lockState == CursorLockMode.Locked;
        if (!releasePressed && !mouseCaptured && capturePressed)
            SetCursorLock(true);

        if (lockOn != null && lockOn.CurrentTarget != null)
            return mouseCaptured;

        var stick = new Vector2(Input.GetAxisRaw("Camera Stick X"), Input.GetAxisRaw("Camera Stick Y"));
        Vector2 lookDelta = Vector2.ClampMagnitude(stick, 1f) * (stickLookSpeed * deltaTime);
        if (mouseCaptured)
        {
            var mouse = new Vector2(Input.GetAxisRaw("Camera Mouse X"), Input.GetAxisRaw("Camera Mouse Y"));
            lookDelta += mouse * mouseLookSensitivity;
        }

        RotateCamera(lookDelta);
        return mouseCaptured;
    }

    private void RotateCamera(Vector2 lookDelta)
    {
        cameraYaw = Mathf.Repeat(cameraYaw + lookDelta.x, 360f);
        cameraPitch = Mathf.Clamp(cameraPitch - lookDelta.y, cameraBottomClamp, cameraTopClamp);
    }

    private void ApplyCameraTargetPose(float deltaTime)
    {
        if (cameraTarget == null)
            return;

        EnemyLockOnTarget target = lockOn != null ? lockOn.CurrentTarget : null;
        if (target != null)
        {
            Vector3 direction = target.AimPosition - transform.position;
            float blend = 1f - Mathf.Exp(-10f * deltaTime);
            if (direction.x * direction.x + direction.z * direction.z > 0.0001f)
            {
                float targetYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
                cameraYaw = Mathf.LerpAngle(cameraYaw, targetYaw, blend);
            }

            float targetPitch = Mathf.Clamp(lockOnCameraPitch, cameraBottomClamp, cameraTopClamp);
            cameraPitch = Mathf.Lerp(cameraPitch, targetPitch, blend);
        }

        // The target follows the player, but its orbit is independent of the player's facing direction.
        Quaternion yawRotation = Quaternion.Euler(0f, cameraYaw, 0f);
        cameraTarget.SetPositionAndRotation(transform.position + yawRotation * cameraTargetOffset,
            Quaternion.Euler(cameraPitch, cameraYaw, 0f));
    }

    internal void SetCursorLock(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
        ownsCursorLock = locked;
    }

    private bool CanAnimate => animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null;

    private AnimatorStateInfo ActivePose() => animator.IsInTransition(0)
        ? animator.GetNextAnimatorStateInfo(0)
        : animator.GetCurrentAnimatorStateInfo(0);

    internal void ReceiveHit(Vector3 source, MeleeTrigger incoming, int damage)
    {
        if ((rest != null && rest.Active) || rollInvulnerable || health.IsDead)
            return;

        // A close swing can reach the shield from the side or behind the player.
        Vector3 toAttacker = source - transform.position;
        toAttacker.y = 0f;
        bool frontal = Vector3.Dot(transform.forward, toAttacker.normalized) > 0.0001f;
        if (isGuarding && frontal && combat != null && combat.TryBlock(incoming, out BoxCollider shield)
            && stamina.TryBlock())
        {
            CombatAudio.Play(Sound.Block);
            if (impact != null)
                impact.Play(MeleeImpact.Surface.Shield, shield, source, incoming);
            // A simultaneous unblocked hit takes priority over a shield impact.
            if (pendingHit == 0)
                pendingHit = isCrouching ? CrouchGuardHit : GuardHit;
            return;
        }

        if (!incoming.Touched(characterController))
            return;

        rest?.Cancel();

        // Decide at contact so a resisted hit cannot play after the attack ends.
        if (!CanAnimate || !PlayerAttacks.ResistsStagger(ActivePose()))
            pendingHit = isCrouching ? CrouchHit : (frontal ? FrontHit : BackHit);
        if (impact != null)
            impact.Play(MeleeImpact.Surface.Flesh, characterController, source, incoming);
        health.TakeDamage(damage);
        if (!health.IsDead)
            CombatAudio.Play(Sound.Wound);
        HitReceived?.Invoke(source);
    }

    private void Tick(Vector2 moveInput, bool moveRequested, bool toggleCrouch, bool jumpPressed, bool guardHeld,
        bool attackPressed, bool attackHeld, bool sprintHeld, bool rollPressed, float deltaTime)
    {
        if (deltaTime <= 0f)
            return;

        bool grounded = characterController.isGrounded;
        bool animates = CanAnimate;
        EnemyLockOnTarget target = lockOn != null ? lockOn.CurrentTarget : null;
        Vector3 targetDirection = target != null ? target.AimPosition - transform.position : Vector3.zero;
        targetDirection.y = 0f;
        bool facesTarget = targetDirection.sqrMagnitude > 0.0001f;
        Quaternion moveBasis = facesTarget ? Quaternion.LookRotation(targetDirection) : Quaternion.Euler(0f, cameraYaw, 0f);

        AnimatorStateInfo pose = animates ? ActivePose() : default;
        bool blockingHit = pose.tagHash == GuardHitTag;
        bool reacting = blockingHit || pose.tagHash == HitTag;
        if (pendingHit != 0)
        {
            if (animates && animator.HasState(0, pendingHit))
            {
                blockingHit = pendingHit == GuardHit || pendingHit == CrouchGuardHit;
                reacting = true;
                animator.CrossFadeInFixedTime(pendingHit, 0.05f, 0, 0f);
            }
            pendingHit = 0;
        }

        bool rolling = !reacting && pose.fullPathHash == Roll;
        float standingRunSpeed = Mathf.Max(walkSpeed, runSpeed);
        bool running = sprintHeld && moveRequested && !isCrouching && !guardHeld
            && standingRunSpeed > walkSpeed;
        var nextAttack = attacks.Update(animates && !reacting ? animator : null, grounded && !rolling, attackPressed,
            attackHeld, running, deltaTime, forceAttackHoldTime);
        bool attacking = attacks.BlocksActions;
        if (rollPressed && grounded && animates && !rolling && !reacting
            && (!attacking || attacks.CanFollowUp) && animator.HasState(0, Roll) && stamina.CanRoll)
        {
            SetCrouching(false);
            if (!isCrouching && stamina.TryRoll())
            {
                // If both actions are pressed on the same frame, dodge in the current input direction.
                rollDirection = moveRequested
                    ? moveBasis * new Vector3(moveInput.x, 0f, moveInput.y).normalized
                    : transform.forward;
                nextAttack = PlayerAttacks.Attack.None;
                attacks.CancelInput();
                previousRollTravel = 0f;
                CombatAudio.Play(Sound.Roll);
                animator.CrossFadeInFixedTime(Roll, 0.05f, 0, 0f);
                rolling = true;
            }
        }
        rollInvulnerable = rolling && (pose.fullPathHash == Roll ? pose.normalizedTime : 0f) < rollInvulnerabilityEnd;

        if (isCrouching && (nextAttack == PlayerAttacks.Attack.Force || nextAttack == PlayerAttacks.Attack.Run))
        {
            SetCrouching(false);
            if (isCrouching)
                nextAttack = PlayerAttacks.Attack.FirstSlash;
        }
        if (!stamina.TryAttack(nextAttack))
            nextAttack = PlayerAttacks.Attack.None;

        bool startAttack = nextAttack != PlayerAttacks.Attack.None;
        bool guarding = grounded && guardHeld && (!reacting || blockingHit)
            && !rolling && !attacking && !startAttack && !attacks.IsHolding;
        bool movementAllowed = !reacting && !rolling && !guarding && !attacking && !startAttack;
        bool wantsToMove = movementAllowed && moveRequested;
        movingCrouchTimeRemaining = moveRequested
            ? Mathf.Max(0f, movingCrouchTimeRemaining - deltaTime)
            : 0f;
        if (!reacting && !rolling && !attacking && toggleCrouch)
        {
            bool enterCrouch = !isCrouching;
            SetCrouching(enterCrouch);
            if (enterCrouch && wantsToMove)
                movingCrouchTimeRemaining = movingCrouchAutoStandDelay;
        }
        else if (isCrouching && wantsToMove && movingCrouchTimeRemaining <= 0f)
        {
            SetCrouching(false);
        }

        bool jumping = grounded && jumpPressed && !isCrouching && movementAllowed && stamina.TryJump();

        if (grounded && verticalSpeed < 0f)
            verticalSpeed = -2f;
        if (jumping)
            verticalSpeed = Mathf.Sqrt(2f * gravity * jumpHeight);

        Vector2 move = movementAllowed && (!isCrouching || moveRequested)
            ? Vector2.ClampMagnitude(moveInput, 1f)
            : Vector2.zero;
        Vector3 direction = moveBasis * new Vector3(move.x, 0f, move.y);
        if (rolling)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(rollDirection),
                1440f * deltaTime);
        }
        else if (facesTarget && !attacking && !reacting)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, moveBasis, turnSpeed * deltaTime);
        }
        else if (direction.sqrMagnitude > 0.0001f)
        {
            Quaternion facing = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, facing, turnSpeed * deltaTime);
        }

        float speed = isCrouching ? crouchSpeed : (running ? standingRunSpeed : walkSpeed);
        Vector3 attackStep = transform.rotation * attacks.MotionDelta;
        if (combat != null && combat.isActiveAndEnabled && attackStep.sqrMagnitude > 0f)
            attackStep = combat.LimitLunge(attackStep);
        Vector3 displacement = direction * (speed * deltaTime) + attackStep;
        if (rolling)
        {
            float travel = pose.fullPathHash == Roll ? RollTravel.Evaluate(pose.normalizedTime) : 0f;
            displacement = rollDirection * (rollDistance * (travel - previousRollTravel));
            previousRollTravel = travel;
        }
        displacement.y = (verticalSpeed - 0.5f * gravity * deltaTime) * deltaTime;
        verticalSpeed -= gravity * deltaTime;

        Vector3 startPosition = transform.position;
        CollisionFlags collisions = characterController.Move(displacement);
        Vector3 travelled = transform.position - startPosition;
        travelled.y = 0f;
        bool canRecover = characterController.isGrounded && movementAllowed && !jumping && !attacks.IsHolding;
        stamina.Tick(deltaTime, canRecover);
        if (jumping && !characterController.isGrounded && landingDust != null && landingDust.isActiveAndEnabled)
            landingDust.BeginJump(startPosition);
        if ((collisions & CollisionFlags.Above) != 0 && verticalSpeed > 0f)
            verticalSpeed = 0f;

        float planarSpeed = direction.sqrMagnitude > 0f ? travelled.magnitude / deltaTime : 0f;
        if (jumping && !characterController.isGrounded)
            CombatAudio.Play(Sound.Jump);
        else if (!grounded && characterController.isGrounded && verticalSpeed < -3.3f)
            CombatAudio.Play(Sound.Land);

        // Use actual ground travel so pushing into a wall or lunging cannot generate steps.
        if (grounded && characterController.isGrounded && planarSpeed > 0.1f && movementAllowed)
        {
            float stride = isCrouching ? 0.42f : running ? 1.22f : 0.72f;
            // Start a little before the first plant, then keep the full stride.
            if (stepDistance == 0f)
                stepDistance = stride * 0.5f;
            stepDistance += travelled.magnitude;
            if (stepDistance >= stride)
            {
                stepDistance %= stride;
                CombatAudio.Play(Sound.Boot, gain: isCrouching ? 0.38f : running ? 1f : 0.74f);
            }
        }
        else
            stepDistance = 0f;
        if (landingDust != null)
            landingDust.IsRunning = animates && running && movementAllowed && !isCrouching && planarSpeed > walkSpeed;

        if (!animates)
            return;

        float locomotionBlend = Mathf.InverseLerp(0f, isCrouching ? crouchSpeed : walkSpeed, planarSpeed);
        if (!isCrouching && planarSpeed > walkSpeed && standingRunSpeed > walkSpeed)
            locomotionBlend = 1f + Mathf.InverseLerp(walkSpeed, standingRunSpeed, planarSpeed);

        bool onGround = characterController.isGrounded;
        bool canSettleStrafe = facesTarget && onGround && movementAllowed && !isCrouching && !moveRequested;
        ApplyLocomotion(move, locomotionBlend, facesTarget, canSettleStrafe, deltaTime);
        // Keep the Any State -> Airborne transition from overriding a midair impact.
        animator.SetBool(Grounded, onGround || reacting);
        animator.SetBool(Crouching, isCrouching);
        if (!isGuarding && onGround && guarding)
            CombatAudio.Play(Sound.Guard);
        isGuarding = onGround && guarding;
        animator.SetBool(Guarding, isGuarding);
        if (combat != null && combat.isActiveAndEnabled)
            combat.UpdateTriggers(isGuarding, attacks.CheckingContact, attacks.HitsThisFrame);
        attacks.ApplyAnimator(animator, nextAttack, isCrouching, onGround);
    }

    private void ApplyLocomotion(Vector2 move, float speed, bool facesTarget, bool canSettleStrafe, float deltaTime)
    {
        if (hasLockOnStrafeParameters)
        {
            float totalInput = Mathf.Abs(move.x) + Mathf.Abs(move.y);
            float weight = facesTarget && totalInput > 0.0001f ? Mathf.Abs(move.x) / totalInput : 0f;
            float currentWeight = animator.GetFloat(LockOnStrafeWeight);
            bool movingBack = facesTarget && move.y < -0.0001f;
            if (weight > 0f)
            {
                float dampTime = currentWeight > 0.01f ? 0.06f : 0f;
                animator.SetFloat(LockOnStrafe, Mathf.Sign(move.x), dampTime, deltaTime);
            }

            if (weight > 0f || movingBack)
            {
                strafeGraceRemaining = StrafeInputGrace;
            }
            else if (canSettleStrafe && (currentWeight > 0.01f || animator.GetFloat(LockOnBack) > 0.01f))
            {
                strafeGraceRemaining = Mathf.Max(0f, strafeGraceRemaining - deltaTime);
                if (strafeGraceRemaining > 0f)
                    return;

                // Fade into the idle clip inside the current strafe tree.
                animator.SetFloat(MoveSpeed, speed, StrafeStopDamping, deltaTime);
                if (speed == 0f && animator.GetFloat(MoveSpeed) <= 0.015f)
                {
                    animator.SetFloat(MoveSpeed, 0f);
                    animator.SetFloat(LockOnStrafeWeight, 0f);
                    animator.SetFloat(LockOnBack, 0f);
                }

                return;
            }
            else
            {
                strafeGraceRemaining = 0f;
            }

            // Keep the previous forward/back pose while blending out to a pure side step.
            if (weight < 1f)
            {
                float dampTime = currentWeight > 0.99f || animator.GetFloat(MoveSpeed) < 0.01f ? 0f : 0.08f;
                animator.SetFloat(LockOnBack, movingBack ? 1f : 0f, dampTime, deltaTime);
            }
            animator.SetFloat(LockOnStrafeWeight, weight, 0.08f, deltaTime);
        }

        animator.SetFloat(MoveSpeed, speed, 0.08f, deltaTime);
    }

    private void SetCrouching(bool crouching)
    {
        if (isCrouching == crouching || (!crouching && !HasStandingRoom()))
            return;

        isCrouching = crouching;
        movingCrouchTimeRemaining = 0f;
        float height = isCrouching
            ? Mathf.Clamp(crouchHeight, Mathf.Min(2f * characterController.radius, standingHeight), standingHeight)
            : standingHeight;
        characterController.height = height;
        characterController.center = standingCenter + Vector3.down * ((standingHeight - height) * 0.5f);
    }

    private bool HasStandingRoom()
    {
        // Only test the space that the upper cap would move through when standing.
        float radius = characterController.radius;
        Vector3 crouchedCap = characterController.center + Vector3.up * (characterController.height * 0.5f - radius);
        Vector3 standingCap = standingCenter + Vector3.up * (standingHeight * 0.5f - radius);
        Vector3 scale = transform.lossyScale;
        float horizontalScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        float clearanceRadius = Mathf.Max(0.001f, (radius - characterController.skinWidth) * horizontalScale);

        Vector3 worldCrouchedCap = transform.TransformPoint(crouchedCap);
        Vector3 worldStandingCap = transform.TransformPoint(standingCap);
        int overlapCount;
        while (true)
        {
            overlapCount = Physics.OverlapCapsuleNonAlloc(worldCrouchedCap, worldStandingCap, clearanceRadius,
                standingOverlaps, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            if (overlapCount < standingOverlaps.Length)
                break;
            standingOverlaps = new Collider[standingOverlaps.Length * 2];
        }

        for (int i = 0; i < overlapCount; i++)
        {
            Collider obstacle = standingOverlaps[i];
            if (!obstacle.transform.IsChildOf(transform)
                && !Physics.GetIgnoreLayerCollision(gameObject.layer, obstacle.gameObject.layer)
                && !Physics.GetIgnoreCollision(characterController, obstacle))
            {
                return false;
            }
        }

        return true;
    }
}

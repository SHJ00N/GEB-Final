using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    private static readonly int MoveSpeed = Animator.StringToHash("MoveSpeed");
    private static readonly int Grounded = Animator.StringToHash("IsGrounded");
    private static readonly int Crouching = Animator.StringToHash("IsCrouching");
    private static readonly int Guarding = Animator.StringToHash("IsGuarding");

    [SerializeField] private Animator animator;
    [SerializeField, Min(0f)] private float walkSpeed = 1.5f;
    [SerializeField, Min(0f)] private float runSpeed = 4.1f;
    [SerializeField, Min(0f)] private float crouchSpeed = 0.65f;
    [SerializeField, Min(0f)] private float turnSpeed = 720f;
    [SerializeField, Min(0.1f)] private float crouchHeight = 1.2f;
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

    private CharacterController characterController;
    private float standingHeight;
    private Vector3 standingCenter;
    private float verticalSpeed;
    private bool isCrouching;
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
    private readonly PlayerAttacks attacks = new PlayerAttacks();

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        standingHeight = characterController.height;
        standingCenter = characterController.center;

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
        if (cameraTarget != null && Application.isFocused)
            SetCursorLock(true);
    }

    private void OnDisable()
    {
        attacks.CancelInput();
        if (ownsCursorLock)
            SetCursorLock(false);
    }

    private void Update()
    {
        float deltaTime = Time.deltaTime;
        bool mouseAttackHeld = AxisHeld("Player Attack Mouse");
        bool mouseAttackPressed = Pressed(mouseAttackHeld, ref wasMouseAttackHeld);
        bool acceptsMouseActions = ReadCameraInput(deltaTime, mouseAttackPressed);
        var moveInput = new Vector2(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical"));
        bool moveRequested = Mathf.Abs(Input.GetAxisRaw("Horizontal")) > 0.01f
            || Mathf.Abs(Input.GetAxisRaw("Vertical")) > 0.01f;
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
            AxisHeld("Sprint"), deltaTime);
        ApplyCameraTargetPose();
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

        bool releasePressed = Pressed(AxisHeld("Player Cursor Release"), ref wasCursorReleaseHeld);
        if (releasePressed)
            SetCursorLock(false);

        bool mouseCaptured = Cursor.lockState == CursorLockMode.Locked;
        if (!releasePressed && !mouseCaptured && capturePressed)
            SetCursorLock(true);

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

    private void ApplyCameraTargetPose()
    {
        if (cameraTarget == null)
            return;

        // The target follows the player, but its orbit is independent of the player's facing direction.
        Quaternion yawRotation = Quaternion.Euler(0f, cameraYaw, 0f);
        cameraTarget.SetPositionAndRotation(transform.position + yawRotation * cameraTargetOffset,
            Quaternion.Euler(cameraPitch, cameraYaw, 0f));
    }

    private void SetCursorLock(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
        ownsCursorLock = locked;
    }

    private void Tick(Vector2 moveInput, bool moveRequested, bool toggleCrouch, bool jumpPressed, bool guardHeld,
        bool attackPressed, bool attackHeld, bool sprintHeld, float deltaTime)
    {
        if (deltaTime <= 0f)
            return;

        bool grounded = characterController.isGrounded;
        bool animates = animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null;
        float standingRunSpeed = Mathf.Max(walkSpeed, runSpeed);
        bool running = sprintHeld && moveRequested && !isCrouching && !guardHeld && standingRunSpeed > walkSpeed;
        var nextAttack = attacks.Update(animates ? animator : null, grounded, attackPressed, attackHeld, running,
            deltaTime, forceAttackHoldTime);
        bool attacking = attacks.BlocksActions;
        bool startAttack = nextAttack != PlayerAttacks.Attack.None;
        bool guarding = grounded && guardHeld && !attacking && !startAttack && !attacks.IsHolding;
        bool movementAllowed = !guarding && !attacking && !startAttack;
        bool wantsToMove = movementAllowed && moveRequested;
        if (!attacking && (toggleCrouch || (isCrouching && wantsToMove)))
            SetCrouching(!isCrouching && !wantsToMove);

        if (isCrouching && (nextAttack == PlayerAttacks.Attack.Force || nextAttack == PlayerAttacks.Attack.Run))
        {
            SetCrouching(false);
            if (isCrouching)
                nextAttack = PlayerAttacks.Attack.FirstSlash;
        }

        bool jumping = grounded && jumpPressed && !isCrouching && movementAllowed;

        if (grounded && verticalSpeed < 0f)
            verticalSpeed = -2f;
        if (jumping)
            verticalSpeed = Mathf.Sqrt(2f * gravity * jumpHeight);

        Vector2 move = movementAllowed && (!isCrouching || moveRequested)
            ? Vector2.ClampMagnitude(moveInput, 1f)
            : Vector2.zero;
        Vector3 direction = Quaternion.Euler(0f, cameraYaw, 0f) * new Vector3(move.x, 0f, move.y);
        if (direction.sqrMagnitude > 0.0001f)
        {
            Quaternion facing = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, facing, turnSpeed * deltaTime);
        }

        float speed = isCrouching ? crouchSpeed : (sprintHeld ? standingRunSpeed : walkSpeed);
        Vector3 displacement = direction * (speed * deltaTime) + transform.rotation * attacks.MotionDelta;
        displacement.y = (verticalSpeed - 0.5f * gravity * deltaTime) * deltaTime;
        verticalSpeed -= gravity * deltaTime;

        Vector3 startPosition = transform.position;
        CollisionFlags collisions = characterController.Move(displacement);
        if ((collisions & CollisionFlags.Above) != 0 && verticalSpeed > 0f)
            verticalSpeed = 0f;

        if (!animates)
            return;

        Vector3 travelled = transform.position - startPosition;
        travelled.y = 0f;
        float planarSpeed = direction.sqrMagnitude > 0f ? travelled.magnitude / deltaTime : 0f;
        float locomotionBlend = Mathf.InverseLerp(0f, isCrouching ? crouchSpeed : walkSpeed, planarSpeed);
        if (!isCrouching && planarSpeed > walkSpeed && standingRunSpeed > walkSpeed)
            locomotionBlend = 1f + Mathf.InverseLerp(walkSpeed, standingRunSpeed, planarSpeed);

        bool onGround = characterController.isGrounded;
        animator.SetFloat(MoveSpeed, locomotionBlend, 0.08f, deltaTime);
        animator.SetBool(Grounded, onGround);
        animator.SetBool(Crouching, isCrouching);
        animator.SetBool(Guarding, onGround && guarding);
        attacks.ApplyAnimator(animator, nextAttack, isCrouching, onGround);
    }

    private void SetCrouching(bool crouching)
    {
        if (isCrouching == crouching || (!crouching && !HasStandingRoom()))
            return;

        isCrouching = crouching;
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

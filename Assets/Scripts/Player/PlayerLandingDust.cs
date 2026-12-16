using UnityEngine;

[RequireComponent(typeof(ParticleSystem))]
public sealed class PlayerLandingDust : MonoBehaviour
{
    [SerializeField] private Animator animator;
    [SerializeField] private Transform rightToe;
    [SerializeField] private Transform leftToe;

    private ParticleSystem dust;
    private CharacterController body;
    private bool forceLanded;
    private bool jumpInProgress;
    private bool rightRaised;
    private bool leftRaised;

    internal bool IsRunning { private get; set; }

    private void Awake()
    {
        dust = GetComponent<ParticleSystem>();
        body = GetComponentInParent<CharacterController>();
    }

    private void OnDisable()
    {
        jumpInProgress = false;
        forceLanded = false;
        rightRaised = leftRaised = false;
    }

    internal void BeginJump(Vector3 takeoffPosition)
    {
        jumpInProgress = true;
        // Move has already advanced the controller. Leave the puff at the launch point.
        EmitJumpDust(takeoffPosition, 2);
    }

    private void EmitJumpDust(Vector3 groundPosition, int countPerFoot)
    {
        // A running jump may leave one foot raised. Project both toes onto the ground.
        Vector3 right = rightToe.position - body.transform.position;
        Vector3 left = leftToe.position - body.transform.position;
        right.y = left.y = 0f;
        EmitAt(groundPosition + right, countPerFoot);
        EmitAt(groundPosition + left, countPerFoot);
    }

    private void LateUpdate()
    {
        if (IsRunning && body.isGrounded && !jumpInProgress)
        {
            CheckRunStep(rightToe, ref rightRaised);
            CheckRunStep(leftToe, ref leftRaised);
        }
        else
        {
            rightRaised = leftRaised = false;
        }

        if (jumpInProgress && body.isGrounded)
        {
            jumpInProgress = false;
            EmitJumpDust(body.transform.position, 4);
        }

        var pose = animator.IsInTransition(0)
            ? animator.GetNextAnimatorStateInfo(0)
            : animator.GetCurrentAnimatorStateInfo(0);
        if (pose.fullPathHash != PlayerAttacks.Force || pose.normalizedTime < PlayerAttacks.ForceLandingTime)
        {
            forceLanded = false;
            return;
        }
        if (forceLanded)
            return;

        forceLanded = true;
        if (body.isGrounded)
        {
            EmitAt(rightToe.position, 6);
            EmitAt(leftToe.position, 6);
        }
    }

    private void CheckRunStep(Transform toe, ref bool raised)
    {
        // Read the blended pose so each running direction uses its own foot timing.
        float height = toe.position.y - body.transform.position.y;
        if (height >= 0.16f)
            raised = true;
        else if (raised && height <= 0.115f)
        {
            raised = false;
            EmitAt(toe.position, 4);
        }
    }

    private void EmitAt(Vector3 foot, int count)
    {
        if (!Physics.Raycast(foot + Vector3.up * 0.24f, Vector3.down, out RaycastHit hit, 0.52f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            || hit.normal.y < 0.5f || hit.transform.IsChildOf(body.transform))
            return;

        var puff = new ParticleSystem.EmitParams
        {
            position = hit.point + hit.normal * 0.04f,
            applyShapeToPosition = true
        };
        dust.Emit(puff, count);
    }
}

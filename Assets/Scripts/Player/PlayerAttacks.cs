using UnityEngine;

internal sealed class PlayerAttacks
{
    internal enum Attack
    {
        None,
        FirstSlash,
        SecondSlash,
        ThirdSlash,
        Run,
        Force
    }

    private static readonly int AttackTag = Animator.StringToHash("Attack");
    private static readonly int FirstSlash = Animator.StringToHash("Base Layer.Standing.Slash");
    private static readonly int SecondSlash = Animator.StringToHash("Base Layer.Standing.Slash 2");
    private static readonly int ThirdSlash = Animator.StringToHash("Base Layer.Standing.Slash 3");
    private static readonly int CrouchSlash = Animator.StringToHash("Base Layer.Crouching.Crouch Slash");
    private static readonly int Run = Animator.StringToHash("Base Layer.Standing.Run Attack");
    internal static readonly int Force = Animator.StringToHash("Base Layer.Standing.Force Attack");
    private static readonly int SlashComplete = Animator.StringToHash("IsSlashComplete");

    private bool pressedWhileRunning;
    private float heldSeconds;
    private bool slashReadyToExit;
    private int motionState;
    private PlayerAttackMotion motion;
    private Vector3 previousMotion;
    private bool hitResolved;

    internal bool BlocksActions { get; private set; }
    internal bool CanFollowUp { get; private set; }
    internal bool IsHolding { get; private set; }
    internal bool CheckingContact { get; private set; }
    internal bool HitsThisFrame { get; private set; }
    internal Vector3 MotionDelta { get; private set; }

    internal Attack Update(Animator animator, bool grounded, bool pressed, bool held, bool running,
        float deltaTime, float forceHoldTime)
    {
        AnimatorStateInfo pose = animator != null ? GetAttackPose(animator) : default;
        bool runAttack = pose.fullPathHash == Run;
        bool runRecovery = runAttack && animator.IsInTransition(0)
            && animator.GetNextAnimatorStateInfo(0).tagHash != AttackTag;
        BlocksActions = pose.tagHash == AttackTag && !runRecovery;
        CanFollowUp = pose.tagHash == AttackTag && pose.normalizedTime >= FollowUpStart(pose.fullPathHash);
        slashReadyToExit = (pose.fullPathHash == FirstSlash || pose.fullPathHash == SecondSlash)
            && pose.normalizedTime >= 1f;
        UpdateMotion(animator, grounded ? pose.fullPathHash : 0, pose.normalizedTime);
        float hitTime = HitTime(motionState);
        bool wasChecking = CheckingContact;
        CheckingContact = !hitResolved && motionState != 0 &&
            (hitTime - pose.normalizedTime) * pose.length <= MeleeTrigger.ContactSeconds;
        if (CheckingContact && !wasChecking)
            CombatAudio.Play(motionState == Force ? Sound.Heavy : Sound.Slash);
        HitsThisFrame = CheckingContact && pose.normalizedTime >= hitTime;
        hitResolved |= HitsThisFrame;

        if (animator == null || !grounded)
        {
            CancelInput();
            return Attack.None;
        }

        // During an attack only a fresh press in recovery can branch. Never carry a hold into it.
        if (BlocksActions || CanFollowUp)
        {
            CancelInput();
            if (!CanFollowUp || !pressed)
                return Attack.None;

            if (pose.fullPathHash == FirstSlash) return Attack.SecondSlash;
            if (pose.fullPathHash == SecondSlash) return Attack.ThirdSlash;
            return Attack.FirstSlash;
        }

        if (pressed && !IsHolding)
        {
            IsHolding = true;
            pressedWhileRunning = running && !BlocksActions;
            heldSeconds = 0f;
        }

        if (!IsHolding)
            return Attack.None;

        if (held)
        {
            heldSeconds += deltaTime;
            if (heldSeconds < forceHoldTime)
                return Attack.None;
        }

        IsHolding = false;
        if (held)
            return Attack.Force;
        return pressedWhileRunning ? Attack.Run : Attack.FirstSlash;
    }

    internal void ApplyAnimator(Animator animator, Attack attack, bool crouching, bool grounded)
    {
        bool chainsSlash = attack == Attack.SecondSlash || attack == Attack.ThirdSlash
            || (attack == Attack.FirstSlash && animator.GetCurrentAnimatorStateInfo(0).fullPathHash == ThirdSlash);
        animator.SetBool(SlashComplete, grounded && slashReadyToExit && !chainsSlash);
        if (!grounded)
            return;

        int state = attack switch
        {
            Attack.FirstSlash => crouching ? CrouchSlash : FirstSlash,
            Attack.SecondSlash => SecondSlash,
            Attack.ThirdSlash => ThirdSlash,
            Attack.Run => Run,
            Attack.Force => Force,
            _ => 0
        };
        if (state != 0)
        {
            // A repeated crouch slash re-enters the same state with a new hit and motion origin.
            if (state == motionState)
                UpdateMotion(animator, 0, 0f);
            animator.CrossFadeInFixedTime(state, chainsSlash ? 0.10f : 0.06f, 0, 0f);
        }
    }

    internal void CancelInput()
    {
        IsHolding = false;
    }

    private void UpdateMotion(Animator animator, int state, float normalizedTime)
    {
        if (state != motionState)
        {
            motionState = state;
            hitResolved = false;
            previousMotion = Vector3.zero;
            motion = null;
            if (state != 0)
            {
                foreach (var behaviour in animator.GetBehaviours(state, 0))
                {
                    if (behaviour is PlayerAttackMotion attackMotion)
                    {
                        motion = attackMotion;
                        break;
                    }
                }
            }
        }

        Vector3 position = motion != null ? motion.Sample(normalizedTime) : Vector3.zero;
        MotionDelta = position - previousMotion;
        previousMotion = position;
    }

    // The animated leap does not lift the controller. Use the same landing marker as the dust.
    internal const float ForceLandingTime = 0.52f;

    internal static bool ResistsStagger(AnimatorStateInfo pose) =>
        pose.fullPathHash == Force && pose.normalizedTime >= 0.37f && pose.normalizedTime < ForceLandingTime;

    // Normalized contact times sampled from the six attack clips.
    internal static float HitTime(int state)
    {
        if (state == FirstSlash) return 0.42f;
        if (state == SecondSlash) return 0.53f;
        if (state == ThirdSlash) return 0.60f;
        if (state == Run) return 0.46f;
        if (state == Force) return 0.51f;
        if (state == CrouchSlash) return 0.44f;
        return float.PositiveInfinity;
    }

    private static AnimatorStateInfo GetAttackPose(Animator animator)
    {
        if (animator.IsInTransition(0))
        {
            var next = animator.GetNextAnimatorStateInfo(0);
            if (next.tagHash == AttackTag)
                return next;
        }

        var current = animator.GetCurrentAnimatorStateInfo(0);
        return current.tagHash == AttackTag ? current : default;
    }

    // Open roughly 0.25-0.35 seconds before each clip's transition to locomotion.
    private static float FollowUpStart(int state)
    {
        if (state == FirstSlash) return 0.72f;
        if (state == SecondSlash) return 0.74f;
        if (state == ThirdSlash) return 0.81f;
        if (state == Run) return 0.60f;
        if (state == Force) return 0.81f;
        if (state == CrouchSlash) return 0.72f;
        return float.PositiveInfinity;
    }
}

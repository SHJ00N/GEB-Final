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
    private static readonly int Force = Animator.StringToHash("Base Layer.Standing.Force Attack");
    private static readonly int SlashComplete = Animator.StringToHash("IsSlashComplete");

    private const int ComboLength = 3;

    private bool pressedWhileRunning;
    private float heldSeconds;
    private int bufferedSlashes;
    private bool forceQueued;
    private bool runFollowUpQueued;
    private bool slashReadyToExit;
    private int motionState;
    private PlayerAttackMotion motion;
    private Vector3 previousMotion;

    internal bool BlocksActions { get; private set; }
    internal bool IsHolding { get; private set; }
    internal Vector3 MotionDelta { get; private set; }

    internal Attack Update(Animator animator, bool grounded, bool pressed, bool held, bool running,
        float deltaTime, float forceHoldTime)
    {
        AnimatorStateInfo pose = animator != null ? GetAttackPose(animator) : default;
        bool runAttack = pose.fullPathHash == Run;
        bool runRecovery = runAttack && animator.IsInTransition(0)
            && animator.GetNextAnimatorStateInfo(0).tagHash != AttackTag;
        BlocksActions = pose.tagHash == AttackTag && !runRecovery;
        int comboStage = GetComboStage(pose.fullPathHash);
        slashReadyToExit = comboStage > 0 && comboStage < ComboLength && pose.normalizedTime >= 1f;
        UpdateMotion(animator, grounded ? pose.fullPathHash : 0, pose.normalizedTime);

        if (animator == null || !grounded)
        {
            CancelInput();
            return Attack.None;
        }

        if (comboStage == 0)
            bufferedSlashes = 0;

        if (pressed && !IsHolding && !forceQueued)
        {
            IsHolding = true;
            pressedWhileRunning = running && !BlocksActions;
            heldSeconds = 0f;
        }

        Attack tapAttack = Attack.None;
        if (IsHolding)
        {
            if (held)
            {
                heldSeconds += deltaTime;
                if (heldSeconds >= forceHoldTime)
                {
                    IsHolding = false;
                    forceQueued = true;
                    bufferedSlashes = 0;
                    runFollowUpQueued = false;
                }
            }
            else
            {
                IsHolding = false;
                if (!BlocksActions)
                    tapAttack = pressedWhileRunning ? Attack.Run : Attack.FirstSlash;
                else if (comboStage > 0)
                {
                    int availableFollowUps = comboStage == ComboLength ? 1 : ComboLength - comboStage;
                    bufferedSlashes = Mathf.Min(bufferedSlashes + 1, availableFollowUps);
                }
                else if (runAttack)
                    runFollowUpQueued = true;
            }
        }

        if (!BlocksActions)
        {
            if (forceQueued)
            {
                forceQueued = false;
                return Attack.Force;
            }

            if (runFollowUpQueued)
            {
                runFollowUpQueued = false;
                return Attack.FirstSlash;
            }

            return tapAttack;
        }

        float recoveryStart = comboStage switch
        {
            1 => 0.90f,
            2 => 0.88f,
            3 => 0.93f,
            _ => 1f
        };
        if (bufferedSlashes > 0 && pose.normalizedTime >= recoveryStart)
        {
            bufferedSlashes--;
            return comboStage switch
            {
                1 => Attack.SecondSlash,
                2 => Attack.ThirdSlash,
                _ => Attack.FirstSlash
            };
        }

        return Attack.None;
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
            animator.CrossFadeInFixedTime(state, chainsSlash ? 0.10f : 0.06f, 0, 0f);
    }

    internal void CancelInput()
    {
        IsHolding = false;
        forceQueued = false;
        bufferedSlashes = 0;
        runFollowUpQueued = false;
    }

    private void UpdateMotion(Animator animator, int state, float normalizedTime)
    {
        if (state != motionState)
        {
            motionState = state;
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

    private static int GetComboStage(int state)
    {
        if (state == FirstSlash)
            return 1;
        if (state == SecondSlash)
            return 2;
        return state == ThirdSlash ? 3 : 0;
    }
}

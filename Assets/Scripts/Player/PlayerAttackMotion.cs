using UnityEngine;

public sealed class PlayerAttackMotion : StateMachineBehaviour
{
    [SerializeField] private AnimationCurve horizontal;
    [SerializeField] private AnimationCurve forward;
    [SerializeField] private float clipDuration;

    internal Vector3 Sample(float normalizedTime)
    {
        float time = Mathf.Clamp01(normalizedTime) * clipDuration;
        return new Vector3(horizontal.Evaluate(time) - horizontal.Evaluate(0f), 0f,
            forward.Evaluate(time) - forward.Evaluate(0f));
    }
}

using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PlayerRest : MonoBehaviour
{
    private enum Phase { Inactive, Darkening, Revealing, Seated, Rising }

    private static readonly int Locomotion = Animator.StringToHash("Base Layer.Standing.Standing Locomotion");
    private static readonly int Sit = Animator.StringToHash("Base Layer.Camp Idle");
    private static readonly int Rise = Animator.StringToHash("Base Layer.Camp Rise");

    [SerializeField] private Animator animator;
    [SerializeField] private Image fade;
    [SerializeField] private GameObject prompt;
    [SerializeField] private Renderer[] equipment;
    [SerializeField, Min(0.1f)] private float fadeSeconds = 0.55f;

    private RestArea area;
    private Phase phase;
    private float opacity;
    private bool waitingForRelease;
    internal bool Active => phase != Phase.Inactive;
    internal Transform CameraView => area != null ? area.CameraView : null;
    internal float CameraWeight { get; private set; }

    // Lighting the fire doesn't take control of the player.
    internal bool TryBegin(bool canInteract, bool interactPressed)
    {
        var nearby = canInteract ? RestArea.Nearest(transform.position) : null;
        SetPrompt(nearby != null);
        if (nearby == null || !interactPressed)
            return false;
        if (!nearby.Lit)
        {
            nearby.Ignite();
            return false;
        }

        SetPrompt(false);
        area = nearby;
        phase = Phase.Darkening;
        fade.enabled = true;
        return true;
    }

    internal static bool CanRest(AnimatorStateInfo pose) => pose.fullPathHash == Locomotion;

    private void SetPrompt(bool visible)
    {
        if (prompt != null && prompt.activeSelf != visible)
            prompt.SetActive(visible);
    }

    internal void Tick(bool moving)
    {
        if (area == null || !area.isActiveAndEnabled)
        {
            Cancel();
            return;
        }

        switch (phase)
        {
            case Phase.Darkening:
                FadeTo(1f);
                if (opacity >= 1f)
                {
                    SitAtFire();
                    phase = Phase.Revealing;
                }
                break;
            case Phase.Revealing:
                FadeTo(0f);
                if (opacity <= 0f)
                {
                    fade.enabled = false;
                    waitingForRelease = moving;
                    phase = Phase.Seated;
                }
                break;
            case Phase.Seated:
                // Walking up to the fire with a key held must not instantly end the rest.
                if (!moving)
                    waitingForRelease = false;
                else if (!waitingForRelease)
                {
                    animator.CrossFadeInFixedTime(Rise, 0.08f, 0, 0f);
                    phase = Phase.Rising;
                }
                break;
            case Phase.Rising:
                var state = animator.IsInTransition(0)
                    ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
                // The Animator may still report the seated loop until its next evaluation.
                if (state.fullPathHash == Sit)
                    break;
                CameraWeight = Mathf.SmoothStep(1f, 0f, state.normalizedTime);
                if (state.fullPathHash != Rise || state.normalizedTime >= 1f)
                    Cancel();
                break;
        }
    }

    private void FadeTo(float target)
    {
        opacity = Mathf.MoveTowards(opacity, target, Time.unscaledDeltaTime / fadeSeconds);
        fade.color = new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 1f, opacity));
    }

    private void SitAtFire()
    {
        // The capsule stays at the feet, clear of the stump throughout the rise.
        var body = GetComponent<CharacterController>();
        body.enabled = false;
        transform.SetPositionAndRotation(area.StandingPoint.position, area.StandingPoint.rotation);
        body.enabled = true;
        body.Move(Vector3.down * 0.15f);
        foreach (var item in equipment)
            item.forceRenderingOff = true;
        animator.Play(Sit, 0, 0f);
        CameraWeight = 1f;
        var health = GetComponent<Health>();
        health.Heal(health.Maximum);
        GetComponent<PlayerStamina>().RestoreFull();
    }

    private void OnDisable() => Cancel();

    internal void Cancel()
    {
        SetPrompt(false);
        if (!Active)
            return;

        if (phase != Phase.Darkening)
        {
            foreach (var item in equipment)
                item.forceRenderingOff = false;
            if (animator.isActiveAndEnabled)
                animator.CrossFadeInFixedTime(Locomotion, 0.18f, 0, 0f);
        }
        opacity = CameraWeight = 0f;
        fade.color = Color.clear;
        fade.enabled = false;
        phase = Phase.Inactive;
        area = null;
    }
}

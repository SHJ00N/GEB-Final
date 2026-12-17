using Unity.Cinemachine;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerLockOnCamera : CinemachineExtension
{
    private const float TargetFramingWeight = 0.52f;
    private const float TransitionDuration = 0.2f;
    private const float ZoomOutDuration = 0.5f;
    private const float MinimumFieldOfView = 48f;

    [SerializeField] private PlayerLockOn lockOn;
    [SerializeField] private PlayerRest rest;

    private sealed class FramingState : VcamExtraStateBase
    {
        internal EnemyLockOnTarget Target;
        internal Vector3 SwitchFrom;
        internal float SwitchProgress;
        internal Vector3 LastAimPosition;
        internal float Weight;
        internal float ZoomWeight;
    }

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize || lockOn == null)
            return;

        if (rest != null && rest.CameraWeight > 0f && rest.CameraView != null)
        {
            Transform view = rest.CameraView;
            float weight = rest.CameraWeight;
            // Blend in camera space so an opposite view orbits around the player.
            Vector3 pivot = rest.transform.position + Vector3.up;
            Vector3 followOffset = Quaternion.Inverse(state.GetCorrectedOrientation()) * (state.GetFinalPosition() - pivot);
            Vector3 seatOffset = Quaternion.Inverse(view.rotation) * (view.position - pivot);
            Quaternion rotation = Quaternion.Slerp(state.GetCorrectedOrientation(), view.rotation, weight);
            state.PositionCorrection += pivot + rotation * Vector3.Lerp(followOffset, seatOffset, weight)
                - state.GetFinalPosition();
            state.OrientationCorrection = Quaternion.Inverse(state.RawOrientation) * rotation;
            return;
        }

        FramingState framing = GetExtraState<FramingState>(vcam);
        EnemyLockOnTarget target = lockOn.CurrentTarget;
        bool isLocked = target != null;
        if (isLocked)
        {
            if (framing.Target != target)
            {
                framing.SwitchFrom = framing.LastAimPosition;
                framing.SwitchProgress = framing.Target != null ? 0f : 1f;
            }
            framing.SwitchProgress = deltaTime < 0f ? 1f
                : Mathf.MoveTowards(framing.SwitchProgress, 1f, deltaTime / TransitionDuration);
            framing.LastAimPosition = Vector3.Lerp(framing.SwitchFrom, target.AimPosition,
                Mathf.SmoothStep(0f, 1f, framing.SwitchProgress));
        }
        framing.Target = target;

        float desiredWeight = isLocked ? 1f : 0f;
        framing.Weight = deltaTime < 0f
            ? desiredWeight
            : Mathf.MoveTowards(framing.Weight, desiredWeight, deltaTime / TransitionDuration);
        float zoomDuration = isLocked ? ZoomOutDuration : TransitionDuration;
        framing.ZoomWeight = deltaTime < 0f
            ? desiredWeight
            : Mathf.MoveTowards(framing.ZoomWeight, desiredWeight, deltaTime / zoomDuration);
        state.Lens.FieldOfView = Mathf.Lerp(state.Lens.FieldOfView,
            Mathf.Max(state.Lens.FieldOfView, MinimumFieldOfView), Mathf.SmoothStep(0f, 1f, framing.ZoomWeight));
        if (framing.Weight <= 0f)
            return;

        Vector3 cameraPosition = state.GetFinalPosition();
        Vector3 toPlayer = lockOn.PlayerCenter - cameraPosition;
        Vector3 toTarget = framing.LastAimPosition - cameraPosition;
        if (toPlayer.sqrMagnitude < 0.000001f || toTarget.sqrMagnitude < 0.000001f)
            return;

        // Blend camera rays so nearby players and distant enemies both influence the screen composition.
        Vector3 framedDirection = Vector3.Slerp(toPlayer.normalized, toTarget.normalized, TargetFramingWeight);
        Quaternion goal = Quaternion.LookRotation(framedDirection, state.ReferenceUp);
        float blend = Mathf.SmoothStep(0f, 1f, framing.Weight);
        Quaternion orientation = Quaternion.Slerp(state.GetCorrectedOrientation(), goal, blend);
        float focusDistance = Mathf.Lerp(toPlayer.magnitude, toTarget.magnitude, TargetFramingWeight);
        state.ReferenceLookAt = cameraPosition + orientation * Vector3.forward * focusDistance;
        state.OrientationCorrection = Quaternion.Inverse(state.RawOrientation) * orientation;
    }
}

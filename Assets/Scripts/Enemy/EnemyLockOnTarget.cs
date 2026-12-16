using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class EnemyLockOnTarget : MonoBehaviour
{
    private static readonly HashSet<EnemyLockOnTarget> activeTargets = new();

    [SerializeField] private Transform aimPoint;

    internal static IReadOnlyCollection<EnemyLockOnTarget> ActiveTargets => activeTargets;
    public Vector3 AimPosition => aimPoint != null ? aimPoint.position : transform.position;

    private void OnEnable() => activeTargets.Add(this);

    private void OnDisable() => activeTargets.Remove(this);
}

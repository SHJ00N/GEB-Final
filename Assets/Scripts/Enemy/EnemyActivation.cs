using System.Linq;
using UnityEngine;

// Keep distant encounters in the scene without ticking their agents, triggers and animators.
[DefaultExecutionOrder(-200)]
[DisallowMultipleComponent]
public sealed class EnemyActivation : MonoBehaviour
{
    [SerializeField] private Transform player;
    [SerializeField, Min(30f)] private float activeDistance = 95f;
    [SerializeField, Min(1f)] private float sleepMargin = 20f;

    private EnemyController[] enemies;
    private float nextCheck;

    private void Awake()
    {
        enemies = GetComponentsInChildren<EnemyController>();
        // Each post or patrol is a separate parent. Bind before distance culling splits it.
        foreach (var group in enemies.GroupBy(enemy => enemy.transform.parent))
        {
            if (group.Key == transform || group.Count() < 2)
                continue;

            var members = group.ToArray();
            foreach (var enemy in members)
                enemy.Group = members;
        }
        Refresh();
    }

    private void Update()
    {
        if (Time.time >= nextCheck)
            Refresh();
    }

    private void Refresh()
    {
        nextCheck = Time.time + 0.35f;
        if (player == null)
            return;

        Vector3 position = player.position;
        foreach (var enemy in enemies)
        {
            // Death owns the visible corpse until its delayed return to the pool.
            if (enemy == null || !enemy.enabled)
                continue;

            var unit = enemy.gameObject;
            float distance = (enemy.ActivationPosition - position).sqrMagnitude;
            if (unit.activeSelf)
            {
                float limit = activeDistance + sleepMargin;
                if (distance > limit * limit && !enemy.InCombat)
                    unit.SetActive(false);
            }
            else if (enemy.InCombat || distance < activeDistance * activeDistance)
            {
                unit.SetActive(true);
            }
        }
    }
}

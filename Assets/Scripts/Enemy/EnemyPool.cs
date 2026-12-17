using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

// Each placed enemy owns its route, group and leader references. Rent by identity
// so a returning escort can never take another enemy's place.
public static class EnemyPool
{
    private static readonly HashSet<EnemyController> available = new();
    private static readonly HashSet<EnemyController> corpses = new();

    public static int Count => available.Count;

    internal static void TrackCorpse(EnemyController enemy) => corpses.Add(enemy);

    internal static void Return(EnemyController enemy)
    {
        corpses.Remove(enemy);
        enemy.gameObject.SetActive(false);
        available.Add(enemy);
    }

    internal static void ResetEncounters()
    {
        // Include sleeping escorts that have received a group alert. Only fighting
        // survivors return to their posts. Their health is independent of the pool.
        foreach (var enemy in Object.FindObjectsByType<EnemyController>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
            enemy.Disengage();
        RespawnDefeated();
    }

    private static void RespawnDefeated()
    {
        if (available.Count == 0 && corpses.Count == 0)
            return;

        using var snapshot = ListPool<EnemyController>.Get(out var defeated);
        defeated.AddRange(available);
        defeated.AddRange(corpses);
        foreach (var enemy in defeated)
        {
            // Deactivation also cancels the corpse's delayed return before reuse.
            if (corpses.Contains(enemy))
                Return(enemy);

            // Let the next distance check wake nearby enemies during the fade.
            var activation = enemy.GetComponentInParent<EnemyActivation>(true);
            TryRent(enemy, activation == null || !activation.isActiveAndEnabled);
        }
    }

    public static bool TryRent(EnemyController enemy) => TryRent(enemy, true);

    private static bool TryRent(EnemyController enemy, bool activate)
    {
        if (enemy == null || !available.Remove(enemy))
            return false;

        enemy.ResetForReuse();
        if (activate)
            enemy.gameObject.SetActive(true);
        return true;
    }

    internal static void Forget(EnemyController enemy)
    {
        available.Remove(enemy);
        corpses.Remove(enemy);
    }
}

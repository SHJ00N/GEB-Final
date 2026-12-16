using System.Collections.Generic;

// Each placed enemy owns its route, group and leader references. Rent by identity
// so a returning escort can never take another enemy's place.
public static class EnemyPool
{
    private static readonly HashSet<EnemyController> available = new();

    public static int Count => available.Count;

    internal static void Return(EnemyController enemy)
    {
        enemy.gameObject.SetActive(false);
        available.Add(enemy);
    }

    public static bool TryRent(EnemyController enemy)
    {
        if (enemy == null || !available.Remove(enemy))
            return false;

        enemy.ResetForReuse();
        enemy.gameObject.SetActive(true);
        return true;
    }

    internal static void Forget(EnemyController enemy) => available.Remove(enemy);
}

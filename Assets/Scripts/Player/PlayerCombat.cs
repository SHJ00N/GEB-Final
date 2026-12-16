using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerController))]
public sealed class PlayerCombat : MonoBehaviour
{
    [SerializeField, Min(1)] private int attackDamage = 25;
    [SerializeField] private MeleeTrigger sword;
    [SerializeField] private BoxCollider shield;
    [SerializeField, Min(0f)] private float lungeStopDistance = 1.15f;

    private PlayerController player;
    private Collider[] nearby = new Collider[16];

    private void Awake() => player = GetComponent<PlayerController>();

#if UNITY_EDITOR
    private readonly CombatDebug attackDebug = new CombatDebug(new Color(1f, 0.74f, 0.06f));
    private readonly CombatDebug guardDebug = new CombatDebug(new Color(0.06f, 0.8f, 1f));

    private void LateUpdate()
    {
        if (Input.GetKeyDown(KeyCode.F2))
            CombatDebug.Visible = !CombatDebug.Visible;
        attackDebug.DrawBlade(sword.Blade);
        if (shield.enabled)
            guardDebug.DrawCollider(shield);
    }
#endif

    private void OnDisable()
    {
        ResetTriggers();
#if UNITY_EDITOR
        attackDebug.Release();
        guardDebug.Release();
#endif
    }

    internal void ResetTriggers()
    {
        if (sword != null)
            sword.Close();
        if (shield != null)
            shield.enabled = false;
    }

    internal bool TryBlock(MeleeTrigger incoming, out BoxCollider contact)
    {
        contact = shield;
        return shield.enabled && incoming.Touched(shield);
    }

    private int FindNearby(Vector3 origin, float radius)
    {
        int count;
        while ((count = Physics.OverlapSphereNonAlloc(origin, radius, nearby, Physics.DefaultRaycastLayers,
                   QueryTriggerInteraction.Ignore)) == nearby.Length)
            nearby = new Collider[nearby.Length * 2];
        return count;
    }

    // Keep the forward step from sliding around a close target before the swing connects.
    internal Vector3 LimitLunge(Vector3 step)
    {
        Vector3 origin = transform.position + Vector3.up * 0.9f;
        float limit = step.magnitude;
        int count = FindNearby(origin, lungeStopDistance + limit);
        for (int i = 0; i < count; i++)
        {
            if (!nearby[i].TryGetComponent(out EnemyController enemy))
                continue;

            Vector3 offset = enemy.Body is BoxCollider
                ? enemy.Body.ClosestPoint(origin) - origin
                : enemy.transform.position - transform.position;
            offset.y = 0f;
            if (Vector3.Dot(offset, step) > 0f && Vector3.Angle(transform.forward, offset) <= 57.5f)
                limit = Mathf.Min(limit, Mathf.Max(0f, offset.magnitude - lungeStopDistance));
        }
        return Vector3.ClampMagnitude(step, limit);
    }

    internal void UpdateTriggers(bool guarding, bool checkingContact, bool strike)
    {
        shield.enabled = guarding;
        if (!checkingContact)
        {
            sword.Close();
            return;
        }

        Vector3 origin = transform.position + Vector3.up * 0.9f;
        sword.Sample(origin);
        if (!strike)
            return;

#if UNITY_EDITOR
        attackDebug.MarkContact(sword.Blade);
#endif
        foreach (Collider candidate in sword)
        {
            if (candidate == null || !candidate.enabled || candidate.isTrigger ||
                !candidate.TryGetComponent(out EnemyController enemy) || candidate != enemy.Body)
                continue;

            if (Physics.Linecast(origin, candidate.bounds.center, out RaycastHit hit, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) && hit.collider != candidate)
                continue;

            enemy.TakeDamage(attackDamage, player, sword);
        }
        sword.Close();
    }
}

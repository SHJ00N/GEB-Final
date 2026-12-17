using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
public sealed class TriceratopsFootsteps : MonoBehaviour
{
    [SerializeField] private Transform[] feet;
    [SerializeField] private ParticleSystem dust;
    private NavMeshAgent agent;
    private EnemyController enemy;

    private void Awake()
    {
        agent = GetComponentInParent<NavMeshAgent>();
        enemy = agent.GetComponent<EnemyController>();
    }

    public void OnStomp()
    {
        if (!enemy.TryStomp())
            return;

        // Front feet are the first and third contacts in the walk cycle.
        EmitStompDust(feet[0]);
        EmitStompDust(feet[2]);
    }

    private void EmitStompDust(Transform foot)
    {
        if (!GroundPoint(foot, out Vector3 point))
            return;

        // A low, fast ring spreads past the feet while a slower cloud billows up.
        Vector3 forward = agent.transform.forward;
        for (int i = 0; i < 56; i++)
        {
            bool plume = i >= 36;
            float angle = i * 2.4f;
            Vector3 radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            float spread = plume ? 1.4f + i % 5 * 0.45f : 3.4f + i % 5 * 0.8f;
            float lift = plume ? 2.2f + i % 4 * 0.7f : 0.45f + i % 4 * 0.36f;
            var puff = new ParticleSystem.EmitParams
            {
                position = point + radial * 0.32f,
                velocity = radial * spread + forward * (plume ? 1.2f : 2.2f) + Vector3.up * lift,
                startSize = (plume ? 1.25f : 0.88f) + i % 6 * 0.16f,
                startLifetime = (plume ? 0.85f : 0.66f) + i % 5 * 0.09f
            };
            dust.Emit(puff, 1);
        }
    }

    // Walk clip events mark each foot plant. The outgoing walk can still fire
    // events while blending into the fall, after navigation has stopped.
    public void OnFootPlant(int index)
    {
        if (!agent.isActiveAndEnabled || !agent.isOnNavMesh || agent.isStopped ||
            agent.velocity.sqrMagnitude < 0.01f)
            return;

        if (!GroundPoint(feet[index], out Vector3 point))
            return;

        CombatAudio.Play(Sound.DinoStep, point);
        var puff = new ParticleSystem.EmitParams
        {
            position = point,
            applyShapeToPosition = true
        };
        dust.Emit(puff, 10);
    }

    private bool GroundPoint(Transform foot, out Vector3 point)
    {
        Vector3 origin = foot.position + Vector3.up * 0.25f;
        bool grounded = Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 1.25f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        point = hit.point + hit.normal * 0.06f;
        return grounded && hit.normal.y >= 0.5f && !hit.transform.IsChildOf(agent.transform);
    }
}

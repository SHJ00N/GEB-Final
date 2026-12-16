using UnityEngine;

// Emit in world space so recoil and death cannot drag the impact along.
public sealed class MeleeImpact : MonoBehaviour
{
    internal enum Surface { Flesh, Bone, Shield }

    [SerializeField] private ParticleSystem fragments;
    [SerializeField] private ParticleSystem powder;
    [SerializeField] private ParticleSystem blood;
    [SerializeField] private Transform hips;

    internal void Play(Surface surface, Collider target, Vector3 source, MeleeTrigger incoming)
    {
        Bounds bounds = target.bounds;
        Vector3 outward = Vector3.ProjectOnPlane(source - bounds.center, Vector3.up).normalized;
        if (outward.sqrMagnitude < 0.01f)
            outward = transform.forward;

        // The contact may have been sampled just before the hit marker. Keep the
        // burst on the struck surface even if the blade has already passed through.
        bool guard = surface == Surface.Shield;
        Vector3 point = bounds.center + outward * (guard ? 0.1f : bounds.extents.x);
        if (surface == Surface.Bone && target is BoxCollider)
        {
            // A large rotated body can be several metres wider than the sword.
            Vector3 origin = source + Vector3.up;
            if (incoming != null)
                origin.y = incoming.Blade.ClosestPoint(origin).y;
            point = target.ClosestPoint(origin);
        }
        else if (!guard)
        {
            point.y += bounds.extents.y * 0.25f;
            if (incoming != null)
                point.y = Mathf.Clamp(incoming.Blade.ClosestPoint(point).y,
                    bounds.center.y - bounds.extents.y * 0.1f, bounds.center.y + bounds.extents.y * 0.7f);
            // The player can leap above the grounded capsule during a heavy attack.
            if (hips != null)
                point.y = Mathf.Max(point.y, hips.position.y - 0.05f);
        }

        Vector3 side = Vector3.Cross(Vector3.up, outward);
        if (surface == Surface.Flesh)
            SprayBlood(point, outward, side, incoming.SwingDelta);
        else
            ScatterFragments(point, outward, side, guard);
    }

    private void ScatterFragments(Vector3 point, Vector3 outward, Vector3 side, bool guard)
    {
        Color tint = guard ? new Color(0.82f, 0.88f, 0.96f) : new Color(0.90f, 0.83f, 0.69f);
        int count = guard ? 13 : 17;
        float width = guard ? 0.061f : 0.096f;
        for (int i = 0; i < count; i++)
        {
            float angle = i * 2.4f + Time.time * 5f;
            Vector3 spread = side * Mathf.Cos(angle) + Vector3.up * Mathf.Sin(angle);
            float speed = 2.6f + (i % 4) * 1.45f;
            var chip = new ParticleSystem.EmitParams
            {
                position = point,
                velocity = spread * speed + outward * (0.95f + i * 0.1f) + Vector3.up * 1.55f,
                startSize = width * (0.65f + 0.14f * (i % 5)),
                startColor = Color.Lerp(tint * 0.65f, tint, (i % 3) * 0.5f)
            };
            fragments.Emit(chip, 1);
        }

        if (!guard)
            EmitCloud(point, new Color(0.8f, 0.72f, 0.58f, 0.6f), 8);
    }

    private void SprayBlood(Vector3 point, Vector3 outward, Vector3 side, Vector3 swing)
    {
        // Carry most of the spray across the body with the swing. A steep cut still
        // needs some lateral spread to read from behind the player.
        if (Vector3.Dot(swing, side) < 0f)
            side = -side;
        Vector3 sweep = side + Vector3.up * (0.4f * swing.normalized.y);
        float phase = Time.time * 5f;
        for (int i = 0; i < 40; i++)
        {
            float angle = phase + i * 2.4f;
            float variation = Mathf.Repeat(i * 0.729f + phase, 1f);
            bool fine = i >= 9;
            float speed = (fine ? 3.6f : 2.4f) + 3.2f * variation;
            Vector3 fan = sweep * (i % 5 == 0 ? -0.65f : 0.85f)
                + Vector3.up * (0.5f * Mathf.Sin(angle)) + outward * (0.36f * Mathf.Cos(angle));
            var drop = new ParticleSystem.EmitParams
            {
                position = point,
                velocity = fan * speed + outward * 0.55f + Vector3.up * 2.1f,
                startSize = (fine ? 0.033f : 0.086f) * (1.25f - 0.8f * variation),
                startColor = Color.Lerp(new Color(0.13f, 0.004f, 0.012f), new Color(0.41f, 0.016f, 0.03f), variation)
            };
            blood.Emit(drop, 1);
        }

        // A dense, short-lived core breaks up into finer mist along the cut.
        for (int i = 0; i < 12; i++)
        {
            float t = i / 11f;
            var mist = new ParticleSystem.EmitParams
            {
                position = point,
                velocity = sweep * Mathf.Lerp(-1.4f, 3.9f, t)
                    + Vector3.up * (0.8f + Mathf.Sin(phase + i * 2.4f)),
                startSize = Mathf.Lerp(0.95f, 0.55f, t),
                startLifetime = Mathf.Lerp(0.19f, 0.33f, t),
                startColor = new Color(0.21f + 0.11f * t, 0.005f, 0.016f, 0.84f),
                applyShapeToPosition = true
            };
            powder.Emit(mist, 1);
        }
    }

    private void EmitCloud(Vector3 point, Color color, int count)
    {
        var puff = new ParticleSystem.EmitParams
        {
            position = point,
            startColor = color,
            applyShapeToPosition = true
        };
        powder.Emit(puff, count);
    }
}

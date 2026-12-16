using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider), typeof(Rigidbody))]
public sealed class MeleeTrigger : MonoBehaviour
{
    // Collect blade contacts during the last part of the swing. The attack's existing
    // animation marker is still the only point at which contacts take effect.
    internal const float ContactSeconds = 0.08f;

    private BoxCollider blade;
    private readonly HashSet<Collider> contacts = new HashSet<Collider>();
    private Collider[] overlaps = new Collider[12];
    private Vector3 previousPivot;
    private Vector3 previousCenter;
    private Quaternion previousRotation;
    private Vector3 swingStart;

    internal BoxCollider Blade => blade;
    internal Vector3 SwingDelta => transform.position - swingStart;
    public HashSet<Collider>.Enumerator GetEnumerator() => contacts.GetEnumerator();
    internal bool Touched(Collider target) => target != null && contacts.Contains(target);

    private void Awake()
    {
        blade = GetComponent<BoxCollider>();
        blade.enabled = false;
    }

    private void OnTriggerEnter(Collider other) => Record(other);
    private void OnTriggerStay(Collider other) => Record(other);

    private void Record(Collider other)
    {
        if (blade.enabled && other != blade && !Physics.GetIgnoreLayerCollision(gameObject.layer, other.gameObject.layer)
            && !Physics.GetIgnoreCollision(blade, other))
            contacts.Add(other);
    }

    internal void Sample(Vector3 pivot)
    {
        Vector3 center = transform.TransformPoint(blade.center);
        Quaternion rotation = transform.rotation;
        if (!blade.enabled)
        {
            swingStart = transform.position;
            blade.enabled = true;
            previousPivot = pivot;
            previousCenter = center;
            previousRotation = rotation;
        }

        // An animated blade can pass completely through a target between PhysX steps.
        // Sample the same oriented trigger along its path, including the marker frame.
        Physics.SyncTransforms();
        Vector3 half = Vector3.Scale(blade.size, transform.lossyScale) * 0.5f;
        float travel = Vector3.Distance(previousCenter, center)
            + Quaternion.Angle(previousRotation, rotation) * Mathf.Deg2Rad * half.magnitude;
        int steps = Mathf.Clamp(Mathf.CeilToInt(travel / 0.06f), 1, 32);
        for (int i = 1; i <= steps; i++)
        {
            float t = (float)i / steps;
            // A straight chord cuts through the inside of the swing at low frame rates.
            Vector3 position = Vector3.Lerp(previousPivot, pivot, t)
                + Vector3.Slerp(previousCenter - previousPivot, center - pivot, t);
            Quaternion orientation = Quaternion.Slerp(previousRotation, rotation, t);
            int count;
            while ((count = Physics.OverlapBoxNonAlloc(position, half, overlaps, orientation,
                       Physics.AllLayers, QueryTriggerInteraction.Collide)) == overlaps.Length)
                overlaps = new Collider[overlaps.Length * 2];
            for (int j = 0; j < count; j++)
                Record(overlaps[j]);
        }
        previousPivot = pivot;
        previousCenter = center;
        previousRotation = rotation;
    }

    internal void Close()
    {
        if (blade != null && blade.enabled)
            blade.enabled = false;
        if (contacts.Count != 0)
            contacts.Clear();
    }

    private void OnDisable() => Close();
}

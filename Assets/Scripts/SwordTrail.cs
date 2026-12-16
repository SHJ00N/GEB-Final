using System.Collections.Generic;
using UnityEngine;

// The local Z axis runs from the base of the blade to its tip.
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
[DisallowMultipleComponent]
public sealed class SwordTrail : MonoBehaviour
{
    [SerializeField, Min(0.01f)] private float bladeLength = 0.74f;
    [SerializeField, Range(0.04f, 0.2f)] private float lifetime = 0.115f;
    [SerializeField, Range(0.1f, 1f)] private float bladeCoverage = 0.72f;

    private struct Sample
    {
        public Vector3 root;
        public Vector3 tip;
        public float time;
        public float strength;
    }

    private readonly List<Sample> history = new List<Sample>(24);
    private readonly List<Vector3> vertices = new List<Vector3>(128);
    private readonly List<Vector2> uv = new List<Vector2>(128);
    private readonly List<int> triangles = new List<int>(384);
    private Animator animator;
    private MeshRenderer ribbon;
    private Mesh mesh;

    private void OnEnable()
    {
        animator = GetComponentInParent<Animator>();
        ribbon = GetComponent<MeshRenderer>();
        ribbon.enabled = false;
    }

    private void OnDisable()
    {
        history.Clear();
        ribbon.enabled = false;
        if (mesh != null)
            Destroy(mesh);
    }

    private void LateUpdate()
    {
        if (Time.deltaTime > 0f)
            UpdateTrail(Time.time);
    }

    private void UpdateTrail(float now)
    {
        // Read the evaluated animation, including the follow-through after the hit check.
        var pose = animator.IsInTransition(0)
            ? animator.GetNextAnimatorStateInfo(0)
            : animator.GetCurrentAnimatorStateInfo(0);
        float marker = pose.fullPathHash == EnemyController.AttackState
            ? EnemyController.AttackContactTime
            : PlayerAttacks.HitTime(pose.fullPathHash);
        float offset = (pose.normalizedTime - marker) * pose.length;

        if (history.Count > 0 && now - history[history.Count - 1].time >= lifetime)
            history.Clear();
        if (offset >= -0.14f && offset <= 0.12f)
        {
            var sample = new Sample
            {
                root = transform.position,
                tip = transform.TransformPoint(Vector3.forward * bladeLength),
                time = now
            };
            if (history.Count > 0)
            {
                Sample last = history[history.Count - 1];
                float speed = Vector3.Distance(last.tip, sample.tip) / Mathf.Max(now - last.time, 0.001f);
                sample.strength = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(6f, 23f, speed));
                sample.strength *= Mathf.Clamp01((0.12f - offset) / 0.055f);
            }
            history.Add(sample);
        }

        // Keep one sample past the end so the taper can reach zero between frames.
        while (history.Count > 1 && now - history[1].time >= lifetime)
            history.RemoveAt(0);
        if (history.Count < 2)
        {
            if (ribbon.enabled)
                ribbon.enabled = false;
            return;
        }

        BuildRibbon(now);
    }

    private void BuildRibbon(float now)
    {
        if (mesh == null)
        {
            mesh = new Mesh { name = "Sword wake" };
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }
        vertices.Clear();
        uv.Clear();
        triangles.Clear();
        Matrix4x4 toLocal = transform.worldToLocalMatrix;
        int last = history.Count - 1;
        for (int i = 0; i < last; ++i)
        {
            Sample a = history[Mathf.Max(0, i - 1)];
            Sample b = history[i];
            Sample c = history[i + 1];
            Sample d = history[Mathf.Min(i + 2, last)];
            int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(b.tip, c.tip) / 0.14f), 1, 16);
            for (int j = i == 0 ? 0 : 1; j <= steps; ++j)
            {
                float t = (float)j / steps;
                float age = (now - Mathf.Lerp(b.time, c.time, t)) / lifetime;
                float fade = 1f - Mathf.SmoothStep(0f, 1f, age);
                float strength = Mathf.Lerp(b.strength, c.strength, t) * fade;
                Vector3 root = Spline(a.root, b.root, c.root, d.root, t);
                Vector3 tip = Spline(a.tip, b.tip, c.tip, d.tip, t);
                Vector3 inner = Vector3.Lerp(tip, root, bladeCoverage * Mathf.Sqrt(fade));
                int k = vertices.Count;
                vertices.Add(toLocal.MultiplyPoint3x4(inner));
                vertices.Add(toLocal.MultiplyPoint3x4(tip));
                uv.Add(new Vector2(0f, strength));
                uv.Add(new Vector2(1f, strength));
                if (k == 0)
                    continue;
                triangles.Add(k - 2);
                triangles.Add(k - 1);
                triangles.Add(k);
                triangles.Add(k);
                triangles.Add(k - 1);
                triangles.Add(k + 1);
            }
        }
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(triangles, 0);
        ribbon.enabled = true;
    }

    // Catmull-Rom passes through the recorded world positions of both edges.
    private static Vector3 Spline(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
    {
        return b + 0.5f * t * ((c - a) + t * ((2f * a - 5f * b + 4f * c - d)
            + t * (3f * (b - c) + d - a)));
    }
}

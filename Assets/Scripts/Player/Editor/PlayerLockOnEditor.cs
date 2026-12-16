using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(PlayerLockOn))]
public sealed class PlayerLockOnEditor : Editor
{
    private static readonly Color ListColor = new(0.01f, 0.48f, 0.24f);
    private static readonly Color ReleaseColor = new(1f, 0.45f, 0.03f);

    private void OnSceneGUI()
    {
        serializedObject.Update();
        var lockOn = (PlayerLockOn)target;
        Vector3 center = lockOn.transform.position;
        var acquire = serializedObject.FindProperty("acquisitionDistance");
        var release = serializedObject.FindProperty("releaseDistance");
        DrawDistance(center, Vector3.right, acquire, 0f, ListColor, "List");
        DrawDistance(center, Vector3.left, release, acquire.floatValue, ReleaseColor, "Release");
        serializedObject.ApplyModifiedProperties();

        var camera = serializedObject.FindProperty("viewCamera").objectReferenceValue as Camera;
        if (camera == null)
            camera = Camera.main;
        if (camera != null && Event.current.type == EventType.Repaint)
            DrawViewport(camera, lockOn.AcquisitionViewport, center, acquire.floatValue);
    }

    private static void DrawDistance(Vector3 center, Vector3 direction, SerializedProperty distance,
        float minimum, Color color, string label)
    {
        using var scope = new Handles.DrawingScope(color);
        float radius = Mathf.Max(minimum, distance.floatValue);
        Handles.DrawWireDisc(center, Vector3.up, radius, 3f);
        Vector3 point = center + direction * radius;
        float size = HandleUtility.GetHandleSize(point);
        EditorGUI.BeginChangeCheck();
        Vector3 dragged = Handles.Slider(point, direction, size * 0.14f, Handles.SphereHandleCap, 0.1f);
        if (EditorGUI.EndChangeCheck())
            distance.floatValue = Mathf.Max(minimum, Vector3.Dot(dragged - center, direction));
        Handles.Label(point + Camera.current.transform.up * size * 0.45f,
            $"{label}  {radius:0.#} m", EditorStyles.whiteBoldLabel);
    }

    // Clip the horizontal cross-section of the acquisition sphere to the camera's inset viewport.
    private static void DrawViewport(Camera camera, Rect viewport, Vector3 center, float radius)
    {
        const int steps = 96;
        var polygon = new List<Vector3>(steps * 2 + 12);
        for (int i = 0; i < steps; i++)
        {
            float angle = i * (2f * Mathf.PI / steps);
            polygon.Add(center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius);
        }

        Matrix4x4 crop = Matrix4x4.Scale(new Vector3(1f / viewport.width, 1f / viewport.height, 1f));
        var planes = GeometryUtility.CalculateFrustumPlanes(crop * camera.projectionMatrix * camera.worldToCameraMatrix);
        foreach (Plane plane in planes)
        {
            if (polygon.Count < 3)
                return;
            Vector3 previous = polygon[^1];
            float from = plane.GetDistanceToPoint(previous);
            int count = polygon.Count;
            for (int i = 0; i < count; i++)
            {
                Vector3 point = polygon[i];
                float to = plane.GetDistanceToPoint(point);
                if ((from < 0f) != (to < 0f))
                    polygon.Add(Vector3.Lerp(previous, point, from / (from - to)));
                if (to >= 0f)
                    polygon.Add(point);
                previous = point;
                from = to;
            }
            polygon.RemoveRange(0, count);
        }
        if (polygon.Count < 3)
            return;

        using (new Handles.DrawingScope(new Color(0.08f, 0.32f, 1f, 0.32f)))
            Handles.DrawAAConvexPolygon(polygon.ToArray());
        using (new Handles.DrawingScope(new Color(0.08f, 0.32f, 1f)))
        {
            polygon.Add(polygon[0]);
            Handles.DrawAAPolyLine(2f, polygon.ToArray());
        }
    }
}

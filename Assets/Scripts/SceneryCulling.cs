using System.Collections.Generic;
using UnityEngine;

// Only static scenery. Never deactivate a collider, a patrol route or a gameplay object.
[DisallowMultipleComponent]
public sealed class SceneryCulling : MonoBehaviour
{
    private const float CellSize = 24f;
    private const float Hysteresis = 8f;

    private sealed class Cell
    {
        public readonly List<MeshRenderer> renderers = new();
        public Bounds bounds;
        public float distance;
        public bool hidden;

        public void SetHidden(bool value)
        {
            if (hidden == value)
                return;
            hidden = value;
            foreach (var mesh in renderers)
                if (mesh != null)
                    mesh.forceRenderingOff = value;
        }
    }

    private readonly List<Cell> cells = new();
    private Camera view;
    private Vector3 lastPosition;
    private int nextCell;

    private void Awake()
    {
        var grid = new Dictionary<Vector3Int, Cell>();
        foreach (var mesh in GetComponentsInChildren<MeshRenderer>())
        {
            if (!mesh.enabled || mesh.forceRenderingOff || mesh.GetComponentInParent<LODGroup>() != null)
                continue;

            var bounds = mesh.bounds;
            float size = bounds.size.magnitude;
            // Preserve the skyline and let Unity handle large structures and authored LODs.
            if (size >= 20f)
                continue;
            var key = Vector3Int.FloorToInt(bounds.center / CellSize);
            key.y = size < 7f ? 0 : 1;
            if (!grid.TryGetValue(key, out var cell))
            {
                cell = new Cell { bounds = bounds, distance = key.y == 0 ? 90f : 165f };
                grid.Add(key, cell);
                cells.Add(cell);
            }
            cell.bounds.Encapsulate(bounds);
            cell.renderers.Add(mesh);
        }
    }

    private void OnEnable()
    {
        view = Camera.main;
        lastPosition = Vector3.positiveInfinity;
    }

    private void LateUpdate()
    {
        if (view == null || cells.Count == 0)
            return;

        var position = view.transform.position;
        // Distribute normal checks over eight frames. Refresh immediately on a checkpoint warp.
        bool warped = (position - lastPosition).sqrMagnitude > CellSize * CellSize;
        lastPosition = position;
        int count = warped ? cells.Count : (cells.Count + 7) / 8;
        for (int i = 0; i < count; i++)
        {
            var cell = cells[nextCell];
            nextCell = (nextCell + 1) % cells.Count;
            float limit = cell.distance + (cell.hidden ? 0f : Hysteresis);
            cell.SetHidden(cell.bounds.SqrDistance(position) > limit * limit);
        }
    }

    private void OnDisable()
    {
        foreach (var cell in cells)
            cell.SetHidden(false);
    }
}

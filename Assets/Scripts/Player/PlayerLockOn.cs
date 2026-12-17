using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerLockOn : MonoBehaviour
{
    [SerializeField] private Camera viewCamera;
    [Header("Lock-on range")]
    [Tooltip("플레이어 원점에서 적의 락온 지점까지 후보 목록에 포함할 최대 거리(m)")]
    [SerializeField, Min(0f)] private float acquisitionDistance = 16f;
    [Tooltip("현재 대상을 유지할 최대 거리(m). 초과하면 다른 후보로 전환합니다.")]
    [SerializeField, Min(0f)] private float releaseDistance = 20f;
    [Tooltip("화면 좌우에서 각각 제외할 너비(%). 0이면 화면 전체입니다.")]
    [SerializeField, Range(0f, 49f)] private float horizontalInsetPercent;
    [Tooltip("화면 위아래에서 각각 제외할 높이(%). 0이면 화면 전체입니다.")]
    [SerializeField, Range(0f, 49f)] private float verticalInsetPercent;
    [SerializeField] private LayerMask obstructionMask = Physics.DefaultRaycastLayers;

    public Rect AcquisitionViewport
    {
        get
        {
            float x = horizontalInsetPercent * 0.01f;
            float y = verticalInsetPercent * 0.01f;
            return Rect.MinMaxRect(x, y, 1f - x, 1f - y);
        }
    }

    private CharacterController characterController;
    private EnemyLockOnTarget currentTarget;
    private Texture2D marker;
    private readonly List<EnemyLockOnTarget> cycle = new();
    private readonly List<EnemyLockOnTarget> candidates = new();
    private IComparer<EnemyLockOnTarget> distanceOrder;

    public EnemyLockOnTarget CurrentTarget => currentTarget != null && currentTarget.isActiveAndEnabled
        ? currentTarget
        : null;

    internal Vector3 PlayerCenter => characterController != null
        ? transform.TransformPoint(characterController.center)
        : transform.position;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        distanceOrder = Comparer<EnemyLockOnTarget>.Create(CompareDistance);
        if (viewCamera == null)
            viewCamera = Camera.main;
    }

    private void OnDisable()
    {
        ClearTarget();
        cycle.Clear();
        candidates.Clear();
        if (marker != null)
            Destroy(marker);
        marker = null;
    }

    internal void ClearTarget() => currentTarget = null;

    internal void UpdateTarget(bool togglePressed, bool switchPressed)
    {
#if UNITY_EDITOR
        if (Input.GetKeyDown(KeyCode.F3))
            showRangeDebug = !showRangeDebug;
#endif
        RefreshTargets();
        // A destroyed Unity object still represents a previous lock until we replace it.
        bool wasLocked = currentTarget is not null;
        if (togglePressed)
        {
            if (wasLocked)
                ClearTarget();
            else
                SelectNearest();
            return;
        }
        if (!wasLocked)
            return;

        EnemyLockOnTarget target = CurrentTarget;
        int index = cycle.IndexOf(target);
        if (index < 0 && !CanRetain(target))
            SelectNearest();
        else if (switchPressed && cycle.Count > 0)
            currentTarget = cycle[(index + 1) % cycle.Count];
    }

    internal void RetargetIfLost()
    {
        // A hit can kill the target after input processing but before the camera updates.
        if (currentTarget is null || CurrentTarget != null)
            return;

        RefreshTargets();
        SelectNearest();
    }

    private void SelectNearest()
    {
        if (cycle.Count == 0)
        {
            ClearTarget();
            return;
        }

        cycle.Sort(distanceOrder);
        currentTarget = cycle[0];
    }

    private bool CanRetain(EnemyLockOnTarget target)
    {
        if (target == null || viewCamera == null)
            return false;

        // The existing target can stay locked in the band beyond acquisition range.
        float distanceSq = (target.AimPosition - transform.position).sqrMagnitude;
        return distanceSq > acquisitionDistance * acquisitionDistance
            && distanceSq <= releaseDistance * releaseDistance && IsVisible(target);
    }

    private void RefreshTargets()
    {
        candidates.Clear();
        if (viewCamera == null)
        {
            cycle.Clear();
            return;
        }

        // Keep the order of visible targets and check each active target only once.
        candidates.AddRange(EnemyLockOnTarget.ActiveTargets);
        for (int i = cycle.Count - 1; i >= 0; i--)
        {
            if (!candidates.Remove(cycle[i]) || !CanAcquire(cycle[i]))
                cycle.RemoveAt(i);
        }

        int retained = cycle.Count;
        foreach (var candidate in candidates)
        {
            if (CanAcquire(candidate))
                cycle.Add(candidate);
        }
        if (cycle.Count - retained > 1)
            cycle.Sort(retained, cycle.Count - retained, distanceOrder);
    }

    private int CompareDistance(EnemyLockOnTarget a, EnemyLockOnTarget b)
    {
        Vector3 eye = viewCamera.transform.position;
        int order = (a.AimPosition - eye).sqrMagnitude.CompareTo((b.AimPosition - eye).sqrMagnitude);
        return order != 0 ? order : a.GetInstanceID().CompareTo(b.GetInstanceID());
    }

    private bool CanAcquire(EnemyLockOnTarget candidate)
    {
        return (candidate.AimPosition - transform.position).sqrMagnitude <= acquisitionDistance * acquisitionDistance
            && IsVisible(candidate);
    }

    private bool IsVisible(EnemyLockOnTarget candidate)
    {
        Vector3 aim = candidate.AimPosition;
        Vector3 viewport = viewCamera.WorldToViewportPoint(aim);
        Rect bounds = AcquisitionViewport;
        if (viewport.z <= viewCamera.nearClipPlane || viewport.z > viewCamera.farClipPlane
            || viewport.x < bounds.xMin || viewport.x > bounds.xMax
            || viewport.y < bounds.yMin || viewport.y > bounds.yMax)
            return false;

        if (Physics.Linecast(PlayerCenter, aim, out RaycastHit hit, obstructionMask,
                QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(candidate.transform))
            return false;

        return !Physics.Linecast(viewCamera.transform.position, aim, out hit, obstructionMask,
                   QueryTriggerInteraction.Ignore)
            || hit.transform.IsChildOf(candidate.transform) || hit.transform.IsChildOf(transform);
    }

#if UNITY_EDITOR
    [Tooltip("에디터 플레이 모드에서 F3으로 전환")]
    [SerializeField] private bool showRangeDebug;
    private GUIStyle debugLabel;

    private void OnValidate() => releaseDistance = Mathf.Max(acquisitionDistance, releaseDistance);

    private void DrawRangeDebug()
    {
        Rect bounds = AcquisitionViewport;
        Vector3 min = viewCamera.ViewportToScreenPoint(bounds.min);
        Vector3 max = viewCamera.ViewportToScreenPoint(bounds.max);
        Rect area = Rect.MinMaxRect(min.x, Screen.height - max.y, max.x, Screen.height - min.y);
        Color previous = GUI.color;
        Color cyan = new Color(0.25f, 0.9f, 1f);
        GUI.color = cyan;
        GUI.DrawTexture(new Rect(area.x, area.y, area.width, 2), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(area.x, area.yMax - 2, area.width, 2), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(area.x, area.y, 2, area.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(area.xMax - 2, area.y, 2, area.height), Texture2D.whiteTexture);

        debugLabel ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        void Label(Rect rect, string text, Color color)
        {
            GUI.color = new Color(0.03f, 0.05f, 0.08f, 0.9f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = color;
            GUI.Label(rect, text, debugLabel);
        }

        string legend = $"F3   LIST {cycle.Count}   RANGE {acquisitionDistance:0.#}m   RELEASE {releaseDistance:0.#}m";
        float width = debugLabel.CalcSize(new GUIContent(legend)).x + 20;
        Label(new Rect(12, Screen.height - 36, width, 24), legend, cyan);
        foreach (var enemy in EnemyLockOnTarget.ActiveTargets)
        {
            Vector3 aim = enemy.AimPosition;
            Vector3 point = viewCamera.WorldToScreenPoint(aim);
            if (point.z <= viewCamera.nearClipPlane || !viewCamera.pixelRect.Contains(point))
                continue;

            float distance = Vector3.Distance(transform.position, aim);
            bool listed = cycle.Contains(enemy);
            string status = listed ? "IN" : "OUT";
            Color color = listed ? new Color(0.35f, 1f, 0.6f) : new Color(1f, 0.45f, 0.4f);
            GUI.color = color;
            GUI.DrawTexture(new Rect(point.x - 3, Screen.height - point.y - 3, 6, 6), Texture2D.whiteTexture);
            float x = Mathf.Clamp(point.x - 48, 0, Screen.width - 96);
            float y = Mathf.Clamp(Screen.height - point.y + 12, 0, Screen.height - 22);
            Label(new Rect(x, y, 96, 22), $"{status}  {distance:0.0}m", color);
        }
        GUI.color = previous;
    }
#endif

    private static Texture2D CreateMarker()
    {
        const int size = 64;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            name = "Lock-On Marker",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear,
            hideFlags = HideFlags.HideAndDontSave
        };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            Vector2 p = new Vector2(x + 0.5f, y + 0.5f) * (2f / size) - Vector2.one;
            float radius = p.magnitude;
            float core = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.16f, 0.28f, radius));
            float glow = Mathf.Exp(-5.5f * radius * radius);
            Color halo = new Color(0.62f, 0.72f, 1f, 0.78f * glow);
            pixels[y * size + x] = Color.Lerp(halo, Color.white, core);
        }
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return texture;
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || viewCamera == null || Time.timeScale == 0f)
            return;
#if UNITY_EDITOR
        if (showRangeDebug)
            DrawRangeDebug();
#endif
        EnemyLockOnTarget target = CurrentTarget;
        if (target == null)
            return;

        Vector3 point = viewCamera.WorldToScreenPoint(target.AimPosition);
        if (point.z <= viewCamera.nearClipPlane || !viewCamera.pixelRect.Contains(new Vector2(point.x, point.y)))
            return;

        if (marker == null)
            marker = CreateMarker();
        float radius = Mathf.Max(8f, Mathf.Round(Screen.height / 58f));
        float x = Mathf.Round(point.x);
        float y = Mathf.Round(Screen.height - point.y);
        GUI.DrawTexture(new Rect(x - radius, y - radius, radius * 2f, radius * 2f), marker);
    }
}

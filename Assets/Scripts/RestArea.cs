using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class RestArea : MonoBehaviour
{
    private static readonly List<RestArea> ActiveAreas = new List<RestArea>();

    [SerializeField, Min(0.1f)] private float interactionRadius = 2.5f;
    [SerializeField] private Transform standingPoint;
    [SerializeField] private Transform cameraView;
    [SerializeField] private Transform flames;
    [SerializeField] private Light firelight;

    private float ignition;
    private float brightness;
    internal Transform StandingPoint => standingPoint;
    internal Transform CameraView => cameraView;
    internal bool Lit => flames.gameObject.activeSelf;

    private void OnEnable() => ActiveAreas.Add(this);
    private void OnDisable() => ActiveAreas.Remove(this);

    // The prompt and interaction share one proximity check without a scene search per frame.
    internal static RestArea Nearest(Vector3 position)
    {
        RestArea closest = null;
        float best = float.PositiveInfinity;
        foreach (var area in ActiveAreas)
        {
            float distance = (area.transform.position - position).sqrMagnitude;
            if (distance <= area.interactionRadius * area.interactionRadius && distance < best)
            {
                best = distance;
                closest = area;
            }
        }
        return closest;
    }

    private void Awake()
    {
        brightness = firelight.intensity;
        flames.gameObject.SetActive(false);
    }

    internal void Ignite()
    {
        flames.localScale = Vector3.one * 0.08f;
        firelight.intensity = 0f;
        flames.gameObject.SetActive(true);
    }

    private void Update()
    {
        if (!Lit)
            return;

        ignition = Mathf.MoveTowards(ignition, 1f, Time.deltaTime / 0.85f);
        float strength = Mathf.SmoothStep(0f, 1f, ignition);
        if (flames.localScale.x < 1f)
            flames.localScale = Vector3.one * Mathf.Lerp(0.08f, 1f, strength);
        firelight.intensity = brightness * strength * (0.8f + 0.4f * Mathf.PerlinNoise(Time.time * 7f, 1f));
    }
}

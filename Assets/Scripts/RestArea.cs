using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class RestArea : MonoBehaviour
{
    private static readonly List<RestArea> ActiveAreas = new List<RestArea>();
    private const string LastRestKey = "LastRestArea";

    [SerializeField] private string checkpointId;
    [SerializeField, Min(0.1f)] private float interactionRadius = 2.5f;
    [SerializeField] private Transform standingPoint;
    [SerializeField] private Transform cameraView;
    [SerializeField] private Transform titleView;
    [SerializeField] private Transform flames;
    [SerializeField] private Light firelight;
    [SerializeField] private AudioSource fireAudio;
    [SerializeField] private AudioClip ignitionClip;
    [SerializeField, Range(0f, 1f)] private float fireVolume = 0.42f;

    private float ignition;
    private float brightness;
    private Camera view;
    internal Transform StandingPoint => standingPoint;
    internal Transform CameraView => cameraView;
    internal Transform TitleView => titleView != null ? titleView : cameraView;
    internal bool Lit { get; private set; }

    private void OnEnable() => ActiveAreas.Add(this);
    private void OnDisable()
    {
        ActiveAreas.Remove(this);
        if (fireAudio != null)
            fireAudio.Stop();
    }

    internal static RestArea StartingArea(Vector3 spawn)
    {
        string saved = PlayerPrefs.GetString(LastRestKey);
        RestArea closest = null;
        float best = float.PositiveInfinity;
        foreach (var area in ActiveAreas)
        {
            if (!string.IsNullOrEmpty(saved) && area.checkpointId == saved)
                return area;

            float distance = (area.transform.position - spawn).sqrMagnitude;
            if (distance < best)
            {
                closest = area;
                best = distance;
            }
        }
        return closest;
    }

    internal void SaveCheckpoint()
    {
        if (string.IsNullOrEmpty(checkpointId) || PlayerPrefs.GetString(LastRestKey) == checkpointId)
            return;

        PlayerPrefs.SetString(LastRestKey, checkpointId);
        PlayerPrefs.Save();
    }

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
        view = Camera.main;
        brightness = firelight.intensity;
        flames.gameObject.SetActive(false);
    }

    internal void Ignite(bool instant = false)
    {
        if (Lit)
            return;

        Lit = true;
        ignition = instant ? 1f : 0f;
        flames.localScale = Vector3.one * (instant ? 1f : 0.08f);
        firelight.intensity = instant ? brightness : 0f;
        flames.gameObject.SetActive(true);
        if (!instant && fireAudio != null && ignitionClip != null)
        {
            CombatAudio.UpdateLoop(fireAudio, fireVolume);
            if (fireAudio.isPlaying)
                fireAudio.PlayOneShot(ignitionClip, 0.88f);
        }
    }

    private void Update()
    {
        if (!Lit)
            return;

        // The flame object also owns the audio source. Wake it before updating the loop.
        bool visible = !view || (transform.position - view.transform.position).sqrMagnitude < 110f * 110f;
        if (flames.gameObject.activeSelf != visible)
            flames.gameObject.SetActive(visible);
        if (!visible)
            return;

        if (fireAudio != null && fireAudio.isActiveAndEnabled)
            CombatAudio.UpdateLoop(fireAudio, fireVolume);

        ignition = Mathf.MoveTowards(ignition, 1f, Time.deltaTime / 0.85f);
        float strength = Mathf.SmoothStep(0f, 1f, ignition);
        if (flames.localScale.x < 1f)
            flames.localScale = Vector3.one * Mathf.Lerp(0.08f, 1f, strength);
        firelight.intensity = brightness * strength * (0.8f + 0.4f * Mathf.PerlinNoise(Time.time * 7f, 1f));
    }
}

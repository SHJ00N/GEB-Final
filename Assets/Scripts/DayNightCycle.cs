using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
public sealed class DayNightCycle : MonoBehaviour
{
    [Header("Clock")]
    [SerializeField, Min(0.1f)] private float minutesPerDay = 12f;
    [SerializeField, Range(0f, 24f)] private float startingHour = 12f;
    [SerializeField] private bool startPaused;

    [Header("Lighting")]
    [SerializeField] private Light sun;
    [SerializeField] private Material skyboxTemplate;
    [SerializeField] private Light[] torchLights = System.Array.Empty<Light>();
    [SerializeField] private ParticleSystem[] torchEffects = System.Array.Empty<ParticleSystem>();

    [Header("Play Mode Test Controls")]
    [SerializeField] private bool enableTestControls = true;

    private static readonly int Exposure = Shader.PropertyToID("_Exposure");
    private static readonly int Tint = Shader.PropertyToID("_Tint");
    private static readonly Color NightSkyTint = new Color(0.41f, 0.50f, 0.66f);
    private static readonly Color DawnSkyTint = new Color(0.68f, 0.56f, 0.51f);
    private static readonly Color SunsetSkyTint = new Color(0.81f, 0.55f, 0.43f);
    private static readonly Color NightAmbientSky = new Color(0.196f, 0.239f, 0.345f);
    private static readonly Color NightAmbientEquator = new Color(0.145f, 0.181f, 0.258f);
    private static readonly Color NightAmbientGround = new Color(0.104f, 0.124f, 0.175f);

    private Material skybox;
    private Material originalSkybox;
    private Light originalSun;
    private AmbientMode originalAmbientMode;
    private Color originalAmbientSky;
    private Color originalAmbientEquator;
    private Color originalAmbientGround;
    private float originalReflectionIntensity;
    private Quaternion daytimeSunRotation;
    private float daytimeSunIntensity;
    private float daytimeSunTemperature;
    private bool originalUseTemperature;
    private Color[] daytimeAmbient;
    private float daySkyExposure;
    private Color daySkyTint;
    private bool[] originalTorchEnabled;
    private float[] originalTorchIntensity;
    private bool[] originalPlayOnAwake;
    private bool[] originallyPlaying;
    private bool? flamesOn;
    private float torchAmount;
    private float nextTorchCheck;
    private Camera view;
    private bool showTestOverlay;

    public float Hour { get; private set; }
    public bool IsPaused { get; private set; }

    private void OnEnable()
    {
        if (!sun || !skyboxTemplate || !skyboxTemplate.HasProperty(Exposure) || !skyboxTemplate.HasProperty(Tint))
        {
            Debug.LogError("DayNightCycle needs the scene sun and a skybox with Exposure and Tint.", this);
            enabled = false;
            return;
        }

        originalSkybox = RenderSettings.skybox;
        originalSun = RenderSettings.sun;
        originalAmbientMode = RenderSettings.ambientMode;
        originalAmbientSky = RenderSettings.ambientSkyColor;
        originalAmbientEquator = RenderSettings.ambientEquatorColor;
        originalAmbientGround = RenderSettings.ambientGroundColor;
        originalReflectionIntensity = RenderSettings.reflectionIntensity;
        daytimeSunRotation = sun.transform.rotation;
        daytimeSunIntensity = sun.intensity;
        daytimeSunTemperature = sun.colorTemperature;
        originalUseTemperature = sun.useColorTemperature;

        daytimeAmbient = new Color[3];
        RenderSettings.ambientProbe.Evaluate(new[] { Vector3.up, Vector3.right, Vector3.down }, daytimeAmbient);
        if (daytimeAmbient[0].maxColorComponent < 0.025f)
        {
            daytimeAmbient[0] = originalAmbientSky;
            daytimeAmbient[1] = originalAmbientEquator;
            daytimeAmbient[2] = originalAmbientGround;
        }
        else if (QualitySettings.activeColorSpace == ColorSpace.Linear)
        {
            for (int i = 0; i < daytimeAmbient.Length; i++) daytimeAmbient[i] = daytimeAmbient[i].gamma;
        }

        skybox = new Material(skyboxTemplate);
        daySkyExposure = skybox.GetFloat(Exposure);
        daySkyTint = skybox.GetColor(Tint);
        RenderSettings.skybox = skybox;
        RenderSettings.sun = sun;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        sun.useColorTemperature = true;

        CaptureTorchState();
        view = Camera.main;
        flamesOn = null;
        Hour = Mathf.Repeat(startingHour, 24f);
        IsPaused = startPaused;
        showTestOverlay = false;
        ApplyLighting();
    }

    private void Update()
    {
        if (enableTestControls) ReadTestKeys();
        if (IsPaused)
        {
            SetTorchLighting(torchAmount);
            return;
        }

        Hour = Mathf.Repeat(Hour + Time.deltaTime * 24f / (60f * Mathf.Max(minutesPerDay, 0.1f)), 24f);
        ApplyLighting();
    }

    public void PreviewHour(float hour)
    {
        Hour = Mathf.Repeat(hour, 24f);
        IsPaused = true;
        if (skybox) ApplyLighting();
    }

    private void ApplyLighting()
    {
        float elevation = Mathf.Sin((Hour - 6f) * Mathf.PI / 12f);
        float daylight = Blend(-0.23f, 0.8f, elevation);
        float directLight = Blend(-0.18f, 0.71f, elevation);
        float twilight = Blend(-0.26f, -0.03f, elevation) * (1f - Blend(0.04f, 0.53f, elevation));
        float ambientDaylight = Blend(-0.29f, 0.75f, elevation);
        Vector3 noon = daytimeSunRotation.eulerAngles;
        float noonPitch = Mathf.DeltaAngle(0f, noon.x);
        sun.transform.rotation = Quaternion.Euler(noonPitch * elevation, noon.y + (Hour - 12f) * 15f, noon.z);
        sun.intensity = daytimeSunIntensity * directLight;
        sun.colorTemperature = Mathf.Lerp(2700f, daytimeSunTemperature, Blend(-0.07f, 0.65f, elevation));

        Color horizonTint = Hour < 12f ? DawnSkyTint : SunsetSkyTint;
        skybox.SetFloat(Exposure, daySkyExposure * Mathf.Lerp(0.085f, 1f, daylight) + 0.37f * twilight);
        skybox.SetColor(Tint, Color.Lerp(Color.Lerp(NightSkyTint, daySkyTint, daylight), horizonTint, twilight * 0.83f));
        RenderSettings.ambientSkyColor = Color.Lerp(Color.Lerp(NightAmbientSky, daytimeAmbient[0], ambientDaylight), horizonTint, twilight * 0.14f);
        RenderSettings.ambientEquatorColor = Color.Lerp(Color.Lerp(NightAmbientEquator, daytimeAmbient[1], ambientDaylight), horizonTint, twilight * 0.20f);
        RenderSettings.ambientGroundColor = Color.Lerp(NightAmbientGround, daytimeAmbient[2], ambientDaylight);
        RenderSettings.reflectionIntensity = originalReflectionIntensity * Mathf.Lerp(0.18f, 1f, daylight);

        SetTorchLighting(1f - Blend(-0.28f, -0.015f, elevation));
    }

    private static float Blend(float from, float to, float value)
    {
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));
    }

    private void CaptureTorchState()
    {
        originalTorchEnabled = new bool[torchLights.Length];
        originalTorchIntensity = new float[torchLights.Length];
        for (int i = 0; i < torchLights.Length; i++)
        {
            Light light = torchLights[i];
            if (!light) continue;
            originalTorchEnabled[i] = light.enabled;
            originalTorchIntensity[i] = light.intensity;
        }

        originalPlayOnAwake = new bool[torchEffects.Length];
        originallyPlaying = new bool[torchEffects.Length];
        for (int i = 0; i < torchEffects.Length; i++)
        {
            ParticleSystem effect = torchEffects[i];
            if (!effect) continue;
            var main = effect.main;
            originalPlayOnAwake[i] = main.playOnAwake;
            originallyPlaying[i] = effect.isPlaying;
            main.playOnAwake = false;
        }
    }

    private void SetTorchLighting(float amount)
    {
        torchAmount = amount;
        bool lit = amount > 0.025f;
        if (flamesOn == lit && (!lit || Time.time < nextTorchCheck))
            return;

        nextTorchCheck = Time.time + 0.2f;
        bool firstCheck = !flamesOn.HasValue;
        flamesOn = lit;
        Vector3 eye = view ? view.transform.position : default;
        for (int i = 0; i < torchLights.Length; i++)
        {
            Light light = torchLights[i];
            if (!light) continue;
            float distance = view ? Vector3.Distance(light.transform.position, eye) : 0f;
            bool visible = lit && distance < 95f;
            if (light.enabled != visible) light.enabled = visible;
            if (visible)
                light.intensity = originalTorchIntensity[i] * amount * Mathf.InverseLerp(95f, 70f, distance);
        }

        foreach (ParticleSystem effect in torchEffects)
        {
            if (!effect || !effect.gameObject.activeInHierarchy) continue;
            bool visible = lit && (!view || (effect.transform.position - eye).sqrMagnitude < 100f * 100f);
            if (!firstCheck && visible == effect.isPlaying) continue;
            if (visible) effect.Play(false);
            else effect.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    private void ReadTestKeys()
    {
        if (Input.GetButtonDown("Day Night Overlay")) showTestOverlay = !showTestOverlay;
        if (Input.GetButtonDown("Day Night Dawn")) PreviewHour(6f);
        if (Input.GetButtonDown("Day Night Noon")) PreviewHour(12f);
        if (Input.GetButtonDown("Day Night Dusk")) PreviewHour(18f);
        if (Input.GetButtonDown("Day Night Midnight")) PreviewHour(0f);
        if (Input.GetButtonDown("Day Night Pause")) IsPaused = !IsPaused;
    }

    private void OnGUI()
    {
        if (!showTestOverlay) return;
        int minutes = Mathf.FloorToInt(Hour * 60f);
        GUI.Box(new Rect(12f, 12f, 438f, 55f), GUIContent.none);
        GUI.Label(new Rect(22f, 17f, 415f, 20f), $"{minutes / 60:00}:{minutes % 60:00}  {(IsPaused ? "Paused" : "Running")}");
        GUI.Label(new Rect(22f, 38f, 415f, 22f), "F6 Dawn   F7 Noon   F8 Dusk   F9 Midnight   F10 Run/Pause   F5 Hide");
    }

    private void OnDisable()
    {
        if (!skybox) return;
        if (RenderSettings.skybox == skybox)
        {
            RenderSettings.skybox = originalSkybox;
            RenderSettings.sun = originalSun;
            RenderSettings.ambientMode = originalAmbientMode;
            RenderSettings.ambientSkyColor = originalAmbientSky;
            RenderSettings.ambientEquatorColor = originalAmbientEquator;
            RenderSettings.ambientGroundColor = originalAmbientGround;
            RenderSettings.reflectionIntensity = originalReflectionIntensity;
        }
        if (sun)
        {
            sun.transform.rotation = daytimeSunRotation;
            sun.intensity = daytimeSunIntensity;
            sun.colorTemperature = daytimeSunTemperature;
            sun.useColorTemperature = originalUseTemperature;
        }
        for (int i = 0; i < torchLights.Length; i++)
        {
            Light light = torchLights[i];
            if (!light) continue;
            light.enabled = originalTorchEnabled[i];
            light.intensity = originalTorchIntensity[i];
        }
        for (int i = 0; i < torchEffects.Length; i++)
        {
            ParticleSystem effect = torchEffects[i];
            if (!effect) continue;
            var main = effect.main;
            main.playOnAwake = originalPlayOnAwake[i];
            if (!effect.gameObject.activeInHierarchy) continue;
            if (originallyPlaying[i] || originalPlayOnAwake[i]) effect.Play(false);
            else effect.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        Destroy(skybox);
        skybox = null;
    }
}

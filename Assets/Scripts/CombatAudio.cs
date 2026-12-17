using System.Collections.Generic;
using UnityEngine;

internal enum Sound
{
    Boot, Jump, Land, Roll, Slash, Heavy, Guard, Block, Wound, Death,
    SkeletonStep, SkeletonSwing, SkeletonHit, SkeletonDeath,
    DinoStep, DinoStomp, DinoHit, DinoDeath
}

// One bank on the listening camera. World voices stay where the impact happened,
// even if an enemy dies, is pooled or moves away.
[DisallowMultipleComponent, RequireComponent(typeof(AudioListener))]
public sealed class CombatAudio : MonoBehaviour
{
    [System.Serializable]
    private sealed class Cue
    {
        public Sound sound;
        public AudioClip[] clips;
        [Range(0f, 1f)] public float volume = 1f;
        [System.NonSerialized] public int last = -1;
        [System.NonSerialized] public float lastStrike = float.NegativeInfinity;
        [System.NonSerialized] public int simultaneous;
    }

    [SerializeField, Range(0f, 1f)] private float effectsVolume = 0.8f;
    [SerializeField] private Cue[] cues;

    private static CombatAudio listener;
    private readonly Dictionary<Sound, Cue> bank = new();
    private readonly System.Random random = new();
    private readonly AudioSource[] voices = new AudioSource[16];
    private Transform voiceRoot;

    private void Awake()
    {
        foreach (var cue in cues)
        {
            bank.Add(cue.sound, cue);
            foreach (var clip in cue.clips)
                if (clip.loadState == AudioDataLoadState.Unloaded)
                    clip.LoadAudioData();
        }

        voiceRoot = new GameObject("Combat Sounds").transform;
        for (int i = 0; i < voices.Length; i++)
        {
            var source = new GameObject("Voice").AddComponent<AudioSource>();
            source.transform.SetParent(voiceRoot, false);
            source.playOnAwake = false;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 6f;
            source.gameObject.AddComponent<AudioLowPassFilter>().enabled = false;
            voices[i] = source;
        }
    }

    private void OnEnable() => listener = this;

    private void OnDisable()
    {
        if (listener == this)
            listener = null;
        if (voiceRoot != null)
            foreach (var source in voices)
                source.Stop();
    }

    private void OnDestroy()
    {
        if (voiceRoot != null)
            Destroy(voiceRoot.gameObject);
    }

    internal static void Play(Sound sound, Vector3? position = null, float gain = 1f)
    {
        if (listener != null && listener.effectsVolume > 0f)
            listener.Emit(sound, position, gain);
    }

    // Dedicated world loops stay out of the combat voice pool. Unity applies the
    // source's distance rolloff. Stop playback altogether beyond its silent edge.
    internal static void UpdateLoop(AudioSource source, float gain)
    {
        if (listener == null || listener.effectsVolume <= 0f ||
            (source.transform.position - listener.transform.position).sqrMagnitude >=
                source.maxDistance * source.maxDistance)
        {
            if (source.isPlaying)
                source.Stop();
            return;
        }

        source.volume = listener.effectsVolume * gain;
        if (!source.isPlaying)
            source.Play();
    }

    private void Emit(Sound sound, Vector3? position, float gain)
    {
        bool step = sound is Sound.SkeletonStep or Sound.DinoStep;
        float range = step ? 16f : 32f;
        float distance = position.HasValue ? Vector3.Distance(position.Value, transform.position) : 0f;
        if (distance >= range)
            return;
        if (!bank.TryGetValue(sound, out Cue cue) || cue.clips.Length == 0)
            return;

        // A single sweep can hit a whole formation on the same frame.
        if (position.HasValue)
        {
            if (Time.time - cue.lastStrike > 0.045f)
            {
                cue.lastStrike = Time.time;
                cue.simultaneous = 0;
            }
            gain /= 1 + cue.simultaneous++;
        }

        // A crowd of patrolling enemies must not drown out the player's actions.
        int priority = step ? 200 : position.HasValue ? 100 : 40;
        AudioSource voice = null;
        foreach (var source in voices)
        {
            if (!source.isPlaying)
            {
                voice = source;
                break;
            }
            if (source.priority > priority && (voice == null || source.priority > voice.priority))
                voice = source;
        }
        if (voice == null)
            return;

        int index = random.Next(cue.clips.Length);
        if (index == cue.last && cue.clips.Length > 1)
            index = (index + random.Next(1, cue.clips.Length)) % cue.clips.Length;
        cue.last = index;
        voice.Stop();
        voice.priority = priority;
        voice.transform.position = position ?? transform.position;
        voice.spatialBlend = position.HasValue ? 1f : 0f;
        voice.maxDistance = range;
        // Distant footsteps lose their sharp transients before they fall silent.
        var filter = voice.GetComponent<AudioLowPassFilter>();
        filter.enabled = distance > voice.minDistance;
        if (filter.enabled)
        {
            float depth = Mathf.InverseLerp(voice.minDistance, range, distance);
            filter.cutoffFrequency = 15000f * Mathf.Pow(0.1f, depth);
        }
        float variation = sound is Sound.Wound or Sound.Death ? 0.025f : 0.055f;
        voice.pitch = 1f + ((float)random.NextDouble() * 2f - 1f) * variation;
        voice.volume = effectsVolume * cue.volume * gain;
        voice.clip = cue.clips[index];
        voice.Play();
    }
}

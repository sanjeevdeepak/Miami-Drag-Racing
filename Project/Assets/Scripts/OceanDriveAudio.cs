using System.Collections.Generic;
using UnityEngine;

public sealed class OceanDriveAudio : MonoBehaviour
{
    [SerializeField] private DragRace race;
    [SerializeField] private Transform startLine;
    [SerializeField] private Transform raceListener;
    [SerializeField] private AudioClip coastWind;
    [SerializeField] private AudioClip surf;
    [SerializeField] private AudioClip palms;
    [SerializeField] private AudioClip traffic;
    [SerializeField] private AudioClip hotel;
    [SerializeField] private AudioClip countdown;
    [SerializeField] private AudioClip go;
    [SerializeField] private AudioClip finish;
    [SerializeField] private AudioClip nitrousReady;
    [SerializeField] private Vector2 tunnelSection;
    [SerializeField] private AudioClip soundtrack;
    [SerializeField, Range(0f, 1f)] private float musicVolume = 0.5f;
    [SerializeField, Min(0f)] private float musicStartSeconds = 18f;
    [SerializeField, Min(0f)] private float musicFadeInSeconds = 2f;

    private readonly List<(AudioSource source, float outdoorVolume)> ambience = new();
    private Transform soundscape;
    private AudioSource raceCues, finishCue, readyCue, music, loopMusic;
    private RaceMusicTone musicTone, loopTone;
    private const float MusicLoopBlendSeconds = 0.12f;
    private double nextMusicStart;
    private int previousBeat;
    private bool announcedFinish, announcedNitrous, musicStarted;

    private void Awake()
    {
        soundscape = new GameObject("Ocean Drive soundscape").transform;
        soundscape.SetParent(transform, false);
        raceCues = Source("Countdown audio", startLine.position, 0f, 15);
        finishCue = Source("Finish audio", startLine.position, 0f, 20);
        readyCue = Source("Nitrous ready audio", startLine.position, 0f, 46);
        if (soundtrack)
        {
            music = Source("Race music", startLine.position, 0f, 80);
            music.clip = soundtrack;
            loopMusic = Source("Race music loop overlap", startLine.position, 0f, 80);
            loopMusic.clip = soundtrack;
            // Alternate scheduled sources so the file boundary has a short, continuous overlap.
            musicTone = music.gameObject.AddComponent<RaceMusicTone>();
            loopTone = loopMusic.gameObject.AddComponent<RaceMusicTone>();
        }
        AddBed("Coastal wind", coastWind, 0.15f, -0.10f);
        AddBed("Shore break", surf, 0.09f, 0.36f);

        // Warm storefronts and parking are on the hotel side. The beach park opens up on the right.
        foreach (float distance in new[] { 5f, 62f, 116f, 175f, 271f, 353f, 447f, 536f, 615f, 700f, 774f })
            AddStreetSound("Hotel voices", hotel, distance, -13f, 0.22f, 36f, 128);
        foreach (float distance in new[] { 17f, 78f, 142f, 205f, 265f, 327f, 390f, 455f, 520f, 591f, 656f, 721f, 790f, 871f })
            AddStreetSound("Palm fronds", palms, distance, 10f, 0.18f, 42f, 143);
        foreach (float distance in new[] { 39f, 160f, 286f, 480f, 683f, 851f })
            AddStreetSound("Distant traffic", traffic, distance, -25f, 0.20f, 86f, 150);

        AddReflection("Starting awning", 0f, -4f, 7f, 24f, 0.49f, 0.019f, -1080);
        foreach (float distance in new[] { 61f, 110f, 295f, 376f, 510f, 607f, 716f, 785f })
            AddReflection("Building reflections", distance, -5f, 7f, 33f, 0.81f, 0.046f, -1350);
        float tunnelLength = tunnelSection.y - tunnelSection.x;
        if (tunnelLength > 60f)
        {
            int sections = Mathf.CeilToInt(tunnelLength / 34f);
            float spacing = tunnelLength / sections;
            for (int i = 0; i < sections; i++)
                AddReflection("Tunnel reflections", tunnelSection.x + (i + 0.5f) * spacing,
                    0f, spacing * 0.61f, spacing * 0.87f, 2.33f, 0.049f, -530, true);
        }
    }

    private void OnEnable()
    {
        previousBeat = -1;
        announcedFinish = announcedNitrous = musicStarted = false;
        for (int i = 0; i < ambience.Count; i++)
        {
            AudioSource source = ambience[i].source;
            source.timeSamples = Mathf.FloorToInt(source.clip.samples * Mathf.Repeat(i * 0.381966f, 1f));
            source.Play();
        }
    }

    private void OnDisable()
    {
        foreach (var bed in ambience)
            bed.source.Stop();
        raceCues.Stop();
        finishCue.Stop();
        readyCue.Stop();
        if (music)
        {
            music.Stop();
            loopMusic.Stop();
        }
    }

    private void Update()
    {
        if (music && !RaceTitleScreen.IsVisible)
        {
            if (!musicStarted)
                StartMusic();
            UpdateMusic();
        }

        if (raceListener)
        {
            float outdoor = Mathf.Lerp(1f, 0.08f, TunnelAmount(raceListener.position));
            foreach (var bed in ambience)
                bed.source.volume = bed.outdoorVolume * outdoor;
        }

        int beat = race.CountdownBeat;
        if (beat != previousBeat && beat >= 0)
        {
            raceCues.pitch = beat == 0 ? 1f : Mathf.Pow(2f, (3 - beat) / 6f);
            raceCues.PlayOneShot(beat == 0 ? go : countdown, beat == 0 ? 0.52f : 0.40f);
        }
        previousBeat = beat;

        if (!announcedNitrous && race.NitrousAvailable)
        {
            announcedNitrous = true;
            readyCue.PlayOneShot(nitrousReady, 0.19f);
        }
        if (!announcedFinish && race.ResultReady)
        {
            announcedFinish = true;
            finishCue.PlayOneShot(finish, 0.36f);
        }
    }

    private int MusicStartSample => Mathf.Clamp(Mathf.RoundToInt(musicStartSeconds * soundtrack.frequency),
        0, Mathf.Max(0, soundtrack.samples - 1));
    private double MusicDuration => (double)(soundtrack.samples - MusicStartSample) / soundtrack.frequency;
    private double MusicLoopInterval => MusicDuration - MusicLoopBlendSeconds;

    private void StartMusic()
    {
        musicStarted = true;
        music.timeSamples = loopMusic.timeSamples = MusicStartSample;
        music.volume = loopMusic.volume = musicVolume;
        bool staging = race && race.IsStaging;
        musicTone.Configure(AudioSettings.outputSampleRate, staging);
        loopTone.Configure(AudioSettings.outputSampleRate, staging);
        double start = AudioSettings.dspTime;
        musicTone.ScheduleLoop(start, start + MusicDuration, MusicLoopBlendSeconds, false, musicFadeInSeconds);
        music.PlayScheduled(start);
        nextMusicStart = start + MusicLoopInterval;
        loopTone.ScheduleLoop(nextMusicStart, nextMusicStart + MusicDuration, MusicLoopBlendSeconds, true);
        loopMusic.PlayScheduled(nextMusicStart);
    }

    private void UpdateMusic()
    {
        double now = AudioSettings.dspTime;
        if (now >= nextMusicStart + MusicLoopBlendSeconds)
        {
            (music, loopMusic) = (loopMusic, music);
            (musicTone, loopTone) = (loopTone, musicTone);
            loopMusic.Stop();
            loopMusic.timeSamples = MusicStartSample;
            nextMusicStart += MusicLoopInterval;
            loopTone.ScheduleLoop(nextMusicStart, nextMusicStart + MusicDuration, MusicLoopBlendSeconds, true);
            loopMusic.PlayScheduled(nextMusicStart);
        }

        // The audio callback applies the overlap per sample, independent of rendering frames.
        music.volume = loopMusic.volume = musicVolume;
        float tunnel = raceListener ? TunnelAmount(raceListener.position) : 0f;
        bool staging = race && race.IsStaging;
        musicTone.SetTargets(staging, tunnel);
        loopTone.SetTargets(staging, tunnel);
    }

    internal float TunnelAmount(Vector3 position)
    {
        if (!startLine || tunnelSection.y <= tunnelSection.x)
            return 0f;

        float distance = Vector3.Dot(position - startLine.position, startLine.forward);
        float entry = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(tunnelSection.x - 8f, tunnelSection.x + 18f, distance));
        float exit = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(tunnelSection.y - 17f, tunnelSection.y + 9f, distance));
        return entry * (1f - exit);
    }

    private Vector3 Position(float distance, float lateral, float elevation) =>
        startLine.position + startLine.forward * distance + startLine.right * lateral + Vector3.up * elevation;

    private AudioSource Source(string soundName, Vector3 position, float spatialBlend, int priority)
    {
        var emitter = new GameObject(soundName);
        emitter.transform.SetParent(soundscape, false);
        emitter.transform.position = position;
        var source = emitter.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = spatialBlend;
        source.dopplerLevel = 0f;
        source.priority = priority;
        source.reverbZoneMix = 0f;
        return source;
    }

    private void AddBed(string soundName, AudioClip clip, float volume, float pan)
    {
        if (!clip)
            return;
        AudioSource source = Source(soundName, startLine.position, 0f, 116);
        source.panStereo = pan;
        AddLoop(source, clip, volume);
    }

    private void AddStreetSound(string soundName, AudioClip clip, float distance, float lateral, float volume, float range, int priority)
    {
        if (!clip)
            return;
        AudioSource source = Source(soundName, Position(distance, lateral, 1.8f), 1f, priority);
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = range * 0.25f;
        source.maxDistance = range;
        source.pitch = 0.94f + Mathf.Repeat(distance * 0.037f, 1f) * 0.12f;
        AddLoop(source, clip, volume);
    }

    private void AddLoop(AudioSource source, AudioClip clip, float volume)
    {
        source.clip = clip;
        source.volume = volume;
        source.loop = true;
        ambience.Add((source, volume));
    }

    private void AddReflection(string zoneName, float distance, float lateral, float inner, float outer,
        float decay, float echoDelay, int earlyReflections, bool concrete = false)
    {
        var emitter = new GameObject(zoneName);
        emitter.transform.SetParent(soundscape, false);
        emitter.transform.position = Position(distance, lateral, 2f);
        var zone = emitter.AddComponent<AudioReverbZone>();
        zone.minDistance = inner;
        zone.maxDistance = outer;
        zone.reverbPreset = AudioReverbPreset.User;
        zone.room = concrete ? -545 : -1180;
        zone.roomHF = concrete ? -1380 : -1750;
        zone.roomLF = -750;
        zone.decayTime = decay;
        zone.decayHFRatio = 0.55f;
        zone.reflections = earlyReflections;
        zone.reflectionsDelay = echoDelay;
        zone.reverb = concrete ? -635 : -1850;
        zone.reverbDelay = concrete ? 0.035f : 0.012f;
        zone.HFReference = 5200f;
        zone.LFReference = 250f;
        zone.diffusion = concrete ? 87f : 78f;
        zone.density = concrete ? 91f : 72f;
    }
}

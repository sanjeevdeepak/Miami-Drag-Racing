using System;
using UnityEngine;

[RequireComponent(typeof(CarController))]
public sealed class RaceCarAudio : MonoBehaviour
{
    [Serializable]
    private struct EngineLayer
    {
        [Min(1f)] public float rpm;
        public AudioClip load;
        public AudioClip coast;
    }

    [SerializeField] private DragRace race;
    [SerializeField] private AudioListener listener;
    [SerializeField] private bool playerCar;
    [SerializeField] private EngineLayer[] engineLayers;
    [SerializeField] private AudioClip intake;
    [SerializeField] private AudioClip shiftCut;
    [SerializeField] private AudioClip gearEngage;
    [SerializeField] private AudioClip lift;
    [SerializeField] private AudioClip burnout;
    [SerializeField] private AudioClip launchChirp;
    [SerializeField] private AudioClip road;
    [SerializeField] private AudioClip braking;
    [SerializeField] private AudioClip wind;
    [SerializeField] private AudioClip boostFire;
    [SerializeField] private AudioClip boostRush;
    [SerializeField] private AudioClip boostTail;
    [SerializeField] private Transform exhaustOutlet;
    [SerializeField] private Vector3 intakeOffset = new(0f, 0.12f, -0.05f);
    [SerializeField] private OceanDriveAudio acoustics;
    [SerializeField, Min(0f)] private float shiftRecovery = 0.24f;
    [SerializeField, Range(0f, 1f)] private float engineVolume = 0.64f;

    private CarController car;
    private AudioSource[] loaded;
    private AudioSource[] overrun;
    private RaceExhaustTone[] loadTone;
    private RaceExhaustTone[] coastTone;
    private AudioSource intakeVoice, shiftVoice, exhaustEvents, tireEvents, boostEvents;
    private AudioSource scrubVoice, roadVoice, brakeVoice, windVoice, boostVoice;
    private AudioLowPassFilter windFilter;
    private float engineRpm, engineLoad, stagingRpm, handoffAge, shiftStartRpm, shiftRecoveryAge;
    private float enclosed;
    private bool wasShifting, wasBoosting, wasStaging, launched;
    private int lastGear;

    private void Awake()
    {
        car = GetComponent<CarController>();
        Transform exhaust = Emitter("Exhaust", new Vector3(0f, -0.13f, -0.43f));
        if (exhaustOutlet)
        {
            exhaust.SetParent(exhaustOutlet.parent, false);
            exhaust.localPosition = exhaustOutlet.localPosition;
        }
        Transform induction = Emitter("Intake", intakeOffset);
        Transform contact = Emitter("Tire and airflow audio", new Vector3(0f, -0.25f, -0.16f));
        int priority = playerCar ? 32 : 75;
        loaded = new AudioSource[engineLayers.Length];
        overrun = new AudioSource[engineLayers.Length];
        loadTone = new RaceExhaustTone[engineLayers.Length];
        coastTone = new RaceExhaustTone[engineLayers.Length];
        for (int i = 0; i < engineLayers.Length; i++)
        {
            loaded[i] = CreateEngineVoice(exhaust, "Loaded exhaust", engineLayers[i].load, priority, out loadTone[i]);
            overrun[i] = CreateEngineVoice(exhaust, "Overrun exhaust", engineLayers[i].coast, priority, out coastTone[i]);
        }

        intakeVoice = CreateVoice(induction, intake, true, priority + 3, 0.32f);
        shiftVoice = CreateVoice(exhaust, null, false, priority, 0.56f);
        exhaustEvents = CreateVoice(exhaust, null, false, priority, 0.55f);
        tireEvents = CreateVoice(contact, null, false, priority + 7, 0.18f);
        boostEvents = CreateVoice(exhaust, null, false, priority + 3, 0.40f);
        scrubVoice = CreateVoice(contact, burnout, true, priority + 8, 0.25f);
        roadVoice = CreateVoice(contact, road, true, priority + 10, 0.12f);
        brakeVoice = CreateVoice(contact, braking, true, priority + 9, 0.15f);
        Transform airflow = Emitter("Wind", contact.localPosition);
        windVoice = CreateVoice(airflow, wind, true, priority + 11, 0f);
        windFilter = airflow.gameObject.AddComponent<AudioLowPassFilter>();
        windFilter.cutoffFrequency = 22000f;
        boostVoice = CreateVoice(exhaust, boostRush, true, priority + 4, 0.20f);
    }

    private AudioSource CreateEngineVoice(Transform exhaust, string name, AudioClip clip, int priority,
        out RaceExhaustTone tone)
    {
        // Give each filtered source its own emitter at the exhaust outlet.
        var emitter = new GameObject(name).transform;
        emitter.SetParent(exhaust, false);
        var source = CreateVoice(emitter, clip, true, priority, 0.52f);
        tone = emitter.gameObject.AddComponent<RaceExhaustTone>();
        tone.Configure(playerCar);
        return source;
    }

    private Transform Emitter(string name, Vector3 offset)
    {
        var emitter = new GameObject(name).transform;
        emitter.SetParent(transform, false);
        emitter.localPosition = offset;
        return emitter;
    }

    private AudioSource CreateVoice(Transform emitter, AudioClip clip, bool loop, int priority, float reverb)
    {
        var source = emitter.gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.clip = clip;
        source.loop = loop;
        source.volume = loop ? 0f : 1f;
        source.spatialBlend = playerCar ? 0.10f : 1f;
        source.dopplerLevel = playerCar ? 0f : 0.14f;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = 5.5f;
        source.maxDistance = 112f;
        source.priority = priority;
        source.reverbZoneMix = reverb;
        return source;
    }

    private void OnEnable()
    {
        lastGear = car.Transmission.GearNumber;
        engineRpm = car.Transmission.EngineRpm;
        engineLoad = enclosed = 0f;
        handoffAge = float.PositiveInfinity;
        shiftRecoveryAge = float.PositiveInfinity;
        wasStaging = race && race.IsStaging;
        launched = wasShifting = wasBoosting = false;
        for (int i = 0; i < loaded.Length; i++)
        {
            StartEngineLoop(loaded[i]);
            StartEngineLoop(overrun[i]);
        }
        StartEngineLoop(intakeVoice);
    }

    private void OnDisable()
    {
        foreach (AudioSource source in loaded)
            source.Stop();
        foreach (AudioSource source in overrun)
            source.Stop();
        intakeVoice.Stop();
        scrubVoice.Stop();
        roadVoice.Stop();
        brakeVoice.Stop();
        windVoice.Stop();
        boostVoice.Stop();
        shiftVoice.Stop();
        exhaustEvents.Stop();
        tireEvents.Stop();
        boostEvents.Stop();
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        DragTransmission gearbox = car.Transmission;
        bool staging = race && race.IsStaging;
        float demand = staging ? race.BurnoutVisualDemand(car) : 0f;
        float throttle = staging ? demand : car.ThrottleInput * (1f - car.BrakeInput);
        float distance = listener ? Vector3.Distance(listener.transform.position, transform.position) : 0f;
        // Preserve native 3D panning and logarithmic rolloff, with a soft fade at the edge of audibility.
        float audible = playerCar ? 1f : 1f - SmoothRange(56f, 112f, distance);
        bool shifting = !staging && gearbox.IsShifting;
        bool boosting = !staging && car.NitrousActive;
        bool gearEngaged = gearbox.GearNumber > lastGear ||
            (gearbox.GearNumber < lastGear && gearbox.Feedback == DragTransmission.ShiftTiming.Downshift);
        float rpm = DrivingRpm(gearbox, staging, demand, dt);
        float tunnel = acoustics ? acoustics.TunnelAmount(transform.position) : 0f;
        float listenerTunnel = acoustics && listener ? acoustics.TunnelAmount(listener.transform.position) : tunnel;
        enclosed = Damp(enclosed, Mathf.Min(tunnel, listenerTunnel), 12f, dt);
        UpdateReverb();

        if (shifting && !wasShifting)
        {
            shiftStartRpm = engineRpm;
            PlayCue(shiftVoice, shiftCut, audible * (playerCar ? 0.52f : 0.41f), 1f);
        }
        if (gearEngaged)
        {
            shiftRecoveryAge = 0f;
            float pitch = playerCar ? 1f : Mathf.Lerp(0.94f, 1.09f, rpm / gearbox.RedlineRpm);
            PlayCue(exhaustEvents, gearEngage, audible * Mathf.Lerp(1f, 1.16f, enclosed)
                * (playerCar ? 0.69f : 0.50f), pitch);
        }
        else if (!staging && !shifting && engineLoad > 0.66f && throttle < 0.08f && rpm > 3600f)
        {
            if (!exhaustEvents.isPlaying)
                PlayCue(exhaustEvents, lift, audible * (playerCar ? 0.25f : 0.15f), Mathf.Lerp(0.88f, 1.12f, rpm / gearbox.RedlineRpm));
        }
        if (!staging && !launched && car.ThrottleInput > 0.4f && (car.LaunchSlip > 0.15f || car.SpeedMph > 3f))
        {
            launched = true;
            PlayCue(tireEvents, launchChirp, audible * (playerCar ? 0.28f : 0.20f), Mathf.Lerp(0.97f, 1.14f, car.LaunchSlip));
        }
        if (boosting != wasBoosting)
        {
            PlayCue(boostEvents, boosting ? boostFire : boostTail, audible * (playerCar ? 0.58f : 0.25f), playerCar ? 1f : 0.96f);
        }

        float cut = shifting ? SmoothRange(-0.12f, 0.30f, gearbox.ShiftProgress) : 0f;
        float pickup = shiftRecovery > 0f ? SmoothRange(0f, shiftRecovery, shiftRecoveryAge) : 1f;
        float motorRpm = shifting
            ? Mathf.Lerp(shiftStartRpm, gearbox.NextGearRpm, SmoothRange(0.07f, 0.90f, gearbox.ShiftProgress))
            : rpm;
        engineRpm = Damp(engineRpm, Mathf.Min(motorRpm, gearbox.RedlineRpm * 1.025f), shifting ? 49f : 26f, dt);
        float ignitionLoad = throttle * (shifting ? 0.07f : Mathf.Lerp(0.30f, 1f, pickup));
        engineLoad = Damp(engineLoad, ignitionLoad, shifting ? 38f : 17f, dt);
        float limiter = rpm >= gearbox.RedlineRpm - 30f && throttle > 0.55f && !shifting
            ? Mathf.Lerp(0.66f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Repeat(Time.time * 16.5f, 1f))) : 1f;
        float shiftGain = shifting ? Mathf.Lerp(0.58f, 0.17f, cut) : Mathf.Lerp(0.60f, 1f, pickup);
        float toneDepth = playerCar ? 0.37f : 0.31f;
        MixEngine(gearbox.RedlineRpm, audible * shiftGain * limiter * Mathf.Lerp(1f, 1.11f, enclosed), toneDepth);

        float mph = car.SpeedMph;
        float speed = SmoothRange(6f, 141f, mph);
        float slip = Mathf.Max(staging ? demand * 0.80f : 0f, Mathf.Clamp01((car.LaunchSlip - 0.07f) * 1.5f));
        Fade(scrubVoice, audible * slip * (playerCar ? 0.28f : 0.17f), Mathf.Lerp(0.88f, 1.20f, slip), 14f, dt);
        Fade(roadVoice, audible * speed * (playerCar ? 0.18f : 0.13f), Mathf.Lerp(0.77f, 1.20f, speed), 8f, dt);
        Fade(brakeVoice, audible * car.BrakeInput * SmoothRange(2f, 42f, mph) * (playerCar ? 0.26f : 0.15f),
            Mathf.Lerp(0.72f, 1.17f, speed), 11f, dt);
        float windMix = Mathf.Max(tunnel, listenerTunnel);
        windFilter.cutoffFrequency = Damp(windFilter.cutoffFrequency, Mathf.Lerp(22000f, 920f, windMix), 8f, dt);
        Fade(windVoice, audible * Mathf.Pow(speed, 1.36f) * Mathf.Lerp(1f, 0.21f, windMix) * (playerCar ? 0.37f : 0.20f),
            Mathf.Lerp(0.78f, 1.12f, speed), 5f, dt);
        Fade(boostVoice, boosting ? audible * (playerCar ? 0.36f : 0.16f) : 0f,
            Mathf.Lerp(0.89f, 1.10f, speed), boosting ? 20f : 8f, dt);

        lastGear = gearbox.GearNumber;
        wasShifting = shifting;
        wasBoosting = boosting;
        wasStaging = staging;
        shiftRecoveryAge += dt;
    }

    private float DrivingRpm(DragTransmission gearbox, bool staging, float demand, float dt)
    {
        if (staging)
            return playerCar ? race.BurnoutRpm : Mathf.Lerp(gearbox.EngineRpm, gearbox.RedlineRpm * 0.80f, demand);

        if (wasStaging)
        {
            stagingRpm = engineRpm;
            handoffAge = 0f;
        }

        float rpm = gearbox.EngineRpm;
        if (gearbox.GearNumber == 1 && gearbox.CoupledRpm < rpm)
        {
            // The traction model holds a fixed clutch RPM. Blend the free-running engine toward
            // the rising wheel-coupled RPM until the clutch locks, without altering that model.
            float engagement = Mathf.InverseLerp(gearbox.IdleRpm, rpm, gearbox.CoupledRpm);
            rpm *= Mathf.Lerp(0.67f, 1f, Mathf.Pow(engagement, 0.78f));
        }
        handoffAge += dt;
        return Mathf.Lerp(stagingRpm, rpm, SmoothRange(0f, 0.25f, handoffAge));
    }

    private void UpdateReverb()
    {
        float motor = Mathf.Lerp(0.52f, 0.95f, enclosed);
        for (int i = 0; i < loaded.Length; i++)
            loaded[i].reverbZoneMix = overrun[i].reverbZoneMix = motor;
        intakeVoice.reverbZoneMix = Mathf.Lerp(0.32f, 0.82f, enclosed);
        shiftVoice.reverbZoneMix = Mathf.Lerp(0.56f, 1.08f, enclosed);
        exhaustEvents.reverbZoneMix = Mathf.Lerp(0.55f, 1.10f, enclosed);
        boostEvents.reverbZoneMix = Mathf.Lerp(0.40f, 0.85f, enclosed);
    }

    private void MixEngine(float redline, float audible, float toneDepth)
    {
        float loadBlend = SmoothRange(0f, 1f, engineLoad);
        float loadGain = Mathf.Sqrt(loadBlend);
        float coastGain = Mathf.Sqrt(1f - loadBlend) * 0.61f;
        float rpm = Mathf.Clamp01(engineRpm / redline);
        float gain = engineVolume * audible * Mathf.Lerp(0.57f, 0.94f, rpm);
        for (int i = 0; i < engineLayers.Length; i++)
        {
            float center = engineLayers[i].rpm;
            float fraction = engineRpm < center
                ? i == 0 ? 1f : Mathf.InverseLerp(engineLayers[i - 1].rpm, center, engineRpm)
                : i == engineLayers.Length - 1 ? 1f : 1f - Mathf.InverseLerp(center, engineLayers[i + 1].rpm, engineRpm);
            float weight = Mathf.Sqrt(fraction);
            float pitch = Mathf.Clamp(engineRpm / center, 0.48f, 2.35f);
            loaded[i].pitch = overrun[i].pitch = pitch;
            loaded[i].volume = gain * weight * loadGain;
            overrun[i].volume = gain * weight * coastGain;
            loadTone[i].SetDepth(toneDepth + 0.13f * loadBlend);
            coastTone[i].SetDepth(toneDepth * 0.78f);
        }

        intakeVoice.pitch = Mathf.Clamp(engineRpm / 4550f, 0.50f, 2.15f);
        intakeVoice.volume = audible * loadBlend * SmoothRange(1350f, redline * 0.80f, engineRpm)
            * (playerCar ? 0.185f : 0.085f);
    }

    private static void StartEngineLoop(AudioSource voice)
    {
        voice.volume = 0f;
        if (voice.clip)
            voice.Play();
    }

    private static void PlayCue(AudioSource source, AudioClip clip, float volume, float pitch)
    {
        if (!clip || volume < 0.01f)
            return;
        source.Stop();
        source.clip = clip;
        source.pitch = pitch;
        source.volume = volume;
        source.Play();
    }

    private static void Fade(AudioSource voice, float volume, float pitch, float response, float dt)
    {
        voice.pitch = Damp(voice.pitch, pitch, response, dt);
        SetLoopVolume(voice, Damp(voice.volume, volume, response, dt));
    }

    private static void SetLoopVolume(AudioSource voice, float volume)
    {
        voice.volume = volume;
        if (volume >= 0.001f)
        {
            if (voice.clip && !voice.isPlaying)
                voice.Play();
        }
        else if (voice.isPlaying)
            voice.Stop();
    }

    private static float Damp(float value, float target, float response, float dt) =>
        Mathf.Lerp(value, target, 1f - Mathf.Exp(-response * dt));

    private static float SmoothRange(float start, float end, float value) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, value));
}

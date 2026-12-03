using System;
using UnityEngine;

[Serializable]
public sealed class DragTransmission
{
    public enum ShiftTiming
    {
        None,
        Early,
        Perfect,
        Late,
        Downshift
    }

    [Serializable]
    private struct Gear
    {
        [Min(0.01f)] public float ratio;
        [Min(1000f)] public float perfectShiftRpm;

        public Gear(float ratio, float perfectShiftRpm)
        {
            this.ratio = ratio;
            this.perfectShiftRpm = perfectShiftRpm;
        }
    }

    private static readonly Gear[] DefaultGears =
    {
        new Gear(3.75f, 8500f), new Gear(2.38f, 8500f),
        new Gear(1.72f, 8500f), new Gear(1.34f, 8500f),
        new Gear(1.11f, 8500f), new Gear(0.96f, 8500f),
        new Gear(0.84f, 8500f)
    };

    [SerializeField] private Gear[] gears = (Gear[])DefaultGears.Clone();
    [SerializeField, Min(0.01f)] private float finalDrive = 4.27f;
    [SerializeField, Min(0.05f)] private float tireRadius = 0.365f;
    [SerializeField, Min(100f)] private float idleRpm = 900f;
    [SerializeField, Min(2000f)] private float redlineRpm = 9000f;
    [SerializeField, Range(0.01f, 0.3f)] private float perfectShiftSeconds = 0.06f;
    [SerializeField] private bool torqueBased;
    [Tooltip("Minimum size of the blue band below the rev limiter; shared by the gauge and shift scoring.")]
    [SerializeField, Min(150f)] private float minimumPerfectWindowRpm = 850f;

    private const float FeedbackDuration = 0.8f;
    private const float LimiterHysteresisRpm = 120f;
    private int gearIndex;
    private float shiftRemaining;
    private float shiftDuration;
    private int pendingGear;
    private float shiftStartRpm;
    private float feedbackRemaining;
    private float forceEffectRemaining;
    private ShiftTiming lastShift;
    private bool onLimiter;
    private bool missedWindow;
    private float roadSpeed;
    private float downshiftDwell;
    private float downshiftCooldown;
    private float[] shiftBands;

    private Gear[] Gears => gears != null && gears.Length is 6 or 7 ? gears : DefaultGears;
    public int GearNumber => gearIndex + 1;
    public float EngineRpm { get; private set; } = 900f;
    public float CoupledRpm { get; private set; } = 900f;
    public float IdleRpm => idleRpm;
    public float RedlineRpm => Math.Max(redlineRpm, idleRpm + 500f);
    public float GaugeMaxRpm => RedlineRpm + 600f;
    public float PerfectShiftRpm
    {
        get
        {
            int gear = Math.Clamp(gearIndex, 0, Gears.Length - 1);
            return shiftBands?.Length == Gears.Length ? shiftBands[gear] : GearShiftLimit(gear);
        }
    }
    public bool CanShift => gearIndex < Gears.Length - 1;
    public bool IsShifting => shiftRemaining > 0f;
    public float ShiftProgress => IsShifting ? 1f - shiftRemaining / shiftDuration : 1f;
    public float NextGearRpm => IsShifting || CanShift
        ? Math.Max(idleRpm, CoupledRpm * Gears[IsShifting ? pendingGear : gearIndex + 1].ratio / Gears[gearIndex].ratio)
        : EngineRpm;
    public bool MissedWindow => missedWindow;
    public bool ShowShiftWindow => CanShift && !IsShifting && roadSpeed > .75f
        && RpmAt(roadSpeed, gearIndex) >= PerfectShiftRpm - 1500f;
    public bool InShiftWindow => ShowShiftWindow && RpmAt(roadSpeed, gearIndex) >= PerfectShiftRpm
        && EngineRpm < RedlineRpm;
    internal bool ShouldUpshift => CanShift && !IsShifting && (InShiftWindow || MissedWindow);
    public ShiftTiming Feedback => feedbackRemaining > 0f ? lastShift : ShiftTiming.None;
    public float FeedbackAge => FeedbackDuration - feedbackRemaining;
    public float DriveMultiplier { get; private set; } = 1f;

    internal float WheelForce(float torque, float efficiency) =>
        torque * Gears[gearIndex].ratio * finalDrive * efficiency / Math.Max(0.05f, tireRadius);

    private float GearShiftLimit(int gear)
        => Math.Clamp(Math.Min(Gears[gear].perfectShiftRpm, RedlineRpm - Math.Max(150f, minimumPerfectWindowRpm)),
            idleRpm + 100f, RedlineRpm - 150f);

    internal void ConfigureShiftBands(AnimationCurve torque)
    {
        shiftBands = new float[Gears.Length];
        for (int i = 0; i < Gears.Length; i++)
        {
            float latest = GearShiftLimit(i);
            shiftBands[i] = latest;
            if (i >= Gears.Length - 1 || torque == null || torque.length == 0)
                continue;

            float ratio = Gears[i + 1].ratio / Gears[i].ratio;
            float candidate = Mathf.Max(RedlineRpm * .75f, RedlineRpm * .54f / ratio);
            for (int sample = 0; sample <= 12 && candidate < latest; sample++)
            {
                float rpm = Mathf.Lerp(candidate, latest, sample / 12f);
                float currentPull = torque.Evaluate(rpm);
                float nextPull = torque.Evaluate(rpm * ratio) * ratio;
                // Leave a reaction window before the limiter even when the lower gear still pulls hard.
                float requiredPull = Mathf.Lerp(.98f, .78f, Mathf.InverseLerp(RedlineRpm * .75f, latest, rpm));
                if (nextPull >= currentPull * requiredPull)
                {
                    shiftBands[i] = rpm;
                    break;
                }
            }
        }
    }

    internal float EngineBrakingAcceleration => IsShifting ? 0f
        : 1.15f * Mathf.InverseLerp(idleRpm + 400f, RedlineRpm, CoupledRpm)
            * Mathf.InverseLerp(0.4f, 2.3f, Gears[gearIndex].ratio);

    private float RpmAt(float speed, int gear) => Math.Max(idleRpm, speed * 60f
        / (2f * (float)Math.PI * Math.Max(0.05f, tireRadius)) * Math.Max(0.01f, Gears[gear].ratio) * Math.Max(0.01f, finalDrive));

    internal void Step(float forwardSpeed, bool shiftPressed, float step, float clutchRpm = 0f, float actualRoadSpeed = float.NaN)
    {
        float speed = Math.Max(0f, forwardSpeed);
        float measuredSpeed = float.IsNaN(actualRoadSpeed) ? speed : Mathf.Max(0f, actualRoadSpeed);
        if (measuredSpeed < 0.12f)
        {
            gearIndex = 0;
            roadSpeed = downshiftDwell = downshiftCooldown = 0f;
            shiftRemaining = feedbackRemaining = forceEffectRemaining = 0f;
            lastShift = ShiftTiming.None;
            onLimiter = false;
            missedWindow = false;
            CoupledRpm = idleRpm;
            EngineRpm = Math.Max(idleRpm, clutchRpm);
            DriveMultiplier = 1f;
            return;
        }

        // Use the RPM state that was on the dashboard when the player pressed Space.
        ShiftTiming requestedTiming = ShiftTiming.None;
        downshiftCooldown = Mathf.Max(0f, downshiftCooldown - step);
        bool needsLowerGear = gearIndex > 0 && !IsShifting && downshiftCooldown <= 0f
            && RpmAt(measuredSpeed, gearIndex) < RedlineRpm * .48f
            && RpmAt(measuredSpeed, gearIndex - 1) < RedlineRpm * .73f;
        downshiftDwell = needsLowerGear ? downshiftDwell + step : 0f;
        if (downshiftDwell >= .14f)
        {
            requestedTiming = ShiftTiming.Downshift;
            downshiftDwell = 0f;
        }
        else if (shiftPressed && measuredSpeed >= .75f && CanShift && !IsShifting)
            requestedTiming = InShiftWindow ? ShiftTiming.Perfect
                : MissedWindow || EngineRpm >= RedlineRpm ? ShiftTiming.Late : ShiftTiming.Early;
        roadSpeed = measuredSpeed;

        feedbackRemaining = Math.Max(0f, feedbackRemaining - step);
        forceEffectRemaining = Math.Max(0f, forceEffectRemaining - step);
        if (IsShifting)
        {
            shiftRemaining = Math.Max(0f, shiftRemaining - step);
            if (!IsShifting)
            {
                if (lastShift != ShiftTiming.Downshift || RpmAt(measuredSpeed, pendingGear) < RedlineRpm)
                    gearIndex = pendingGear;
                downshiftCooldown = .28f;
                onLimiter = false;
                missedWindow = false;
                forceEffectRemaining = lastShift == ShiftTiming.Perfect ? 0.42f : 0.46f;
            }
        }

        CoupledRpm = RpmAt(speed, gearIndex);
        EngineRpm = CoupledRpm;
        if (gearIndex == 0)
            EngineRpm = Math.Max(EngineRpm, clutchRpm);
        float limiterThreshold = onLimiter ? RedlineRpm - LimiterHysteresisRpm : RedlineRpm;
        onLimiter = EngineRpm >= limiterThreshold;
        missedWindow = onLimiter || (missedWindow && EngineRpm >= PerfectShiftRpm - 150f);

        if (requestedTiming != ShiftTiming.None)
        {
            lastShift = requestedTiming;
            pendingGear = gearIndex + (requestedTiming == ShiftTiming.Downshift ? -1 : 1);
            shiftStartRpm = EngineRpm;
            shiftDuration = lastShift switch
            {
                ShiftTiming.Perfect => perfectShiftSeconds > 0f ? perfectShiftSeconds : 0.06f,
                ShiftTiming.Early => 0.16f,
                ShiftTiming.Downshift => 0.20f,
                _ => 0.28f
            };
            shiftRemaining = shiftDuration;
            feedbackRemaining = FeedbackDuration;
            forceEffectRemaining = 0f;
        }

        if (IsShifting && lastShift == ShiftTiming.Downshift)
            EngineRpm = Mathf.Lerp(shiftStartRpm, Math.Min(RedlineRpm, NextGearRpm),
                Mathf.SmoothStep(0f, 1f, ShiftProgress));

        DriveMultiplier = CalculateDriveMultiplier();
    }

    private float CalculateDriveMultiplier()
    {
        if (IsShifting)
            return lastShift == ShiftTiming.Perfect ? 0.34f : 0.15f;

        if (onLimiter)
            return 0.04f;

        // The original force curve still sets the baseline. A gear that is too high for the
        // current road speed pulls less strongly until the engine returns to its power band.
        float rpmFraction = Math.Clamp((EngineRpm - 1600f) / 3700f, 0f, 1f);
        float powerBand = torqueBased || gearIndex == 0 ? 1f : 0.44f + 0.56f * rpmFraction * rpmFraction * (3f - 2f * rpmFraction);
        float shiftEffect = lastShift switch
        {
            ShiftTiming.Perfect => torqueBased ? 1f : 1f + 0.20f * (forceEffectRemaining / 0.42f),
            ShiftTiming.Early => 1f - 0.19f * (forceEffectRemaining / 0.46f),
            ShiftTiming.Late => 1f - 0.15f * (forceEffectRemaining / 0.46f),
            _ => 1f
        };
        return powerBand * shiftEffect;
    }
}


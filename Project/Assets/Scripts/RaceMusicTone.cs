using UnityEngine;

// Music-only filtering and gain envelopes, independent of engine and ambience levels.
internal sealed class RaceMusicTone : MonoBehaviour
{
    private readonly float[] low = new float[8];
    private readonly float[] bass = new float[8];
    private float openStep, stagingStep, tunnelStep, bassStep, smoothingStep;
    private float filterStep, wet, bassGain;
    private volatile float targetStep, targetWet, targetBassGain;
    private double secondsPerSample;
    private volatile LoopWindow loopWindow;

    private sealed class LoopWindow
    {
        internal readonly double Start, End, BlendSeconds, OpeningFadeSeconds;
        internal readonly bool FadeIn;

        internal LoopWindow(double start, double end, double blendSeconds, bool fadeIn, double openingFadeSeconds)
        {
            Start = start;
            End = end;
            BlendSeconds = blendSeconds;
            FadeIn = fadeIn;
            OpeningFadeSeconds = openingFadeSeconds;
        }
    }

    internal void Configure(int sampleRate, bool staging)
    {
        openStep = Coefficient(18000f, sampleRate);
        stagingStep = Coefficient(1600f, sampleRate);
        tunnelStep = Coefficient(1100f, sampleRate);
        bassStep = Coefficient(140f, sampleRate);
        smoothingStep = 1f - Mathf.Exp(-1f / (0.12f * sampleRate));
        secondsPerSample = 1.0 / sampleRate;
        System.Array.Clear(low, 0, low.Length);
        System.Array.Clear(bass, 0, bass.Length);
        SetTargets(staging, 0f);
        // Begin with the staging filter settled; the opening gain envelope is scheduled separately.
        filterStep = targetStep;
        wet = targetWet;
        bassGain = targetBassGain;
    }

    internal void SetTargets(bool staging, float tunnel)
    {
        tunnel = Mathf.Clamp01(tunnel);
        targetWet = staging ? 1f : tunnel;
        targetStep = Mathf.Lerp(staging ? stagingStep : openStep, tunnelStep, tunnel);
        targetBassGain = tunnel * 0.41254f; // Approximately +3 dB at the low end.
    }

    internal void ScheduleLoop(double start, double end, double blendSeconds, bool fadeIn,
        double openingFadeSeconds = 0) =>
        loopWindow = new LoopWindow(start, end, blendSeconds, fadeIn, openingFadeSeconds);

    private static float Coefficient(float frequency, int sampleRate) =>
        1f - Mathf.Exp(-2f * Mathf.PI * frequency / sampleRate);

    private void OnAudioFilterRead(float[] data, int channels)
    {
        if (channels < 1 || channels > low.Length)
            return;

        float stepTarget = targetStep, wetTarget = targetWet, bassTarget = targetBassGain;
        LoopWindow window = loopWindow;
        double sampleTime = AudioSettings.dspTime;
        for (int frame = 0; frame < data.Length; frame += channels)
        {
            filterStep += (stepTarget - filterStep) * smoothingStep;
            wet += (wetTarget - wet) * smoothingStep;
            bassGain += (bassTarget - bassGain) * smoothingStep;
            float loopGain = 1f;
            if (window != null)
            {
                float fadeIn = window.FadeIn
                    ? Mathf.Clamp01((float)((sampleTime - window.Start) / window.BlendSeconds))
                    : sampleTime >= window.Start ? 1f : 0f;
                float fadeOut = Mathf.Clamp01((float)((window.End - sampleTime) / window.BlendSeconds));
                loopGain = Mathf.Sqrt(Mathf.Min(fadeIn, fadeOut));
                if (window.OpeningFadeSeconds > 0)
                    loopGain *= Mathf.SmoothStep(0f, 1f,
                        (float)((sampleTime - window.Start) / window.OpeningFadeSeconds));
            }
            sampleTime += secondsPerSample;
            for (int channel = 0; channel < channels; channel++)
            {
                int sample = frame + channel;
                float signal = data[sample];
                low[channel] += (signal - low[channel]) * filterStep;
                bass[channel] += (signal - bass[channel]) * bassStep;
                data[sample] = (signal + (low[channel] - signal) * wet + bass[channel] * bassGain) * loopGain;
            }
        }
    }
}

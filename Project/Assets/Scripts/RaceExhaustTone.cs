using UnityEngine;

// Shape the exhaust loops independently of intake, tires, and the soundtrack.
internal sealed class RaceExhaustTone : MonoBehaviour
{
    private readonly float[] bass = new float[8];
    private readonly float[] body = new float[8];
    private float bassStep, bodyStep, blendStep, depth;
    private volatile float targetDepth;

    internal void Configure(bool v10)
    {
        float sampleRate = AudioSettings.outputSampleRate;
        bassStep = 1f - Mathf.Exp(-2f * Mathf.PI * (v10 ? 106f : 138f) / sampleRate);
        bodyStep = 1f - Mathf.Exp(-2f * Mathf.PI * (v10 ? 310f : 382f) / sampleRate);
        blendStep = 1f - Mathf.Exp(-1f / (0.045f * sampleRate));
    }

    internal void SetDepth(float value) => targetDepth = value;

    private void OnAudioFilterRead(float[] data, int channels)
    {
        if (channels > bass.Length)
            return;

        float target = targetDepth;
        for (int frame = 0; frame < data.Length; frame += channels)
        {
            depth += (target - depth) * blendStep;
            float headroom = 1f - 0.18f * depth;
            for (int channel = 0; channel < channels; channel++)
            {
                int sample = frame + channel;
                float signal = data[sample];
                bass[channel] += (signal - bass[channel]) * bassStep;
                body[channel] += (signal - body[channel]) * bodyStep;
                float enhanced = (signal + depth * (0.92f * bass[channel] + 1.12f * (body[channel] - bass[channel])))
                    * headroom;
                // Leave headroom for crossfades, with a soft knee for peaks in the source loops.
                float magnitude = Mathf.Abs(enhanced);
                if (magnitude > 0.86f)
                    enhanced = Mathf.Sign(enhanced) * (0.86f + 0.14f * (magnitude - 0.86f) / (magnitude - 0.72f));
                data[sample] = enhanced;
            }
        }
    }
}

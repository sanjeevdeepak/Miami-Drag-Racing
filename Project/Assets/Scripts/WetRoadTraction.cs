using UnityEngine;

// Longitudinal wheelspin only: lane following remains independent of the damp surface.
internal sealed class WetRoadTraction
{
    public float SpinSpeed { get; private set; }

    public float Step(float demand, float capacity, float speed, float step)
    {
        capacity = Mathf.Max(1f, capacity);
        float slip = SpinSpeed / Mathf.Max(8f, Mathf.Max(0f, speed) + SpinSpeed);
        float sliding = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.025f, 0.22f, slip));
        float available = capacity * Mathf.Lerp(1f, 0.73f, sliding);
        if (demand > available)
            SpinSpeed = Mathf.Min(14f, SpinSpeed + Mathf.Min(16f, (demand / available - 1f) * 20f) * step);
        else
            SpinSpeed = Mathf.MoveTowards(SpinSpeed, 0f,
                Mathf.Lerp(64f, 12f, Mathf.Clamp01(demand / capacity)) * step);
        return Mathf.Min(Mathf.Max(0f, demand), available);
    }

    public void Reset() => SpinSpeed = 0f;
}

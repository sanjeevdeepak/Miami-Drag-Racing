using UnityEngine;

internal sealed class RaceLaneChange
{
    private float from;
    private float to;
    private float elapsed;
    private float duration;
    private bool quick;

    internal bool Moving => elapsed < duration;
    internal float Offset { get; private set; }
    internal float Target => to;
    internal float SideSpeed { get; private set; }
    internal float SideAcceleration { get; private set; }
    internal bool Quick => Moving && quick;

    internal static float DurationAt(float speed) => Mathf.Lerp(2.45f, 1.95f, Mathf.InverseLerp(16f, 64f, speed));
    internal static float PlayerDurationAt(float speed) => Mathf.Lerp(1.20f, 1.34f, Mathf.InverseLerp(18f, 65f, speed));
    internal static float TunnelDurationAt(float speed) => Mathf.Lerp(1.02f, 1.16f, Mathf.InverseLerp(18f, 52f, speed));

    internal static float Blend(float t, bool quick = false) => quick
        ? 0.5f - 0.5f * Mathf.Cos(Mathf.PI * t)
        : t * t * t * (10f + t * (-15f + 6f * t));

    internal float Predict(float seconds) => !Moving ? Offset
        : Mathf.Lerp(from, to, Blend(Mathf.Clamp01((elapsed + seconds) / duration), quick));

    internal void Reset(float offset)
    {
        Offset = from = to = offset;
        elapsed = duration = SideSpeed = SideAcceleration = 0f;
    }

    internal void Begin(float initial, float target, float seconds, bool quickTurn = false)
    {
        if (Moving || Mathf.Approximately(initial, target))
            return;
        from = Offset = initial;
        to = target;
        duration = seconds;
        elapsed = 0f;
        quick = quickTurn;
    }

    internal void Step(float step)
    {
        if (!Moving)
            return;
        elapsed = Mathf.Min(elapsed + step, duration);
        float t = elapsed / duration;
        Offset = Mathf.Lerp(from, to, Blend(t, quick));
        if (!Moving)
        {
            SideSpeed = SideAcceleration = 0f;
            return;
        }

        if (quick)
        {
            float rate = Mathf.PI / duration;
            SideSpeed = (to - from) * 0.5f * rate * Mathf.Sin(Mathf.PI * t);
            SideAcceleration = (to - from) * 0.5f * rate * rate * Mathf.Cos(Mathf.PI * t);
            return;
        }

        float rest = 1f - t;
        SideSpeed = (to - from) * 30f * t * t * rest * rest / duration;
        SideAcceleration = (to - from) * 60f * t * rest * (1f - 2f * t) / (duration * duration);
    }

    internal static bool HasMergeGap(float gap, float separationRate, float duration, float bumperDistance)
    {
        float sign = gap >= 0f ? 1f : -1f;
        float remaining = Mathf.Abs(gap) + Mathf.Min(0f, separationRate * sign) * duration;
        return remaining > bumperDistance + 4f + 0.55f * duration * duration;
    }

    internal static float FollowingBrake(float gap, float closingSpeed, float speed)
    {
        float margin = Mathf.Max(1f, speed * 0.10f);
        float stoppingRoom = margin + Mathf.Max(0f, closingSpeed) * 0.4f
            + closingSpeed * Mathf.Max(0f, closingSpeed) / 11f;
        return Mathf.Clamp01((stoppingRoom - gap) / Mathf.Max(2f, margin));
    }
}

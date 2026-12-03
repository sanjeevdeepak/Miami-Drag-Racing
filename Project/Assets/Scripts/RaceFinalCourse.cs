using UnityEngine;

public sealed class RaceFinalCourse : MonoBehaviour
{
    [SerializeField] private Transform roadworks;
    [SerializeField] private Transform bendEntry;
    [SerializeField] private Transform arcStart;
    [SerializeField] private Transform bendExit;
    [SerializeField] private Transform boostEntry;
    [SerializeField] private float arcRadius = 108f;
    [SerializeField] private float arcDegrees = 52f;
    [SerializeField] private Transform[] obstacles;

    internal const float MphPerMps = 2.2369363f;
    internal const float PlateLimitMph = 55f;
    internal const float InsideMph = 64f;
    internal const float OutsideMph = 76f;
    internal const float FinalBoostSeconds = 1.65f;
    internal const float FinalBoostPower = .55f;

    private static float Ahead(Transform marker, Vector3 at) => Vector3.Dot(marker.position - at, marker.forward);

    internal float ToRoadworks(Vector3 at) => Ahead(roadworks, at);
    internal float ToBend(Vector3 at) => Ahead(bendEntry, at);
    internal float ToBoost(Vector3 at) => Ahead(boostEntry, at);
    internal bool PastBend(Vector3 at) => Ahead(bendExit, at) < -4f;
    internal bool IsApproaching(Vector3 at) => ToRoadworks(at) < 165f;

    internal (int index, bool blocksLeft, float distance) NextObstacle(Vector3 at)
    {
        if (obstacles != null)
            for (int i = 0; i < obstacles.Length; i++)
            {
                float distance = Ahead(obstacles[i], at);
                if (distance > -7.5f)
                    return (i, i % 2 == 1, distance);
            }
        return (-1, false, float.PositiveInfinity);
    }

    internal bool TrySampleLane(Vector3 at, float laneOffset, out Vector3 forward, out Vector3 center)
    {
        // Use the same circle that generated the pavement, so interpolated lane offsets
        // and tangent directions cannot jump at offsets between waypoint segments.
        forward = arcStart.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 start = arcStart.position;
        center = start;
        if (Vector3.Dot(at - start, forward) < -15f)
            return false;

        Vector3 arcCenter = start + right * arcRadius;
        Vector3 fromCenter = at - arcCenter;
        float sweep = arcDegrees * Mathf.Deg2Rad;
        float angle = Mathf.Atan2(Vector3.Dot(fromCenter, forward), -Vector3.Dot(fromCenter, right));
        float laneRadius = arcRadius - (1.75f + laneOffset);
        if (angle <= 0f)
        {
            center = start + right * (1.75f + laneOffset) + forward * Vector3.Dot(at - start, forward);
            return true;
        }

        float a = Mathf.Min(angle, sweep);
        float sin = Mathf.Sin(a), cos = Mathf.Cos(a);
        Vector3 tangent = forward * cos + right * sin;
        center = arcCenter - right * (cos * laneRadius) + forward * (sin * laneRadius);
        if (angle >= sweep)
            center += tangent * Mathf.Max(0f, Vector3.Dot(at - center, tangent));
        forward = tangent;
        return true;
    }

    internal float BendSpeed(float laneOffset)
        => Mathf.Lerp(InsideMph, OutsideMph, Mathf.Clamp01(-laneOffset / 3.5f)) / MphPerMps;

    internal float Curvature(Vector3 position, float laneOffset)
    {
        float atStart = Mathf.InverseLerp(-1f, 11f, -Ahead(arcStart, position));
        float atEnd = Mathf.InverseLerp(-1f, 10f, Ahead(bendExit, position));
        return atStart * atEnd / (arcRadius - 1.75f - laneOffset);
    }

    internal static float SafeApproach(float sectionSpeed, float distance, float braking)
        => Mathf.Sqrt(sectionSpeed * sectionSpeed + 2f * Mathf.Max(0f, distance) * braking);
}

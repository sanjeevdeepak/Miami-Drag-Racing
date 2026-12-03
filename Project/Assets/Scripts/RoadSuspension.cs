using UnityEngine;

// Four wheel contacts drive a sprung visual chassis. The rigidbody and its
// existing tire colliders still carry the car over the physical road.
internal sealed class RoadSuspension
{
    private readonly Rigidbody chassis;
    private readonly Collider road;
    private readonly Collider extension;
    private readonly Transform body;
    private readonly Vector3 bodyRest;
    private readonly Quaternion bodyRotation;
    private readonly Vector3[] wheelLocations = new Vector3[4];
    private readonly Vector3[] mounts = new Vector3[4];
    private readonly Transform[] wheels = new Transform[4];
    private readonly float[] roadResponse = new float[4];
    private readonly float[] wheelVelocity = new float[4];
    private readonly float[] previousResponse = new float[4];
    private readonly float[] targets = new float[4];
    private readonly float[] radii = new float[4];
    private readonly float wheelbase;
    private readonly float track;
    private Vector3 pose, previousPose, poseVelocity;
    private int lastGear = 1;
    private float shiftDip;

    internal RoadSuspension(Rigidbody chassis, Collider road, Collider extension, Transform body, DragCarPresentation presentation)
    {
        this.chassis = chassis;
        this.road = road;
        this.extension = extension;
        this.body = body;
        bodyRest = body.localPosition;
        bodyRotation = body.localRotation;
        Quaternion inverse = Quaternion.Inverse(chassis.rotation);
        for (int i = 0; i < wheels.Length; i++)
        {
            wheels[i] = presentation.TireCenter(i);
            radii[i] = presentation.TireRadius(i);
            mounts[i] = wheels[i].localPosition;
            wheelLocations[i] = inverse * (wheels[i].position - chassis.position);
        }
        wheelbase = Mathf.Abs(wheelLocations[0].z - wheelLocations[2].z);
        track = Mathf.Abs(wheelLocations[0].x - wheelLocations[1].x);
    }

    internal bool TryContact(int tire, out RaycastHit hit)
    {
        Vector3 nominal = chassis.position + chassis.rotation * wheelLocations[tire];
        var ray = new Ray(nominal + Vector3.up * 0.34f, Vector3.down);
        return (road.Raycast(ray, out hit, 1.05f) || (extension && extension.Raycast(ray, out hit, 1.05f)))
            && hit.normal.y >= 0.7f;
    }

    internal void Step(float acceleration, float brake, int gear, float dt)
    {
        for (int i = 0; i < wheels.Length; i++)
        {
            Vector3 nominal = chassis.position + chassis.rotation * wheelLocations[i];
            float radius = radii[i];
            targets[i] = TryContact(i, out RaycastHit hit)
                ? Mathf.Clamp(hit.point.y + radius - nominal.y, -0.105f, 0.115f)
                : 0f;
            previousResponse[i] = roadResponse[i];
            float recovery = targets[i] > roadResponse[i] ? 0.038f : 0.061f;
            roadResponse[i] = Mathf.SmoothDamp(roadResponse[i], targets[i],
                ref wheelVelocity[i], recovery, 2f, dt);
        }

        float front = (targets[0] + targets[1]) * 0.5f;
        float rear = (targets[2] + targets[3]) * 0.5f;
        float left = (targets[0] + targets[2]) * 0.5f;
        float right = (targets[1] + targets[3]) * 0.5f;
        if (gear > lastGear)
            shiftDip = 0.74f;
        lastGear = gear;
        shiftDip = Mathf.MoveTowards(shiftDip, 0f, 4.5f * dt);

        float weight = Mathf.Clamp(acceleration / 11f, -1f, 1f);
        float rearSquat = Mathf.Max(0f, weight) * 0.04f;
        float frontDive = Mathf.Max(0f, -weight) * Mathf.Lerp(0.016f, 0.027f, brake);
        Vector3 load = new Vector3(
            Mathf.Clamp((front + rear) * 0.31f - rearSquat - frontDive, -0.075f, 0.06f),
            Mathf.Clamp(Mathf.Atan2(rear - front, wheelbase) * Mathf.Rad2Deg * 0.79f - weight * 1.36f + shiftDip, -3f, 3f),
            Mathf.Clamp(Mathf.Atan2(right - left, track) * Mathf.Rad2Deg * 0.89f, -2.5f, 2.5f));
        previousPose = pose;
        pose = Vector3.SmoothDamp(pose, load, ref poseVelocity, 0.135f, Mathf.Infinity, dt);
    }

    internal void Present(float renderFraction, float burnout, float slip, float laneRoll, float plateHop)
    {
        Vector3 travel = Vector3.Lerp(previousPose, pose, renderFraction);
        float shake = Mathf.Sin(Time.time * 43f) * (burnout + slip);
        body.localPosition = bodyRest + body.parent.InverseTransformVector(
            Vector3.up * (travel.x - slip * 0.018f + plateHop * .021f));
        body.localRotation = bodyRotation * Quaternion.Euler(
            travel.y - 0.63f * burnout - 0.70f * slip + shake * 0.29f + plateHop * .65f,
            0f, travel.z + laneRoll + shake * 0.17f);

        Transform car = chassis.transform;
        for (int i = 0; i < wheels.Length; i++)
        {
            float compression = Mathf.Lerp(previousResponse[i], roadResponse[i], renderFraction);
            Vector3 nominal = car.position + car.rotation * wheelLocations[i];
            Transform wheel = wheels[i];
            Vector3 sprungMount = wheel.parent.TransformPoint(mounts[i]);
            float offset = Mathf.Clamp(nominal.y + compression - sprungMount.y, -0.14f, 0.14f);
            wheel.localPosition = mounts[i] + wheel.parent.InverseTransformVector(Vector3.up * offset);
        }
    }
}


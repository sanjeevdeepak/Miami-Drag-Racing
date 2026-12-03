using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
public sealed class CarController : MonoBehaviour
{
    [Tooltip("Drive force in newtons by speed in meters per second.")]
    [SerializeField] private AnimationCurve driveForce = new AnimationCurve(
        new Keyframe(0f, 11550f), new Keyframe(5f, 12880f),
        new Keyframe(13f, 14800f), new Keyframe(22f, 14500f),
        new Keyframe(28f, 9200f), new Keyframe(34f, 7940f),
        new Keyframe(45f, 5920f), new Keyframe(56f, 5160f),
        new Keyframe(67f, 4250f), new Keyframe(76f, 3700f),
        new Keyframe(82f, 3350f), new Keyframe(86f, 2900f));

    [Header("Road and Brakes")]
    [SerializeField, Min(0f)] private float rollingResistance = 145f;
    [SerializeField, Min(0f)] private float aerodynamicDrag = 0.47f;
    [SerializeField, Min(0f)] private float brakeForce = 18000f;
    [SerializeField, Min(0f)] private float gripAcceleration = 13.2f;
    [SerializeField, Min(0f)] private float brakingGripAcceleration;
    [SerializeField] private Vector2 burnoutGripRange = new Vector2(6.7f, 8.2f);
    [SerializeField, Min(0f)] private float groundProbeDistance = 0.83f;
    [SerializeField] private Transform[] lanePoints;
    [SerializeField] private float laneOffset;
    [SerializeField, Min(0f)] private float driveForceScale = 1f;
    [Header("Shifting")]
    [SerializeField] private DragTransmission transmission = new DragTransmission();
    [Tooltip("Optional engine torque in newton-metres by RPM. Leave empty to use the speed-based drive force.")]
    [SerializeField] private AnimationCurve engineTorque;
    [SerializeField, Range(0.5f, 1f)] private float drivelineEfficiency = 0.82f;
    [SerializeField, Min(0f)] private float launchClutchRpm;
    [SerializeField, Range(0.1f, 0.5f)] private float frontDriveShare = 0.35f;
    [SerializeField, Range(0.4f, 0.7f)] private float rearWeightShare = 0.57f;

    [Header("Body Animation")]
    [SerializeField] private Transform carBody;
    [SerializeField] private Collider roadSurface;
    [SerializeField] private Collider roadExtension;

    private Rigidbody body;
    private Vector3 bodyRestPosition;
    private float previousSpeed;
    private float longitudinalAcceleration;
    private float visualPitch;
    private DragCarPresentation presentation;
    private RoadSuspension suspension;
    private bool shiftRequested;
    private RaceFinalCourse finalCourse;
    private bool raceControlled;
    private float raceThrottle;
    private float raceBrake;
    private float launchGrip = -1f;
    private float nitrous;
    private float drivenSpeedExcess;
    private readonly RaceLaneChange laneChange = new();
    private float trafficBrake;
    private float impactTime = float.NegativeInfinity;
    private Vector3 prePhysicsVelocity;
    private float laneRoll;
    private float cornerSpeed, cornerCurvature;
    private float bendSlip, bendSlipAt = float.NegativeInfinity;
    private float plateSeverity, plateHitAt = float.NegativeInfinity;
    private readonly HashSet<WetRoadSection> wetRoads = new();
    private readonly WetRoadTraction wetTraction = new WetRoadTraction();
    private readonly (float slip, float spin, Vector3 point, Vector3 normal)[] launchTires =
        new (float, float, Vector3, Vector3)[4];

    internal float LongitudinalAcceleration => longitudinalAcceleration;
    internal Collider RoadSurface => roadSurface;
    internal Vector3 RacePosition => body.position;
    internal Vector3 RaceVelocity => body.linearVelocity;
    internal float LaneOffset => laneOffset;
    internal float HalfLength => transform.lossyScale.z * 0.5f;
    internal float HalfWidth => transform.lossyScale.x * 0.5f;
    internal bool ChangingLane => laneChange.Moving;
    internal float CurrentLaneOffset => laneChange.Offset;
    internal float TargetLaneOffset => laneChange.Target;
    internal float ImpactAge => Time.time - impactTime;
    internal float ImpactStrength { get; private set; }
    internal bool InTunnelTraffic { get; private set; }

    public float LaunchSlip { get; private set; }
    public float RoadWetness { get; private set; }
    public (float slip, float spin, Vector3 point, Vector3 normal) LaunchTire(int index) => launchTires[index];

    public DragTransmission Transmission => transmission;
    public bool NitrousActive => nitrous > 0f;
    public float BrakeInput { get; private set; }
    public float ThrottleInput { get; private set; }
    public Vector3 FrontPosition => body.position + body.rotation * Vector3.forward * (transform.lossyScale.z * 0.5f);
    public float SpeedMph => (body ? Mathf.Abs(Vector3.Dot(body.linearVelocity, body.rotation * Vector3.forward)) : 0f)
        * 2.2369363f;

    public void SetRaceInput(float throttle, float brake, bool shift, float burnoutGrip = -1f, float boost = 0f)
    {
        raceControlled = true;
        raceThrottle = throttle;
        raceBrake = brake;
        shiftRequested = shift;
        launchGrip = burnoutGrip;
        nitrous = boost;
    }

    internal void UseFinalCourse(RaceFinalCourse course) => finalCourse = course;

    internal void BeginLaneChange(float target, float duration, bool quick = false)
        => laneChange.Begin(laneChange.Offset, target, duration, quick);
    internal float PredictLaneOffset(float seconds) => laneChange.Predict(seconds);
    internal void SetTunnelTraffic(bool active) => InTunnelTraffic = active;

    internal void ApplyTrafficBrake(float brake) => trafficBrake = brake;

    internal void SetCornering(float speedLimit, float curvature)
    {
        cornerSpeed = speedLimit;
        cornerCurvature = curvature;
    }

    internal void CrossRoadworks(float safeMph)
    {
        float mph = SpeedMph;
        plateSeverity = Mathf.Sqrt(Mathf.InverseLerp(safeMph + 3f, safeMph + 29f, mph));
        if (plateSeverity <= 0f)
            return;

        plateHitAt = Time.time;
        float loadedSpeed = safeMph - 16f * plateSeverity;
        HitRaceObstacle(Mathf.Min(.60f, plateSeverity * (1f - loadedSpeed / mph)));
        ImpactStrength = Mathf.Min(ImpactStrength, .95f);
    }

    internal void SettleBendEntry(float speedLimit)
    {
        FindLane(out Vector3 forward, out _);
        float roadSpeed = Vector3.Dot(body.linearVelocity, forward);
        float excess = roadSpeed - speedLimit;
        float gripLoss = Mathf.InverseLerp(2.5f, 16f, excess);
        if (gripLoss > 0f)
        {
            bendSlip = gripLoss;
            bendSlipAt = Time.time;
            body.linearVelocity -= forward * gripLoss * (excess + 8.4f);
        }
    }

    internal void HitRaceObstacle(float speedLoss, bool useIncomingSpeed = false)
    {
        FindLane(out Vector3 forward, out _);
        Vector3 velocity = body.linearVelocity;
        float forwardSpeed = Vector3.Dot(velocity, forward);
        float incomingSpeed = useIncomingSpeed ? Vector3.Dot(prePhysicsVelocity, forward) : forwardSpeed;
        if (useIncomingSpeed)
        {
            // The solver has already exchanged momentum with the parked car. Use the incoming
            // speed for the gameplay penalty so the two losses don't compound unpredictably.
            Vector3 lateral = velocity - forward * forwardSpeed;
            body.linearVelocity = Vector3.ClampMagnitude(lateral, 3.5f) + forward * (Mathf.Max(0f, incomingSpeed) * (1f - speedLoss));
            body.angularVelocity *= 0.30f;
        }
        else
            body.linearVelocity = velocity - forward * (Mathf.Max(0f, forwardSpeed) * speedLoss);
        impactTime = Time.time;
        ImpactStrength = speedLoss / 0.17f;
    }

    internal void EnterWetRoad(WetRoadSection section) => wetRoads.Add(section);

    internal void ExitWetRoad(WetRoadSection section)
    {
        wetRoads.Remove(section);
        if (wetRoads.Count == 0)
        {
            RoadWetness = 0f;
            wetTraction.Reset();
            ClearLaunchTraction();
        }
    }

    private void OnDisable()
    {
        wetRoads.Clear();
        RoadWetness = 0f;
        wetTraction.Reset();
        ClearLaunchTraction();
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        laneChange.Reset(laneOffset);
        transmission.ConfigureShiftBands(engineTorque);
        presentation = GetComponent<DragCarPresentation>();
        if (carBody)
            bodyRestPosition = carBody.localPosition;
        if (roadSurface && carBody && presentation && presentation.HasTireCenters)
            suspension = new RoadSuspension(body, roadSurface, roadExtension, carBody, presentation);
        previousSpeed = Vector3.Dot(body.linearVelocity, transform.forward);
    }

    private void Update()
    {
        if (!raceControlled && Input.GetKeyDown(KeyCode.Space))
            shiftRequested = true;
    }

    private void FixedUpdate()
    {
        prePhysicsVelocity = body.linearVelocity;
        float speed = Vector3.Dot(body.linearVelocity, transform.forward);
        float acceleration = Mathf.Clamp((speed - previousSpeed) / Time.fixedDeltaTime, -13f, 13f);
        longitudinalAcceleration = Mathf.Lerp(longitudinalAcceleration, acceleration,
            1f - Mathf.Exp(-8f * Time.fixedDeltaTime));
        previousSpeed = speed;

        ThrottleInput = raceControlled ? raceThrottle : Input.GetKey(KeyCode.W) ? 1f : 0f;
        BrakeInput = raceControlled ? Mathf.Max(raceBrake, trafficBrake) : Input.GetKey(KeyCode.S) ? 1f : 0f;
        float drivelineSpeed = speed > 0.12f && raceThrottle > 0f ? speed + drivenSpeedExcess * 0.23f : speed;
        transmission.Step(drivelineSpeed, shiftRequested, Time.fixedDeltaTime,
            launchClutchRpm * ThrottleInput * (1f - BrakeInput), speed);
        shiftRequested = false;
        Drive(ThrottleInput, BrakeInput, Time.fixedDeltaTime);
        suspension?.Step(longitudinalAcceleration, BrakeInput, transmission.GearNumber, Time.fixedDeltaTime);
    }

    private void LateUpdate()
    {
        float desiredRoll = InTunnelTraffic ? Mathf.Clamp(-laneChange.SideAcceleration * 0.23f, -2.3f, 2.3f) : 0f;
        laneRoll = Mathf.Lerp(laneRoll, desiredRoll, 1f - Mathf.Exp(-9f * Time.deltaTime));
        float plateAge = Time.time - plateHitAt;
        float plateHop = plateAge < .55f
            ? Mathf.Sin(plateAge * 46f) * plateSeverity * (1f - plateAge / .55f)
            : 0f;
        if (suspension != null)
        {
            float fraction = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
            suspension.Present(fraction, presentation.BurnoutLoad, LaunchSlip, laneRoll, plateHop);
            return;
        }

        float weightTransfer = longitudinalAcceleration / 13f;
        float follow = 1f - Mathf.Exp(-9f * Time.deltaTime);
        visualPitch = Mathf.Lerp(visualPitch, -1.25f * weightTransfer, follow);
        if (carBody)
        {
            float load = presentation ? presentation.BurnoutLoad : 0f;
            float launchLoad = LaunchSlip * 1.35f;
            float shudder = Mathf.Sin(Time.time * 43f) * (load + launchLoad);
            carBody.localPosition = bodyRestPosition + Vector3.up * (0.021f * plateHop - 0.036f * launchLoad);
            carBody.localRotation = Quaternion.Euler(visualPitch - 0.65f * load - 0.9f * launchLoad + 0.40f * shudder + .65f * plateHop,
                0f, 0.28f * shudder + laneRoll);
        }
    }

    private void Drive(float throttle, float brake, float step)
    {
        Vector3 velocity = body.linearVelocity;
        body.AddForce(-aerodynamicDrag * velocity.magnitude * velocity);

        if (!Physics.Raycast(body.position, Vector3.down, out RaycastHit road, groundProbeDistance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || road.normal.y < 0.7f)
        {
            RoadWetness = 0f;
            wetTraction.Reset();
            ClearLaunchTraction();
            return;
        }

        laneChange.Step(step);
        FindLane(out Vector3 laneForward, out Vector3 center);
        Vector3 forward = Vector3.ProjectOnPlane(laneForward, road.normal).normalized;
        Vector3 right = Vector3.Cross(road.normal, forward);
        float speed = Vector3.Dot(velocity, forward);

        float baseForce = engineTorque != null && engineTorque.length > 0
            ? transmission.WheelForce(engineTorque.Evaluate(transmission.EngineRpm), drivelineEfficiency)
            : driveForce.Evaluate(Mathf.Max(0f, speed));
        float engine = throttle * (1f - brake) * transmission.DriveMultiplier
            * Mathf.Max(0f, baseForce) * driveForceScale * (1f + nitrous);
        float recoveryTime = Mathf.Lerp(0.45f, 0.93f, Mathf.Clamp01(ImpactStrength - 1f));
        engine *= Mathf.Lerp(0.32f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(ImpactAge / recoveryTime)));
        float plateRecovery = Mathf.Clamp01((Time.time - plateHitAt) / (2.35f + .35f * plateSeverity));
        engine *= 1f - .90f * plateSeverity * (1f - plateRecovery);
        float resistanceLimit = rollingResistance + brake * brakeForce;
        float slide = bendSlip * (1f - Mathf.Clamp01((Time.time - bendSlipAt) / 6.4f));
        engine *= 1f - .73f * slide;
        if (cornerSpeed > 0f)
        {
            float excess = Mathf.Max(0f, speed - cornerSpeed + 5.5f * slide - .20f);
            engine *= 1f - Mathf.Clamp01(excess / 2.5f) * .94f;
            resistanceLimit += body.mass * Mathf.Min(8.7f, 1.55f * excess);
        }
        if (InTunnelTraffic)
            resistanceLimit += body.mass * transmission.EngineBrakingAcceleration * (1f - throttle) * (1f - 0.65f * brake);
        float stop = -body.mass * (speed / step + Vector3.Dot(Physics.gravity, forward));
        float resistance = Mathf.Clamp(stop, -resistanceLimit, resistanceLimit);
        float offset = Vector3.Dot(center - body.position, right);
        float lateral = body.mass * (8f * offset + 5f * (laneChange.SideSpeed - Vector3.Dot(velocity, right))
            + laneChange.SideAcceleration + Mathf.Min(12f, cornerCurvature * speed * speed));

        float grip = launchGrip >= 0f
            ? Mathf.Lerp(Mathf.Min(gripAcceleration, Mathf.Lerp(burnoutGripRange.x, burnoutGripRange.y, launchGrip)), gripAcceleration,
                Mathf.InverseLerp(5f, 13f, speed))
            : gripAcceleration;
        RoadWetness = 0f;
        float roadGrip = 1f;
        foreach (WetRoadSection section in wetRoads)
        {
            if (!section)
                continue;
            float amount = section.WetnessAt(body.position);
            RoadWetness = Mathf.Max(RoadWetness, amount);
            roadGrip = Mathf.Min(roadGrip, Mathf.Lerp(1f, section.GripMultiplier, amount));
        }

        if (RoadWetness > 0f)
            engine = LimitWetForce(engine, gripAcceleration * roadGrip, speed, step, road);
        else if (launchGrip >= 0f && engine > 0f && speed < 15f && presentation && presentation.HasTireCenters)
        {
            wetTraction.Reset();
            engine = LimitLaunchForce(engine, grip, speed, step, road);
        }
        else
        {
            wetTraction.Reset();
            ClearLaunchTraction();
        }

        float tireGrip = Mathf.Lerp(grip, Mathf.Max(grip, brakingGripAcceleration), brake);
        Vector2 tireForce;
        if (RoadWetness > 0f)
        {
            // Dampness changes longitudinal traction, not the lane lock or steering stability.
            float wetGrip = Mathf.Lerp(grip, Mathf.Max(gripAcceleration * roadGrip, tireGrip * 0.75f), brake);
            tireForce = new Vector2(Mathf.Clamp(engine + resistance, -body.mass * wetGrip, body.mass * wetGrip),
                Mathf.Clamp(lateral, -body.mass * tireGrip, body.mass * tireGrip));
        }
        else if (laneChange.Quick)
        {
            // Reserve enough lateral grip to follow the brisk lane change under throttle or braking.
            float sideLimit = body.mass * Mathf.Max(tireGrip, 17.4f);
            float sideForce = Mathf.Clamp(lateral, -sideLimit, sideLimit);
            float lateralLoad = sideForce / sideLimit;
            float driveLimit = body.mass * tireGrip * Mathf.Sqrt(1f - 0.48f * lateralLoad * lateralLoad);
            tireForce = new Vector2(Mathf.Clamp(engine + resistance, -driveLimit, driveLimit), sideForce);
        }
        else
            tireForce = Vector2.ClampMagnitude(new Vector2(engine + resistance, lateral), body.mass * tireGrip);
        body.AddForce(forward * tireForce.x + right * tireForce.y);

        float desiredYaw = Mathf.Atan2(laneForward.x, laneForward.z) * Mathf.Rad2Deg;
        float turnSpeed = laneChange.Quick ? (laneChange.Predict(0.13f) - laneChange.Offset) / 0.13f : laneChange.SideSpeed;
        desiredYaw += Mathf.Clamp(Mathf.Atan2(turnSpeed, Mathf.Max(12f, speed)) * Mathf.Rad2Deg, -7f, 7f);
        float yawError = Mathf.DeltaAngle(body.rotation.eulerAngles.y, desiredYaw) * Mathf.Deg2Rad;
        float yaw = Vector3.Dot(body.angularVelocity, road.normal);
        float turnGain = laneChange.Quick ? 32f : 18f;
        float turnDamping = laneChange.Quick ? 7.5f : 6f;
        body.AddTorque(road.normal * Mathf.Clamp(turnGain * yawError - turnDamping * yaw, -7f, 7f), ForceMode.Acceleration);
    }

    private float LimitWetForce(float engine, float grip, float speed, float step, RaycastHit road)
    {
        float delivered = wetTraction.Step(engine, body.mass * grip, speed, step);
        float spin = wetTraction.SpinSpeed;
        LaunchSlip = spin / Mathf.Max(8f, Mathf.Max(0f, speed) + spin);
        drivenSpeedExcess = spin;
        if (!presentation || !presentation.HasTireCenters)
            return delivered;

        for (int tire = 0; tire < launchTires.Length; tire++)
        {
            if (tire < 2 && !presentation.FrontWheelsDriven)
            {
                launchTires[tire] = default;
                continue;
            }
            Vector3 wheel = presentation.TireCenter(tire).position;
            Vector3 point = wheel - road.normal * Vector3.Dot(wheel - road.point, road.normal);
            launchTires[tire] = (LaunchSlip, spin, point, road.normal);
        }
        return delivered;
    }

    private float LimitLaunchForce(float engine, float grip, float speed, float step, RaycastHit road)
    {
        bool allWheelDrive = presentation.FrontWheelsDriven;
        float rearLoad = rearWeightShare + Mathf.Clamp(longitudinalAcceleration * 0.018f, 0f, 0.13f);
        float hookSpeed = Mathf.Lerp(14.4f, 9.8f, launchGrip);
        float hook = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.8f, hookSpeed, speed));
        float response = 1f - Mathf.Exp(-25f * step);
        float delivered = 0f;
        LaunchSlip = drivenSpeedExcess = 0f;

        int firstDriven = allWheelDrive ? 0 : 2;
        for (int tire = firstDriven; tire < launchTires.Length; tire++)
        {
            Transform wheel = presentation.TireCenter(tire);
            Vector3 wheelPosition = wheel.position;
            Vector3 point;
            Vector3 normal;
            RaycastHit contact;
            if (suspension != null ? suspension.TryContact(tire, out contact)
                : Physics.Raycast(wheelPosition + Vector3.up * 0.19f, Vector3.down, out contact,
                    0.98f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                    contact.normal.y >= 0.7f && contact.rigidbody != body)
            {
                point = contact.point;
                normal = contact.normal;
            }
            else
            {
                // The presentation wheels can sit inside the chassis collider at the grid.
                // Use the verified road plane when a wheel probe misses within suspension reach.
                normal = road.normal;
                float height = Vector3.Dot(wheelPosition - road.point, normal);
                if (height < -0.35f || height > 0.64f)
                {
                    launchTires[tire] = default;
                    continue;
                }
                point = wheelPosition - normal * height;
            }

            bool rear = tire >= 2;
            float axleLoad = rear ? rearLoad : 1f - rearLoad;
            float axleDrive = allWheelDrive ? (rear ? 1f - frontDriveShare : frontDriveShare) : 1f;
            float capacity = body.mass * grip * axleLoad * (allWheelDrive ? 0.5f : 0.5f / 0.57f);
            float demand = axleDrive * 0.5f * engine;
            float overload = Mathf.Clamp01((demand / Mathf.Max(1f, capacity) - 0.77f) * 1.9f);
            float spinTarget = overload * hook * Mathf.Lerp(5.7f, 4.3f, launchGrip);
            float spin = Mathf.Lerp(launchTires[tire].spin, spinTarget, response);
            float slip = spin / Mathf.Max(3.5f, Mathf.Max(0f, speed) + spin);
            float tractionLoss = Mathf.SmoothStep(0f, 0.18f, Mathf.InverseLerp(0.12f, 0.64f, slip));
            delivered += Mathf.Min(demand, capacity * (1f - tractionLoss));
            launchTires[tire] = (slip, spin, point, normal);
            LaunchSlip = Mathf.Max(LaunchSlip, slip);
            drivenSpeedExcess += spin;
        }

        drivenSpeedExcess /= allWheelDrive ? 4f : 2f;
        return Mathf.Lerp(engine, delivered, hook);
    }

    private void ClearLaunchTraction()
    {
        if (LaunchSlip <= 0f && drivenSpeedExcess <= 0f)
            return;
        LaunchSlip = drivenSpeedExcess = 0f;
        System.Array.Clear(launchTires, 0, launchTires.Length);
    }

    private void FindLane(out Vector3 forward, out Vector3 center)
        => SampleLane(body.position, laneChange.Offset, out forward, out center);

    internal void SampleLane(Vector3 at, float offset, out Vector3 forward, out Vector3 center)
    {
        if (finalCourse && finalCourse.TrySampleLane(at, offset, out forward, out center))
            return;
        forward = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Vector3.up).normalized;
        center = at;
        if (lanePoints == null || lanePoints.Length < 2)
            return;

        float bestDistance = float.PositiveInfinity;
        Vector3 position = Vector3.ProjectOnPlane(at, Vector3.up);
        for (int i = lanePoints.Length - 2; i >= 0; i--)
        {
            Vector3 start = Vector3.ProjectOnPlane(lanePoints[i].position, Vector3.up);
            Vector3 delta = Vector3.ProjectOnPlane(lanePoints[i + 1].position, Vector3.up) - start;
            float length = delta.magnitude;
            if (length < 0.01f)
                continue;

            Vector3 direction = delta / length;
            start += Vector3.Cross(Vector3.up, direction) * offset;
            float progress = Mathf.Clamp01(Vector3.Dot(position - start, delta) / delta.sqrMagnitude);
            Vector3 candidate = start + delta * progress;
            float distance = (candidate - position).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                forward = direction;
                center = candidate;
            }
        }
    }
}


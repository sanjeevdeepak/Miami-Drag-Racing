using System.Collections.Generic;
using UnityEngine;

internal sealed class TunnelTrafficVehicle : MonoBehaviour
{
    private const float ParkingDistance = 71f;
    private const float TurnSpeed = 12.7f;
    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    private MaterialPropertyBlock lightProperties;
    private TunnelTraffic traffic;
    private Rigidbody body;
    private float lane;
    private float cruiseSpeed;
    private float recoverUntil;
    private float playerImpactAt = float.NegativeInfinity;
    private float rivalImpactAt = float.NegativeInfinity;
    private float serviceDistance;
    private bool onServiceRoad;
    private bool braking;
    private AudioSource roadVoice;
    private AudioSource impactVoice;
    private AudioClip impactClip;
    private List<Transform> wheels;
    private Renderer[] tailLights;
    private Light headlightBeam;

    internal float Z => body.position.z;
    internal float Speed => Mathf.Max(0f, body.linearVelocity.z);
    internal float HomeLane => lane;
    internal bool OnServiceRoad => onServiceRoad;
    internal bool HasClearedRaceLanes => onServiceRoad && Mathf.Abs(Offset - lane) > 4.8f;
    internal float GridZ { get; private set; }
    internal float ServiceDistance => serviceDistance;
    internal float HalfWidth { get; private set; }
    internal float HalfLength { get; private set; }

    internal void Initialize(TunnelTraffic owner, Vector3 size, float mass, float offset, float speed,
        List<Transform> rotatingWheels, Renderer[] lights, AudioClip loop, AudioClip impact, Light beam)
    {
        traffic = owner;
        lane = offset;
        cruiseSpeed = speed;
        GridZ = transform.position.z;
        HalfWidth = size.x * .5f;
        HalfLength = size.z * .5f;
        wheels = rotatingWheels;
        tailLights = lights;
        headlightBeam = beam;
        impactClip = impact;
        lightProperties = new MaterialPropertyBlock();

        var collider = gameObject.AddComponent<BoxCollider>();
        collider.center = new Vector3(0f, size.y * .51f, 0f);
        collider.size = size;
        body = gameObject.AddComponent<Rigidbody>();
        body.mass = mass;
        // The original road is flat. Yaw and planar movement remain dynamic on impact.
        body.useGravity = false;
        body.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.angularDamping = 1.25f;
        body.centerOfMass = new Vector3(0f, size.y * .37f, 0f);
        body.linearVelocity = transform.forward * speed;

        roadVoice = MakeVoice();
        if (loop)
        {
            roadVoice.clip = loop;
            roadVoice.loop = true;
            roadVoice.volume = .10f;
            roadVoice.pitch = Mathf.Lerp(1.11f, .76f, Mathf.InverseLerp(1600f, 4300f, mass));
            roadVoice.Play();
        }
        impactVoice = MakeVoice();
        impactVoice.spatialBlend = .65f;
        SetBrakeLamps(false);
    }

    internal float Offset => body.position.x - TunnelTraffic.CenterRightX;

    internal void Predict(float seconds, out float offset, out float z, out float width, out float length)
    {
        Vector3 facing = body.rotation * Vector3.forward;
        if (onServiceRoad)
        {
            Vector3 now = TunnelTraffic.ServicePoint(lane, serviceDistance);
            float distance = serviceDistance + body.linearVelocity.magnitude * seconds * TunnelTraffic.ServiceRate(lane, serviceDistance);
            Vector3 next = TunnelTraffic.ServicePoint(lane, distance);
            Vector3 position = next + (body.position - now) * Mathf.Exp(-2f * seconds);
            offset = position.x - TunnelTraffic.CenterRightX;
            z = position.z;
            Vector3 tangent = (TunnelTraffic.ServicePoint(lane, distance + 1f) - next).normalized;
            facing = Vector3.Lerp(facing, tangent, 1f - Mathf.Exp(-4f * seconds)).normalized;
        }
        else
        {
            offset = lane + (Offset - lane) * Mathf.Exp(-2.8f * seconds)
                + body.linearVelocity.x * seconds * Mathf.Exp(-3f * seconds);
            z = Z + Speed * seconds;
            facing = Vector3.Lerp(facing, Vector3.forward, 1f - Mathf.Exp(-6f * seconds)).normalized;
        }

        float across = Mathf.Abs(facing.x);
        float along = Mathf.Abs(facing.z);
        width = HalfWidth * along + HalfLength * across;
        length = HalfLength * along + HalfWidth * across;
    }

    internal void PredictForRace(float seconds, out float offset, out float z, out float width, out float length)
    {
        Predict(seconds, out offset, out z, out width, out length);
        if (seconds <= 0f || OnServiceRoad || Speed <= 0f)
            return;

        float timeToTurn = (TunnelTraffic.ServiceStart(lane) - Z) / Mathf.Max(1f, Speed);
        float timeInTurn = seconds - Mathf.Max(0f, timeToTurn);
        if (timeInTurn <= 0f)
            return;

        // Enter the turnout at its usual approach speed, even if the car is still on the straight.
        float distance = Mathf.Min(TurnSpeed, Speed) * timeInTurn * TunnelTraffic.ServiceRate(lane, 0f);
        Vector3 position = TunnelTraffic.ServicePoint(lane, distance);
        Vector3 heading = (TunnelTraffic.ServicePoint(lane, distance + .8f) - position).normalized;
        offset = position.x - TunnelTraffic.CenterRightX;
        z = position.z;
        width = HalfWidth * Mathf.Abs(heading.z) + HalfLength * Mathf.Abs(heading.x);
        length = HalfLength * Mathf.Abs(heading.z) + HalfWidth * Mathf.Abs(heading.x);
    }

    private AudioSource MakeVoice()
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.minDistance = 4f;
        source.maxDistance = 42f;
        source.dopplerLevel = .18f;
        return source;
    }

    private void FixedUpdate()
    {
        float exitStart = TunnelTraffic.ServiceStart(lane);
        if (onServiceRoad || Z >= exitStart)
        {
            onServiceRoad = true;
            DriveServiceRoad();
            return;
        }

        traffic.Route.SampleLane(body.position, lane, out Vector3 forward, out Vector3 center);
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        float x = Vector3.Dot(body.position - center, right);
        float speed = Vector3.Dot(body.linearVelocity, forward);
        float targetSpeed = Mathf.Min(cruiseSpeed, Mathf.Sqrt(TurnSpeed * TurnSpeed + 6f * (exitStart - Z)));
        targetSpeed = traffic.StaggeredSpeed(this, speed, targetSpeed);
        traffic.FindCivilianLeader(this, out float gap, out float leadSpeed);
        if (!float.IsPositiveInfinity(gap))
        {
            float targetGap = 4f + Mathf.Max(0f, speed) * .79f;
            targetSpeed = Mathf.Min(targetSpeed, Mathf.Max(0f, leadSpeed + (gap - targetGap) * .30f));
        }

        bool recovering = Time.fixedTime < recoverUntil;
        float longitudinal = Mathf.Clamp((targetSpeed - speed) * (recovering ? .65f : 1.5f), -6f, recovering ? 1.4f : 2.6f);
        float lateral = Mathf.Clamp(-x * (recovering ? 2.2f : 5.5f) - Vector3.Dot(body.linearVelocity, right) * 4.4f, -7f, 7f);
        body.AddForce(forward * longitudinal + right * lateral, ForceMode.Acceleration);
        Steer(forward, recovering);
        UpdateBraking(longitudinal);
    }

    private void DriveServiceRoad()
    {
        Vector3 center = TunnelTraffic.ServicePoint(lane, serviceDistance);
        Vector3 tangent = (TunnelTraffic.ServicePoint(lane, serviceDistance + .8f) - center).normalized;
        float speed = Vector3.Dot(body.linearVelocity, tangent);
        float stoppingRoom = Mathf.Min(ParkingDistance - serviceDistance,
            traffic.ServiceClearance(this, lane, serviceDistance) - 2f);
        float targetSpeed = Mathf.Min(TurnSpeed, Mathf.Sqrt(4.5f * Mathf.Max(0f, stoppingRoom)));
        Vector3 correction = Vector3.ClampMagnitude((center - body.position) * 3.5f, 5f);
        Vector3 acceleration = Vector3.ClampMagnitude((tangent * targetSpeed + correction - body.linearVelocity) * 4f, 11f);
        body.AddForce(acceleration, ForceMode.Acceleration);
        Steer((TunnelTraffic.ServicePoint(lane, serviceDistance + 2.8f) - center).normalized, false);
        UpdateBraking(Vector3.Dot(acceleration, tangent));
        float advance = Mathf.Max(0f, speed) * Time.fixedDeltaTime * TunnelTraffic.ServiceRate(lane, serviceDistance);
        serviceDistance += Mathf.Min(advance, Mathf.Max(0f, stoppingRoom));

        if (Mathf.Abs(Offset - lane) > 20f && IsOutOfView())
            traffic.Retire(this);
    }

    private bool IsOutOfView()
    {
        Camera camera = Camera.main;
        if (!camera)
            return false;

        bool left = true, right = true, behind = true, above = true, below = true;
        float extent = HalfWidth + HalfLength;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = body.position + new Vector3((i & 1) == 0 ? -extent : extent,
                (i & 2) == 0 ? 0f : 3.1f, (i & 4) == 0 ? -extent : extent);
            Vector3 viewport = camera.WorldToViewportPoint(corner);
            bool front = viewport.z > 0f;
            left &= front && viewport.x < -.06f;
            right &= front && viewport.x > 1.06f;
            above &= front && viewport.y > 1.06f;
            below &= front && viewport.y < -.06f;
            behind &= !front;
        }
        return left || right || above || below || behind;
    }

    private void Steer(Vector3 forward, bool recovering)
    {
        float targetYaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        float error = Mathf.DeltaAngle(body.rotation.eulerAngles.y, targetYaw) * Mathf.Deg2Rad;
        body.AddTorque(Vector3.up * Mathf.Clamp(error * (recovering ? 4.5f : 15f) - body.angularVelocity.y * 4.5f, -6f, 6f), ForceMode.Acceleration);
    }

    private void UpdateBraking(float longitudinal)
    {
        bool brake = longitudinal < -1.15f;
        if (brake != braking)
            SetBrakeLamps(brake);
    }

    private void Update()
    {
        // The lenses stay lit at distance. Nearby cars also cast real light on the road.
        headlightBeam.enabled = (body.position - traffic.Route.RacePosition).sqrMagnitude < 60f * 60f;
        float angle = body.linearVelocity.magnitude / .28f * Mathf.Rad2Deg * Time.deltaTime;
        foreach (Transform wheel in wheels)
            wheel.Rotate(Vector3.up, angle, Space.Self);
    }

    private void SetBrakeLamps(bool brake)
    {
        braking = brake;
        lightProperties.SetColor(EmissionColor, brake ? new Color(4.2f, .16f, .065f) : new Color(2.1f, .065f, .029f));
        foreach (Renderer lens in tailLights)
            lens.SetPropertyBlock(lightProperties);
    }

    private void OnCollisionEnter(Collision contact)
    {
        if (!contact.rigidbody || !contact.rigidbody.TryGetComponent(out CarController racer) || contact.contactCount == 0)
            return;

        bool player = racer == traffic.Route;
        float now = Time.fixedTime;
        if (now - (player ? playerImpactAt : rivalImpactAt) < .65f)
            return;
        Vector3 relative = contact.relativeVelocity;
        float closing = Mathf.Abs(Vector3.Dot(relative, contact.GetContact(0).normal));
        float headOn = relative.sqrMagnitude < .01f ? 0f : Mathf.Abs(Vector3.Dot(relative.normalized, transform.forward));
        float loss = ImpactLoss(closing, headOn, body.mass);
        if (loss <= 0f)
            return;

        if (player)
            playerImpactAt = now;
        else
            rivalImpactAt = now;
        racer.HitRaceObstacle(loss, useIncomingSpeed: true);
        recoverUntil = now + .35f;
        if (impactClip)
            impactVoice.PlayOneShot(impactClip, Mathf.Lerp(.11f, .80f, Mathf.InverseLerp(.035f, .36f, loss)));
    }

    internal static float ImpactLoss(float normalSpeed, float alignment, float mass)
    {
        if (normalSpeed < 1.25f)
            return 0f;
        float force = Mathf.InverseLerp(1.25f, 23f, normalSpeed);
        float weight = Mathf.Lerp(.85f, 1.28f, Mathf.InverseLerp(1400f, 4300f, mass));
        return Mathf.Min(.43f, (.022f + .34f * force) * Mathf.Lerp(.55f, 1f, alignment) * weight);
    }
}

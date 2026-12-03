using UnityEngine;

[RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
public sealed class RaceMergingCar : MonoBehaviour
{
    [SerializeField] private DragRace race;
    [SerializeField] private Renderer indicator;
    [SerializeField] private AudioClip impactSound;
    [SerializeField, Min(1f)] private float mergeEndZ = 806f;
    [SerializeField, Min(1f)] private float warningSeconds = 4.4f;
    [SerializeField, Min(1f)] private float pulloutSeconds = 3.05f;

    private const float SignalLead = 0.7f;
    private const float SpeedLoss = 0.41f;
    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    private MaterialPropertyBlock lamp;
    private Rigidbody body;
    private BoxCollider bumper;
    private AudioSource impactVoice;
    private Vector3 parked;
    private Vector3 pulloutStart;
    private Vector3 pulloutEnd;
    private Vector3 merged;
    private float pulloutLength;
    private float pulloutTravel;
    private float commandedSpeed;
    private float signalTime = float.PositiveInfinity;
    private bool pullingOut;
    private bool bothRacersPassed;
    private bool playerHit;
    private bool rivalHit;

    internal bool HasSignalled => !float.IsPositiveInfinity(signalTime);
    internal bool WasHit => playerHit || rivalHit;
    internal float ForwardSpeed => Mathf.Max(0f, body.linearVelocity.z);
    internal float RearZ => body.position.z - 2.7f;
    internal float ClearZ => WasHit ? body.position.z + 3.4f : Mathf.Max(merged.z, body.position.z) + 2.7f;

    private void Awake()
    {
        lamp = new MaterialPropertyBlock();
        body = GetComponent<Rigidbody>();
        bumper = GetComponent<BoxCollider>();
        impactVoice = gameObject.AddComponent<AudioSource>();
        impactVoice.playOnAwake = false;
        impactVoice.spatialBlend = 0.25f;
        impactVoice.dopplerLevel = 0f;
        impactVoice.minDistance = 5f;
        impactVoice.maxDistance = 50f;
        parked = body.position;
    }

    private void Start()
    {
        race.Player.SampleLane(new Vector3(parked.x + 3f, parked.y, mergeEndZ), race.Rival.LaneOffset,
            out Vector3 mergeForward, out merged);
        merged.y = parked.y;
        pulloutStart = parked + transform.forward * 6f;
        pulloutEnd = merged - mergeForward * 5.5f;
        pulloutLength = Vector3.Distance(parked, merged);
    }

    private void FixedUpdate()
    {
        float step = Time.fixedDeltaTime;
        if (WasHit)
        {
            Vector3 velocity = body.linearVelocity;
            Vector3 planar = new Vector3(velocity.x, 0f, velocity.z);
            planar = Vector3.MoveTowards(planar, Vector3.zero, 6.5f * step);
            body.linearVelocity = new Vector3(planar.x, velocity.y, planar.z);
            return;
        }

        if (race.IsStaging)
            return;

        CarController player = race.Player;
        float approachSpeed = Mathf.Max(0f, player.RaceVelocity.z);
        float distanceToCurb = parked.z - 2.7f - player.FrontPosition.z;
        float arrival = distanceToCurb / Mathf.Max(approachSpeed, 4f);
        if (!HasSignalled && arrival <= warningSeconds)
            signalTime = Time.fixedTime;
        if (!pullingOut)
        {
            // Recheck the Gallardo's approach after signalling, in case the player lifts or brakes.
            if (arrival > pulloutSeconds || Time.fixedTime - signalTime < SignalLead)
                return;
            pullingOut = true;
        }

        if (pulloutTravel >= pulloutLength && Passed(player) && Passed(race.Rival))
            bothRacersPassed = true;
        float citySpeed = Mathf.Clamp(approachSpeed * 0.38f, 3.2f, 6.6f);
        commandedSpeed = Mathf.MoveTowards(commandedSpeed, bothRacersPassed ? 0f : citySpeed, 4.2f * step);

        if (pulloutTravel < pulloutLength)
        {
            Vector3 target = Curve(pulloutTravel / pulloutLength);
            float nextTravel = pulloutTravel + commandedSpeed * step;
            pulloutTravel = Mathf.Min(nextTravel, pulloutLength);
            Vector3 next = Curve(pulloutTravel / pulloutLength);
            Vector3 exitDirection = (merged - pulloutEnd).normalized;
            next += exitDirection * (nextTravel - pulloutTravel);
            Steer((next - target) / step, target);
        }
        else
        {
            player.SampleLane(body.position, race.Rival.LaneOffset, out Vector3 forward, out Vector3 center);
            Steer(forward * commandedSpeed, center);
        }
    }

    private bool Passed(CarController car) => car.RacePosition.z - car.HalfLength > body.position.z + 3.4f;

    private void Steer(Vector3 motion, Vector3 target)
    {
        Vector3 error = Vector3.ProjectOnPlane(target - body.position, Vector3.up);
        Vector3 command = motion + Vector3.ClampMagnitude(error * 4f, 2f);
        command.y = body.linearVelocity.y;
        body.linearVelocity = command;
        if (motion.sqrMagnitude > 0.09f)
        {
            Quaternion heading = Quaternion.LookRotation(motion, Vector3.up);
            body.MoveRotation(Quaternion.RotateTowards(body.rotation, heading, 65f * Time.fixedDeltaTime));
        }
    }

    private Vector3 Curve(float t)
    {
        float rest = 1f - t;
        return rest * rest * rest * parked + 3f * rest * rest * t * pulloutStart
            + 3f * rest * t * t * pulloutEnd + t * t * t * merged;
    }

    private void Update()
    {
        if (!indicator)
            return;
        bool flash = HasSignalled && !WasHit && pulloutTravel < pulloutLength
            && Mathf.Repeat(Time.time - signalTime, 0.66f) < 0.34f;
        indicator.GetPropertyBlock(lamp);
        lamp.SetColor(EmissionColor, flash ? new Color(3.3f, 0.85f, 0.045f) : new Color(0.06f, 0.017f, 0.003f));
        indicator.SetPropertyBlock(lamp);
    }

    internal bool OccupiesLane(float lane, float leftLane)
    {
        if (!WasHit)
            return Mathf.Approximately(lane, leftLane);

        race.Player.SampleLane(body.position, lane, out _, out Vector3 center);
        return (new Vector2(body.position.x - center.x, body.position.z - center.z)).sqrMagnitude < 2.45f * 2.45f;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (race.IsStaging || !collision.rigidbody || !collision.rigidbody.TryGetComponent(out CarController car))
            return;
        if (car == race.Player && !playerHit)
            playerHit = true;
        else if (car == race.Rival && !rivalHit)
            rivalHit = true;
        else
            return;

        car.HitRaceObstacle(SpeedLoss, useIncomingSpeed: true);
        foreach (Collider racerCollider in car.GetComponentsInChildren<Collider>())
            Physics.IgnoreCollision(racerCollider, bumper);

        // Let the rigidbody carry the collision impulse. Limit the slide to a recoverable distance.
        Vector3 planar = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
        body.linearVelocity = Vector3.ClampMagnitude(planar, 23f);
        Vector3 contact = collision.GetContact(0).point - body.worldCenterOfMass;
        float yawKick = Vector3.Cross(contact, car.transform.forward).y * 0.85f;
        body.angularVelocity = Vector3.up * Mathf.Clamp(body.angularVelocity.y + yawKick, -2.5f, 2.5f);
        if (impactSound)
            impactVoice.PlayOneShot(impactSound, 0.9f);
    }
}

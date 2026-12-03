using UnityEngine;

[DefaultExecutionOrder(-50)]
public sealed class DragRace : MonoBehaviour
{
    [SerializeField] private CarController player;
    [SerializeField] private CarController rival;
    [SerializeField] private Transform startLine;
    [SerializeField] private Transform speedTrap;
    [SerializeField] private Transform finishLine;
    [SerializeField, Min(0f)] private float rivalSecondShiftEarlyRpm = 230f;
    [SerializeField, Min(0f)] private float rivalShiftLateRpm = 110f;
    [SerializeField, Range(0f, 1f)] private float rivalBurnout = 0.72f;
    [SerializeField, Min(0f)] private float rivalLaunchDelay;
    [SerializeField, Min(0f)] private float rivalBoostAfter;
    [SerializeField, Min(0f)] private float rivalNitrousPower = NitrousPower;
    [SerializeField, Min(0f)] private float rivalNitrousDuration = NitrousDuration;
    [SerializeField] private AudioClip replayConfirm;
    [SerializeField] private RaceTrafficCone trafficCone;
    [SerializeField] private RaceMergingCar mergingCar;
    [SerializeField] private TunnelTraffic tunnelTraffic;
    [SerializeField] private Transform finishMarshal;
    [SerializeField] private RaceFinalCourse finalCourse;
    [SerializeField] private bool showOpeningCard;

    private enum Phase { Burnout, Racing, Opening }

    private sealed class Entry
    {
        public readonly CarController Car;
        public float PreviousDistance;
        public float PreviousFinishMeasure;
        public float PreviousMph;
        public float? TrapMph;
        public float? FinishTime;
        public float? LaunchTime;
        public bool UsedNitrous;
        public float NitrousRemaining;
        public float NitrousCapacity;
        public float FinalChargeAt = float.PositiveInfinity;
        public bool UsedFinalCharge;
        public bool FinalBoosting;
        public bool RoadworksCrossed;
        public bool BendCrossed;
        public bool InBend;
        public bool FinalGauntletStarted;
        public int FinalObstacleHits;
        public bool HasFinalCharge => !UsedFinalCharge && !float.IsPositiveInfinity(FinalChargeAt);
        public bool HasRaceCharge => TrapMph.HasValue && !UsedNitrous;

        public Entry(CarController car) => Car = car;
    }

    public const float CountdownDuration = 3f;
    public const float GoDisplayDuration = 0.68f;
    private const float NitrousDuration = 1.25f;
    private const float NitrousPower = 0.34f;
    private const float LaneLessonSeconds = 3.1f;

    private Entry playerEntry;
    private Entry rivalEntry;
    private Phase phase;
    private float phaseTime;
    private float burnoutTimeInBand;
    private bool burnoutStarted;
    private bool waitForThrottleRelease;
    private float burnoutVisualThrottleUntil;
    private bool throttleHeld;
    private bool brakeHeld;
    private bool throttlePressed;
    private bool shiftPressed;
    private bool nitrousPressed;
    private float? requestedLane;
    private float laneRequestedAt;
    private float laneLessonAt = float.PositiveInfinity;
    private float nextTunnelRivalMerge;
    private bool rivalCoasting;
    private bool roadworksNoticeShown;
    private bool bendNoticeShown;
    private float trapDistance;
    private bool replayArmed;
    private bool reloading;
    internal bool IsOpening => phase == Phase.Opening;
    internal bool IsStaging => phase != Phase.Racing;
    public bool IsBurnout => phase == Phase.Burnout;
    private float RenderPhaseTime => phaseTime + Mathf.Clamp(Time.time - Time.fixedTime, 0f, Time.fixedDeltaTime);
    public float CountdownProgress => phase == Phase.Racing ? 1f
        : burnoutStarted ? Mathf.Clamp01(RenderPhaseTime / CountdownDuration) : 0f;
    public float GoAge => phase == Phase.Racing ? RenderPhaseTime : float.PositiveInfinity;
    public int CountdownBeat => IsBurnout && burnoutStarted
        ? 3 - Mathf.Min(2, Mathf.FloorToInt(phaseTime + 0.0001f))
        : GoAge < GoDisplayDuration ? 0 : -1;
    public float CountdownBeatAge => IsBurnout && burnoutStarted
        ? Mathf.Clamp01(RenderPhaseTime - (3 - CountdownBeat)) : GoAge;
    public float BurnoutRpm { get; private set; }
    public Vector2 BurnoutBand => new Vector2(0.57f, 0.73f) * player.Transmission.RedlineRpm;
    public bool InBurnoutBand => BurnoutRpm >= BurnoutBand.x && BurnoutRpm <= BurnoutBand.y;

    public float BurnoutVisualDemand(CarController car)
    {
        if (!IsBurnout)
            return 0f;
        if (car == player)
            return phaseTime < burnoutVisualThrottleUntil
                ? Mathf.Lerp(0.32f, 1f, Mathf.InverseLerp(900f, car.Transmission.RedlineRpm, BurnoutRpm))
                : 0f;
        if (car != rival || !burnoutStarted)
            return 0f;

        float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.04f, 0.52f, phaseTime));
        float settle = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.65f, CountdownDuration, phaseTime));
        return rise * settle * (0.68f + 0.12f * Mathf.Sin(phaseTime * 7f));
    }

    internal CarController Player => player;
    internal CarController Rival => rival;
    internal float FinishCheerAge => HasWinner
        ? Mathf.Max(0f, RenderPhaseTime - Mathf.Min(playerEntry.FinishTime ?? float.PositiveInfinity,
            rivalEntry.FinishTime ?? float.PositiveInfinity))
        : float.PositiveInfinity;
    internal bool PlayerFinished => playerEntry?.FinishTime.HasValue == true;
    internal bool ResultReady => PlayerFinished;
    public bool CanShowShiftCue => phase == Phase.Racing && !PlayerFinished;
    public bool HasWinner => playerEntry?.FinishTime.HasValue == true || rivalEntry?.FinishTime.HasValue == true;
    public bool PlayerWon => HasWinner && (playerEntry.FinishTime ?? float.PositiveInfinity) <=
        (rivalEntry.FinishTime ?? float.PositiveInfinity);
    public bool NitrousSpent => playerEntry != null && (playerEntry.UsedNitrous || playerEntry.UsedFinalCharge);
    public bool NitrousAvailable => !PlayerFinished && playerEntry != null && playerEntry.NitrousRemaining <= 0f
        && (playerEntry.HasRaceCharge || playerEntry.HasFinalCharge);
    public float NitrousGaugeCharge => NitrousAvailable ? 1f
        : playerEntry?.NitrousRemaining > 0f ? playerEntry.NitrousRemaining / playerEntry.NitrousCapacity : 0f;

    internal (string heading, string action) ChallengeCue
    {
        get
        {
            if (playerEntry == null || PlayerFinished || IsOpening)
                return default;
            if (IsBurnout)
                return burnoutStarted ? default : ("BURNOUT", "W — START BURNOUT");
            if (GoAge <= GoDisplayDuration)
                return default;

            var roadCue = FinalInstruction();
            if (roadCue.action != null)
                return roadCue;
            if (!player.InTunnelTraffic && tunnelTraffic)
            {
                float distance = tunnelTraffic.DistanceToEntrance(player);
                if (distance > 0f && phaseTime - laneLessonAt >= 0f && phaseTime - laneLessonAt < LaneLessonSeconds)
                    return ("LANE CHANGE", "A — LEFT / D — RIGHT");
                if (distance is > 0f and < 160f && player.SpeedMph > 74f)
                    return ("TUNNEL AHEAD", "S — BRAKE FOR TUNNEL");
            }
            return player.Transmission.ShouldUpshift ? ("UPSHIFT", "SPACE — UPSHIFT") : default;
        }
    }

    private (string heading, string action) FinalInstruction()
    {
        if (!finalCourse)
            return default;

        if (!playerEntry.RoadworksCrossed && roadworksNoticeShown
            && (player.SpeedMph > RaceFinalCourse.PlateLimitMph || !player.Transmission.ShouldUpshift))
            return ("ROADWORKS AHEAD", "S — BRAKE TO 55 MPH");
        if (!playerEntry.BendCrossed && bendNoticeShown)
        {
            float distance = finalCourse.ToBend(player.RacePosition);
            float speed = player.SpeedMph / RaceFinalCourse.MphPerMps;
            float approach = RaceFinalCourse.SafeApproach(finalCourse.BendSpeed(player.TargetLaneOffset),
                distance - 16f, 5f);
            if (speed > approach)
                return ("BEND AHEAD", "S — BRAKE FOR BEND");
            if (!player.Transmission.ShouldUpshift)
                return ("BEND AHEAD", "BEND — LEFT WIDE / RIGHT INSIDE");
        }
        if (playerEntry.InBend && player.SpeedMph >
            finalCourse.BendSpeed(player.CurrentLaneOffset) * RaceFinalCourse.MphPerMps)
            return ("SWEEPING BEND", "S — BRAKE");
        return default;
    }

    private static float BrakeNotice(float speed, float target, float minimum, float maximum)
        => Mathf.Clamp(2f * speed + Mathf.Max(0f, speed * speed - target * target) / 16f, minimum, maximum);

    private void UpdateDrivingNotices()
    {
        if (PlayerFinished || player.InTunnelTraffic)
            return;

        // Teach lane changes once, on the approach to the first cone, well before the tunnel.
        if (float.IsPositiveInfinity(laneLessonAt) && tunnelTraffic)
        {
            float distance = tunnelTraffic.DistanceToEntrance(player);
            if (distance > 0f && (trafficCone
                ? ConeDistance <= trafficCone.ApproachDistance : distance <= 430f))
                laneLessonAt = phaseTime;
        }

        if (!finalCourse)
            return;

        Vector3 position = player.RacePosition;
        float speed = player.SpeedMph / RaceFinalCourse.MphPerMps;
        if (!playerEntry.RoadworksCrossed)
            roadworksNoticeShown |= finalCourse.ToRoadworks(position) <=
                BrakeNotice(speed, RaceFinalCourse.PlateLimitMph / RaceFinalCourse.MphPerMps, 145f, 230f);
        else if (!playerEntry.BendCrossed)
            bendNoticeShown |= finalCourse.ToBend(position) <= BrakeNotice(speed, finalCourse.BendSpeed(0f), 140f, 205f);
    }

    private void Awake()
    {
        phase = showOpeningCard ? Phase.Opening : Phase.Burnout;
        playerEntry = new Entry(player);
        rivalEntry = new Entry(rival);
        trapDistance = DistanceFromStart(speedTrap.position);
        player.UseFinalCourse(finalCourse);
        rival.UseFinalCourse(finalCourse);
        BurnoutRpm = player.Transmission.EngineRpm;
        HoldCars();
    }

    private void Start()
    {
        if (IsOpening && !RaceTitleScreen.HasStarted && !RaceTransition.IsActive)
            RaceTitleScreen.Show(() => RaceTransition.Reveal(RaceTitleScreen.Close, replayConfirm));
    }

    private void Update()
    {
        if (RaceTransition.IsActive || RaceTitleScreen.IsVisible)
            return;

        if (IsOpening)
        {
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                waitForThrottleRelease = Input.GetKey(KeyCode.W);
                phase = Phase.Burnout;
            }
            return;
        }

        throttleHeld = Input.GetKey(KeyCode.W);
        brakeHeld = Input.GetKey(KeyCode.S);
        throttlePressed |= Input.GetKeyDown(KeyCode.W);
        if (waitForThrottleRelease)
        {
            waitForThrottleRelease = throttleHeld;
            throttleHeld = throttlePressed = false;
        }
        shiftPressed |= Input.GetKeyDown(KeyCode.Space);
        bool pressed = Input.GetKeyDown(KeyCode.E);
        if (PlayerFinished)
        {
            nitrousPressed = false;
            HandleReplay(pressed, Input.GetKey(KeyCode.E));
        }
        else
        {
            nitrousPressed |= pressed;
            if (!IsBurnout)
            {
                bool left = Input.GetKeyDown(KeyCode.A);
                bool right = Input.GetKeyDown(KeyCode.D);
                if (left != right)
                {
                    float target = left ? rival.LaneOffset : player.LaneOffset;
                    if (!Mathf.Approximately(target, player.TargetLaneOffset))
                    {
                        requestedLane = target;
                        laneRequestedAt = phaseTime;
                    }
                }
            }
        }
    }

    private void FixedUpdate()
    {
        float step = Time.fixedDeltaTime;
        if (phase == Phase.Racing)
        {
            phaseTime += step;
            SampleGates(playerEntry, step);
            SampleGates(rivalEntry, step);
        }
        else if (IsBurnout)
        {
            AdvanceStaging(step);
        }

        if (phase == Phase.Racing)
        {
            UpdateDrivingNotices();
            UpdateCornering(playerEntry);
            UpdateCornering(rivalEntry);
            UpdateLanes();
            DriveCars(step);
        }

        throttlePressed = shiftPressed = nitrousPressed = false;
    }

    internal void CrossFinalGate(CarController car, RaceCourseGate.Section section)
    {
        if (!finalCourse || phase != Phase.Racing)
            return;
        Entry entry = car == player ? playerEntry : car == rival ? rivalEntry : null;
        if (entry == null || entry.FinishTime.HasValue)
            return;

        switch (section)
        {
            case RaceCourseGate.Section.Roadworks when !entry.RoadworksCrossed:
                entry.RoadworksCrossed = true;
                car.CrossRoadworks(RaceFinalCourse.PlateLimitMph);
                break;
            case RaceCourseGate.Section.BendEntry when !entry.BendCrossed:
                entry.BendCrossed = entry.InBend = true;
                car.SettleBendEntry(finalCourse.BendSpeed(car.CurrentLaneOffset));
                break;
            case RaceCourseGate.Section.BendExit:
                entry.InBend = false;
                car.SetCornering(0f, 0f);
                break;
            case RaceCourseGate.Section.FinalNitrous when float.IsPositiveInfinity(entry.FinalChargeAt):
                entry.FinalChargeAt = phaseTime;
                break;
            case RaceCourseGate.Section.FinalGauntlet:
                entry.FinalGauntletStarted = true;
                break;
        }
    }

    internal void HitFinalObstacle(CarController car, int obstacle)
    {
        Entry entry = car == player ? playerEntry : car == rival ? rivalEntry : null;
        if (entry == null || !entry.FinalGauntletStarted || entry.FinishTime.HasValue || obstacle < 0 || obstacle > 2)
            return;

        int hit = 1 << obstacle;
        if ((entry.FinalObstacleHits & hit) != 0)
            return;
        entry.FinalObstacleHits |= hit;
        car.HitRaceObstacle(.36f + .04f * obstacle);
    }

    private void UpdateCornering(Entry entry)
    {
        if (!entry.InBend)
            return;
        CarController car = entry.Car;
        if (entry.FinishTime.HasValue || finalCourse.PastBend(car.RacePosition))
            entry.InBend = false;
        car.SetCornering(entry.InBend ? finalCourse.BendSpeed(car.CurrentLaneOffset) : 0f,
            entry.InBend ? finalCourse.Curvature(car.RacePosition, car.CurrentLaneOffset) : 0f);
    }

    internal void SetTunnelMode(CarController car, bool entering) => car.SetTunnelTraffic(entering);

    private float ConeDistance => Vector3.Dot(trafficCone.transform.position - player.FrontPosition, startLine.forward);

    private void UpdateLanes()
    {
        bool tunnelLaneRules = UsesTunnelLanes(player);
        if (PlayerFinished || (tunnelLaneRules && player.ChangingLane)
            || phaseTime - laneRequestedAt > (tunnelLaneRules ? 0.12f : 0.22f))
            requestedLane = null;

        player.ApplyTrafficBrake(0f);
        rival.ApplyTrafficBrake(0f);
        player.SampleLane(player.RacePosition, player.CurrentLaneOffset, out Vector3 playerForward, out _);
        rival.SampleLane(rival.RacePosition, rival.CurrentLaneOffset, out Vector3 rivalForward, out _);
        Vector3 forward = (playerForward + rivalForward).normalized;
        float gap = Vector3.Dot(player.RacePosition - rival.RacePosition, forward);
        float playerSpeed = Vector3.Dot(player.RaceVelocity, playerForward);
        float rivalSpeed = Vector3.Dot(rival.RaceVelocity, rivalForward);
        float bumperDistance = player.HalfLength + rival.HalfLength;
        float playerDuration = LaneDuration(player, playerSpeed);
        if (!player.ChangingLane && requestedLane is float target)
        {
            if (Mathf.Approximately(target, player.CurrentLaneOffset))
                requestedLane = null;
            else if (CanChangeLane(player, rival, target, playerDuration, gap, playerSpeed - rivalSpeed, bumperDistance))
            {
                player.BeginLaneChange(target, playerDuration, quick: true);
                requestedLane = null;
            }
            else if (tunnelLaneRules || MarshalBlocksMerge(player, playerDuration))
            {
                requestedLane = null;
            }
        }

        float rivalBrake = 0f;
        rivalCoasting = false;
        if (!rivalEntry.FinishTime.HasValue)
        {
            float duration = LaneDuration(rival, rivalSpeed);
            rivalBrake = tunnelTraffic && UsesTunnelLanes(rival)
                ? DriveTunnelRival(rivalSpeed, duration)
                : finalCourse && finalCourse.IsApproaching(rival.RacePosition)
                    ? DriveFinalRival(rivalSpeed, duration, -gap, rivalSpeed - playerSpeed, bumperDistance)
                    : DriveOutdoorRival(rivalSpeed, duration, -gap, rivalSpeed - playerSpeed, bumperDistance);
        }

        // During a swap, apply following distance only once the physical cars can overlap laterally.
        Vector3 across = Vector3.Cross(Vector3.up, forward);
        if (Mathf.Abs(Vector3.Dot(player.RacePosition - rival.RacePosition, across)) < player.HalfWidth + rival.HalfWidth + .20f)
        {
            if (gap >= 0f)
                rivalBrake = Mathf.Max(rivalBrake, RaceLaneChange.FollowingBrake(gap - bumperDistance - 0.6f, rivalSpeed - playerSpeed, rivalSpeed));
            else
                player.ApplyTrafficBrake(RaceLaneChange.FollowingBrake(-gap - bumperDistance - 0.6f, playerSpeed - rivalSpeed, playerSpeed));
        }
        rival.ApplyTrafficBrake(rivalBrake);
    }

    private float OppositeLane(float offset)
        => Mathf.Abs(offset - player.LaneOffset) < Mathf.Abs(offset - rival.LaneOffset) ? rival.LaneOffset : player.LaneOffset;

    private bool UsesTunnelLanes(CarController car)
        => car.InTunnelTraffic || (tunnelTraffic && tunnelTraffic.IsClearingExit(car));

    private float LaneDuration(CarController car, float speed) => UsesTunnelLanes(car)
        ? RaceLaneChange.TunnelDurationAt(speed) : car == player
            ? RaceLaneChange.PlayerDurationAt(speed) : RaceLaneChange.DurationAt(speed);

    private bool CanChangeLane(CarController car, CarController other, float target, float duration,
        float gap, float separation, float bumperDistance)
        => !MarshalBlocksMerge(car, duration) && (tunnelTraffic && tunnelTraffic.Active
            && UsesTunnelLanes(car) ? tunnelTraffic.CanMerge(car, other, target, duration)
            : RaceLaneChange.HasMergeGap(gap, separation, duration, bumperDistance));

    private bool MarshalBlocksMerge(CarController car, float duration)
    {
        if (!finishMarshal)
            return false;

        // Reserve the centerline only while a merge could sweep through the marshal's position.
        Vector3 forward = finishLine.forward;
        Vector3 across = Vector3.Cross(Vector3.up, forward);
        if (Mathf.Abs(Vector3.Dot(finishMarshal.position - finishLine.position, across)) > 1.75f + car.HalfWidth + .6f)
            return false;
        float distance = Vector3.Dot(finishMarshal.position - car.RacePosition, forward);
        return distance >= -car.HalfLength - 2f
            && distance <= Vector3.Dot(car.RaceVelocity, forward) * (duration + .27f) + car.HalfLength + 10f;
    }

    private float DriveFinalRival(float speed, float duration, float gap, float separation, float bumpers)
    {
        Vector3 position = rival.RacePosition;
        float pace = float.PositiveInfinity;
        if (!rivalEntry.RoadworksCrossed)
        {
            float distance = finalCourse.ToRoadworks(position) - rival.HalfLength - 7f;
            pace = RaceFinalCourse.SafeApproach((RaceFinalCourse.PlateLimitMph - 1.6f) / RaceFinalCourse.MphPerMps, distance, 5.3f);
        }
        else if (!rivalEntry.BendCrossed)
        {
            float distance = finalCourse.ToBend(position);
            if (distance < 110f && distance > 26f && !rival.ChangingLane
                && !Mathf.Approximately(rival.CurrentLaneOffset, rival.LaneOffset)
                && CanChangeLane(rival, player, rival.LaneOffset, duration, gap, separation, bumpers))
                rival.BeginLaneChange(rival.LaneOffset, duration);
            pace = RaceFinalCourse.SafeApproach(finalCourse.BendSpeed(rival.TargetLaneOffset) - .9f,
                distance - rival.HalfLength - 7f, 4.8f);
        }
        else if (rivalEntry.InBend)
            pace = finalCourse.BendSpeed(rival.CurrentLaneOffset) - .65f;
        else
        {
            var obstacle = finalCourse.NextObstacle(rival.FrontPosition);
            float lane = rival.CurrentLaneOffset;
            if (obstacle.index >= 0 && obstacle.distance < speed * (duration + 1.1f) + 24f)
            {
                bool inBlockedLane = (rival.TargetLaneOffset < -1f) == obstacle.blocksLeft;
                if (inBlockedLane && !rival.ChangingLane)
                {
                    float openLane = obstacle.blocksLeft ? player.LaneOffset : rival.LaneOffset;
                    if (CanChangeLane(rival, player, openLane, duration, gap, separation, bumpers))
                        rival.BeginLaneChange(openLane, duration, quick: true);
                    else
                        pace = RaceFinalCourse.SafeApproach(8f, obstacle.distance - 9f, 6.8f);
                }
            }
            else if (obstacle.index < 0 && !rival.ChangingLane && !player.ChangingLane
                && Mathf.Abs(lane - player.CurrentLaneOffset) < .7f && gap < -bumpers
                && -gap < 14f + speed * 1.3f && separation > 1.4f)
            {
                float openLane = OppositeLane(lane);
                if (CanChangeLane(rival, player, openLane, duration, gap, separation, bumpers))
                    rival.BeginLaneChange(openLane, duration, quick: true);
            }
        }

        rivalCoasting = speed >= pace - .35f;
        return Mathf.Clamp01((speed - pace) / 4.2f);
    }

    private float DriveOutdoorRival(float speed, float duration, float raceGap, float relativeSpeed, float bumperDistance)
    {
        float lookout = Mathf.Max((duration + 1.25f) * speed, speed * speed / 14f + 21f);
        bool blocked = TryHazard(rival.CurrentLaneOffset, lookout, out float gap, out float leadSpeed);
        float destination = blocked ? OppositeLane(rival.CurrentLaneOffset) : OppositeLane(player.CurrentLaneOffset);
        if (!player.ChangingLane && !rival.ChangingLane && !Mathf.Approximately(destination, rival.CurrentLaneOffset)
            && !TryHazard(destination, speed * (duration + 1.15f), out _, out _)
            && CanChangeLane(rival, player, destination, duration, raceGap, relativeSpeed, bumperDistance))
        {
            rival.BeginLaneChange(destination, duration);
        }
        float hazardBrake = blocked ? RaceLaneChange.FollowingBrake(gap - 2f, speed - leadSpeed, speed) : 0f;
        float distance = tunnelTraffic ? tunnelTraffic.DistanceToEntrance(rival) : float.PositiveInfinity;
        if (distance is > 0f and < 360f)
        {
            float approachPace = RaceFinalCourse.SafeApproach(37.2f, distance - 9f, 4.65f);
            rivalCoasting = speed > approachPace - .4f;
            return Mathf.Max(hazardBrake, Mathf.Clamp01((speed - approachPace) / 3.8f));
        }
        return hazardBrake;
    }

    private float DriveTunnelRival(float speed, float duration)
    {
        float progress = tunnelTraffic.Progress(rival);
        float openPace = Mathf.Lerp(38f, 43f, progress);
        float lane = rival.ChangingLane ? rival.TargetLaneOffset : rival.CurrentLaneOffset;
        float horizon = Mathf.Lerp(2.9f, 3.9f, progress);
        bool nearExit = progress > .76f;
        var plan = PlanTunnelLane(lane, speed, openPace, horizon, nearExit);

        if (rival.ChangingLane)
        {
            float physicalLane = TunnelTraffic.MeasuredLane(rival);
            float sourceLane = OppositeLane(lane);
            if (Mathf.Abs(physicalLane - sourceLane) < rival.HalfWidth + 1.32f)
            {
                tunnelTraffic.FindRacerLead(rival, player, sourceLane, 0f, out float gap, out float lead);
                plan.brake = Mathf.Max(plan.brake, TunnelBrake(speed, lead, gap));
            }
        }
        else if (phaseTime >= nextTunnelRivalMerge)
        {
            float destination = OppositeLane(lane);
            var alternate = PlanTunnelLane(destination, speed, openPace, horizon, nearExit);
            bool faster = alternate.outlook > plan.outlook + Mathf.Lerp(.95f, .60f, progress)
                || (alternate.pace > plan.pace + 2.4f && alternate.outlook >= plan.outlook - .25f);
            if (faster && alternate.brake < .60f
                && tunnelTraffic.CanMerge(rival, player, destination, duration))
            {
                rival.BeginLaneChange(destination, duration, quick: true);
                nextTunnelRivalMerge = phaseTime + duration + .15f;
                plan.pace = alternate.pace;
                plan.brake = Mathf.Max(plan.brake, alternate.brake);
            }
        }

        if (rival.InTunnelTraffic && !rival.ChangingLane && ShouldOpenPlayerGap(lane, speed, plan.pace))
            plan.pace = Mathf.Min(plan.pace, Mathf.Max(0f, player.RaceVelocity.z - 1.2f));

        rivalCoasting = plan.brake > .04f || speed >= plan.pace;
        return Mathf.Max(plan.brake, Mathf.Clamp01((speed - plan.pace) / 5.5f));
    }

    private (float pace, float brake, float outlook) PlanTunnelLane(float lane, float speed, float openPace,
        float horizon, bool nearExit)
    {
        tunnelTraffic.FindRacerLead(rival, player, lane, 0f, out float gap, out float lead);
        float follow = 2.4f + speed * (nearExit ? .20f : .24f);
        float pace = Mathf.Clamp(lead + (gap - follow) * .56f, 0f, openPace);

        tunnelTraffic.FindRacerLead(rival, player, lane, horizon, out float futureGap, out _);
        float outlook = Mathf.Clamp((futureGap - follow) / horizon, 0f, openPace);
        // Favor a gap the Ferrari can use now, even when both lanes look open farther ahead.
        const float nearHorizon = 1.5f;
        tunnelTraffic.FindRacerLead(rival, player, lane, nearHorizon, out float nearGap, out _);
        float nearPace = Mathf.Clamp((nearGap - follow) / nearHorizon, 0f, openPace);
        outlook = Mathf.Lerp(outlook, nearPace, nearExit ? .42f : .29f);
        if (nearExit && nearGap > gap + lead * nearHorizon + follow)
            pace = Mathf.Max(pace, Mathf.Min(nearPace, pace + 3.5f));
        return (pace, TunnelBrake(speed, lead, gap), outlook);
    }

    private static float TunnelBrake(float speed, float lead, float gap)
    {
        float closing = Mathf.Max(0f, speed - lead);
        float brakingRoom = 3f + .35f * closing + closing * closing / 9.4f;
        return Mathf.Clamp01((brakingRoom - gap + 4f) / 4f);
    }

    private bool ShouldOpenPlayerGap(float rivalLane, float rivalSpeed, float pace)
    {
        if (!player.InTunnelTraffic || player.ChangingLane || rival.ChangingLane
            || Mathf.Abs(rivalLane - player.CurrentLaneOffset) < 2f)
            return false;

        float playerZ = player.RacePosition.z;
        float playerSpeed = Mathf.Max(0f, player.RaceVelocity.z);
        float separation = rival.RacePosition.z - playerZ;
        float bumperDistance = player.HalfLength + rival.HalfLength;
        if (separation < -bumperDistance - 3f || separation >= 0f
            || !tunnelTraffic.TryLead(player.CurrentLaneOffset, playerZ, player.HalfLength, out float gap, out _)
            || gap > 12f + playerSpeed * .60f)
            return false;

        // Finish a pass that can clear both bumpers quickly. Matching pace is what creates a rolling block.
        float passDistance = Mathf.Max(0f, bumperDistance + 3f - separation);
        float neededGain = passDistance / 3f;
        float projectedSpeed = Mathf.Min(pace, rivalSpeed + 3.5f);
        return projectedSpeed - playerSpeed < neededGain;
    }

    private bool TryHazard(float lane, float lookout, out float gap, out float hazardSpeed)
    {
        float front = rival.FrontPosition.z;
        float rear = rival.RacePosition.z - rival.HalfLength;
        gap = float.PositiveInfinity;
        hazardSpeed = 0f;
        if (trafficCone && !trafficCone.WasHit && Mathf.Approximately(lane, player.LaneOffset))
        {
            float z = trafficCone.transform.position.z;
            if (z + 1f >= rear)
                gap = z - front - 0.7f;
        }
        if (mergingCar && mergingCar.ClearZ >= rear && mergingCar.OccupiesLane(lane, rival.LaneOffset))
        {
            float mergingGap = mergingCar.RearZ - front;
            if (mergingGap < gap)
            {
                gap = mergingGap;
                hazardSpeed = mergingCar.ForwardSpeed;
            }
        }
        if (tunnelTraffic && tunnelTraffic.TryLead(lane, rival.RacePosition.z, rival.HalfLength,
                out float trafficGap, out float trafficSpeed) && trafficGap < gap)
        {
            gap = trafficGap;
            hazardSpeed = trafficSpeed;
        }
        return gap <= lookout;
    }

    private void AdvanceStaging(float step)
    {
        if (RaceTransition.IsActive)
            return;

        bool burnoutThrottle = throttleHeld || throttlePressed;
        if (!burnoutStarted)
        {
            if (!burnoutThrottle)
                return;
            burnoutStarted = true;
        }
        else
        {
            phaseTime += step;
            if (phaseTime + 0.0001f >= CountdownDuration)
            {
                phase = Phase.Racing;
                phaseTime = 0f;
                playerEntry.PreviousDistance = DistanceFromStart(player.FrontPosition);
                rivalEntry.PreviousDistance = DistanceFromStart(rival.FrontPosition);
                playerEntry.PreviousFinishMeasure = MeasureFinish(player.FrontPosition);
                rivalEntry.PreviousFinishMeasure = MeasureFinish(rival.FrontPosition);
                return;
            }
        }

        if (burnoutThrottle)
            burnoutVisualThrottleUntil = phaseTime + 0.075f;
        float target = burnoutThrottle ? player.Transmission.RedlineRpm : player.Transmission.EngineRpm;
        BurnoutRpm = Mathf.MoveTowards(BurnoutRpm, target, (burnoutThrottle ? 7100f : 3900f) * step);
        if (InBurnoutBand)
            burnoutTimeInBand += step;
    }

    private void DriveCars(float step)
    {
        Drive(playerEntry, throttleHeld || throttlePressed, brakeHeld, shiftPressed, nitrousPressed,
            Mathf.Clamp01(burnoutTimeInBand / 1.20f), step);

        DragTransmission transmission = rival.Transmission;
        float shiftRpm = transmission.PerfectShiftRpm + (rival.InTunnelTraffic || rivalEntry.RoadworksCrossed
            ? 100f : transmission.GearNumber == 2 ? -rivalSecondShiftEarlyRpm : rivalShiftLateRpm);
        bool rivalShift = transmission.CanShift && !transmission.IsShifting
            && (transmission.MissedWindow || transmission.EngineRpm >= shiftRpm);
        bool boostWindow = !rivalCoasting && !transmission.IsShifting
            && transmission.EngineRpm < transmission.PerfectShiftRpm - 480f;
        bool rivalBoost = boostWindow && (!rival.InTunnelTraffic && rivalEntry.HasRaceCharge
            && DistanceFromStart(rival.FrontPosition) >= rivalBoostAfter
            || rivalEntry.HasFinalCharge && phaseTime >= rivalEntry.FinalChargeAt + .56f);
        bool rivalReleased = phaseTime >= rivalLaunchDelay;
        Drive(rivalEntry, rivalReleased && !rivalCoasting, !rivalReleased, rivalShift, rivalBoost,
            rivalBurnout, step);
    }

    private void Drive(Entry entry, bool throttle, bool brake, bool shift, bool boost,
        float burnoutGrip, float step)
    {
        if (entry.FinishTime.HasValue)
        {
            entry.NitrousRemaining = 0f;
            entry.Car.SetRaceInput(0f, 1f, false);
            return;
        }

        if (boost && entry.NitrousRemaining <= 0f)
        {
            if (entry.HasFinalCharge)
            {
                entry.UsedFinalCharge = entry.FinalBoosting = true;
                entry.NitrousRemaining = entry.NitrousCapacity = RaceFinalCourse.FinalBoostSeconds;
            }
            else if (entry.HasRaceCharge)
            {
                entry.UsedNitrous = true;
                entry.FinalBoosting = false;
                entry.NitrousRemaining = entry.NitrousCapacity = entry.Car == rival ? rivalNitrousDuration : NitrousDuration;
            }
        }

        float power = entry.NitrousRemaining > 0f
            ? entry.FinalBoosting ? RaceFinalCourse.FinalBoostPower : entry.Car == rival ? rivalNitrousPower : NitrousPower
            : 0f;
        if (entry.FinalBoosting && power > 0f)
        {
            DragTransmission transmission = entry.Car.Transmission;
            float limiter = Mathf.InverseLerp(.88f, .99f, transmission.EngineRpm / transmission.RedlineRpm);
            power *= Mathf.Lerp(1f, .16f, limiter);
        }
        entry.NitrousRemaining = Mathf.Max(0f, entry.NitrousRemaining - step);
        if (throttle && !brake && !entry.LaunchTime.HasValue)
            entry.LaunchTime = phaseTime;
        float grip = phaseTime - (entry.LaunchTime ?? phaseTime) < 1.5f ? burnoutGrip : -1f;
        entry.Car.SetRaceInput(throttle ? 1f : 0f, brake ? 1f : 0f, shift, grip, power);
    }

    private void SampleGates(Entry entry, float step)
    {
        float distance = DistanceFromStart(entry.Car.FrontPosition);
        float finishMeasure = MeasureFinish(entry.Car.FrontPosition);
        float mph = entry.Car.SpeedMph;
        if (!entry.TrapMph.HasValue && entry.PreviousDistance < trapDistance && distance >= trapDistance)
        {
            float fraction = Mathf.InverseLerp(entry.PreviousDistance, distance, trapDistance);
            entry.TrapMph = Mathf.Lerp(entry.PreviousMph, mph, fraction);
        }
        if (!entry.FinishTime.HasValue && entry.PreviousFinishMeasure < 0f && finishMeasure >= 0f)
        {
            float fraction = Mathf.InverseLerp(entry.PreviousFinishMeasure, finishMeasure, 0f);
            entry.FinishTime = phaseTime - step * (1f - fraction);
        }
        entry.PreviousDistance = distance;
        entry.PreviousFinishMeasure = finishMeasure;
        entry.PreviousMph = mph;
    }

    private float DistanceFromStart(Vector3 position) => Vector3.Dot(position - startLine.position, startLine.forward);
    private float MeasureFinish(Vector3 position) => Vector3.Dot(position - finishLine.position, finishLine.forward);

    private void HoldCars()
    {
        player.SetRaceInput(0f, 1f, false);
        rival.SetRaceInput(0f, 1f, false);
    }

    internal bool HandleReplay(bool pressed, bool held)
    {
        if (!ResultReady || reloading)
            return false;
        if (replayArmed && pressed)
        {
            reloading = RaceTransition.Begin(gameObject.scene.buildIndex, replayConfirm);
            return reloading;
        }
        if (!held)
            replayArmed = true;
        return false;
    }
}

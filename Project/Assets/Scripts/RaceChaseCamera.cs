using UnityEngine;

[DefaultExecutionOrder(-25)]
[RequireComponent(typeof(Camera))]
public sealed class RaceChaseCamera : MonoBehaviour
{
    // Both race cars use this rendering layer to stay out of the scenery blur.
    internal const uint CarMask = 1u << 7;

    [SerializeField] private CarController player;
    [SerializeField] private DragRace race;
    [SerializeField, Min(1f)] private float followDistance = 6.1f;
    [SerializeField, Min(0f)] private float followHeight = 0.92f;
    [SerializeField, Range(35f, 80f)] private float followFieldOfView = 53.5f;
    [SerializeField, Range(0f, 0.08f)] private float blurAtSpeed = 0.043f;
    [SerializeField, Range(0f, 0.08f)] private float boostBlur = 0.035f;

    private Camera view;
    private Renderer[] carRenderers;
    private uint[] originalLayers;
    private float anchorHeight;
    private float weightTransfer;
    private float speedBlend;
    private float boostBlend;
    private float tunnelView;
    private float boostAge = float.PositiveInfinity;

    internal Vector3 BlurSettings { get; private set; }
    internal bool HasGridView { get; private set; }

    private void OnEnable()
    {
        if (!player || !race)
            return;

        view = GetComponent<Camera>();
        anchorHeight = player.transform.position.y;
        weightTransfer = speedBlend = boostBlend = tunnelView = 0f;
        boostAge = float.PositiveInfinity;
        var protectedRenderers = new System.Collections.Generic.List<Renderer>();
        CollectRaceRenderers(player, protectedRenderers);
        CollectRaceRenderers(race.Rival, protectedRenderers);
        carRenderers = protectedRenderers.ToArray();
        originalLayers = new uint[carRenderers.Length];
        for (int i = 0; i < carRenderers.Length; i++)
        {
            originalLayers[i] = carRenderers[i].renderingLayerMask;
            carRenderers[i].renderingLayerMask |= CarMask;
        }
    }

    private static void CollectRaceRenderers(CarController car, System.Collections.Generic.List<Renderer> result)
    {
        if (!car)
            return;
        foreach (Renderer renderer in car.GetComponentsInChildren<Renderer>(true))
            if (renderer is not ParticleSystemRenderer)
                result.Add(renderer);
    }

    private void OnDisable()
    {
        HasGridView = false;
        BlurSettings = Vector3.zero;
        view = null;
        if (carRenderers == null)
            return;

        for (int i = 0; i < carRenderers.Length; i++)
            if (carRenderers[i])
                carRenderers[i].renderingLayerMask = originalLayers[i];
        carRenderers = null;
        originalLayers = null;
    }

    private void LateUpdate()
    {
        if (!view || !player || !race)
            return;
        // Follow the interpolated render pose so the car and camera share the same physics sample.
        Transform car = player.transform;
        Vector3 anchor = car.position;
        float dt = Time.deltaTime;
        anchorHeight = Mathf.Lerp(anchorHeight, anchor.y, Damping(6.4f, dt));
        anchor.y = anchorHeight;
        weightTransfer = Mathf.Lerp(weightTransfer, player.LongitudinalAcceleration / 13f, Damping(9f, dt));

        bool staged = race.IsStaging;
        float speed = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(13f, 139f, player.SpeedMph));
        speedBlend = staged ? 0f : Mathf.Lerp(speedBlend, speed, Damping(5.5f, dt));
        bool boosting = !staged && player.NitrousActive;
        boostBlend = Mathf.Lerp(boostBlend, boosting ? 1f : 0f, Damping(boosting ? 11f : 5f, dt));
        float movingInTunnel = player.InTunnelTraffic ? Mathf.InverseLerp(35f, 80f, player.SpeedMph) : 0f;
        tunnelView = Mathf.Lerp(tunnelView, movingInTunnel, Damping(4.4f, dt));
        boostAge = boosting ? (float.IsPositiveInfinity(boostAge) ? 0f : boostAge + dt) : float.PositiveInfinity;

        float goAge = race.GoAge;
        float staging = staged ? 1f : Mathf.Exp(-2.8f * goAge);
        float countdown = Mathf.SmoothStep(0f, 1f, race.CountdownProgress) * staging;
        float launch = Impact(goAge, 31f, 5.7f);
        float surge = Impact(boostAge, 21f, 5.8f);
        float shift = PerfectShiftPulse();
        float obstacleJolt = Impact(player.ImpactAge, 55f, 11f) * Mathf.Min(1.8f, player.ImpactStrength);

        float back = followDistance + 1.31f * staging - 0.27f * countdown
            + 0.12f * speedBlend + 0.16f * weightTransfer + 0.89f * launch
            + 0.12f * shift + 0.93f * boostBlend + 0.26f * surge - 0.22f * obstacleJolt;
        float height = followHeight + 0.19f * staging - 0.12f * countdown
            + 0.065f * speedBlend + 0.10f * launch + 0.10f * boostBlend - 0.042f * shift + 0.033f * obstacleJolt;
        float pitch = 2.35f + 0.42f * staging - 0.18f * weightTransfer
            + 0.94f * launch + 0.72f * shift + 0.53f * boostBlend + 1.05f * obstacleJolt;

        // Share the car's current heading to stay on its centerline through bends.
        Quaternion heading = Quaternion.Euler(0f, car.eulerAngles.y, 0f);
        transform.SetPositionAndRotation(anchor + heading * new Vector3(0f, height, -back),
            heading * Quaternion.Euler(pitch, 0f, 0f));
        view.fieldOfView = followFieldOfView + 5.0f * staging - 0.80f * countdown + 1.4f * speedBlend
            + 4.6f * launch + 0.56f * shift + 5.2f * boostBlend + 1.3f * surge + 2.7f * tunnelView;

        Vector3 road = view.WorldToViewportPoint(anchor + heading * (Vector3.forward * 50f) - Vector3.up * 0.67f);
        float verticalUv = SystemInfo.graphicsUVStartsAtTop ? 1f - road.y : road.y;
        float amount = staged ? 0f : blurAtSpeed * speedBlend + boostBlur * boostBlend;
        BlurSettings = new Vector3(road.x, verticalUv, amount);
        HasGridView = true;
    }

    private float PerfectShiftPulse()
    {
        DragTransmission transmission = player.Transmission;
        if (transmission.Feedback != DragTransmission.ShiftTiming.Perfect)
            return 0f;

        float renderAhead = Mathf.Clamp(Time.time - Time.fixedTime, 0f, Time.fixedDeltaTime);
        float phase = Mathf.Clamp01((transmission.FeedbackAge + renderAhead) / 0.25f);
        float wave = Mathf.Sin(Mathf.PI * phase);
        return wave * wave;
    }

    private static float Damping(float rate, float dt) => 1f - Mathf.Exp(-rate * dt);

    private static float Impact(float age, float rise, float fall) =>
        (1f - Mathf.Exp(-rise * age)) * Mathf.Exp(-fall * age);
}

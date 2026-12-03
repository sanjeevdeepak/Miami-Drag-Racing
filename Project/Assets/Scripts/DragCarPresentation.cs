using UnityEngine;

[RequireComponent(typeof(CarController))]
public sealed class DragCarPresentation : MonoBehaviour
{
    [SerializeField] private Renderer shell;
    [SerializeField] private Transform[] wheels;
    [SerializeField] private Renderer[] exhaustJets;
    [SerializeField] private DragRace race;
    [SerializeField] private Material burnoutSmokeMaterial;
    [SerializeField] private bool burnoutFrontWheels;
    [SerializeField] private Material launchRubber;
    [SerializeField] private Vector2 tireRadii = new Vector2(0.325f, 0.333f);
    [SerializeField, Min(0.01f)] private float shiftFlashDuration = 0.18f;
    [SerializeField] private bool centralShiftFlame;

    private static readonly int FlameColor = Shader.PropertyToID("_FlameColor");
    private static readonly int FlameStrength = Shader.PropertyToID("_FlameStrength");
    private static readonly int BrakeLampStrength = Shader.PropertyToID("_BrakeLampStrength");
    private static readonly Vector3[] WheelDirections =
        { Vector3.left, Vector3.right, Vector3.left, Vector3.right };

    private const float MetresPerSecondPerMph = 0.44704f;
    private CarController car;
    private MaterialPropertyBlock bodyProperties;
    private MaterialPropertyBlock flameProperties;
    private int gear;
    private float shiftFlash;
    private float nitrousGlow;
    private float brakeGlow;
    private ParticleSystem burnoutSmoke;
    private float smokeCredit;
    private float smokeBuild;
    private bool wasSmoking;
    private readonly float[] launchSmokeCredit = new float[4];
    private LaunchTireMarks launchMarks;

    public bool FrontWheelsDriven => burnoutFrontWheels;
    public bool HasTireCenters => wheels != null && wheels.Length == launchSmokeCredit.Length;
    public Transform TireCenter(int index) => wheels[index];
    internal float TireRadius(int index) => index < 2 ? tireRadii.x : tireRadii.y;

    public float BurnoutLoad { get; private set; }

    private void Awake()
    {
        car = GetComponent<CarController>();
        gear = car.Transmission.GearNumber;
        bodyProperties = new MaterialPropertyBlock();
        flameProperties = new MaterialPropertyBlock();
        if (burnoutSmokeMaterial && HasTireCenters)
            burnoutSmoke = CreateBurnoutSmoke();
        if (launchRubber && HasTireCenters)
            launchMarks = new LaunchTireMarks(launchRubber, name);
    }

    private void OnEnable()
    {
        if (burnoutSmoke)
            burnoutSmoke.Play();
    }

    private void OnDisable()
    {
        if (burnoutSmoke)
            burnoutSmoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        BurnoutLoad = smokeCredit = smokeBuild = 0f;
        wasSmoking = false;
        System.Array.Clear(launchSmokeCredit, 0, launchSmokeCredit.Length);
    }

    private void OnDestroy() => launchMarks?.Destroy();

    private void LateUpdate()
    {
        float step = Time.deltaTime;
        float demand = race ? race.BurnoutVisualDemand(car) : 0f;
        BurnoutLoad = Mathf.MoveTowards(BurnoutLoad, demand, step * (demand > BurnoutLoad ? 6.5f : 3.5f));
        float roadTravel = car.SpeedMph * MetresPerSecondPerMph * step;
        for (int i = 0; i < wheels.Length; i++)
        {
            float radius = TireRadius(i);
            float burnoutSpin = i >= 2 ? 15f : burnoutFrontWheels ? 11f : 0f;
            var contact = car.LaunchTire(i);
            float travel = roadTravel + (burnoutSpin * BurnoutLoad + contact.spin) * step;
            wheels[i].Rotate(WheelDirections[i], travel / radius * Mathf.Rad2Deg, Space.Self);

            if (car.RoadWetness < 0.05f)
                launchMarks?.Sample(i, contact.slip, contact.point, contact.normal, transform.right);
            else
                launchMarks?.Sample(i, 0f, contact.point, contact.normal, transform.right);
            UpdateLaunchSmoke(i, contact, step);
        }
        UpdateBurnoutSmoke(demand, step);
        launchMarks?.UpdateMesh();

        brakeGlow = Mathf.MoveTowards(brakeGlow, car.BrakeInput, step * 9f);
        bodyProperties.SetFloat(BrakeLampStrength, brakeGlow);
        shell.SetPropertyBlock(bodyProperties);
        if (exhaustJets.Length == 0)
            return;

        int nextGear = car.Transmission.GearNumber;
        shiftFlash = nextGear > gear ? Mathf.Min(.11f, shiftFlashDuration) : Mathf.Max(0f, shiftFlash - step);
        gear = nextGear;
        nitrousGlow = Mathf.MoveTowards(nitrousGlow, car.NitrousActive ? 1f : 0f,
            step * (car.NitrousActive ? 24f : 6f));
        UpdateExhaust();
    }

    private ParticleSystem CreateBurnoutSmoke()
    {
        var emitter = new GameObject("Burnout Smoke");
        emitter.transform.SetParent(transform, false);
        var particles = emitter.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = particles.main;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.maxParticles = 100;
        var emission = particles.emission;
        emission.enabled = false;
        var shape = particles.shape;
        shape.enabled = false;
        var opacity = new Gradient();
        opacity.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.74f, 0.84f, 0.9f), 1f) },
            new[] { new GradientAlphaKey(0.25f, 0f), new GradientAlphaKey(1f, 0.17f),
                new GradientAlphaKey(0.43f, 0.63f), new GradientAlphaKey(0f, 1f) });
        var color = particles.colorOverLifetime;
        color.enabled = true;
        color.color = opacity;
        var size = particles.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f,
            new AnimationCurve(new Keyframe(0f, 0.63f), new Keyframe(0.48f, 1.35f), new Keyframe(1f, 2.05f)));
        var renderer = emitter.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = burnoutSmokeMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.sortMode = ParticleSystemSortMode.Distance;
        renderer.maxParticleSize = 0.24f;
        return particles;
    }

    private void UpdateBurnoutSmoke(float demand, float step)
    {
        if (!burnoutSmoke)
            return;

        smokeBuild = Mathf.MoveTowards(smokeBuild, demand, step * (demand > smokeBuild ? 1.8f : 3.4f));
        if (demand <= 0.01f)
        {
            smokeCredit = 0f;
            wasSmoking = false;
            return;
        }

        if (!wasSmoking)
        {
            EmitSmoke(wheels[2], -1f);
            EmitSmoke(wheels[3], 1f);
            wasSmoking = true;
        }

        smokeCredit += (3.5f + 11f * smokeBuild) * step;
        int pairs = Mathf.Min(3, Mathf.FloorToInt(smokeCredit));
        smokeCredit = Mathf.Min(1f, smokeCredit - pairs);
        for (int i = 0; i < pairs; i++)
        {
            EmitSmoke(wheels[2], -1f);
            EmitSmoke(wheels[3], 1f);
        }
    }

    private void EmitSmoke(Transform wheel, float side)
    {
        float size = Mathf.Lerp(0.43f, 0.95f, smokeBuild);
        burnoutSmoke.Emit(new ParticleSystem.EmitParams
        {
            position = wheel.position - transform.up * 0.14f - transform.forward * 0.24f,
            velocity = -transform.forward * Random.Range(0.6f, 1.35f)
                + transform.right * (side * Random.Range(0.22f, 0.46f)) + transform.up * Random.Range(0.10f, 0.26f),
            startSize = size * Random.Range(0.85f, 1.15f),
            startLifetime = Mathf.Lerp(0.83f, 1.55f, smokeBuild) * Random.Range(0.9f, 1.12f),
            rotation = Random.Range(0f, 360f),
            startColor = new Color(0.57f, 0.66f, 0.72f, Mathf.Lerp(0.19f, 0.43f, smokeBuild))
        }, 1);
    }

    private void UpdateLaunchSmoke(int tire, (float slip, float spin, Vector3 point, Vector3 normal) contact, float step)
    {
        if (!burnoutSmoke || contact.slip < 0.13f)
        {
            launchSmokeCredit[tire] = 0f;
            return;
        }

        float damp = car.RoadWetness;
        launchSmokeCredit[tire] += Mathf.Lerp(2f, 23f, contact.slip) * Mathf.Lerp(1f, 0.48f, damp) * step;
        if (launchSmokeCredit[tire] < 1f)
            return;

        launchSmokeCredit[tire] -= 1f;
        float side = tire % 2 == 0 ? -1f : 1f;
        burnoutSmoke.Emit(new ParticleSystem.EmitParams
        {
            position = contact.point + contact.normal * 0.14f - transform.forward * 0.26f,
            velocity = transform.right * side * Random.Range(0.34f, 0.62f)
                - transform.forward * Random.Range(0.8f, 1.5f) + Vector3.up * 0.34f,
            startSize = Mathf.Lerp(0.25f, 0.70f, contact.slip) * Mathf.Lerp(1f, 0.65f, damp),
            startLifetime = Random.Range(0.58f, 0.94f) * Mathf.Lerp(1f, 0.5f, damp),
            rotation = Random.Range(0f, 360f),
            startColor = new Color(0.53f, 0.65f, 0.62f, Mathf.Lerp(0.13f, 0.32f, contact.slip))
        }, 1);
    }

    private void UpdateExhaust()
    {
        float flash = shiftFlash / Mathf.Min(.11f, shiftFlashDuration);
        float strength = Mathf.Max(flash, nitrousGlow);
        flameProperties.SetColor(FlameColor, Color.Lerp(
            new Color(1f, .38f, .07f), new Color(.23f, .66f, 1f), nitrousGlow));
        flameProperties.SetFloat(FlameStrength, strength);
        foreach (Renderer outlet in exhaustJets)
        {
            outlet.enabled = strength > .025f;
            if (!outlet.enabled)
                continue;

            float length = Mathf.Lerp(.25f + flash * .27f, .83f, nitrousGlow);
            outlet.transform.localScale = centralShiftFlame
                ? new Vector3(.24f, .19f, length)
                : new Vector3(.16f, .12f, length);
            outlet.SetPropertyBlock(flameProperties);
        }
    }
}

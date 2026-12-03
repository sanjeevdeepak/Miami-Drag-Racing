using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class TunnelTraffic : MonoBehaviour
{
    private enum VehicleStyle { Sedan, Suv, Pickup, DeliveryTruck, Van }

    internal const float CenterRightX = 18.912516f;
    internal const float ServiceEndZ = 1621f;
    private const float TurnLength = 29f;

    [Serializable]
    private struct FormationCar
    {
        public VehicleStyle style;
        public bool leftLane;
        public float startZ;
        public float speedMph;
        public Color paint;
    }

    [SerializeField] private DragRace race;
    [SerializeField] private float tunnelEntranceZ = 842f;
    [SerializeField] private float tunnelExitZ = 1598f;
    [SerializeField] private FormationCar[] formation;
    [SerializeField] private Mesh sedanMesh;
    [SerializeField] private Material[] sedanMaterials;
    [SerializeField] private Mesh suvMesh;
    [SerializeField] private Material[] suvMaterials;
    [SerializeField] private Material paintMaterial;
    [SerializeField] private Material trimMaterial;
    [SerializeField] private Material glassMaterial;
    [SerializeField] private Material headlightMaterial;
    [SerializeField] private Material taillightMaterial;
    [SerializeField] private AudioClip driveLoop;
    [SerializeField] private AudioClip impactClip;

    private readonly List<TunnelTrafficVehicle> vehicles = new();
    private bool staged;
    private bool entryClosed;

    internal CarController Route => race.Player;
    internal bool Active => staged;
    internal float DistanceToEntrance(CarController car) => tunnelEntranceZ - car.FrontPosition.z;
    internal float Progress(CarController car) => Mathf.InverseLerp(905f, tunnelExitZ, car.RacePosition.z);
    internal bool IsClearingExit(CarController car)
        => staged && car.RacePosition.z >= tunnelExitZ - 5f && car.RacePosition.z < ServiceEndZ + 5f;

    internal void CrossGate(CarController car, bool entrance)
    {
        if (race.IsStaging || (car != race.Player && car != race.Rival) || car.RaceVelocity.z < 0f)
            return;
        race.SetTunnelMode(car, entrance);
        if (!entrance)
        {
            if (car == race.Player)
                entryClosed = true;
            return;
        }
        if (staged || entryClosed)
            return;

        staged = true;
        foreach (FormationCar item in formation)
            StageVehicle(item);
    }

    internal bool CanMerge(CarController car, CarController other, float target, float seconds, bool quick = true)
    {
        float start = car.CurrentLaneOffset;
        float carOffset = MeasuredLane(car) - start;
        float otherOffset = MeasuredLane(other) - other.CurrentLaneOffset;
        float zStart = car.RacePosition.z;
        float otherZStart = other.RacePosition.z;
        float speed = Mathf.Max(0f, car.RaceVelocity.z);
        float otherSpeed = Mathf.Max(0f, other.RaceVelocity.z);
        float acceleration = Mathf.Clamp(car.LongitudinalAcceleration, -6f, 3f);
        float otherAcceleration = Mathf.Clamp(other.LongitudinalAcceleration, -6f, 3f);
        int samples = Mathf.Max(1, Mathf.CeilToInt(seconds / .052f));
        for (int i = 0; i <= samples; i++)
        {
            float t = (float)i / samples;
            float elapsed = seconds * t;
            float lane = Mathf.Lerp(start, target, RaceLaneChange.Blend(t, quick)) + carOffset * Mathf.Exp(-6f * elapsed);
            float z = zStart + Advance(speed, acceleration, elapsed);
            float margin = .38f + .24f * elapsed;
            float swing = .31f * Mathf.Sin(Mathf.PI * t);
            float racerZ = otherZStart + Advance(otherSpeed, otherAcceleration, elapsed);
            if (Overlap(lane, z, car, other.PredictLaneOffset(elapsed) + otherOffset * Mathf.Exp(-6f * elapsed),
                    racerZ, other.HalfWidth + (other.ChangingLane ? .16f : 0f), other.HalfLength, margin, swing))
                return false;

            foreach (TunnelTrafficVehicle vehicle in vehicles)
            {
                vehicle.Predict(elapsed, out float vehicleLane, out float vehicleZ, out float width, out float length);
                // Leave a little more room ahead of a closing car if the racer lifts after merging.
                float closing = vehicleZ < z ? Mathf.Max(0f, vehicle.Speed - speed + 2f) : 0f;
                float reserve = Mathf.Min(1.6f, closing * .24f * t);
                if (Overlap(lane, z, car, vehicleLane, vehicleZ, width, length, margin + reserve, swing))
                    return false;
            }
        }
        return true;
    }

    private static float Advance(float speed, float acceleration, float elapsed)
    {
        if (acceleration < 0f)
            elapsed = Mathf.Min(elapsed, -speed / acceleration);
        return (speed + .5f * acceleration * elapsed) * elapsed;
    }

    private static bool Overlap(float lane, float z, CarController car, float targetLane, float targetZ,
        float targetHalfWidth, float targetHalfLength, float margin, float swing)
        => Mathf.Abs(z - targetZ) < car.HalfLength + targetHalfLength + margin
            && Mathf.Abs(lane - targetLane) < car.HalfWidth + targetHalfWidth + .12f + swing;

    internal static float MeasuredLane(CarController car)
    {
        car.SampleLane(car.RacePosition, car.CurrentLaneOffset, out Vector3 forward, out Vector3 center);
        return car.CurrentLaneOffset + Vector3.Dot(car.RacePosition - center, Vector3.Cross(Vector3.up, forward));
    }

    internal bool TryLead(float lane, float centerZ, float halfLength, out float gap, out float speed,
        TunnelTrafficVehicle exclude = null)
    {
        gap = float.PositiveInfinity;
        speed = 0f;
        foreach (TunnelTrafficVehicle vehicle in vehicles)
        {
            if (vehicle == exclude || vehicle.Z <= centerZ || Mathf.Abs(vehicle.Offset - lane) > 2.22f)
                continue;
            float clearance = vehicle.Z - vehicle.HalfLength - centerZ - halfLength;
            if (clearance >= gap)
                continue;
            gap = clearance;
            speed = vehicle.Speed;
        }
        return !float.IsPositiveInfinity(gap);
    }

    // Measure the space available on this lane, including the footprint of a car turning out.
    // Keep the faster planning projection separate from CanMerge's close-range collision checks.
    internal void FindRacerLead(CarController racer, CarController other, float lane, float lookAhead,
        out float gap, out float speed)
    {
        float center = racer.RacePosition.z;
        gap = float.PositiveInfinity;
        speed = 0f;
        foreach (TunnelTrafficVehicle vehicle in vehicles)
        {
            if (vehicle.Z <= center || vehicle.HasClearedRaceLanes)
                continue;
            vehicle.PredictForRace(lookAhead, out float offset, out float z, out float width, out float length);
            float clearance = z - length - center - racer.HalfLength;
            if (clearance < gap && Mathf.Abs(offset - lane) < width + racer.HalfWidth + .12f)
            {
                gap = clearance;
                speed = vehicle.Speed;
            }
        }

        float otherZ = other.RacePosition.z;
        float otherSpeed = Mathf.Max(0f, other.RaceVelocity.z);
        float otherGap = otherZ + otherSpeed * lookAhead - center - racer.HalfLength - other.HalfLength;
        float otherLane = other.PredictLaneOffset(lookAhead) + MeasuredLane(other) - other.CurrentLaneOffset;
        if (otherZ > center && otherGap < gap && Mathf.Abs(otherLane - lane) < racer.HalfWidth + other.HalfWidth + .16f)
        {
            gap = otherGap;
            speed = otherSpeed;
        }
    }

    internal void IncludeRacerAhead(CarController racer, float lane, float z, float halfWidth, float halfLength,
        ref float gap, ref float speed)
    {
        float ahead = racer.RacePosition.z - z;
        float clearance = ahead - halfLength - racer.HalfLength;
        if (ahead <= 0f || clearance >= gap || Mathf.Abs(MeasuredLane(racer) - lane) >= halfWidth + racer.HalfWidth + .16f)
            return;
        gap = clearance;
        speed = Mathf.Max(0f, racer.RaceVelocity.z);
    }

    internal void FindCivilianLeader(TunnelTrafficVehicle follower, out float gap, out float speed)
    {
        TryLead(follower.HomeLane, follower.Z, follower.HalfLength, out gap, out speed, follower);
        IncludeRacerAhead(race.Player, follower.Offset, follower.Z, follower.HalfWidth, follower.HalfLength, ref gap, ref speed);
        IncludeRacerAhead(race.Rival, follower.Offset, follower.Z, follower.HalfWidth, follower.HalfLength, ref gap, ref speed);
    }

    internal float StaggeredSpeed(TunnelTrafficVehicle car, float speed, float targetSpeed)
    {
        float exitRoom = 5f * Mathf.InverseLerp(tunnelExitZ - 185f, tunnelExitZ - 25f, car.Z);
        foreach (TunnelTrafficVehicle leader in vehicles)
        {
            if (leader.GridZ <= car.GridZ || Mathf.Approximately(leader.HomeLane, car.HomeLane)
                || leader.HasClearedRaceLanes)
                continue;

            float gap = leader.Z - car.Z - leader.HalfLength - car.HalfLength;
            // Keep the staged order through ordinary braking, but let a car recover if an impact knocked it behind.
            if (gap < -22f)
                continue;
            float closing = Mathf.Max(0f, speed - leader.Speed);
            float openRoom = 9.5f + .32f * speed + .23f * closing * closing + exitRoom;
            targetSpeed = Mathf.Min(targetSpeed, Mathf.Max(0f, leader.Speed + (gap - openRoom) * .35f));
        }
        return targetSpeed;
    }

    internal static float ServiceStart(float lane) => lane < -1f ? 1597f : 1604f;

    internal static Vector3 ServicePoint(float lane, float distance)
    {
        float side = lane < -1f ? -1f : 1f;
        float t = Mathf.Clamp01(distance / TurnLength);
        float r = 1f - t;
        float across = side * (3f * r * t * t * 9f + t * t * t * 22f + Mathf.Max(0f, distance - TurnLength));
        float start = ServiceStart(lane);
        float along = 3f * r * r * t * 10f + t * t * (3f * r + t) * (ServiceEndZ - start);
        return new Vector3(CenterRightX + lane + across, 0f, start + along);
    }

    internal static float ServiceRate(float lane, float distance)
        => .25f / Mathf.Max(.12f, Vector3.Distance(ServicePoint(lane, distance), ServicePoint(lane, distance + .25f)));

    internal float ServiceClearance(TunnelTrafficVehicle follower, float lane, float distance)
    {
        float nearest = float.PositiveInfinity;
        foreach (TunnelTrafficVehicle vehicle in vehicles)
        {
            if (vehicle == follower || !vehicle.OnServiceRoad || !Mathf.Approximately(vehicle.HomeLane, lane)
                || vehicle.ServiceDistance <= distance)
                continue;
            nearest = Mathf.Min(nearest, vehicle.ServiceDistance - distance - vehicle.HalfLength - follower.HalfLength);
        }
        return nearest;
    }

    internal void Retire(TunnelTrafficVehicle vehicle)
    {
        vehicles.Remove(vehicle);
        Destroy(vehicle.gameObject);
    }

    private void StageVehicle(FormationCar item)
    {
        var vehicle = new GameObject($"Tunnel {item.style} ({item.speedMph:0} mph)");
        // Keep road probes from mistaking traffic roofs for the road. This layer still collides with racers.
        vehicle.layer = 2;
        vehicle.transform.SetParent(transform, false);
        float lane = item.leftLane ? race.Rival.LaneOffset : race.Player.LaneOffset;
        Route.SampleLane(new Vector3(CenterRightX + lane, 0f, item.startZ), lane, out Vector3 forward, out Vector3 position);
        vehicle.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, Vector3.up));
        Vector3 size;
        float mass;
        var wheels = new List<Transform>();
        switch (item.style)
        {
            case VehicleStyle.Sedan:
                size = new Vector3(2.30f, 1.46f, 5.50f);
                mass = 1720f;
                ExistingBody(vehicle.transform, sedanMesh, sedanMaterials, item.paint);
                break;
            case VehicleStyle.Suv:
                size = new Vector3(2.34f, 1.94f, 5.16f);
                mass = 2370f;
                ExistingBody(vehicle.transform, suvMesh, suvMaterials, item.paint);
                break;
            case VehicleStyle.Pickup:
                size = new Vector3(2.14f, 1.81f, 5.45f);
                mass = 2040f;
                BuildUtility(vehicle.transform, size, item.paint, false, wheels);
                break;
            case VehicleStyle.Van:
                size = new Vector3(2.13f, 2.24f, 5.62f);
                mass = 2590f;
                BuildUtility(vehicle.transform, size, item.paint, false, wheels, van: true);
                break;
            default:
                size = new Vector3(2.28f, 2.95f, 6.6f);
                mass = 4300f;
                BuildUtility(vehicle.transform, size, item.paint, true, wheels);
                break;
        }

        float halfZ = size.z * 0.5f;
        var tailLights = new Renderer[2];
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1f : 1f;
            float lensX = side * size.x * 0.35f;
            float frontY = item.style == VehicleStyle.Sedan ? .60f : .77f;
            float rearY = item.style == VehicleStyle.Sedan ? .71f : .86f;
            Piece(vehicle.transform, "Headlight lens", new Vector3(lensX, frontY, halfZ + .018f),
                new Vector3(.33f, .13f, .028f), headlightMaterial);
            tailLights[i] = Piece(vehicle.transform, "Tail and brake light", new Vector3(lensX, rearY, -halfZ - .018f),
                new Vector3(.32f, .15f, .028f), taillightMaterial);
        }

        var beam = new GameObject("Low beams");
        beam.transform.SetParent(vehicle.transform, false);
        beam.transform.localPosition = new Vector3(0f, .71f, halfZ + .10f);
        beam.transform.localRotation = Quaternion.Euler(8f, 0f, 0f);
        var light = beam.AddComponent<Light>();
        light.type = LightType.Spot;
        light.color = new Color(1f, .87f, .70f);
        light.range = 17f;
        light.spotAngle = 57f;
        light.intensity = 3.5f;
        light.shadows = LightShadows.None;

        var driver = vehicle.AddComponent<TunnelTrafficVehicle>();
        driver.Initialize(this, size, mass, lane, item.speedMph / 2.2369363f, wheels, tailLights, driveLoop, impactClip, light);
        vehicles.Add(driver);
    }

    private void ExistingBody(Transform root, Mesh mesh, Material[] materials, Color paint)
    {
        var body = new GameObject("Vehicle body");
        body.transform.SetParent(root, false);
        body.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = body.AddComponent<MeshRenderer>();
        renderer.renderingLayerMask |= RaceChaseCamera.CarMask;
        renderer.sharedMaterials = materials;
        Tint(renderer, paint, 0);
    }

    private void BuildUtility(Transform root, Vector3 size, Color paint, bool truck, List<Transform> wheels, bool van = false)
    {
        float cabZ = truck ? 2.1f : van ? 1.48f : .63f;
        var shell = Piece(root, "Body and chassis", new Vector3(0f, .53f, 0f),
            new Vector3(size.x - .06f, .63f, size.z - .08f), paintMaterial);
        Tint(shell, paint);
        var cab = Piece(root, "Cab", new Vector3(0f, 1.19f, cabZ),
            new Vector3(1.91f, .91f, 1.73f), paintMaterial);
        Tint(cab, paint);
        Piece(root, "Windshield", new Vector3(0f, 1.35f, cabZ + .88f), new Vector3(1.69f, .43f, .035f), glassMaterial);
        foreach (int side in new[] { -1, 1 })
        {
            Piece(root, "Cab window", new Vector3(side * .963f, 1.37f, cabZ + .06f),
                new Vector3(.035f, .40f, 1.24f), glassMaterial);
            foreach (float z in new[] { -size.z * .32f, size.z * .32f })
            {
                var wheel = Piece(root, "Wheel", new Vector3(side * .94f, .28f, z),
                    new Vector3(.56f, .13f, .56f), trimMaterial, PrimitiveType.Cylinder).transform;
                wheel.localRotation = Quaternion.Euler(0f, 0f, 90f);
                wheels.Add(wheel);
            }
        }
        if (truck)
        {
            Piece(root, "Delivery box", new Vector3(0f, 1.80f, -1.00f), new Vector3(2.24f, 2.28f, 4.51f), paintMaterial);
            Piece(root, "Cargo doors", new Vector3(0f, 1.79f, -3.261f), new Vector3(1.98f, 1.97f, .028f), paintMaterial);
            Piece(root, "Door seam", new Vector3(0f, 1.79f, -3.283f), new Vector3(.028f, 1.97f, .017f), trimMaterial);
        }
        else if (van)
        {
            Tint(Piece(root, "Cargo van roof and body", new Vector3(0f, 1.52f, -0.76f),
                new Vector3(2.06f, 1.40f, 4.02f), paintMaterial), paint);
            Piece(root, "Van rear window", new Vector3(0f, 1.65f, -2.79f), new Vector3(1.54f, .44f, .035f), glassMaterial);
            Piece(root, "Rear door seam", new Vector3(0f, 1.47f, -2.81f), new Vector3(.026f, 1.13f, .012f), trimMaterial);
        }
        else
        {
            Piece(root, "Pickup bed liner", new Vector3(0f, .85f, -1.58f), new Vector3(1.81f, .08f, 1.94f), trimMaterial);
            foreach (int side in new[] { -1, 1 })
                Tint(Piece(root, "Pickup bed rail", new Vector3(side * .98f, 1.00f, -1.58f),
                    new Vector3(.16f, .32f, 2.15f), paintMaterial), paint);
            Tint(Piece(root, "Tailgate", new Vector3(0f, 1.00f, -2.64f), new Vector3(2.04f, .34f, .13f), paintMaterial), paint);
        }
        Piece(root, "Grille", new Vector3(0f, .67f, size.z * .5f), new Vector3(.95f, .25f, .05f), trimMaterial);
        Piece(root, "Rear bumper", new Vector3(0f, .38f, -size.z * .5f), new Vector3(1.97f, .19f, .10f), trimMaterial);
    }

    private static Renderer Piece(Transform root, string label, Vector3 position, Vector3 scale, Material material,
        PrimitiveType shape = PrimitiveType.Cube)
    {
        var piece = GameObject.CreatePrimitive(shape);
        piece.name = label;
        piece.transform.SetParent(root, false);
        piece.transform.localPosition = position;
        piece.transform.localScale = scale;
        var collider = piece.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        var renderer = piece.GetComponent<Renderer>();
        renderer.renderingLayerMask |= RaceChaseCamera.CarMask;
        renderer.sharedMaterial = material;
        return renderer;
    }

    private static void Tint(Renderer renderer, Color paint, int material = 0)
    {
        var block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", paint);
        renderer.SetPropertyBlock(block, material);
    }
}

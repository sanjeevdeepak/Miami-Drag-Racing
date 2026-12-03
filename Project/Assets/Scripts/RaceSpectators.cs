using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class RaceSpectators : MonoBehaviour
{
    [SerializeField] private DragRace race;
    [SerializeField] private Transform grid;
    [SerializeField] private Transform finish;
    [SerializeField] private Transform starter;
    [SerializeField] private Transform marshal;
    [SerializeField] private Shader crowdShader;
    [SerializeField] private AudioClip crowdBed;
    [SerializeField] private AudioClip crowdCheer;

    private CrowdZone startingCrowd;
    private CrowdZone finishingCrowd;
    private Material material;
    private Shape box;
    private Shape round;

    private void Start()
    {
        if (!race || !grid || !finish || !starter || !marshal || !crowdShader)
            return;

        box = Shape.Box();
        round = Shape.Round();
        material = new Material(crowdShader);
        startingCrowd = new CrowdZone(grid, starter, race, material, crowdBed, crowdCheer, false);
        finishingCrowd = new CrowdZone(finish, marshal, race, material, crowdBed, crowdCheer, true);
    }

    private void LateUpdate()
    {
        if (startingCrowd == null)
            return;

        Vector3 playerPosition = race.Player.RacePosition;
        float countdown = race.CountdownProgress;
        float goAge = race.GoAge;
        float finishAge = race.FinishCheerAge;
        float gridExcitement = race.IsStaging ? .19f + .69f * countdown : Mathf.Exp(-goAge * .51f);
        float fromFinish = Vector3.Dot(playerPosition - finish.position, finish.forward);
        float finishExcitement = Mathf.Max(.33f * Mathf.InverseLerp(-105f, 0f, fromFinish),
            Mathf.Exp(-finishAge * .48f));
        // The HUD and the starter share GoAge. The drop begins on the first frame that shows GO.
        float flagLift = race.IsBurnout ? Mathf.SmoothStep(.29f, 1f, Mathf.Clamp01(countdown * 2.1f))
            : 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(goAge / .22f));
        startingCrowd.Present(playerPosition, gridExcitement, flagLift, goAge, box, round);
        finishingCrowd.Present(playerPosition, finishExcitement, 0f, finishAge, box, round);
    }

    private void OnDestroy()
    {
        if (startingCrowd != null)
        {
            Destroy(startingCrowd.Mesh);
            Destroy(finishingCrowd.Mesh);
            Destroy(material);
        }
    }

    private sealed class CrowdZone
    {
        private enum Gesture { Cheer, Clap, Wave, Phone, Official }

        private readonly struct Person
        {
            internal readonly Vector3 position;
            internal readonly Quaternion facing;
            internal readonly Color shirt, trousers, skin, hair;
            internal readonly float size, phase;
            internal readonly Gesture gesture;
            internal readonly bool cap;

            internal Person(Vector3 position, Quaternion facing, Color shirt, Color trousers, Color skin, Color hair,
                float size, float phase, Gesture gesture, bool cap)
            {
                this.position = position;
                this.facing = facing;
                this.shirt = shirt;
                this.trousers = trousers;
                this.skin = skin;
                this.hair = hair;
                this.size = size;
                this.phase = phase;
                this.gesture = gesture;
                this.cap = cap;
            }
        }

        private static readonly Color[] Tops = {
            new(.73f,.19f,.22f), new(.83f,.58f,.38f), new(.25f,.52f,.63f), new(.28f,.44f,.39f),
            new(.79f,.78f,.70f), new(.43f,.29f,.54f), new(.15f,.22f,.34f), new(.72f,.43f,.20f)
        };
        private static readonly Color[] Skin = {
            new(.73f,.47f,.34f), new(.54f,.30f,.19f), new(.34f,.19f,.135f), new(.84f,.62f,.47f),
            new(.42f,.25f,.17f), new(.64f,.43f,.28f)
        };
        private static readonly Color Boots = new(.10f, .088f, .12f);
        private static readonly Color Phone = new(.19f, .23f, .29f);
        private static readonly Color DarkHair = new(.16f, .104f, .085f);
        private static readonly Color White = new(.92f, .94f, .89f);
        private readonly Transform origin;
        private readonly Quaternion layoutRotation;
        private readonly bool finishZone;
        private readonly List<Person> people = new();
        private readonly List<int> phones = new();
        private readonly System.Random random;
        private readonly AudioSource[] beds;
        private readonly AudioSource[] cheers;
        private readonly Renderer renderer;
        private readonly Light flash;
        private readonly MeshBuffer buffer;
        private bool played;
        private float nextFlash;
        private int flashingPhone = -1;
        private float flashStart = float.NegativeInfinity;

        internal Mesh Mesh => buffer.Mesh;

        internal CrowdZone(Transform origin, Transform official, DragRace race, Material material,
            AudioClip bed, AudioClip cheer, bool finishing)
        {
            this.origin = origin;
            finishZone = finishing;
            layoutRotation = finishing ? origin.rotation : Quaternion.identity;
            random = new System.Random(finishing ? 1207 : 401);
            nextFlash = Time.time + Range(.3f, .65f);

            var zone = new GameObject(finishing ? "Finish Spectators" : "Starting Grid Spectators");
            // Use world-aligned positions so the slight starting-road bend doesn't tilt the pavement or crowd.
            zone.transform.SetPositionAndRotation(origin.position, layoutRotation);
            zone.transform.SetParent(origin, true);
            buffer = new MeshBuffer(zone, material);
            renderer = zone.GetComponent<Renderer>();
            renderer.enabled = !finishing;

            float gridRear = 0f;
            if (finishing)
                AddFinishRows();
            else
                gridRear = AddGridCrowd(race.Player, race.Rival);
            people.Add(new Person(Quaternion.Inverse(layoutRotation) * (official.position - origin.position),
                Quaternion.Euler(0f, finishing ? 174f : 201f, 0f), new Color(.92f, .82f, .56f),
                new Color(.14f,.18f,.24f), Skin[1], DarkHair, 1.08f, 0f, Gesture.Official, true));

            beds = new AudioSource[2];
            cheers = new AudioSource[2];
            for (int i = 0; i < 2; i++)
            {
                var sound = new GameObject(i == 0 ? "Left Crowd Audio" : "Right Crowd Audio");
                sound.transform.SetParent(zone.transform, false);
                float side = i == 0 ? -1f : 1f;
                sound.transform.localPosition = finishing ? new Vector3(side * 7f, 1.4f, -2f)
                    : new Vector3(side * 4.1f, 1.4f, gridRear - 1.3f);
                beds[i] = Voice(sound, bed, true);
                cheers[i] = Voice(sound, cheer, false);
                if (beds[i].clip)
                {
                    beds[i].time = beds[i].clip.length * (i == 0 ? .08f : .51f);
                    beds[i].Play();
                }
                cheers[i].pitch = i == 0 ? .97f : 1.05f;
            }

            var cameraFlash = new GameObject("Spectator Camera Flash");
            cameraFlash.transform.SetParent(zone.transform, false);
            flash = cameraFlash.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = new Color(.8f, .9f, 1f);
            flash.range = 4.4f;
            flash.shadows = LightShadows.None;
            flash.enabled = false;
        }

        private void AddFinishRows()
        {
            for (int side = -1; side <= 1; side += 2)
            {
                for (int row = 0; row < 2; row++)
                {
                    for (int i = 0; i < 19; i++)
                    {
                        float z = -26f + i * 1.9f + row * .58f + Range(-.25f, .25f);
                        float x = side * (7.32f + row * 1.02f + Range(-.17f, .21f));
                        Spectator(new Vector3(x, .125f, z), side * -90f + Range(-26f, 26f));
                    }
                }
            }
        }

        private float AddGridCrowd(CarController player, CarController rival)
        {
            Vector3 playerStart = player.RacePosition - origin.position;
            Vector3 rivalStart = rival.RacePosition - origin.position;
            float center = (playerStart.x + rivalStart.x) * .5f;
            float rear = Mathf.Min(playerStart.z - player.HalfLength, rivalStart.z - rival.HalfLength);
            float flank = Mathf.Abs(playerStart.x - rivalStart.x) * .5f
                + Mathf.Max(player.HalfWidth, rival.HalfWidth) + .83f;

            // The arms of the semicircle stay outside both car silhouettes and reach their rear quarters.
            for (int side = -1; side <= 1; side += 2)
            {
                for (int row = 0; row < 3; row++)
                {
                    for (int i = 0; i < 8; i++)
                    {
                        float x = center + side * (flank + row * .80f + Range(0f, .16f));
                        float z = rear + 2.95f - i * .85f - row * .37f + Range(-.19f, .19f);
                        GridSpectator(x, z, center + side * .85f, rear + 1.6f);
                    }
                }

                GridSpectator(center + side * 3.67f, rear - 5.75f, center, rear);
                GridSpectator(center + side * 4.51f, rear - 5.98f, center, rear);
            }

            // The back of the arc sits behind the chase camera with an open sightline between its two arms.
            for (int row = 0; row < 3; row++)
            {
                for (int i = 0; i < 10; i++)
                {
                    float x = (i - 4.5f) * .88f + row * .22f + Range(-.13f, .13f);
                    float z = rear - 7.73f - row * .83f + .026f * x * x + Range(-.15f, .15f);
                    GridSpectator(center + x, z, center, rear + 1.3f);
                }
            }
            return rear;
        }

        private void GridSpectator(float x, float z, float targetX, float targetZ)
            => Spectator(new Vector3(x, 0f, z),
                Mathf.Atan2(targetX - x, targetZ - z) * Mathf.Rad2Deg + Range(-14f, 14f));

        private void Spectator(Vector3 position, float yaw)
        {
            Gesture gesture = (Gesture)random.Next(4);
            if (gesture == Gesture.Phone)
                phones.Add(people.Count);
            float tone = Range(.15f, .31f);
            people.Add(new Person(position, Quaternion.Euler(0f, yaw, 0f), Tops[random.Next(Tops.Length)],
                new Color(tone * .78f, tone * .86f, tone), Skin[random.Next(Skin.Length)],
                DarkHair * Range(.72f, 2.3f), Range(.85f, 1.12f), Range(0f, 2f * Mathf.PI),
                gesture, random.NextDouble() < .34));
        }

        internal void Present(Vector3 playerPosition, float energy, float flagLift, float eventAge, Shape box, Shape round)
        {
            if (!played && !float.IsPositiveInfinity(eventAge))
            {
                played = true;
                foreach (AudioSource voice in cheers)
                    if (voice.clip)
                        voice.PlayOneShot(voice.clip, finishZone ? .59f : .5f);
            }

            foreach (AudioSource bed in beds)
                bed.volume = (finishZone ? .11f : .16f) + .082f * energy;
            float distance = Vector3.Dot(playerPosition - origin.position, layoutRotation * Vector3.forward);
            bool visible = distance > -142f && distance < 62f;
            renderer.enabled = visible;
            if (!visible)
            {
                flash.enabled = false;
                return;
            }

            float time = Time.time;
            if (phones.Count > 0 && time >= nextFlash)
            {
                nextFlash = time + Range(.54f, 1.7f) / (1f + 1.65f * energy);
                flashingPhone = PickPhone();
                flashStart = time;
            }

            float pulse = flashingPhone >= 0 ? Mathf.Clamp01(1f - (time - flashStart) / .105f) : 0f;
            flash.enabled = pulse > 0f;
            flash.intensity = pulse * 5.2f;
            buffer.Begin();
            for (int i = 0; i < people.Count; i++)
                DrawPerson(people[i], time, energy, flagLift, eventAge, i == flashingPhone ? pulse : 0f, box, round);
            buffer.Commit();
        }

        private int PickPhone()
        {
            int first = random.Next(phones.Count);
            Camera view = Camera.main;
            if (finishZone || !view)
                return phones[first];

            for (int i = 0; i < phones.Count; i++)
            {
                int index = phones[(first + i) % phones.Count];
                Person person = people[index];
                Vector3 sample = view.WorldToViewportPoint(origin.position + person.position + Vector3.up * (person.size * 1.48f));
                if (sample.z > 1f && sample.x > .025f && sample.x < .975f && sample.y > .05f && sample.y < .95f)
                    return index;
            }
            return -1;
        }

        private void DrawPerson(Person p, float time, float energy, float lift, float eventAge, float pulse, Shape box, Shape round)
        {
            bool official = p.gesture == Gesture.Official;
            float idle = time * 1.85f + p.phase;
            float motion = time * (3.1f + p.size * 1.45f) + p.phase;
            float bounce = official ? 0f : .009f * Mathf.Sin(idle) + energy * .069f
                * Mathf.Max(0f, Mathf.Sin(motion * 1.34f));
            float sway = official ? 0f : .022f * Mathf.Sin(idle);
            var torsoOffset = new Vector3(sway, bounce, 0f);
            Part(p, round, new Vector3(0f, 1.13f, 0f) + torsoOffset, new Vector3(.47f, .55f, .245f), p.shirt);
            Part(p, round, new Vector3(0f, .89f, 0f) + torsoOffset, new Vector3(.36f, .19f, .22f), p.trousers);
            Part(p, round, new Vector3(0f, 1.40f, .01f) + torsoOffset, new Vector3(.135f, .17f, .126f), p.skin);
            var head = new Vector3(sway * 1.35f, 1.565f + bounce, .016f + .021f * Mathf.Sin(idle));
            Part(p, round, head, new Vector3(.223f, .278f, .223f), p.skin);
            Part(p, round, head + new Vector3(0f, .084f, -.016f), new Vector3(.228f, .143f, .221f),
                p.cap ? p.shirt * .68f : p.hair);
            if (p.cap)
                Part(p, box, head + new Vector3(0f, .046f, .097f), new Vector3(.169f, .026f, .126f), p.shirt * .68f);
            Part(p, round, head + new Vector3(0f, -.019f, .102f), new Vector3(.054f, .06f, .062f), p.skin);

            for (int side = -1; side <= 1; side += 2)
            {
                float foot = side * .124f;
                Vector3 hip = new Vector3(side * .105f, .89f, 0f) + torsoOffset;
                Vector3 knee = new Vector3(foot, .48f, .016f + .48f * bounce);
                Vector3 ankle = new Vector3(foot * 1.09f, .11f, side * .032f);
                Limb(p, round, hip, knee, .161f, p.trousers);
                Limb(p, round, knee, ankle, .133f, p.trousers);
                Part(p, round, ankle + new Vector3(0f, -.057f, .043f), new Vector3(.161f, .11f, .283f), Boots);

                Vector3 shoulder = new Vector3(side * .216f, 1.337f, .01f) + torsoOffset;
                ArmPose(p.gesture, side, motion, energy, out Vector3 elbow, out Vector3 hand);
                if (official)
                {
                    float raised = finishZone ? .43f + .33f * Mathf.Exp(-eventAge * .18f) * Mathf.Sin(time * 8.7f + side)
                        : lift;
                    elbow = new Vector3(side * .263f, 1.12f + .37f * raised, .13f);
                    hand = new Vector3(side * .31f, 1.065f + .59f * raised, .29f);
                    DrawFlag(p, hand, side, raised, time, box, round);
                }

                elbow += torsoOffset;
                hand += torsoOffset;
                Limb(p, round, shoulder, elbow, .146f, p.shirt);
                Limb(p, round, elbow, hand, .106f, p.skin);
                Part(p, round, hand, new Vector3(.097f, .128f, .091f), p.skin);
                if (p.gesture == Gesture.Phone && side == 1)
                {
                    Vector3 camera = hand + new Vector3(-.044f, .039f, .063f);
                    Part(p, box, camera, new Vector3(.085f, .146f, .037f), Phone);
                    Part(p, box, camera + Vector3.forward * .023f, Vector3.one * (.028f + pulse * .073f),
                        new Color(.78f, .86f, 1f), emission: pulse);
                    if (pulse > 0f)
                        flash.transform.position = origin.position + layoutRotation * (p.position + p.facing * (camera * p.size));
                }
            }
        }

        private static void ArmPose(Gesture gesture, int side, float t, float energy, out Vector3 elbow, out Vector3 hand)
        {
            switch (gesture)
            {
                case Gesture.Phone:
                    elbow = new Vector3(side * .24f, 1.216f, .19f);
                    hand = new Vector3(side * .105f, 1.48f + .021f * Mathf.Sin(t), .34f);
                    break;
                case Gesture.Clap:
                    float apart = .041f + .143f * (.5f + .5f * Mathf.Sin(1.83f * t));
                    elbow = new Vector3(side * .265f, 1.15f, .131f);
                    hand = new Vector3(side * apart, 1.339f + .038f * energy, .34f - apart * .24f);
                    break;
                case Gesture.Wave when side < 0:
                    elbow = new Vector3(-.337f, 1.47f, .037f);
                    hand = new Vector3(-.32f + .126f * Mathf.Sin(t * 1.65f), 1.755f + .133f * energy, .152f);
                    break;
                case Gesture.Cheer:
                    float raise = Mathf.Lerp(.33f, 1f, energy) * (.7f + .30f * Mathf.Sin(t + side));
                    elbow = new Vector3(side * .35f, 1.26f + .254f * raise, .088f);
                    hand = new Vector3(side * (.39f + .087f * raise), 1.27f + .647f * raise, .189f);
                    break;
                default:
                    elbow = new Vector3(side * .243f, 1.08f, .01f + .038f * Mathf.Sin(t));
                    hand = new Vector3(side * .25f, .831f, .043f + .07f * Mathf.Sin(t));
                    break;
            }
        }

        private void DrawFlag(Person p, Vector3 grip, int side, float lift, float time, Shape box, Shape round)
        {
            float angle = Mathf.Lerp(-105f, 14f, Mathf.Clamp01(lift));
            Quaternion tilt = Quaternion.Euler(angle, 0f, 0f);
            Vector3 tip = grip + tilt * (Vector3.up * .67f);
            Limb(p, round, grip - tilt * (Vector3.up * .09f), tip, .028f, new Color(.54f,.57f,.62f));
            const float panelWidth = .090f, panelHeight = .105f;
            for (int column = 0; column < 4; column++)
            {
                for (int row = 0; row < 3; row++)
                {
                    float flutter = .031f * column * Mathf.Sin(time * 8.1f - column * .72f + row * .5f + side);
                    Vector3 cell = new Vector3(-side * (column + .5f) * panelWidth,
                        .575f - row * panelHeight, flutter);
                    Color color = finishZone ? ((row + column) % 2 == 0 ? White : Boots)
                        : column == 3 ? White : new Color(.18f, .86f, .33f);
                    Part(p, box, grip + tilt * cell, new Vector3(panelWidth + .006f, panelHeight + .006f, .021f), color, tilt);
                }
            }
        }

        private void Limb(Person p, Shape shape, Vector3 a, Vector3 b, float width, Color color)
        {
            Vector3 span = b - a;
            Part(p, shape, (a + b) * .5f, new Vector3(width, span.magnitude + width * .44f, width), color,
                Quaternion.FromToRotation(Vector3.up, span));
        }

        private void Part(Person p, Shape shape, Vector3 center, Vector3 size, Color color,
            Quaternion? rotation = null, float emission = 0f)
            => buffer.Stamp(shape, p.position + p.facing * (center * p.size), p.facing * (rotation ?? Quaternion.identity),
                size * p.size, new Color(color.r, color.g, color.b, emission));

        private float Range(float low, float high) => low + (float)random.NextDouble() * (high - low);

        private static AudioSource Voice(GameObject owner, AudioClip clip, bool loop)
        {
            var source = owner.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = loop;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 10f;
            source.maxDistance = 82f;
            source.dopplerLevel = 0f;
            source.spread = 55f;
            source.priority = 95;
            return source;
        }
    }

    private sealed class MeshBuffer
    {
        private readonly List<Vector3> vertices = new();
        private readonly List<Vector3> normals = new();
        private readonly List<Color> colors = new();
        private readonly List<int> triangles = new();
        private bool assembled;

        internal Mesh Mesh { get; }

        internal MeshBuffer(GameObject owner, Material material)
        {
            Mesh = new Mesh { name = owner.name, indexFormat = IndexFormat.UInt32 };
            Mesh.MarkDynamic();
            owner.AddComponent<MeshFilter>().sharedMesh = Mesh;
            var renderer = owner.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        internal void Begin()
        {
            vertices.Clear();
            normals.Clear();
            colors.Clear();
        }

        internal void Stamp(Shape shape, Vector3 center, Quaternion rotation, Vector3 size, Color color)
        {
            if (!assembled)
                foreach (int index in shape.triangles)
                    triangles.Add(vertices.Count + index);

            Matrix4x4 pose = Matrix4x4.TRS(center, rotation, size);
            for (int i = 0; i < shape.vertices.Count; i++)
            {
                vertices.Add(pose.MultiplyPoint3x4(shape.vertices[i]));
                normals.Add(rotation * shape.normals[i]);
                colors.Add(color);
            }
        }

        internal void Commit()
        {
            Mesh.SetVertices(vertices);
            Mesh.SetNormals(normals);
            Mesh.SetColors(colors);
            if (!assembled)
            {
                Mesh.SetTriangles(triangles, 0);
                Mesh.bounds = new Bounds(new Vector3(0f, 1.3f, -6f), new Vector3(27f, 4.6f, 64f));
                triangles.Clear();
                assembled = true;
            }
        }
    }

    private sealed class Shape
    {
        internal readonly List<Vector3> vertices = new();
        internal readonly List<Vector3> normals = new();
        internal readonly List<int> triangles = new();

        internal static Shape Box()
        {
            var shape = new Shape();
            foreach (Vector3 normal in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
            {
                Vector3 basis = Mathf.Abs(normal.y) > .5f ? Vector3.forward : Vector3.up;
                Vector3 right = Vector3.Cross(basis, normal);
                Vector3 up = Vector3.Cross(normal, right);
                int index = shape.vertices.Count;
                shape.vertices.Add((normal - right - up) * .5f);
                shape.vertices.Add((normal + right - up) * .5f);
                shape.vertices.Add((normal + right + up) * .5f);
                shape.vertices.Add((normal - right + up) * .5f);
                for (int i = 0; i < 4; i++)
                    shape.normals.Add(normal);
                shape.triangles.AddRange(new[] { index, index + 1, index + 2, index, index + 2, index + 3 });
            }
            return shape;
        }

        internal static Shape Round()
        {
            const int sides = 8, rings = 4;
            var shape = new Shape();
            for (int row = 0; row <= rings; row++)
            {
                float pitch = Mathf.PI * row / rings;
                for (int col = 0; col < sides; col++)
                {
                    float yaw = 2f * Mathf.PI * col / sides;
                    var normal = new Vector3(Mathf.Sin(pitch) * Mathf.Cos(yaw), Mathf.Cos(pitch),
                        Mathf.Sin(pitch) * Mathf.Sin(yaw));
                    shape.vertices.Add(normal * .5f);
                    shape.normals.Add(normal);
                    if (row == rings)
                        continue;
                    int a = row * sides + col, b = row * sides + (col + 1) % sides;
                    if (row > 0)
                        shape.triangles.AddRange(new[] { a, b, a + sides });
                    if (row < rings - 1)
                        shape.triangles.AddRange(new[] { b, b + sides, a + sides });
                }
            }
            return shape;
        }
    }
}

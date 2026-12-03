using System.Collections.Generic;
using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(Rigidbody))]
public sealed class RaceTrafficCone : MonoBehaviour
{
    [SerializeField] private DragRace race;
    [SerializeField] private AudioClip impactSound;
    [SerializeField, Min(1f)] private float approachDistance = 255f;
    [SerializeField, Range(0f, 0.35f)] private float speedLoss = 0.28f;

    private Mesh mesh;
    private AudioSource impactVoice;
    private Rigidbody body;
    private Collider[] coneColliders;
    private Renderer coneRenderer;
    private MaterialPropertyBlock orangeProperties;
    private Color baseGlow;
    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

    internal bool WasHit { get; private set; }
    internal float ApproachDistance => approachDistance;

    private void OnEnable()
    {
        mesh = CreateMesh();
        GetComponent<MeshFilter>().sharedMesh = mesh;
        if (!Application.IsPlaying(gameObject))
            return;

        body = GetComponent<Rigidbody>();
        coneColliders = GetComponents<Collider>();
        coneRenderer = GetComponent<MeshRenderer>();
        Material[] materials = coneRenderer.sharedMaterials;
        if (materials.Length > 1 && materials[1])
        {
            baseGlow = materials[1].GetColor(EmissionColor);
            orangeProperties = new MaterialPropertyBlock();
        }
        impactVoice = gameObject.AddComponent<AudioSource>();
        impactVoice.playOnAwake = false;
        impactVoice.spatialBlend = 0.24f;
        impactVoice.dopplerLevel = 0f;
        impactVoice.minDistance = 5f;
        impactVoice.maxDistance = 35f;
    }

    private void Update()
    {
        if (orangeProperties == null)
            return;
        float pulse = 0.5f - 0.5f * Mathf.Cos(Time.time * (2f * Mathf.PI / 1.15f));
        coneRenderer.GetPropertyBlock(orangeProperties, 1);
        orangeProperties.SetColor(EmissionColor, baseGlow * (WasHit ? 1f : 1f + 2.5f * pulse));
        coneRenderer.SetPropertyBlock(orangeProperties, 1);
    }

    private void OnDisable()
    {
        if (!mesh)
            return;
        GetComponent<MeshFilter>().sharedMesh = null;
        if (Application.IsPlaying(gameObject))
            Destroy(mesh);
        else
            DestroyImmediate(mesh);
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!Application.IsPlaying(gameObject) || WasHit || !race || race.IsStaging || !collision.rigidbody
            || !collision.rigidbody.TryGetComponent(out CarController car) || (car != race.Player && car != race.Rival))
            return;

        WasHit = true;
        car.HitRaceObstacle(speedLoss, useIncomingSpeed: true);
        IgnoreCarContacts(race.Player);
        IgnoreCarContacts(race.Rival);

        Vector3 forward = Vector3.ProjectOnPlane(car.transform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        float hitSide = Vector3.Dot(transform.position - collision.GetContact(0).point, right);
        // A square hit sends the cone down the hit lane. An edge hit adds a lateral kick.
        Vector3 direction = (forward + right * Mathf.Clamp(hitSide * 2.8f, -0.50f, 0.70f)).normalized;
        float kick = Mathf.Clamp(collision.relativeVelocity.magnitude * 0.13f, 1.5f, 7.5f);
        body.linearVelocity = direction * kick + Vector3.up * (0.6f + 0.10f * kick);
        body.angularVelocity = Vector3.Cross(Vector3.up, direction) * (3f + 0.53f * kick) + Vector3.up * 0.9f;
        if (impactSound)
            impactVoice.PlayOneShot(impactSound, 0.78f);
    }

    private void IgnoreCarContacts(CarController car)
    {
        if (!car)
            return;
        foreach (Collider carCollider in car.GetComponentsInChildren<Collider>())
            foreach (Collider coneCollider in coneColliders)
                Physics.IgnoreCollision(carCollider, coneCollider);
    }

    private static Mesh CreateMesh()
    {
        var vertices = new List<Vector3>();
        var rubber = new List<int>();
        var orange = new List<int>();
        var reflective = new List<int>();
        AddProfile(vertices, 4, Mathf.PI / 4f,
            new[] { new Vector2(0.006f, 0.36f), new Vector2(0.024f, 0.396f),
                new Vector2(0.074f, 0.396f), new Vector2(0.097f, 0.36f) },
            new[] { rubber, rubber, rubber });
        AddProfile(vertices, 20, 0f,
            new[] { new Vector2(0.08f, 0.216f), new Vector2(0.14f, 0.197f), new Vector2(0.36f, 0.153f),
                new Vector2(0.51f, 0.126f), new Vector2(0.61f, 0.108f), new Vector2(0.77f, 0.079f),
                new Vector2(0.965f, 0.042f), new Vector2(1.015f, 0.032f) },
            new[] { orange, orange, reflective, orange, reflective, orange, orange });
        var result = new Mesh { name = "Traffic Cone", hideFlags = HideFlags.HideAndDontSave };
        result.SetVertices(vertices);
        result.subMeshCount = 3;
        result.SetTriangles(rubber, 0);
        result.SetTriangles(orange, 1);
        result.SetTriangles(reflective, 2);
        result.RecalculateNormals();
        return result;
    }

    private static void AddProfile(List<Vector3> vertices, int sides, float rotation, Vector2[] profile, List<int>[] strips)
    {
        int start = vertices.Count;
        foreach (Vector2 ring in profile)
        {
            for (int i = 0; i < sides; i++)
            {
                float angle = rotation + i * 2f * Mathf.PI / sides;
                vertices.Add(new Vector3(Mathf.Cos(angle) * ring.y, ring.x, Mathf.Sin(angle) * ring.y));
            }
        }

        for (int ring = 0; ring < strips.Length; ring++)
        {
            for (int i = 0; i < sides; i++)
            {
                int index = start + ring * sides + i;
                int next = start + ring * sides + (i + 1) % sides;
                AddTriangle(strips[ring], index, index + sides, next);
                AddTriangle(strips[ring], next, index + sides, next + sides);
            }
        }

        int top = start + (profile.Length - 1) * sides;
        for (int i = 1; i < sides - 1; i++)
        {
            AddTriangle(strips[0], start, start + i, start + i + 1);
            AddTriangle(strips[^1], top, top + i + 1, top + i);
        }
    }

    private static void AddTriangle(List<int> indices, int a, int b, int c)
    {
        indices.Add(a);
        indices.Add(b);
        indices.Add(c);
    }
}

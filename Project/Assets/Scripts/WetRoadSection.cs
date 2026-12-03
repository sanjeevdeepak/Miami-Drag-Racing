using System.Collections.Generic;
using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(BoxCollider))]
public sealed class WetRoadSection : MonoBehaviour
{
    [SerializeField] private Renderer roadRenderer;
    [SerializeField, Range(0.2f, 1f)] private float gripMultiplier = 0.34f;
    [SerializeField, Min(0.1f)] private float edgeBlend = 6f;

    private static readonly int PatchBounds = Shader.PropertyToID("_DampPatchBounds");
    private static readonly int PatchBlend = Shader.PropertyToID("_DampPatchBlend");
    private readonly Dictionary<Collider, CarController> contacts = new();
    private readonly List<Collider> staleContacts = new();
    private BoxCollider volume;

    internal float GripMultiplier => gripMultiplier;

    private void OnEnable()
    {
        volume = GetComponent<BoxCollider>();
        volume.isTrigger = true;
        UpdateAppearance(true);
    }

    private void OnValidate()
    {
        volume = GetComponent<BoxCollider>();
        if (volume)
            volume.isTrigger = true;
        UpdateAppearance(isActiveAndEnabled);
    }

    private void UpdateAppearance(bool visible)
    {
        if (!roadRenderer || !volume)
            return;
        var properties = new MaterialPropertyBlock();
        roadRenderer.GetPropertyBlock(properties);
        Bounds bounds = volume.bounds;
        properties.SetVector(PatchBounds, visible
            ? new Vector4(bounds.center.x, bounds.center.z, bounds.extents.x, bounds.extents.z)
            : Vector4.zero);
        properties.SetFloat(PatchBlend, edgeBlend);
        roadRenderer.SetPropertyBlock(properties);
    }

    internal float WetnessAt(Vector3 position)
    {
        if (!isActiveAndEnabled || !volume || !volume.enabled)
            return 0f;
        Bounds bounds = volume.bounds;
        if (position.y < bounds.min.y || position.y > bounds.max.y)
            return 0f;
        float x = position.x - bounds.center.x;
        float z = position.z - bounds.center.z;
        float across = bounds.extents.x - Mathf.Abs(x + 0.18f * Mathf.Sin(z * 0.19f)
            + 0.1f * Mathf.Sin(z * 0.73f));
        float along = bounds.extents.z - Mathf.Abs(z) - 0.4f * Mathf.Sin(x * 1.3f);
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.8f, across))
            * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, edgeBlend, along));
    }

    private void OnTriggerEnter(Collider other) => Register(other);
    private void OnTriggerStay(Collider other) => Register(other);

    private void Register(Collider other)
    {
        if (other.isTrigger || !other.attachedRigidbody
            || !other.attachedRigidbody.TryGetComponent(out CarController car) || !car.isActiveAndEnabled)
            return;
        if (!contacts.ContainsKey(other))
            contacts.Add(other, car);
        car.EnterWetRoad(this);
    }

    private void OnTriggerExit(Collider other) => Remove(other);

    private void Remove(Collider other)
    {
        if (!contacts.TryGetValue(other, out CarController car))
            return;
        contacts.Remove(other);
        // A car may have several colliders; one contact leaving must not clear the others.
        if (car && !contacts.ContainsValue(car))
            car.ExitWetRoad(this);
    }

    private void FixedUpdate()
    {
        staleContacts.Clear();
        foreach (var contact in contacts)
            if (!contact.Key || !contact.Key.enabled || !contact.Key.gameObject.activeInHierarchy
                || !contact.Value || !contact.Value.isActiveAndEnabled)
                staleContacts.Add(contact.Key);
        foreach (Collider contact in staleContacts)
            Remove(contact);
    }

    private void OnDisable()
    {
        foreach (CarController car in contacts.Values)
            if (car)
                car.ExitWetRoad(this);
        contacts.Clear();
        staleContacts.Clear();
        UpdateAppearance(false);
    }
}

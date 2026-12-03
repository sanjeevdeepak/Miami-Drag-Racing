using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public sealed class TunnelTrafficGate : MonoBehaviour
{
    [SerializeField] private TunnelTraffic traffic;
    [SerializeField] private bool entrance;

    private void OnTriggerEnter(Collider other) => CheckCar(other);
    private void OnTriggerStay(Collider other) => CheckCar(other);

    private void CheckCar(Collider other)
    {
        if (traffic && other.attachedRigidbody && other.attachedRigidbody.TryGetComponent(out CarController car))
            traffic.CrossGate(car, entrance);
    }
}

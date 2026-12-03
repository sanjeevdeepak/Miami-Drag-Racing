using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public sealed class RaceCourseGate : MonoBehaviour
{
    internal enum Section { Roadworks, BendEntry, BendExit, FinalNitrous, FinalGauntlet, FinalObstacle }

    [SerializeField] private DragRace race;
    [SerializeField] private Section section;
    [SerializeField] private int obstacleIndex;

    private void OnTriggerEnter(Collider other)
    {
        if (race && !other.isTrigger && other.attachedRigidbody && other.attachedRigidbody.TryGetComponent(out CarController car)
            && Vector3.Dot(car.RaceVelocity, transform.forward) >= 0f)
        {
            if (section == Section.FinalObstacle)
                race.HitFinalObstacle(car, obstacleIndex);
            else
                race.CrossFinalGate(car, section);
        }
    }
}

using UnityEngine;
using UnityEngine.SceneManagement;

public class TitleScreenController : MonoBehaviour
{
    [SerializeField] private AudioClip startSound;

    private void Start()
    {
        int race = SceneUtility.GetBuildIndexByScenePath("Assets/Scenes/DragRacing.unity");
        RaceTitleScreen.Show(() => RaceTransition.Begin(race, startSound));
    }
}

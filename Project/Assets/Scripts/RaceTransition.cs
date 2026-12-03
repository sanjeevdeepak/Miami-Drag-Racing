using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

internal sealed class RaceTransition : MonoBehaviour
{
    private const float FadeOutSeconds = 0.25f;
    private const float FadeInSeconds = 0.34f;
    private static RaceTransition active;
    private CanvasGroup curtain;

    internal static bool IsActive => active != null;
    internal static float Blackout => active ? active.curtain.alpha : 0f;

    internal static bool Begin(int buildIndex, AudioClip confirmation)
    {
        if (buildIndex < 0 || buildIndex >= SceneManager.sceneCountInBuildSettings)
            return false;

        return StartFade(buildIndex, null, confirmation);
    }

    internal static bool Reveal(Action onBlack, AudioClip confirmation) => StartFade(-1, onBlack, confirmation);

    private static bool StartFade(int buildIndex, Action onBlack, AudioClip confirmation)
    {
        if (IsActive)
            return false;

        CanvasGroup fade = CreateCurtain("Race Fade", 0f, short.MaxValue);
        GameObject root = fade.gameObject;
        DontDestroyOnLoad(root);
        active = root.AddComponent<RaceTransition>();
        active.curtain = fade;

        AudioSource audio = root.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.spatialBlend = 0f;
        if (confirmation)
        {
            audio.clip = confirmation;
            audio.volume = 0.7f;
            audio.Play();
        }

        active.StartCoroutine(active.Transition(buildIndex, onBlack));
        return true;
    }

    internal static CanvasGroup CreateCurtain(string name, float opacity, int order)
    {
        var root = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        CanvasGroup group = root.GetComponent<CanvasGroup>();
        group.alpha = opacity;
        group.blocksRaycasts = false;
        group.interactable = false;
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;

        var cover = new GameObject("Black", typeof(RectTransform), typeof(Image));
        var rect = (RectTransform)cover.transform;
        rect.SetParent(root.transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        Image image = cover.GetComponent<Image>();
        image.color = Color.black;
        image.raycastTarget = false;

        return group;
    }

    private IEnumerator Transition(int buildIndex, Action onBlack)
    {
        yield return Fade(1f, FadeOutSeconds);
        yield return null;
        onBlack?.Invoke();
        if (buildIndex >= 0)
            yield return SceneManager.LoadSceneAsync(buildIndex, LoadSceneMode.Single);

        DragRace race = FindFirstObjectByType<DragRace>();
        RaceChaseCamera chase = FindFirstObjectByType<RaceChaseCamera>();
        if (race && race.Player && race.Rival && chase)
        {
            float deadline = Time.realtimeSinceStartup + 2f;
            while (chase && !chase.HasGridView && Time.realtimeSinceStartup < deadline)
                yield return null;
        }

        yield return null;
        yield return Fade(0f, FadeInSeconds);
        Destroy(gameObject);
    }

    private IEnumerator Fade(float to, float seconds)
    {
        float from = curtain.alpha;
        float elapsed = 0f;
        while (elapsed < seconds)
        {
            yield return null;
            // Keep the picture and soundtrack ramp visible through a slow frame.
            elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            curtain.alpha = Mathf.SmoothStep(from, to, Mathf.Clamp01(elapsed / seconds));
        }
    }

    private void OnDestroy()
    {
        if (active == this)
            active = null;
    }
}

using System;
using UnityEngine;
using UnityEngine.UI;

internal sealed class RaceTitleScreen : MonoBehaviour
{
    private static RaceTitleScreen active;

    internal static bool HasStarted { get; private set; }
    internal static bool IsVisible => active != null;

    private RawImage title, halo, prompt;
    private Func<bool> startRace;
    private float age;
    private bool leaving;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession()
    {
        active = null;
        HasStarted = false;
    }

    internal static void Show(Func<bool> onStart)
    {
        if (IsVisible)
            return;

        CanvasGroup backdrop = RaceTransition.CreateCurtain("Miami Drag Racing Title", 1f, short.MaxValue - 1);
        GameObject root = backdrop.gameObject;
        var scale = root.AddComponent<CanvasScaler>();
        scale.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scale.referenceResolution = new Vector2(1920f, 1080f);
        scale.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        active = root.AddComponent<RaceTitleScreen>();
        active.startRace = onStart;
        Texture2D lettering = Resources.Load<Texture2D>("Race Menu/Title Lettering");
        Texture2D light = Resources.Load<Texture2D>("Race Menu/Title Glow");
        // Locations in the artwork atlas, measured from its top edge.
        Rect titleArea = AtlasRect(0f, 246f, 1536f, 410f);
        Rect promptArea = AtlasRect(200f, 654f, 1150f, 136f);
        active.halo = active.AddLayer("Neon Glow", light, new Rect(0f, 0f, 1f, 1f), 1170f, 58f);
        active.title = active.AddLayer("Miami Drag Racing", lettering, titleArea, 1170f, 58f);
        active.prompt = active.AddLayer("Press Space to Start", lettering, promptArea, 510f, -133f);
    }

    internal static void Close()
    {
        if (active)
            Destroy(active.gameObject);
    }

    private static Rect AtlasRect(float x, float top, float width, float height)
        => new Rect(x / 1536f, 1f - (top + height) / 1024f, width / 1536f, height / 1024f);

    private RawImage AddLayer(string label, Texture2D texture, Rect area, float width, float y)
    {
        GameObject layer = new GameObject(label, typeof(RectTransform), typeof(RawImage));
        RectTransform rect = (RectTransform)layer.transform;
        rect.SetParent(transform, false);
        rect.anchoredPosition = Vector2.up * y;
        float aspect = texture ? texture.height * area.height / (texture.width * area.width) : 0.2f;
        rect.sizeDelta = new Vector2(width, width * aspect);
        RawImage graphic = layer.GetComponent<RawImage>();
        graphic.texture = texture;
        graphic.uvRect = area;
        graphic.raycastTarget = false;
        graphic.enabled = texture != null;
        return graphic;
    }

    private void Update()
    {
        age += Time.unscaledDeltaTime;
        float pulse = (1f - Mathf.Cos(age * 1.75f)) * 0.5f;
        float brightness = Mathf.Lerp(0.94f, 1f, pulse);
        title.color = new Color(brightness, brightness, brightness, 1f);
        halo.color = new Color(1f, 1f, 1f, Mathf.Lerp(0.25f, 0.79f, pulse));

        float flicker = Mathf.Repeat(age, 5.2f);
        bool blink = (flicker > 4.58f && flicker < 4.68f) || (flicker > 4.84f && flicker < 4.93f);
        prompt.color = new Color(1f, 1f, 1f, blink && !leaving ? 0f : 1f);

        if (!leaving && Input.GetKeyDown(KeyCode.Space) && startRace())
            HasStarted = leaving = true;
    }

    private void OnDestroy()
    {
        if (active == this)
            active = null;
    }
}

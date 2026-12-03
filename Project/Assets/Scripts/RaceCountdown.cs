using UnityEngine;
using UnityEngine.UI;

public sealed class RaceCountdown : MaskableGraphic
{
    [SerializeField] private DragRace race;
    [SerializeField] private Font numberFont;
    [SerializeField] private Font labelFont;

    private static readonly string[] Beats = { "GO!", "1", "2", "3" };
    private static readonly Color Pink = new Color(1f, 0.20f, 0.61f);
    private static readonly Color Gold = new Color(1f, 0.68f, 0.23f);
    private static readonly Color Ice = new Color(0.38f, 0.87f, 1f);
    private static readonly Color White = new Color(1f, 0.97f, 0.98f);
    private static readonly Vector2 OpeningCenter = Vector2.up * 240f;

    private Text title, echo, replay, key;
    private GameObject openingCard;
    private int lastBeat = -1;
    private bool showingResult;
    private float opacity;

    protected override void Awake()
    {
        base.Awake();
        if (!Application.isPlaying || !race || !numberFont)
            return;

        raycastTarget = false;
        echo = Label("Race Title Shadow", 126, numberFont, false);
        title = Label("Race Title", 126, numberFont, true);
        if (race.IsOpening)
            CreateOpeningCard(labelFont ? labelFont : numberFont);
    }

    private void CreateOpeningCard(Font menuFont)
    {
        openingCard = new GameObject("Ocean Drive Opening", typeof(RectTransform));
        openingCard.layer = gameObject.layer;
        var rect = (RectTransform)openingCard.transform;
        rect.SetParent(transform, false);
        rect.anchoredPosition = OpeningCenter;

        OpeningLabel("Event", "MIAMI DRAG RACING", 39, numberFont, 75f, 48f, White);
        OpeningLabel("Prize", "$10,000 CASH POT", 64, numberFont, 21f, 75f, new Color32(255, 112, 176, 255));
        OpeningLabel("Story", "The Ferrari runs this strip.\nBeat the defending champ and take the whole pot.",
            31, menuFont, -41f, 88f, White);
        OpeningLabel("Race", "ENTER — RACE", 27, menuFont, -101f, 37f, White);
        SetVerticesDirty();
    }

    private void OpeningLabel(string name, string text, int size, Font font, float y, float height, Color color)
    {
        Text label = Label(name, size, font, false, openingCard.transform);
        label.text = text;
        label.rectTransform.sizeDelta = new Vector2(620f, height);
        PositionLabel(label, Vector2.up * y, color, 1f);
    }

    private Text Label(string labelName, int size, Font font, bool outline, Transform parent = null)
    {
        var child = new GameObject(labelName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        child.layer = gameObject.layer;
        child.transform.SetParent(parent ? parent : transform, false);
        Text label = child.GetComponent<Text>();
        label.font = font;
        label.fontSize = size;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.alignment = TextAnchor.MiddleCenter;
        label.raycastTarget = false;
        label.rectTransform.sizeDelta = new Vector2(760f, 180f);
        if (outline)
        {
            var stroke = child.AddComponent<Outline>();
            stroke.effectColor = new Color(0.018f, 0.009f, 0.029f, 0.87f);
            stroke.effectDistance = new Vector2(1.15f, -1.15f);
        }
        return label;
    }

    private void LateUpdate()
    {
        if (!title)
            return;

        if (race.IsOpening)
            return;
        if (openingCard && openingCard.activeSelf)
        {
            openingCard.SetActive(false);
            SetVerticesDirty();
        }

        bool won = race.PlayerWon;
        if (race.ResultReady)
        {
            if (!showingResult)
            {
                showingResult = true;
                Font menuFont = labelFont ? labelFont : numberFont;
                replay = Label("Race Again", 33, menuFont, true);
                key = Label("Replay Key", 32, menuFont, true);
                replay.text = "RACE AGAIN?";
                key.text = "E";
                title.fontSize = echo.fontSize = won ? 78 : 105;
                title.text = echo.text = won ? "YOU WIN • $10,000" : "YOU LOSE";
                SetVerticesDirty();
            }
            opacity = 1f;
            SetTitle(Vector2.up * 21f, won ? Gold : Pink, new Color(1f, 0.96f, 0.89f));
            PositionLabel(replay, new Vector2(-20f, -63f), Color.white, 1f);
            PositionLabel(key, new Vector2(111f, -62f), Ice, 1f);
            return;
        }

        int beat = race.CountdownBeat;
        if (beat != lastBeat)
        {
            lastBeat = beat;
            title.text = echo.text = beat < 0 ? "" : Beats[beat];
            title.fontSize = echo.fontSize = 126;
            SetVerticesDirty();
        }

        if (beat < 0)
        {
            opacity = 0f;
            return;
        }

        bool go = beat == 0;
        opacity = 1f;
        SetTitle(new Vector2(0f, 59f), go ? Gold : Pink,
            new Color(1f, 0.97f, 0.93f));
    }

    private void SetTitle(Vector2 center, Color accent, Color ink)
    {
        PositionLabel(title, center, ink, opacity);
        PositionLabel(echo, center - new Vector2(3f, 3f), accent, opacity * 0.28f);
    }

    private static void PositionLabel(Text label, Vector2 center, Color color, float alpha)
    {
        label.rectTransform.anchoredPosition = center;
        label.rectTransform.localScale = Vector3.one;
        color.a = alpha;
        label.color = color;
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (openingCard && race.IsOpening)
        {
            Panel(mesh, OpeningCenter, 680f, 250f, 8f,
                new Color32(30, 20, 38, 232), new Color32(12, 10, 25, 228));
            Panel(mesh, OpeningCenter + Vector2.up * 125f, 680f, 3f, 7f, Pink, Pink);
            Panel(mesh, OpeningCenter - Vector2.up * 80f, 490f, 1f, 0f,
                WithAlpha(Pink, 0.43f), WithAlpha(Pink, 0.43f));
            return;
        }
        if (opacity <= 0f || (!showingResult && lastBeat < 0))
            return;

        bool go = lastBeat == 0;
        Color accent = showingResult ? (race.PlayerWon ? Gold : Pink) : go ? Gold : Pink;
        Vector2 center = Vector2.up * (showingResult ? 0f : 59f);
        float halfWidth = showingResult ? (race.PlayerWon ? 318f : 231f) : go ? 154f : 79f;
        float height = showingResult ? 178f : 112f;
        Panel(mesh, center, halfWidth * 2f, height, 6f,
            WithAlpha(new Color(0.050f, 0.047f, 0.102f), opacity * 0.89f),
            WithAlpha(new Color(0.018f, 0.018f, 0.038f), opacity * 0.88f));
        float rim = height * 0.5f;
        Color stripes = new Color(0.52f, 0.60f, 0.79f, opacity * 0.036f);
        for (float y = -rim + 3f; y < rim - 2f; y += 4f)
            Panel(mesh, center + Vector2.up * y, halfWidth * 2f - 14f, 0.9f, 0f,
                stripes, stripes);
        Panel(mesh, center + new Vector2(4f, rim), halfWidth * 2f - 2f,
            2.4f, 1f, WithAlpha(accent, opacity * 0.91f), WithAlpha(accent, opacity * 0.52f));
        Panel(mesh, center + new Vector2(-4f, -rim), halfWidth * 2f - 2f,
            1.3f, 1f, WithAlpha(Ice, opacity * 0.50f), WithAlpha(accent, opacity * 0.41f));

        if (showingResult)
        {
            Vector2 keyCenter = new Vector2(111f, -62f);
            Panel(mesh, keyCenter, 46f, 39f, 4f, WithAlpha(Ice, 0.88f), WithAlpha(Pink, 0.89f));
            Color keyFill = new Color(0.063f, 0.035f, 0.088f);
            Panel(mesh, keyCenter, 42f, 35f, 3f, keyFill, keyFill);
        }
    }

    private static Color WithAlpha(Color tint, float alpha)
    {
        tint.a = alpha;
        return tint;
    }

    private static void Panel(VertexHelper mesh, Vector2 center, float width, float height, float slant, Color top, Color bottom)
    {
        float w = width * 0.5f;
        float h = height * 0.5f;
        int first = mesh.currentVertCount;
        mesh.AddVert(center + new Vector2(-w - slant, -h), bottom, Vector2.zero);
        mesh.AddVert(center + new Vector2(-w + slant, h), top, Vector2.zero);
        mesh.AddVert(center + new Vector2(w + slant, h), top, Vector2.zero);
        mesh.AddVert(center + new Vector2(w - slant, -h), bottom, Vector2.zero);
        mesh.AddTriangle(first, first + 1, first + 2);
        mesh.AddTriangle(first, first + 2, first + 3);
    }
}


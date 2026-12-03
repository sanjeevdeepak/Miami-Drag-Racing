using UnityEngine;
using UnityEngine.UI;

public sealed class RaceChallengeBanner : MaskableGraphic
{
    [SerializeField] private DragRace race;
    [SerializeField] private Font font;

    private Text label;
    private (string heading, string action) displayed;
    private const float TextMargin = 36f;
    private static readonly Color32 Lettering = new Color32(255, 250, 251, 255);
    private static readonly Color32 Pink = new Color32(255, 78, 159, 255);

    protected override void Awake()
    {
        base.Awake();
        if (!Application.isPlaying || !race || !font)
            return;

        raycastTarget = false;
        var textObject = new GameObject("Challenge Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObject.layer = gameObject.layer;
        textObject.transform.SetParent(transform, false);
        label = textObject.GetComponent<Text>();
        label.font = font;
        label.fontSize = 46;
        label.fontStyle = FontStyle.Normal;
        label.supportRichText = true;
        label.alignment = TextAnchor.MiddleCenter;
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = 24;
        label.resizeTextMaxSize = 46;
        label.color = Lettering;
        label.raycastTarget = false;
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = new Vector2(TextMargin, 8f);
        label.rectTransform.offsetMax = new Vector2(-TextMargin, -8f);
        var outline = textObject.AddComponent<Outline>();
        outline.effectColor = new Color32(3, 5, 8, 240);
        outline.effectDistance = new Vector2(1.4f, -1.4f);
    }

    private void LateUpdate()
    {
        if (!label || !race)
            return;

        var cue = race.ChallengeCue;
        if (cue == displayed)
            return;
        displayed = cue;
        string action = cue.action;
        if (string.IsNullOrEmpty(action))
            label.text = string.Empty;
        else
        {
            int space = action.IndexOf(' ');
            label.text = space > 0 ? $"<color=#FF70B0>{action.Substring(0, space)}</color>{action.Substring(space)}" : action;
        }
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (!label || string.IsNullOrEmpty(displayed.action))
            return;

        Rect bounds = GetPixelAdjustedRect();
        float width = Mathf.Min(bounds.width, Mathf.Max(275f, label.preferredWidth + TextMargin * 2f));
        float height = bounds.height;
        Vector2 center = bounds.center;
        Quad(mesh, center, width, height, 11f, new Color32(32, 23, 33, 246), new Color32(10, 9, 13, 249));
        Quad(mesh, center + Vector2.down * (height * .5f - 2f), width - 23f, 3f, 2f, Pink, Pink);
    }

    private static void Quad(VertexHelper mesh, Vector2 position, float width, float height, float skew,
        Color32 top, Color32 bottom)
    {
        float w = width * .5f, h = height * .5f;
        int first = mesh.currentVertCount;
        mesh.AddVert(position + new Vector2(-w - skew, -h), bottom, Vector2.zero);
        mesh.AddVert(position + new Vector2(-w + skew, h), top, Vector2.zero);
        mesh.AddVert(position + new Vector2(w + skew, h), top, Vector2.zero);
        mesh.AddVert(position + new Vector2(w - skew, -h), bottom, Vector2.zero);
        mesh.AddTriangle(first, first + 1, first + 2);
        mesh.AddTriangle(first, first + 2, first + 3);
    }
}

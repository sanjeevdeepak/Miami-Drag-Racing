using UnityEngine;
using UnityEngine.UI;

public sealed class RaceDashboard : MaskableGraphic
{
    [SerializeField] private CarController car;
    [SerializeField] private Text speed;
    [SerializeField] private Text gear;
    [SerializeField] private Font nitrousFont;
    [SerializeField] private DragRace race;
    private const float StartAngle = 210f;
    private const float Sweep = 240f;
    private static readonly Color32 White = new Color32(247, 246, 238, 255);
    private static readonly Color32 Blue = new Color32(105, 198, 255, 255);
    private static readonly Color32 Red = new Color32(248, 76, 68, 255);
    private static readonly Color32 Brass = new Color32(255, 170, 61, 255);

    private (float rpm, float redline, float bandStart, float bandEnd, bool showBand, bool inBand) dialState;
    private int displayedGear;
    private int displayedSpeed = -1;
    private Text[] rpmNumbers;
    private Text nitrousCaption;
    private Text nitrousStatus;
    private CanvasGroup visibility;
    private float nitrousCharge;
    private bool ShowBurnout => race && Application.isPlaying && race.IsBurnout;

    protected override void Awake()
    {
        base.Awake();
        if (!Application.isPlaying || !car || !gear)
            return;

        if (race && race.IsOpening)
        {
            visibility = gameObject.AddComponent<CanvasGroup>();
            visibility.alpha = 0f;
        }
        displayedGear = car.Transmission.GearNumber;
        gear.text = displayedGear.ToString();
        int lastNumber = Mathf.FloorToInt(car.Transmission.GaugeMaxRpm / 1000f);
        rpmNumbers = new Text[lastNumber + 1];
        for (int i = 0; i < rpmNumbers.Length; i++)
        {
            Color32 ink = i * 1000f >= car.Transmission.RedlineRpm ? new Color32(255, 126, 95, 255) : Red;
            rpmNumbers[i] = CreateDialLabel("RPM " + i, i.ToString(), gear.font, 24, ink);
        }
        if (race)
        {
            nitrousCaption = CreateDialLabel("Nitrous Unit", "N2O", nitrousFont ? nitrousFont : gear.font, 17, White);
            nitrousStatus = CreateDialLabel("Nitrous Status", "LOCKED", gear.font, 14, new Color32(156, 170, 178, 255));
        }
        ArrangeNumbers();
    }

    private Text CreateDialLabel(string labelName, string text, Font font, int size, Color32 color)
    {
        var label = new GameObject(labelName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        label.layer = gameObject.layer;
        label.transform.SetParent(transform, false);
        Text type = label.GetComponent<Text>();
        type.font = font;
        type.fontSize = size;
        type.verticalOverflow = VerticalWrapMode.Overflow;
        type.alignment = TextAnchor.MiddleCenter;
        type.color = color;
        type.raycastTarget = false;
        type.text = text;
        type.rectTransform.anchorMin = type.rectTransform.anchorMax = Vector2.one * 0.5f;
        type.rectTransform.sizeDelta = new Vector2(78f, 34f);
        return type;
    }

    protected override void OnRectTransformDimensionsChange()
    {
        base.OnRectTransformDimensionsChange();
        ArrangeNumbers();
    }

    private void ArrangeNumbers()
    {
        if (rpmNumbers == null)
            return;
        float radius = DialRadius(rectTransform.rect);
        float max = car.Transmission.GaugeMaxRpm;
        for (int i = 0; i < rpmNumbers.Length; i++)
        {
            Vector2 position = Direction(RpmAngle(i * 1000f, max)) * (radius - 28f) + DialOffset;
            if (rpmNumbers[i])
                rpmNumbers[i].rectTransform.anchoredPosition = position;
        }
        if (nitrousCaption)
        {
            Vector2 pod = NitrousCenter(radius);
            nitrousCaption.rectTransform.anchoredPosition = pod + Vector2.down * 16f;
            nitrousStatus.rectTransform.anchoredPosition = pod + Vector2.down * 31f;
        }
    }

    private void UpdateReadouts(DragTransmission transmission)
    {
        int mph = Mathf.RoundToInt(car.SpeedMph);
        if (displayedSpeed != mph)
        {
            displayedSpeed = mph;
            speed.text = mph.ToString();
        }

        if (displayedGear != transmission.GearNumber)
        {
            displayedGear = transmission.GearNumber;
            gear.text = displayedGear.ToString();
        }
    }

    private void LateUpdate()
    {
        if (!Application.isPlaying || !car)
            return;
        if (visibility && visibility.alpha == 0f && !race.IsOpening)
            visibility.alpha = 1f;

        DragTransmission transmission = car.Transmission;
        UpdateReadouts(transmission);
        if (nitrousStatus)
        {
            float charge = Mathf.Clamp01(race.NitrousGaugeCharge);
            bool available = race.NitrousAvailable;
            string state = available ? "E READY" : charge > 0f ? Mathf.CeilToInt(charge * 100f) + "%"
                : race.NitrousSpent ? "EMPTY" : "LOCKED";
            if (nitrousStatus.text != state)
                nitrousStatus.text = state;
            nitrousStatus.color = available || charge > 0f ? Blue : new Color32(156, 170, 178, 255);
            if (charge != nitrousCharge)
                SetVerticesDirty();
            nitrousCharge = charge;
        }
        var nextState = GetDialState(transmission);
        if (nextState != dialState)
            SetVerticesDirty();
        dialState = nextState;
    }

    private (float rpm, float redline, float bandStart, float bandEnd, bool showBand, bool inBand)
        GetDialState(DragTransmission transmission)
    {
        if (ShowBurnout)
        {
            Vector2 band = race.BurnoutBand;
            return (race.BurnoutRpm, transmission.RedlineRpm, band.x, band.y, true, race.InBurnoutBand);
        }

        return (transmission.EngineRpm, transmission.RedlineRpm, transmission.PerfectShiftRpm,
            transmission.RedlineRpm, transmission.ShowShiftWindow, transmission.InShiftWindow);
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = GetPixelAdjustedRect();
        Vector2 center = rect.center;
        float radius = DialRadius(rect);
        if (radius <= 0f)
            return;

        Vector2 dial = center + DialOffset;
        AddDialFace(mesh, dial, radius);
        AddArc(mesh, dial, radius + 2f, 1.5f, 198f, 112f,
            new Color32(223, 72, 126, 203), new Color32(243, 114, 157, 22));
        AddArc(mesh, dial, radius + 2f, 1.5f, 57f, 76f,
            new Color32(75, 167, 211, 190), new Color32(97, 193, 239, 15));
        AddArc(mesh, dial, radius - 17f, 19f, 194f, 212f,
            new Color32(89, 16, 19, 42), new Color32(185, 35, 38, 63));
        AddPanel(mesh, center + new Vector2(0f, -73f), new Vector2(178f, 57f),
            new Color32(13, 14, 25, 248));
        for (float y = -97f; y < -47f; y += 4f)
            AddPanel(mesh, center + new Vector2(0f, y), new Vector2(164f, 0.85f),
                new Color32(115, 134, 171, 12));
        AddPanel(mesh, center + new Vector2(0f, -100f), new Vector2(152f, 1.25f),
            new Color32(145, 110, 96, 157));
        AddPanel(mesh, center + new Vector2(-10f, -73f), new Vector2(1.25f, 37f),
            new Color32(131, 121, 122, 196));

        float arcRadius = radius - 7f;
        AddArc(mesh, dial, arcRadius + 2f, 8f, StartAngle, Sweep, new Color32(67, 23, 27, 226));
        AddArc(mesh, dial, arcRadius + 1.5f, 1f, StartAngle, Sweep, new Color32(209, 65, 57, 172));

        if (!car)
            return;

        DragTransmission transmission = car.Transmission;
        var state = GetDialState(transmission);
        float maximum = transmission.GaugeMaxRpm;
        float redline = Mathf.Clamp01(state.redline / maximum);
        float bandStart = Mathf.Clamp01(state.bandStart / maximum);
        float bandEnd = Mathf.Clamp01(state.bandEnd / maximum);
        float warningStart = Mathf.Clamp01((state.redline - 800f) / maximum);
        AddArc(mesh, dial, arcRadius + 2f, 8f, StartAngle - Sweep * warningStart,
            Sweep * (1f - warningStart), new Color32(210, 42, 62, 161));
        AddArc(mesh, dial, arcRadius + 2f, 8f,
            StartAngle - Sweep * redline, Sweep * (1f - redline), Red);

        if (state.showBand)
        {
            float angle = StartAngle - Sweep * bandStart;
            float sweep = Sweep * (bandEnd - bandStart);
            if (ShowBurnout)
            {
                Color32 band = state.inBand ? Blue : new Color32(52, 153, 246, 255);
                AddArc(mesh, dial, arcRadius, state.inBand ? 6.5f : 5f, angle, sweep, band);
            }
            else
            {
                AddShiftGlow(mesh, dial, arcRadius, angle, sweep, state.inBand);
            }
        }
        for (int tick = 0; tick * 250f <= maximum; tick++)
        {
            bool major = tick % 4 == 0;
            float angle = RpmAngle(tick * 250f, maximum);
            Color32 color = tick * 250f >= state.redline ? new Color32(255, 140, 103, 255)
                : new Color32(248, 76, 68, major ? (byte)246 : (byte)151);
            AddArc(mesh, dial, arcRadius + 1f, major ? 11f : 5.0f,
                angle + 0.24f, major ? 0.52f : 0.34f, color);
        }

        AddNeedle(mesh, dial, radius - 31f, 13f,
            RpmAngle(state.rpm, maximum));
        if (race)
            AddNitrousDial(mesh, center + NitrousCenter(radius));
    }

    private static readonly Vector2 DialOffset = new Vector2(0f, 1f);
    private static Vector2 NitrousCenter(float radius) => new Vector2(-radius - 43f, -radius * 0.41f);
    private static float DialRadius(Rect rect) => Mathf.Min(rect.width, rect.height) * 0.46f;
    private static float RpmAngle(float rpm, float maximum) => StartAngle - Sweep * Mathf.Clamp01(rpm / maximum);

    private static void AddDialFace(VertexHelper mesh, Vector2 center, float radius)
    {
        AddArc(mesh, center, radius + 4f, radius + 4f, 0f, 360f, new Color32(4, 5, 8, 244));
        AddArc(mesh, center, radius, radius, 0f, 360f,
            new Color32(27, 11, 16, 248), new Color32(5, 8, 12, 249));
        AddArc(mesh, center, radius + 1f, 2.8f, 0f, 360f, new Color32(65, 98, 121, 255));
        AddArc(mesh, center, radius - 1.6f, 1f, 168f, 143f, new Color32(145, 171, 187, 201));
        AddArc(mesh, center, radius - 4.5f, 1.1f, 0f, 360f, new Color32(55, 36, 49, 200));
    }

    private void AddNitrousDial(VertexHelper mesh, Vector2 center)
    {
        const float radius = 46f;
        const float start = 211f;
        const float sweep = 242f;
        AddDialFace(mesh, center, radius);
        AddArc(mesh, center, radius - 5f, 3.8f, start, sweep, new Color32(89, 40, 43, 247));
        if (nitrousCharge > 0f)
            AddArc(mesh, center, radius - 5f, 3.8f, start, sweep * nitrousCharge, new Color32(75, 176, 227, 249));
        for (int i = 0; i <= 12; i++)
            AddArc(mesh, center, radius - 6f, i % 3 == 0 ? 6f : 3f,
                start - i * sweep / 12f + 0.6f, 1.2f, Red);
        AddNeedle(mesh, center, 31f, 6f, start - sweep * nitrousCharge);
    }

    private static void AddNeedle(VertexHelper mesh, Vector2 center, float length, float tailLength, float angle)
    {
        Vector2 axis = Direction(angle);
        Vector2 cross = new Vector2(-axis.y, axis.x);
        Vector2 tip = center + axis * length;
        Vector2 tail = center - axis * tailLength;
        int vertex = mesh.currentVertCount;
        mesh.AddVert(tail - cross * 2.1f, Brass, Vector2.zero);
        mesh.AddVert(tail + cross * 2.1f, Brass, Vector2.zero);
        mesh.AddVert(tip, new Color32(255, 216, 120, 255), Vector2.zero);
        mesh.AddTriangle(vertex, vertex + 1, vertex + 2);
        AddArc(mesh, center, 6f, 6f, 0f, 360f, new Color32(65, 73, 86, 255));
        AddArc(mesh, center, 4.1f, 4.1f, 0f, 360f, new Color32(7, 8, 12, 255));
    }

    private void AddShiftGlow(VertexHelper mesh, Vector2 center, float radius, float angle, float sweep, bool inBand)
    {
        float glow = inBand ? 0.63f : 0.41f;
        float coreWidth = inBand ? 6.5f : 5.4f;
        Color32 soft = new Color(0.04f, 0.48f, 1f, glow * 0.68f);
        Color32 clear = new Color32(12, 117, 255, 0);
        Color32 core = Color.Lerp(new Color32(24, 152, 255, 255), new Color32(91, 225, 255, 255), glow);
        AddArc(mesh, center, radius + 7.5f, 7.5f, angle, sweep, soft, clear);
        AddArc(mesh, center, radius - coreWidth + 1f, 4f, angle, sweep, clear, soft);
        AddArc(mesh, center, radius + 0.6f, coreWidth, angle, sweep, core);
        AddArc(mesh, center, radius - 0.4f, 1.55f, angle, sweep, new Color(0.61f, 0.94f, 1f, glow));
    }

    private static Vector2 Direction(float degrees)
    {
        float radians = degrees * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
    }

    private static void AddPanel(VertexHelper mesh, Vector2 center, Vector2 size, Color32 tint)
    {
        int start = mesh.currentVertCount;
        Vector2 half = size * 0.5f;
        float bevel = Mathf.Min(5f, size.x * 0.20f);
        mesh.AddVert(center + new Vector2(-half.x, -half.y), tint, new Vector2(0.12f, 0.12f));
        mesh.AddVert(center + new Vector2(-half.x + bevel, half.y), tint, new Vector2(0.12f, 0.94f));
        mesh.AddVert(center + half, tint, new Vector2(0.94f, 0.94f));
        mesh.AddVert(center + new Vector2(half.x - bevel, -half.y), tint, new Vector2(0.94f, 0.12f));
        mesh.AddTriangle(start, start + 1, start + 2);
        mesh.AddTriangle(start, start + 2, start + 3);
    }

    private static void AddArc(VertexHelper mesh, Vector2 center, float outerRadius, float thickness,
        float startAngle, float sweep, Color32 tint, Color32? outerTint = null)
    {
        int steps = Mathf.Max(1, Mathf.CeilToInt(sweep / 2.3f));
        float innerRadius = outerRadius - thickness;
        int firstVertex = mesh.currentVertCount;

        for (int step = 0; step <= steps; step++)
        {
            Vector2 direction = Direction(startAngle - sweep * step / steps);
            mesh.AddVert(center + direction * innerRadius, tint, Vector2.zero);
            mesh.AddVert(center + direction * outerRadius, outerTint ?? tint, Vector2.zero);
        }

        for (int step = 0; step < steps; step++)
        {
            int vertex = firstVertex + step * 2;
            mesh.AddTriangle(vertex, vertex + 1, vertex + 3);
            if (innerRadius > 0f)
                mesh.AddTriangle(vertex, vertex + 3, vertex + 2);
        }
    }
}

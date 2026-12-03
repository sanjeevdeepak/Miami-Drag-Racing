using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

internal sealed class LaunchTireMarks
{
    private const int MaxSegments = 240;
    private readonly Vector3[] previousPoint = new Vector3[4];
    private readonly Vector3[] previousAcross = new Vector3[4];
    private readonly float[] previousSlip = new float[4];
    private readonly bool[] continuous = new bool[4];
    private readonly List<Vector3> vertices = new(MaxSegments * 4);
    private readonly List<Color32> colors = new(MaxSegments * 4);
    private readonly List<Vector2> uv = new(MaxSegments * 4);
    private readonly List<int> triangles = new(MaxSegments * 6);
    private readonly GameObject strip;
    private readonly Mesh mesh;
    private bool changed;

    public LaunchTireMarks(Material material, string carName)
    {
        strip = new GameObject(carName + " Launch Marks", typeof(MeshFilter), typeof(MeshRenderer));
        mesh = new Mesh { name = "Launch Rubber" };
        mesh.MarkDynamic();
        strip.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = strip.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    public void Sample(int tire, float slip, Vector3 point, Vector3 normal, Vector3 right)
    {
        if (slip < 0.115f || vertices.Count >= MaxSegments * 4)
        {
            continuous[tire] = false;
            return;
        }

        point += normal * 0.012f;
        Vector3 across = Vector3.ProjectOnPlane(right, normal).normalized * 0.127f;
        if (continuous[tire])
        {
            float distance = Vector3.Distance(previousPoint[tire], point);
            if (distance < 0.072f)
                return;
            if (distance <= 1.1f)
            {
                int first = vertices.Count;
                AddEdge(previousPoint[tire], previousAcross[tire], previousSlip[tire]);
                AddEdge(point, across, slip);
                triangles.Add(first);
                triangles.Add(first + 2);
                triangles.Add(first + 1);
                triangles.Add(first + 1);
                triangles.Add(first + 2);
                triangles.Add(first + 3);
                changed = true;
            }
        }
        previousPoint[tire] = point;
        previousAcross[tire] = across;
        previousSlip[tire] = slip;
        continuous[tire] = true;
    }

    private void AddEdge(Vector3 point, Vector3 across, float slip)
    {
        byte opacity = (byte)Mathf.RoundToInt(Mathf.Lerp(54f, 188f, Mathf.InverseLerp(0.12f, 0.68f, slip)));
        var tint = new Color32(255, 255, 255, opacity);
        vertices.Add(point - across);
        vertices.Add(point + across);
        colors.Add(tint);
        colors.Add(tint);
        uv.Add(new Vector2(0f, 0f));
        uv.Add(new Vector2(1f, 0f));
    }

    public void UpdateMesh()
    {
        if (!changed)
            return;
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(triangles, 0);
        changed = false;
    }

    public void Destroy()
    {
        Object.Destroy(strip);
        Object.Destroy(mesh);
    }
}

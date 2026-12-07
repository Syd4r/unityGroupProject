using UnityEngine;
using UnityEngine.Splines;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Builds invisible walls on both sides of a spline so the player can't leave the path.
/// The walls are plain Box Colliders (no renderers), created as children of this object.
/// Click "Generate Walls" in the Inspector, and again whenever you edit the spline.
/// </summary>
[RequireComponent(typeof(SplineContainer))]
public class SplineBoundary : MonoBehaviour
{
    private const string RootName = "Spline Boundary Walls";

    [Header("Shape")]
    [Tooltip("Distance from the spline to each wall. The walkable path is twice this wide.")]
    public float halfWidth = 3f;
    public float wallHeight = 4f;
    [Tooltip("How far the walls reach below the spline, so the player can't slip underneath on slopes.")]
    public float wallDepthBelow = 1.5f;
    public float wallThickness = 0.5f;
    [Tooltip("Length of each wall piece. Smaller follows curves more closely.")]
    public float segmentLength = 2f;
    [Tooltip("Close off the start and end of a spline that isn't a loop.")]
    public bool capEnds = true;

    [Header("Physics")]
    [Tooltip("Optional. A frictionless material keeps the player sliding along walls instead of sticking to them.")]
    public PhysicsMaterial wallMaterial;
    [Tooltip("Layer for the walls, e.g. a layer named 'Boundary'. Leave as Default if unsure.")]
    public string wallLayerName = "Default";

    public void Generate()
    {
        Clear();

        SplineContainer container = GetComponent<SplineContainer>();
        Transform root = new GameObject(RootName).transform;
        root.SetParent(transform, false);
#if UNITY_EDITOR
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Generate Spline Boundary");
#endif

        int layer = LayerMask.NameToLayer(wallLayerName);
        if (layer < 0) layer = 0;
        root.gameObject.layer = layer;

        float offset = halfWidth + wallThickness * 0.5f;

        for (int i = 0; i < container.Splines.Count; i++)
        {
            Spline spline = container.Splines[i];
            if (spline.Count < 2)
                continue;

            float length = container.CalculateLength(i);
            int segments = Mathf.Max(1, Mathf.CeilToInt(length / Mathf.Max(0.25f, segmentLength)));

            for (int s = 0; s < segments; s++)
            {
                float t0 = (float)s / segments;
                float t1 = (float)(s + 1) / segments;

                Vector3 p0 = container.EvaluatePosition(i, t0);
                Vector3 p1 = container.EvaluatePosition(i, t1);
                Vector3 right0 = SideDirection(container, i, t0);
                Vector3 right1 = SideDirection(container, i, t1);

                // Each side's piece runs between the offset points, so curves stay closed
                CreateWallBetween(root, p0 + right0 * offset, p1 + right1 * offset, layer, $"Right {i}-{s}");
                CreateWallBetween(root, p0 - right0 * offset, p1 - right1 * offset, layer, $"Left {i}-{s}");
            }

            if (capEnds && !spline.Closed)
            {
                CreateEndCap(root, container, i, 0f, -1f, layer, $"Start Cap {i}");
                CreateEndCap(root, container, i, 1f, 1f, layer, $"End Cap {i}");
            }
        }
    }

    public void Clear()
    {
        Transform existing = transform.Find(RootName);
        if (existing == null)
            return;
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            Undo.DestroyObjectImmediate(existing.gameObject);
            return;
        }
#endif
        Destroy(existing.gameObject);
    }

    private static Vector3 SideDirection(SplineContainer container, int splineIndex, float t)
    {
        Vector3 tangent = container.EvaluateTangent(splineIndex, t);
        tangent.y = 0f;
        if (tangent.sqrMagnitude < 0.0001f)
            tangent = Vector3.forward;
        return Vector3.Cross(Vector3.up, tangent.normalized).normalized;
    }

    private void CreateWallBetween(Transform root, Vector3 a, Vector3 b, int layer, string name)
    {
        Vector3 along = b - a;
        float length = along.magnitude;
        if (length < 0.001f)
            return;

        // Overlap pieces slightly so there are no gaps at the joints
        float pieceLength = length + wallThickness;
        Vector3 center = (a + b) * 0.5f + Vector3.up * (wallHeight - wallDepthBelow) * 0.5f;
        Quaternion rotation = Quaternion.LookRotation(along, Vector3.up);

        CreateBox(root, name, center, rotation,
            new Vector3(wallThickness, wallHeight + wallDepthBelow, pieceLength), layer);
    }

    private void CreateEndCap(Transform root, SplineContainer container, int splineIndex,
        float t, float outward, int layer, string name)
    {
        Vector3 point = container.EvaluatePosition(splineIndex, t);
        Vector3 forward = container.EvaluateTangent(splineIndex, t);
        forward.y = 0f;
        forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
        Vector3 center = point + forward * outward * wallThickness * 0.5f +
                         Vector3.up * (wallHeight - wallDepthBelow) * 0.5f;
        Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up);

        CreateBox(root, name, center, rotation,
            new Vector3(halfWidth * 2f + wallThickness * 2f, wallHeight + wallDepthBelow, wallThickness), layer);
    }

    private void CreateBox(Transform root, string name, Vector3 center, Quaternion rotation, Vector3 size, int layer)
    {
        var go = new GameObject(name);
        go.layer = layer;
        go.transform.SetParent(root, true);
        go.transform.SetPositionAndRotation(center, rotation);
        go.isStatic = true;

        var box = go.AddComponent<BoxCollider>();
        // Undo the parent's scale so the box keeps its intended world size
        Vector3 lossy = go.transform.lossyScale;
        box.size = new Vector3(size.x / lossy.x, size.y / lossy.y, size.z / lossy.z);
        if (wallMaterial != null)
            box.sharedMaterial = wallMaterial;
    }
}

#if UNITY_EDITOR
[CustomEditor(typeof(SplineBoundary))]
public class SplineBoundaryEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var boundary = (SplineBoundary)target;

        EditorGUILayout.Space();
        if (GUILayout.Button("Generate Walls"))
            boundary.Generate();
        if (GUILayout.Button("Clear Walls"))
            boundary.Clear();
    }
}
#endif
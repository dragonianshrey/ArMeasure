using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

/// <summary>
/// Encodes distance-to-boundary into UV1 so the plane grid shader can fade edges,
/// and keeps the mesh material / outline in the subtle overlay style.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(ARPlane))]
[RequireComponent(typeof(MeshFilter))]
[RequireComponent(typeof(MeshRenderer))]
public class FeatheredPlane : MonoBehaviour
{
    const float FeatherDistance = 0.16f;
    const string HasEdgeFadeProperty = "_HasEdgeFade";

    ARPlane plane;
    MeshFilter meshFilter;
    MeshRenderer meshRenderer;
    LineRenderer outline;
    int lastVertexCount = -1;
    MaterialPropertyBlock block;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void InitOverlayAlpha()
    {
        Shader.SetGlobalFloat("_PlaneOverlayAlpha", 1f);
    }

    void Awake()
    {
        plane = GetComponent<ARPlane>();
        meshFilter = GetComponent<MeshFilter>();
        meshRenderer = GetComponent<MeshRenderer>();
        outline = GetComponent<LineRenderer>();
        if (outline != null)
        {
            outline.enabled = false;
            outline.positionCount = 0;
        }

        if (meshRenderer != null)
        {
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
        }

        block = new MaterialPropertyBlock();
    }

    void OnEnable()
    {
        if (plane != null)
            plane.boundaryChanged += OnBoundaryChanged;
    }

    void OnDisable()
    {
        if (plane != null)
            plane.boundaryChanged -= OnBoundaryChanged;
    }

    void OnBoundaryChanged(ARPlaneBoundaryChangedEventArgs _)
    {
        lastVertexCount = -1;
    }

    void LateUpdate()
    {
        var mesh = meshFilter != null ? meshFilter.sharedMesh : null;
        if (mesh == null || mesh.vertexCount == 0)
            return;
        if (mesh.vertexCount == lastVertexCount)
            return;

        ApplyEdgeFade(mesh);
        lastVertexCount = mesh.vertexCount;
    }

    void ApplyEdgeFade(Mesh mesh)
    {
        var boundary = plane.boundary;
        if (!boundary.IsCreated || boundary.Length < 2)
            return;

        var vertices = mesh.vertices;
        var uvs = new Vector2[vertices.Length];
        float invFeather = 1f / FeatherDistance;

        for (int i = 0; i < vertices.Length; i++)
        {
            var point = new Vector2(vertices[i].x, vertices[i].z);
            float dist = DistanceToBoundary(point, boundary);
            uvs[i] = new Vector2(Mathf.Clamp01(dist * invFeather), 0f);
        }

        mesh.SetUVs(1, uvs);

        if (meshRenderer != null)
        {
            meshRenderer.GetPropertyBlock(block);
            block.SetFloat(HasEdgeFadeProperty, 1f);
            meshRenderer.SetPropertyBlock(block);
        }
    }

    static float DistanceToBoundary(Vector2 point, NativeArray<Vector2> boundary)
    {
        float min = float.MaxValue;
        int count = boundary.Length;
        for (int i = 0; i < count; i++)
        {
            var a = boundary[i];
            var b = boundary[(i + 1) % count];
            min = Mathf.Min(min, DistanceToSegment(point, a, b));
        }

        return min;
    }

    static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float denom = Vector2.SqrMagnitude(ab);
        if (denom < 1e-8f)
            return Vector2.Distance(p, a);

        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / denom);
        return Vector2.Distance(p, a + ab * t);
    }
}


using UnityEngine;
using UnityEngine.Splines;

[RequireComponent(typeof(MeshFilter))]
public class SplineMeshDeformer: MonoBehaviour
{
    [Header("Spline")]
    [SerializeField] SplineContainer splineContainer;
    [SerializeField] int splineIndex;

    [Header("Deformation")]
    [SerializeField, Range(16, 512)]
    int samples = 128;

    [SerializeField]
    float length = 20f;

    MeshFilter meshFilter;

    Mesh originalMesh;
    Mesh deformedMesh;

    Vector3[] originalVertices;
    Vector3[] deformedVertices;

    void Start()
    {
        meshFilter = GetComponent<MeshFilter>();

        // Keep an untouched copy of the original mesh.
        originalMesh = meshFilter.sharedMesh;

        deformedMesh = Instantiate(originalMesh);
        deformedMesh.name = originalMesh.name + "_Deformed";

        meshFilter.sharedMesh = deformedMesh;

        originalVertices = originalMesh.vertices;
        deformedVertices = new Vector3[originalVertices.Length];

        DeformMesh();
    }

    [ContextMenu("Deform Mesh")]
    public void DeformMesh()
    {
        if (splineContainer == null || originalMesh == null)
            return;

        Spline spline = splineContainer.Splines[splineIndex];

        // Build an approximate arc-length lookup.
        float[] distances = new float[samples + 1];

        Vector3 previousPosition =
            GetSplinePosition(spline, 0f);

        distances[0] = 0f;

        for (int i = 1; i <= samples; i++)
        {
            float t = i / (float)samples;

            Vector3 position =
                GetSplinePosition(spline, t);

            distances[i] = distances[i - 1] +
                Vector3.Distance(previousPosition, position);

            previousPosition = position;
        }

        // Deform each vertex.
        for (int i = 0; i < originalVertices.Length; i++)
        {
            Vector3 vertex = originalVertices[i];

            // Vertex position along the mesh's length.
            float distance = Mathf.Clamp(vertex.z, 0f, length);

            float t = GetSplineParameter(distance, distances);

            Vector3 splinePosition =
                GetSplinePosition(spline, t);

            Vector3 tangent =
                GetSplineTangent(spline, t).normalized;

            Vector3 up =
                GetSplineUp(spline, t).normalized;

            Vector3 right =
                Vector3.Cross(up, tangent).normalized;

            // Convert spline frame into mesh local space.
            Vector3 localPosition =
                transform.InverseTransformPoint(splinePosition);

            Vector3 localRight =
                transform.InverseTransformDirection(right);

            Vector3 localUp =
                transform.InverseTransformDirection(up);

            deformedVertices[i] =
                localPosition +
                localRight * vertex.x +
                localUp * vertex.y;
        }

        deformedMesh.vertices = deformedVertices;

        deformedMesh.RecalculateNormals();
        deformedMesh.RecalculateBounds();
    }

    float GetSplineParameter(float distance, float[] distances)
    {
        distance = Mathf.Clamp(distance, 0f, distances[samples]);

        for (int i = 1; i <= samples; i++)
        {
            if (distances[i] >= distance)
            {
                float segmentLength =
                    distances[i] - distances[i - 1];

                float fraction = segmentLength > 0.0001f
                    ? (distance - distances[i - 1]) / segmentLength
                    : 0f;

                return Mathf.Lerp(
                    (i - 1) / (float)samples,
                    i / (float)samples,
                    fraction
                );
            }
        }

        return 1f;
    }

    Vector3 GetSplinePosition(Spline spline, float t)
    {
        return splineContainer.transform.TransformPoint(
            SplineUtility.EvaluatePosition(spline, t)
        );
    }

    Vector3 GetSplineTangent(Spline spline, float t)
    {
        return splineContainer.transform.TransformDirection(
            SplineUtility.EvaluateTangent(spline, t)
        );
    }

    Vector3 GetSplineUp(Spline spline, float t)
    {
        return splineContainer.transform.TransformDirection(
            SplineUtility.EvaluateUpVector(spline, t)
        );
    }
}

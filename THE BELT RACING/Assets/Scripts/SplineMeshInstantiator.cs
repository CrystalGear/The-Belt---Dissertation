
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Splines;
using Unity.Mathematics;
using System.Linq;

[ExecuteAlways]
[AddComponentMenu("Splines/Spline Mesh Instantiate")]
public class SplineMeshInstantiator : MonoBehaviour
{
    // =========================================================
    // ENUMS
    // =========================================================

    public enum InstantiateMethod
    {
        InstanceCount,
        SpacingDistance,
        LinearDistance
    }

    public enum CoordinateSpace
    {
        Spline,
        Local,
        World
    }

    public enum Axis
    {
        X,
        NegativeX,
        Y,
        NegativeY,
        Z,
        NegativeZ
    }

    // =========================================================
    // PREFAB SETTINGS
    // =========================================================

    [Serializable]
    public class InstantiableItem
    {
        public GameObject Prefab;

        [Min(0f)]
        public float Probability = 1f;
    }

    [Header("Spline")]
    [SerializeField] private SplineContainer Container;

    [Header("Prefabs")]
    [SerializeField]
    private List<InstantiableItem> ItemsToInstantiate = new();

    // =========================================================
    // OPEN SPLINE END CAPS
    // =========================================================

    [Header("Open Spline End Caps")]

    [Tooltip("Prefab used for the first generated object on every open spline.")]
    [SerializeField] private GameObject StartCapPrefab;

    [Tooltip("Prefab spawned at the end of every open spline.")]
    [SerializeField] private GameObject EndCapPrefab;

    [Tooltip("Enable or disable cap generation for open splines.")]
    [SerializeField] private bool GenerateEndCaps = true;

    [Header("Start Cap Offsets")]

    [Tooltip("Position offset for the start cap: X = right, Y = up, Z = forward. Offsets fade towards the joining seam so the seam remains fixed.")]
    [SerializeField] private Vector3 StartCapPositionOffset;

    [Tooltip("Additional rotation applied progressively along the start cap. Rotation fades to zero at the joining seam.")]
    [SerializeField] private Vector3 StartCapRotationOffset;

    [Header("End Cap Offsets")]

    [Tooltip("Position offset for the end cap: X = right, Y = up, Z = forward.")]
    [SerializeField] private Vector3 EndCapPositionOffset;

    [Tooltip("Additional rotation applied to the end cap.")]
    [SerializeField] private Vector3 EndCapRotationOffset;

    // =========================================================
    // PLACEMENT SETTINGS
    // =========================================================

    [Header("Instantiation Settings")]
    [SerializeField]
    private InstantiateMethod Method = InstantiateMethod.SpacingDistance;

    [SerializeField]
    private int InstanceCount = 10;

    [SerializeField]
    private Vector2 Spacing = new Vector2(5f, 5f);

    [SerializeField]
    private CoordinateSpace OrientationSpace = CoordinateSpace.Spline;

    [Header("Object Orientation")]
    [SerializeField] private Axis ForwardAxis = Axis.Z;
    [SerializeField] private Axis UpAxis = Axis.Y;

    // =========================================================
    // POSITION OFFSETS
    // =========================================================

    [Header("Position Offset")]
    [SerializeField] private Vector3 MinPositionOffset;
    [SerializeField] private Vector3 MaxPositionOffset;

    [SerializeField]
    private CoordinateSpace PositionSpace = CoordinateSpace.Spline;

    [SerializeField] private bool RandomPositionX;
    [SerializeField] private bool RandomPositionY;
    [SerializeField] private bool RandomPositionZ;

    // =========================================================
    // ROTATION OFFSETS
    // =========================================================

    [Header("Rotation Offset")]
    [SerializeField] private Vector3 MinRotationOffset;
    [SerializeField] private Vector3 MaxRotationOffset;

    [SerializeField]
    private CoordinateSpace RotationSpace = CoordinateSpace.Spline;

    [SerializeField] private bool RandomRotationX;
    [SerializeField] private bool RandomRotationY;
    [SerializeField] private bool RandomRotationZ;

    // =========================================================
    // SCALE OFFSETS
    // =========================================================

    [Header("Scale Offsets")]
    [SerializeField] private Vector3 MinScaleOffset;
    [SerializeField] private Vector3 MaxScaleOffset;

    [SerializeField] private bool RandomScaleX;
    [SerializeField] private bool RandomScaleY;
    [SerializeField] private bool RandomScaleZ;

    // =========================================================
    // MESH DEFORMATION
    // =========================================================

    [Header("Mesh Deformation")]
    [SerializeField] private bool DeformMeshes = true;

    [Tooltip("Length of the source mesh along its forward axis. 0 detects it automatically.")]
    [SerializeField] private float MeshLength = 0f;

    [Tooltip("Number of samples used for spline distance lookup.")]
    [SerializeField, Range(32, 2048)]
    private int DeformationResolution = 512;

    [Tooltip("Follow the spline's up vector when deforming.")]
    [SerializeField] private bool FollowSplineUp = true;

    [Tooltip("Recalculate mesh normals after deformation.")]
    [SerializeField] private bool RecalculateNormals = true;

    [Tooltip("Recalculate mesh tangents after deformation.")]
    [SerializeField] private bool RecalculateTangents = true;

    [Tooltip("Generate MeshColliders for deformed meshes.")]
    [SerializeField] private bool GenerateColliders = false;

    [Tooltip("How far along the spline each mesh extends. 0 uses Mesh Length.")]
    [SerializeField] private float DeformationLength = 0f;

    [Header("Deformation Seam Control")]

    [Tooltip("Extends the deformation sampling range beyond the mesh boundaries. Does not stretch the visible mesh.")]
    [SerializeField, Min(0f)]
    private float DeformationPadding = 1f;

    // =========================================================
    // GENERAL SETTINGS
    // =========================================================

    [Header("Generation")]
    [SerializeField] private int Seed = 12345;
    [SerializeField] private bool AutoRefresh = true;
    [SerializeField] private bool GenerateOnEnable = true;

    [Header("Generated Objects")]
    [SerializeField] private Transform GeneratedRoot;

    // =========================================================
    // INTERNAL DATA
    // =========================================================

    private class SplineData
    {
        public Spline Spline;
        public float[] Distances;
        public float Length;
    }

    private struct SplineFrame
    {
        public Vector3 Position;
        public Vector3 Forward;
        public Vector3 Up;
        public Vector3 Right;
    }

    private readonly List<GameObject> Instances = new();

    private bool IsDirty;
    private bool IsGenerating;

    // =========================================================
    // UNITY EVENTS
    // =========================================================

    private void OnEnable()
    {
        Spline.Changed += OnSplineChanged;

        if (GenerateOnEnable || DeformMeshes)
            IsDirty = true;
    }

    private void OnDisable()
    {
        Spline.Changed -= OnSplineChanged;
    }

    private void OnValidate()
    {
        Spacing.x = Mathf.Max(0.1f, Spacing.x);
        Spacing.y = Mathf.Max(Spacing.x, Spacing.y);

        DeformationResolution =
            Mathf.Max(32, DeformationResolution);

        DeformationPadding = Mathf.Max(0f, DeformationPadding);

        if (AutoRefresh || DeformMeshes)
            IsDirty = true;
    }

    private void Update()
    {
        if (IsDirty && (AutoRefresh || DeformMeshes) && !IsGenerating)
        {
            IsDirty = false;
            UpdateInstances();
        }
    }

    private void OnSplineChanged(
        Spline spline,
        int knotIndex,
        SplineModification modification)
    {
        if ((!AutoRefresh && !DeformMeshes) || Container == null)
            return;

        if (Container.Splines.Contains(spline))
            IsDirty = true;
    }

    // =========================================================
    // PUBLIC GENERATION METHODS
    // =========================================================

    [ContextMenu("Generate Instances")]
    public void UpdateInstances()
    {
        if (Container == null)
            return;

        if (IsGenerating)
            return;

        IsGenerating = true;

        try
        {
            ClearInstances();

            System.Random random = new System.Random(Seed);

            List<SplineData> splines = BuildSplineData();

            if (splines.Count == 0)
                return;

            CreateGeneratedRoot();

            int globalIndex = 0;

            float totalLength = 0f;

            foreach (SplineData data in splines)
                totalLength += data.Length;

            foreach (SplineData data in splines)
            {
                bool generateStartCap =
                    GenerateEndCaps &&
                    !data.Spline.Closed &&
                    StartCapPrefab != null;

                bool generateEndCap =
                    GenerateEndCaps &&
                    !data.Spline.Closed &&
                    EndCapPrefab != null;

                bool hasNormalPrefabs =
                    ItemsToInstantiate != null &&
                    ItemsToInstantiate.Count > 0;

                if (hasNormalPrefabs || generateStartCap)
                {
                    List<float> spawnDistances =
                        CalculateSpawnDistances(data, totalLength);

                    // Replace the first generated position with the start cap.
                    if (generateStartCap)
                    {
                        if (spawnDistances.Count > 0)
                        {
                            spawnDistances[0] = 0f;
                        }
                        else
                        {
                            spawnDistances.Add(0f);
                        }

                        spawnDistances.Sort();
                    }

                    // Keep the end cap separate from regular objects.
                    if (generateEndCap)
                    {
                        const float endpointTolerance = 0.001f;

                        spawnDistances.RemoveAll(distance =>
                            distance >= data.Length - endpointTolerance);
                    }

                    foreach (float distance in spawnDistances)
                    {
                        const float startTolerance = 0.001f;

                        bool isStartCap =
                            generateStartCap &&
                            Mathf.Abs(distance) <= startTolerance;

                        GameObject prefab = null;

                        if (isStartCap)
                        {
                            prefab = StartCapPrefab;
                        }
                        else if (hasNormalPrefabs)
                        {
                            InstantiableItem item = SelectPrefab(random);

                            if (item != null)
                                prefab = item.Prefab;
                        }

                        if (prefab == null)
                            continue;

                        GameObject instance = CreateInstance(prefab);

                        if (instance == null)
                            continue;

                        instance.name =
                            $"{prefab.name}_{globalIndex:000}";

                        if (isStartCap)
                        {
                            // Start cap uses the same placement system
                            // as every other generated prefab.
                            PlaceInstance(
                                instance,
                                data,
                                distance,
                                random
                            );

                            if (DeformMeshes)
                            {
                                // Use the normal deformation method.
                                // Only the start-cap-specific offsets differ.
                                DeformInstance(
                                    instance,
                                    data,
                                    distance,
                                    0f,
                                    StartCapPositionOffset,
                                    StartCapRotationOffset
                                );
                            }
                            else
                            {
                                // Without mesh deformation, apply offsets
                                // to the whole start cap.
                                ApplyStartCapOffsets(
                                    instance,
                                    data,
                                    distance,
                                    true
                                );
                            }
                        }
                        else
                        {
                            // Regular objects retain their original behaviour.
                            PlaceInstance(
                                instance,
                                data,
                                distance,
                                random
                            );

                            if (DeformMeshes)
                            {
                                DeformInstance(
                                    instance,
                                    data,
                                    distance
                                );
                            }
                        }

                        Instances.Add(instance);
                        globalIndex++;
                    }
                }

                // The end cap remains separate.
                if (generateEndCap)
                    SpawnCap(data, false);
            }

            Debug.Log(
                $"Spline Mesh Instantiate: Generated {Instances.Count} instances, including open-spline caps.",
                this
            );
        }
        finally
        {
            IsGenerating = false;
        }
    }

    [ContextMenu("Clear Instances")]
    public void ClearInstances()
    {
        if (GeneratedRoot != null)
        {
            for (int i = GeneratedRoot.childCount - 1; i >= 0; i--)
            {
                GameObject child =
                    GeneratedRoot.GetChild(i).gameObject;

                DestroyGeneratedObject(child);
            }
        }

        Instances.Clear();
    }

    public void Randomize()
    {
        Seed = UnityEngine.Random.Range(
            int.MinValue,
            int.MaxValue
        );

        UpdateInstances();
    }

    // =========================================================
    // START CAP OFFSETS
    // =========================================================

    private void ApplyStartCapOffsets(
        GameObject cap,
        SplineData data,
        float capStartDistance,
        bool applyRotation)
    {
        if (cap == null || data == null)
            return;

        SplineFrame frame = EvaluateFrame(
            data,
            capStartDistance
        );

        Vector3 positionRight = Vector3.Cross(
            frame.Up,
            frame.Forward
        ).normalized;

        cap.transform.position +=
            positionRight * StartCapPositionOffset.x +
            frame.Up * StartCapPositionOffset.y +
            frame.Forward * StartCapPositionOffset.z;

        if (applyRotation)
        {
            cap.transform.rotation *=
                Quaternion.Euler(StartCapRotationOffset);
        }
    }

    // =========================================================
    // END CAP
    // =========================================================

    private void SpawnCap(SplineData data, bool atStart)
    {
        if (data == null ||
            data.Spline == null ||
            data.Spline.Closed)
            return;

        GameObject prefab = atStart
            ? StartCapPrefab
            : EndCapPrefab;

        if (prefab == null)
            return;

        float endpointDistance = atStart ? 0f : data.Length;

        SplineFrame frame = EvaluateFrame(data, endpointDistance);

        GameObject cap = CreateInstance(prefab);

        if (cap == null)
            return;

        cap.name = atStart
            ? $"{prefab.name}_StartCap"
            : $"{prefab.name}_EndCap";

        Vector3 positionOffset = atStart
            ? StartCapPositionOffset
            : EndCapPositionOffset;

        Vector3 rotationOffset = atStart
            ? StartCapRotationOffset
            : EndCapRotationOffset;

        Vector3 right =
            Vector3.Cross(frame.Up, frame.Forward).normalized;

        cap.transform.position = frame.Position;

        cap.transform.rotation =
            GetAxisRotation(frame.Forward, frame.Up) *
            Quaternion.Euler(rotationOffset);

        if (DeformMeshes)
        {
            DeformInstance(
                cap,
                data,
                endpointDistance
            );
        }

        cap.transform.position +=
            right * positionOffset.x +
            frame.Up * positionOffset.y +
            frame.Forward * positionOffset.z;

        Instances.Add(cap);
    }

    // =========================================================
    // GENERATED ROOT
    // =========================================================

    private void CreateGeneratedRoot()
    {
        if (GeneratedRoot != null)
            return;

        GameObject root = new GameObject("Generated Instances");

        root.transform.SetParent(transform, false);

        GeneratedRoot = root.transform;
    }

    private void DestroyGeneratedObject(GameObject obj)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            DestroyImmediate(obj);
            return;
        }
#endif

        Destroy(obj);
    }

    private GameObject CreateInstance(GameObject prefab)
    {
        if (prefab == null)
            return null;

        GameObject instance = Instantiate(
            prefab,
            GeneratedRoot
        );

        instance.transform.localPosition =
            prefab.transform.localPosition;

        instance.transform.localRotation =
            prefab.transform.localRotation;

        instance.transform.localScale =
            prefab.transform.localScale;

        return instance;
    }

    // =========================================================
    // SPLINE DATA
    // =========================================================

    private List<SplineData> BuildSplineData()
    {
        List<SplineData> result = new();

        foreach (Spline spline in Container.Splines)
        {
            if (spline == null)
                continue;

            SplineData data = new SplineData();

            data.Spline = spline;
            data.Distances =
                new float[DeformationResolution + 1];

            Vector3 previous = GetSplinePosition(spline, 0f);

            for (int i = 1; i <= DeformationResolution; i++)
            {
                float t = i / (float)DeformationResolution;

                Vector3 position =
                    GetSplinePosition(spline, t);

                data.Distances[i] =
                    data.Distances[i - 1] +
                    Vector3.Distance(previous, position);

                previous = position;
            }

            data.Length =
                data.Distances[DeformationResolution];

            result.Add(data);
        }

        return result;
    }

    private Vector3 GetSplinePosition(Spline spline, float t)
    {
        float3 position =
            SplineUtility.EvaluatePosition(spline, t);

        return Container.transform.TransformPoint(
            (Vector3)position
        );
    }

    private float DistanceToParameter(
        SplineData data,
        float distance)
    {
        distance = Mathf.Clamp(distance, 0f, data.Length);

        for (int i = 1; i < data.Distances.Length; i++)
        {
            if (data.Distances[i] >= distance)
            {
                float segment =
                    data.Distances[i] - data.Distances[i - 1];

                float fraction = segment > 0.0001f
                    ? (distance - data.Distances[i - 1]) / segment
                    : 0f;

                return Mathf.Lerp(
                    (i - 1) / (float)DeformationResolution,
                    i / (float)DeformationResolution,
                    fraction
                );
            }
        }

        return 1f;
    }

    // =========================================================
    // SPLINE FRAME EVALUATION
    // =========================================================

    private SplineFrame EvaluateFrame(
        SplineData data,
        float distance)
    {
        float originalDistance = distance;

        if (data.Spline.Closed && data.Length > 0.0001f)
        {
            distance %= data.Length;

            if (distance < 0f)
                distance += data.Length;
        }
        else
        {
            distance = Mathf.Clamp(
                distance,
                0f,
                data.Length
            );
        }

        float t = DistanceToParameter(data, distance);

        float3 position;
        float3 tangent;
        float3 up;

        SplineUtility.Evaluate(
            data.Spline,
            t,
            out position,
            out tangent,
            out up
        );

        Transform splineTransform = Container.transform;

        SplineFrame frame = new SplineFrame();

        frame.Position = splineTransform.TransformPoint(
            (Vector3)position
        );

        frame.Forward = splineTransform.TransformDirection(
            (Vector3)tangent
        ).normalized;

        frame.Up = FollowSplineUp
            ? splineTransform.TransformDirection((Vector3)up).normalized
            : splineTransform.up;

        frame.Up = Vector3.ProjectOnPlane(
            frame.Up,
            frame.Forward
        ).normalized;

        if (frame.Forward.sqrMagnitude < 0.001f)
            frame.Forward = splineTransform.forward;

        if (frame.Up.sqrMagnitude < 0.001f)
            frame.Up = Vector3.up;

        frame.Right = Vector3.Cross(
            frame.Up,
            frame.Forward
        ).normalized;

        frame.Up = Vector3.Cross(
            frame.Forward,
            frame.Right
        ).normalized;

        if (!data.Spline.Closed)
        {
            if (originalDistance < 0f)
            {
                frame.Position +=
                    frame.Forward * originalDistance;
            }
            else if (originalDistance > data.Length)
            {
                frame.Position +=
                    frame.Forward * (originalDistance - data.Length);
            }
        }

        return frame;
    }

    // =========================================================
    // SPAWN DISTRIBUTION
    // =========================================================

    private List<float> CalculateSpawnDistances(
        SplineData data,
        float totalLength)
    {
        List<float> distances = new();

        if (data.Length <= 0f)
            return distances;

        if (Method == InstantiateMethod.InstanceCount)
        {
            int count = Mathf.Max(0, InstanceCount);

            if (count == 0)
                return distances;

            float step;

            if (data.Spline.Closed)
                step = data.Length / count;
            else
                step = count > 1
                    ? data.Length / (count - 1)
                    : 0f;

            for (int i = 0; i < count; i++)
            {
                float distance = count == 1
                    ? data.Length * 0.5f
                    : i * step;

                distances.Add(distance);
            }
        }
        else
        {
            float currentDistance = 0f;

            int safety = 0;

            while (currentDistance <= data.Length && safety < 10000)
            {
                distances.Add(currentDistance);

                float spacing = UnityEngine.Random.Range(
                    Spacing.x,
                    Spacing.y
                );

                spacing = Mathf.Max(0.1f, spacing);

                if (Method == InstantiateMethod.SpacingDistance)
                {
                    currentDistance += spacing;
                }
                else
                {
                    currentDistance = GetNextLinearDistance(
                        data,
                        currentDistance,
                        spacing
                    );
                }

                safety++;
            }
        }

        return distances;
    }

    private float GetNextLinearDistance(
        SplineData data,
        float currentDistance,
        float spacing)
    {
        Vector3 start =
            EvaluateFrame(data, currentDistance).Position;

        float nextDistance = currentDistance + spacing;

        while (nextDistance <= data.Length)
        {
            Vector3 next =
                EvaluateFrame(data, nextDistance).Position;

            if (Vector3.Distance(start, next) >= spacing)
                return nextDistance;

            nextDistance += spacing * 0.1f;
        }

        return data.Length + 1f;
    }

    // =========================================================
    // PREFAB SELECTION
    // =========================================================

    private InstantiableItem SelectPrefab(System.Random random)
    {
        float totalProbability = 0f;

        foreach (InstantiableItem item in ItemsToInstantiate)
        {
            if (item != null && item.Prefab != null)
                totalProbability += Mathf.Max(0f, item.Probability);
        }

        if (totalProbability <= 0f)
            return null;

        float choice = (float)random.NextDouble() * totalProbability;

        float current = 0f;

        foreach (InstantiableItem item in ItemsToInstantiate)
        {
            if (item == null || item.Prefab == null)
                continue;

            current += Mathf.Max(0f, item.Probability);

            if (choice <= current)
                return item;
        }

        return null;
    }

    // =========================================================
    // AXIS HELPERS
    // =========================================================

    private Vector3 GetAxis(Axis axis)
    {
        switch (axis)
        {
            case Axis.X: return Vector3.right;
            case Axis.NegativeX: return Vector3.left;
            case Axis.Y: return Vector3.up;
            case Axis.NegativeY: return Vector3.down;
            case Axis.Z: return Vector3.forward;
            case Axis.NegativeZ: return Vector3.back;
        }

        return Vector3.forward;
    }

    private Quaternion GetAxisRotation(
        Vector3 forward,
        Vector3 up)
    {
        Vector3 objectForward = GetAxis(ForwardAxis);
        Vector3 objectUp = GetAxis(UpAxis);

        if (Mathf.Abs(Vector3.Dot(
            objectForward.normalized,
            objectUp.normalized)) > 0.999f)
        {
            Debug.LogWarning(
                "Forward and Up axes cannot be parallel.",
                this
            );

            objectUp = Vector3.up;
            objectForward = Vector3.forward;
        }

        Quaternion targetRotation =
            Quaternion.LookRotation(forward, up);

        Quaternion sourceRotation =
            Quaternion.LookRotation(
                objectForward,
                objectUp
            );

        return targetRotation * Quaternion.Inverse(sourceRotation);
    }

    // =========================================================
    // COORDINATE SPACES
    // =========================================================

    private void GetSpaceFrame(
        CoordinateSpace space,
        SplineFrame splineFrame,
        Transform instance,
        out Vector3 forward,
        out Vector3 up)
    {
        switch (space)
        {
            case CoordinateSpace.World:
                forward = Vector3.forward;
                up = Vector3.up;
                break;

            case CoordinateSpace.Local:
                forward = transform.forward;
                up = transform.up;
                break;

            default:
                forward = splineFrame.Forward;
                up = splineFrame.Up;
                break;
        }
    }

    // =========================================================
    // INSTANCE PLACEMENT
    // =========================================================

    private void PlaceInstance(
        GameObject instance,
        SplineData data,
        float distance,
        System.Random random)
    {
        SplineFrame frame = EvaluateFrame(data, distance);

        Vector3 forward;
        Vector3 up;

        GetSpaceFrame(
            OrientationSpace,
            frame,
            instance.transform,
            out forward,
            out up
        );

        instance.transform.position = frame.Position;

        instance.transform.rotation =
            GetAxisRotation(forward, up);

        Vector3 positionOffset = GetRandomOffset(
            MinPositionOffset,
            MaxPositionOffset,
            RandomPositionX,
            RandomPositionY,
            RandomPositionZ,
            random
        );

        Vector3 positionForward;
        Vector3 positionUp;

        GetSpaceFrame(
            PositionSpace,
            frame,
            instance.transform,
            out positionForward,
            out positionUp
        );

        Vector3 positionRight = Vector3.Cross(
            positionUp,
            positionForward
        ).normalized;

        instance.transform.position +=
            positionRight * positionOffset.x +
            positionUp * positionOffset.y +
            positionForward * positionOffset.z;

        Vector3 rotationOffset = GetRandomOffset(
            MinRotationOffset,
            MaxRotationOffset,
            RandomRotationX,
            RandomRotationY,
            RandomRotationZ,
            random
        );

        Vector3 rotationForward;
        Vector3 rotationUp;

        GetSpaceFrame(
            RotationSpace,
            frame,
            instance.transform,
            out rotationForward,
            out rotationUp
        );

        Quaternion offsetRotation =
            Quaternion.AngleAxis(rotationOffset.y, rotationUp) *
            Quaternion.AngleAxis(
                rotationOffset.x,
                Vector3.Cross(rotationUp, rotationForward).normalized
            ) *
            Quaternion.AngleAxis(rotationOffset.z, rotationForward);

        instance.transform.rotation =
            offsetRotation * instance.transform.rotation;

        Vector3 scaleOffset = GetRandomOffset(
            MinScaleOffset,
            MaxScaleOffset,
            RandomScaleX,
            RandomScaleY,
            RandomScaleZ,
            random
        );

        instance.transform.localScale += scaleOffset;
    }

    private Vector3 GetRandomOffset(
        Vector3 min,
        Vector3 max,
        bool randomX,
        bool randomY,
        bool randomZ,
        System.Random random)
    {
        return new Vector3(
            randomX ? RandomRange(random, min.x, max.x) : min.x,
            randomY ? RandomRange(random, min.y, max.y) : min.y,
            randomZ ? RandomRange(random, min.z, max.z) : min.z
        );
    }

    private float RandomRange(
        System.Random random,
        float min,
        float max)
    {
        return Mathf.Lerp(
            min,
            max,
            (float)random.NextDouble()
        );
    }

    // =========================================================
    // MESH LENGTH DETECTION
    // =========================================================

    private float GetMeshLength(
        GameObject instance,
        Vector3 localForward,
        out float minimum,
        out float maximum)
    {
        minimum = float.PositiveInfinity;
        maximum = float.NegativeInfinity;

        MeshFilter[] filters =
            instance.GetComponentsInChildren<MeshFilter>();

        foreach (MeshFilter filter in filters)
        {
            if (filter.sharedMesh == null)
                continue;

            Bounds bounds = filter.sharedMesh.bounds;

            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = bounds.center + Vector3.Scale(
                    bounds.extents,
                    new Vector3(
                        (i & 1) == 0 ? -1 : 1,
                        (i & 2) == 0 ? -1 : 1,
                        (i & 4) == 0 ? -1 : 1
                    )
                );

                Vector3 rootLocal =
                    instance.transform.InverseTransformPoint(
                        filter.transform.TransformPoint(corner)
                    );

                float projection = Vector3.Dot(
                    rootLocal,
                    localForward
                );

                minimum = Mathf.Min(minimum, projection);
                maximum = Mathf.Max(maximum, projection);
            }
        }

        if (float.IsInfinity(minimum))
            return 0f;

        return maximum - minimum;
    }

    // =========================================================
    // MESH DEFORMATION
    // =========================================================

    private void DeformInstance(
        GameObject instance,
        SplineData data,
        float startDistance,
        float deformationLengthOverride = 0f,
        Vector3 seamLockedPositionOffset = default,
        Vector3 seamLockedRotationOffset = default)
    {
        Vector3 localForward = GetAxis(ForwardAxis).normalized;
        Vector3 localUp = GetAxis(UpAxis).normalized;

        Vector3 localRight =
            Vector3.Cross(localUp, localForward).normalized;

        if (localRight.sqrMagnitude < 0.001f)
            return;

        float minimum;
        float maximum;

        float detectedLength = GetMeshLength(
            instance,
            localForward,
            out minimum,
            out maximum
        );

        float sourceLength = MeshLength > 0f
            ? MeshLength
            : detectedLength;

        float deformationLength =
            deformationLengthOverride > 0f
                ? deformationLengthOverride
                : DeformationLength > 0f
                    ? DeformationLength
                    : sourceLength;

        if (sourceLength <= 0.0001f ||
            deformationLength <= 0.0001f)
            return;

        float deformationScale =
            deformationLength / sourceLength;

        float splinePadding =
            DeformationPadding * deformationScale;

        float paddedSourceLength =
            sourceLength + DeformationPadding * 2f;

        float paddedDeformationLength =
            deformationLength + splinePadding * 2f;

        MeshFilter[] filters =
            instance.GetComponentsInChildren<MeshFilter>();

        foreach (MeshFilter filter in filters)
        {
            if (filter.sharedMesh == null)
                continue;

            Mesh originalMesh = filter.sharedMesh;

            Mesh deformedMesh = Instantiate(originalMesh);

            deformedMesh.name =
                originalMesh.name + "_Deformed";

            Vector3[] originalVertices = originalMesh.vertices;

            Vector3[] newVertices =
                new Vector3[originalVertices.Length];

            Transform meshTransform = filter.transform;

            for (int i = 0; i < originalVertices.Length; i++)
            {
                Vector3 vertex = originalVertices[i];

                Vector3 rootLocal =
                    instance.transform.InverseTransformPoint(
                        meshTransform.TransformPoint(vertex)
                    );

                float longitudinalPosition = Vector3.Dot(
                    rootLocal,
                    localForward
                );

                // Standard forward deformation mapping.
                // No reversal, mirroring or flipping is performed.

                float paddedPosition =
                    longitudinalPosition -
                    (minimum - DeformationPadding);

                float normalizedDistance =
                    paddedPosition / paddedSourceLength;

                float splineDistance =
                    startDistance - splinePadding +
                    normalizedDistance * paddedDeformationLength;

                SplineFrame frame = EvaluateFrame(
                    data,
                    splineDistance
                );

                float crossSectionX = Vector3.Dot(
                    rootLocal,
                    localRight
                );

                float crossSectionY = Vector3.Dot(
                    rootLocal,
                    localUp
                );

                Vector3 crossSection = new Vector3(
                    crossSectionX,
                    crossSectionY,
                    0f
                );

                // -------------------------------------------------
                // SEAM-LOCKED OFFSET
                // -------------------------------------------------

                // 0 at the start of the cap.
                // 1 at the joining edge.
                float capProgress = Mathf.Clamp01(
                    (longitudinalPosition - minimum) / sourceLength
                );

                // Full offset at the back of the cap.
                // Zero offset at the joining seam.
                float offsetWeight = 1f - capProgress;

                // Apply the rotation progressively.
                // At the seam, the rotation is exactly zero.
                if (seamLockedRotationOffset != Vector3.zero)
                {
                    Quaternion progressiveRotation =
                        Quaternion.Euler(
                            seamLockedRotationOffset * offsetWeight
                        );

                    crossSection =
                        progressiveRotation * crossSection;
                }

                // Convert the progressive positional offset into
                // the current spline frame.
                Vector3 progressiveOffset =
                    frame.Right * seamLockedPositionOffset.x +
                    frame.Up * seamLockedPositionOffset.y +
                    frame.Forward * seamLockedPositionOffset.z;

                progressiveOffset *= offsetWeight;

                // Reconstruct the vertex in world space.
                Vector3 worldPosition =
                    frame.Position +
                    frame.Right * crossSection.x +
                    frame.Up * crossSection.y +
                    frame.Forward * crossSection.z +
                    progressiveOffset;

                newVertices[i] =
                    meshTransform.InverseTransformPoint(worldPosition);
            }

            deformedMesh.vertices = newVertices;

            if (RecalculateNormals)
                deformedMesh.RecalculateNormals();

            if (RecalculateTangents)
                deformedMesh.RecalculateTangents();

            deformedMesh.RecalculateBounds();

            filter.sharedMesh = deformedMesh;

            if (GenerateColliders)
            {
                MeshCollider collider =
                    filter.GetComponent<MeshCollider>();

                if (collider == null)
                {
                    collider =
                        filter.gameObject.AddComponent<MeshCollider>();
                }

                collider.sharedMesh = null;
                collider.sharedMesh = deformedMesh;
            }
        }
    }
}

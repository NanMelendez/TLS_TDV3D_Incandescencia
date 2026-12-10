/*
using System;
using System.Collections.Generic;
using UnityEngine;

public class LaserPuzzleGenerator : MonoBehaviour
{
    [SerializeField] private BoxCollider roomBounds;
    [SerializeField, Min(0.1f)] private float wallInset = 0.35f;
    [SerializeField, Min(0f)] private float trajectoryHeight = 1.5f;
    [SerializeField, Min(0.1f)] private float boundaryMargin = 0.75f;

    [SerializeField] private GameObject emitterPrefab;
    [SerializeField] private GameObject receiverPrefab;
    [SerializeField] private GameObject mirrorPrefab;
    [SerializeField] private Transform generatedRoot;

    [SerializeField, Min(1)] private int circuitCount = 2;
    [SerializeField, Min(1)] private int minMirrorsPerCircuit = 2;
    [SerializeField, Min(1)] private int maxMirrorsPerCircuit = 5;
    [SerializeField, Min(0)] private int extraMirrorCount = 8;

    [SerializeField] private bool allowPathCrossings = false;
    [SerializeField, Min(0.1f)] private float pathClearance = 1.25f;
    [SerializeField, Min(0.1f)] private float laserClearance = 0.65f;
    [SerializeField, Min(0.1f)] private float minMirrorDistance = 0.8f;
    [SerializeField, Min(0.1f)] private float minDeviceDistance = 2f;
    [SerializeField, Min(0.1f)] private float extraMirrorPathClearance = 1.5f;

    [SerializeField] private bool checkExistingObjects = true;
    [SerializeField] private LayerMask obstacleLayers = ~0;
    [SerializeField, Min(0f)] private float obstacleClearance = 0.25f;
    [SerializeField, Min(0.1f)] private float obstacleCheckStep = 0.35f;

    [SerializeField, Min(1)] private int maxGenerationAttempts = 30;
    [SerializeField, Min(1)] private int pathAttemptsPerCircuit = 100;
    [SerializeField] private int randomSeed = 0;
    [SerializeField] private bool generateOnStart = true;

    private struct WallPoint
    {
        public Vector3 position;
        public Vector3 inward;
    }

    private class CircuitPath
    {
        public int id;
        public Vector3 emitterPosition;
        public Vector3 receiverPosition;
        public List<Vector3> points = new List<Vector3>();
    }

    private Bounds RoomWorldBounds => roomBounds.bounds;

    private void Start()
    {
        if (generateOnStart)
            GeneratePuzzle();
    }

    [ContextMenu("Generate Puzzle")]
    public void GeneratePuzzle()
    {
        if (!ValidateSetup())
            return;

        ClearGeneratedObjects();

        UnityEngine.Random.State previousState = UnityEngine.Random.state;
        if (randomSeed != 0)
            UnityEngine.Random.InitState(randomSeed);

        try
        {
            List<CircuitPath> paths = null;

            for (int attempt = 0; attempt < maxGenerationAttempts; attempt++)
            {
                if (TryBuildAllPaths(out paths))
                    break;
            }

            if (paths == null || paths.Count != circuitCount)
            {
                Debug.LogError("LaserPuzzleGenerator: no se pudo encontrar una configuración válida. Revisa el tamaño de la habitación, obstáculos y distancias.", this);
                return;
            }

            SpawnCircuits(paths);
            SpawnExtraMirrors(paths);

            Debug.Log($"LaserPuzzleGenerator: se generaron {paths.Count} circuitos.", this);
        }
        finally
        {
            UnityEngine.Random.state = previousState;
        }
    }

    [ContextMenu("Clear Generated Puzzle")]
    public void ClearGeneratedObjects()
    {
        if (generatedRoot == null)
        {
            GameObject root = new GameObject("Generated Laser Puzzle");
            root.transform.SetParent(transform, false);
            generatedRoot = root.transform;
        }

        for (int i = generatedRoot.childCount - 1; i >= 0; i--)
        {
            GameObject child = generatedRoot.GetChild(i).gameObject;
            if (Application.isPlaying)
                Destroy(child);
            else
                DestroyImmediate(child);
        }
    }

    private bool ValidateSetup()
    {
        if (roomBounds == null || emitterPrefab == null || receiverPrefab == null || mirrorPrefab == null)
        {
            Debug.LogError("LaserPuzzleGenerator: asigna Room Bounds, Emitter Prefab, Receiver Prefab y Mirror Prefab.", this);
            return false;
        }

        if (roomBounds.transform.rotation != Quaternion.identity)
        {
            Debug.LogWarning("LaserPuzzleGenerator: el BoxCollider de la habitación debe estar sin rotación. El cálculo utiliza sus bounds mundiales.", this);
        }

        if (maxMirrorsPerCircuit < minMirrorsPerCircuit)
            maxMirrorsPerCircuit = minMirrorsPerCircuit;

        Bounds b = RoomWorldBounds;
        if (b.size.x <= boundaryMargin * 2f || b.size.z <= boundaryMargin * 2f)
        {
            Debug.LogError("LaserPuzzleGenerator: la habitación es demasiado pequeña para el margen configurado.", this);
            return false;
        }

        float y = b.min.y + trajectoryHeight;
        if (y < b.min.y || y > b.max.y)
        {
            Debug.LogError("LaserPuzzleGenerator: trajectoryHeight debe estar dentro de la altura del BoxCollider.", this);
            return false;
        }

        return true;
    }

    private bool TryBuildAllPaths(out List<CircuitPath> result)
    {
        result = new List<CircuitPath>();

        for (int circuit = 0; circuit < circuitCount; circuit++)
        {
            bool found = false;

            for (int attempt = 0; attempt < pathAttemptsPerCircuit; attempt++)
            {
                if (!TryBuildCandidate(circuit, result, out CircuitPath candidate))
                    continue;

                result.Add(candidate);
                found = true;
                break;
            }

            if (!found)
            {
                result = null;
                return false;
            }
        }

        return true;
    }

    private bool TryBuildCandidate(int circuitID, List<CircuitPath> existingPaths, out CircuitPath candidate)
    {
        candidate = null;

        if (!TryGetSeparatedDevicePair(existingPaths, out WallPoint emitterWall, out WallPoint receiverWall))
            return false;

        int mirrorCount = UnityEngine.Random.Range(minMirrorsPerCircuit, maxMirrorsPerCircuit + 1);

        CircuitPath path = new CircuitPath
        {
            id = circuitID,
            emitterPosition = emitterWall.position,
            receiverPosition = receiverWall.position
        };

        path.points.Add(path.emitterPosition);

        for (int i = 0; i < mirrorCount; i++)
        {
            Vector3 mirrorPosition = RandomInteriorPosition();

            if (!IsMirrorPositionValid(mirrorPosition, path.points, existingPaths))
                return false;

            path.points.Add(mirrorPosition);
        }

        path.points.Add(path.receiverPosition);

        if (!ValidateCandidatePath(path, existingPaths))
            return false;

        candidate = path;
        return true;
    }

    private bool TryGetSeparatedDevicePair(List<CircuitPath> existingPaths, out WallPoint emitter, out WallPoint receiver)
    {
        emitter = default;
        receiver = default;

        List<Vector3> usedDevices = new List<Vector3>();
        foreach (CircuitPath path in existingPaths)
        {
            usedDevices.Add(path.emitterPosition);
            usedDevices.Add(path.receiverPosition);
        }

        for (int attempt = 0; attempt < 80; attempt++)
        {
            WallPoint a = RandomWallPoint();
            WallPoint b = RandomWallPoint();

            if (Vector3.Distance(a.position, b.position) < minDeviceDistance)
                continue;

            bool separated = true;
            foreach (Vector3 used in usedDevices)
            {
                if (Vector3.Distance(a.position, used) < minDeviceDistance || Vector3.Distance(b.position, used) < minDeviceDistance)
                {
                    separated = false;
                    break;
                }
            }

            if (!separated)
                continue;

            if (IsPointBlocked(a.position) || IsPointBlocked(b.position))
                continue;

            emitter = a;
            receiver = b;
            return true;
        }

        return false;
    }

    private WallPoint RandomWallPoint()
    {
        Bounds b = RoomWorldBounds;
        float y = b.min.y + trajectoryHeight;
        int side = UnityEngine.Random.Range(0, 4);

        float x = UnityEngine.Random.Range(b.min.x + boundaryMargin, b.max.x - boundaryMargin);
        float z = UnityEngine.Random.Range(b.min.z + boundaryMargin, b.max.z - boundaryMargin);

        WallPoint result = new WallPoint();

        switch (side)
        {
            case 0:
                result.position = new Vector3(b.min.x + wallInset, y, z);
                result.inward = Vector3.right;
                break;
            case 1:
                result.position = new Vector3(b.max.x - wallInset, y, z);
                result.inward = Vector3.left;
                break;
            case 2:
                result.position = new Vector3(x, y, b.min.z + wallInset);
                result.inward = Vector3.forward;
                break;
            default:
                result.position = new Vector3(x, y, b.max.z - wallInset);
                result.inward = Vector3.back;
                break;
        }

        return result;
    }

    private Vector3 RandomInteriorPosition()
    {
        Bounds b = RoomWorldBounds;
        return new Vector3(
            UnityEngine.Random.Range(b.min.x + boundaryMargin, b.max.x - boundaryMargin),
            b.min.y + trajectoryHeight,
            UnityEngine.Random.Range(b.min.z + boundaryMargin, b.max.z - boundaryMargin)
        );
    }

    private bool IsMirrorPositionValid(Vector3 position, List<Vector3> currentPoints, List<CircuitPath> existingPaths)
    {
        foreach (Vector3 point in currentPoints)
        {
            if (Vector3.Distance(position, point) < minMirrorDistance)
                return false;
        }

        foreach (CircuitPath path in existingPaths)
        {
            for (int i = 1; i < path.points.Count - 1; i++)
            {
                if (Vector3.Distance(position, path.points[i]) < minMirrorDistance)
                    return false;
            }

            if (DistanceToPath(position, path.points) < laserClearance)
                return false;
        }

        return !IsPointBlocked(position);
    }

    private bool ValidateCandidatePath(CircuitPath candidate, List<CircuitPath> existingPaths)
    {
        for (int i = 0; i < candidate.points.Count - 1; i++)
        {
            Vector3 a = candidate.points[i];
            Vector3 b = candidate.points[i + 1];

            if (Vector3.Distance(a, b) < minMirrorDistance)
                return false;

            if (SegmentBlocked(a, b))
                return false;

            for (int p = 1; p < candidate.points.Count - 1; p++)
            {
                if (p == i || p == i + 1)
                    continue;

                if (DistancePointToSegment(candidate.points[p], a, b) < laserClearance)
                    return false;
            }

            for (int j = i + 2; j < candidate.points.Count - 1; j++)
            {
                if (SegmentsDistance(a, b, candidate.points[j], candidate.points[j + 1]) < laserClearance)
                    return false;
            }
        }

        foreach (CircuitPath other in existingPaths)
        {
            for (int p = 1; p < candidate.points.Count - 1; p++)
            {
                if (DistanceToPath(candidate.points[p], other.points) < laserClearance)
                    return false;
            }

            for (int p = 1; p < other.points.Count - 1; p++)
            {
                if (DistanceToPath(other.points[p], candidate.points) < laserClearance)
                    return false;
            }

            if (!allowPathCrossings)
            {
                for (int i = 0; i < candidate.points.Count - 1; i++)
                {
                    for (int j = 0; j < other.points.Count - 1; j++)
                    {
                        if (SegmentsDistance(candidate.points[i], candidate.points[i + 1],
                            other.points[j], other.points[j + 1]) < pathClearance)
                            return false;
                    }
                }
            }
        }

        return true;
    }

    private void SpawnCircuits(List<CircuitPath> paths)
    {
        foreach (CircuitPath path in paths)
        {
            Vector3 firstDirection = (path.points[1] - path.points[0]).normalized;
            Quaternion emitterRotation = Quaternion.LookRotation(firstDirection, Vector3.up);

            Instantiate(emitterPrefab, path.emitterPosition, emitterRotation, generatedRoot);
            Instantiate(receiverPrefab, path.receiverPosition, Quaternion.LookRotation((path.points[path.points.Count - 2] - path.receiverPosition).normalized, Vector3.up), generatedRoot);

            for (int i = 1; i < path.points.Count - 1; i++)
            {
                Vector3 incoming = (path.points[i] - path.points[i - 1]).normalized;
                Vector3 outgoing = (path.points[i + 1] - path.points[i]).normalized;

                Vector3 normal = (incoming - outgoing).normalized;
                if (normal.sqrMagnitude < 0.0001f)
                    normal = Vector3.Cross(incoming, Vector3.up).normalized;

                Quaternion rotation = Quaternion.LookRotation(normal, Vector3.up);
                GameObject mirror = Instantiate(mirrorPrefab, path.points[i], rotation, generatedRoot);

                PuzzleMirror mirrorScript = mirror.GetComponentInChildren<PuzzleMirror>();
                if (mirrorScript != null)
                    mirrorScript.SetGeneratedWorldRotation(rotation);
            }
        }
    }

    private void SpawnExtraMirrors(List<CircuitPath> paths)
    {
        int spawned = 0;
        int attempts = Mathf.Max(100, extraMirrorCount * 30);

        for (int i = 0; i < attempts && spawned < extraMirrorCount; i++)
        {
            Vector3 position = RandomInteriorPosition();

            if (IsPointBlocked(position))
                continue;

            bool valid = true;

            foreach (CircuitPath path in paths)
            {
                if (DistanceToPath(position, path.points) < extraMirrorPathClearance)
                {
                    valid = false;
                    break;
                }

                if (Vector3.Distance(position, path.emitterPosition) < minDeviceDistance || Vector3.Distance(position, path.receiverPosition) < minDeviceDistance)
                {
                    valid = false;
                    break;
                }

                for (int p = 1; p < path.points.Count - 1; p++)
                {
                    if (Vector3.Distance(position, path.points[p]) < minMirrorDistance)
                    {
                        valid = false;
                        break;
                    }
                }

                if (!valid)
                    break;
            }

            if (!valid)
                continue;

            Quaternion randomRotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
            Instantiate(mirrorPrefab, position, randomRotation, generatedRoot);
            spawned++;
        }

        if (spawned < extraMirrorCount)
            Debug.LogWarning($"LaserPuzzleGenerator: se colocaron {spawned}/{extraMirrorCount} espejos adicionales. La habitación puede no tener espacio suficiente.", this);
    }

    private bool SegmentBlocked(Vector3 a, Vector3 b)
    {
        if (!checkExistingObjects)
            return false;

        Vector3 delta = b - a;
        float distance = delta.magnitude;
        if (distance <= 0.001f)
            return true;

        Vector3 direction = delta / distance;
        int steps = Mathf.Max(1, Mathf.CeilToInt(distance / obstacleCheckStep));

        for (int i = 1; i < steps; i++)
        {
            Vector3 sample = Vector3.Lerp(a, b, i / (float)steps);
            if (IsPointBlocked(sample))
                return true;
        }

        if (obstacleClearance > 0f)
        {
            if (SphereCastHitsObstacle(a, direction, distance) || SphereCastHitsObstacle(a + direction * 0.02f, direction, distance))
                return true;
        }

        return false;
    }

    private bool SphereCastHitsObstacle(Vector3 origin, Vector3 direction, float distance)
    {
        RaycastHit[] hits = Physics.SphereCastAll(origin, obstacleClearance, direction, distance, obstacleLayers, QueryTriggerInteraction.Ignore);

        foreach (RaycastHit hit in hits)
        {
            if (IsGeneratedOrBounds(hit.collider.transform))
                continue;
            return true;
        }

        return false;
    }

    private bool IsPointBlocked(Vector3 point)
    {
        if (!checkExistingObjects || obstacleClearance <= 0f)
            return false;

        Collider[] hits = Physics.OverlapSphere(point, obstacleClearance, obstacleLayers, QueryTriggerInteraction.Ignore);

        foreach (Collider hit in hits)
        {
            if (IsGeneratedOrBounds(hit.transform))
                continue;
            return true;
        }

        return false;
    }

    private bool IsGeneratedOrBounds(Transform target)
    {
        if (roomBounds != null && (target == roomBounds.transform || target.IsChildOf(roomBounds.transform)))
            return true;

        if (generatedRoot != null && (target == generatedRoot || target.IsChildOf(generatedRoot)))
            return true;

        return false;
    }

    private static float DistanceToPath(Vector3 point, List<Vector3> points)
    {
        float best = float.MaxValue;
        for (int i = 0; i < points.Count - 1; i++)
            best = Mathf.Min(best, DistancePointToSegment(point, points[i], points[i + 1]));
        return best;
    }

    private static float DistancePointToSegment(Vector3 point, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float denominator = ab.sqrMagnitude;
        if (denominator < 0.000001f)
            return Vector3.Distance(point, a);

        float t = Mathf.Clamp01(Vector3.Dot(point - a, ab) / denominator);
        return Vector3.Distance(point, a + ab * t);
    }

    private static float SegmentsDistance(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
    {
        Vector3 d1 = q1 - p1;
        Vector3 d2 = q2 - p2;
        Vector3 r = p1 - p2;
        float a = Vector3.Dot(d1, d1);
        float e = Vector3.Dot(d2, d2);
        float f = Vector3.Dot(d2, r);
        float s, t;

        if (a <= 0.000001f && e <= 0.000001f)
            return Vector3.Distance(p1, p2);

        if (a <= 0.000001f)
        {
            s = 0f;
            t = Mathf.Clamp01(f / e);
        }
        else
        {
            float c = Vector3.Dot(d1, r);
            if (e <= 0.000001f)
            {
                t = 0f;
                s = Mathf.Clamp01(-c / a);
            }
            else
            {
                float b = Vector3.Dot(d1, d2);
                float denominator = a * e - b * b;
                s = denominator != 0f ? Mathf.Clamp01((b * f - c * e) / denominator) : 0f;
                t = (b * s + f) / e;

                if (t < 0f)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else if (t > 1f)
                {
                    t = 1f;
                    s = Mathf.Clamp01((b - c) / a);
                }
            }
        }

        Vector3 c1 = p1 + d1 * s;
        Vector3 c2 = p2 + d2 * t;
        return Vector3.Distance(c1, c2);
    }
}
*/

using System.Collections.Generic;
using UnityEngine;

public class LaserPuzzleGenerator : MonoBehaviour
{
    private enum WallSide { West, East, South, North }

    private struct WallPoint
    {
        public Vector3 position;
        public Vector3 inward;
        public WallSide side;
    }

    private class CircuitPath
    {
        public int id;
        public WallPoint emitter;
        public WallPoint receiver;
        public List<Vector3> points = new List<Vector3>();
    }

    [Header("Room")]
    [SerializeField] private BoxCollider roomBounds;
    [Tooltip("Separación desde la cara interior de la pared hasta el pivote del emisor/receptor.")]
    [SerializeField, Min(0f)] private float wallInset = 0.08f;
    [Tooltip("Altura del pivote de la base de los espejos respecto al suelo.")]
    [SerializeField, Min(0f)] private float floorSurfaceOffset = 0.01f;
    [Tooltip("Altura del rayo medida desde el suelo. Debe quedar dentro de la superficie reflectante.")]
    [SerializeField, Min(0.05f)] private float mirrorBeamHeight = 0.8f;
    [SerializeField, Min(0.1f)] private float boundaryMargin = 0.75f;
    [Tooltip("Distancia desde cada dispositivo hasta el primer/último espejo.")]
    [SerializeField, Min(0.25f)] private float endMirrorDistance = 1.5f;

    [Header("Prefabs")]
    [SerializeField] private GameObject emitterPrefab;
    [SerializeField] private GameObject receiverPrefab;
    [SerializeField] private GameObject mirrorPrefab;
    [SerializeField] private Transform generatedRoot;

    [Header("Circuit Count")]
    [SerializeField, Min(1)] private int circuitCount = 2;
    [Tooltip("El mínimo efectivo es 2 porque cada ruta debe tener un espejo junto al emisor y otro junto al receptor.")]
    [SerializeField, Min(2)] private int minMirrorsPerCircuit = 2;
    [SerializeField, Min(2)] private int maxMirrorsPerCircuit = 5;
    [SerializeField, Min(0)] private int extraMirrorCount = 8;

    [Header("Circuit Isolation")]
    [SerializeField] private bool allowPathCrossings = false;
    [SerializeField, Min(0.1f)] private float pathClearance = 1.25f;
    [Tooltip("Distancia mínima entre un rayo y espejos que no pertenecen a ese recorrido.")]
    [SerializeField, Min(0.1f)] private float laserClearance = 0.7f;
    [SerializeField, Min(0.1f)] private float minMirrorDistance = 0.8f;
    [SerializeField, Min(0.1f)] private float minDeviceDistance = 2f;
    [SerializeField, Min(0.1f)] private float extraMirrorPathClearance = 1.5f;

    [Header("Level Obstacles")]
    [SerializeField] private bool checkExistingObjects = true;
    [Tooltip("Incluye aquí columnas, muebles y geometría interior que deba bloquear el láser. Excluye suelo y paredes perimetrales.")]
    [SerializeField] private LayerMask obstacleLayers;
    [SerializeField, Min(0f)] private float obstacleClearance = 0.2f;
    [SerializeField, Min(0.05f)] private float obstacleCheckStep = 0.3f;

    [Header("Generation")]
    [SerializeField, Min(1)] private int maxGenerationAttempts = 30;
    [SerializeField, Min(1)] private int pathAttemptsPerCircuit = 150;
    [SerializeField] private int randomSeed = 0;
    [SerializeField] private bool generateOnStart = true;

    private Bounds RoomBounds => roomBounds.bounds;
    private float FloorY => RoomBounds.min.y + floorSurfaceOffset;
    private float BeamY => FloorY + mirrorBeamHeight;

    private void Start()
    {
        if (generateOnStart)
            GeneratePuzzle();
    }

    [ContextMenu("Generate Puzzle")]
    public void GeneratePuzzle()
    {
        if (!ValidateSetup())
            return;

        ClearGeneratedObjects();

        Random.State previousState = Random.state;
        if (randomSeed != 0)
            Random.InitState(randomSeed);

        try
        {
            List<CircuitPath> paths = null;

            for (int attempt = 0; attempt < maxGenerationAttempts; attempt++)
            {
                if (TryBuildAllPaths(out paths))
                    break;
            }

            if (paths == null || paths.Count != circuitCount)
            {
                Debug.LogError("LaserPuzzleGenerator: no se encontró una distribución válida. Aumenta los intentos, reduce las distancias o revisa los obstáculos.", this);
                return;
            }

            SpawnCircuits(paths);
            SpawnExtraMirrors(paths);

            Debug.Log("LaserPuzzleGenerator: se generaron " + paths.Count + " circuitos.", this);
        }
        finally
        {
            Random.state = previousState;
        }
    }

    [ContextMenu("Clear Generated Puzzle")]
    public void ClearGeneratedObjects()
    {
        if (generatedRoot == null)
        {
            GameObject root = new GameObject("Generated Laser Puzzle");
            root.transform.SetParent(transform, false);
            generatedRoot = root.transform;
        }

        for (int i = generatedRoot.childCount - 1; i >= 0; i--)
        {
            GameObject child = generatedRoot.GetChild(i).gameObject;
            if (Application.isPlaying)
                Destroy(child);
            else
                DestroyImmediate(child);
        }
    }

    private bool ValidateSetup()
    {
        if (roomBounds == null || emitterPrefab == null || receiverPrefab == null || mirrorPrefab == null)
        {
            Debug.LogError("LaserPuzzleGenerator: asigna Room Bounds, Emitter Prefab, Receiver Prefab y Mirror Prefab.", this);
            return false;
        }

        if (roomBounds.transform.rotation != Quaternion.identity)
            Debug.LogWarning("LaserPuzzleGenerator: Room Bounds debe estar sin rotación; se utilizan sus bounds mundiales.", this);

        if (maxMirrorsPerCircuit < minMirrorsPerCircuit)
            maxMirrorsPerCircuit = minMirrorsPerCircuit;

        Bounds b = RoomBounds;
        if (b.size.x <= boundaryMargin * 2f + endMirrorDistance * 2f ||
            b.size.z <= boundaryMargin * 2f + endMirrorDistance * 2f)
        {
            Debug.LogError("LaserPuzzleGenerator: Room Bounds es demasiado pequeño para los márgenes y distancias configurados.", this);
            return false;
        }

        if (BeamY > b.max.y)
        {
            Debug.LogError("LaserPuzzleGenerator: mirrorBeamHeight supera la altura del BoxCollider. Ajusta Room Bounds o mirrorBeamHeight.", this);
            return false;
        }

        return true;
    }

    private bool TryBuildAllPaths(out List<CircuitPath> result)
    {
        result = new List<CircuitPath>();

        for (int id = 0; id < circuitCount; id++)
        {
            bool found = false;

            for (int attempt = 0; attempt < pathAttemptsPerCircuit; attempt++)
            {
                if (!TryBuildCandidate(id, result, out CircuitPath candidate))
                    continue;

                result.Add(candidate);
                found = true;
                break;
            }

            if (!found)
            {
                result = null;
                return false;
            }
        }

        return true;
    }

    private bool TryBuildCandidate(int id, List<CircuitPath> existing, out CircuitPath candidate)
    {
        candidate = null;

        if (!TryGetDevicePair(existing, out WallPoint emitter, out WallPoint receiver))
            return false;

        int mirrorCount = Random.Range(
            Mathf.Max(2, minMirrorsPerCircuit),
            Mathf.Max(2, maxMirrorsPerCircuit) + 1);

        CircuitPath path = new CircuitPath
        {
            id = id,
            emitter = emitter,
            receiver = receiver
        };

        Vector3 firstMirror = emitter.position + emitter.inward * endMirrorDistance;
        Vector3 lastMirror = receiver.position + receiver.inward * endMirrorDistance;

        path.points.Add(emitter.position);
        path.points.Add(firstMirror);

        for (int i = 0; i < mirrorCount - 2; i++)
        {
            Vector3 p = RandomInteriorBeamPoint();
            if (!IsNewMirrorPositionValid(p, path.points, existing))
                return false;
            path.points.Add(p);
        }

        if (Vector3.Distance(firstMirror, lastMirror) < minMirrorDistance)
            return false;

        if (mirrorCount > 2 && !IsNewMirrorPositionValid(lastMirror, path.points, existing))
            return false;

        if (mirrorCount == 2)
        {
            if (Vector3.Distance(firstMirror, lastMirror) < minMirrorDistance)
                return false;
        }

        path.points.Add(lastMirror);
        path.points.Add(receiver.position);

        if (!ValidatePath(path, existing))
            return false;

        candidate = path;
        return true;
    }

    private bool TryGetDevicePair(List<CircuitPath> existing, out WallPoint emitter, out WallPoint receiver)
    {
        emitter = default;
        receiver = default;

        for (int attempt = 0; attempt < 120; attempt++)
        {
            WallPoint a = RandomWallPoint();
            WallPoint b = RandomWallPoint();

            if (a.side == b.side)
                continue;

            if (Vector3.Distance(a.position, b.position) < minDeviceDistance)
                continue;

            bool separated = true;
            foreach (CircuitPath path in existing)
            {
                if (Vector3.Distance(a.position, path.emitter.position) < minDeviceDistance ||
                    Vector3.Distance(a.position, path.receiver.position) < minDeviceDistance ||
                    Vector3.Distance(b.position, path.emitter.position) < minDeviceDistance ||
                    Vector3.Distance(b.position, path.receiver.position) < minDeviceDistance)
                {
                    separated = false;
                    break;
                }
            }

            if (!separated || IsPointBlocked(a.position) || IsPointBlocked(b.position))
                continue;

            emitter = a;
            receiver = b;
            return true;
        }

        return false;
    }

    private WallPoint RandomWallPoint()
    {
        Bounds b = RoomBounds;
        int side = Random.Range(0, 4);
        float x = Random.Range(b.min.x + boundaryMargin, b.max.x - boundaryMargin);
        float z = Random.Range(b.min.z + boundaryMargin, b.max.z - boundaryMargin);

        WallPoint result = new WallPoint();
        switch ((WallSide)side)
        {
            case WallSide.West:
                result.position = new Vector3(b.min.x + wallInset, BeamY, z);
                result.inward = Vector3.right;
                result.side = WallSide.West;
                break;
            case WallSide.East:
                result.position = new Vector3(b.max.x - wallInset, BeamY, z);
                result.inward = Vector3.left;
                result.side = WallSide.East;
                break;
            case WallSide.South:
                result.position = new Vector3(x, BeamY, b.min.z + wallInset);
                result.inward = Vector3.forward;
                result.side = WallSide.South;
                break;
            default:
                result.position = new Vector3(x, BeamY, b.max.z - wallInset);
                result.inward = Vector3.back;
                result.side = WallSide.North;
                break;
        }

        return result;
    }

    private Vector3 RandomInteriorBeamPoint()
    {
        Bounds b = RoomBounds;
        return new Vector3(
            Random.Range(b.min.x + boundaryMargin, b.max.x - boundaryMargin),
            BeamY,
            Random.Range(b.min.z + boundaryMargin, b.max.z - boundaryMargin));
    }

    private bool IsNewMirrorPositionValid(Vector3 p, List<Vector3> currentPoints, List<CircuitPath> existing)
    {
        Bounds b = RoomBounds;
        if (p.x < b.min.x + boundaryMargin || p.x > b.max.x - boundaryMargin ||
            p.z < b.min.z + boundaryMargin || p.z > b.max.z - boundaryMargin)
            return false;

        foreach (Vector3 point in currentPoints)
            if (Vector3.Distance(p, point) < minMirrorDistance)
                return false;

        foreach (CircuitPath other in existing)
        {
            for (int i = 1; i < other.points.Count - 1; i++)
                if (Vector3.Distance(p, other.points[i]) < minMirrorDistance)
                    return false;

            if (DistanceToPath(p, other.points) < laserClearance)
                return false;
        }

        return !IsPointBlocked(p);
    }

    private bool ValidatePath(CircuitPath path, List<CircuitPath> existing)
    {
        for (int i = 0; i < path.points.Count - 1; i++)
        {
            Vector3 a = path.points[i];
            Vector3 b = path.points[i + 1];

            if (Vector3.Distance(a, b) < minMirrorDistance)
                return false;

            if (SegmentBlocked(a, b))
                return false;

            for (int p = 1; p < path.points.Count - 1; p++)
            {
                if (p == i || p == i + 1)
                    continue;

                if (DistancePointToSegment(path.points[p], a, b) < laserClearance)
                    return false;
            }

            for (int j = i + 2; j < path.points.Count - 1; j++)
            {
                if (SegmentsDistance(a, b, path.points[j], path.points[j + 1]) < laserClearance)
                    return false;
            }
        }

        foreach (CircuitPath other in existing)
        {
            for (int p = 1; p < path.points.Count - 1; p++)
                if (DistanceToPath(path.points[p], other.points) < laserClearance)
                    return false;

            for (int p = 1; p < other.points.Count - 1; p++)
                if (DistanceToPath(other.points[p], path.points) < laserClearance)
                    return false;

            if (!allowPathCrossings)
            {
                for (int i = 0; i < path.points.Count - 1; i++)
                    for (int j = 0; j < other.points.Count - 1; j++)
                        if (SegmentsDistance(path.points[i], path.points[i + 1],
                            other.points[j], other.points[j + 1]) < pathClearance)
                            return false;
            }
        }

        return true;
    }

    private void SpawnCircuits(List<CircuitPath> paths)
    {
        foreach (CircuitPath path in paths)
        {
            Quaternion emitterRotation = Quaternion.LookRotation(path.emitter.inward, Vector3.up);
            Quaternion receiverRotation = Quaternion.LookRotation(path.receiver.inward, Vector3.up);

            Instantiate(emitterPrefab, path.emitter.position, emitterRotation, generatedRoot);
            Instantiate(receiverPrefab, path.receiver.position, receiverRotation, generatedRoot);

            for (int i = 1; i < path.points.Count - 1; i++)
            {
                Vector3 incoming = (path.points[i] - path.points[i - 1]).normalized;
                Vector3 outgoing = (path.points[i + 1] - path.points[i]).normalized;

                Vector3 normal = (incoming - outgoing).normalized;
                if (normal.sqrMagnitude < 0.0001f)
                    normal = Vector3.Cross(incoming, Vector3.up).normalized;

                Quaternion mirrorRotation = Quaternion.LookRotation(normal, Vector3.up);
                Vector3 mirrorBasePosition = new Vector3(path.points[i].x, FloorY, path.points[i].z);

                GameObject mirror = Instantiate(mirrorPrefab, mirrorBasePosition, mirrorRotation, generatedRoot);

                PuzzleMirror mirrorScript = mirror.GetComponentInChildren<PuzzleMirror>();
                if (mirrorScript != null)
                    mirrorScript.SetGeneratedWorldRotation(mirrorRotation);
                else
                    Debug.LogWarning("LaserPuzzleGenerator: el prefab de espejo no contiene PuzzleMirror.", mirror);
            }
        }
    }

    private void SpawnExtraMirrors(List<CircuitPath> paths)
    {
        int spawned = 0;
        int attempts = Mathf.Max(100, extraMirrorCount * 40);

        for (int i = 0; i < attempts && spawned < extraMirrorCount; i++)
        {
            Vector3 beamPoint = RandomInteriorBeamPoint();
            if (IsPointBlocked(beamPoint))
                continue;

            bool valid = true;
            foreach (CircuitPath path in paths)
            {
                if (DistanceToPath(beamPoint, path.points) < extraMirrorPathClearance)
                {
                    valid = false;
                    break;
                }

                if (Vector3.Distance(beamPoint, path.emitter.position) < minDeviceDistance ||
                    Vector3.Distance(beamPoint, path.receiver.position) < minDeviceDistance)
                {
                    valid = false;
                    break;
                }

                for (int p = 1; p < path.points.Count - 1; p++)
                {
                    if (Vector3.Distance(beamPoint, path.points[p]) < minMirrorDistance)
                    {
                        valid = false;
                        break;
                    }
                }

                if (!valid)
                    break;
            }

            if (!valid)
                continue;

            Vector3 basePosition = new Vector3(beamPoint.x, FloorY, beamPoint.z);
            Quaternion randomRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            GameObject extra = Instantiate(mirrorPrefab, basePosition, randomRotation, generatedRoot);

            PuzzleMirror mirrorScript = extra.GetComponentInChildren<PuzzleMirror>();
            if (mirrorScript != null)
                mirrorScript.SetGeneratedWorldRotation(randomRotation);

            spawned++;
        }

        if (spawned < extraMirrorCount)
            Debug.LogWarning("LaserPuzzleGenerator: se colocaron " + spawned + "/" + extraMirrorCount +
                " espejos adicionales. Puede faltar espacio libre.", this);
    }

    private bool SegmentBlocked(Vector3 a, Vector3 b)
    {
        if (!checkExistingObjects || obstacleLayers.value == 0)
            return false;

        Vector3 delta = b - a;
        float distance = delta.magnitude;
        if (distance <= 0.001f)
            return true;

        Vector3 direction = delta / distance;
        int steps = Mathf.Max(1, Mathf.CeilToInt(distance / obstacleCheckStep));

        for (int i = 1; i < steps; i++)
        {
            Vector3 sample = Vector3.Lerp(a, b, i / (float)steps);
            if (IsPointBlocked(sample))
                return true;
        }

        if (obstacleClearance > 0f)
        {
            RaycastHit[] hits = Physics.SphereCastAll(a + direction * 0.02f,
                obstacleClearance, direction, Mathf.Max(0f, distance - 0.04f),
                obstacleLayers, QueryTriggerInteraction.Ignore);

            foreach (RaycastHit hit in hits)
                if (!IsGeneratedOrBounds(hit.collider.transform))
                    return true;
        }

        return false;
    }

    private bool IsPointBlocked(Vector3 point)
    {
        if (!checkExistingObjects || obstacleLayers.value == 0 || obstacleClearance <= 0f)
            return false;

        Collider[] hits = Physics.OverlapSphere(point, obstacleClearance,
            obstacleLayers, QueryTriggerInteraction.Ignore);

        foreach (Collider hit in hits)
            if (!IsGeneratedOrBounds(hit.transform))
                return true;

        return false;
    }

    private bool IsGeneratedOrBounds(Transform target)
    {
        if (roomBounds != null &&
            (target == roomBounds.transform || target.IsChildOf(roomBounds.transform)))
            return true;

        if (generatedRoot != null &&
            (target == generatedRoot || target.IsChildOf(generatedRoot)))
            return true;

        return false;
    }

    private static float DistanceToPath(Vector3 point, List<Vector3> points)
    {
        float best = float.MaxValue;
        for (int i = 0; i < points.Count - 1; i++)
            best = Mathf.Min(best, DistancePointToSegment(point, points[i], points[i + 1]));
        return best;
    }

    private static float DistancePointToSegment(Vector3 point, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float sqr = ab.sqrMagnitude;
        if (sqr < 0.000001f)
            return Vector3.Distance(point, a);

        float t = Mathf.Clamp01(Vector3.Dot(point - a, ab) / sqr);
        return Vector3.Distance(point, a + ab * t);
    }

    private static float SegmentsDistance(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
    {
        Vector3 d1 = q1 - p1;
        Vector3 d2 = q2 - p2;
        Vector3 r = p1 - p2;
        float a = Vector3.Dot(d1, d1);
        float e = Vector3.Dot(d2, d2);
        float f = Vector3.Dot(d2, r);
        float s, t;

        if (a <= 0.000001f && e <= 0.000001f)
            return Vector3.Distance(p1, p2);

        if (a <= 0.000001f)
        {
            s = 0f;
            t = Mathf.Clamp01(f / e);
        }
        else
        {
            float c = Vector3.Dot(d1, r);
            if (e <= 0.000001f)
            {
                t = 0f;
                s = Mathf.Clamp01(-c / a);
            }
            else
            {
                float b = Vector3.Dot(d1, d2);
                float denominator = a * e - b * b;
                s = denominator != 0f ? Mathf.Clamp01((b * f - c * e) / denominator) : 0f;
                t = (b * s + f) / e;

                if (t < 0f)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else if (t > 1f)
                {
                    t = 1f;
                    s = Mathf.Clamp01((b - c) / a);
                }
            }
        }

        Vector3 c1 = p1 + d1 * s;
        Vector3 c2 = p2 + d2 * t;
        return Vector3.Distance(c1, c2);
    }
}
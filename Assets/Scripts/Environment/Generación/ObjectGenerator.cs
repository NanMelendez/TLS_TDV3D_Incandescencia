
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class ObjectGenerator : MonoBehaviour
{
    [Header("ROOM SETTINGS")]
    [SerializeField] private BoxCollider roomCollider;

    [Range(1, 2)]
    [SerializeField] private int maxObjectsPerWall = 2;

    [Header("OBJECT SETTINGS")]
    [SerializeField] private List<GameObject> objectPrefabs = new List<GameObject>();

    [SerializeField] private Transform generatedParent;

    [Header("PLACEMENT SETTINGS")]
    [Min(0f)]
    [SerializeField] private float minimumSeparation = 2f;

    [Min(0f)]
    [SerializeField] private float wallOffset = 0f;

    [SerializeField] private Vector2 heightRange = new Vector2(1f, 2.5f);

    [Header("ORIENTATION")]
    [SerializeField] private Vector3 rotationOffset;

    [Header("GENERATION")]
    [Min(1)]
    [SerializeField] private int positionAttempts = 40;

    [SerializeField] private bool generateOnStart = false;

    private readonly List<GameObject> generatedObjects =
        new List<GameObject>();

    private readonly List<WallPlacement> wallPlacements =
        new List<WallPlacement>();

    private const int WALL_COUNT = 4;
    private const float FIT_TOLERANCE = 0.001f;

    // =========================================================
    // DATA STRUCTURES
    // =========================================================

    private enum WallType
    {
        Left,
        Right,
        Back,
        Front
    }

    private class WallPlacement
    {
        public WallType type;

        public int objectCount;

        public List<ObjectPlacement> objects =
            new List<ObjectPlacement>();
    }

    private struct ObjectPlacement
    {
        public float horizontalCenter;
        public float horizontalHalfSize;
    }

    private struct PlacementCandidate
    {
        public WallType wall;

        public GameObject instance;

        public Vector3 rootLocalPosition;

        public Bounds localBounds;

        public float horizontalCenter;

        public float horizontalHalfSize;
    }

    private struct WallDefinition
    {
        public WallType type;

        public int normalAxis;
        public int tangentAxis;

        public float plane;
        public float inwardSign;

        public float tangentCenter;
        public float tangentHalfSize;
    }

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void Start()
    {
        if (generateOnStart)
            GenerateObjects();
    }

    private void InitializeWalls()
    {
        wallPlacements.Clear();

        for (int i = 0; i < WALL_COUNT; i++)
        {
            wallPlacements.Add(new WallPlacement
            {
                type = (WallType)i,
                objectCount = 0
            });
        }
    }

    // =========================================================
    // AUTOMATIC REFERENCES
    // =========================================================

    private bool FindRoomCollider()
    {
        if (roomCollider != null)
            return true;

        // Same GameObject.
        roomCollider = GetComponent<BoxCollider>();

        if (roomCollider != null)
            return true;

        // Parent objects.
        roomCollider = GetComponentInParent<BoxCollider>();

        if (roomCollider != null)
            return true;

        // Child objects, including inactive ones.
        roomCollider = GetComponentInChildren<BoxCollider>(true);

        if (roomCollider != null)
            return true;

        Debug.LogError(
            "RoomObjectGenerator: No BoxCollider was found.",
            this
        );

        return false;
    }

    private void FindGeneratedParent()
    {
        if (generatedParent != null)
            return;

        // Search all loaded scenes, including inactive objects.
        Transform[] sceneObjects =
            FindObjectsOfType<Transform>(true);

        foreach (Transform obj in sceneObjects)
        {
            if (obj.name != "GeneratedObjects")
                continue;

            if (!obj.gameObject.scene.IsValid() ||
                !obj.gameObject.scene.isLoaded)
                continue;

            generatedParent = obj;

            Debug.Log(
                "RoomObjectGenerator: GeneratedObjects found.",
                this
            );

            return;
        }

        // Fallback.
        generatedParent = transform;

        Debug.LogWarning(
            "RoomObjectGenerator: GeneratedObjects was not found. " +
            "Using this GameObject as parent.",
            this
        );
    }

    // =========================================================
    // MAIN GENERATION
    // =========================================================

    [ContextMenu("Generate Objects")]
    public bool GenerateObjects()
    {
        FindGeneratedParent();

        if (!FindRoomCollider())
            return false;

        ClearGeneratedObjects();

        if (!ValidateSettings())
            return false;

        InitializeWalls();

        List<GameObject> shuffledPrefabs =
            new List<GameObject>(objectPrefabs);

        Shuffle(shuffledPrefabs);

        int capacity = WALL_COUNT * maxObjectsPerWall;

        if (shuffledPrefabs.Count > capacity)
        {
            Debug.LogError(
                $"RoomObjectGenerator: {shuffledPrefabs.Count} prefabs " +
                $"exceed the maximum room capacity of {capacity}.",
                this
            );

            return false;
        }

        foreach (GameObject prefab in shuffledPrefabs)
        {
            if (!TryGeneratePrefab(prefab))
            {
                Debug.LogError(
                    $"RoomObjectGenerator: Could not place '{prefab.name}'. " +
                    "Not enough available space in the room.",
                    this
                );

                ClearGeneratedObjects();

                InitializeWalls();

                return false;
            }
        }

        Debug.Log(
            $"RoomObjectGenerator: Successfully generated " +
            $"{generatedObjects.Count} objects.",
            this
        );

        return true;
    }

    private bool ValidateSettings()
    {
        if (roomCollider == null)
            return false;

        if (objectPrefabs == null || objectPrefabs.Count == 0)
        {
            Debug.LogWarning(
                "RoomObjectGenerator: No prefabs assigned.",
                this
            );

            return false;
        }

        if (objectPrefabs.Exists(p => p == null))
        {
            Debug.LogError(
                "RoomObjectGenerator: Empty prefab slots detected.",
                this
            );

            return false;
        }

        if (heightRange.x > heightRange.y)
        {
            Debug.LogError(
                "RoomObjectGenerator: Invalid height range.",
                this
            );

            return false;
        }

        Vector3 scale = roomCollider.transform.lossyScale;

        if (Mathf.Abs(scale.x) < FIT_TOLERANCE ||
            Mathf.Abs(scale.y) < FIT_TOLERANCE ||
            Mathf.Abs(scale.z) < FIT_TOLERANCE)
        {
            Debug.LogError(
                "RoomObjectGenerator: Invalid room scale.",
                this
            );

            return false;
        }

        return true;
    }

    // =========================================================
    // PREFAB DISTRIBUTION
    // =========================================================

    private bool TryGeneratePrefab(GameObject prefab)
    {
        List<PlacementCandidate> freeWallCandidates =
            new List<PlacementCandidate>();

        List<PlacementCandidate> occupiedWallCandidates =
            new List<PlacementCandidate>();

        for (int i = 0; i < WALL_COUNT; i++)
        {
            WallPlacement wall = wallPlacements[i];

            if (wall.objectCount >= maxObjectsPerWall)
                continue;

            if (TryFindPosition(
                prefab,
                wall.type,
                out PlacementCandidate candidate))
            {
                if (wall.objectCount == 0)
                    freeWallCandidates.Add(candidate);
                else
                    occupiedWallCandidates.Add(candidate);
            }
        }

        // Prioritize walls without objects.
        List<PlacementCandidate> availableCandidates =
            freeWallCandidates.Count > 0
            ? freeWallCandidates
            : occupiedWallCandidates;

        if (availableCandidates.Count == 0)
            return false;

        int selectedIndex = Random.Range(
            0,
            availableCandidates.Count
        );

        PlacementCandidate selected =
            availableCandidates[selectedIndex];

        // Destroy unused candidate instances.
        foreach (PlacementCandidate candidate in freeWallCandidates)
        {
            if (candidate.instance != selected.instance)
                DestroyTemporary(candidate.instance);
        }

        foreach (PlacementCandidate candidate in occupiedWallCandidates)
        {
            if (candidate.instance != selected.instance)
                DestroyTemporary(candidate.instance);
        }

        return FinalizePlacement(prefab, selected);
    }

    // =========================================================
    // POSITION CALCULATION
    // =========================================================

    private bool TryFindPosition(
        GameObject prefab,
        WallType wallType,
        out PlacementCandidate result)
    {
        result = default;

        Transform roomTransform = roomCollider.transform;

        Bounds roomBounds = GetRoomLocalBounds();

        WallDefinition wall =
            GetWallDefinition(wallType, roomBounds);

        Vector3 inwardDirection =
            GetInwardDirection(wallType, roomTransform);

        Quaternion rotation =
            Quaternion.LookRotation(
                inwardDirection,
                roomTransform.up
            ) * Quaternion.Euler(rotationOffset);

        // Create a candidate instance.
        GameObject instance = Instantiate(
            prefab,
            Vector3.zero,
            rotation
        );

        instance.hideFlags = HideFlags.HideAndDontSave;

        Bounds objectBounds = GetObjectLocalBounds(instance);

        Vector3 rootLocalPosition =
            roomTransform.InverseTransformPoint(
                instance.transform.position
            );

        float horizontalHalf =
            objectBounds.extents[wall.tangentAxis];

        float normalEdge =
            wall.inwardSign > 0f
            ? objectBounds.min[wall.normalAxis]
            : objectBounds.max[wall.normalAxis];

        float tangentMinimum =
            wall.tangentCenter -
            wall.tangentHalfSize +
            horizontalHalf;

        float tangentMaximum =
            wall.tangentCenter +
            wall.tangentHalfSize -
            horizontalHalf;

        float floorHeight = roomBounds.min.y;

        float minimumHeight =
            floorHeight + Mathf.Max(
                heightRange.x,
                objectBounds.extents.y
            );

        float maximumHeight =
            Mathf.Min(
                floorHeight + heightRange.y,
                roomBounds.max.y - objectBounds.extents.y
            );

        if (tangentMinimum > tangentMaximum ||
            minimumHeight > maximumHeight)
        {
            DestroyTemporary(instance);
            return false;
        }

        WallPlacement existingWall =
            wallPlacements[(int)wallType];

        for (int attempt = 0; attempt < positionAttempts; attempt++)
        {
            float horizontal = Random.Range(
                tangentMinimum,
                tangentMaximum
            );

            float height = Random.Range(
                minimumHeight,
                maximumHeight
            );

            if (!HasEnoughSeparation(
                existingWall,
                horizontal,
                horizontalHalf))
            {
                continue;
            }

            Vector3 delta = Vector3.zero;

            // Horizontal placement.
            delta[wall.tangentAxis] =
                horizontal - objectBounds.center[wall.tangentAxis];

            // Vertical placement.
            delta.y = height - objectBounds.center.y;

            // Align the object's outer surface with the wall.
            delta[wall.normalAxis] =
                wall.plane - normalEdge;

            // Move slightly towards the room interior.
            delta[wall.normalAxis] +=
                wall.inwardSign * wallOffset;

            Vector3 candidateRootPosition =
                rootLocalPosition + delta;

            Bounds candidateBounds = objectBounds;

            candidateBounds.center += delta;

            if (!IsInsideRoom(candidateBounds, roomBounds))
                continue;

            result = new PlacementCandidate
            {
                wall = wallType,
                instance = instance,
                rootLocalPosition = candidateRootPosition,
                localBounds = candidateBounds,
                horizontalCenter = horizontal,
                horizontalHalfSize = horizontalHalf
            };

            return true;
        }

        DestroyTemporary(instance);

        return false;
    }

    // =========================================================
    // SPACING
    // =========================================================

    private bool HasEnoughSeparation(
        WallPlacement wall,
        float newCenter,
        float newHalfSize)
    {
        foreach (ObjectPlacement existing in wall.objects)
        {
            float distance = Mathf.Abs(
                newCenter - existing.horizontalCenter
            );

            float requiredDistance =
                newHalfSize +
                existing.horizontalHalfSize +
                minimumSeparation;

            if (distance < requiredDistance)
                return false;
        }

        return true;
    }

    // =========================================================
    // FINALIZE PLACEMENT
    // =========================================================

    private bool FinalizePlacement(
        GameObject prefab,
        PlacementCandidate candidate)
    {
        if (candidate.instance == null)
            return false;

        Transform roomTransform = roomCollider.transform;

        GameObject instance = candidate.instance;

        instance.hideFlags = HideFlags.None;

        instance.transform.SetParent(
            generatedParent,
            true
        );

        instance.transform.rotation =
            Quaternion.LookRotation(
                GetInwardDirection(candidate.wall, roomTransform),
                roomTransform.up
            ) * Quaternion.Euler(rotationOffset);

        instance.transform.position =
            roomTransform.TransformPoint(
                candidate.rootLocalPosition
            );

        generatedObjects.Add(instance);

        WallPlacement wall =
            wallPlacements[(int)candidate.wall];

        wall.objectCount++;

        wall.objects.Add(new ObjectPlacement
        {
            horizontalCenter = candidate.horizontalCenter,
            horizontalHalfSize = candidate.horizontalHalfSize
        });

        return true;
    }

    // =========================================================
    // WALL DEFINITIONS
    // =========================================================

    private WallDefinition GetWallDefinition(
        WallType type,
        Bounds room)
    {
        WallDefinition wall = new WallDefinition();

        wall.type = type;

        switch (type)
        {
            case WallType.Left:
                wall.normalAxis = 0;
                wall.tangentAxis = 2;
                wall.plane = room.min.x;
                wall.inwardSign = 1f;
                break;

            case WallType.Right:
                wall.normalAxis = 0;
                wall.tangentAxis = 2;
                wall.plane = room.max.x;
                wall.inwardSign = -1f;
                break;

            case WallType.Back:
                wall.normalAxis = 2;
                wall.tangentAxis = 0;
                wall.plane = room.min.z;
                wall.inwardSign = 1f;
                break;

            case WallType.Front:
                wall.normalAxis = 2;
                wall.tangentAxis = 0;
                wall.plane = room.max.z;
                wall.inwardSign = -1f;
                break;
        }

        wall.tangentCenter =
            room.center[wall.tangentAxis];

        wall.tangentHalfSize =
            room.extents[wall.tangentAxis];

        return wall;
    }

    private Vector3 GetInwardDirection(
        WallType wall,
        Transform room)
    {
        switch (wall)
        {
            case WallType.Left:
                return room.right.normalized;

            case WallType.Right:
                return -room.right.normalized;

            case WallType.Back:
                return room.forward.normalized;

            case WallType.Front:
                return -room.forward.normalized;
        }

        return room.forward;
    }

    // =========================================================
    // BOUNDS
    // =========================================================

    private Bounds GetRoomLocalBounds()
    {
        return new Bounds(
            roomCollider.center,
            roomCollider.size
        );
    }

    private Bounds GetObjectLocalBounds(GameObject obj)
    {
        Renderer[] renderers =
            obj.GetComponentsInChildren<Renderer>(true);

        Collider[] colliders =
            obj.GetComponentsInChildren<Collider>(true);

        bool hasBounds = false;

        Bounds combined = new Bounds();

        foreach (Renderer renderer in renderers)
        {
            if (!renderer.enabled)
                continue;

            if (!hasBounds)
            {
                combined = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                combined.Encapsulate(renderer.bounds);
            }
        }

        // Fallback to colliders.
        if (!hasBounds)
        {
            foreach (Collider col in colliders)
            {
                if (!col.enabled)
                    continue;

                if (!hasBounds)
                {
                    combined = col.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(col.bounds);
                }
            }
        }

        if (!hasBounds)
        {
            return new Bounds(
                roomCollider.transform.InverseTransformPoint(
                    obj.transform.position
                ),
                Vector3.zero
            );
        }

        return ConvertWorldBoundsToLocal(
            combined,
            roomCollider.transform
        );
    }

    private Bounds ConvertWorldBoundsToLocal(
        Bounds worldBounds,
        Transform reference)
    {
        Vector3 min = worldBounds.min;
        Vector3 max = worldBounds.max;

        Vector3[] corners =
        {
            new Vector3(min.x, min.y, min.z),
            new Vector3(max.x, min.y, min.z),
            new Vector3(min.x, max.y, min.z),
            new Vector3(max.x, max.y, min.z),

            new Vector3(min.x, min.y, max.z),
            new Vector3(max.x, min.y, max.z),
            new Vector3(min.x, max.y, max.z),
            new Vector3(max.x, max.y, max.z)
        };

        Vector3 first =
            reference.InverseTransformPoint(corners[0]);

        Bounds localBounds =
            new Bounds(first, Vector3.zero);

        for (int i = 1; i < corners.Length; i++)
        {
            localBounds.Encapsulate(
                reference.InverseTransformPoint(corners[i])
            );
        }

        return localBounds;
    }

    private bool IsInsideRoom(
        Bounds obj,
        Bounds room)
    {
        return
            obj.min.x >= room.min.x - FIT_TOLERANCE &&
            obj.max.x <= room.max.x + FIT_TOLERANCE &&

            obj.min.y >= room.min.y - FIT_TOLERANCE &&
            obj.max.y <= room.max.y + FIT_TOLERANCE &&

            obj.min.z >= room.min.z - FIT_TOLERANCE &&
            obj.max.z <= room.max.z + FIT_TOLERANCE;
    }

    // =========================================================
    // CLEANUP
    // =========================================================

    [ContextMenu("Clear Generated Objects")]
    public void ClearGeneratedObjects()
    {
        foreach (GameObject obj in generatedObjects)
        {
            if (obj == null)
                continue;

            DestroyObject(obj);
        }

        generatedObjects.Clear();

        InitializeWalls();
    }

    private void DestroyTemporary(GameObject obj)
    {
        if (obj == null)
            return;

        obj.hideFlags = HideFlags.None;

        obj.SetActive(false);

        DestroyObject(obj);
    }

    private void DestroyObject(GameObject obj)
    {
        if (obj == null)
            return;

        if (Application.isPlaying)
            Destroy(obj);
        else
            DestroyImmediate(obj);
    }

    // =========================================================
    // RANDOMIZATION
    // =========================================================

    private void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int randomIndex = Random.Range(0, i + 1);

            T temp = list[i];

            list[i] = list[randomIndex];

            list[randomIndex] = temp;
        }
    }
}

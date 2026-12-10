
using System;
using System.Collections.Generic;
using UnityEngine;

public class RoomLoopManager : MonoBehaviour
{
    // =========================================================
    // ENUMERACIONES
    // =========================================================

    public enum RepeatPolicy
    {
        Allow,
        ReduceProbability,
        Avoid
    }

    private enum RoomWall
    {
        PositiveX,
        NegativeX,
        PositiveZ,
        NegativeZ
    }

    // =========================================================
    // DEFINICIONES DE PUZZLES
    // =========================================================

    [Serializable]
    public class PuzzleDefinition
    {
        public string puzzleID;
        public string displayName;
        public GameObject puzzlePrefab;

        [Min(0f)]
        public float weight = 1f;
    }

    [Serializable]
    public class PuzzlePoolOverride
    {
        public string puzzleID;

        [Min(0f)]
        public float weightMultiplier = 1f;
    }

    // =========================================================
    // CONFIGURACIÓN GLOBAL
    // =========================================================

    [Serializable]
    public class GlobalPuzzleSettings
    {
        [Header("Available Puzzles")]
        public List<PuzzleDefinition> availablePuzzles =
            new List<PuzzleDefinition>();

        [Header("Puzzle Amount")]
        [Min(0)]
        public int minPuzzles = 1;

        [Min(0)]
        public int maxPuzzles = 3;

        [Header("Dominant Puzzle")]
        public string dominantPuzzleID;

        [Min(0f)]
        public float dominantMultiplier = 2f;
    }

    // =========================================================
    // CONFIGURACIÓN INDIVIDUAL DE HABITACIONES
    // =========================================================

    [Serializable]
    public class RoomSettings
    {
        [Header("Puzzle Signal")]
        public PuzzleSignalReceiver signalReceiver;

        [Header("Room Information")]
        public string roomID;

        [Tooltip("Collider utilizado para detectar la entrada a la habitación.")]
        public Collider roomTrigger;

        [Header("Puzzle Settings")]
        public bool useCustomSettings;

        [Min(0)]
        public int minPuzzles = 1;

        [Min(0)]
        public int maxPuzzles = 3;

        public string dominantPuzzleID;

        [Min(0f)]
        public float dominantMultiplier = 2f;

        [Tooltip("Puzzles permitidos en esta habitación. Si está vacío, utiliza el catálogo global.")]
        public List<PuzzlePoolOverride> puzzlePoolOverride =
            new List<PuzzlePoolOverride>();

        [Header("Room Interior")]
        [Tooltip("BoxCollider que determina el espacio interior de la habitación.")]
        public BoxCollider roomBounds;

        [Header("Wall Generation")]
        [Tooltip("Margen respecto a las esquinas y extremos de las paredes.")]
        [Min(0f)]
        public float wallEdgeMargin = 0.5f;

        [Tooltip("Separación mínima respecto a la superficie de la pared.")]
        [Min(0f)]
        public float wallSurfaceOffset = 0.02f;

        [Tooltip("Distancia mínima entre los centros de los puzzles.")]
        [Min(0f)]
        public float minPuzzleSeparation = 1.5f;

        [Min(1)]
        public int placementAttempts = 20;

        [Header("Generated Objects")]
        public Transform generatedParent;

        [HideInInspector]
        public bool hasGenerated;

        [HideInInspector]
        public List<GameObject> generatedObjects =
            new List<GameObject>();
    }

    // =========================================================
    // CONFIGURACIÓN DEL SISTEMA
    // =========================================================

    [Header("Global Puzzle Configuration")]
    public GlobalPuzzleSettings globalSettings =
        new GlobalPuzzleSettings();

    [Header("Rooms")]
    public List<RoomSettings> rooms =
        new List<RoomSettings>();

    // =========================================================
    // CONFIGURACIÓN DE LOOPS
    // =========================================================

    [Header("Loop Configuration")]

    [Tooltip("Cantidad de repeticiones adicionales del recorrido inicial.")]
    [Min(0)]
    public int maxLoops = 2;

    [HideInInspector]
    public int currentLoop = 0;

    [Tooltip("Trigger que reinicia el recorrido.")]
    public Collider loopResetTrigger;

    [Tooltip("Reinicia el historial de puzzles entre vueltas.")]
    public bool resetHistoryBetweenLoops = true;

    [Tooltip("Habitaciones que serán reutilizadas durante los loops.")]
    public bool reusableRooms = true;

    [Tooltip("Punto de aparición al finalizar todos los loops.")]
    public Transform finalSpawnPoint;

    // =========================================================
    // HISTORIAL DE PUZZLES
    // =========================================================

    [Header("Puzzle History")]

    public RepeatPolicy repeatPolicy =
        RepeatPolicy.ReduceProbability;

    [Min(0)]
    public int historyRoomCount = 2;

    [Range(0f, 1f)]
    public float repetitionPenalty = 0.25f;

    private Queue<List<string>> puzzleHistory =
        new Queue<List<string>>();

    // =========================================================
    // JUGADOR
    // =========================================================

    [Header("Player")]

    public Transform player;

    private CharacterController playerController;
    private Rigidbody playerRigidbody;

    // =========================================================
    // ESTADO INTERNO
    // =========================================================

    private HashSet<Collider> activeTriggers =
        new HashSet<Collider>();

    private bool finished;
    private bool processingLoopReset;

    // =========================================================
    // INICIALIZACIÓN
    // =========================================================

    private void Awake()
    {
        if (player == null)
            player = transform;

        if (player != null)
        {
            playerController =
                player.GetComponent<CharacterController>();

            playerRigidbody =
                player.GetComponent<Rigidbody>();
        }

        ValidateConfiguration();
    }

    private void ValidateConfiguration()
    {
        if (globalSettings == null)
        {
            Debug.LogError("No existe GlobalPuzzleSettings.");
            return;
        }

        if (globalSettings.maxPuzzles <
            globalSettings.minPuzzles)
        {
            globalSettings.maxPuzzles =
                globalSettings.minPuzzles;
        }

        foreach (RoomSettings room in rooms)
        {
            if (room == null)
                continue;

            if (room.roomBounds == null)
            {
                Debug.LogWarning(
                    $"La habitación {room.roomID} no tiene Room Bounds."
                );
            }

            if (room.maxPuzzles < room.minPuzzles)
                room.maxPuzzles = room.minPuzzles;

            if (room.placementAttempts < 1)
                room.placementAttempts = 1;
        }
    }

    // =========================================================
    // DETECCIÓN DE HABITACIONES Y LOOPS
    // =========================================================

    private void OnTriggerEnter(Collider other)
    {
        if (finished)
            return;

        if (!activeTriggers.Add(other))
            return;

        if (other == loopResetTrigger)
        {
            ProcessLoopReset();
            return;
        }

        foreach (RoomSettings room in rooms)
        {
            if (room == null)
                continue;

            if (room.roomTrigger == other)
            {
                EnterRoom(room);
                break;
            }
        }
    }

    private void OnTriggerExit(Collider other)
    {
        activeTriggers.Remove(other);
    }

    private void EnterRoom(RoomSettings room)
    {
        if (room == null || room.hasGenerated)
            return;

        GenerateRoomPuzzles(room);
    }

    // =========================================================
    // GENERACIÓN DE PUZZLES
    // =========================================================

    private void GenerateRoomPuzzles(RoomSettings room)
    {
        if (room.roomBounds == null)
        {
            Debug.LogWarning(
                $"No se pueden generar puzzles: {room.roomID} no tiene BoxCollider."
            );

            return;
        }

        List<PuzzleDefinition> available =
            GetAvailablePuzzles(room);

        if (available.Count == 0)
        {
            Debug.LogWarning(
                $"No hay puzzles disponibles para {room.roomID}."
            );

            return;
        }

        int min = room.useCustomSettings
            ? room.minPuzzles
            : globalSettings.minPuzzles;

        int max = room.useCustomSettings
            ? room.maxPuzzles
            : globalSettings.maxPuzzles;

        max = Mathf.Max(min, max);

        int amount = UnityEngine.Random.Range(min, max + 1);

        List<PuzzleDefinition> selected =
            SelectPuzzles(room, available, amount);

        List<string> generatedIDs =
            new List<string>();

        foreach (PuzzleDefinition puzzle in selected)
        {
            if (puzzle == null || puzzle.puzzlePrefab == null)
                continue;

            bool success = GeneratePuzzleOnWall(
                room,
                puzzle.puzzlePrefab
            );

            if (success)
                generatedIDs.Add(puzzle.puzzleID);
        }

        if (room.signalReceiver != null)
        {
            room.signalReceiver.SetGeneratedActivators(
                room.generatedObjects
            );
        }
        room.hasGenerated = true;

        RegisterHistory(generatedIDs);
    }

    // =========================================================
    // SELECCIÓN DE PUZZLES DISPONIBLES
    // =========================================================

    private List<PuzzleDefinition> GetAvailablePuzzles(
        RoomSettings room)
    {
        List<PuzzleDefinition> result =
            new List<PuzzleDefinition>();

        if (globalSettings.availablePuzzles == null)
            return result;

        bool useOverride =
            room.useCustomSettings &&
            room.puzzlePoolOverride != null &&
            room.puzzlePoolOverride.Count > 0;

        foreach (PuzzleDefinition puzzle
                 in globalSettings.availablePuzzles)
        {
            if (puzzle == null ||
                puzzle.puzzlePrefab == null ||
                string.IsNullOrEmpty(puzzle.puzzleID))
            {
                continue;
            }

            if (useOverride)
            {
                bool allowed = false;

                foreach (PuzzlePoolOverride entry
                         in room.puzzlePoolOverride)
                {
                    if (entry != null &&
                        entry.puzzleID == puzzle.puzzleID)
                    {
                        allowed = true;
                        break;
                    }
                }

                if (!allowed)
                    continue;
            }

            result.Add(puzzle);
        }

        return result;
    }

    // =========================================================
    // SELECCIÓN PONDERADA
    // =========================================================

    private List<PuzzleDefinition> SelectPuzzles(
        RoomSettings room,
        List<PuzzleDefinition> available,
        int amount)
    {
        List<PuzzleDefinition> selected =
            new List<PuzzleDefinition>();

        HashSet<string> selectedIDs =
            new HashSet<string>();

        List<string> recentIDs = GetRecentPuzzleIDs();

        for (int i = 0; i < amount; i++)
        {
            List<PuzzleDefinition> candidates =
                new List<PuzzleDefinition>();

            foreach (PuzzleDefinition puzzle in available)
            {
                if (selectedIDs.Contains(puzzle.puzzleID))
                    continue;

                candidates.Add(puzzle);
            }

            if (candidates.Count == 0)
                break;

            if (repeatPolicy == RepeatPolicy.Avoid)
            {
                List<PuzzleDefinition> filtered =
                    new List<PuzzleDefinition>();

                foreach (PuzzleDefinition puzzle in candidates)
                {
                    if (!recentIDs.Contains(puzzle.puzzleID))
                        filtered.Add(puzzle);
                }

                // Si todos están excluidos, se permite repetir
                // para evitar que la generación se quede sin puzzles.
                if (filtered.Count > 0)
                    candidates = filtered;
            }

            PuzzleDefinition chosen =
                WeightedSelection(room, candidates, recentIDs);

            if (chosen == null)
                break;

            selected.Add(chosen);
            selectedIDs.Add(chosen.puzzleID);
        }

        return selected;
    }

    private PuzzleDefinition WeightedSelection(
        RoomSettings room,
        List<PuzzleDefinition> candidates,
        List<string> recentIDs)
    {
        if (candidates.Count == 0)
            return null;

        float totalWeight = 0f;

        List<float> weights = new List<float>();

        string dominantID = room.useCustomSettings
            ? room.dominantPuzzleID
            : globalSettings.dominantPuzzleID;

        float dominantMultiplier = room.useCustomSettings
            ? room.dominantMultiplier
            : globalSettings.dominantMultiplier;

        foreach (PuzzleDefinition puzzle in candidates)
        {
            float weight = Mathf.Max(0f, puzzle.weight);

            // Multiplicador del puzzle predominante.
            if (!string.IsNullOrEmpty(dominantID) &&
                puzzle.puzzleID == dominantID)
            {
                weight *= dominantMultiplier;
            }

            // Multiplicador individual de la habitación.
            if (room.useCustomSettings)
            {
                foreach (PuzzlePoolOverride entry
                         in room.puzzlePoolOverride)
                {
                    if (entry != null &&
                        entry.puzzleID == puzzle.puzzleID)
                    {
                        weight *= entry.weightMultiplier;
                        break;
                    }
                }
            }

            // Penalización de repetición.
            if (repeatPolicy == RepeatPolicy.ReduceProbability &&
                recentIDs.Contains(puzzle.puzzleID))
            {
                weight *= repetitionPenalty;
            }

            weight = Mathf.Max(0f, weight);

            weights.Add(weight);
            totalWeight += weight;
        }

        if (totalWeight <= 0f)
        {
            return candidates[
                UnityEngine.Random.Range(0, candidates.Count)
            ];
        }

        float randomValue =
            UnityEngine.Random.Range(0f, totalWeight);

        for (int i = 0; i < candidates.Count; i++)
        {
            randomValue -= weights[i];

            if (randomValue <= 0f)
                return candidates[i];
        }

        return candidates[candidates.Count - 1];
    }

    // =========================================================
    // HISTORIAL
    // =========================================================

    private List<string> GetRecentPuzzleIDs()
    {
        List<string> result = new List<string>();

        if (historyRoomCount <= 0)
            return result;

        foreach (List<string> roomHistory in puzzleHistory)
        {
            result.AddRange(roomHistory);
        }

        return result;
    }

    private void RegisterHistory(List<string> puzzleIDs)
    {
        if (historyRoomCount <= 0)
            return;

        puzzleHistory.Enqueue(
            new List<string>(puzzleIDs)
        );

        while (puzzleHistory.Count > historyRoomCount)
        {
            puzzleHistory.Dequeue();
        }
    }

    // =========================================================
    // GENERACIÓN SOBRE PAREDES
    // =========================================================

    private bool GeneratePuzzleOnWall(
        RoomSettings room,
        GameObject prefab)
    {
        if (room == null ||
            prefab == null ||
            room.roomBounds == null)
        {
            return false;
        }

        BoxCollider bounds = room.roomBounds;

        Vector3 center = bounds.center;
        Vector3 halfSize = bounds.size * 0.5f;

        float marginX = Mathf.Clamp(
            room.wallEdgeMargin,
            0f,
            Mathf.Max(0f, halfSize.x - 0.01f)
        );

        float marginY = Mathf.Clamp(
            room.wallEdgeMargin,
            0f,
            Mathf.Max(0f, halfSize.y - 0.01f)
        );

        float marginZ = Mathf.Clamp(
            room.wallEdgeMargin,
            0f,
            Mathf.Max(0f, halfSize.z - 0.01f)
        );

        for (int attempt = 0;
             attempt < room.placementAttempts;
             attempt++)
        {
            RoomWall wall = (RoomWall)
                UnityEngine.Random.Range(0, 4);

            Vector3 localPosition;
            Vector3 localNormal;

            switch (wall)
            {
                // Pared derecha.
                case RoomWall.PositiveX:

                    localPosition = new Vector3(
                        center.x + halfSize.x,
                        RandomRangeSafe(
                            center.y - halfSize.y + marginY,
                            center.y + halfSize.y - marginY
                        ),
                        RandomRangeSafe(
                            center.z - halfSize.z + marginZ,
                            center.z + halfSize.z - marginZ
                        )
                    );

                    localNormal = Vector3.left;
                    break;

                // Pared izquierda.
                case RoomWall.NegativeX:

                    localPosition = new Vector3(
                        center.x - halfSize.x,
                        RandomRangeSafe(
                            center.y - halfSize.y + marginY,
                            center.y + halfSize.y - marginY
                        ),
                        RandomRangeSafe(
                            center.z - halfSize.z + marginZ,
                            center.z + halfSize.z - marginZ
                        )
                    );

                    localNormal = Vector3.right;
                    break;

                // Pared frontal.
                case RoomWall.PositiveZ:

                    localPosition = new Vector3(
                        RandomRangeSafe(
                            center.x - halfSize.x + marginX,
                            center.x + halfSize.x - marginX
                        ),
                        RandomRangeSafe(
                            center.y - halfSize.y + marginY,
                            center.y + halfSize.y - marginY
                        ),
                        center.z + halfSize.z
                    );

                    localNormal = Vector3.back;
                    break;

                // Pared posterior.
                default:

                    localPosition = new Vector3(
                        RandomRangeSafe(
                            center.x - halfSize.x + marginX,
                            center.x + halfSize.x - marginX
                        ),
                        RandomRangeSafe(
                            center.y - halfSize.y + marginY,
                            center.y + halfSize.y - marginY
                        ),
                        center.z - halfSize.z
                    );

                    localNormal = Vector3.forward;
                    break;
            }

            // Posición y dirección en coordenadas mundiales.
            Vector3 wallPosition =
                bounds.transform.TransformPoint(localPosition);

            Vector3 inwardDirection =
                bounds.transform.TransformDirection(
                    localNormal
                ).normalized;

            // El eje frontal local +Z del prefab mirará
            // hacia el interior de la habitación.
            Quaternion rotation = Quaternion.LookRotation(
                inwardDirection,
                bounds.transform.up
            );

            Transform parent = room.generatedParent != null
                ? room.generatedParent
                : bounds.transform;

            GameObject instance = Instantiate(
                prefab,
                wallPosition,
                rotation,
                parent
            );

            // Calcular cuánto debe introducirse el objeto
            // en la habitación para que su collider toque
            // la superficie de la pared.
            float inwardOffset = GetWallInwardOffset(
                instance,
                inwardDirection,
                room.wallSurfaceOffset
            );

            instance.transform.position +=
                inwardDirection * inwardOffset;

            // Comprobar separación.
            if (IsPositionAvailable(
                room,
                instance.transform.position))
            {
                room.generatedObjects.Add(instance);
                return true;
            }

            Destroy(instance);
        }

        Debug.LogWarning(
            $"No se encontró una posición válida para {prefab.name} en {room.roomID}."
        );

        return false;
    }

    private float RandomRangeSafe(float min, float max)
    {
        if (max < min)
            return (min + max) * 0.5f;

        if (Mathf.Approximately(min, max))
            return min;

        return UnityEngine.Random.Range(min, max);
    }

    // =========================================================
    // AJUSTE CONTRA LA SUPERFICIE DE LA PARED
    // =========================================================

    private float GetWallInwardOffset(
        GameObject instance,
        Vector3 inwardDirection,
        float surfaceOffset)
    {
        Collider[] colliders =
            instance.GetComponentsInChildren<Collider>();

        float minimumProjection = float.PositiveInfinity;

        bool hasCollider = false;

        foreach (Collider col in colliders)
        {
            if (col == null || col.isTrigger)
                continue;

            Bounds b = col.bounds;

            // Revisar las ocho esquinas del volumen mundial.
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3(
                    (i & 1) == 0 ? b.min.x : b.max.x,
                    (i & 2) == 0 ? b.min.y : b.max.y,
                    (i & 4) == 0 ? b.min.z : b.max.z
                );

                float projection = Vector3.Dot(
                    corner - instance.transform.position,
                    inwardDirection
                );

                minimumProjection = Mathf.Min(
                    minimumProjection,
                    projection
                );

                hasCollider = true;
            }
        }

        if (!hasCollider)
            return surfaceOffset;

        return -minimumProjection + surfaceOffset;
    }

    // =========================================================
    // SEPARACIÓN ENTRE PUZZLES
    // =========================================================

    private bool IsPositionAvailable(
        RoomSettings room,
        Vector3 position)
    {
        foreach (GameObject generated in room.generatedObjects)
        {
            if (generated == null)
                continue;

            float distance = Vector3.Distance(
                generated.transform.position,
                position
            );

            if (distance < room.minPuzzleSeparation)
                return false;
        }

        return true;
    }

    // =========================================================
    // LIMPIEZA DE HABITACIONES
    // =========================================================

    private void CleanupAllRooms()
    {
        foreach (RoomSettings room in rooms)
        {
            if (room == null)
                continue;

            foreach (GameObject generated in room.generatedObjects)
            {
                if (generated != null)
                    Destroy(generated);
            }

            room.generatedObjects.Clear();
            room.hasGenerated = false;
        }
    }

    // =========================================================
    // REINICIO DE LOOPS
    // =========================================================

    private void ProcessLoopReset()
    {
        if (processingLoopReset || finished)
            return;

        processingLoopReset = true;

        if (currentLoop < maxLoops)
        {
            currentLoop++;

            if (reusableRooms)
            {
                CleanupAllRooms();
            }

            if (resetHistoryBetweenLoops)
            {
                puzzleHistory.Clear();
            }

            Debug.Log(
                $"Loop {currentLoop} de {maxLoops}. Reiniciando habitaciones."
            );
        }
        else
        {
            finished = true;

            Debug.Log(
                "Todos los loops han terminado."
            );

            CleanupAllRooms();
            TeleportToFinalRoom();
        }

        processingLoopReset = false;
    }

    // =========================================================
    // TELETRANSPORTE FINAL
    // =========================================================

    private void TeleportToFinalRoom()
    {
        if (player == null || finalSpawnPoint == null)
        {
            Debug.LogWarning(
                "Falta el jugador o el Final Spawn Point."
            );

            return;
        }

        bool controllerWasEnabled =
            playerController != null &&
            playerController.enabled;

        if (playerController != null)
            playerController.enabled = false;

        if (playerRigidbody != null)
        {
            playerRigidbody.linearVelocity = Vector3.zero;
            playerRigidbody.angularVelocity = Vector3.zero;

            playerRigidbody.position =
                finalSpawnPoint.position;

            playerRigidbody.rotation =
                finalSpawnPoint.rotation;
        }

        player.position = finalSpawnPoint.position;
        player.rotation = finalSpawnPoint.rotation;

        Physics.SyncTransforms();

        if (playerController != null && controllerWasEnabled)
            playerController.enabled = true;
    }

    // =========================================================
    // INFORMACIÓN PÚBLICA
    // =========================================================

    public int GetCurrentLoop()
    {
        return currentLoop;
    }

    public bool HasFinished()
    {
        return finished;
    }

    public void RegisterGeneratedObject(
        string roomID,
        GameObject generatedObject)
    {
        if (generatedObject == null)
            return;

        foreach (RoomSettings room in rooms)
        {
            if (room != null && room.roomID == roomID)
            {
                if (!room.generatedObjects.Contains(generatedObject))
                    room.generatedObjects.Add(generatedObject);

                return;
            }
        }
    }
}

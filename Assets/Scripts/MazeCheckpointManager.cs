using System.Collections.Generic;
using UnityEngine;

public class MazeCheckpointManager : MonoBehaviour
{
    [Header("References")]
    public Transform mazeCenter;
    public CrawlerAgent crawlerAgent;
    public GameObject checkpointPrefab;

    [Header("Maze Settings")]
    public Vector2 mazeSize = new Vector2(50f, 50f);
    public int gridSize = 5;

    [Header("Detection")]
    public LayerMask wallLayers;
    public float detectionHeight = 0.5f;
    public float detectionRadius = 0.2f;

    [Header("Checkpoint Settings")]
    public float checkpointHeight = 0.5f;
    public float checkpointRadius = 1.25f;
    public float checkpointReward = 0f;

    public int checkpointsPerEpisode = 0;

    [Header("Checkpoint Energy")]
    public float checkpointEnergyGain = 30f;
    public bool restoreFullEnergy = true;

    private bool[,] passages;
    private float cellWidth;
    private float cellDepth;

    private readonly List<MazeCheckpoint> checkpoints =
        new List<MazeCheckpoint>();

    private bool initialized;

    private void Awake()
    {
        GenerateCheckpoints();
    }

    private void GenerateCheckpoints()
    {
        if (initialized)
            return;

        if (mazeCenter == null || checkpointPrefab == null)
        {
            Debug.LogError(
                "CheckpointManager: Brakuje referencji!"
            );
            return;
        }

        cellWidth = mazeSize.x / gridSize;
        cellDepth = mazeSize.y / gridSize;

        // Graf przejœæ miêdzy polami.
        passages = new bool[gridSize * gridSize, gridSize * gridSize];

        // Przejœcia w kierunku X.
        for (int x = 0; x < gridSize - 1; x++)
        {
            for (int z = 0; z < gridSize; z++)
            {
                Vector3 position = GetBoundaryPosition(
                    x, z, x + 1, z, cellWidth, cellDepth
                );

                CheckAndCreateCheckpoint(position, x, z, x + 1, z);
            }
        }

        // Przejœcia w kierunku Z.
        for (int x = 0; x < gridSize; x++)
        {
            for (int z = 0; z < gridSize - 1; z++)
            {
                Vector3 position = GetBoundaryPosition(
                    x, z, x, z + 1, cellWidth, cellDepth
                );

                CheckAndCreateCheckpoint(position, x, z, x, z + 1);
            }
        }

        initialized = true;

        Debug.Log(
            "Wykryto przejœcia. Utworzono checkpointy: "
            + checkpoints.Count
        );
    }

    private Vector3 GetBoundaryPosition(
        int ax, int az,
        int bx, int bz,
        float cellWidth,
        float cellDepth)
    {
        float localX =
            ((ax + bx) * 0.5f - (gridSize - 1) * 0.5f)
            * cellWidth;

        float localZ =
            ((az + bz) * 0.5f - (gridSize - 1) * 0.5f)
            * cellDepth;

        return mazeCenter.position
            + mazeCenter.right * localX
            + mazeCenter.forward * localZ;
    }

    private void CheckAndCreateCheckpoint(
    Vector3 position,
    int ax, int az,
    int bx, int bz)
    {
        Vector3 detectionPosition =
            position + Vector3.up * detectionHeight;

        bool wallDetected = Physics.CheckSphere(
            detectionPosition,
            detectionRadius,
            wallLayers,
            QueryTriggerInteraction.Ignore
        );

        if (wallDetected)
            return;

        // Zapisujemy po³¹czenie w grafie.
        int cellA = ax * gridSize + az;
        int cellB = bx * gridSize + bz;

        passages[cellA, cellB] = true;
        passages[cellB, cellA] = true;

        // Tworzenie checkpointu.
        Vector3 checkpointPosition =
            position + Vector3.up * checkpointHeight;

        GameObject obj = Instantiate(
            checkpointPrefab,
            checkpointPosition,
            Quaternion.identity,
            transform
        );

        SphereCollider sphere =
            obj.GetComponent<SphereCollider>();

        if (sphere == null)
            sphere = obj.AddComponent<SphereCollider>();

        sphere.isTrigger = true;
        sphere.radius = checkpointRadius;

        MazeCheckpoint checkpoint =
            obj.GetComponent<MazeCheckpoint>();

        if (checkpoint == null)
            checkpoint = obj.AddComponent<MazeCheckpoint>();

        checkpoint.Initialize(this);
        checkpoint.ResetCheckpoint(false);

        checkpoints.Add(checkpoint);
    }

    public void ResetCheckpoints()
    {
        if (!initialized)
            GenerateCheckpoints();

        if (!initialized)
            return;

        foreach (MazeCheckpoint checkpoint in checkpoints)
            checkpoint.ResetCheckpoint(false);

        List<MazeCheckpoint> shuffled =
            new List<MazeCheckpoint>(checkpoints);

        // Losowanie kolejnoœci.
        for (int i = 0; i < shuffled.Count; i++)
        {
            int randomIndex = Random.Range(i, shuffled.Count);

            MazeCheckpoint temp = shuffled[i];
            shuffled[i] = shuffled[randomIndex];
            shuffled[randomIndex] = temp;
        }

        int amount = checkpointsPerEpisode <= 0
            ? checkpoints.Count
            : Mathf.Min(
                checkpointsPerEpisode,
                checkpoints.Count
            );

        for (int i = 0; i < amount; i++)
            shuffled[i].ResetCheckpoint(true);
    }

    public void TryCollectCheckpoint(
        MazeCheckpoint checkpoint,
        CrawlerAgent agent)
    {
        if (agent != crawlerAgent || checkpoint == null)
            return;

        checkpoint.gameObject.SetActive(false);

        if (restoreFullEnergy)
        {
            agent.currentEnergy = agent.maxEnergy;
        }
        else
        {
            agent.currentEnergy = Mathf.Min(
                agent.maxEnergy,
                agent.currentEnergy + checkpointEnergyGain
            );
        }
    }

    // Zamienia pozycjê œwiata na indeks pola labiryntu.
    private Vector2Int GetCell(Vector3 worldPosition)
    {
        Vector3 offset = worldPosition - mazeCenter.position;

        float localX = Vector3.Dot(offset, mazeCenter.right);
        float localZ = Vector3.Dot(offset, mazeCenter.forward);

        int x = Mathf.FloorToInt(
            (localX + mazeSize.x / 2f) / cellWidth
        );

        int z = Mathf.FloorToInt(
            (localZ + mazeSize.y / 2f) / cellDepth
        );

        x = Mathf.Clamp(x, 0, gridSize - 1);
        z = Mathf.Clamp(z, 0, gridSize - 1);

        return new Vector2Int(x, z);
    }

    // Zwraca œrodek wskazanego pola.
    private Vector3 GetCellCenter(int x, int z)
    {
        float localX =
            (x + 0.5f) * cellWidth - mazeSize.x / 2f;

        float localZ =
            (z + 0.5f) * cellDepth - mazeSize.y / 2f;

        return mazeCenter.position
            + mazeCenter.right * localX
            + mazeCenter.forward * localZ;
    }

    // BFS – minimalna liczba przejœæ miêdzy dwoma polami.
    // BFS – zwraca kolejnoœæ pól na najkrótszej drodze.
    private List<Vector2Int> GetBfsPath(
        Vector2Int start,
        Vector2Int goal)
    {
        int startIndex = start.x * gridSize + start.y;
        int goalIndex = goal.x * gridSize + goal.y;

        int totalCells = gridSize * gridSize;

        int[] parent = new int[totalCells];

        for (int i = 0; i < totalCells; i++)
            parent[i] = -1;

        bool[] visited = new bool[totalCells];

        Queue<int> queue = new Queue<int>();

        queue.Enqueue(startIndex);
        visited[startIndex] = true;

        while (queue.Count > 0)
        {
            int current = queue.Dequeue();

            if (current == goalIndex)
                break;

            for (int next = 0; next < totalCells; next++)
            {
                if (!passages[current, next] || visited[next])
                    continue;

                visited[next] = true;
                parent[next] = current;

                queue.Enqueue(next);
            }
        }

        if (!visited[goalIndex])
            return null;

        List<Vector2Int> path = new List<Vector2Int>();

        int node = goalIndex;

        while (node != -1)
        {
            path.Add(new Vector2Int(
                node / gridSize,
                node % gridSize
            ));

            if (node == startIndex)
                break;

            node = parent[node];
        }

        path.Reverse();

        return path;
    }

    private float HorizontalDistance(Vector3 a, Vector3 b)
    {
        return Vector3.ProjectOnPlane(
            b - a,
            Vector3.up
        ).magnitude;
    }

    // Odleg³oœæ wzd³u¿ najkrótszej œcie¿ki przez przejœcia.
    public float GetMazeDistance(
        Vector3 robotPosition,
        Vector3 targetPosition)
    {
        if (!initialized || passages == null)
            return float.PositiveInfinity;

        Vector2Int robotCell = GetCell(robotPosition);
        Vector2Int targetCell = GetCell(targetPosition);

        if (robotCell == targetCell)
            return HorizontalDistance(robotPosition, targetPosition);

        List<Vector2Int> path = GetBfsPath(
            robotCell,
            targetCell
        );

        if (path == null || path.Count < 2)
            return float.PositiveInfinity;

        List<Vector3> portals = new List<Vector3>();

        // Wyznaczamy œrodki wszystkich przejœæ na trasie.
        for (int i = 0; i < path.Count - 1; i++)
        {
            Vector2Int a = path[i];
            Vector2Int b = path[i + 1];

            Vector3 portal = GetBoundaryPosition(
                a.x, a.y,
                b.x, b.y,
                cellWidth, cellDepth
            );

            portals.Add(portal);
        }

        float distance = 0f;

        // Robot -> pierwsze przejœcie.
        distance += HorizontalDistance(
            robotPosition,
            portals[0]
        );

        // Odleg³oœci miêdzy kolejnymi przejœciami.
        for (int i = 0; i < portals.Count - 1; i++)
        {
            distance += HorizontalDistance(
                portals[i],
                portals[i + 1]
            );
        }

        // Ostatnie przejœcie -> cel.
        distance += HorizontalDistance(
            portals[portals.Count - 1],
            targetPosition
        );

        return distance;
    }

    private void OnDrawGizmosSelected()
    {
        if (mazeCenter == null)
            return;

        Gizmos.color = Color.yellow;

        float cellWidth = mazeSize.x / gridSize;
        float cellDepth = mazeSize.y / gridSize;

        for (int x = 0; x < gridSize - 1; x++)
        {
            for (int z = 0; z < gridSize; z++)
            {
                Vector3 position = GetBoundaryPosition(
                    x, z, x + 1, z, cellWidth, cellDepth
                );

                Gizmos.DrawWireSphere(
                    position + Vector3.up * detectionHeight,
                    detectionRadius
                );
            }
        }

        for (int x = 0; x < gridSize; x++)
        {
            for (int z = 0; z < gridSize - 1; z++)
            {
                Vector3 position = GetBoundaryPosition(
                    x, z, x, z + 1, cellWidth, cellDepth
                );

                Gizmos.DrawWireSphere(
                    position + Vector3.up * detectionHeight,
                    detectionRadius
                );
            }
        }
    }
}
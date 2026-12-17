
using System.Collections.Generic;
using UnityEngine;

public class AStarPathfinding : MonoBehaviour
{
    [Header("Maze Settings")]
    public Transform mazeCenter;

    public int gridWidth = 5;
    public int gridHeight = 5;
    public float cellSize = 10f;

    [Header("Obstacle Detection")]
    public LayerMask obstacleLayers;

    [Tooltip("Po³owa szerokoœci obszaru sprawdzania wewn¹trz pola.")]
    public float checkBoxSize = 3.5f;

    [Tooltip("Po³owa wysokoœci obszaru sprawdzania.")]
    public float checkBoxHalfHeight = 2f;

    [Tooltip("Wysokoœæ sprawdzania wzglêdem mazeCenter.up.")]
    public float obstacleCheckHeight = 1.5f;

    [Header("Transition Detection")]
    [Tooltip("Po³owa gruboœci sprawdzania œciany na granicy pól.")]
    public float wallCheckHalfThickness = 0.75f;

    [Tooltip("Po³owa szerokoœci sprawdzanego przejœcia.")]
    public float passageCheckHalfWidth = 3.5f;

    [Header("Waypoint")]
    public float waypointHeight = 0.5f;

    [Header("Debug")]
    public bool showGrid = true;
    public bool showPath = true;
    public bool showTransitions = true;

    private Node[,] grid;
    private List<Vector3> currentPath = new List<Vector3>();

    private class Node
    {
        public int x;
        public int z;

        public Vector3 worldPosition;
        public bool walkable;

        public int gCost;
        public int hCost;

        public int fCost => gCost + hCost;

        public Node parent;

        public Node(int x, int z, Vector3 position, bool walkable)
        {
            this.x = x;
            this.z = z;
            this.worldPosition = position;
            this.walkable = walkable;

            gCost = int.MaxValue;
            hCost = 0;
            parent = null;
        }
    }

    private void Start()
    {
        if (mazeCenter == null)
        {
            Debug.LogError("AStar: Maze Center nie jest przypisany!");
            return;
        }

        BuildGrid();
    }

    // =========================================
    // GRID
    // =========================================

    public void BuildGrid()
    {
        if (mazeCenter == null)
            return;

        grid = new Node[gridWidth, gridHeight];

        Vector3 halfExtents = new Vector3(
            checkBoxSize,
            checkBoxHalfHeight,
            checkBoxSize
        );

        for (int x = 0; x < gridWidth; x++)
        {
            for (int z = 0; z < gridHeight; z++)
            {
                Vector3 position = GetCellCenter(x, z);

                Vector3 checkCenter =
                    position +
                    mazeCenter.up *
                    (obstacleCheckHeight - waypointHeight);

                bool blocked = Physics.CheckBox(
                    checkCenter,
                    halfExtents,
                    mazeCenter.rotation,
                    obstacleLayers,
                    QueryTriggerInteraction.Ignore
                );

                grid[x, z] = new Node(
                    x,
                    z,
                    position,
                    !blocked
                );
            }
        }

        Debug.Log("AStar: Siatka zosta³a utworzona.");
    }

    private Vector3 GetCellCenter(int x, int z)
    {
        float offsetX =
            (x - (gridWidth - 1) / 2f) * cellSize;

        float offsetZ =
            (z - (gridHeight - 1) / 2f) * cellSize;

        Vector3 position =
            mazeCenter.position +
            mazeCenter.right * offsetX +
            mazeCenter.forward * offsetZ;

        position += mazeCenter.up * waypointHeight;

        return position;
    }

    private bool WorldToCell(
        Vector3 worldPosition,
        out int x,
        out int z)
    {
        Vector3 relative =
            worldPosition - mazeCenter.position;

        float localX =
            Vector3.Dot(relative, mazeCenter.right);

        float localZ =
            Vector3.Dot(relative, mazeCenter.forward);

        x = Mathf.RoundToInt(
            localX / cellSize +
            (gridWidth - 1) / 2f
        );

        z = Mathf.RoundToInt(
            localZ / cellSize +
            (gridHeight - 1) / 2f
        );

        return x >= 0 && x < gridWidth &&
               z >= 0 && z < gridHeight;
    }

    // =========================================
    // TRANSITION DETECTION
    // =========================================

    private bool IsTransitionBlocked(Node a, Node b)
    {
        Vector3 midpoint =
            (a.worldPosition + b.worldPosition) * 0.5f;

        Vector3 checkCenter =
            midpoint +
            mazeCenter.up *
            (obstacleCheckHeight - waypointHeight);

        float halfX;
        float halfZ;

        // Ruch w osi X: œciana znajduje siê
        // na granicy X, a szerokoœæ przejœcia jest w osi Z.
        if (a.x != b.x)
        {
            halfX = wallCheckHalfThickness;
            halfZ = passageCheckHalfWidth;
        }
        // Ruch w osi Z.
        else
        {
            halfX = passageCheckHalfWidth;
            halfZ = wallCheckHalfThickness;
        }

        Vector3 halfExtents = new Vector3(
            halfX,
            checkBoxHalfHeight,
            halfZ
        );

        return Physics.CheckBox(
            checkCenter,
            halfExtents,
            mazeCenter.rotation,
            obstacleLayers,
            QueryTriggerInteraction.Ignore
        );
    }

    // =========================================
    // PATHFINDING
    // =========================================

    public List<Vector3> FindPath(
        Vector3 startPosition,
        Vector3 targetPosition)
    {
        BuildGrid();

        currentPath.Clear();

        if (grid == null)
            return currentPath;

        if (!WorldToCell(startPosition, out int startX, out int startZ))
        {
            Debug.LogWarning("AStar: Start poza siatk¹!");
            return currentPath;
        }

        if (!WorldToCell(targetPosition, out int targetX, out int targetZ))
        {
            Debug.LogWarning("AStar: Cel poza siatk¹!");
            return currentPath;
        }

        Node startNode = grid[startX, startZ];
        Node targetNode = grid[targetX, targetZ];

        if (!startNode.walkable || !targetNode.walkable)
        {
            Debug.LogWarning(
                "AStar: Start lub cel znajduje siê na zablokowanym polu!"
            );

            return currentPath;
        }

        List<Node> openSet = new List<Node>();
        HashSet<Node> closedSet = new HashSet<Node>();

        startNode.gCost = 0;
        startNode.hCost = GetDistance(startNode, targetNode);

        openSet.Add(startNode);

        while (openSet.Count > 0)
        {
            Node currentNode = openSet[0];

            for (int i = 1; i < openSet.Count; i++)
            {
                if (openSet[i].fCost < currentNode.fCost ||
                    (openSet[i].fCost == currentNode.fCost &&
                     openSet[i].hCost < currentNode.hCost))
                {
                    currentNode = openSet[i];
                }
            }

            openSet.Remove(currentNode);
            closedSet.Add(currentNode);

            if (currentNode == targetNode)
            {
                RetracePath(startNode, targetNode, startPosition);

                Debug.Log(
                    "AStar: Znaleziono trasê. Liczba punktów: " +
                    currentPath.Count
                );

                return currentPath;
            }

            foreach (Node neighbour in GetNeighbours(currentNode))
            {
                if (!neighbour.walkable ||
                    closedSet.Contains(neighbour))
                    continue;

                // Najwa¿niejsza zmiana:
                // sprawdzamy rzeczywist¹ œcianê pomiêdzy polami.
                if (IsTransitionBlocked(currentNode, neighbour))
                    continue;

                int newCost =
                    currentNode.gCost +
                    GetDistance(currentNode, neighbour);

                if (newCost < neighbour.gCost)
                {
                    neighbour.gCost = newCost;
                    neighbour.hCost =
                        GetDistance(neighbour, targetNode);

                    neighbour.parent = currentNode;

                    if (!openSet.Contains(neighbour))
                        openSet.Add(neighbour);
                }
            }
        }

        Debug.LogWarning("AStar: Nie znaleziono trasy!");

        return currentPath;
    }

    // =========================================
    // NEIGHBOURS
    // =========================================

    private List<Node> GetNeighbours(Node node)
    {
        List<Node> neighbours = new List<Node>();

        int[,] directions =
        {
            { 0, 1 },
            { 0, -1 },
            { 1, 0 },
            { -1, 0 }
        };

        for (int i = 0; i < directions.GetLength(0); i++)
        {
            int x = node.x + directions[i, 0];
            int z = node.z + directions[i, 1];

            if (x >= 0 && x < gridWidth &&
                z >= 0 && z < gridHeight)
            {
                neighbours.Add(grid[x, z]);
            }
        }

        return neighbours;
    }

    private int GetDistance(Node a, Node b)
    {
        return (
            Mathf.Abs(a.x - b.x) +
            Mathf.Abs(a.z - b.z)
        ) * 10;
    }

    // =========================================
    // PATH RETRACING
    // =========================================

    private void RetracePath(
    Node startNode,
    Node endNode,
    Vector3 exactStartPosition)
    {
        List<Vector3> path = new List<Vector3>();

        Node current = endNode;

        while (current != startNode)
        {
            path.Add(current.worldPosition);
            current = current.parent;

            if (current == null)
            {
                Debug.LogError("AStar: B³¹d odtwarzania trasy!");
                currentPath.Clear();
                return;
            }
        }

        // Dok³adna pozycja robota zamiast œrodka komórki startowej.
        path.Add(exactStartPosition);

        path.Reverse();

        currentPath = path;
    }

    // =========================================
    // GIZMOS
    // =========================================

    private void OnDrawGizmos()
    {
        if (!showGrid || mazeCenter == null)
            return;

        if (grid != null)
        {
            for (int x = 0; x < gridWidth; x++)
            {
                for (int z = 0; z < gridHeight; z++)
                {
                    Node node = grid[x, z];

                    if (node == null)
                        continue;

                    Gizmos.color = node.walkable
                        ? Color.green
                        : Color.red;

                    Gizmos.DrawWireCube(
                        node.worldPosition,
                        new Vector3(cellSize, 0.1f, cellSize)
                    );

                    if (showTransitions && node.walkable)
                    {
                        foreach (Node neighbour in GetNeighbours(node))
                        {
                            if (node.x > neighbour.x ||
                                node.z > neighbour.z)
                                continue;

                            bool blocked =
                                IsTransitionBlocked(node, neighbour);

                            Vector3 midpoint =
                                (node.worldPosition +
                                 neighbour.worldPosition) * 0.5f;

                            Gizmos.color = blocked
                                ? Color.red
                                : Color.green;

                            Gizmos.DrawSphere(midpoint, 0.25f);
                        }
                    }
                }
            }
        }

        if (showPath &&
            currentPath != null &&
            currentPath.Count > 0)
        {
            Gizmos.color = Color.cyan;

            for (int i = 0; i < currentPath.Count; i++)
            {
                Gizmos.DrawSphere(currentPath[i], 0.6f);

                if (i < currentPath.Count - 1)
                {
                    Gizmos.DrawLine(
                        currentPath[i],
                        currentPath[i + 1]
                    );
                }
            }
        }
    }
}
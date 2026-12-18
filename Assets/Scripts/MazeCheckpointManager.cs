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
    public float checkpointRadius = 1.5f;
    public float checkpointReward = 0.001f;

    public int checkpointsPerEpisode = 0;

    [Header("Checkpoint Energy")]
    public float checkpointEnergyGain = 15f;
    public bool restoreFullEnergy = false;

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

        float cellWidth = mazeSize.x / gridSize;
        float cellDepth = mazeSize.y / gridSize;

        // Sprawdzamy granice w kierunku X.
        for (int x = 0; x < gridSize - 1; x++)
        {
            for (int z = 0; z < gridSize; z++)
            {
                Vector3 position = GetBoundaryPosition(
                    x, z, x + 1, z, cellWidth, cellDepth
                );

                CheckAndCreateCheckpoint(position);
            }
        }

        // Sprawdzamy granice w kierunku Z.
        for (int x = 0; x < gridSize; x++)
        {
            for (int z = 0; z < gridSize - 1; z++)
            {
                Vector3 position = GetBoundaryPosition(
                    x, z, x, z + 1, cellWidth, cellDepth
                );

                CheckAndCreateCheckpoint(position);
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

    private void CheckAndCreateCheckpoint(Vector3 position)
    {
        Vector3 detectionPosition =
            position + Vector3.up * detectionHeight;

        bool wallDetected = Physics.CheckSphere(
            detectionPosition,
            detectionRadius,
            wallLayers,
            QueryTriggerInteraction.Ignore
        );

        // Jest œciana - pomijamy to miejsce.
        if (wallDetected)
            return;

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
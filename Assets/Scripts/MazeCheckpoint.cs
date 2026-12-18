using UnityEngine;

public class MazeCheckpoint : MonoBehaviour
{
    private MazeCheckpointManager manager;
    private bool collected;

    [Header("Detection")]
    public LayerMask bodyLayer;

    public void Initialize(MazeCheckpointManager checkpointManager)
    {
        manager = checkpointManager;
        collected = false;
    }

    public void ResetCheckpoint(bool active)
    {
        collected = false;
        gameObject.SetActive(active);
    }

    private void OnTriggerEnter(Collider other)
    {
        // Sprawdzamy, czy collider nale¿y do warstwy Body.
        if ((bodyLayer.value & (1 << other.gameObject.layer)) == 0)
            return;

        CrawlerAgent agent =
            other.GetComponentInParent<CrawlerAgent>();

        if (agent == null || collected || manager == null)
            return;

        collected = true;
        manager.TryCollectCheckpoint(this, agent);
    }
}


using UnityEngine;

public class MazeCheckpoint : MonoBehaviour
{
    private MazeCheckpointManager manager;
    private bool collected;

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

    public void Collect(CrawlerAgent agent)
    {
        if (collected || agent == null || manager == null)
            return;

        collected = true;
        manager.TryCollectCheckpoint(this, agent);
    }

    private void OnTriggerEnter(Collider other)
    {
        CrawlerAgent agent =
            other.GetComponentInParent<CrawlerAgent>();

        if (agent != null)
            Collect(agent);
    }
}

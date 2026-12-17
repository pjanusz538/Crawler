using UnityEngine;

public class TargetPickup : MonoBehaviour
{
    [Header("References")]
    public CrawlerAgent agent;

    [Header("Layer Filter")]
    [Tooltip("Wybierz warstwê przypisan¹ do korpusu (Body) robota.")]
    public LayerMask bodyLayer;

    private void OnTriggerEnter(Collider other)
    {
        // SprawdŸ, czy obiekt koliduj¹cy nale¿y do wskazanej warstwy Body.
        int otherLayerMask = 1 << other.gameObject.layer;
        if ((bodyLayer.value & otherLayerMask) == 0)
            return;

        // Pobierz agenta (z przypisanego pola lub z hierarchii rodzica).
        CrawlerAgent targetAgent = agent != null
            ? agent
            : other.GetComponentInParent<CrawlerAgent>();

        if (targetAgent != null)
        {
            targetAgent.CollectTarget();
        }
    }
}
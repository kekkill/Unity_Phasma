using UnityEngine;

public class EMFReaderItem : MonoBehaviour
{
    private static readonly int EmissionMap = Shader.PropertyToID("_EmissionMap");

    [SerializeField] private float detectionRadius = 3f;
    [SerializeField] private Renderer indicator;
    [SerializeField] private Texture2D[] levelEmissionMaps;

    [Header("Debug")]
    [SerializeField] private int currentLevel = 1;

    private int previousLevel = -1;
    private MaterialPropertyBlock indicatorProperties;

    public int CurrentLevel => currentLevel;
    public bool HasEmfFiveReading => currentLevel == 5;

    private void Update()
    {
        RefreshReading();
    }

    public void RefreshReading()
    {
        // По умолчанию прибор ничего не обнаруживает.
        currentLevel = 1;

        Collider[] hits = Physics.OverlapSphere(
            transform.position,
            detectionRadius,
            ~0,
            QueryTriggerInteraction.Collide
        );

        foreach (Collider hit in hits)
        {
            GhostActivityEvent activity =
                hit.GetComponentInParent<GhostActivityEvent>();

            if (activity == null || !activity.IsActive)
                continue;

            if (activity.EmfLevel > currentLevel)
            {
                currentLevel = activity.EmfLevel;
            }
        }

        if (currentLevel != previousLevel)
        {
            UpdateIndicator();
            Debug.Log(
                "Field Meter Level: " +
                currentLevel
            );

            previousLevel = currentLevel;
        }
    }

    private void UpdateIndicator()
    {
        int index = currentLevel - 1;
        if (indicator == null || levelEmissionMaps == null || index < 0 || index >= levelEmissionMaps.Length)
            return;

        Texture2D map = levelEmissionMaps[index];
        if (map == null) return;

        indicatorProperties ??= new MaterialPropertyBlock();
        indicator.GetPropertyBlock(indicatorProperties);
        indicatorProperties.SetTexture(EmissionMap, map);
        indicator.SetPropertyBlock(indicatorProperties);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.DrawWireSphere(
            transform.position,
            detectionRadius
        );
    }
}

using UnityEngine;

public class UltravioletTrace : MonoBehaviour
{
    [SerializeField] private float lifetime = 60f;

    [Header("Visibility")]
    [SerializeField] private Renderer traceRenderer;

    [SerializeField] private float revealDuration = 0.1f;
    [SerializeField] private bool requiresSurface;

    private float revealedUntilTime;
    private Transform surface;
    private Vector3 localPoint;
    private Vector3 localNormal;
    public bool RequiresSurface => requiresSurface;

    internal static bool TryFindSurface(MonoBehaviour target, Vector3 observer, out RaycastHit hit)
    {
        hit = default;
        if (target is Door door)
        {
            float closest = float.PositiveInfinity;
            foreach (BoxCollider leaf in door.GetComponentsInChildren<BoxCollider>())
            {
                if (!leaf.enabled || leaf.isTrigger || !door.IsLeafHit(leaf)) continue;
                Transform frame = leaf.transform;
                Vector3 center = frame.TransformPoint(leaf.center);
                Vector3 normal = frame.forward;
                if (Vector3.Dot(observer - center, normal) < 0f) normal = -normal;
                float pivotSide = Mathf.Sign(frame.InverseTransformPoint(frame.parent.position).x - leaf.center.x);
                Vector3 contact = frame.TransformPoint(leaf.center + new Vector3(-pivotSide * leaf.size.x * 0.24f,
                    leaf.size.y * 0.06f, 0f));
                if (!leaf.Raycast(new Ray(contact + normal * 0.4f, -normal), out RaycastHit candidate, 0.8f)) continue;
                float distance = (candidate.point - observer).sqrMagnitude;
                if (distance >= closest) continue;
                closest = distance;
                hit = candidate;
            }
            return hit.collider != null;
        }

        if (target is not LightSwitch) return false;
        Transform plate = target.transform;
        Vector3 outward = plate.forward;
        if (Vector3.Dot(observer - plate.position, outward) < 0f) outward = -outward;
        Vector3 besidePlate = plate.position + plate.right * 0.19f + Vector3.up * 0.035f;
        return Physics.Raycast(besidePlate + outward * 0.18f, -outward, out hit, 0.38f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.normal.y) < 0.3f;
    }

    public void AttachTo(RaycastHit hit)
    {
        surface = hit.collider.transform;
        localPoint = surface.InverseTransformPoint(hit.point);
        localNormal = surface.localToWorldMatrix.transpose.MultiplyVector(hit.normal).normalized;
        RefreshSurface();
    }

    public bool CanRevealFrom(Vector3 origin)
    {
        if (!requiresSurface) return true;
        return surface != null && Vector3.Dot(transform.forward, origin - transform.position) > 0.02f &&
            !Physics.Linecast(origin, transform.position, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }

    private void LateUpdate()
    {
        if (!requiresSurface) return;
        if (surface == null) { Destroy(gameObject); return; }
        RefreshSurface();
    }

    private void RefreshSurface()
    {
        Vector3 normal = surface.worldToLocalMatrix.transpose.MultiplyVector(localNormal).normalized;
        transform.SetPositionAndRotation(surface.TransformPoint(localPoint) + normal * 0.004f,
            Quaternion.LookRotation(normal, Vector3.up));
    }

    public void Initialize(float traceLifetime)
    {
        lifetime = traceLifetime;
    }

    private void Awake()
    {
        if (traceRenderer == null)
        {
            traceRenderer =
                GetComponentInChildren<Renderer>();
        }

        SetVisible(false);
    }

    private void Start()
    {
        if (lifetime > 0f)
        {
            Destroy(
                gameObject,
                lifetime
            );
        }
    }

    private void Update()
    {
        if (Time.time > revealedUntilTime)
        {
            SetVisible(false);
        }
    }

    public void Reveal()
    {
        revealedUntilTime =
            Time.time + revealDuration;

        SetVisible(true);
    }

    private void SetVisible(bool visible)
    {
        if (traceRenderer != null)
        {
            traceRenderer.enabled =
                visible;
        }
    }
}

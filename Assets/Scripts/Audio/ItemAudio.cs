using UnityEngine;

// Physical sound is independent of whether an impact is attributed to a living player for AI hearing.
public class ItemAudio : MonoBehaviour
{
    private PickupItem item;
    private float nextImpact;
    private bool soft;
    private void OnEnable() { Bind(); }
    private void Start() { Bind(); }
    private void Bind()
    {
        if (item != null) return;
        item = GetComponent<PickupItem>();
        if (item != null)
        {
            soft = TryGetComponent<GhostWritingBook>(out _);
            item.Thrown += OnThrown;
        }
    }
    private void OnThrown() => WorldAudio.Play(SoundCue.Throw, transform.position, 0.3f);
    private void OnCollisionEnter(Collision collision)
    {
        if (item == null || item.State != PickupItemState.Dropped || Time.time < nextImpact) return;
        if (collision.collider.GetComponentInParent<PlayerLifeState>() != null) return;
        bool contactPresent = collision.contactCount > 0;
        ContactPoint contact = contactPresent ? collision.GetContact(0) : default;
        bool varied = WorldAudio.Instance != null && WorldAudio.Instance.Profile != null && WorldAudio.Instance.Profile.VariedFoley;
        Vector3 velocity = collision.relativeVelocity;
        float speed = varied && contactPresent ? Mathf.Abs(Vector3.Dot(velocity, contact.normal)) : velocity.magnitude;
        if (speed < 0.8f) return;
        nextImpact = Time.time + 0.2f;
        Vector3 point = contactPresent ? contact.point : transform.position;
        SoundCue cue = speed >= 3.5f ? SoundCue.HeavyImpact : SoundCue.Impact;
        if (varied && soft) cue = SoundCue.SoftImpact;
        WorldAudio.PlayFoley(cue, point, Mathf.Clamp01(speed / 6f));
    }
    private void OnDisable()
    {
        if (item != null) item.Thrown -= OnThrown;
        item = null;
    }
}

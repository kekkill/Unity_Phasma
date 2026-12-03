using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class PlayerFootstepAudio : MonoBehaviour
{
    [SerializeField] private ArchiveAmbience archive;
    [SerializeField] private Room[] hardFloorRooms = System.Array.Empty<Room>();
    [SerializeField] private BoxCollider[] paving = System.Array.Empty<BoxCollider>();
    private CharacterController body;
    private PlayerLifeState life;
    private PlayerCrouch crouch;
    private PlayerRoomTracker roomTracker;
    private Vector3 previousPosition;
    private float travelled;
    private void Awake()
    {
        body = GetComponent<CharacterController>();
        life = GetComponent<PlayerLifeState>();
        crouch = GetComponent<PlayerCrouch>();
        roomTracker = GetComponent<PlayerRoomTracker>();
    }
    private void OnEnable() { previousPosition = transform.position; travelled = 0f; }
    private void LateUpdate()
    {
        float moved = Vector3.ProjectOnPlane(transform.position - previousPosition, Vector3.up).magnitude;
        previousPosition = transform.position;
        var audioWorld = WorldAudio.Instance;
        if (audioWorld == null || audioWorld.Profile == null || !body.enabled || !body.isGrounded || moved > 2f ||
            (life != null && (!life.IsAlive || (life.Session != null && life.Session.HasEnded))))
        { travelled = 0f; return; }
        if (moved < 0.001f) return;
        travelled += moved;
        if (travelled < audioWorld.Profile.PlayerStride) return;
        travelled %= audioWorld.Profile.PlayerStride;
        float speed = Vector3.ProjectOnPlane(body.velocity, Vector3.up).magnitude;
        Vector3 foot = new Vector3(transform.position.x, body.bounds.min.y + 0.03f, transform.position.z);
        float volume = Mathf.Lerp(0.18f, 0.5f, Mathf.Clamp01(speed / 6.5f));
        if (crouch != null && crouch.IsCrouched) volume *= 0.45f;
        WorldAudio.Play(SurfaceCue(foot), foot, volume);
    }

    private SoundCue SurfaceCue(Vector3 foot)
    {
        if (archive == null) return SoundCue.PlayerStep;
        if (archive.IsOutdoors(transform.position))
        {
            foreach (BoxCollider surface in paving)
            {
                if (surface == null || !surface.enabled || !surface.gameObject.activeInHierarchy) continue;
                Bounds bounds = surface.bounds;
                bounds.Expand(0.12f);
                if (bounds.Contains(foot)) return SoundCue.HardFloorStep;
            }
            return SoundCue.OutdoorStep;
        }
        if (archive.IsInBasement(transform.position)) return SoundCue.HardFloorStep;
        Room room = roomTracker != null ? roomTracker.CurrentRoom : null;
        if (room != null)
            foreach (Room hardFloor in hardFloorRooms)
                if (room == hardFloor) return SoundCue.HardFloorStep;
        return SoundCue.PlayerStep;
    }
}

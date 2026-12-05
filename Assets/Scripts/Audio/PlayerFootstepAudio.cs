using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class PlayerFootstepAudio : MonoBehaviour
{
    [SerializeField] private ArchiveAmbience archive;
    [SerializeField] private Room[] hardFloorRooms = System.Array.Empty<Room>();
    [SerializeField] private BoxCollider[] paving = System.Array.Empty<BoxCollider>();
    [SerializeField] private bool defaultHardFloor;
    private CharacterController body;
    private PlayerLifeState life;
    private PlayerCrouch crouch;
    private PlayerRoomTracker roomTracker;
    private Vector3 previousPosition;
    private FootstepCadence cadence;
    private void Awake()
    {
        body = GetComponent<CharacterController>();
        life = GetComponent<PlayerLifeState>();
        crouch = GetComponent<PlayerCrouch>();
        roomTracker = GetComponent<PlayerRoomTracker>();
    }
    private void OnEnable() { previousPosition = transform.position; cadence = default; }
    private void LateUpdate()
    {
        float moved = Vector3.ProjectOnPlane(transform.position - previousPosition, Vector3.up).magnitude;
        previousPosition = transform.position;
        var audioWorld = WorldAudio.Instance;
        if (audioWorld == null || audioWorld.Profile == null || !body.enabled || !body.isGrounded || moved > 2f ||
            (life != null && (!life.IsAlive || life.IsInFatalAttack || (life.Session != null && life.Session.HasEnded))))
        { cadence = default; return; }
        if (moved < 0.001f) return;
        float speed = Vector3.ProjectOnPlane(body.velocity, Vector3.up).magnitude;
        bool low = crouch != null && crouch.IsCrouched;
        bool varied = audioWorld.Profile.VariedFoley;
        bool running = varied && !low && speed >= 3.1f;
        float stride = audioWorld.Profile.PlayerStride;
        if (varied) stride *= low ? 0.73f : Mathf.Lerp(0.90f, 1.09f, Mathf.InverseLerp(1.75f, 6.5f, speed));
        if (!cadence.Advance(moved, stride, audioWorld)) return;
        Vector3 foot = new Vector3(transform.position.x, body.bounds.min.y + 0.03f, transform.position.z);
        float volume = Mathf.Lerp(0.25f, 0.52f, Mathf.Clamp01(speed / 6.5f));
        if (low) volume *= 0.45f;
        SoundCue cue = SurfaceCue(foot);
        if (running) cue = cue switch
        {
            SoundCue.HardFloorStep => SoundCue.HardRunningStep,
            SoundCue.OutdoorStep => SoundCue.OutdoorRunningStep,
            _ => SoundCue.WoodRunningStep
        };
        WorldAudio.PlayFoley(cue, foot, volume, spatial: false);
    }

    private SoundCue SurfaceCue(Vector3 foot)
    {
        if (archive == null) return defaultHardFloor ? SoundCue.HardFloorStep : SoundCue.PlayerStep;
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

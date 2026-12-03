using UnityEngine;
using UnityEngine.AI;

public sealed class GhostManifestationEvents : MonoBehaviour
{
    private enum Phase { Waiting, Shadow, Pursuit, Fading }

    private static readonly float[] SpawnAngles = { 24f, -24f, 4f, 40f, -40f };
    private static readonly float[] ShadowDistances = { 2.45f, 1.85f };
    private static readonly float[] PursuitDistances = { 4.1f, 3.25f, 2.55f };
    private const float ContactDistance = 1.02f;
    private const float ShadowDuration = 1.55f;
    private const float ShadowRevealTime = 0.17f;
    private const float PursuitDuration = 2.15f;

    [SerializeField] private GhostModelVisual ghost;
    [SerializeField] private Material surfaceTemplate;
    [SerializeField] private GhostHuntController hunt;
    [SerializeField] private Camera viewCamera;
    [SerializeField] private PlayerRoomTracker rooms;
    [SerializeField] private ArchiveThresholdScare threshold;
    [SerializeField] private LightSwitch[] fixtures = System.Array.Empty<LightSwitch>();
    [SerializeField] private AudioClip shadowSound;
    [SerializeField] private AudioClip shadowSting;
    [SerializeField] private AudioClip pursuitScream;
    [SerializeField] private AudioClip pursuitRush;
    [SerializeField] private Vector2 firstDelay = new Vector2(22f, 36f);
    [SerializeField] private Vector2 betweenEvents = new Vector2(52f, 82f);
    [SerializeField, Min(0.1f)] private float pursuitSpeed = 5.25f;

    private PlayerLifeState life;
    private PlayerInputReader input;
    private CharacterController player;
    private GameSession session;
    private GhostManifestationView view;
    private AudioSource sound;
    private LightSwitch flickeringFixture;
    private NavMeshPath path;
    private readonly Vector3[] corners = new Vector3[16];
    private int cornerIndex;
    private int cornerCount;
    private int walkableAreas = NavMesh.AllAreas;
    private float nextPathUpdate;
    private float countdown;
    private float elapsed;
    private float fadeDuration;
    private FootstepCadence cadence;
    private Vector3 shadowTarget;
    private bool upcomingPursuit;
    private bool wasPursuit;
    private bool shadowRevealed;
    private Phase phase;

    public bool IsPlaying => phase != Phase.Waiting;
    private Vector3 PlayerFoot => new Vector3(player.transform.position.x, player.bounds.min.y, player.transform.position.z);

    private void Awake()
    {
        if (rooms == null || ghost == null || surfaceTemplate == null || hunt == null || viewCamera == null ||
            !rooms.TryGetComponent(out player) || !rooms.TryGetComponent(out life))
        {
            enabled = false;
            return;
        }

        input = rooms.GetComponent<PlayerInputReader>();
        path = new NavMeshPath();
        int hidingArea = NavMesh.GetAreaFromName("Hiding");
        if (hidingArea >= 0) walkableAreas &= ~(1 << hidingArea);
        countdown = Random.Range(firstDelay.x, firstDelay.y);
    }

    private void OnEnable()
    {
        if (hunt != null) hunt.HuntStateChanged += OnHuntChanged;
    }

    private void Start()
    {
        session = life.Session;
        if (session != null) session.MissionEnded += StopEvent;
    }

    private void Update()
    {
        if (!CanPlay())
        {
            if (IsPlaying) StopEvent();
            return;
        }

        float dt = Time.deltaTime;
        if (IsPlaying)
        {
            TickEvent(dt);
            return;
        }

        if (!player.isGrounded || rooms.CurrentRoom == null) return;
        if (view == null && ghost.IdleClip != null) view = new GhostManifestationView(transform, ghost, surfaceTemplate);
        countdown -= dt;
        if (countdown > 0f) return;
        if (TryStart(upcomingPursuit)) upcomingPursuit = !upcomingPursuit;
        else countdown = 2.5f;
    }

    private bool CanPlay() => player != null && player.enabled && life.IsAlive && session != null && !session.HasEnded &&
        !hunt.IsHunting && (threshold == null || !threshold.IsPlaying) && (input == null || !input.GameplayBlocked) &&
        !SafeZone.ContainsAny(player.transform.position) && HidingZone.FindAt(player.transform.position) == null;

    private bool TryStart(bool pursuit)
    {
        Room room = rooms.CurrentRoom;
        if (room == null || ghost.IdleClip == null || !TryFindSpawn(pursuit, out Vector3 spawn)) return false;
        view ??= new GhostManifestationView(transform, ghost, surfaceTemplate);
        if (!view.IsReady) return false;

        wasPursuit = pursuit;
        phase = pursuit ? Phase.Pursuit : Phase.Shadow;
        elapsed = nextPathUpdate = 0f;
        cadence = default;
        shadowRevealed = false;
        cornerCount = cornerIndex = 0;
        countdown = Random.Range(betweenEvents.x, betweenEvents.y);
        Vector3 facing = Vector3.ProjectOnPlane(PlayerFoot - spawn, Vector3.up).normalized;
        Quaternion rotation = Quaternion.LookRotation(facing);
        if (!pursuit)
        {
            float side = Mathf.Sign(Vector3.Dot(spawn - PlayerFoot, viewCamera.transform.right));
            rotation = Quaternion.AngleAxis(33f * side, Vector3.up) * rotation;
            flickeringFixture = FindFixture(room, spawn);
            if (flickeringFixture != null) flickeringFixture.SetSuppressed(this, true);
            shadowTarget = spawn;
            if (NavMesh.SamplePosition(spawn + facing * 0.57f, out NavMeshHit dash, 0.18f, walkableAreas) &&
                !NavMesh.Raycast(spawn, dash.position, out _, walkableAreas)) shadowTarget = dash.position;
        }

        view.Show(spawn, rotation, !pursuit);
        if (!pursuit) view.SetOpacity(0f, 0f);
        PlaySound(pursuit ? pursuitScream : shadowSound, spawn + Vector3.up * 1.45f, pursuit ? 0.83f : 0.59f);
        return true;
    }

    private bool TryFindSpawn(bool pursuit, out Vector3 spawn)
    {
        spawn = default;
        Vector3 foot = PlayerFoot;
        if (!NavMesh.SamplePosition(foot, out NavMeshHit playerGround, 0.8f, walkableAreas)) return false;
        Vector3 forward = Vector3.ProjectOnPlane(viewCamera.transform.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.02f) forward = player.transform.forward;
        forward.Normalize();
        float side = Random.value < 0.5f ? -1f : 1f;
        Vector3 eyes = viewCamera.transform.position;

        foreach (float distance in pursuit ? PursuitDistances : ShadowDistances)
        foreach (float angle in SpawnAngles)
        {
            Vector3 direction = Quaternion.AngleAxis(side * angle, Vector3.up) * forward;
            if (!NavMesh.SamplePosition(foot + direction * distance, out NavMeshHit node, 0.6f, walkableAreas)) continue;
            Vector3 point = node.position;
            Vector3 offset = Vector3.ProjectOnPlane(point - foot, Vector3.up);
            float minimumDistance = pursuit ? 2.4f : 1.6f;
            if (Mathf.Abs(point.y - foot.y) > 0.52f || offset.sqrMagnitude < minimumDistance * minimumDistance ||
                Vector3.Dot(offset.normalized, forward) < 0.71f) continue;
            Vector3 chest = point + Vector3.up * 1.1f;
            Vector3 viewport = viewCamera.WorldToViewportPoint(chest);
            if (viewport.z <= 0f || viewport.x < 0.09f || viewport.x > 0.91f || viewport.y < 0.16f || viewport.y > 0.87f ||
                SafeZone.ContainsAny(chest) || HidingZone.FindAt(chest) != null ||
                (ghost.transform.position - chest).sqrMagnitude < 5f ||
                Physics.Linecast(eyes, chest, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                Physics.CheckCapsule(point + Vector3.up * 0.48f, point + Vector3.up * 1.44f, 0.42f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;

            if (pursuit && NavMesh.Raycast(point, playerGround.position, out _, walkableAreas)) continue;
            spawn = point;
            return true;
        }
        return false;
    }

    private LightSwitch FindFixture(Room room, Vector3 spawn)
    {
        LightSwitch nearest = null;
        float nearestDistance = 25f;
        foreach (LightSwitch fixture in fixtures)
        {
            if (fixture == null || !fixture.isActiveAndEnabled || fixture.PrimaryFixture == null) continue;
            Vector3 bulb = fixture.PrimaryFixture.transform.position;
            Vector3 belowBulb = new Vector3(bulb.x, spawn.y + 1f, bulb.z);
            float distance = (bulb - spawn).sqrMagnitude;
            if (distance >= nearestDistance || Mathf.Abs(bulb.y - spawn.y - 2f) > 1.3f || !room.ContainsPoint(belowBulb)) continue;
            nearest = fixture;
            nearestDistance = distance;
        }
        return nearest;
    }

    private void TickEvent(float dt)
    {
        elapsed += dt;
        switch (phase)
        {
            case Phase.Shadow:
                TickShadow(dt);
                break;
            case Phase.Pursuit:
                Vector3 foot = PlayerFoot;
                if (elapsed >= PursuitDuration || ReachedPlayer(foot))
                {
                    PlaySound(pursuitRush, view.Transform.position + Vector3.up * 1.2f, 0.61f);
                    BeginFade(0.95f);
                    break;
                }
                view.SetMotion(MoveTowardPlayer(foot, dt), dt);
                break;
            case Phase.Fading:
                if (elapsed >= fadeDuration) { StopEvent(); break; }
                float fade = 1f - Mathf.SmoothStep(0f, 1f, elapsed / fadeDuration);
                view.SetMotion(0f, dt);
                view.SetOpacity(fade, fade * (wasPursuit ? 0.42f : 0.16f));
                break;
        }
    }

    private void TickShadow(float dt)
    {
        if (elapsed < ShadowRevealTime) return;
        if (elapsed >= ShadowDuration) { BeginFade(0.52f); return; }
        if (!shadowRevealed)
        {
            shadowRevealed = true;
            PlaySound(shadowSting, view.Transform.position + Vector3.up * 1.3f, 0.72f);
        }

        bool dim = elapsed < 0.29f || (elapsed >= 0.61f && elapsed < 1.01f);
        if (flickeringFixture != null) flickeringFixture.SetSuppressed(this, dim);
        bool surge = elapsed < 0.47f;
        float speed = surge && !ReachedPlayer(PlayerFoot) ? MoveView(shadowTarget, 3.1f, dt) : 0f;
        view.SetMotion(speed, dt);
        float opacity = elapsed >= 0.61f && elapsed < 0.75f ? 0.45f : 1f;
        view.SetOpacity(opacity, dim ? 0.76f : 0.17f);
    }

    private bool ReachedPlayer(Vector3 foot)
    {
        Vector3 difference = foot - view.Transform.position;
        return Mathf.Abs(difference.y) < 0.85f && Vector3.ProjectOnPlane(difference, Vector3.up).sqrMagnitude <=
            ContactDistance * ContactDistance && !Physics.Linecast(viewCamera.transform.position,
                view.Transform.position + Vector3.up * 1.1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }

    private float MoveTowardPlayer(Vector3 foot, float dt)
    {
        Transform moving = view.Transform;
        Vector3 point = moving.position;
        if (Time.time >= nextPathUpdate)
        {
            nextPathUpdate = Time.time + 0.18f;
            cornerIndex = 1;
            cornerCount = 0;
            if (NavMesh.SamplePosition(foot, out NavMeshHit target, 0.8f, walkableAreas) &&
                NavMesh.CalculatePath(point, target.position, walkableAreas, path) && path.status == NavMeshPathStatus.PathComplete)
                cornerCount = path.GetCornersNonAlloc(corners);
        }

        if (cornerIndex >= cornerCount || dt <= 0f) return 0f;
        Vector3 goal = corners[cornerIndex];
        float speed = pursuitSpeed * Mathf.Lerp(0.56f, 1f, Mathf.InverseLerp(0f, 0.36f, elapsed));
        float advanced = MoveView(goal, speed, dt);
        if ((moving.position - goal).sqrMagnitude < 0.0036f) cornerIndex++;

        var world = WorldAudio.Instance;
        if (advanced > 0f && world != null && world.Profile != null &&
            cadence.Advance(advanced * dt, world.Profile.GhostStride, world))
            WorldAudio.PlayFoley(SoundCue.GhostRunningStep, moving.position, 0.69f);
        return advanced;
    }

    private float MoveView(Vector3 goal, float speed, float dt)
    {
        Transform moving = view.Transform;
        Vector3 point = moving.position;
        Vector3 step = Vector3.MoveTowards(point, goal, speed * dt) - point;
        float distance = step.magnitude;
        if (distance <= 0.001f) return 0f;
        if (Physics.SphereCast(point + Vector3.up * 0.9f, 0.23f, step / distance, out _, distance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return 0f;
        if (SafeZone.ContainsAny(point + step + Vector3.up * 1.1f)) return 0f;

        Vector3 facing = Vector3.ProjectOnPlane(step, Vector3.up);
        if (facing.sqrMagnitude > 0.000001f)
            moving.rotation = Quaternion.RotateTowards(moving.rotation, Quaternion.LookRotation(facing), 680f * dt);
        moving.position = point + step;
        return distance / dt;
    }

    private void PlaySound(AudioClip clip, Vector3 position, float volume)
    {
        WorldAudio world = WorldAudio.Instance;
        if (clip == null || world == null || world.Profile == null) return;
        if (sound == null)
        {
            sound = world.CreateSource(transform, "Manifestation sound");
            sound.minDistance = 2f;
            sound.maxDistance = 12f;
            sound.priority = 100;
        }
        sound.transform.position = position;
        sound.volume = world.Profile.MasterVolume;
        sound.PlayOneShot(clip, volume);
    }

    private void RestoreLight()
    {
        if (flickeringFixture != null) flickeringFixture.SetSuppressed(this, false);
        flickeringFixture = null;
    }

    private void BeginFade(float duration)
    {
        RestoreLight();
        fadeDuration = duration;
        elapsed = 0f;
        phase = Phase.Fading;
    }

    private void OnHuntChanged(bool hunting) { if (hunting) StopEvent(); }

    private void StopEvent()
    {
        phase = Phase.Waiting;
        RestoreLight();
        if (sound != null) sound.Stop();
        view?.Hide();
    }

    private void OnDisable()
    {
        if (hunt != null) hunt.HuntStateChanged -= OnHuntChanged;
        StopEvent();
    }

    private void OnDestroy()
    {
        if (session != null) session.MissionEnded -= StopEvent;
        view?.Dispose();
    }

    [ContextMenu("Preview shadow apparition")]
    private void PreviewShadow() => Preview(false);

    [ContextMenu("Preview short pursuit")]
    private void PreviewPursuit() => Preview(true);

    private void Preview(bool pursuit)
    {
        if (!Application.isPlaying || !isActiveAndEnabled || IsPlaying || !CanPlay()) return;
        if (!TryStart(pursuit)) Debug.Log("Manifestation needs clear floor in front of the player.", this);
    }
}

using System.Collections;
using UnityEngine;

// The scene owns the two exterior states. The sequence uses the live player camera.
public sealed class ArchiveThresholdScare : MonoBehaviour
{
    [SerializeField] private Door entrance;
    [SerializeField] private Door serviceExit;
    [SerializeField] private GameObject frontApproach;
    [SerializeField] private GameObject chasm;
    [SerializeField] private Transform threshold;
    [SerializeField] private AudioClip impact;
    [SerializeField] private AudioClip caughtBreath;

    private CharacterController body;
    private PlayerInputReader input;
    private PlayerLook look;
    private PlayerLifeState life;
    private bool armed;
    private bool CanContinue => life != null && life.IsAlive && life.Session != null && !life.Session.HasEnded &&
        body != null && body.enabled && entrance != null && !entrance.IsLocked;

    public bool Revealed { get; private set; }
    public bool IsPlaying { get; private set; }

    private void OnEnable() => entrance.PlayerOpened += OnPlayerOpened;
    private void Start() => serviceExit.SetLocked(this, true);

    public void Arm() => armed = true;

    private void OnPlayerOpened(GameObject player)
    {
        if (!armed || Revealed || IsPlaying || player == null) return;
        if (Vector3.Dot(player.transform.position - threshold.position, threshold.forward) <= 0f) return;
        if (!player.TryGetComponent(out life) || !life.IsAlive || life.Session == null || life.Session.HasEnded ||
            !player.TryGetComponent(out body) || !player.TryGetComponent(out look) ||
            !player.TryGetComponent(out input))
            return;

        StartCoroutine(Reveal());
    }

    private IEnumerator Reveal()
    {
        IsPlaying = true;
        input.SetGameplayBlocked(this, true);

        try
        {
            Vector3 outward = -threshold.forward;
            Quaternion towardDoor = Quaternion.LookRotation(outward);
            Vector3 p = body.transform.position;
            Vector3 edge = threshold.position;
            edge.y = p.y;
            edge += threshold.forward * 0.21f;

            yield return MoveView(p, towardDoor, 1f, 0.32f);
            float timeout = Time.time + 0.8f;
            while (CanContinue && !entrance.IsFullyOpen && Time.time < timeout)
                yield return null;
            if (!CanContinue || !entrance.IsFullyOpen) yield break;

            frontApproach.SetActive(false);
            chasm.SetActive(true);
            Revealed = true;

            yield return MoveView(edge, towardDoor, 7f, 0.65f);
            if (!CanContinue) yield break;

            WorldAudio.Play(impact, threshold.position, 0.62f);
            WorldAudio.Play(caughtBreath, edge, 0.75f, spatial: false);
            yield return MoveView(edge, towardDoor, 63f, 0.44f);
            float pauseUntil = Time.time + 0.30f;
            while (CanContinue && Time.time < pauseUntil)
                yield return null;
            if (!CanContinue) yield break;

            Vector3 retreat = edge + threshold.forward * 1.17f;
            yield return MoveView(retreat, towardDoor, 9f, 0.37f, recoil: true);
        }
        finally
        {
            Finish();
        }
    }

    private IEnumerator MoveView(Vector3 destination, Quaternion facing, float pitch, float duration, bool recoil = false)
    {
        Transform player = body.transform;
        Vector3 start = player.position;
        Quaternion startFacing = player.rotation;
        float startPitch = look.Pitch;
        float elapsed = 0f;

        while (CanContinue && elapsed < duration)
        {
            elapsed = Mathf.Min(duration, elapsed + Time.deltaTime);
            float progress = elapsed / duration;
            float weight = recoil ? 1f - (1f - progress) * (1f - progress) : Mathf.SmoothStep(0f, 1f, progress);
            Vector3 toMove = Vector3.Lerp(start, destination, weight) - player.position;
            toMove.y = 0f;
            body.Move(toMove);
            player.rotation = Quaternion.Slerp(startFacing, facing, weight);
            look.SetPitch(Mathf.Lerp(startPitch, pitch, weight));
            yield return null;
        }
    }

    private void Finish()
    {
        if (!IsPlaying) return;
        if (Revealed)
        {
            if (entrance != null) entrance.SetLocked(this, true);
            if (serviceExit != null) serviceExit.SetLocked(this, false);
        }
        if (input != null) input.SetGameplayBlocked(this, false);
        IsPlaying = false;
    }

    private void OnDisable()
    {
        if (entrance != null) entrance.PlayerOpened -= OnPlayerOpened;
        StopAllCoroutines();
        Finish();
    }
}

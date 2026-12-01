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
    [SerializeField] private Transform head;
    [SerializeField] private AudioClip impact;
    [SerializeField] private AudioClip caughtBreath;

    private CharacterController body;
    private PlayerInputReader input;
    private PlayerLook look;
    private PlayerLifeState life;
    private Vector3 restHeadPosition;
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
        restHeadPosition = head.localPosition;
        input.SetGameplayBlocked(this, true);

        try
        {
            Vector3 outward = -threshold.forward;
            Quaternion towardDoor = Quaternion.LookRotation(outward);
            Vector3 p = body.transform.position;
            Vector3 edge = threshold.position;
            edge.y = p.y;
            edge += threshold.forward * 0.15f;

            yield return MoveView(p, towardDoor, 1f, 0.48f);
            float timeout = Time.time + 0.8f;
            while (CanContinue && !entrance.IsFullyOpen && Time.time < timeout)
                yield return null;
            if (!CanContinue || !entrance.IsFullyOpen) yield break;

            frontApproach.SetActive(false);
            chasm.SetActive(true);
            entrance.KeepOpen();
            Revealed = true;

            float approachDuration = Mathf.Clamp(Vector3.Distance(body.transform.position, edge) / 1.7f, 0.95f, 1.65f);
            yield return MoveView(edge, towardDoor, 7f, approachDuration);
            if (!CanContinue) yield break;

            WorldAudio.Play(impact, threshold.position, 0.68f, spatial: false);
            yield return MoveView(edge, towardDoor, 25f, 0.20f, lean: 0.16f);
            if (!CanContinue) yield break;

            WorldAudio.Play(caughtBreath, edge, 0.68f, spatial: false);
            yield return MoveView(edge, towardDoor, 44f, 0.50f, lean: 0.43f);
            float pauseUntil = Time.time + 1.55f;
            while (CanContinue && Time.time < pauseUntil)
                yield return null;
            if (!CanContinue) yield break;

            Vector3 retreat = edge + threshold.forward * 1.17f;
            yield return MoveView(retreat, towardDoor, 9f, 0.48f, recoil: true);
        }
        finally
        {
            Finish();
        }
    }

    private IEnumerator MoveView(Vector3 destination, Quaternion facing, float pitch, float duration,
        float lean = 0f, bool recoil = false)
    {
        Transform player = body.transform;
        Vector3 start = player.position;
        Quaternion startFacing = player.rotation;
        float startPitch = look.Pitch;
        Vector3 startHead = head.localPosition;
        Vector3 endHead = restHeadPosition + new Vector3(0f, -lean * 0.25f, lean);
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
            head.localPosition = Vector3.Lerp(startHead, endHead, weight);
            look.SetPitch(Mathf.Lerp(startPitch, pitch, weight));
            yield return null;
        }
    }

    private void Finish()
    {
        if (!IsPlaying) return;
        if (Revealed && serviceExit != null) serviceExit.SetLocked(this, false);
        if (head != null) head.localPosition = restHeadPosition;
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

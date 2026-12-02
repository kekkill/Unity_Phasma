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
    [SerializeField] private Transform leftHandle;
    [SerializeField] private Transform rightHandle;
    [SerializeField] private AudioClip impact;
    [SerializeField] private AudioClip caughtBreath;

    private CharacterController body;
    private PlayerInputReader input;
    private PlayerLook look;
    private PlayerLifeState life;
    private PlayerBodyVisual playerVisual;
    private Vector3 restHeadPosition;
    private bool armed;
    private bool CanContinue => life != null && life.IsAlive && life.Session != null && !life.Session.HasEnded &&
        body != null && body.enabled && entrance != null && !entrance.IsLocked;

    public bool Revealed { get; private set; }
    public bool IsPlaying { get; private set; }

    private void OnEnable()
    {
        if (entrance != null) entrance.PlayerOpening += TryPlay;
    }
    private void Start()
    {
        if (serviceExit != null) serviceExit.SetLocked(this, true);
    }

    public void Arm() => armed = true;

    private bool TryPlay(GameObject player)
    {
        if (IsPlaying) return true;
        if (!armed || Revealed || player == null || head == null || threshold == null) return false;
        if (Vector3.Dot(player.transform.position - threshold.position, threshold.forward) <= 0f) return false;
        if (!player.TryGetComponent(out life) || !life.IsAlive || life.Session == null || life.Session.HasEnded ||
            !player.TryGetComponent(out body) || !player.TryGetComponent(out look) ||
            !player.TryGetComponent(out input))
            return false;

        player.TryGetComponent(out playerVisual);
        StartCoroutine(Reveal());
        return true;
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
            Vector3 edge = threshold.position;
            edge.y = body.transform.position.y;
            edge += threshold.forward * 0.15f;
            Vector3 reachPoint = edge + threshold.forward * 0.35f;

            float approach = Mathf.Clamp(Vector3.Distance(body.transform.position, reachPoint) / 1.65f, 0.42f, 1.35f);
            yield return MoveView(reachPoint, towardDoor, 24f, approach);
            yield return MoveView(reachPoint, towardDoor, 27f, 0.32f, lean: 0.045f, reachTo: 1f);
            if (!CanContinue) yield break;

            entrance.OpenForPlayer(body.gameObject);
            yield return MoveView(reachPoint, towardDoor, 20f, 0.15f, reachFrom: 1f, reachTo: 1f);
            yield return MoveView(edge, towardDoor, 10f, 0.66f, lean: 0.09f, reachFrom: 1f);
            if (!CanContinue || !entrance.IsFullyOpen) yield break;

            WorldAudio.Play(impact, threshold.position, 0.68f, spatial: false);
            frontApproach.SetActive(false);
            chasm.SetActive(true);
            entrance.KeepOpen();
            Revealed = true;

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
        float lean = 0f, bool recoil = false, float reachFrom = 0f, float reachTo = 0f)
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
            if (playerVisual != null)
                playerVisual.ReachForDoorHandles(leftHandle, rightHandle, Mathf.Lerp(reachFrom, reachTo, weight));
            yield return null;
        }
    }

    private void Finish()
    {
        if (!IsPlaying) return;
        if (Revealed && serviceExit != null) serviceExit.SetLocked(this, false);
        if (!Revealed && entrance != null) entrance.SetOpen(false);
        if (head != null) head.localPosition = restHeadPosition;
        if (playerVisual != null) playerVisual.ReachForDoorHandles(null, null, 0f);
        if (input != null) input.SetGameplayBlocked(this, false);
        IsPlaying = false;
    }

    private void OnDisable()
    {
        if (entrance != null) entrance.PlayerOpening -= TryPlay;
        StopAllCoroutines();
        Finish();
    }
}

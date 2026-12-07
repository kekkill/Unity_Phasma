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
    [SerializeField] private AudioClip heartbeat, wind, distantRumble;

    private CharacterController body;
    private PlayerInputReader input;
    private PlayerLook look;
    private PlayerLifeState life;
    private PlayerBodyVisual playerVisual;
    private Vector3 restHeadPosition;
    private float restPitch;
    private Quaternion leftHandleRest, rightHandleRest;
    private bool armed;
    private bool CanContinue => life != null && life.IsAlive && !life.IsInFatalAttack && life.Session != null && !life.Session.HasEnded &&
        body != null && body.enabled && entrance != null && !entrance.IsLocked;

    public bool Revealed { get; private set; }
    public bool IsPlaying { get; private set; }
    public bool NeedsFrontExitCheck => armed && !Revealed;
    internal event System.Action AlternateExitNoticed;

    private void OnEnable()
    {
        if (entrance != null) entrance.PlayerOpening += TryPlay;
    }
    private void Start()
    {
        if (serviceExit != null) serviceExit.SetLocked(this, true);
    }

    public void OnDispatchConfirmed(bool playScare)
    {
        armed = playScare;
        if (!armed && serviceExit != null) serviceExit.SetLocked(this, false);
    }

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
        restPitch = look.Pitch;
        if (leftHandle != null) leftHandleRest = leftHandle.localRotation;
        if (rightHandle != null) rightHandleRest = rightHandle.localRotation;
        input.SetGameplayBlocked(this, true);

        try
        {
            Vector3 outward = -threshold.forward;
            Quaternion towardDoor = Quaternion.LookRotation(outward);
            Vector3 edge = threshold.position;
            edge.y = body.transform.position.y;
            edge += threshold.forward * 0.25f;
            Vector3 reachPoint = edge + threshold.forward * 0.32f;
            Vector3 stepTarget = threshold.position + outward * 0.40f + (towardDoor * Vector3.right) * 0.15f;

            float approach = Mathf.Clamp(Vector3.Distance(body.transform.position, reachPoint) / 1.65f, 0.42f, 1.35f);
            yield return MoveView(reachPoint, towardDoor, 24f, approach);
            yield return MoveView(reachPoint, towardDoor, 27f, 0.29f, lean: 0.045f, reachTo: 1f);
            yield return MoveView(reachPoint, towardDoor, 30f, 0.20f, lean: 0.055f,
                reachFrom: 1f, reachTo: 1f, twistTo: 32f);
            if (!CanContinue) yield break;

            if (leftHandle != null)
                WorldAudio.Play(SoundCue.MechanicalSwitch, leftHandle.position, 0.2f, pitch: 0.83f);
            entrance.OpenForPlayer(body.gameObject, 0.82f);
            yield return MoveView(reachPoint, towardDoor, 29f, 0.27f, lean: 0.085f,
                reachFrom: 1f, reachTo: 0.72f, twistFrom: 32f, twistTo: 32f);
            yield return MoveView(reachPoint, towardDoor, 51f, 0.58f, reachFrom: 0.72f, twistFrom: 32f);
            if (!CanContinue || !entrance.IsFullyOpen) yield break;

            // The rear foot stays planted while the leading boot comes into the lower half of the view.
            if (playerVisual != null) playerVisual.PoseThresholdStep(stepTarget, 0f, 1f);
            WorldAudio.Play(heartbeat, threshold.position, 0.38f, spatial: false);
            yield return MoveView(reachPoint, towardDoor, 59f, 0.16f, lean: 0.02f);
            yield return MoveView(edge, towardDoor, 63f, 0.42f, lean: 0.13f,
                stepTarget: stepTarget, stepTo: 0.78f);
            if (!CanContinue) yield break;

            // Cut the exterior on the interrupted step, before the boot can take weight.
            WorldAudio.Play(impact, threshold.position, 0.68f, spatial: false);
            frontApproach.SetActive(false);
            chasm.SetActive(true);
            WorldAudio.Play(wind, threshold.position + outward, 0.34f);
            WorldAudio.Play(distantRumble, threshold.position + outward * 3f, 0.24f);
            entrance.KeepOpen();
            Revealed = true;

            yield return MoveView(edge, towardDoor, 66f, 0.09f, lean: 0.20f,
                stepTarget: stepTarget, stepFrom: 0.78f, stepTo: 0.84f);
            if (!CanContinue) yield break;

            WorldAudio.Play(caughtBreath, edge, 0.68f, spatial: false);
            Vector3 brace = edge + threshold.forward * 0.24f;
            yield return MoveView(brace, towardDoor, 43f, 0.31f, lean: 0.20f, recoil: true,
                stepTarget: stepTarget, stepFrom: 0.84f, stepTo: 0f, stepWeightTo: 0f);
            if (playerVisual != null) playerVisual.EndThresholdStep();
            yield return MoveView(brace, towardDoor, 45f, 0.35f, lean: 0.33f);
            float pauseUntil = Time.time + 1.20f;
            while (CanContinue && Time.time < pauseUntil)
                yield return null;
            if (!CanContinue) yield break;

            AlternateExitNoticed?.Invoke();
            Vector3 retreat = edge + threshold.forward * 1.17f;
            yield return MoveView(retreat, towardDoor, 9f, 0.48f, recoil: true);
        }
        finally
        {
            Finish();
        }
    }

    private IEnumerator MoveView(Vector3 destination, Quaternion facing, float pitch, float duration,
        float lean = 0f, bool recoil = false, float reachFrom = 0f, float reachTo = 0f,
        float twistFrom = 0f, float twistTo = 0f,
        Vector3? stepTarget = null, float stepFrom = 0f, float stepTo = 0f, float stepWeightTo = 1f)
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
            Vector3 headPose = Vector3.Lerp(startHead, endHead, weight);
            float step = Mathf.Lerp(stepFrom, stepTo, progress);
            if (stepTarget.HasValue)
                headPose += new Vector3(-0.027f, -0.035f, 0f) * Mathf.Sin(step * Mathf.PI);
            head.localPosition = headPose;
            look.SetPitch(Mathf.Lerp(startPitch, pitch, weight));
            SetHandleTwist(Mathf.Lerp(twistFrom, twistTo, weight));
            if (playerVisual != null)
            {
                playerVisual.ReachForDoorHandles(leftHandle, rightHandle, Mathf.Lerp(reachFrom, reachTo, weight));
                if (stepTarget.HasValue)
                    playerVisual.PoseThresholdStep(stepTarget.Value, step, Mathf.Lerp(1f, stepWeightTo, weight));
            }
            yield return null;
        }
    }

    private void SetHandleTwist(float angle)
    {
        if (leftHandle != null)
            leftHandle.localRotation = leftHandleRest * Quaternion.AngleAxis(angle, Vector3.forward);
        if (rightHandle != null)
            rightHandle.localRotation = rightHandleRest * Quaternion.AngleAxis(-angle, Vector3.forward);
    }

    private void Finish()
    {
        if (!IsPlaying) return;
        if (Revealed && serviceExit != null) serviceExit.SetLocked(this, false);
        if (!Revealed && entrance != null) entrance.SetOpen(false);
        if (!Revealed && look != null) look.SetPitch(restPitch);
        if (head != null) head.localPosition = restHeadPosition;
        SetHandleTwist(0f);
        if (playerVisual != null)
        {
            playerVisual.ReachForDoorHandles(null, null, 0f);
            playerVisual.EndThresholdStep();
        }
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

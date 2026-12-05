using System.Collections;
using UnityEngine;

[RequireComponent(typeof(PlayerLifeState))]
public class PlayerDeathPresentation : MonoBehaviour
{
    [SerializeField] private Behaviour[] controlsToDisable = new Behaviour[0];
    [SerializeField] private Collider[] collisionsToDisable = new Collider[0];
    [SerializeField] private GameObject[] livingOnlyUI = new GameObject[0];
    [SerializeField] private Transform attackView;
    [SerializeField] private AudioClip neckSnap;
    [SerializeField] private AudioClip caughtBreath;

    private PlayerLifeState life;
    private PlayerInputReader input;
    private PlayerMovement movement;
    private PlayerLook look;
    private GhostModelVisual attackerVisual;
    private Light attackLight;
    private Vector3 restPosition;
    private Quaternion restRotation;
    private float raisedBy;
    private bool playing;
    private bool hasViewPose;
    private bool movementWasEnabled, lookWasEnabled;

    private void OnEnable()
    {
        life = GetComponent<PlayerLifeState>();
        life.Died += OnDied;
        if (!life.IsAlive) OnDied(life);
    }
    private void OnDisable()
    {
        StopAllCoroutines();
        FinishAttack(restoreView: true);
        if (life != null) life.Died -= OnDied;
    }

    public bool TryPlayAttack(Transform attacker, Vector3 contact)
    {
        if (!isActiveAndEnabled || attackView == null || attacker == null ||
            !TryGetComponent(out input) || !TryGetComponent(out CharacterController body) ||
            !body.enabled || !life.TryBeginFatalAttack()) return false;

        playing = true;
        input.SetGameplayBlocked(this, true);
        if (TryGetComponent(out PlayerJournalController journal)) journal.CloseImmediately();
        if (TryGetComponent(out PlayerItemPlacement placement)) placement.Cancel();
        if (TryGetComponent(out movement))
        {
            movementWasEnabled = movement.enabled;
            movement.enabled = false;
        }
        if (TryGetComponent(out look))
        {
            lookWasEnabled = look.enabled;
            look.enabled = false;
        }

        attacker.TryGetComponent(out attackerVisual);
        WorldAudio.Play(SoundCue.GhostAttack, contact, 0.53f);
        StartCoroutine(PlayAttack(attacker, body, Random.value < 0.5f));
        return true;
    }

    private IEnumerator PlayAttack(Transform attacker, CharacterController body, bool grab)
    {
        // Let any interrupted threshold sequence restore its pose first.
        yield return null;
        if (!playing) yield break;
        restPosition = attackView.localPosition;
        restRotation = attackView.localRotation;
        hasViewPose = true;
        var fill = new GameObject("Attack fill");
        fill.transform.SetParent(attackView, false);
        attackLight = fill.AddComponent<Light>();
        attackLight.type = LightType.Point;
        attackLight.color = new Color(0.69f, 0.77f, 0.90f);
        attackLight.range = 2.2f;
        attackLight.shadows = LightShadows.None;
        Quaternion startFacing = attackView.rotation;
        if (grab && attackerVisual != null &&
            attackerVisual.TryBeginGrab(attackView.position - Vector3.up * 0.23f, GrabContact, out Vector3 gripAtContact))
        {
            yield return PlayAuthoredGrab(body, startFacing, gripAtContact);
            if (playing) CompleteAttack();
            yield break;
        }
        Vector3 attackPosition = attacker != null ? attacker.position : attackView.position + transform.forward;
        Vector3 startPosition = transform.position;
        Vector3 closing = Vector3.ProjectOnPlane(attackPosition - startPosition, Vector3.up);
        Vector3 grabPosition = startPosition + closing.normalized * Mathf.Clamp(closing.magnitude - 0.57f, 0f, 0.48f);
        float duration = grab ? 1.65f : 1.20f;
        float hitAt = grab ? 1.12f : 0.48f;
        float side = grab ? -1f : 1f;
        bool hitPlayed = false;

        for (float time = 0f; time < duration; time += Time.unscaledDeltaTime)
        {
            if (!life.IsAlive || (life.Session != null && life.Session.HasEnded) || !body.enabled)
            {
                FinishAttack(restoreView: true);
                yield break;
            }

            float turn = Ease(0f, grab ? 0.28f : 0.20f, time);
            float impact = Ease(hitAt, hitAt + 0.095f, time);
            float fall = Ease(hitAt, duration - 0.13f, time);
            attackLight.intensity = 0.65f * turn * (1f - fall);
            float lift = grab ? 0.34f * Ease(0.26f, 0.89f, time) * (1f - fall) : 0f;
            Vector3 positionBeforeMove = transform.position;
            Vector3 pull = grab ? Vector3.ProjectOnPlane(Vector3.Lerp(startPosition, grabPosition,
                Ease(0.06f, 0.43f, time)) - transform.position, Vector3.up) : Vector3.zero;
            body.Move(pull + Vector3.up * (lift - raisedBy));
            raisedBy += transform.position.y - positionBeforeMove.y;

            float strain = grab ? Mathf.Sin(time * 29f) * Ease(0.24f, 0.5f, time) * (1f - impact) : 0f;
            attackView.localPosition = restPosition + new Vector3(0.045f * side * impact + strain * 0.016f,
                -(grab ? 0.26f : 0.57f) * fall, -0.07f * impact);
            Vector3 gaze = attackPosition + Vector3.up * 0.86f - attackView.position;
            Quaternion towardAttacker = gaze.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(gaze) : startFacing;
            attackView.rotation = Quaternion.Slerp(startFacing, towardAttacker, turn) *
                Quaternion.Euler(12f * fall, 9f * side * impact, side * (grab ? 76f : 52f) * impact + strain * 3f);

            if (attackerVisual != null)
            {
                Vector3 contact = attackView.position - Vector3.up * (grab ? 0.20f : 0.35f);
                float reach = Ease(0.03f, grab ? 0.31f : 0.15f, time) * (1f - fall * 0.6f);
                attackerVisual.PoseAttack(contact, reach, grab);
            }

            if (!hitPlayed && time >= hitAt)
            {
                hitPlayed = true;
                if (grab && neckSnap != null) WorldAudio.Play(neckSnap, attackView.position, 0.66f, spatial: false);
                else WorldAudio.Play(SoundCue.HeavyImpact, attackView.position, 0.63f, spatial: false);
            }
            if (time == 0f && caughtBreath != null)
                WorldAudio.Play(caughtBreath, attackView.position, 0.38f, spatial: false);
            yield return null;
        }

        CompleteAttack();
    }

    // Clip markers from the delivered 30 fps animation export.
    private const float GrabContact = 18f / 30f;
    private const float GrabLiftStart = 24f / 30f;
    private const float GrabHit = (51f + 9f) / 30f;
    private const float GrabRelease = (51f + 14f) / 30f;
    private const float GrabEnd = (51f + 32f) / 30f;

    private IEnumerator PlayAuthoredGrab(CharacterController body, Quaternion startFacing, Vector3 contact)
    {
        float eyeOffset = Mathf.Clamp(contact.y + 0.23f - attackView.position.y, -0.36f, 0.30f);
        float releaseLift = 0f;
        bool contactPlayed = false, impactPlayed = false;
        for (float time = 0f; time < GrabEnd; time += Time.unscaledDeltaTime)
        {
            if (!life.IsAlive || (life.Session != null && life.Session.HasEnded) || !body.enabled ||
                attackerVisual == null || !attackerVisual.isActiveAndEnabled)
            {
                FinishAttack(restoreView: true);
                yield break;
            }

            attackerVisual.PoseGrab(time, GrabContact, out Vector3 grip, out Vector3 face);
            float turn = Ease(0.06f, GrabContact, time);
            float fall = Ease(GrabRelease, GrabEnd - 0.10f, time);
            float jerk = Ease(GrabHit, GrabHit + 0.11f, time);
            if (time >= GrabLiftStart && time < GrabHit)
                releaseLift = Mathf.Max(releaseLift, Mathf.Clamp(grip.y - contact.y, 0f, 0.42f));
            float previousHeight = transform.position.y;
            body.Move(Vector3.up * (releaseLift * (1f - fall) - raisedBy));
            raisedBy += transform.position.y - previousHeight;

            // The camera stays on the player side of the contact plane, even while the head lunges.
            Vector3 away = Vector3.ProjectOnPlane(attackView.parent.TransformPoint(restPosition) - face, Vector3.up).normalized;
            Vector3 recoil = attackView.parent.InverseTransformVector(away * (0.11f * jerk));
            attackView.localPosition = restPosition + recoil +
                Vector3.up * (eyeOffset * turn - 0.31f * fall);
            Vector3 direction = face - attackView.position;
            Quaternion lookAt = direction.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(direction) : startFacing;
            attackView.rotation = Quaternion.Slerp(startFacing, lookAt, turn) * Quaternion.Euler(13f * fall, 0f, -72f * jerk);
            attackLight.intensity = 0.72f * turn * (1f - fall);

            if (!contactPlayed && time >= GrabContact)
            {
                contactPlayed = true;
                WorldAudio.Play(caughtBreath, attackView.position, 0.52f, spatial: false);
            }
            if (!impactPlayed && time >= GrabHit)
            {
                impactPlayed = true;
                if (neckSnap != null) WorldAudio.Play(neckSnap, attackView.position, 0.68f, spatial: false);
                else WorldAudio.Play(SoundCue.HeavyImpact, attackView.position, 0.63f, spatial: false);
            }
            yield return null;
        }
    }

    private void CompleteAttack()
    {
        FinishAttack(restoreView: false);
        life.TryDie();
    }

    private static float Ease(float from, float to, float time) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, time));

    private void FinishAttack(bool restoreView)
    {
        if (!playing) return;
        playing = false;
        life.CancelFatalAttack();
        if (restoreView && hasViewPose && attackView != null)
            attackView.SetLocalPositionAndRotation(restPosition, restRotation);
        if (restoreView && raisedBy > 0f && TryGetComponent(out CharacterController body) && body.enabled)
            body.Move(Vector3.down * raisedBy);
        if (restoreView && life.IsAlive && (life.Session == null || !life.Session.HasEnded))
        {
            if (movement != null) movement.enabled = movementWasEnabled;
            if (look != null) look.enabled = lookWasEnabled;
        }
        if (attackerVisual != null) attackerVisual.ClearAttackPose();
        if (attackLight != null)
        {
            attackLight.enabled = false;
            Destroy(attackLight.gameObject);
            attackLight = null;
        }
        if (input != null) input.SetGameplayBlocked(this, false);
        hasViewPose = false;
        raisedBy = 0f;
    }

    private void OnDied(PlayerLifeState player)
    {
        FinishAttack(restoreView: false);
        PlayerItemHolder holder = GetComponent<PlayerItemHolder>();
        if (holder != null) holder.DropAllItems();
        foreach (Behaviour control in controlsToDisable)
            if (control != null) control.enabled = false;
        foreach (Collider collision in collisionsToDisable)
            if (collision != null) collision.enabled = false;
        foreach (GameObject ui in livingOnlyUI)
            if (ui != null) ui.SetActive(false);
        // Only this player's representation is hidden; dropped equipment remains in the world.
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
        foreach (AudioSource source in GetComponentsInChildren<AudioSource>(true))
        {
            source.Stop();
            source.enabled = false;
        }
        // Keep the local camera/AudioListener alive. A later spectator system can take over.
    }
}

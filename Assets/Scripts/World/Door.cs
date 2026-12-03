using System;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(AcousticSurface), typeof(DoorAudio))]
public class Door : MonoBehaviour, IInteractable, IGhostInteractionTarget
{
    [SerializeField] private float openAngle = 90f;
    [SerializeField] private float rotationSpeed = 180f;

    [SerializeField] private bool initiallyOpen;
    [SerializeField] private bool allowGhostInteraction = true;
    [SerializeField] private Transform leafPivot;
    [SerializeField] private Transform pairedLeafPivot;
    [SerializeField] private Collider lockedBarrier;
    private Transform Pivot => leafPivot != null ? leafPivot : transform;
    [SerializeField] private string displayName = "дверь";
    [SerializeField] private string lockedPrompt = "Вход заперт на время охоты";
    [Header("Player interaction noise")]
    [SerializeField, Range(0f, 1f)] private float interactionNoise = 0.85f;
    [SerializeField, Min(0.05f)] private float noiseDuration = 0.6f;
    [SerializeField, Min(0f)] private float ghostOpenHold = 0.9f;
    private bool isOpen;
    private bool stuckOpen;
    private float playerCloseAllowedAt;
    private bool PlayerCloseBlocked => isOpen && Time.time < playerCloseAllowedAt;
    private readonly HashSet<object> lockOwners = new HashSet<object>();
    public bool IsLocked => lockOwners.Count > 0;
    public event Action<bool> OpenStateChanged;
    public event Func<GameObject, bool> PlayerOpening;

    public bool IsLeafHit(Collider hit) => hit != null && hit != lockedBarrier &&
        (hit.transform.IsChildOf(Pivot) || (pairedLeafPivot != null && hit.transform.IsChildOf(pairedLeafPivot)));

    public string InteractionPrompt =>
        stuckOpen ? "Дверь застряла открытой" :
        IsLocked ? lockedPrompt :
        PlayerCloseBlocked ? "Дверь открыта призраком" :
        isOpen
            ? "[E] Закрыть " + displayName
            : "[E] Открыть " + displayName;

    public Vector3 GhostInteractionPosition =>
        transform.position;

    private Quaternion closedRotation;
    private Quaternion pairedClosedRotation;
    private Quaternion openRotation;
    private Quaternion targetRotation;
    private Quaternion openingFrom;
    private float openingTime;
    private float openingDuration;

    private void Awake()
    {
        closedRotation =
            Pivot.localRotation;
        if (pairedLeafPivot != null) pairedClosedRotation = pairedLeafPivot.localRotation;

        openRotation =
            closedRotation *
            Quaternion.Euler(
                0f,
                openAngle,
                0f
            );

        isOpen = initiallyOpen;
        targetRotation = isOpen ? openRotation : closedRotation;
        ApplyLeafRotation(targetRotation);
    }

    private void Update()
    {
        if (openingDuration > 0f)
        {
            openingTime += Time.deltaTime;
            float t = Mathf.Clamp01(openingTime / openingDuration);
            ApplyLeafRotation(Quaternion.Slerp(openingFrom, openRotation, Mathf.SmoothStep(0f, 1f, t)));
            if (t >= 1f) openingDuration = 0f;
            return;
        }
        ApplyLeafRotation(
            Quaternion.RotateTowards(
                Pivot.localRotation,
                targetRotation,
                rotationSpeed * Time.deltaTime
            ));
    }

    private void ApplyLeafRotation(Quaternion rotation)
    {
        Pivot.localRotation = rotation;
        if (pairedLeafPivot != null)
        {
            Quaternion swing = Quaternion.Inverse(closedRotation) * rotation;
            pairedLeafPivot.localRotation = pairedClosedRotation * Quaternion.Inverse(swing);
        }
    }

    public void Interact(GameObject interactor)
    {
        if (stuckOpen || IsLocked || PlayerCloseBlocked) return;
        if (!isOpen && PlayerOpening?.Invoke(interactor) == true) return;
        MoveForPlayer(interactor, !isOpen);
    }

    public void OpenForPlayer(GameObject interactor, float swingDuration)
    {
        if (isOpen || IsLocked || stuckOpen) return;
        MoveForPlayer(interactor, true);
        if (!isOpen) return;
        openingFrom = Pivot.localRotation;
        openingTime = 0f;
        openingDuration = Mathf.Max(0f, swingDuration);
    }

    private void MoveForPlayer(GameObject interactor, bool open)
    {
        SetOpen(open);
        var source = interactor != null ? interactor.GetComponent<GhostPerceptionTarget>() : null;
        WorldNoise.Publish(NoisePosition, source, interactionNoise, noiseDuration, WorldNoiseKind.Door,
            source != null ? HidingZone.FindAt(source.transform.position) : null);
    }

    public bool IsOpen => isOpen;
    public float OpenFraction => 1f - Mathf.Clamp01(Quaternion.Angle(Pivot.localRotation, openRotation) /
        Mathf.Max(0.01f, Quaternion.Angle(closedRotation, openRotation)));
    public bool IsFullyOpen => isOpen && Quaternion.Angle(Pivot.localRotation, openRotation) < 2f;
    public bool IsFullyClosed => !isOpen && Quaternion.Angle(Pivot.localRotation, closedRotation) <= 0.1f;
    public Vector3 NoisePosition
    {
        get { Collider panel = GetComponentInChildren<Collider>(); return panel != null ? panel.bounds.center : transform.position + Vector3.up; }
    }
    public bool CanGhostInteract(GhostInteractionContext context)
    {
        if (!allowGhostInteraction || !isActiveAndEnabled || stuckOpen || IsLocked || (context.IsHunting && isOpen)) return false;
        HidingZone zone = GetComponentInParent<HidingZone>();
        GhostHidingKnowledge knowledge = context.Controller != null ? context.Controller.GetComponent<GhostHidingKnowledge>() : null;
        return zone == null || (knowledge != null && (knowledge.CanEnter(zone) || zone.Contains(context.Controller.transform.position)));
    }
    public bool TryGhostInteract(GhostInteractionContext context)
    {
        if (!CanGhostInteract(context)) return false;
        bool opening = !isOpen;
        if (opening)
        {
            float swingTime = Quaternion.Angle(Pivot.localRotation, openRotation) / Mathf.Max(1f, rotationSpeed);
            playerCloseAllowedAt = Time.time + swingTime + ghostOpenHold;
        }
        SetOpen(opening);
        return true;
    }
    public void GhostInteract(GhostInteractionContext context) => TryGhostInteract(context);
    public void SetOpen(bool value)
    {
        if (stuckOpen || (value && IsLocked)) return;
        bool changed = isOpen != value;
        isOpen = value;
        if (!isOpen)
        {
            playerCloseAllowedAt = 0f;
            openingDuration = 0f;
        }
        targetRotation = isOpen ? openRotation : closedRotation;
        if (changed) OpenStateChanged?.Invoke(isOpen);
    }
    public void SetLocked(object owner, bool locked)
    {
        if (owner == null || stuckOpen) return;
        if (locked) { lockOwners.Add(owner); SetOpen(false); }
        else lockOwners.Remove(owner);
        if (lockedBarrier != null) lockedBarrier.enabled = IsLocked;
    }

    public void KeepOpen()
    {
        if (IsLocked) return;
        SetOpen(true);
        stuckOpen = true;
    }
}

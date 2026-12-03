using System.Collections.Generic;
using UnityEngine;

public class LightSwitch : MonoBehaviour, IInteractable, IGhostInteractionTarget
{
    [SerializeField] private Light targetLight;
    [SerializeField] private Transform switchVisual;
    [SerializeField] private BuildingPower circuit;
    [SerializeField] private Light[] additionalLights = System.Array.Empty<Light>();
    [SerializeField] private Renderer[] fixtureGlows = System.Array.Empty<Renderer>();

    [SerializeField] private float onAngle = -20f;
    [SerializeField] private float offAngle = 20f;

    private bool isOn;
    private readonly HashSet<object> suppressors = new HashSet<object>();
    public bool IsOn => isOn;
    internal Light PrimaryFixture => targetLight;
    public event System.Action SwitchChanged;
    public void SetSuppressed(object owner, bool suppressed)
    {
        if (owner == null) return;
        bool changed = suppressed ? suppressors.Add(owner) : suppressors.Remove(owner);
        if (changed) ApplyLight();
    }
    private void ApplyLight()
    {
        bool powered = isOn && (circuit == null || circuit.IsPowered) && suppressors.Count == 0;
        if (targetLight != null)
            targetLight.enabled = powered;
        foreach (Light lamp in additionalLights)
            if (lamp != null) lamp.enabled = powered;
        foreach (Renderer glow in fixtureGlows)
            if (glow != null) glow.enabled = powered;
    }
    private void OnEnable()
    {
        if (circuit != null) circuit.PowerChanged += OnPowerChanged;
        ApplyLight();
    }
    private void OnDisable()
    {
        if (circuit != null) circuit.PowerChanged -= OnPowerChanged;
    }
    private void OnPowerChanged(bool powered) => ApplyLight();

    public string InteractionPrompt =>
        isOn
            ? "[E] Выключить свет"
            : "[E] Включить свет";

    public Vector3 GhostInteractionPosition =>
        transform.position;

    private void Awake()
    {
        if (targetLight != null)
        {
            isOn =
                targetLight.enabled;
        }

        UpdateVisual();
        ApplyLight();
    }

    public void Interact(GameObject interactor)
    {
        ToggleLight();
    }

    public bool CanGhostInteract(GhostInteractionContext context) => isActiveAndEnabled && !context.IsHunting && targetLight != null;
    public bool TryGhostInteract(GhostInteractionContext context)
    {
        if (!CanGhostInteract(context)) return false;
        ToggleLight();
        return true;
    }
    public void GhostInteract(GhostInteractionContext context) => TryGhostInteract(context);

    private void ToggleLight()
    {
        isOn =
            !isOn;

        ApplyLight();

        UpdateVisual();
        SwitchChanged?.Invoke();
        WorldAudio.Play(SoundCue.MechanicalSwitch, transform.position, 0.50f, pitch: isOn ? 1f : 0.92f);
    }

    private void UpdateVisual()
    {
        if (switchVisual == null)
        {
            return;
        }

        float angle =
            isOn
                ? onAngle
                : offAngle;

        switchVisual.localRotation =
            Quaternion.Euler(
                angle,
                0f,
                0f
            );
    }
}

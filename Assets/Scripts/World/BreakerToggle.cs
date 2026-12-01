using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public sealed class BreakerToggle : MonoBehaviour, IInteractable
{
    [SerializeField] private BreakerPanel panel;
    [SerializeField] private Transform lever;
    [SerializeField] private MeshRenderer statusLight;
    [SerializeField] private Material enabledColor;
    [SerializeField] private Material disabledColor;
    [SerializeField] private bool initiallyOn;

    public bool IsOn { get; private set; }
    public string InteractionPrompt => IsOn ? "[E] Опустить автомат" : "[E] Поднять автомат";

    private void Awake()
    {
        IsOn = initiallyOn;
        Refresh();
    }

    public void SetReachable(bool reachable) => GetComponent<BoxCollider>().enabled = reachable;

    public void Interact(GameObject interactor)
    {
        if (!panel.CanReachBreakers) return;
        IsOn = !IsOn;
        Refresh();
        panel.UpdateCircuit();
        WorldAudio.Play(SoundCue.MechanicalSwitch, transform.position, 0.46f, pitch: IsOn ? 1.12f : 0.91f);
    }

    private void Refresh()
    {
        lever.localRotation = Quaternion.Euler(IsOn ? -24f : 24f, 0f, 0f);
        statusLight.sharedMaterial = IsOn ? enabledColor : disabledColor;
    }
}

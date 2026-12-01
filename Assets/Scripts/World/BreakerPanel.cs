using UnityEngine;

[RequireComponent(typeof(BuildingPower))]
public sealed class BreakerPanel : MonoBehaviour
{
    [SerializeField] private Transform cover;
    [SerializeField] private float openAngle = -105f;
    [SerializeField] private BreakerToggle[] breakers;

    private BuildingPower power;
    private Quaternion closedRotation;
    private Quaternion openRotation;
    private bool open;
    private bool reachable;

    public bool CanReachBreakers => reachable;
    public string InteractionPrompt => open ? "[E] Закрыть щиток" : "[E] Открыть щиток";

    private void Awake()
    {
        power = GetComponent<BuildingPower>();
        closedRotation = cover.localRotation;
        openRotation = closedRotation * Quaternion.Euler(0f, openAngle, 0f);
        foreach (BreakerToggle breaker in breakers) breaker.SetReachable(false);
    }

    private void Start() => UpdateCircuit();

    private void Update()
    {
        Quaternion target = open ? openRotation : closedRotation;
        if (cover.localRotation == target)
        {
            enabled = false;
            return;
        }
        cover.localRotation = Quaternion.RotateTowards(cover.localRotation, target, 285f * Time.deltaTime);
        if (open && !reachable && Quaternion.Angle(cover.localRotation, openRotation) < 3f)
            SetReachable(true);
    }

    public void ToggleCover()
    {
        open = !open;
        if (!open) SetReachable(false);
        enabled = true;
        WorldAudio.Play(SoundCue.MechanicalSwitch, cover.position, 0.44f, pitch: 0.76f);
    }

    private void SetReachable(bool value)
    {
        reachable = value;
        foreach (BreakerToggle breaker in breakers) breaker.SetReachable(value);
    }

    public void UpdateCircuit()
    {
        foreach (BreakerToggle breaker in breakers)
        {
            if (breaker.IsOn) continue;
            power.SetPowered(false);
            return;
        }
        power.SetPowered(true);
    }
}

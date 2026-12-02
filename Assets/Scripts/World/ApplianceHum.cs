using UnityEngine;

public sealed class ApplianceHum : MonoBehaviour
{
    [SerializeField] private BuildingPower circuit;
    [SerializeField] private LightSwitch[] houseLights = System.Array.Empty<LightSwitch>();
    [SerializeField] private AudioSource[] refrigerators = System.Array.Empty<AudioSource>();

    private void OnEnable()
    {
        if (circuit != null) circuit.PowerChanged += OnPowerChanged;
        foreach (LightSwitch lightSwitch in houseLights)
            if (lightSwitch != null) lightSwitch.SwitchChanged += Refresh;
        Refresh();
    }

    private void Start() => Refresh();

    private void OnDisable()
    {
        if (circuit != null) circuit.PowerChanged -= OnPowerChanged;
        foreach (LightSwitch lightSwitch in houseLights)
            if (lightSwitch != null) lightSwitch.SwitchChanged -= Refresh;
        foreach (AudioSource refrigerator in refrigerators)
            if (refrigerator != null) refrigerator.Stop();
    }

    private void OnPowerChanged(bool powered) => Refresh();

    private void Refresh()
    {
        bool audible = false;
        if (circuit != null && circuit.IsPowered)
        {
            foreach (LightSwitch lightSwitch in houseLights)
            {
                if (lightSwitch == null || !lightSwitch.IsOn) continue;
                audible = true;
                break;
            }
        }

        foreach (AudioSource refrigerator in refrigerators)
        {
            if (refrigerator == null) continue;
            if (audible && !refrigerator.isPlaying) refrigerator.Play();
            if (!audible && refrigerator.isPlaying) refrigerator.Stop();
        }
    }
}

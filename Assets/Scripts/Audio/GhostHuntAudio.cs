using UnityEngine;

public class GhostHuntAudio : MonoBehaviour
{
    [SerializeField] private GhostHuntController hunt;
    [SerializeField] private AudioClip huntTension;
    private AudioSource voice;
    private AudioSource tension;
    private Vector3 previousPosition;
    private FootstepCadence cadence;
    private void OnEnable()
    {
        if (hunt == null) hunt = GetComponent<GhostHuntController>();
        if (hunt != null) { hunt.HuntStateChanged += OnHuntChanged; SynchronizeVoice(hunt.IsHunting); }
        previousPosition = transform.position; cadence = default;
    }
    private void SynchronizeVoice(bool hunting)
    {
        var world = WorldAudio.Instance;
        if (hunting && voice == null && world != null && world.Profile != null)
        {
            voice = world.CreateSource(transform, "Hunting ghost voice");
            voice.clip = world.Profile.Clip(SoundCue.GhostLoop); voice.loop = true; voice.priority = 80;
        }
        if (voice == null) return;
        if (!hunting) { voice.Stop(); return; }
        if (world != null && world.Profile != null) voice.volume = world.Profile.MasterVolume * world.Profile.GhostVoiceVolume;
        if (voice.clip != null && !voice.isPlaying) voice.Play();
    }
    private void OnHuntChanged(bool hunting)
    {
        SynchronizeVoice(hunting); previousPosition = transform.position; cadence = default;
        WorldAudio.Play(hunting ? SoundCue.HuntStart : SoundCue.HuntEnd, transform.position, 0.55f, false);
    }
    private void LateUpdate()
    {
        float moved = Vector3.ProjectOnPlane(transform.position - previousPosition, Vector3.up).magnitude;
        previousPosition = transform.position;
        bool hunting = hunt != null && hunt.IsHunting;
        SynchronizeVoice(hunting);
        var world = WorldAudio.Instance;
        BlendTension(hunting, world);
        if (!hunting || hunt.Phase != HuntPhase.Active || moved > 2.5f || world == null || world.Profile == null)
        { cadence = default; return; }
        if (!cadence.Advance(moved, world.Profile.GhostStride, world)) return;
        bool running = world.Profile.VariedFoley && moved >= 3.25f * Time.deltaTime;
        WorldAudio.PlayFoley(running ? SoundCue.GhostRunningStep : SoundCue.GhostStep,
            transform.position + Vector3.down * 0.55f, 0.8f);
    }

    private void BlendTension(bool hunting, WorldAudio world)
    {
        if (huntTension == null || world == null || world.Profile == null) return;
        if (hunting && tension == null)
        {
            tension = world.CreateSource(transform, "Archive hunt tension");
            tension.clip = huntTension;
            tension.loop = true;
            tension.spatialBlend = 0f;
            tension.priority = 205;
            tension.volume = 0f;
        }

        if (tension == null) return;
        if (hunting && !tension.isPlaying) tension.Play();
        float target = hunting ? 0.16f * world.Profile.MasterVolume : 0f;
        tension.volume = Mathf.MoveTowards(tension.volume, target, Time.deltaTime * 0.18f);
        if (!hunting && tension.volume == 0f && tension.isPlaying) tension.Stop();
    }
    private void OnDisable()
    {
        if (hunt != null) hunt.HuntStateChanged -= OnHuntChanged;
        if (voice != null) voice.Stop();
        if (tension != null)
        {
            tension.Stop();
            tension.volume = 0f;
        }
    }
    private void OnDestroy()
    {
        if (voice != null) Destroy(voice.gameObject);
        if (tension != null) Destroy(tension.gameObject);
    }
}

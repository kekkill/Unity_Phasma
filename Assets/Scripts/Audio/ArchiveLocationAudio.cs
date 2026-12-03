using System;
using UnityEngine;

[RequireComponent(typeof(WorldAudio))]
public sealed class ArchiveLocationAudio : MonoBehaviour
{
    [Serializable]
    private sealed class Sound
    {
        public Transform anchor;
        public AudioClip clip;
        public float radius = 4f;
        [Range(0f, 1f)] public float volume = 0.3f;
        public bool outdoorsOnly;
    }

    [SerializeField] private Transform player;
    [SerializeField] private GameSession session;
    [SerializeField] private ArchiveAmbience ambience;
    [SerializeField] private GhostHuntController hunt;
    [SerializeField] private GhostManifestationEvents manifestations;
    [SerializeField] private Sound[] loops = Array.Empty<Sound>();
    [SerializeField] private Sound[] approaching = Array.Empty<Sound>();

    private AudioSource[] emitters;
    private bool[] heard;
    private WorldAudio world;
    private float nextCheck;

    private void Start()
    {
        world = GetComponent<WorldAudio>();
        emitters = new AudioSource[loops.Length];
        heard = new bool[approaching.Length];
        for (int i = 0; i < loops.Length; i++)
        {
            Sound loop = loops[i];
            if (loop.anchor == null || loop.clip == null) continue;
            AudioSource emitter = world.CreateSource(loop.anchor, loop.clip.name);
            emitter.clip = loop.clip;
            emitter.loop = true;
            emitter.maxDistance = Mathf.Max(0.7f, loop.radius);
            emitter.minDistance = 0.6f;
            emitter.volume = 0f;
            emitter.priority = 200;
            emitters[i] = emitter;
        }
    }

    private bool Nearby(Sound spot, Vector3 position, bool outdoors) =>
        spot.anchor != null && spot.anchor.gameObject.activeInHierarchy &&
        (!spot.outdoorsOnly || outdoors) && (spot.anchor.position - position).sqrMagnitude <= spot.radius * spot.radius;

    private void Update()
    {
        if (world == null || player == null || world.Profile == null) return;
        bool active = world.isActiveAndEnabled && (session == null || !session.HasEnded);
        Vector3 position = player.position;
        bool outdoors = ambience != null && ambience.IsOutdoors(position);
        for (int i = 0; i < emitters.Length; i++)
        {
            AudioSource emitter = emitters[i];
            if (emitter == null || !emitter.gameObject.activeInHierarchy) continue;
            Sound loop = loops[i];
            bool near = active && Nearby(loop, position, outdoors);
            if (near && !emitter.isPlaying) emitter.Play();
            emitter.volume = Mathf.MoveTowards(emitter.volume, near ? loop.volume * world.Profile.MasterVolume : 0f,
                Time.deltaTime * 0.45f);
            if (!near && emitter.volume == 0f && emitter.isPlaying) emitter.Stop();
        }

        if (!active || (hunt != null && hunt.IsHunting) || (manifestations != null && manifestations.IsPlaying) ||
            Time.time < nextCheck) return;
        nextCheck = Time.time + 0.25f;
        for (int i = 0; i < approaching.Length; i++)
        {
            Sound cue = approaching[i];
            if (heard[i] || cue.clip == null || !Nearby(cue, position, outdoors)) continue;
            heard[i] = true;
            WorldAudio.Play(cue.clip, cue.anchor.position, cue.volume);
            nextCheck = Time.time + 4f;
            break;
        }
    }

    private void OnDisable()
    {
        if (emitters == null) return;
        foreach (AudioSource emitter in emitters)
        {
            if (emitter == null) continue;
            emitter.Stop();
            emitter.volume = 0f;
        }
    }
}

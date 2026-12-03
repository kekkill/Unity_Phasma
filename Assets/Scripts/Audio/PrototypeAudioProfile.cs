using System;
using System.Collections.Generic;
using UnityEngine;

public enum SoundCue
{
    PlayerStep, GhostStep, GhostLoop, HuntStart, HuntEnd, DoorOpen, DoorClose, Throw, Impact,
    HeavyImpact, CabinetClose, FlashlightToggle, MechanicalSwitch, WritingScratch, MapPageClick,
    InventoryClick, CameraTune, MonitorShutdown, MonitorFan, CarPass, ExtractionConfirm, GhostAttack,
    ArchiveOutdoorAmbience, ArchiveIndoorAmbience, ArchiveBasementAmbience,
    OutdoorStep, HardFloorStep,
    WoodRunningStep, HardRunningStep, OutdoorRunningStep, GhostRunningStep, SoftImpact
}

[CreateAssetMenu(menuName = "Phasma/Audio Profile", fileName = "PrototypeAudio")]
public class PrototypeAudioProfile : ScriptableObject
{
    [Serializable]
    private sealed class CueVariation
    {
        public SoundCue cue;
        public AudioClip[] clips;
    }

    [SerializeField] private AudioClip playerStep, ghostStep, ghostLoop, huntStart, huntEnd, doorOpen, doorClose, itemThrow, impact;
    [SerializeField] private AudioClip[] playerStepVariations = Array.Empty<AudioClip>();
    [SerializeField] private CueVariation[] cueVariations = Array.Empty<CueVariation>();
    [SerializeField] private bool variedFoley;
    [SerializeField] private AudioClip heavyImpact, cabinetClose, flashlightToggle, mechanicalSwitch, writingScratch;
    [SerializeField] private AudioClip mapPageClick, inventoryClick, cameraTune, monitorShutdown, monitorFan, carPass;
    [SerializeField] private AudioClip extractionConfirm, ghostAttack;
    [SerializeField] private AudioClip archiveOutdoorAmbience, archiveIndoorAmbience, archiveBasementAmbience;
    [SerializeField] private Vector3 archiveAmbienceLevels = new Vector3(0.24f, 0.18f, 0.18f);
    [SerializeField, Range(0f, 1f)] private float masterVolume = 0.7f;
    [SerializeField, Range(0f, 1f)] private float ghostVoiceVolume = 0.45f;
    [SerializeField, Min(0.3f)] private float playerStride = 1.4f;
    [SerializeField, Min(0.3f)] private float ghostStride = 0.95f;
    [SerializeField, Min(1)] private int maxOneShotVoices = 12;
    [SerializeField, Min(0.1f)] private float minimumDistance = 1.2f;
    [SerializeField, Min(1f)] private float maximumDistance = 18f;
    public float MasterVolume => Mathf.Clamp01(masterVolume);
    public float GhostVoiceVolume => Mathf.Clamp01(ghostVoiceVolume);
    public bool VariedFoley => variedFoley;
    public float PlayerStride => Mathf.Max(0.3f, playerStride);
    internal IReadOnlyList<AudioClip> VariationsFor(SoundCue cue)
    {
        foreach (CueVariation group in cueVariations)
            if (group != null && group.cue == cue) return group.clips;
        return cue == SoundCue.PlayerStep ? playerStepVariations : null;
    }
    public float GhostStride => Mathf.Max(0.3f, ghostStride);
    public int MaxOneShotVoices => Mathf.Clamp(maxOneShotVoices, 1, 24);
    public float MinimumDistance => Mathf.Max(0.1f, minimumDistance);
    public float MaximumDistance => Mathf.Max(MinimumDistance + 0.1f, maximumDistance);
    public Vector3 ArchiveAmbienceLevels => archiveAmbienceLevels;
    public AudioClip Clip(SoundCue cue) => cue switch
    {
        SoundCue.PlayerStep => playerStep, SoundCue.GhostStep => ghostStep, SoundCue.GhostLoop => ghostLoop,
        SoundCue.HuntStart => huntStart, SoundCue.HuntEnd => huntEnd,
        SoundCue.DoorOpen => doorOpen, SoundCue.DoorClose => doorClose, SoundCue.Throw => itemThrow,
        SoundCue.Impact => impact,
        SoundCue.HeavyImpact => heavyImpact != null ? heavyImpact : impact,
        SoundCue.CabinetClose => cabinetClose != null ? cabinetClose : doorClose,
        SoundCue.FlashlightToggle => flashlightToggle,
        SoundCue.MechanicalSwitch => mechanicalSwitch,
        SoundCue.WritingScratch => writingScratch,
        SoundCue.MapPageClick => mapPageClick,
        SoundCue.InventoryClick => inventoryClick,
        SoundCue.CameraTune => cameraTune,
        SoundCue.MonitorShutdown => monitorShutdown,
        SoundCue.MonitorFan => monitorFan,
        SoundCue.CarPass => carPass,
        SoundCue.ExtractionConfirm => extractionConfirm,
        SoundCue.GhostAttack => ghostAttack,
        SoundCue.ArchiveOutdoorAmbience => archiveOutdoorAmbience,
        SoundCue.ArchiveIndoorAmbience => archiveIndoorAmbience,
        SoundCue.ArchiveBasementAmbience => archiveBasementAmbience,
        _ => null
    };
}

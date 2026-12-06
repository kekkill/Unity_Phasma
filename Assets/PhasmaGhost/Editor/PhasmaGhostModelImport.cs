using System;
using UnityEditor;
using UnityEngine;

internal sealed class PhasmaGhostModelImport : AssetPostprocessor
{
    private const string AssetRoot = "Assets/PhasmaGhost/";
    private const string IzlomModel = "Assets/Izlom/Resources/Izlom/Izlom.fbx";
    private const string InvestigatorModel = "Assets/PhasmaInvestigator/Resources/PhasmaInvestigator/Phasma_Investigator.fbx";

    private const string ArchiveMonsterModel = "Assets/ArchivePresentation/Experiment/Monster/Resources/ArchiveMonster/ArchiveMonster.fbx";

    public override uint GetVersion() => 5;

    private void OnPreprocessModel()
    {
        bool isInvestigator = assetPath == InvestigatorModel;
        if (!IsSkrutka && !IsIzlom && !IsArchiveMonster && !isInvestigator) return;

        var importer = (ModelImporter)assetImporter;
        importer.animationType = ModelImporterAnimationType.Generic;
        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importer.preserveHierarchy = true;
        if (IsIzlom || IsArchiveMonster) importer.optimizeGameObjects = false;
        importer.importAnimation = IsIzlom || IsArchiveMonster || IsSkrutkaClip || isInvestigator;
        importer.materialImportMode = isInvestigator ? ModelImporterMaterialImportMode.ImportStandard : ModelImporterMaterialImportMode.None;
        importer.addCollider = false;
        importer.importCameras = false;
        importer.importLights = false;
    }

    private void OnPostprocessAnimation(GameObject model, AnimationClip clip)
    {
        if (!IsSkrutkaClip && !IsIzlom && !IsArchiveMonster) return;
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = !IsIzlom ||
            !(clip.name.EndsWith("Grab_Lift", StringComparison.Ordinal) ||
              clip.name.EndsWith("Grab_Impact", StringComparison.Ordinal));
        AnimationUtility.SetAnimationClipSettings(clip, settings);
    }

    private bool IsSkrutka => assetPath.StartsWith(AssetRoot, StringComparison.Ordinal);
    private bool IsSkrutkaClip => IsSkrutka && assetPath.Contains("PhasmaGhost@");
    private bool IsIzlom => assetPath == IzlomModel;
    private bool IsArchiveMonster => assetPath == ArchiveMonsterModel;
}

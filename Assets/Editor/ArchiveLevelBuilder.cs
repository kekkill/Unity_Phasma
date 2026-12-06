using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ArchiveLevelBuilder
{
    private const string Menu = "Tools/PHASMA/Archive/Apply Room Layout";
    private const string LayoutPath =
        "Assets/ArchivePresentation/Experiment/Rooms/ArchiveRoomDressing.prefab";

    [MenuItem(Menu, true)]
    private static bool CanApply()
    {
        return !EditorApplication.isPlayingOrWillChangePlaymode &&
            SceneManager.GetActiveScene().name is "ArchiveExperiment" or "ArchiveInvestigation";
    }

    [MenuItem(Menu)]
    private static void Apply()
    {
        Scene scene = SceneManager.GetActiveScene();
        GameObject[] roots = scene.GetRootGameObjects();
        var layout = AssetDatabase.LoadAssetAtPath<GameObject>(LayoutPath);
        GameObject archive = Array.Find(roots, root => root.name == "Archive House - Blockout");
        Transform floor = archive != null ? archive.transform.Find("01 Ground Floor") : null;
        Transform bookcase = floor != null ? floor.Find("Reading room bookcase") : null;
        Transform shelf = floor != null ? floor.Find("Fixtures/Archive shelf A") : null;
        Transform anchors = layout != null ? layout.transform.Find("Furniture anchors") : null;
        Transform bookcaseAnchor = anchors != null ? anchors.Find("Reading room bookcase") : null;
        Transform shelfAnchor = anchors != null ? anchors.Find("Archive shelf A") : null;
        if (bookcase == null || shelf == null || bookcaseAnchor == null || shelfAnchor == null)
        {
            Debug.LogError("Archive layout needs its prefab, the reading bookcase and archive shelf A.");
            return;
        }

        GameObject dressing = Array.Find(roots,
            root => PrefabUtility.GetCorrespondingObjectFromSource(root) == layout);
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Apply Archive room layout");
        if (dressing == null)
        {
            dressing = (GameObject)PrefabUtility.InstantiatePrefab(layout, scene);
            Undo.RegisterCreatedObjectUndo(dressing, "Place Archive room dressing");
        }
        else
        {
            Place(dressing.transform, layout.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(dressing.transform);
        }

        Place(bookcase, bookcaseAnchor);
        Place(shelf, shelfAnchor);
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = dressing;
    }

    private static void Place(Transform item, Transform anchor)
    {
        Undo.RecordObject(item, "Place Archive furniture");
        item.SetLocalPositionAndRotation(anchor.localPosition, anchor.localRotation);
        item.localScale = anchor.localScale;
    }
}

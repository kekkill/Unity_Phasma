using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class ArchiveLightingBake
{
    private const string ScenePath = "Assets/Scenes/ArchiveExperiment.unity";
    private const string Output = "Assets/ArchivePresentation/Experiment/BakedLighting";

    [MenuItem("Phasma/Archive/Bake experimental lighting and occlusion")]
    public static void BakeOpenScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || SceneManager.sceneCount != 1 ||
            SceneManager.GetActiveScene().path != ScenePath)
            throw new InvalidOperationException("Open ArchiveExperiment alone in Edit Mode before baking.");

        Bake(SceneManager.GetActiveScene());
    }

    // Use with Unity batchmode and -executeMethod ArchiveLightingBake.RunBatch.
    public static void RunBatch()
    {
        Bake(EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single));
    }

    private static void Bake(Scene scene)
    {
        Transform house = FindRoot(scene, "Archive House - Blockout");
        Transform ground = house.Find("01 Ground Floor");
        Transform cellar = house.Find("00 Basement");
        var structural = new[]
        {
            ground.Find("Floor slabs"), ground.Find("Walls and door headers"), ground.Find("Roof slabs"),
            cellar.Find("Floor slabs"), cellar.Find("Walls and door headers"), cellar.Find("Ceiling infill"),
            house.Find("Stairs A and B")
        };
        var meshes = new List<MeshRenderer>();
        var imports = new HashSet<string>();
        foreach (Transform group in structural)
        {
            foreach (MeshRenderer piece in group.GetComponentsInChildren<MeshRenderer>())
            {
                if (!piece.enabled || !piece.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) continue;
                meshes.Add(piece);
                string path = AssetDatabase.GetAssetPath(filter.sharedMesh);
                if (path.StartsWith("Assets/", StringComparison.Ordinal)) imports.Add(path);
            }
        }

        foreach (string model in imports)
        {
            if (AssetImporter.GetAtPath(model) is not ModelImporter importer || importer.generateSecondaryUV) continue;
            importer.generateSecondaryUV = true;
            importer.SaveAndReimport();
        }

        foreach (MeshRenderer piece in meshes)
        {
            GameObject target = piece.gameObject;
            StaticEditorFlags flags = StaticEditorFlags.ContributeGI | StaticEditorFlags.OccludeeStatic |
                StaticEditorFlags.ReflectionProbeStatic;
            if (piece.name.Contains("wall", StringComparison.OrdinalIgnoreCase) || IsSlab(piece.transform))
                flags |= StaticEditorFlags.OccluderStatic;
            GameObjectUtility.SetStaticEditorFlags(target, GameObjectUtility.GetStaticEditorFlags(target) | flags);
        }

        // Only the two permanent safe-room fixtures contribute lightmaps. Switchable and set-piece lights stay realtime.
        ground.Find("SafeAreaLight").GetComponent<Light>().lightmapBakeType = LightmapBakeType.Mixed;
        Light fill = Array.Find(ground.GetComponentsInChildren<Light>(), light => light.name == "Workroom room fill");
        if (fill == null) throw new InvalidOperationException("The permanent workroom fill is missing from ArchiveExperiment.");
        fill.lightmapBakeType = LightmapBakeType.Mixed;

        if (!AssetDatabase.IsValidFolder(Output))
            AssetDatabase.CreateFolder("Assets/ArchivePresentation/Experiment", "BakedLighting");
        string settingsPath = Output + "/ArchiveLighting.asset";
        var settings = AssetDatabase.LoadAssetAtPath<LightingSettings>(settingsPath);
        if (settings == null)
        {
            settings = new LightingSettings();
            AssetDatabase.CreateAsset(settings, settingsPath);
        }
        settings.bakedGI = true;
        settings.realtimeGI = false;
        settings.mixedBakeMode = MixedLightingMode.IndirectOnly;
        settings.lightmapper = LightingSettings.Lightmapper.ProgressiveCPU;
        settings.lightmapResolution = 15f;
        settings.lightmapMaxSize = 1024;
        settings.directSampleCount = 32;
        settings.indirectSampleCount = 96;
        settings.environmentSampleCount = 48;
        settings.maxBounces = 2;
        EditorUtility.SetDirty(settings);
        Lightmapping.lightingSettings = settings;

        Transform probes = house.Find("Archive reflection probes");
        if (probes == null)
        {
            probes = new GameObject("Archive reflection probes").transform;
            probes.SetParent(house, false);
        }
        ReflectionProbe[] reflections =
        {
            PlaceProbe(probes, "Workroom", new Vector3(20.3f, 1.35f, 2.45f), new Vector3(4.6f, 2.7f, 5.2f)),
            PlaceProbe(probes, "Reading room", new Vector3(-5.4f, 1.33f, 6.1f), new Vector3(10f, 2.6f, 5.2f)),
            PlaceProbe(probes, "Basement crossing", new Vector3(4.8f, -1.65f, 9.84f), new Vector3(13f, 2.7f, 3f))
        };

        EditorSceneManager.MarkSceneDirty(scene);
        Save(scene);
        if (!Lightmapping.Bake()) throw new InvalidOperationException("Unity did not complete lightmap baking.");
        foreach (ReflectionProbe probe in reflections)
        {
            string path = Output + "/" + probe.name + ".exr";
            if (!Lightmapping.BakeReflectionProbe(probe, path))
                throw new InvalidOperationException("Unity did not bake reflection probe " + probe.name);
            AssetDatabase.ImportAsset(path);
            probe.bakedTexture = AssetDatabase.LoadAssetAtPath<Texture>(path);
            if (probe.bakedTexture == null)
                throw new InvalidOperationException("Unity did not import reflection probe " + probe.name);
        }

        StaticOcclusionCulling.smallestOccluder = 2.1f;
        StaticOcclusionCulling.smallestHole = 0.35f;
        if (!StaticOcclusionCulling.Compute()) throw new InvalidOperationException("Unity did not complete occlusion baking.");
        Save(scene);
        Debug.Log("Archive experiment lightmaps, three reflection probes and occlusion baked.");
    }

    private static Transform FindRoot(Scene scene, string name)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.name == name) return root.transform;
        throw new InvalidOperationException("Expected scene root: " + name);
    }

    private static bool IsSlab(Transform t)
    {
        string group = t.parent.name;
        return group == "Floor slabs" || group == "Roof slabs" || group == "Ceiling infill";
    }

    private static ReflectionProbe PlaceProbe(Transform parent, string label, Vector3 position, Vector3 size)
    {
        Transform node = parent.Find(label);
        if (node == null)
        {
            node = new GameObject(label).transform;
            node.SetParent(parent, false);
        }
        if (!node.TryGetComponent(out ReflectionProbe probe)) probe = node.gameObject.AddComponent<ReflectionProbe>();
        node.position = position;
        probe.mode = ReflectionProbeMode.Baked;
        probe.size = size;
        probe.boxProjection = true;
        probe.resolution = 128;
        probe.intensity = 0.38f;
        probe.farClipPlane = 32f;
        return probe;
    }

    private static void Save(Scene scene)
    {
        if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("ArchiveExperiment could not be saved.");
        AssetDatabase.SaveAssets();
    }
}

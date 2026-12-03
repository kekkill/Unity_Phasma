using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;

// Owns a render-only copy of the selected ghost rig and its temporary materials.
internal sealed class GhostManifestationView : IDisposable
{
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private static readonly int Cutoff = Shader.PropertyToID("_Cutoff");
    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    private static readonly string[] TextureProperties = { "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap" };
    private static readonly string[] SurfaceProperties = { "_Cull", "_BumpScale", "_Metallic", "_Smoothness", "_OcclusionStrength" };

    private sealed class Surface
    {
        public readonly Material Material;
        public readonly Color Color;
        public readonly float AlphaCutoff;

        public Surface(Material source, Material template)
        {
            Color = source.GetColor(BaseColor);
            AlphaCutoff = source.IsKeywordEnabled("_ALPHATEST_ON") ? source.GetFloat(Cutoff) : 0f;
            Material = new Material(template);
            foreach (string property in TextureProperties)
            {
                Material.SetTexture(property, source.GetTexture(property));
                Material.SetTextureScale(property, source.GetTextureScale(property));
                Material.SetTextureOffset(property, source.GetTextureOffset(property));
            }
            foreach (string property in SurfaceProperties) Material.SetFloat(property, source.GetFloat(property));
        }

        public void SetOpacity(float opacity, bool shadow)
        {
            Color tint = shadow ? Color * 0.095f : Color;
            tint.a = Color.a * opacity;
            Material.SetColor(BaseColor, tint);
            Material.SetFloat(Cutoff, AlphaCutoff * opacity);
            Material.SetColor(EmissionColor, shadow ? new Color(0.009f, 0.012f, 0.017f) : new Color(0.005f, 0.007f, 0.01f));
        }
    }

    private readonly GameObject root;
    private readonly Dictionary<Material, Surface> materials = new();
    private readonly Light glow;
    private readonly float runClipSpeed;
    private PlayableGraph graph;
    private AnimationMixerPlayable mixer;
    private AnimationClipPlayable idle;
    private AnimationClipPlayable run;
    private bool shadow;
    private float lastOpacity;

    public Transform Transform => root.transform;
    public bool IsReady => graph.IsValid() && materials.Count > 0;

    public GhostManifestationView(Transform owner, GhostModelVisual source, Material surfaceTemplate)
    {
        root = new GameObject("Ghost manifestation visual");
        root.transform.SetParent(owner, false);
        root.SetActive(false);
        GameObject body = source.CreateVisualBody(root.transform);
        if (body == null || source.IdleClip == null || source.RunClip == null) return;

        foreach (Collider collider in body.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        foreach (Renderer piece in body.GetComponentsInChildren<Renderer>(true))
        {
            Material[] slots = piece.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                Material original = slots[i];
                if (original == null || !original.HasProperty(BaseColor)) continue;
                if (!materials.TryGetValue(original, out Surface surface))
                {
                    surface = new Surface(original, surfaceTemplate);
                    materials.Add(original, surface);
                }
                slots[i] = surface.Material;
            }
            piece.sharedMaterials = slots;
            piece.shadowCastingMode = ShadowCastingMode.Off;
        }

        if (!body.TryGetComponent(out Animator animator)) animator = body.AddComponent<Animator>();
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        runClipSpeed = source.RunClipSpeed;
        graph = PlayableGraph.Create("Ghost manifestation pose");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        mixer = AnimationMixerPlayable.Create(graph, 2);
        idle = AnimationClipPlayable.Create(graph, source.IdleClip);
        run = AnimationClipPlayable.Create(graph, source.RunClip);
        graph.Connect(idle, 0, mixer, 0);
        graph.Connect(run, 0, mixer, 1);
        AnimationPlayableOutput.Create(graph, "Manifestation bones", animator).SetSourcePlayable(mixer);

        var bulb = new GameObject("Manifestation light");
        bulb.transform.SetParent(root.transform, false);
        glow = bulb.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = new Color(0.65f, 0.75f, 0.88f);
        glow.range = 3.2f;
        glow.shadows = LightShadows.None;
    }

    public void Show(Vector3 point, Quaternion rotation, bool isShadow)
    {
        shadow = isShadow;
        lastOpacity = -1f;
        root.transform.SetPositionAndRotation(point, rotation);
        root.SetActive(true);
        idle.SetTime(0d);
        run.SetTime(0d);
        mixer.SetInputWeight(0, 1f);
        mixer.SetInputWeight(1, 0f);
        glow.transform.localPosition = new Vector3(0f, 1.15f, shadow ? -0.75f : 0.65f);
        SetOpacity(1f, shadow ? 0.16f : 0.42f);
        graph.Play();
        graph.Evaluate(0f);
    }

    public void SetMotion(float speed, float dt)
    {
        float weight = Mathf.MoveTowards(mixer.GetInputWeight(1), speed > 0.1f ? 1f : 0f, dt * 7f);
        mixer.SetInputWeight(0, 1f - weight);
        mixer.SetInputWeight(1, weight);
        run.SetSpeed(Mathf.Clamp(speed / runClipSpeed, 0.45f, 2.8f));
    }

    public void SetOpacity(float opacity, float intensity)
    {
        if (opacity != lastOpacity)
        {
            foreach (Surface material in materials.Values) material.SetOpacity(opacity, shadow);
            lastOpacity = opacity;
        }
        glow.intensity = intensity;
    }

    public void Hide()
    {
        if (graph.IsValid()) graph.Stop();
        if (root != null) root.SetActive(false);
    }

    public void Dispose()
    {
        if (graph.IsValid()) graph.Destroy();
        foreach (Surface material in materials.Values) UnityEngine.Object.Destroy(material.Material);
        if (root != null) UnityEngine.Object.Destroy(root);
    }
}

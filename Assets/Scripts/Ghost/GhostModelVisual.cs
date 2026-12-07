using System;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations;
using UnityEngine.Playables;

// The skinned body is presentation only. The NavMesh agent owns placement and travel.
[RequireComponent(typeof(GhostNavigation), typeof(GhostHuntController), typeof(GhostDebugVisual))]
public sealed class GhostModelVisual : MonoBehaviour
{
    private enum Appearance { Skrutka = 0, Izlom = 1, Random = 2, ArchiveMonster = 3 }

    [SerializeField, Tooltip("Select a visual for the next run, independent of the ghost type in the journal.")]
    private Appearance appearance;
    [SerializeField] private GhostAppearance izlomAppearance;
    [SerializeField] private GhostAppearance archiveMonsterAppearance;
    [SerializeField] private bool flickerDuringHunt;
    [SerializeField] private Material skin;
    [SerializeField] private Material clothes;
    [SerializeField] private Material shoes;
    [SerializeField] private Material eyes;
    [SerializeField] private Material hair;

    private const string ModelPath = "PhasmaGhost/PhasmaGhost";
    private const string ClipPath = "PhasmaGhost/Animations/PhasmaGhost@";
    private const float SkrutkaWalkClipSpeed = 0.99f / 1.55f;
    private const float SkrutkaChaseClipSpeed = 1.56f / 0.90f;
    private static readonly System.Random AppearanceRandom = new System.Random();

    private GameObject instance;
    private Renderer[] bodyRenderers;
    private bool? bodyVisible;
    private bool wasInActiveHunt, flickerVisible;
    private float nextFlicker;
    private readonly System.Random flickerRandom = new System.Random();
    private GameObject modelPrefab;
    private Material modelMaterial;
    internal AnimationClip IdleClip { get; private set; }
    internal AnimationClip RunClip { get; private set; }
    internal float RunClipSpeed { get; private set; }
    private NavMeshAgent agent;
    private GhostHuntController hunt;
    private GhostDebugVisual fallback;
    private bool fallbackWasEnabled;
    private PlayableGraph graph;
    private AnimationMixerPlayable mixer;
    private AnimationClipPlayable walk;
    private AnimationClipPlayable chase;
    private AnimationClipPlayable grabLift, grabImpact;
    private AnimationClip liftClip, impactClip;
    private Transform gripSocket, headBone;
    private Animator modelAnimator;
    private bool authoredAttack;
    private int liftSlot = -1, impactSlot = -1;
    private Vector3 stagingOrigin, stagingOffset;
    private float walkClipSpeed;
    private float chaseClipSpeed;
    private float walkRate = 1f;
    private float chaseRate = 1f;
    private Transform rightUpperArm, rightForearm, rightHand;
    private Transform leftUpperArm, leftForearm, leftHand;
    private Vector3 attackContact;
    private float attackReach;
    private bool grabPose;

    private void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        hunt = GetComponent<GhostHuntController>();
        fallback = GetComponent<GhostDebugVisual>();
        fallbackWasEnabled = fallback.enabled;

        if (appearance == Appearance.ArchiveMonster)
        {
            if (TryShowAppearance(archiveMonsterAppearance, "Archive Monster")) return;
            Debug.LogWarning("GhostModelVisual: Archive Monster is missing its model or clips. Using Izlom.", this);
        }

        bool useIzlom = appearance is Appearance.Izlom or Appearance.ArchiveMonster ||
            (appearance == Appearance.Random && AppearanceRandom.Next(2) == 0);
        if (useIzlom)
        {
            if (TryShowAppearance(izlomAppearance, "Izlom")) return;
            Debug.LogWarning("GhostModelVisual: Izlom asset or its locomotion clips are missing. Using Skrutka.", this);
        }

        var model = Resources.Load<GameObject>(ModelPath);
        var idleClip = LoadClip("Idle");
        var walkClip = LoadClip("Walk_InPlace");
        var chaseClip = LoadClip("Chase_InPlace");
        if (model == null || idleClip == null || walkClip == null || chaseClip == null)
        {
            Debug.LogWarning("GhostModelVisual: model or locomotion clip missing.", this);
            return;
        }

        ShowAppearance(model, "Phasma Ghost", idleClip, walkClip, SkrutkaWalkClipSpeed, chaseClip, SkrutkaChaseClipSpeed);
    }

    private bool TryShowAppearance(GhostAppearance settings, string instanceName)
    {
        if (settings == null || settings.Material == null ||
            string.IsNullOrEmpty(settings.ModelResource)) return false;

        string path = settings.ModelResource;
        var model = Resources.Load<GameObject>(path);
        if (model == null) return false;

        AnimationClip idleClip = null;
        AnimationClip walkClip = null;
        AnimationClip chaseClip = null;
        liftClip = impactClip = null;
        foreach (var clip in Resources.LoadAll<AnimationClip>(path))
        {
            if (clip.name.StartsWith("__preview__", StringComparison.Ordinal)) continue;
            if (clip.name.EndsWith("Idle", StringComparison.Ordinal)) idleClip = clip;
            if (clip.name.EndsWith("Walk_InPlace", StringComparison.Ordinal)) walkClip = clip;
            if (clip.name.EndsWith("Chase_InPlace", StringComparison.Ordinal)) chaseClip = clip;
            if (clip.name.EndsWith("Grab_Lift", StringComparison.Ordinal)) liftClip = clip;
            if (clip.name.EndsWith("Grab_Impact", StringComparison.Ordinal)) impactClip = clip;
        }

        if (idleClip == null || walkClip == null) return false;
        ShowAppearance(model, instanceName, idleClip, walkClip, settings.WalkSpeed,
            chaseClip, settings.ChaseSpeed, settings.Material);
        return true;
    }

    private void ShowAppearance(GameObject model, string instanceName, AnimationClip idleClip,
        AnimationClip walkClip, float authoredWalkSpeed, AnimationClip chaseClip, float authoredChaseSpeed,
        Material sharedMaterial = null)
    {
        modelPrefab = model;
        modelMaterial = sharedMaterial;
        IdleClip = idleClip;
        RunClip = chaseClip != null ? chaseClip : walkClip;
        RunClipSpeed = Mathf.Max(0.01f, chaseClip != null ? authoredChaseSpeed : authoredWalkSpeed);
        instance = CreateVisualBody(transform);
        bodyRenderers = instance.GetComponentsInChildren<Renderer>(true);
        instance.name = instanceName;
        instance.transform.localPosition = Vector3.down * GetComponent<GhostNavigation>().StandingOffset;
        Transform[] bones = instance.GetComponentsInChildren<Transform>(true);
        Transform FindBone(string first, string second) =>
            Array.Find(bones, bone => bone.name == first || bone.name == second);
        rightUpperArm = FindBone("RightArm", "UpperArm.R");
        rightForearm = FindBone("RightForeArm", "Forearm.R");
        rightHand = FindBone("RightHand", "Hand.R");
        leftUpperArm = FindBone("LeftArm", "UpperArm.L");
        leftForearm = FindBone("LeftForeArm", "Forearm.L");
        leftHand = FindBone("LeftHand", "Hand.L");
        gripSocket = FindBone("Grip_R", "Grip_R");
        headBone = FindBone("Head", "Head");
        walkClipSpeed = Mathf.Max(0.01f, authoredWalkSpeed);
        chaseClipSpeed = Mathf.Max(0.01f, authoredChaseSpeed);

        if (!instance.TryGetComponent(out Animator animator))
            animator = instance.AddComponent<Animator>();
        modelAnimator = animator;
        animator.applyRootMotion = false;
        animator.cullingMode = flickerDuringHunt ? AnimatorCullingMode.AlwaysAnimate : AnimatorCullingMode.CullUpdateTransforms;

        graph = PlayableGraph.Create("Phasma Ghost Locomotion");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        int locomotionSlots = chaseClip != null ? 3 : 2;
        bool hasGrab = liftClip != null && impactClip != null && gripSocket != null;
        mixer = AnimationMixerPlayable.Create(graph, locomotionSlots + (hasGrab ? 2 : 0));
        Mix(idleClip, 0);
        walk = Mix(walkClip, 1);
        if (chaseClip != null) chase = Mix(chaseClip, 2);
        if (hasGrab)
        {
            liftSlot = locomotionSlots;
            impactSlot = locomotionSlots + 1;
            grabLift = Mix(liftClip, liftSlot);
            grabImpact = Mix(impactClip, impactSlot);
            grabLift.SetSpeed(0);
            grabImpact.SetSpeed(0);
        }
        mixer.SetInputWeight(0, 1f);
        var output = AnimationPlayableOutput.Create(graph, "Ghost bones", animator);
        output.SetSourcePlayable(mixer);
        ShowModel();
    }

    private static AnimationClip LoadClip(string name)
    {
        foreach (var clip in Resources.LoadAll<AnimationClip>(ClipPath + name))
            if (!clip.name.StartsWith("__preview__", StringComparison.Ordinal)) return clip;
        return null;
    }

    private AnimationClipPlayable Mix(AnimationClip clip, int slot)
    {
        var playable = AnimationClipPlayable.Create(graph, clip);
        graph.Connect(playable, 0, mixer, slot);
        return playable;
    }

    private void Update()
    {
        if (!graph.IsValid()) return;
        UpdateBodyVisibility();
        if (authoredAttack) return;
        Vector3 velocity = agent.enabled && agent.isOnNavMesh ? agent.velocity : Vector3.zero;
        velocity.y = 0f;
        float speed = velocity.magnitude;
        bool hasChase = chase.IsValid();
        int activeSlot = 0;
        if (speed >= 0.08f) activeSlot = hasChase && hunt.IsHunting ? 2 : 1;
        float blend = 1f - Mathf.Exp(-10f * Time.deltaTime);
        for (int slot = 0; slot < mixer.GetInputCount(); slot++)
        {
            float targetWeight = slot == activeSlot ? 1f : 0f;
            mixer.SetInputWeight(slot, Mathf.Lerp(mixer.GetInputWeight(slot), targetWeight, blend));
        }

        walkRate = Mathf.Lerp(walkRate, Mathf.Clamp(speed / walkClipSpeed, 0.2f, 3.2f), blend);
        walk.SetSpeed(walkRate);
        if (hasChase)
        {
            chaseRate = Mathf.Lerp(chaseRate, Mathf.Clamp(speed / chaseClipSpeed, 0.2f, 3.2f), blend);
            chase.SetSpeed(chaseRate);
        }
    }

    internal GameObject CreateVisualBody(Transform parent)
    {
        if (modelPrefab == null) return null;
        GameObject body = Instantiate(modelPrefab, parent, false);
        foreach (var piece in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            Material material = modelMaterial ?? (piece.name switch
            {
                "Skin" => skin,
                "Jacket_and_Jeans" => clothes,
                "Trail_Shoes" => shoes,
                "Eyes" => eyes,
                "Hair_Cards" => hair,
                _ => null
            });
            if (material != null) piece.sharedMaterial = material;
        }
        return body;
    }

    internal void PoseAttack(Vector3 contact, float reach, bool grab)
    {
        attackContact = contact;
        attackReach = reach;
        grabPose = grab;
    }

    internal void ClearAttackPose()
    {
        attackReach = 0f;
        if (authoredAttack)
        {
            authoredAttack = false;
            instance.transform.localPosition = stagingOrigin;
            modelAnimator.cullingMode = flickerDuringHunt ? AnimatorCullingMode.AlwaysAnimate : AnimatorCullingMode.CullUpdateTransforms;
            mixer.SetInputWeight(liftSlot, 0f);
            mixer.SetInputWeight(impactSlot, 0f);
            mixer.SetInputWeight(0, 1f);
        }
        if (instance != null) instance.transform.localRotation = Quaternion.identity;
    }

    internal bool TryBeginGrab(Vector3 target, float contactTime, out Vector3 gripAtContact)
    {
        gripAtContact = default;
        if (!graph.IsValid() || liftSlot < 0 || !isActiveAndEnabled) return false;
        Transform visual = instance.transform;
        Vector3 facing = Vector3.ProjectOnPlane(target - visual.position, Vector3.up);
        if (facing.sqrMagnitude < 0.0001f) return false;

        authoredAttack = true;
        if (flickerDuringHunt) SetBodyVisible(true);
        stagingOrigin = visual.localPosition;
        visual.rotation = Quaternion.LookRotation(facing);
        modelAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        SampleGrab(grabLift, liftSlot, contactTime);
        gripAtContact = gripSocket.position;
        // Move only the render rig. Navigation keeps its authoritative position throughout the attack.
        stagingOffset = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(target - gripAtContact, Vector3.up), 0.67f);
        gripAtContact += stagingOffset;
        SampleGrab(grabLift, liftSlot, 0f);
        return true;
    }

    internal void PoseGrab(float time, float contactTime, out Vector3 grip, out Vector3 gaze)
    {
        instance.transform.position = transform.TransformPoint(stagingOrigin) +
            stagingOffset * Mathf.SmoothStep(0f, 1f, time / contactTime);
        if (time < liftClip.length) SampleGrab(grabLift, liftSlot, time);
        else SampleGrab(grabImpact, impactSlot, Mathf.Min(time - liftClip.length, impactClip.length));
        grip = gripSocket.position;
        gaze = headBone != null ? headBone.position : instance.transform.position + Vector3.up * 1.35f;
    }

    private void SampleGrab(AnimationClipPlayable playable, int activeSlot, float time)
    {
        for (int i = 0; i < mixer.GetInputCount(); i++)
            mixer.SetInputWeight(i, i == activeSlot ? 1f : 0f);
        playable.SetTime(time);
        graph.Evaluate(0f);
    }

    private void LateUpdate()
    {
        if (attackReach <= 0f || instance == null) return;
        Transform body = instance.transform;
        Vector3 facing = Vector3.ProjectOnPlane(attackContact - body.position, Vector3.up);
        if (facing.sqrMagnitude > 0.001f)
            body.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(facing), attackReach);
        if (rightUpperArm != null && rightForearm != null && rightHand != null)
            TwoBonePose.Reach(rightUpperArm, rightForearm, rightHand,
                Vector3.Lerp(rightHand.position, attackContact + body.right * 0.05f, attackReach),
                body.right - body.up, body);
        if (grabPose && leftUpperArm != null && leftForearm != null && leftHand != null)
            TwoBonePose.Reach(leftUpperArm, leftForearm, leftHand,
                Vector3.Lerp(leftHand.position, attackContact - body.right * 0.16f - body.up * 0.17f, attackReach),
                -body.right - body.up, body);
    }

    private void ShowModel()
    {
        fallback.enabled = false;
        instance.SetActive(true);
        UpdateBodyVisibility();
        graph.Play();
    }

    private void UpdateBodyVisibility()
    {
        if (!flickerDuringHunt) return;
        bool activeHunt = hunt.Phase == HuntPhase.Active;
        if (activeHunt && (!wasInActiveHunt || Time.time >= nextFlicker))
        {
            flickerVisible = !wasInActiveHunt || !flickerVisible;
            float interval = flickerVisible
                ? Mathf.Lerp(0.13f, 0.39f, (float)flickerRandom.NextDouble())
                : Mathf.Lerp(0.17f, 0.69f, (float)flickerRandom.NextDouble());
            nextFlicker = Time.time + interval;
        }
        wasInActiveHunt = activeHunt;
        SetBodyVisible(authoredAttack || attackReach > 0f || (activeHunt && flickerVisible));
    }

    private void SetBodyVisible(bool visible)
    {
        if (bodyVisible == visible) return;
        bodyVisible = visible;
        foreach (Renderer renderer in bodyRenderers)
            if (renderer != null) renderer.forceRenderingOff = !visible;
    }

    private void OnEnable()
    {
        if (graph.IsValid()) ShowModel();
    }

    private void OnDisable()
    {
        if (!graph.IsValid()) return;
        wasInActiveHunt = false;
        graph.Stop();
        instance.SetActive(false);
        if (fallback != null) fallback.enabled = fallbackWasEnabled;
    }

    private void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
        if (instance != null) Destroy(instance);
    }
}

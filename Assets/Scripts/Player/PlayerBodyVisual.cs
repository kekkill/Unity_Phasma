using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;

[RequireComponent(typeof(CharacterController), typeof(PlayerCrouch))]
public sealed class PlayerBodyVisual : MonoBehaviour
{
    [SerializeField] private Camera viewCamera;

    internal const string ModelResource = "PhasmaInvestigator/Phasma_Investigator";
    private const float EyeClearance = 0.025f;

    private enum Grip { Torch, Flashlight, Round, Controls, Flat }

    private readonly struct Limb
    {
        public readonly Transform Upper, Lower, End;
        public bool IsValid => Upper != null && Lower != null && End != null;

        public Limb(Transform upper, Transform lower, Transform end)
        {
            Upper = upper;
            Lower = lower;
            End = end;
        }
    }

    private readonly List<(Transform Bone, Quaternion RestRotation, bool IsIndex)> fingers = new();
    private readonly List<(Transform Bone, Quaternion RestRotation)> leftFingers = new();
    private CharacterController capsule;
    private PlayerCrouch crouch;
    private PlayerMovement movement;
    private PlayerLifeState life;
    private PlayerItemHolder holder;
    private Transform holdPoint;
    private Vector3 originalHoldPosition;
    private Quaternion originalHoldRotation;
    private GameObject instance;
    private PlayableGraph graph;
    private AnimationMixerPlayable poseMixer;
    private Transform eyePoint, hips, deviceSocket;
    private Limb leftArm, rightArm, leftLeg, rightLeg;
    private Quaternion? leftPalmBasis, rightPalmBasis;
    private Quaternion leftWristRest, rightWristRest;
    private Vector3 gaitVelocity;
    private float gaitPhase;
    private PickupItem displayedItem;
    private Grip grip;
    private Renderer[] hiddenItemRenderers;
    private bool[] originalForceRenderingOff;
    private int originalCameraMask;
    private float originalNearClip;
    private int headLayer;
    private Transform leftHandle, rightHandle;
    private float handleReach;
    private Transform journalLeft, journalRight;
    private float journalReach;
    private bool thresholdStep, stepAnchored;
    private Vector3 supportAnkle, steppingAnkle, thresholdToe;
    private float thresholdStepProgress, thresholdStepBlend;

    public void ReachForDoorHandles(Transform left, Transform right, float reach)
    {
        leftHandle = left;
        rightHandle = right;
        handleReach = Mathf.Clamp01(reach);
    }

    internal void HoldJournal(Transform left, Transform right, float reach)
    {
        journalLeft = left;
        journalRight = right;
        journalReach = Mathf.Clamp01(reach);
    }

    public void PoseThresholdStep(Vector3 nextFoot, float progress, float blend)
    {
        thresholdStep = true;
        thresholdToe = nextFoot;
        thresholdStepProgress = Mathf.Clamp01(progress);
        thresholdStepBlend = Mathf.Clamp01(blend);
    }

    public void EndThresholdStep()
    {
        thresholdStep = false;
        stepAnchored = false;
        ResetGait();
    }

    private void Start()
    {
        if (viewCamera == null) return;
        var model = Resources.Load<GameObject>(ModelResource);
        AnimationClip standing = null;
        AnimationClip crouching = null;
        foreach (var clip in Resources.LoadAll<AnimationClip>(ModelResource))
        {
            if (clip.name.StartsWith("__preview__", StringComparison.Ordinal)) continue;
            if (clip.name.EndsWith("Stand_LookDown", StringComparison.Ordinal)) standing = clip;
            if (clip.name.EndsWith("Crouch_LookDown", StringComparison.Ordinal)) crouching = clip;
        }
        if (model == null || standing == null || crouching == null)
        {
            Debug.LogWarning("PlayerBodyVisual: investigator model or body poses are missing.", this);
            return;
        }

        capsule = GetComponent<CharacterController>();
        crouch = GetComponent<PlayerCrouch>();
        movement = GetComponent<PlayerMovement>();
        life = GetComponent<PlayerLifeState>();
        holder = GetComponent<PlayerItemHolder>();
        holdPoint = holder != null ? holder.HoldPoint : null;
        if (holdPoint != null)
        {
            originalHoldPosition = holdPoint.localPosition;
            originalHoldRotation = holdPoint.localRotation;
        }

        instance = Instantiate(model, transform, false);
        instance.name = "Phasma Investigator";
        headLayer = LayerMask.NameToLayer("PlayerHead");
        foreach (var renderer in instance.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            // The imported clip bounds do not cover all wrist positions reached by runtime IK.
            if (renderer.name == "Hands_and_Neck") renderer.updateWhenOffscreen = true;
            if (renderer.name != "Head") continue;
            if (headLayer >= 0) renderer.gameObject.layer = headLayer;
            else renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }

        var bones = instance.GetComponentsInChildren<Transform>();
        Transform FindBone(string name) => Array.Find(bones, bone => bone.name == name);
        eyePoint = FindBone("EyePoint");
        hips = FindBone("Hips");
        deviceSocket = FindBone("Socket_Device_R");
        leftArm = new Limb(FindBone("LeftArm"), FindBone("LeftForeArm"), FindBone("LeftHand"));
        rightArm = new Limb(FindBone("RightArm"), FindBone("RightForeArm"), FindBone("RightHand"));
        leftLeg = new Limb(FindBone("LeftUpLeg"), FindBone("LeftLeg"), FindBone("LeftFoot"));
        rightLeg = new Limb(FindBone("RightUpLeg"), FindBone("RightLeg"), FindBone("RightFoot"));
        leftPalmBasis = ReadPalmBasis(leftArm, "Left", FindBone);
        rightPalmBasis = ReadPalmBasis(rightArm, "Right", FindBone);
        if (leftPalmBasis.HasValue) leftWristRest = leftArm.End.localRotation;
        if (rightPalmBasis.HasValue) rightWristRest = rightArm.End.localRotation;
        foreach (var bone in bones)
        {
            if (bone != leftArm.End && bone.name.StartsWith("LeftHand", StringComparison.Ordinal))
                leftFingers.Add((bone, bone.localRotation));
            if (bone == rightArm.End || !bone.name.StartsWith("RightHand", StringComparison.Ordinal)) continue;
            fingers.Add((bone, bone.localRotation, bone.name.StartsWith("RightHandIndex", StringComparison.Ordinal)));
        }

        if (!instance.TryGetComponent(out Animator animator)) animator = instance.AddComponent<Animator>();
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        graph = PlayableGraph.Create("Investigator body poses");
        graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        poseMixer = AnimationMixerPlayable.Create(graph, 2);
        AddPose(standing, 0);
        AddPose(crouching, 1);
        AnimationPlayableOutput.Create(graph, "Investigator body", animator).SetSourcePlayable(poseMixer);
        graph.Play();

        originalCameraMask = viewCamera.cullingMask;
        originalNearClip = viewCamera.nearClipPlane;
        SetView(true);
        LateUpdate();
    }

    private void AddPose(AnimationClip clip, int index)
    {
        var playable = AnimationClipPlayable.Create(graph, clip);
        playable.SetSpeed(0);
        playable.SetTime(0);
        graph.Connect(playable, 0, poseMixer, index);
    }

    private void LateUpdate()
    {
        if (!graph.IsValid()) return;
        bool visible = viewCamera.isActiveAndEnabled && (life == null || life.IsAlive);
        if (instance.activeSelf != visible) instance.SetActive(visible);

        PickupItem item = holder != null ? holder.CurrentItem : null;
        if (item != displayedItem)
        {
            RestoreItemRendering();
            displayedItem = item;
            if (item != null) grip = ResolveGrip(item);
        }
        ResetHoldPoint();
        if (!visible)
        {
            ResetGait();
            if (item != null && hiddenItemRenderers == null) HideItemRendering(item);
            return;
        }
        float posture = crouch.VisualAmount;
        poseMixer.SetInputWeight(0, 1f - posture);
        poseMixer.SetInputWeight(1, posture);
        graph.Evaluate(0);
        PositionBody();
        Vector3 gripSway = Vector3.zero, gripAngles = Vector3.zero;
        Vector3 armSwing = Vector3.zero;
        if (thresholdStep) AnimateThresholdStep();
        else armSwing = AnimateGait(posture, out gripSway, out gripAngles);
        bool holdingJournal = journalReach > 0f && journalLeft != null && journalRight != null;
        if (holdingJournal || (handleReach > 0f && leftHandle != null && rightHandle != null))
        {
            float reach = holdingJournal ? journalReach : handleReach;
            if (item != null && hiddenItemRenderers == null) HideItemRendering(item);
            ReachHandle(leftArm, leftPalmBasis, leftWristRest, holdingJournal ? journalLeft : leftHandle, posture, reach);
            ReachHandle(rightArm, rightPalmBasis, rightWristRest, holdingJournal ? journalRight : rightHandle, posture, reach);
            float leftCurl = (holdingJournal ? 16f : 33f) * reach;
            float rightCurl = (holdingJournal ? 12f : 33f) * reach;
            if (leftPalmBasis.HasValue)
            {
                Vector3 palm = -(leftArm.End.rotation * leftPalmBasis.Value * Vector3.up);
                foreach (var (bone, rest) in leftFingers) CurlContactFinger(bone, rest, palm, leftCurl, reach);
            }
            if (rightPalmBasis.HasValue)
            {
                Vector3 palm = -(rightArm.End.rotation * rightPalmBasis.Value * Vector3.up);
                foreach (var (bone, rest, _) in fingers) CurlContactFinger(bone, rest, palm, rightCurl, reach);
            }
            return;
        }
        RestoreItemRendering();
        RelaxArm(leftArm, leftPalmBasis, leftWristRest, posture, armSwing);
        if (item != null && holdPoint != null && deviceSocket != null && rightPalmBasis.HasValue)
        {
            float upwardPitch = Mathf.Max(0f, Vector3.Dot(viewCamera.transform.forward, transform.up));
            float inward = 0.02f + 0.09f * Mathf.InverseLerp(0.12f, 1f, upwardPitch);
            float raise = 0.115f + upwardPitch * (0.07f + 0.12f * (1f - upwardPitch));
            holdPoint.localPosition += gripSway + new Vector3(-inward, raise, 0f);
            holdPoint.localRotation = originalHoldRotation * Quaternion.Euler(gripAngles);
            AlignGrip(grip, rightPalmBasis.Value);
        }
        else
        {
            RelaxArm(rightArm, rightPalmBasis, rightWristRest, posture, -armSwing);
            foreach (var (bone, rest, _) in fingers)
                bone.localRotation = Quaternion.Slerp(rest, bone.localRotation, 0.1f);
        }
    }

    private static Quaternion? ReadPalmBasis(Limb limb, string side, Func<string, Transform> findBone)
    {
        Transform middle = findBone(side + "HandMiddle1");
        Transform index = findBone(side + "HandIndex1");
        Transform pinky = findBone(side + "HandPinky1");
        Transform thumb = findBone(side + "HandThumb2");
        if (!limb.IsValid || middle == null || index == null || pinky == null || thumb == null) return null;

        Transform wrist = limb.End;
        Vector3 knuckles = middle.position - wrist.position;
        Vector3 backOfHand = Vector3.Cross(knuckles, index.position - pinky.position);
        if (Vector3.Dot(backOfHand, thumb.position - wrist.position) > 0f) backOfHand = -backOfHand;
        return Quaternion.Inverse(wrist.rotation) * Quaternion.LookRotation(knuckles, backOfHand);
    }

    private void PositionBody()
    {
        Transform body = instance.transform;
        Vector3 feet = capsule.center - Vector3.up * (capsule.height * 0.5f);
        body.localPosition = feet;
        if (eyePoint == null) return;

        // The crouch pose leans forward. Move the mesh under the camera and keep its feet on the floor.
        float eyeZ = transform.InverseTransformPoint(eyePoint.position).z;
        float cameraZ = transform.InverseTransformPoint(viewCamera.transform.position).z;
        body.localPosition += Vector3.forward * (cameraZ - eyeZ - EyeClearance);
    }

    private Vector3 AnimateGait(float posture, out Vector3 gripSway, out Vector3 gripAngles)
    {
        Vector3 velocity = capsule.enabled && capsule.isGrounded
            ? transform.InverseTransformDirection(capsule.velocity) : Vector3.zero;
        velocity.y = 0f;
        if (velocity.sqrMagnitude < 0.01f) velocity = Vector3.zero;
        gaitVelocity = Vector3.MoveTowards(gaitVelocity, velocity, 18f * Time.deltaTime);
        float speed = gaitVelocity.magnitude;
        gripSway = Vector3.zero;
        gripAngles = Vector3.zero;
        if (speed < 0.01f)
        {
            ResetGait();
            return Vector3.zero;
        }

        float running = Mathf.InverseLerp(movement != null ? movement.WalkSpeed : 1.75f,
            movement != null ? movement.SprintSpeed : 6.5f, speed) * (1f - posture);
        Vector3 direction = gaitVelocity / speed;
        float cycleDistance = Mathf.Lerp(2.55f, 1.85f, posture) + 0.5f * running - Mathf.Abs(direction.x) * 0.25f;
        gaitPhase = Mathf.Repeat(gaitPhase + speed * Time.deltaTime / cycleDistance, 1f);
        float strength = Mathf.SmoothStep(0f, 1f, speed / 2f);
        float swing = Mathf.Cos(gaitPhase * 2f * Mathf.PI);
        float dip = 1f - swing * swing;

        if (hips != null && leftLeg.IsValid && rightLeg.IsValid)
        {
            // Side steps stay within the stance width so the feet do not cross.
            float forwardReach = 0.18f + 0.09f * running;
            Vector3 localReach = new(0.105f * direction.x, 0f, forwardReach * direction.z);
            Vector3 reach = transform.TransformDirection(localReach) * strength;
            float lift = (Mathf.Lerp(0.045f, 0.037f, posture) + 0.045f * running) * strength;
            float toeRoll = Mathf.Lerp(12f, 7f, posture) * direction.z * strength;
            float upright = (1f - posture) * strength;
            Vector3 leftAnkle = NeutralAnkle(leftLeg, upright) + StepOffset(gaitPhase, reach, lift, out float leftRoll);
            Vector3 rightAnkle = NeutralAnkle(rightLeg, upright) + StepOffset(Mathf.Repeat(gaitPhase + 0.5f, 1f), reach, lift, out float rightRoll);

            // Lower the hips only as far as needed to keep the step reachable.
            hips.position += transform.up * (0.012f * upright);
            float reachDrop = Mathf.Max(RequiredHipDrop(leftLeg, leftAnkle), RequiredHipDrop(rightLeg, rightAnkle));
            float crouchDip = posture * (0.018f + dip * 0.012f) * strength;
            hips.position -= transform.up * Mathf.Max(reachDrop, crouchDip);
            StepLeg(leftLeg, leftAnkle, toeRoll * leftRoll);
            StepLeg(rightLeg, rightAnkle, toeRoll * rightRoll);
        }

        float armReach = (Mathf.Lerp(0.046f, 0.022f, posture) + 0.052f * running) * strength;
        Vector3 swingDirection = new(0.25f * direction.x, 0.08f, direction.z);
        float heldMotion = (Mathf.Lerp(0.55f, 0.3f, posture) + 0.9f * running) * strength;
        gripSway = new Vector3(0.012f * swing, -0.014f * dip, 0.012f * direction.z * swing) * heldMotion;
        gripAngles = new Vector3(0.55f * dip, 0.45f * swing, 0.9f * swing) * heldMotion;
        return transform.TransformDirection(swingDirection) * (armReach * swing);
    }

    private void ResetHoldPoint()
    {
        if (holdPoint == null) return;
        holdPoint.localPosition = originalHoldPosition;
        holdPoint.localRotation = originalHoldRotation;
    }

    private Vector3 NeutralAnkle(Limb leg, float upright)
    {
        Vector3 ankle = leg.End.position;
        float aheadOfHip = Vector3.Dot(ankle - leg.Upper.position, transform.forward);
        return ankle - transform.forward * (0.6f * upright * aheadOfHip);
    }

    private void AnimateThresholdStep()
    {
        if (hips == null || !leftLeg.IsValid || !rightLeg.IsValid) return;
        if (!stepAnchored)
        {
            supportAnkle = leftLeg.End.position;
            steppingAnkle = rightLeg.End.position;
            stepAnchored = true;
        }

        float progress = thresholdStepProgress;
        Vector3 destination = new(thresholdToe.x, steppingAnkle.y, thresholdToe.z);
        float lift = Mathf.Sin(progress * Mathf.PI);
        Vector3 swing = Vector3.Lerp(steppingAnkle, destination, Mathf.SmoothStep(0f, 1f, progress))
            + transform.up * (0.18f * lift);
        Vector3 left = Vector3.Lerp(leftLeg.End.position, supportAnkle, thresholdStepBlend);
        Vector3 right = Vector3.Lerp(rightLeg.End.position, swing, thresholdStepBlend);
        float drop = Mathf.Max(RequiredHipDrop(leftLeg, left), RequiredHipDrop(rightLeg, right));
        hips.position -= transform.up * drop;
        StepLeg(leftLeg, left, 0f);
        StepLeg(rightLeg, right, -14f * lift * thresholdStepBlend);
    }

    private Vector3 StepOffset(float phase, Vector3 reach, float lift, out float roll)
    {
        // Match both halves at zero endpoint speed, with most of the counter-travel during support.
        float contact = Mathf.Min(1f, phase * 2f);
        float step = contact - Mathf.Sin(contact * 2f * Mathf.PI) / (2f * Mathf.PI);
        float recovery = Mathf.Max(0f, 2f * phase - 1f);
        float recoveryCosine = Mathf.Cos(recovery * Mathf.PI);
        float travel = phase < 0.5f ? 1f - 2f * step : -recoveryCosine;
        float elevation = Mathf.Sin(recovery * Mathf.PI);
        float lifted = elevation * elevation;
        roll = lifted * recoveryCosine;
        return reach * travel + transform.up * (lifted * lift);
    }

    private float RequiredHipDrop(Limb leg, Vector3 ankle)
    {
        Vector3 fromHip = ankle - leg.Upper.position;
        float down = -Vector3.Dot(fromHip, transform.up);
        float horizontal = Mathf.Max(0f, fromHip.sqrMagnitude - down * down);
        float reach = (Vector3.Distance(leg.Upper.position, leg.Lower.position) +
            Vector3.Distance(leg.Lower.position, leg.End.position)) * 0.995f;
        return Mathf.Max(0f, down - Mathf.Sqrt(Mathf.Max(0f, reach * reach - horizontal)));
    }

    private void StepLeg(Limb leg, Vector3 ankle, float toeRoll)
    {
        Quaternion soleRotation = Quaternion.AngleAxis(toeRoll, transform.right) * leg.End.rotation;
        Vector3 kneeDirection = transform.forward + Outward(leg) * 0.18f;
        MoveLimb(leg, ankle, kneeDirection, 0.995f);
        leg.End.rotation = soleRotation;
    }

    private void ResetGait()
    {
        gaitVelocity = Vector3.zero;
        gaitPhase = 0.25f;
    }

    private static Grip ResolveGrip(PickupItem item)
    {
        if (item.TryGetComponent<FlashlightItem>(out _)) return Grip.Torch;
        if (item.TryGetComponent<UVFlashlightItem>(out _)) return Grip.Flashlight;
        if (item.TryGetComponent<SaltContainer>(out _) || item.TryGetComponent<CrossItem>(out _)) return Grip.Round;
        if (item.TryGetComponent<GhostWritingBook>(out _) || item.TryGetComponent<MotionSensorItem>(out _)) return Grip.Flat;
        return Grip.Controls;
    }

    private void AlignGrip(Grip pose, Quaternion palmBasis)
    {
        Transform hand = rightArm.End;
        Vector3 socketOffset = Quaternion.Inverse(hand.rotation) * (deviceSocket.position - hand.position);
        float tilt = pose == Grip.Flat ? 0.26f : 0.55f;
        Vector3 knuckles = (holdPoint.forward - tilt * holdPoint.up).normalized;
        Vector3 backOfHand = holdPoint.up + holdPoint.right * (pose is Grip.Round or Grip.Flashlight or Grip.Torch ? 0.3f : 0.14f);
        Quaternion wristRotation = Quaternion.LookRotation(knuckles, backOfHand) * Quaternion.Inverse(palmBasis);
        float liftFromPalm = pose switch { Grip.Torch => 0.012f, Grip.Flashlight => 0.008f, Grip.Flat => 0.022f, _ => 0.032f };
        float forwardOffset = pose == Grip.Torch ? 0.045f : 0.055f;
        Vector3 itemOffset = holdPoint.forward * forwardOffset + holdPoint.up * liftFromPalm;
        MoveLimb(rightArm, holdPoint.position - wristRotation * socketOffset - itemOffset, ElbowDirection(rightArm));
        SetWrist(rightArm, palmBasis, rightWristRest, knuckles, backOfHand);
        holdPoint.position = deviceSocket.position + itemOffset;

        Vector3 palm = -(hand.rotation * palmBasis * Vector3.up);
        foreach (var (bone, rest, isIndex) in fingers)
        {
            float angle = pose switch
            {
                Grip.Torch or Grip.Flashlight => 29f,
                Grip.Round => 24f,
                Grip.Controls when isIndex => 10f,
                Grip.Flat => 9f,
                _ => 21f
            };
            CurlContactFinger(bone, rest, palm, angle, 0.8f);
        }
    }

    private void RelaxArm(Limb arm, Quaternion? palmBasis, Quaternion wristRest, float posture, Vector3 swing)
    {
        if (!palmBasis.HasValue) return;
        Vector3 outside = Outward(arm);
        Vector3 wristOffset = outside * 0.06f - transform.up * Mathf.Lerp(0.47f, 0.33f, posture)
            + transform.forward * Mathf.Lerp(0.10f, 0.33f, posture);
        MoveLimb(arm, arm.Upper.position + wristOffset + swing, ElbowDirection(arm));
        Vector3 knuckles = arm.End.position - arm.Lower.position;
        SetWrist(arm, palmBasis.Value, wristRest, knuckles, outside + transform.up * 0.18f);
    }

    private void ReachHandle(Limb arm, Quaternion? palmBasis, Quaternion wristRest, Transform handle, float posture, float reach)
    {
        if (!palmBasis.HasValue) return;
        RelaxArm(arm, palmBasis, wristRest, posture, Vector3.zero);
        Vector3 towardHandle = -handle.forward;
        Vector3 wristTarget = handle.position - towardHandle * 0.055f;
        MoveLimb(arm, Vector3.Lerp(arm.End.position, wristTarget, reach), ElbowDirection(arm));
        Vector3 wristForward = Vector3.Slerp(arm.End.position - arm.Lower.position, towardHandle, reach);
        Vector3 backOfHand = Vector3.Slerp(transform.up, handle.up, reach) + Outward(arm) * 0.22f;
        SetWrist(arm, palmBasis.Value, wristRest, wristForward, backOfHand);
    }

    private static void CurlContactFinger(Transform bone, Quaternion rest, Vector3 palm, float angle, float reach)
    {
        Quaternion relaxed = Quaternion.Slerp(bone.localRotation, rest, reach);
        bone.localRotation = rest;
        if (bone.childCount != 0 && !bone.name.Contains("Thumb"))
        {
            Vector3 direction = bone.GetChild(0).position - bone.position;
            Vector3 axis = Vector3.Cross(direction, palm);
            if (axis.sqrMagnitude > 0.000001f)
                bone.rotation = Quaternion.AngleAxis(angle, axis.normalized) * bone.rotation;
        }
        bone.localRotation = Quaternion.Slerp(relaxed, bone.localRotation, reach);
    }

    private static void SetWrist(Limb arm, Quaternion palmBasis, Quaternion wristRest, Vector3 knuckles, Vector3 backOfHand)
    {
        Vector3 forearm = (arm.End.position - arm.Lower.position).normalized;
        Vector3 direction = Vector3.RotateTowards(forearm, knuckles.normalized, 22f * Mathf.Deg2Rad, 0f);
        Quaternion wrist = Quaternion.LookRotation(direction, backOfHand) * Quaternion.Inverse(palmBasis);

        // Carry the palm's roll along the forearm while keeping both elbow and wrist positions fixed.
        Vector3 localForearm = Quaternion.Inverse(arm.Lower.rotation) * forearm;
        Quaternion neutralWristForearm = wrist * Quaternion.Inverse(wristRest);
        Quaternion alignment = Quaternion.FromToRotation(neutralWristForearm * localForearm, forearm);
        arm.Lower.rotation = alignment * neutralWristForearm;
        arm.End.rotation = wrist;
    }

    private Vector3 Outward(Limb limb) => transform.right * Mathf.Sign(Vector3.Dot(limb.Upper.position - transform.position, transform.right));

    private Vector3 ElbowDirection(Limb arm) => Outward(arm) * 0.55f - transform.up - transform.forward * 0.25f;

    private void MoveLimb(Limb limb, Vector3 target, Vector3 bendDirection, float extension = 0.98f) =>
        TwoBonePose.Reach(limb.Upper, limb.Lower, limb.End, target, bendDirection, transform, extension);

    private void HideItemRendering(PickupItem item)
    {
        hiddenItemRenderers = item.GetComponentsInChildren<Renderer>(true);
        originalForceRenderingOff = new bool[hiddenItemRenderers.Length];
        for (int i = 0; i < hiddenItemRenderers.Length; i++)
        {
            originalForceRenderingOff[i] = hiddenItemRenderers[i].forceRenderingOff;
            hiddenItemRenderers[i].forceRenderingOff = true;
        }
    }

    private void RestoreItemRendering()
    {
        if (hiddenItemRenderers == null) return;
        for (int i = 0; i < hiddenItemRenderers.Length; i++)
            if (hiddenItemRenderers[i] != null)
                hiddenItemRenderers[i].forceRenderingOff = originalForceRenderingOff[i];
        hiddenItemRenderers = null;
        originalForceRenderingOff = null;
    }

    private void SetView(bool show)
    {
        if (viewCamera == null) return;
        viewCamera.cullingMask = show && headLayer >= 0 ? originalCameraMask & ~(1 << headLayer) : originalCameraMask;
        viewCamera.nearClipPlane = show ? Mathf.Min(originalNearClip, 0.06f) : originalNearClip;
    }

    private void OnEnable()
    {
        if (!graph.IsValid()) return;
        SetView(true);
    }

    private void OnDisable()
    {
        if (!graph.IsValid()) return;
        if (instance != null) instance.SetActive(false);
        ResetGait();
        RestoreItemRendering();
        ResetHoldPoint();
        SetView(false);
    }

    private void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
        if (instance != null) Destroy(instance);
    }
}

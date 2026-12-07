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
    [SerializeField] private bool handsFreeEquipment;

    internal const string ModelResource = "PhasmaInvestigator/Phasma_Investigator";
    private const float EyeClearance = 0.025f;

    private enum Grip { Torch, Thermometer, EMF, UV, Book, Sensor, Salt, Cross, Controls }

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

    private sealed class FingerPad
    {
        private readonly Transform[] joints;
        private readonly Quaternion[] rest;
        private readonly Vector3 pad;
        public Transform Knuckle => joints[0];

        public FingerPad(Transform knuckle, Transform middle, Transform distal)
        {
            joints = new[] { knuckle, middle, distal };
            rest = new[] { knuckle.localRotation, middle.localRotation, distal.localRotation };
            // The rig ends at the distal joint. Estimate the pad beyond it.
            pad = distal.InverseTransformVector((distal.position - middle.position) * 0.72f);
        }

        public void Aim(Vector3 target)
        {
            Transform last = joints[2];
            for (int pass = 0; pass < 3; pass++)
            {
                for (int index = 2; index >= 0; index--)
                {
                    Transform joint = joints[index];
                    Vector3 from = last.TransformPoint(pad) - joint.position;
                    Vector3 to = target - joint.position;
                    if (from.sqrMagnitude < 0.000001f || to.sqrMagnitude < 0.000001f) continue;
                    Quaternion delta = Quaternion.FromToRotation(from, to);
                    joint.rotation = Quaternion.RotateTowards(Quaternion.identity, delta, 30f) * joint.rotation;
                    float limit = index == 1 ? 88f : 60f;
                    joint.localRotation = Quaternion.RotateTowards(rest[index], joint.localRotation, limit);
                }
            }
        }
    }

    private readonly FingerPad[] gripDigits = new FingerPad[5];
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
    private SkinnedMeshRenderer handsAndNeck;
    private ShadowCastingMode handShadows;
    private PlayableGraph graph;
    private AnimationMixerPlayable poseMixer;
    private Transform eyePoint, hips, rightMiddleKnuckle;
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
    private bool journalVisible;
    private bool thresholdStep, stepAnchored;
    private Vector3 supportAnkle, steppingAnkle, thresholdToe;
    private float thresholdStepProgress, thresholdStepBlend;

    public void ReachForDoorHandles(Transform left, Transform right, float reach)
    {
        leftHandle = left;
        rightHandle = right;
        handleReach = Mathf.Clamp01(reach);
    }

    internal void SetJournalVisible(bool visible) => journalVisible = visible;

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
            if (renderer.name == "Hands_and_Neck")
            {
                renderer.updateWhenOffscreen = true;
                handsAndNeck = renderer;
                handShadows = renderer.shadowCastingMode;
            }
            if (renderer.name != "Head") continue;
            if (headLayer >= 0) renderer.gameObject.layer = headLayer;
            else renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }

        var bones = instance.GetComponentsInChildren<Transform>();
        Transform FindBone(string name) => Array.Find(bones, bone => bone.name == name);
        eyePoint = FindBone("EyePoint");
        hips = FindBone("Hips");
        rightMiddleKnuckle = FindBone("RightHandMiddle1");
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

        string[] digitNames = { "Thumb", "Index", "Middle", "Ring", "Pinky" };
        for (int i = 0; i < digitNames.Length; i++)
        {
            string prefix = "RightHand" + digitNames[i];
            Transform first = FindBone(prefix + "1");
            Transform middle = FindBone(prefix + "2");
            Transform distal = FindBone(prefix + "3");
            if (first != null && middle != null && distal != null) gripDigits[i] = new FingerPad(first, middle, distal);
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
        bool visible = viewCamera.isActiveAndEnabled && (life == null || life.IsAlive) && !journalVisible;
        if (instance.activeSelf != visible) instance.SetActive(visible);

        PickupItem item = holder != null ? holder.CurrentItem : null;
        bool reaching = handleReach > 0f && leftHandle != null && rightHandle != null;
        bool handsFree = handsFreeEquipment && item != null && !reaching;
        if (handsAndNeck != null)
            handsAndNeck.shadowCastingMode = handsFree ? ShadowCastingMode.ShadowsOnly : handShadows;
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
        if (reaching)
        {
            if (item != null && hiddenItemRenderers == null) HideItemRendering(item);
            ReachHandle(leftArm, leftPalmBasis, leftWristRest, leftHandle, posture, handleReach);
            ReachHandle(rightArm, rightPalmBasis, rightWristRest, rightHandle, posture, handleReach);
            float curl = 33f * handleReach;
            if (leftPalmBasis.HasValue)
            {
                Vector3 palm = -(leftArm.End.rotation * leftPalmBasis.Value * Vector3.up);
                foreach (var (bone, rest) in leftFingers) CurlContactFinger(bone, rest, palm, curl, handleReach);
            }
            if (rightPalmBasis.HasValue)
            {
                Vector3 palm = -(rightArm.End.rotation * rightPalmBasis.Value * Vector3.up);
                foreach (var (bone, rest, _) in fingers) CurlContactFinger(bone, rest, palm, curl, handleReach);
            }
            return;
        }
        RestoreItemRendering();
        RelaxArm(leftArm, leftPalmBasis, leftWristRest, posture, armSwing);
        if (handsFree && holdPoint != null)
        {
            holdPoint.localPosition += gripSway + new Vector3(-0.09f, 0.095f, 0f);
            holdPoint.localRotation = originalHoldRotation * Quaternion.Euler(gripAngles);
        }
        if (!handsFree && item != null && holdPoint != null && rightMiddleKnuckle != null && rightPalmBasis.HasValue)
        {
            float upwardPitch = Mathf.Max(0f, Vector3.Dot(viewCamera.transform.forward, transform.up));
            float inward = 0.02f + 0.09f * Mathf.InverseLerp(0.12f, 1f, upwardPitch);
            float raise = 0.115f + upwardPitch * (0.07f + 0.12f * (1f - upwardPitch));
            holdPoint.localPosition += gripSway + new Vector3(-inward, raise, 0f);
            holdPoint.localRotation = originalHoldRotation * Quaternion.Euler(gripAngles);
            AlignGrip(item, grip, rightPalmBasis.Value);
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
        if (item.TryGetComponent<ThermometerItem>(out _)) return Grip.Thermometer;
        if (item.TryGetComponent<EMFReaderItem>(out _)) return Grip.EMF;
        if (item.TryGetComponent<UVFlashlightItem>(out _)) return Grip.UV;
        if (item.TryGetComponent<GhostWritingBook>(out _)) return Grip.Book;
        if (item.TryGetComponent<MotionSensorItem>(out _)) return Grip.Sensor;
        if (item.TryGetComponent<SaltContainer>(out _)) return Grip.Salt;
        if (item.TryGetComponent<CrossItem>(out _)) return Grip.Cross;
        return Grip.Controls;
    }

    private void AlignGrip(PickupItem item, Grip pose, Quaternion palmBasis)
    {
        // Contact is expressed in fractions of the item's local bounds. The device's
        // forward axis stays aligned with the hold point for lights and sensing.
        var (contact, thumb, alongHand, backOfHandLocal, curl) = pose switch
        {
            Grip.Torch => (new Vector3(0.36f, -0.34f, -0.13f), new Vector3(0.19f, 0.56f, -0.10f),
                new Vector3(0f, 0.28f, 0.96f), new Vector3(0.75f, -0.66f, 0f), 40f),
            Grip.Thermometer => (new Vector3(0.37f, -0.18f, -0.42f), new Vector3(0.08f, 0.05f, -0.48f),
                new Vector3(0f, 0.48f, 0.88f), new Vector3(0.84f, 0f, -0.54f), 41f),
            Grip.EMF => (new Vector3(0.42f, -0.15f, -0.23f), new Vector3(0.09f, 0.46f, -0.08f),
                new Vector3(0f, 0.32f, 0.95f), new Vector3(0.9f, -0.44f, 0f), 44f),
            Grip.UV => (new Vector3(0.43f, -0.22f, -0.12f), new Vector3(0.18f, 0.12f, -0.47f),
                new Vector3(0f, 0.92f, 0.39f), Vector3.right, 54f),
            Grip.Book => (new Vector3(0.36f, -0.47f, -0.22f), new Vector3(0.43f, 0.45f, -0.13f),
                new Vector3(-0.74f, 0f, 0.67f), Vector3.down, 11f),
            Grip.Sensor => (new Vector3(0.39f, -0.4f, -0.12f), new Vector3(0.40f, 0.04f, -0.48f),
                new Vector3(-0.35f, 0f, 0.94f), new Vector3(0.35f, -0.85f, 0f), 27f),
            Grip.Cross => (new Vector3(0.08f, -0.22f, -0.05f), new Vector3(0f, -0.13f, -0.43f),
                new Vector3(0f, 0.70f, 0.70f), Vector3.right, 66f),
            Grip.Salt => (new Vector3(0.43f, -0.09f, -0.05f), new Vector3(0.21f, 0.15f, -0.43f),
                new Vector3(0f, 0.45f, 0.89f), Vector3.right, 59f),
            _ => (new Vector3(0.43f, -0.13f, -0.12f), new Vector3(0.12f, 0.18f, -0.39f),
                new Vector3(0f, 0.6f, 0.8f), Vector3.right, 53f)
        };

        Bounds bounds = item.GripBounds;
        Vector3 contactLocal = bounds.center + Vector3.Scale(bounds.size, contact);
        Vector3 thumbLocal = bounds.center + Vector3.Scale(bounds.size, thumb);
        Transform hand = rightArm.End;
        Vector3 knuckles = holdPoint.TransformDirection(alongHand);
        Vector3 backOfHand = holdPoint.TransformDirection(backOfHandLocal);
        Transform authoredPalm = item.HeldPalmContact;
        if (authoredPalm != null)
        {
            knuckles = authoredPalm.forward;
            backOfHand = authoredPalm.up;
        }

        Quaternion wristRotation = Quaternion.LookRotation(knuckles, backOfHand) * Quaternion.Inverse(palmBasis);
        Vector3 palmCenter = Vector3.Lerp(hand.position, rightMiddleKnuckle.position, 0.57f)
            - (hand.rotation * palmBasis * Vector3.up) * 0.011f;
        Vector3 palmOffset = wristRotation * (Quaternion.Inverse(hand.rotation) * (palmCenter - hand.position));
        Vector3 contactPosition = authoredPalm != null ? authoredPalm.position : item.transform.TransformPoint(contactLocal);
        Vector3 wristTarget = contactPosition - palmOffset;
        MoveLimb(rightArm, wristTarget, ElbowDirection(rightArm));
        SetWrist(rightArm, palmBasis, rightWristRest, knuckles, backOfHand);

        // When the arm reaches its limit, move the item with the palm so its
        // contact point cannot slide off while the player looks or crouches.
        holdPoint.position += hand.position - wristTarget;
        Vector3 palm = -(hand.rotation * palmBasis * Vector3.up);
        Transform authoredThumb = item.HeldThumbContact;
        Vector3 thumbTarget = authoredThumb != null ? authoredThumb.position : item.transform.TransformPoint(thumbLocal);
        foreach (var (bone, rest, isIndex) in fingers)
        {
            bone.localRotation = rest;
            if (bone.childCount == 0) continue;
            Vector3 direction = bone.GetChild(0).position - bone.position;
            if (bone.name.Contains("Thumb"))
            {
                Vector3 towardContact = thumbTarget - bone.position;
                if (towardContact.sqrMagnitude > 0.000001f)
                    bone.rotation = Quaternion.RotateTowards(Quaternion.identity,
                        Quaternion.FromToRotation(direction, towardContact), 24f) * bone.rotation;
                continue;
            }

            // Spread the bend over each joint. Leave the thermometer's index
            // finger along the trigger instead of closing it into the fist.
            float jointCurl = bone.name.EndsWith("1", StringComparison.Ordinal) ? 0.68f : 1f;
            float fingerCurl = pose == Grip.Thermometer && isIndex ? 0.36f : 1f;
            Vector3 axis = Vector3.Cross(direction, palm);
            if (axis.sqrMagnitude > 0.000001f)
                bone.rotation = Quaternion.AngleAxis(curl * jointCurl * fingerCurl, axis.normalized) * bone.rotation;
        }
        gripDigits[0]?.Aim(thumbTarget);
        if (pose is Grip.Torch or Grip.Thermometer) FitEquipmentFingerPads(item.transform, bounds, pose);

    }

    private void FitEquipmentFingerPads(Transform item, Bounds bounds, Grip pose)
    {
        for (int i = 1; i < gripDigits.Length; i++)
        {
            FingerPad digit = gripDigits[i];
            if (digit == null) continue;
            Vector3 knuckle = item.InverseTransformPoint(digit.Knuckle.position);
            Vector3 point;
            if (pose == Grip.Torch)
            {
                float z = Mathf.Clamp(knuckle.z - bounds.center.z, -0.33f * bounds.size.z, 0.17f * bounds.size.z);
                point = bounds.center + new Vector3(-0.45f * bounds.size.x, -0.25f * bounds.size.y, z);
            }
            else
            {
                // Reach for the trigger with the index pad, and stagger the other pads down the stock.
                float height = i == 1 ? 0.035f : -0.11f - 0.11f * (i - 2);
                point = bounds.center + Vector3.Scale(bounds.size,
                    new Vector3(-0.40f, height, i == 1 ? 0.12f : 0.01f));
            }

            digit.Aim(item.TransformPoint(point));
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

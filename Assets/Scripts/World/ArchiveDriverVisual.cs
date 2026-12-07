using System;
using UnityEngine;

internal sealed class ArchiveDriverVisual
{
    private const float RimRadius = 0.172f;
    private const float RimThickness = 0.033f;
    private readonly Transform car;
    private readonly Transform wheel;
    private readonly Transform head;
    private readonly Quaternion headRest;
    private readonly Arm left;
    private readonly Arm right;

    private readonly struct Arm
    {
        private readonly Transform upper, forearm, hand;
        private readonly Quaternion upperRest, forearmRest, handRest;
        private readonly Quaternion palmBasis;
        private readonly Vector3 palmOffset;
        private readonly HandRigPose.FingerPad[] fingers;

        public Arm(Func<string, Transform> bone, string side)
        {
            upper = bone(side + "Arm");
            forearm = bone(side + "ForeArm");
            hand = bone(side + "Hand");
            upperRest = upper.localRotation;
            forearmRest = forearm.localRotation;
            handRest = hand.localRotation;
            palmBasis = HandRigPose.ReadPalmBasis(hand, side, bone) ?? Quaternion.identity;
            Vector3 palm = HandRigPose.PalmContact(hand, bone(side + "HandMiddle1"), palmBasis);
            palmOffset = Quaternion.Inverse(hand.rotation) * (palm - hand.position);
            fingers = new HandRigPose.FingerPad[HandRigPose.Digits.Length];
            for (int i = 0; i < fingers.Length; i++)
            {
                string digit = side + "Hand" + HandRigPose.Digits[i];
                Transform first = bone(digit + "1"), middle = bone(digit + "2"), distal = bone(digit + "3");
                if (first != null && middle != null && distal != null)
                    fingers[i] = new HandRigPose.FingerPad(first, middle, distal);
            }
        }

        public void Grip(Transform wheel, Transform car)
        {
            upper.localRotation = upperRest;
            forearm.localRotation = forearmRest;
            hand.localRotation = handRest;

            float side = Mathf.Sign(Vector3.Dot(upper.position - wheel.position, car.right));
            Vector3 radial = wheel.TransformDirection(new Vector3(side * 0.96f, 0.28f, 0f).normalized);
            Vector3 axis = wheel.forward;
            Vector3 tangent = Vector3.Cross(axis, radial);
            Vector3 dorsal = radial - axis * 0.24f;
            // The plane of the wheel points down. The driver's forearms approach it from below.
            Vector3 knuckles = Vector3.ProjectOnPlane(car.forward + car.up * 0.28f, dorsal);
            Quaternion wrist = Quaternion.LookRotation(knuckles, dorsal) * Quaternion.Inverse(palmBasis);
            float halfRim = RimThickness * 0.5f;
            Vector3 rim = wheel.position + radial * RimRadius;
            Vector3 palm = rim + radial * (halfRim + 0.006f) - axis * 0.012f;
            TwoBonePose.Reach(upper, forearm, hand, palm - wrist * palmOffset,
                -car.up + car.right * (side * 0.36f), car);
            HandRigPose.RollSleeves(upper, forearm, hand, side * 12f, -side * 32f);
            hand.rotation = wrist;

            // The four pads curl around the far side of the rim, with the thumb towards the driver.
            for (int i = 0; i < fingers.Length; i++)
            {
                HandRigPose.FingerPad finger = fingers[i];
                if (finger == null) continue;
                finger.Reset();
                float across = Mathf.Clamp(Vector3.Dot(finger.Knuckle.position - rim, tangent), -0.052f, 0.052f);
                Vector3 section = (radial * RimRadius + tangent * across).normalized;
                Vector3 pad = wheel.position + section * (RimRadius - halfRim * 0.74f)
                    + axis * (i == 0 ? -halfRim * 0.74f : halfRim * 0.87f);
                finger.Aim(pad);
            }
        }
    }

    public ArchiveDriverVisual(GameObject model, Transform car, Material wheelMaterial)
    {
        this.car = car;
        GameObject instance = UnityEngine.Object.Instantiate(model, car, false);
        instance.name = "Company driver";
        instance.transform.localPosition = new Vector3(-0.49f, -0.07f, -0.56f);
        if (instance.TryGetComponent(out Animator animator)) animator.enabled = false;
        var bones = instance.GetComponentsInChildren<Transform>();
        Transform Bone(string name) => Array.Find(bones, bone => bone.name == name);
        head = Bone("Head");
        headRest = head.localRotation;
        left = new Arm(Bone, "Left");
        right = new Arm(Bone, "Right");
        SeatLeg("Left", -0.12f);
        SeatLeg("Right", 0.15f);

        void SeatLeg(string side, float offset)
        {
            Transform foot = Bone(side + "Foot");
            Quaternion sole = foot.rotation;
            TwoBonePose.Reach(Bone(side + "UpLeg"), Bone(side + "Leg"), foot,
                car.TransformPoint(new Vector3(-0.49f + offset, 0.77f, 0.48f)), car.up, car);
            foot.rotation = sole;
        }

        var coatTint = new MaterialPropertyBlock();
        coatTint.SetColor("_BaseColor", new Color(0.47f, 0.53f, 0.61f));
        foreach (var renderer in instance.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (renderer.name == "Workwear") renderer.SetPropertyBlock(coatTint);
            renderer.updateWhenOffscreen = true;
        }

        wheel = new GameObject("Steering wheel").transform;
        wheel.SetParent(car, false);
        // Bring the rim within arm's reach while keeping the driver on the seat.
        wheel.SetLocalPositionAndRotation(new Vector3(-0.49f, 1.21f, -0.065f), Quaternion.Euler(28f, 0f, 0f));
        var rim = wheel.gameObject.AddComponent<LineRenderer>();
        rim.sharedMaterial = wheelMaterial;
        rim.useWorldSpace = false;
        rim.alignment = LineAlignment.TransformZ;
        rim.loop = true;
        rim.widthMultiplier = RimThickness;
        rim.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rim.receiveShadows = false;
        rim.positionCount = 28;
        for (int i = 0; i < rim.positionCount; i++)
        {
            float angle = 2f * Mathf.PI * i / rim.positionCount;
            rim.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * RimRadius);
        }
        RuntimeVisuals.Primitive(PrimitiveType.Cube, wheel, Vector3.zero, new Vector3(0.34f, 0.036f, 0.035f),
            new Color(0.092f, 0.10f, 0.11f)).name = "Wheel spokes";
        Vector3 column = new Vector3(-0.49f, 1.12f, 0.32f) - wheel.localPosition;
        var shaft = RuntimeVisuals.Primitive(PrimitiveType.Cylinder, car, wheel.localPosition + column * 0.5f,
            new Vector3(0.068f, column.magnitude * 0.5f, 0.068f), new Color(0.087f, 0.095f, 0.103f));
        shaft.name = "Steering column";
        shaft.transform.localRotation = Quaternion.FromToRotation(Vector3.up, column);
        Pose(0f, 0f, 0f);
    }

    public void Pose(float turn, float look, float nod)
    {
        wheel.localRotation = Quaternion.Euler(28f, 0f, turn);
        head.localRotation = Quaternion.Inverse(head.parent.rotation) *
            Quaternion.AngleAxis(36f * look, car.up) *
            Quaternion.AngleAxis(9f * nod, car.right) * head.parent.rotation * headRest;
        left.Grip(wheel, car);
        right.Grip(wheel, car);
    }
}

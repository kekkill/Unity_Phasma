using System;
using UnityEngine;

internal sealed class ArchiveDriverVisual
{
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
        private readonly Vector3 knuckleAxis;

        public Arm(Func<string, Transform> bone, string side)
        {
            upper = bone(side + "Arm");
            forearm = bone(side + "ForeArm");
            hand = bone(side + "Hand");
            upperRest = upper.localRotation;
            forearmRest = forearm.localRotation;
            handRest = hand.localRotation;
            knuckleAxis = hand.InverseTransformDirection(bone(side + "HandMiddle1").position - hand.position);
        }

        public void Reach(Vector3 target, Vector3 bend, Vector3 knuckles, Transform car)
        {
            upper.localRotation = upperRest;
            forearm.localRotation = forearmRest;
            hand.localRotation = handRest;
            TwoBonePose.Reach(upper, forearm, hand, target, bend, car);
            hand.rotation = Quaternion.FromToRotation(hand.TransformDirection(knuckleAxis), knuckles) * hand.rotation;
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
        wheel.SetLocalPositionAndRotation(new Vector3(-0.49f, 1.21f, 0.19f), Quaternion.Euler(28f, 0f, 0f));
        var rim = wheel.gameObject.AddComponent<LineRenderer>();
        rim.sharedMaterial = wheelMaterial;
        rim.useWorldSpace = false;
        rim.alignment = LineAlignment.TransformZ;
        rim.loop = true;
        rim.widthMultiplier = 0.033f;
        rim.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rim.receiveShadows = false;
        rim.positionCount = 28;
        for (int i = 0; i < rim.positionCount; i++)
        {
            float angle = 2f * Mathf.PI * i / rim.positionCount;
            rim.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * 0.172f);
        }
        RuntimeVisuals.Primitive(PrimitiveType.Cube, wheel, Vector3.zero, new Vector3(0.34f, 0.036f, 0.035f),
            new Color(0.092f, 0.10f, 0.11f)).name = "Wheel spokes";
        Pose(0f, 0f, 0f);
    }

    public void Pose(float turn, float look, float gesture)
    {
        wheel.localRotation = Quaternion.Euler(28f, 0f, turn);
        head.localRotation = Quaternion.Inverse(head.parent.rotation) *
            Quaternion.AngleAxis(30f * look, car.up) * head.parent.rotation * headRest;
        left.Reach(wheel.TransformPoint(new Vector3(-0.145f, 0.09f, -0.035f)),
            -car.up - car.right * 0.45f, wheel.up + wheel.right, car);
        Vector3 rightGrip = wheel.TransformPoint(new Vector3(0.145f, 0.09f, -0.035f));
        Vector3 pointing = car.TransformPoint(new Vector3(0.035f, 1.43f, 0.12f));
        right.Reach(Vector3.Lerp(rightGrip, pointing, gesture), -car.up + car.right * 0.4f,
            Vector3.Lerp(wheel.up - wheel.right, car.right + car.forward * 0.55f, gesture), car);
    }
}

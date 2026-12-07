using System;
using UnityEngine;

internal static class HandRigPose
{
    internal static readonly string[] Digits = { "Thumb", "Index", "Middle", "Ring", "Pinky" };

    internal static Vector3 PalmContact(Transform wrist, Transform middle, Quaternion palmBasis) =>
        Vector3.Lerp(wrist.position, middle.position, 0.57f) - wrist.rotation * palmBasis * Vector3.up * 0.011f;

    internal static Quaternion? ReadPalmBasis(Transform wrist, string side, Func<string, Transform> findBone)
    {
        Transform middle = findBone(side + "HandMiddle1");
        Transform index = findBone(side + "HandIndex1");
        Transform pinky = findBone(side + "HandPinky1");
        Transform thumb = findBone(side + "HandThumb2");
        if (wrist == null || middle == null || index == null || pinky == null || thumb == null) return null;

        Vector3 knuckles = middle.position - wrist.position;
        Vector3 backOfHand = Vector3.Cross(knuckles, index.position - pinky.position);
        if (Vector3.Dot(backOfHand, thumb.position - wrist.position) > 0f) backOfHand = -backOfHand;
        return Quaternion.Inverse(wrist.rotation) * Quaternion.LookRotation(knuckles, backOfHand);
    }

    internal sealed class FingerPad
    {
        private readonly Transform[] joints;
        private readonly Quaternion[] rest;
        private readonly Vector3 pad;
        public Transform Knuckle => joints[0];
        public Vector3 Contact => joints[2].TransformPoint(pad);

        public FingerPad(Transform knuckle, Transform middle, Transform distal)
        {
            joints = new[] { knuckle, middle, distal };
            rest = new[] { knuckle.localRotation, middle.localRotation, distal.localRotation };
            // The rig ends at the distal joint. Estimate the pad beyond it.
            pad = distal.InverseTransformVector((distal.position - middle.position) * 0.72f);
        }

        public void Reset()
        {
            for (int i = 0; i < joints.Length; i++) joints[i].localRotation = rest[i];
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
}

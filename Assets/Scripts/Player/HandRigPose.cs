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

    internal static void RollSleeves(Transform upper, Transform forearm, Transform wrist, float shoulderRoll, float forearmRoll)
    {
        Quaternion lowerRotation = forearm.rotation;
        Vector3 lowerAxis = wrist.position - forearm.position;
        // The elbow and wrist remain on the IK solution while the fabric rolls along each bone.
        upper.rotation = Quaternion.AngleAxis(shoulderRoll, forearm.position - upper.position) * upper.rotation;
        forearm.rotation = Quaternion.AngleAxis(forearmRoll, lowerAxis) * lowerRotation;
    }

    internal static void FollowWristRoll(Transform upper, Transform forearm, Transform wrist,
        Quaternion wristRest, Quaternion target)
    {
        Vector3 axis = (wrist.position - forearm.position).normalized;
        Quaternion delta = target * Quaternion.Inverse(forearm.rotation * wristRest);
        float twist = Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(
            Vector3.Dot(new Vector3(delta.x, delta.y, delta.z), axis), delta.w) * Mathf.Rad2Deg);
        RollSleeves(upper, forearm, wrist, Mathf.Clamp(twist * 0.18f, -15f, 15f), Mathf.Clamp(twist * 0.82f, -80f, 80f));
        wrist.rotation = target;
    }

    internal sealed class FingerPad
    {
        private readonly Transform[] joints;
        private readonly Quaternion[] rest;
        private readonly Vector3[] hinges;
        private readonly float[] aimLimits = { 60f, 88f, 60f };
        private readonly Vector3 pad;
        public Transform Knuckle => joints[0];
        public Vector3 Contact => joints[2].TransformPoint(pad);

        public FingerPad(Transform knuckle, Transform middle, Transform distal, Vector3 bendToward = default)
        {
            joints = new[] { knuckle, middle, distal };
            rest = new[] { knuckle.localRotation, middle.localRotation, distal.localRotation };
            // The rig ends at the distal joint. Estimate the pad beyond it.
            pad = distal.InverseTransformVector((distal.position - middle.position) * 0.72f);
            if (bendToward.sqrMagnitude > 0.0001f)
            {
                hinges = new[]
                {
                    knuckle.InverseTransformDirection(Vector3.Cross(middle.position - knuckle.position, bendToward)).normalized,
                    middle.InverseTransformDirection(Vector3.Cross(distal.position - middle.position, bendToward)).normalized,
                    distal.InverseTransformDirection(Vector3.Cross(distal.TransformVector(pad), bendToward)).normalized
                };
            }
        }

        public void Flex(Vector3 degrees)
        {
            for (int i = 0; i < joints.Length; i++)
            {
                joints[i].localRotation = rest[i] * Quaternion.AngleAxis(degrees[i], hinges[i]);
                aimLimits[i] = Mathf.Max(i == 1 ? 88f : 60f, degrees[i]);
            }
        }

        public void Reset()
        {
            for (int i = 0; i < joints.Length; i++) joints[i].localRotation = rest[i];
        }

        public void Aim(Vector3 target, int passes = 3)
        {
            Transform last = joints[2];
            for (int pass = 0; pass < passes; pass++)
            {
                if ((Contact - target).sqrMagnitude <= 0.000001f) break;
                for (int index = 2; index >= 0; index--)
                {
                    Transform joint = joints[index];
                    Vector3 from = last.TransformPoint(pad) - joint.position;
                    Vector3 to = target - joint.position;
                    if (from.sqrMagnitude < 0.000001f || to.sqrMagnitude < 0.000001f) continue;
                    Quaternion delta = Quaternion.FromToRotation(from, to);
                    joint.rotation = Quaternion.RotateTowards(Quaternion.identity, delta, 30f) * joint.rotation;
                    joint.localRotation = Quaternion.RotateTowards(rest[index], joint.localRotation, aimLimits[index]);
                }
            }
        }
    }
}

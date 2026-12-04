using UnityEngine;

internal static class TwoBonePose
{
    public static void Reach(Transform upper, Transform lower, Transform end, Vector3 target,
        Vector3 bendDirection, Transform basis, float extension = 0.98f)
    {
        Vector3 start = upper.position;
        Vector3 joint = lower.position;
        float upperLength = Vector3.Distance(start, joint);
        float lowerLength = Vector3.Distance(joint, end.position);
        Vector3 toTarget = target - start;
        if (upperLength < 0.01f || lowerLength < 0.01f || toTarget.sqrMagnitude < 0.0001f) return;

        Vector3 direction = toTarget.normalized;
        float distance = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(upperLength - lowerLength) + 0.005f,
            (upperLength + lowerLength) * extension);
        Vector3 bend = Vector3.ProjectOnPlane(bendDirection, direction);
        if (bend.sqrMagnitude < 0.0001f) bend = Vector3.Cross(direction, basis.up);
        if (bend.sqrMagnitude < 0.0001f) bend = basis.right;
        float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2f * distance);
        Vector3 jointGoal = start + direction * along + bend.normalized * Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));
        Vector3 endGoal = start + direction * distance;
        upper.rotation = Quaternion.FromToRotation(joint - start, jointGoal - start) * upper.rotation;
        lower.rotation = Quaternion.FromToRotation(end.position - lower.position, endGoal - lower.position) * lower.rotation;
    }
}

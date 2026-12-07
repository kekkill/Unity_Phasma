using System;

internal sealed class SprintStamina
{
    private const float Capacity = 4f;
    private const float RecoveryDelay = 0.65f;
    private const float RecoveryPerSecond = 0.9f;
    private const float ResumeAt = 1.6f;

    private float remaining = Capacity;
    private float delay;

    public bool CanSprint { get; private set; } = true;

    // Returns true only on the frame that consumes the last of the stamina.
    public bool Advance(float seconds, bool sprinted)
    {
        if (sprinted && CanSprint)
        {
            delay = RecoveryDelay;
            remaining -= seconds;
            if (remaining > 0.0001f) return false;
            remaining = 0f;
            CanSprint = false;
            return true;
        }

        float recoveryTime = Math.Max(0f, seconds - delay);
        delay = Math.Max(0f, delay - seconds);
        remaining = Math.Min(Capacity, remaining + recoveryTime * RecoveryPerSecond);
        if (remaining >= ResumeAt) CanSprint = true;
        return false;
    }
}

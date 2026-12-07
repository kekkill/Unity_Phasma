using UnityEngine;

// The palm anchor is relative to the pickup's local bounds. The measured joint angles
// stay in the rig's flexion planes even when the item and camera move together.
internal readonly struct EquipmentGripPose
{
    internal readonly Vector3 PalmFraction;
    internal readonly Vector3 Forward;
    internal readonly Vector3 Dorsal;
    internal readonly Vector3 PresentationAngles;
    private readonly Vector3 thumb, index, middle, ring, pinky;

    private EquipmentGripPose(Vector3 palmFraction, Vector3 forward, Vector3 dorsal,
        Vector3 thumb, Vector3 index, Vector3 middle, Vector3 ring, Vector3 pinky, Vector3 presentationAngles = default)
    {
        PalmFraction = palmFraction;
        Forward = forward;
        Dorsal = dorsal;
        PresentationAngles = presentationAngles;
        this.thumb = thumb;
        this.index = index;
        this.middle = middle;
        this.ring = ring;
        this.pinky = pinky;
    }

    internal Vector3 Flexion(int digit) => digit switch
    {
        0 => thumb,
        1 => index,
        2 => middle,
        3 => ring,
        _ => pinky
    };

    internal static EquipmentGripPose For(PickupItem item)
    {
        if (item.TryGetComponent<ThermometerItem>(out _))
            // The index pad sits beneath the trigger while the three other fingers enclose the stock.
            return new(new Vector3(0.53f, -0.40f, -0.32f), new Vector3(0.207f, 0.334f, 0.919f),
                new Vector3(0.85f, -0.526f, 0f), new Vector3(0f, 32f, 55f), new Vector3(29f, 44f, 7f),
                new Vector3(32f, 64f, 28f), new Vector3(37f, 66f, 30f), new Vector3(50f, 53f, 22f));

        if (item.TryGetComponent<EMFReaderItem>(out _))
            // Support the meter from below and pinch its edges, leaving the LEDs exposed.
            return new(new Vector3(0.20f, -0.66f, 0.11f), new Vector3(-0.894f, -0.17f, 0.415f),
                new Vector3(0.135f, -0.984f, -0.114f), new Vector3(14f, 74f, 55f), new Vector3(16f, 59f, 33f),
                new Vector3(18f, 73f, 45f), new Vector3(26f, 69f, 38f), new Vector3(41f, 41f, 28f), new Vector3(0f, 44f, 12f));

        if (item.TryGetComponent<UVFlashlightItem>(out _))
            return new(new Vector3(0.23f, 0.055f, -0.51f), new Vector3(0.038f, 0.694f, 0.719f),
                new Vector3(0.667f, 0.518f, -0.535f), new Vector3(51f, 24f, 51f), new Vector3(0f, 80f, 51f),
                new Vector3(21f, 85f, 48f), new Vector3(61f, 34f, 44f), new Vector3(74f, 25f, 4f));

        if (item.TryGetComponent<FlashlightItem>(out _))
            return new(new Vector3(0.24f, -0.41f, -0.20f), new Vector3(-0.243f, 0.119f, 0.963f),
                new Vector3(-0.182f, -0.98f, 0.075f), new Vector3(51f, 19f, 55f), new Vector3(20f, 46f, 58f),
                new Vector3(54f, 15f, 50f), new Vector3(12f, 42f, 51f), new Vector3(28f, 43f, 39f));

        if (item.TryGetComponent<GhostWritingBook>(out _))
            return new(new Vector3(0.36f, -1.68f, -0.31f), new Vector3(-0.817f, -0.068f, 0.573f),
                new Vector3(0.086f, -0.996f, 0.004f), new Vector3(51f, 74f, 32f), new Vector3(0f, 6f, 0f),
                new Vector3(0f, 7f, 3f), new Vector3(4f, 9f, 3f), new Vector3(6f, 13f, 3f), new Vector3(0f, 43f, 8f));

        if (item.TryGetComponent<MotionSensorItem>(out _))
            return new(new Vector3(0.38f, -0.63f, -0.014f), new Vector3(-0.541f, -0.118f, 0.833f),
                new Vector3(0.093f, -0.992f, -0.08f), new Vector3(0f, 27f, 55f), new Vector3(25f, 62f, 58f),
                new Vector3(0f, 64f, 53f), new Vector3(0f, 55f, 52f), new Vector3(0f, 70f, 48f), new Vector3(0f, 25f, 8f));

        if (item.TryGetComponent<SaltContainer>(out _))
            return new(new Vector3(0.64f, 0.008f, -0.42f), new Vector3(-0.068f, 0.195f, 0.978f),
                new Vector3(0.997f, 0.041f, 0.061f), new Vector3(0f, 74f, 55f), new Vector3(0f, 23f, 53f),
                new Vector3(0f, 44f, 46f), new Vector3(2f, 42f, 33f), new Vector3(0f, 5f, 28f));

        if (item.TryGetComponent<CrossItem>(out _))
            return new(new Vector3(0.124f, -0.193f, -0.30f), new Vector3(-0.07f, 0.061f, 0.996f),
                new Vector3(0.99f, 0.124f, 0.062f), new Vector3(0f, 74f, 55f), new Vector3(0f, 20f, 53f),
                new Vector3(2f, 44f, 22f), new Vector3(6f, 23f, 36f), new Vector3(6f, 12f, 7f));

        return new(new Vector3(0.35f, -0.29f, -0.16f), new Vector3(-0.31f, 0.22f, 0.92f),
            new Vector3(0.71f, -0.7f, 0.01f), new Vector3(16f, 36f, 24f), new Vector3(22f, 40f, 22f),
            new Vector3(29f, 46f, 24f), new Vector3(34f, 49f, 22f), new Vector3(40f, 45f, 18f));
    }
}

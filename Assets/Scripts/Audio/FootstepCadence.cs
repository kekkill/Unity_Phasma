internal struct FootstepCadence
{
    private float travelled;
    private float nextInterval;

    public bool Advance(float distance, float stride, WorldAudio audio)
    {
        travelled += distance;
        float interval = stride * (nextInterval > 0f ? nextInterval : 1f);
        if (travelled < interval) return false;
        travelled %= interval;
        if (audio.Profile.VariedFoley) nextInterval = audio.FoleyRange(0.9f, 1.1f);
        return true;
    }
}

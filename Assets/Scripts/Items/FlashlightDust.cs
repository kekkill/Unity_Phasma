using UnityEngine;
using UnityEngine.Rendering;

[RequireComponent(typeof(Light))]
public sealed class FlashlightDust : MonoBehaviour
{
    [SerializeField] private Material dustMaterial;

    private static readonly int BeamOrigin = Shader.PropertyToID("_BeamOrigin");
    private static readonly int BeamDirection = Shader.PropertyToID("_BeamDirection");
    private readonly System.Random random = new();
    private MaterialPropertyBlock beamProperties;
    private Light beam;
    private ParticleSystem dust;
    private ParticleSystemRenderer dustRenderer;
    private float nextSample;

    private void Awake()
    {
        beam = GetComponent<Light>();
        if (dustMaterial == null) { enabled = false; return; }
        beamProperties = new MaterialPropertyBlock();
        var emitter = new GameObject("Dust in the flashlight");
        emitter.transform.SetParent(transform, false);
        dust = emitter.AddComponent<ParticleSystem>();
        dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = dust.main;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.gravityModifier = 0f;
        main.maxParticles = 24;
        var emission = dust.emission;
        emission.enabled = false;
        var shape = dust.shape;
        shape.enabled = false;
        var fade = dust.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.26f),
                new GradientAlphaKey(0.7f, 0.62f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;
        dustRenderer = dust.GetComponent<ParticleSystemRenderer>();
        dustRenderer.sharedMaterial = dustMaterial;
        dustRenderer.shadowCastingMode = ShadowCastingMode.Off;
        dustRenderer.receiveShadows = false;
        dustRenderer.lightProbeUsage = LightProbeUsage.Off;
        dustRenderer.minParticleSize = 0f;
        dustRenderer.maxParticleSize = 0.015f;
    }

    private void LateUpdate()
    {
        if (dust == null) return;
        if (!beam.isActiveAndEnabled)
        {
            if (dust.isPlaying) dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return;
        }

        if (!dust.isPlaying) dust.Play();
        beamProperties.SetVector(BeamOrigin, transform.position);
        Vector3 forward = transform.forward;
        beamProperties.SetVector(BeamDirection, new Vector4(forward.x, forward.y, forward.z,
            Mathf.Tan(beam.spotAngle * Mathf.Deg2Rad * 0.5f)));
        dustRenderer.SetPropertyBlock(beamProperties);
        if (Time.time < nextSample) return;
        nextSample = Time.time + 0.075f;

        float distance = Range(0.65f, 4.5f);
        float radius = Mathf.Tan(beam.spotAngle * Mathf.Deg2Rad * 0.36f) * distance;
        float angle = Range(0f, Mathf.PI * 2f);
        float offset = Mathf.Sqrt(Range(0f, 1f)) * radius;
        Vector3 launch = transform.position;
        Vector3 point = launch + transform.forward * distance + offset *
            (transform.right * Mathf.Cos(angle) + transform.up * Mathf.Sin(angle));
        if (Physics.Linecast(launch, point, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return;

        // Simulate in world space so the dust drifts through the light as the flashlight turns.
        var mote = new ParticleSystem.EmitParams
        {
            position = point,
            velocity = new Vector3(Range(-0.15f, 0.15f), Range(0.04f, 0.12f), Range(-0.13f, 0.13f)),
            startLifetime = Range(0.42f, 0.86f),
            startSize = Range(0.009f, 0.021f),
            startColor = new Color(0.9f, 0.86f, 0.72f, 0.62f)
        };
        dust.Emit(mote, 1);
    }

    private float Range(float low, float high) => Mathf.Lerp(low, high, (float)random.NextDouble());

    private void OnDisable()
    {
        if (dust != null) dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }
}

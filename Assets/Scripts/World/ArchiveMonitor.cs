using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// One low-resolution feed, sampled only while the player is using the monitor.
public sealed class ArchiveMonitor : MonoBehaviour, IInteractable
{
    [SerializeField] private Transform[] viewpoints;
    [SerializeField] private Light infraredLight;
    [SerializeField] private Material nightVisionMaterial;
    private PlayerInputReader viewer;
    private Camera feed;
    private RenderTexture picture;
    private UniversalRenderPipeline.SingleCameraRequest capture;
    private bool hasPicture;
    private AudioSource fan;
    private int channel;
    private float nextFrame;

    public string InteractionPrompt => "[E] Посмотреть камеры";

    private void Start()
    {
        var world = WorldAudio.Instance;
        if (world == null || world.Profile == null) return;
        AudioClip clip = world.Profile.Clip(SoundCue.MonitorFan);
        if (clip == null) return;

        fan = world.CreateSource(transform, "Workroom monitor fan");
        fan.clip = clip;
        fan.loop = true;
        fan.minDistance = 0.65f;
        fan.maxDistance = 5.5f;
        fan.volume = world.Profile.MasterVolume * 0.23f;
        fan.Play();
    }

    private void OnEnable()
    {
        if (fan != null) fan.Play();
    }

    public void Interact(GameObject interactor)
    {
        if (viewer != null || viewpoints.Length == 0 ||
            !interactor.TryGetComponent(out PlayerInputReader input)) return;

        if (feed == null)
        {
            picture = new RenderTexture(320, 180, 16, RenderTextureFormat.DefaultHDR);
            var cameraObject = new GameObject("Archive security feed");
            cameraObject.transform.SetParent(transform, false);
            feed = cameraObject.AddComponent<Camera>();
            feed.enabled = false;
            feed.clearFlags = CameraClearFlags.SolidColor;
            feed.backgroundColor = Color.black;
            feed.nearClipPlane = 0.1f;
            feed.farClipPlane = 30f;
            feed.allowHDR = true;
            feed.allowMSAA = false;
            UniversalAdditionalCameraData feedSettings = feed.GetUniversalAdditionalCameraData();
            // URP's screen-space decal pass reads the intermediate camera color target.
            feedSettings.requiresColorOption = CameraOverrideOption.On;
            feedSettings.requiresDepthOption = CameraOverrideOption.Off;
            capture = new UniversalRenderPipeline.SingleCameraRequest { destination = picture };
        }

        viewer = input;
        viewer.SetGameplayBlocked(this, true);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        SetChannel(channel);
    }

    private void SetChannel(int index)
    {
        channel = index;
        Transform point = viewpoints[channel];
        feed.transform.SetPositionAndRotation(point.position, point.rotation);
        if (infraredLight != null)
            infraredLight.transform.SetPositionAndRotation(point.position, point.rotation);
        hasPicture = false;
        nextFrame = 0f;
    }

    private void LateUpdate()
    {
        if (viewer == null) return;
        if (viewer.CloseJournalPressedThisFrame)
        {
            Close(playSound: true);
            return;
        }

        if (Time.unscaledTime < nextFrame) return;
        nextFrame = Time.unscaledTime + 0.2f;

        // The synchronous request keeps the infrared light out of the player's render.
        if (infraredLight != null) infraredLight.enabled = true;
        try
        {
            RenderPipeline.SubmitRenderRequest(feed, capture);
            hasPicture = true;
        }
        finally
        {
            if (infraredLight != null) infraredLight.enabled = false;
        }
    }

    private void Close(bool playSound)
    {
        if (viewer == null) return;
        if (playSound) WorldAudio.Play(SoundCue.MonitorShutdown, transform.position, 0.28f);
        viewer.SetGameplayBlocked(this, false);
        viewer = null;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void OnDisable()
    {
        Close(playSound: false);
        if (fan != null) fan.Stop();
    }

    private void OnDestroy()
    {
        if (picture != null) Destroy(picture);
        if (fan != null) Destroy(fan.gameObject);
    }

    private void OnGUI()
    {
        if (viewer == null || picture == null) return;
        float width = Mathf.Min(620f, Screen.width - 32f, (Screen.height - 100f) * 16f / 9f);
        float height = width * 9f / 16f;
        float left = (Screen.width - width) * 0.5f;
        float top = (Screen.height - height) * 0.5f;
        GUI.Box(new Rect(left - 8f, top - 34f, width + 16f, height + 78f),
            $"Камера {channel + 1}/{viewpoints.Length} · Ночное видение");
        if (hasPicture)
        {
            var screen = new Rect(left, top, width, height);
            if (nightVisionMaterial == null)
                GUI.DrawTexture(screen, picture);
            else if (Event.current.type == EventType.Repaint)
                Graphics.DrawTexture(screen, picture, nightVisionMaterial);
        }
        if (viewpoints.Length > 1 &&
            GUI.Button(new Rect(left, top + height + 8f, width * 0.48f, 27f), "Следующая камера"))
        {
            SetChannel((channel + 1) % viewpoints.Length);
            WorldAudio.Play(SoundCue.CameraTune, transform.position, 0.42f, spatial: false);
        }
        if (GUI.Button(new Rect(left + width * 0.52f, top + height + 8f, width * 0.48f, 27f), "Закрыть"))
            Close(playSound: true);
    }
}

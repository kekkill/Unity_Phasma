using System.Collections;
using UnityEngine;

public sealed class HubPhone : MonoBehaviour
{
    [SerializeField] private PlayerInputReader playerInput;
    [SerializeField] private Camera playerCamera;
    [SerializeField] private Collider phoneBody;
    [SerializeField] private AudioClip ring;
    [SerializeField] private MainMenuScreen menu;
    [SerializeField] private Transform preparationArrival;
    [SerializeField] private AudioClip backgroundMusic;

    private const float Reach = 2.4f;
    private const float RingDuration = 2f;
    private const float FadeDuration = 0.34f;
    private string prompt;
    private bool busy;
    private float blackout;
    private GUIStyle promptStyle;

    private void Start()
    {
        if (backgroundMusic != null)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.spatialBlend = 0f;
            source.clip = backgroundMusic;
            source.loop = true;
            source.volume = 0.055f;
            source.Play();
        }
        if (MissionFlow.HubIntroCompleted) PlacePlayerInPreparation();
    }

    private void Update()
    {
        if (busy)
        {
            if (playerInput.CloseJournalPressedThisFrame && menu.IsOpen)
                menu.CloseToHub();
            return;
        }

        prompt = null;
        Transform view = playerCamera.transform;
        if (Cursor.lockState != CursorLockMode.Locked ||
            !Physics.Raycast(view.position, view.forward, out RaycastHit hit, Reach,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            return;

        if (!MissionFlow.HubIntroCompleted && hit.collider == phoneBody)
        {
            prompt = "Позвонить диспетчеру";
            if (playerInput.InteractPressedThisFrame)
                StartCoroutine(CallDispatch());
            return;
        }

        if (!MissionFlow.HubIntroCompleted || !hit.collider.TryGetComponent(out HubStation station)) return;
        prompt = station.Prompt;
        if (!playerInput.InteractPressedThisFrame) return;

        BlockExploration();
        menu.OpenStation(this, station.Kind);
    }

    private void BlockExploration()
    {
        busy = true;
        prompt = null;
        playerInput.SetGameplayBlocked(this, true);
    }

    private IEnumerator CallDispatch()
    {
        BlockExploration();
        if (ring != null) AudioSource.PlayClipAtPoint(ring, phoneBody.bounds.center, 0.8f);
        yield return new WaitForSecondsRealtime(RingDuration - FadeDuration);
        yield return FadeTo(1f);
        PlacePlayerInPreparation();
        MissionFlow.CompleteHubIntro();
        yield return FadeTo(0f);
        ResumeExploration();
    }

    private void PlacePlayerInPreparation()
    {
        var controller = playerInput.GetComponent<CharacterController>();
        controller.enabled = false;
        controller.transform.SetPositionAndRotation(preparationArrival.position, preparationArrival.rotation);
        playerInput.GetComponent<PlayerLook>().ResetPitch();
        controller.enabled = true;
        Physics.SyncTransforms();
    }

    private IEnumerator FadeTo(float target)
    {
        while (blackout != target)
        {
            blackout = Mathf.MoveTowards(blackout, target, Time.unscaledDeltaTime / FadeDuration);
            yield return null;
        }
    }

    public void ResumeExploration()
    {
        busy = false;
        playerInput.SetGameplayBlocked(this, false);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        busy = false;
        blackout = 0f;
        prompt = null;
        if (playerInput != null) playerInput.SetGameplayBlocked(this, false);
    }

    private void OnGUI()
    {
        if (blackout > 0f && Event.current.type == EventType.Repaint)
        {
            Color previous = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, blackout);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = previous;
        }
        if (busy || Cursor.lockState != CursorLockMode.Locked) return;

        Color tint = GUI.color;
        GUI.color = MenuUi.TextColor;
        GUI.DrawTexture(new Rect(Screen.width / 2f - 1f, Screen.height / 2f - 1f, 3f, 3f), Texture2D.whiteTexture);
        if (!string.IsNullOrEmpty(prompt))
        {
            if (promptStyle == null)
            {
                promptStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 17,
                    fontStyle = FontStyle.Bold
                };
                promptStyle.normal.textColor = Color.white;
                promptStyle.hover.textColor = Color.white;
                promptStyle.focused.textColor = Color.white;
                promptStyle.active.textColor = Color.white;
            }
            string label = "E  ·  " + prompt;
            float width = promptStyle.CalcSize(new GUIContent(label)).x + 32f;
            var plate = new Rect((Screen.width - width) / 2f, Screen.height / 2f + 30f, width, 34f);
            GUI.color = new Color(0.055f, 0.065f, 0.052f, 0.94f);
            GUI.DrawTexture(plate, Texture2D.whiteTexture);
            GUI.color = MenuUi.Brass;
            GUI.DrawTexture(new Rect(plate.x, plate.y, plate.width, 2f), Texture2D.whiteTexture);
            Color content = GUI.contentColor;
            bool enabled = GUI.enabled;
            GUI.color = Color.white;
            GUI.contentColor = Color.white;
            GUI.enabled = true;
            GUI.Label(plate, label, promptStyle);
            GUI.enabled = enabled;
            GUI.contentColor = content;
        }
        GUI.color = tint;
    }
}

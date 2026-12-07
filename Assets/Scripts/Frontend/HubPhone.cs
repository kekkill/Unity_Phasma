using System.Collections;
using UnityEngine;
using UnityEngine.UI;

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
    private RectTransform promptPlate;
    private Text promptText;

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
        if (playerInput.GameplayBlocked || Cursor.lockState != CursorLockMode.Locked ||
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

        if (hit.collider.TryGetComponent(out DeskBriefing briefing))
        {
            prompt = briefing.InteractionPrompt;
            if (playerInput.InteractPressedThisFrame) briefing.Interact(playerInput.gameObject);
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
        if (promptPlate != null) promptPlate.gameObject.SetActive(false);
        if (playerInput != null) playerInput.SetGameplayBlocked(this, false);
    }

    private void LateUpdate()
    {
        bool show = !busy && Cursor.lockState == CursorLockMode.Locked && !string.IsNullOrEmpty(prompt);
        if (show && promptPlate == null) CreatePrompt();
        if (promptPlate == null) return;
        promptPlate.gameObject.SetActive(show);
        if (!show) return;

        string label = "E  ·  " + prompt;
        if (promptText.text == label) return;
        promptText.text = label;
        promptPlate.sizeDelta = new Vector2(Mathf.Ceil(promptText.preferredWidth) + 32f, 34f);
    }

    private void CreatePrompt()
    {
        var root = new GameObject("Hub interaction prompt", typeof(RectTransform), typeof(Canvas));
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 180;

        var plate = MenuUi.Image(root.transform, "Prompt background", new Color(0.055f, 0.065f, 0.052f, 0.94f));
        plate.raycastTarget = false;
        promptPlate = plate.rectTransform;
        promptPlate.anchorMin = promptPlate.anchorMax = new Vector2(0.5f, 0.5f);
        promptPlate.pivot = new Vector2(0.5f, 1f);
        promptPlate.anchoredPosition = new Vector2(0f, -30f);

        var rule = MenuUi.Image(promptPlate, "Brass rule", MenuUi.Brass);
        rule.raycastTarget = false;
        RectTransform edge = rule.rectTransform;
        edge.anchorMin = new Vector2(0f, 1f);
        edge.anchorMax = Vector2.one;
        edge.pivot = new Vector2(0.5f, 1f);
        edge.anchoredPosition = Vector2.zero;
        edge.sizeDelta = new Vector2(0f, 2f);

        promptText = MenuUi.Label(promptPlate, "", 17);
        promptText.color = Color.white;
        promptText.alignment = TextAnchor.MiddleCenter;
        promptText.fontStyle = FontStyle.Bold;
        promptText.horizontalOverflow = HorizontalWrapMode.Overflow;
        MenuUi.Stretch(promptText.rectTransform);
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
        GUI.color = tint;
    }
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(PlayerJournalController), typeof(JournalState))]
public class JournalScreen : MonoBehaviour
{
    [SerializeField] private AudioClip pageOpen;
    [SerializeField] private AudioClip pageTurn;
    [SerializeField] private AudioClip pencil;
    [SerializeField] private Camera viewCamera;

    private enum Page { Evidence, Behaviour, Types }

    private static readonly string[] EvidenceNames = { "Минусовая температура", "ЭМП 5", "Ультрафиолет", "Запись в книге" };
    private static readonly string[] EvidenceHints = {
        "Термометр показал ниже 0 °C.", "Улика только на пятом уровне. ЭМП 2–4 означает обычную активность.",
        "УФ-фонарик проявил след.", "Призрак оставил запись в установленной книге." };
    private static readonly string[] MarkNames = { "Не проверено", "Найдено", "Исключено" };
    private static readonly string[] SaltNames = { "Не проверено", "Обходит вне охоты", "Оставляет следы", "Игнорирует" };
    private static readonly string[] CrossNames = { "Не проверено", "Отпугнул", "Игнорирует" };
    private static readonly Color GreenInk = new Color(0.23f, 0.34f, 0.25f);
    private static readonly Color GrayInk = new Color(0.35f, 0.32f, 0.28f);
    private static readonly Color Faded = new Color(0.44f, 0.39f, 0.34f);

    private PlayerJournalController controller;
    private JournalState journal;
    private GameObject book;
    private RectTransform content, tabs, left, right;
    private CanvasGroup turnGroup;
    private Coroutine turn;
    private AudioSource paperAudio;
    private PlayerInputReader input;
    private JournalBookVisual physicalBook;
    private CanvasGroup pageControls;
    private float bookAmount;
    private bool previousOpen;
    private Page page;
    private Text matchCount, conclusion;
    private Button[] bookmarks;
    private readonly List<(Button button, JournalGhostEntry entry)> candidates = new();
    private readonly List<System.Action> refreshMarks = new();
    private bool IsWide => physicalBook != null || Screen.width >= Screen.height * 1.3f;

    private void Awake()
    {
        controller = GetComponent<PlayerJournalController>();
        journal = GetComponent<JournalState>();
        input = GetComponent<PlayerInputReader>();
    }

    private void OnEnable()
    {
        journal.Changed += OnNotesChanged;
        controller.ImmediateClose += Hide;
    }

    private void OnDisable()
    {
        journal.Changed -= OnNotesChanged;
        controller.ImmediateClose -= Hide;
        Hide();
    }

    private void Update()
    {
        if (!controller.CanAnimate || (viewCamera != null && !viewCamera.isActiveAndEnabled))
        {
            if (controller.IsOpen || book != null) controller.CloseImmediately();
            return;
        }
        bool open = controller.IsOpen && journal.Catalog != null;
        if (open && book == null) Show();
        if (book == null) return;
        if (open != previousOpen)
        {
            previousOpen = open;
            if (!open)
            {
                StopTurn();
                Play(pageOpen, SoundCue.MapPageClick, 0.38f);
            }
        }
        if (physicalBook == null)
        {
            if (!open) Hide();
            return;
        }
        bookAmount = Mathf.MoveTowards(bookAmount, open ? 1f : 0f, Time.unscaledDeltaTime / (open ? 0.55f : 0.43f));
        if (!open && bookAmount <= 0f)
        {
            Hide();
            return;
        }
        physicalBook.Pose(bookAmount);
        pageControls.alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.88f, 1f, bookAmount));
        bool readable = open && bookAmount >= 1f;
        if (readable && !pageControls.interactable) MenuUi.Select(bookmarks[(int)page]);
        pageControls.interactable = pageControls.blocksRaycasts = readable;
    }

    private void Show()
    {
        previousOpen = true;
        if (viewCamera != null)
        {
            physicalBook = new JournalBookVisual(viewCamera, GetComponent<PlayerBodyVisual>());
            input.SetGameplayBlocked(this, true); // Keep the hands and camera steady while the journal is stowed.
        }
        book = MenuUi.Create(physicalBook?.Pages ?? transform, "Полевой журнал", out content, out pageControls,
            out tabs, true, true, physicalBook != null ? viewCamera : null);
        if (physicalBook != null)
        {
            physicalBook.AttachPageCanvas(book);
            pageControls.alpha = 0f;
            pageControls.interactable = pageControls.blocksRaycasts = false;
        }
        bookmarks = new[] {
            MenuUi.Button(tabs, "Улики", () => OpenPage(Page.Evidence)),
            MenuUi.Button(tabs, "Поведение", () => OpenPage(Page.Behaviour)),
            MenuUi.Button(tabs, "Типы", () => OpenPage(Page.Types))
        };
        Button close = MenuUi.Button(tabs, "Закрыть · J / Esc", controller.Close);
        foreach (Button tab in bookmarks) MenuUi.Height(tab.gameObject, 58);
        MenuUi.Height(close.gameObject, 58);
        BuildSpread();
        if (physicalBook == null) MenuUi.Select(bookmarks[(int)page]);
        Play(pageOpen, SoundCue.MapPageClick, 0.52f);
    }

    private void StopTurn()
    {
        if (turn != null) StopCoroutine(turn);
        turn = null;
        physicalBook?.Turn(1f);
    }

    private void Hide()
    {
        if (book == null) return;
        StopTurn();
        book.SetActive(false);
        if (physicalBook == null) Destroy(book);
        else physicalBook.Dispose();
        book = null;
        physicalBook = null;
        bookAmount = 0f;
        input.SetGameplayBlocked(this, false);
    }

    private void OpenPage(Page destination)
    {
        if (destination == page || turn != null) return;
        Play(pageTurn, SoundCue.MapPageClick, 0.58f);
        turn = StartCoroutine(TurnPage(destination));
    }

    private IEnumerator TurnPage(Page destination)
    {
        turnGroup.interactable = false;
        const float duration = 0.29f;
        for (float time = 0f; time < duration; time += Time.unscaledDeltaTime)
        {
            float t = time / duration;
            physicalBook?.Turn(t);
            if (t >= 0.5f && page != destination)
            {
                page = destination;
                BuildSpread();
                turnGroup.interactable = false;
            }
            yield return null;
        }
        if (page != destination) { page = destination; BuildSpread(); }
        turnGroup.interactable = true;
        physicalBook?.Turn(1f);
        turn = null;
    }

    private void BuildSpread()
    {
        foreach (Transform child in content)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
        candidates.Clear();
        refreshMarks.Clear();
        for (int i = 0; i < bookmarks.Length; i++)
            ((Image)bookmarks[i].targetGraphic).color = (Page)i == page ? MenuUi.Rust : GreenInk;

        RectTransform spread = MenuUi.Column(content, "Разворот");
        turnGroup = spread.gameObject.AddComponent<CanvasGroup>();
        InkLabel(spread, "Полевой журнал", 28).fontStyle = FontStyle.Bold;
        RectTransform pages = IsWide ? MenuUi.Row(spread, 20f) : spread;
        left = MenuUi.Column(pages, "Заметки", 8f);
        if (IsWide)
        {
            Image spine = MenuUi.Image(pages, "Сгиб", new Color(0.42f, 0.31f, 0.20f, 0.34f));
            MenuUi.Width(spine.gameObject, 2f);
            LayoutElement spineLayout = spine.GetComponent<LayoutElement>();
            spineLayout.flexibleHeight = 1f;
            pages.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            AddPageFlex(left);
        }
        right = MenuUi.Column(pages, "Версии");
        if (IsWide) AddPageFlex(right);

        switch (page)
        {
            case Page.Evidence: DrawEvidence(); break;
            case Page.Behaviour: DrawBehaviour(); break;
            case Page.Types: DrawTypes(); break;
        }

        matchCount = InkLabel(right, "", 24);
        matchCount.fontStyle = FontStyle.Bold;
        foreach (JournalGhostEntry entry in journal.Catalog.Entries)
        {
            Button button = MenuUi.Button(right, entry.DisplayName, () => journal.SelectGhost(entry.Id));
            Text caption = button.GetComponentInChildren<Text>();
            caption.alignment = TextAnchor.MiddleLeft;
            caption.rectTransform.offsetMin = new Vector2(12f, 4f);
            candidates.Add((button, entry));
        }
        conclusion = InkLabel(right, "", 18);
        RectTransform actions = MenuUi.Row(right);
        MenuUi.Button(actions, "Снять выбор", journal.ClearSelection);
        MenuUi.Button(actions, "Очистить отметки", journal.ResetNotes);
        Refresh();
        ScrollRect scroll = content.GetComponentInParent<ScrollRect>();
        if (scroll != null) scroll.verticalNormalizedPosition = 1f;
    }

    private static void AddPageFlex(RectTransform column)
    {
        var layout = column.gameObject.AddComponent<LayoutElement>();
        layout.minWidth = 0f;
        layout.preferredWidth = 0f;
        layout.flexibleWidth = 1f;
    }

    private void DrawEvidence()
    {
        InkLabel(left, "Улики", 24);
        Text hint = InkLabel(left, "Отмечайте наблюдения. Если улика ещё не появилась, оставьте её непроверенной.", 16);
        hint.color = GrayInk;

        for (int i = 0; i < JournalState.EvidenceCount; i++)
        {
            EvidenceType type = (EvidenceType)i;
            InkLabel(left, EvidenceNames[i], 19).fontStyle = FontStyle.Bold;
            InkLabel(left, EvidenceHints[i], 16).color = GrayInk;
            DrawChoices(left, MarkNames, () => (int)journal.GetMark(type),
                value => journal.SetMark(type, (EvidenceMark)value));
        }
    }

    private void DrawBehaviour()
    {
        InkLabel(left, "Наблюдения за поведением", 24);
        InkLabel(left, "Соль", 19).fontStyle = FontStyle.Bold;
        DrawChoices(left, SaltNames, () => (int)journal.Salt, value => journal.SetSalt((SaltObservation)value), true);
        InkLabel(left, "Исправный крест в зоне защиты", 19).fontStyle = FontStyle.Bold;
        DrawChoices(left, CrossNames, () => (int)journal.Cross, value => journal.SetCross((CrossObservation)value), true);
    }

    private void DrawTypes()
    {
        InkLabel(left, "Справочник", 24);
        foreach (JournalGhostEntry entry in journal.Catalog.Entries)
        {
            InkLabel(left, entry.DisplayName, 19).fontStyle = FontStyle.Bold;
            InkLabel(left, entry.Description, 17);
            var clues = new List<string>(JournalState.EvidenceCount);
            for (int i = 0; i < JournalState.EvidenceCount; i++)
                if (entry.Profile.HasEvidence((EvidenceType)i)) clues.Add(EvidenceNames[i]);
            InkLabel(left, string.Join(" · ", clues), 16).color = GrayInk;
        }
    }

    private void DrawChoices(Transform parent, string[] titles, System.Func<int> current, System.Action<int> select,
        bool stacked = false)
    {
        Transform row = stacked ? parent : MenuUi.Row(parent, 4f);
        for (int i = 0; i < titles.Length; i++)
        {
            int value = i;
            string title = titles[i];
            Button button = MenuUi.Button(row, title, () => select(value));
            MenuUi.Height(button.gameObject, 34f);
            var text = button.GetComponentInChildren<Text>();
            text.font = MenuUi.NotebookFont;
            text.fontSize = 15;
            var fill = (Image)button.targetGraphic;
            refreshMarks.Add(() =>
            {
                bool active = current() == value;
                fill.color = active ? new Color(0.73f, 0.60f, 0.43f, 0.75f) : new Color(0.85f, 0.75f, 0.58f, 0.24f);
                text.color = active && value == 2 && !stacked ? MenuUi.Rust : MenuUi.Ink;
                text.fontStyle = active ? FontStyle.Bold : FontStyle.Normal;
                text.text = (active ? (value == 2 && !stacked ? "× " : "✓ ") : "· ") + title;
            });
        }
    }

    private void OnNotesChanged(JournalState _)
    {
        if (book == null) return;
        Refresh();
        Play(pencil, SoundCue.WritingScratch, 0.48f);
    }

    private void Refresh()
    {
        foreach (var mark in refreshMarks) mark();
        int remaining = 0;
        foreach (var (button, entry) in candidates)
        {
            bool compatible = journal.IsCompatible(entry.Profile);
            bool chosen = journal.SelectedGhostId == entry.Id;
            if (compatible) remaining++;
            button.interactable = compatible;
            var fill = (Image)button.targetGraphic;
            fill.color = chosen && compatible ? new Color(0.76f, 0.57f, 0.37f, 0.80f)
                : new Color(0.81f, 0.72f, 0.57f, compatible ? 0.47f : 0.16f);
            var name = button.GetComponentInChildren<Text>();
            name.font = MenuUi.NotebookFont;
            name.color = compatible ? MenuUi.Ink : Faded;
            name.text = (chosen ? "✓ " : compatible ? "" : "× ") + entry.DisplayName;
        }
        matchCount.text = $"Подходят · {remaining} из {candidates.Count}";
        JournalGhostEntry selected = journal.SelectedGhost;
        conclusion.text = remaining == 0 ? "Нет совпадений. Проверьте отметки." :
            selected == null ? "Выберите итоговую версию." :
            journal.SelectionMatches ? "Ваша версия · " + selected.DisplayName :
            "Ваша версия расходится с отметками · " + selected.DisplayName;
    }

    private void Play(AudioClip clip, SoundCue fallback, float gain)
    {
        if (clip == null)
        {
            WorldAudio.Play(fallback, transform.position, gain, spatial: false);
            return;
        }
        if (paperAudio == null)
        {
            paperAudio = gameObject.AddComponent<AudioSource>();
            paperAudio.spatialBlend = 0f;
        }
        paperAudio.Stop();
        paperAudio.clip = clip;
        paperAudio.volume = gain;
        paperAudio.Play();
    }

    private static Text InkLabel(Transform parent, string text, int size)
    {
        Text label = MenuUi.Label(parent, text, size);
        label.font = MenuUi.NotebookFont;
        label.color = MenuUi.Ink;
        return label;
    }
}

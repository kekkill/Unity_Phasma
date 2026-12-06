using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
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
    private static readonly Color[] BookmarkColors =
    {
        new Color(0.30f, 0.40f, 0.28f),
        new Color(0.48f, 0.25f, 0.16f),
        new Color(0.24f, 0.38f, 0.49f)
    };
    private static readonly Color GrayInk = new Color(0.35f, 0.32f, 0.28f);
    private static readonly Color Faded = new Color(0.44f, 0.39f, 0.34f);

    private PlayerJournalController controller;
    private JournalState journal;
    private GameObject book;
    private RectTransform content;
    private ScrollRect scroll;
    private CanvasGroup turnGroup;
    private GameObject outgoingPage;
    private Coroutine turn;
    private AudioSource paperAudio;
    private PlayerInputReader input;
    private PlayerBodyVisual body;
    private JournalBookVisual physicalBook;
    private CanvasGroup pageControls;
    private float bookAmount;
    private bool previousOpen;
    private Page page;
    private Text matchCount, conclusion;
    private Button[] bookmarks;
    private readonly List<(Button button, JournalGhostEntry entry)> candidates = new();
    private readonly List<System.Action> refreshMarks = new();

    private void Awake()
    {
        controller = GetComponent<PlayerJournalController>();
        journal = GetComponent<JournalState>();
        input = GetComponent<PlayerInputReader>();
        body = GetComponent<PlayerBodyVisual>();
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
        float previousAmount = bookAmount;
        bookAmount = Mathf.MoveTowards(bookAmount, open ? 1f : 0f, Time.unscaledDeltaTime / (open ? 0.88f : 0.64f));
        if (open && previousAmount <= JournalBookVisual.CoverStart && bookAmount > JournalBookVisual.CoverStart)
            Play(pageOpen, SoundCue.MapPageClick, 0.52f);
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
        physicalBook = JournalBookVisual.Create(viewCamera);
        body?.SetJournalVisible(true);
        book = MenuUi.Create(physicalBook?.Pages ?? transform, "Полевой журнал", out content, out pageControls,
            out RectTransform tabs, true, true, physicalBook != null ? viewCamera : null);
        scroll = content.GetComponentInParent<ScrollRect>();
        if (physicalBook != null)
        {
            input.SetGameplayBlocked(this, true); // Retain camera control until the closing animation finishes.
            physicalBook.AttachPageCanvas(book);
            tabs.anchoredPosition = new Vector2(0f, 75f);
            tabs.sizeDelta = new Vector2(-4f, 50f);
            pageControls.alpha = 0f;
            pageControls.interactable = pageControls.blocksRaycasts = false;
        }
        bookmarks = new[] {
            MenuUi.Button(tabs, "Улики", () => OpenPage(Page.Evidence)),
            MenuUi.Button(tabs, "Поведение", () => OpenPage(Page.Behaviour)),
            MenuUi.Button(tabs, "Типы", () => OpenPage(Page.Types))
        };
        Button close = MenuUi.Button(tabs, physicalBook == null ? "Закрыть · J / Esc" : "Закрыть", controller.Close);
        float tabHeight = physicalBook == null ? 58f : 48f;
        foreach (Button tab in bookmarks) MenuUi.Height(tab.gameObject, tabHeight);
        MenuUi.Height(close.gameObject, tabHeight);
        if (physicalBook != null)
        {
            MenuUi.Width(close.gameObject, 90f);
            foreach (Button tab in bookmarks) tab.GetComponentInChildren<Text>().fontSize = 18;
            close.GetComponentInChildren<Text>().fontSize = 18;
        }
        BuildPage();
        if (physicalBook == null)
        {
            MenuUi.Select(bookmarks[(int)page]);
            Play(pageOpen, SoundCue.MapPageClick, 0.52f);
        }
        else physicalBook.SettlePage(page != Page.Evidence);
    }

    private void StopTurn()
    {
        if (turn != null) StopCoroutine(turn);
        turn = null;
        FinishTurn();
    }

    private void FinishTurn()
    {
        if (outgoingPage != null)
        {
            outgoingPage.SetActive(false);
            Destroy(outgoingPage);
            outgoingPage = null;
        }
        if (turnGroup != null)
        {
            turnGroup.alpha = 1f;
            turnGroup.interactable = turnGroup.blocksRaycasts = true;
        }
        if (scroll != null && !scroll.enabled)
        {
            scroll.enabled = true;
            scroll.verticalScrollbar.interactable = true;
        }
        physicalBook?.SettlePage(page != Page.Evidence);
    }

    private void Hide()
    {
        if (book == null && physicalBook == null) return;
        StopTurn();
        if (book != null) book.SetActive(false);
        if (physicalBook == null) Destroy(book);
        else physicalBook.Dispose();
        book = null;
        physicalBook = null;
        body?.SetJournalVisible(false);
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
        if (physicalBook == null)
        {
            // The screen-space fallback has no sheet mesh.
            yield return null;
            page = destination;
            BuildPage();
            turn = null;
            yield break;
        }

        scroll.StopMovement();
        Canvas.ForceUpdateCanvases();
        bool forward = (int)destination > (int)page;
        CanvasGroup older = turnGroup;
        Vector3 scrollPosition = older.transform.position;
        outgoingPage = older.gameObject;
        outgoingPage.AddComponent<LayoutElement>().ignoreLayout = true;
        older.interactable = older.blocksRaycasts = false;

        page = destination;
        BuildPage();
        turnGroup.interactable = turnGroup.blocksRaycasts = false;
        older.transform.position = scrollPosition;
        Canvas.ForceUpdateCanvases();
        physicalBook.CaptureInk(forward ? older.transform : turnGroup.transform, scroll.viewport);
        if (forward) older.alpha = 0f;
        else turnGroup.alpha = 0f;

        scroll.verticalScrollbar.interactable = false;
        scroll.enabled = false;
        const float duration = 0.64f;
        for (float time = 0f; time < duration; time += Time.unscaledDeltaTime)
        {
            float progress = time / duration;
            physicalBook.Turn(forward ? progress : 1f - progress);
            yield return null;
        }

        FinishTurn();
        turn = null;
    }

    private void BuildPage()
    {
        foreach (Transform child in content)
        {
            if (child.gameObject == outgoingPage) continue;
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
        candidates.Clear();
        refreshMarks.Clear();
        for (int i = 0; i < bookmarks.Length; i++)
        {
            Button tab = bookmarks[i];
            bool selected = (Page)i == page;
            ((Image)tab.targetGraphic).color = selected ? BookmarkColors[i]
                : Color.Lerp(BookmarkColors[i], MenuUi.Ink, 0.24f);
            tab.GetComponentInChildren<Text>().fontStyle = selected ? FontStyle.Bold : FontStyle.Normal;
        }

        RectTransform column = MenuUi.Column(content, "Страница", 8f);
        turnGroup = column.gameObject.AddComponent<CanvasGroup>();
        matchCount = InkLabel(column, "", 18);
        matchCount.color = GrayInk;
        conclusion = null;
        switch (page)
        {
            case Page.Evidence: DrawEvidence(column); break;
            case Page.Behaviour: DrawBehaviour(column); break;
            case Page.Types:
                DrawCandidates(column);
                DrawTypes(column);
                break;
        }

        Refresh();
        scroll.StopMovement();
        Canvas.ForceUpdateCanvases();
        scroll.verticalNormalizedPosition = 1f;
    }

    private void DrawCandidates(Transform column)
    {
        InkLabel(column, "Версия", 24).fontStyle = FontStyle.Bold;
        foreach (JournalGhostEntry entry in journal.Catalog.Entries)
        {
            Button button = PrintedButton(column, entry.DisplayName, () => journal.SelectGhost(entry.Id));
            Text caption = button.GetComponentInChildren<Text>();
            caption.alignment = TextAnchor.MiddleLeft;
            caption.rectTransform.offsetMin = new Vector2(12f, 4f);
            candidates.Add((button, entry));
        }
        conclusion = InkLabel(column, "", 18);
        RectTransform actions = MenuUi.Row(column);
        PrintedButton(actions, "Снять выбор", journal.ClearSelection);
        PrintedButton(actions, "Очистить отметки", journal.ResetNotes);
    }

    private void DrawEvidence(Transform column)
    {
        InkLabel(column, "Улики", 24).fontStyle = FontStyle.Bold;
        Text hint = InkLabel(column, "Отмечайте наблюдения. Если улика ещё не появилась, оставьте её непроверенной.", 17);
        hint.color = GrayInk;

        for (int i = 0; i < JournalState.EvidenceCount; i++)
        {
            EvidenceType type = (EvidenceType)i;
            InkLabel(column, EvidenceNames[i], 19).fontStyle = FontStyle.Bold;
            InkLabel(column, EvidenceHints[i], 17).color = GrayInk;
            DrawChoices(column, MarkNames, () => (int)journal.GetMark(type),
                value => journal.SetMark(type, (EvidenceMark)value));
        }
    }

    private void DrawBehaviour(Transform column)
    {
        InkLabel(column, "Наблюдения за поведением", 24).fontStyle = FontStyle.Bold;
        InkLabel(column, "Соль", 19).fontStyle = FontStyle.Bold;
        DrawChoices(column, SaltNames, () => (int)journal.Salt, value => journal.SetSalt((SaltObservation)value), true);
        InkLabel(column, "Исправный крест в зоне защиты", 19).fontStyle = FontStyle.Bold;
        DrawChoices(column, CrossNames, () => (int)journal.Cross, value => journal.SetCross((CrossObservation)value), true);
    }

    private void DrawTypes(Transform column)
    {
        InkLabel(column, "Справочник", 24).fontStyle = FontStyle.Bold;
        foreach (JournalGhostEntry entry in journal.Catalog.Entries)
        {
            InkLabel(column, entry.DisplayName, 19).fontStyle = FontStyle.Bold;
            InkLabel(column, entry.Description, 17);
            var clues = new List<string>(JournalState.EvidenceCount);
            for (int i = 0; i < JournalState.EvidenceCount; i++)
                if (entry.Profile.HasEvidence((EvidenceType)i)) clues.Add(EvidenceNames[i]);
            InkLabel(column, string.Join(" · ", clues), 17).color = GrayInk;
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
            Button button = PrintedButton(row, title, () => select(value));
            MenuUi.Height(button.gameObject, 34f);
            var text = (Text)button.targetGraphic;
            text.fontSize = 15;
            refreshMarks.Add(() =>
            {
                bool active = current() == value;
                text.color = active && value == 2 && !stacked ? MenuUi.Rust : active ? MenuUi.Ink : GrayInk;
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
        foreach (JournalGhostEntry entry in journal.MatchingEntries()) remaining++;
        foreach (var (button, entry) in candidates)
        {
            bool compatible = journal.IsCompatible(entry.Profile);
            bool chosen = journal.SelectedGhostId == entry.Id;
            button.interactable = compatible;
            var name = (Text)button.targetGraphic;
            name.color = compatible ? MenuUi.Ink : Faded;
            name.fontStyle = chosen ? FontStyle.Bold : FontStyle.Normal;
            name.text = (chosen ? "✓ " : compatible ? "" : "× ") + entry.DisplayName;
        }
        matchCount.text = $"Подходят · {remaining} из {journal.Catalog.Entries.Count}";
        if (conclusion == null) return;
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

    private static Button PrintedButton(Transform parent, string title, UnityAction action)
    {
        Button button = MenuUi.Button(parent, title, action);
        button.GetComponent<Image>().color = Color.clear;
        Text caption = button.GetComponentInChildren<Text>();
        caption.font = MenuUi.NotebookFont;
        caption.color = MenuUi.Ink;
        button.targetGraphic = caption;
        ColorBlock colors = button.colors;
        colors.normalColor = colors.disabledColor = Color.white;
        colors.highlightedColor = colors.selectedColor = new Color(1f, 0.68f, 0.45f);
        colors.pressedColor = new Color(0.76f, 0.46f, 0.36f);
        button.colors = colors;
        return button;
    }
}

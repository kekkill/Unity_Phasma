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
    [SerializeField] private bool introduction;
    internal bool IsReading => book != null;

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
    private Sheet leftSheet, rightSheet;
    private Coroutine turn;
    private AudioSource paperAudio;
    private PlayerInputReader input;
    private PlayerBodyVisual body;
    private JournalBookVisual physicalBook;
    private CanvasGroup pageControls;
    private CanvasGroup rightControls;
    private float bookAmount;
    private bool previousOpen;
    private Page page;
    private Text matchCount, conclusion;
    private Button[] bookmarks;
    private RawImage[] bookmarkPaper;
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
        rightControls.alpha = pageControls.alpha;
        rightControls.interactable = rightControls.blocksRaycasts = readable;
    }

    private void Show()
    {
        previousOpen = true;
        if (introduction) page = Page.Evidence;
        physicalBook = JournalBookVisual.Create(viewCamera);
        body?.SetJournalVisible(true);
        book = MenuUi.Create(physicalBook?.Pages ?? transform, introduction ? "Shift notes" : "Полевой журнал", out RectTransform content, out pageControls,
            out RectTransform tabs, true, true, physicalBook != null ? viewCamera : null);
        leftSheet = new Sheet(content, physicalBook != null);
        if (physicalBook != null)
        {
            input.SetGameplayBlocked(this, true); // Retain camera control until the closing animation finishes.
            physicalBook.AttachPageCanvas(book);
            tabs.anchoredPosition = new Vector2(0f, 75f);
            tabs.sizeDelta = new Vector2(-4f, 50f);
            pageControls.alpha = 0f;
            pageControls.interactable = pageControls.blocksRaycasts = false;
            book.GetComponent<Canvas>().vertexColorAlwaysGammaSpace = true;

            GameObject right = MenuUi.Create(physicalBook.Pages, "Правая страница", out RectTransform rightContent,
                out rightControls, out RectTransform unusedTabs, true, true, viewCamera);
            unusedTabs.gameObject.SetActive(false);
            physicalBook.AttachPageCanvas(right, true);
            right.GetComponent<Canvas>().vertexColorAlwaysGammaSpace = true;
            rightSheet = new Sheet(rightContent, true);
            rightControls.alpha = 0f;
            rightControls.interactable = rightControls.blocksRaycasts = false;
        }
        string[] labels = introduction ? new[] { "Briefing", "Equipment", "Anomalies" } : new[] { "Улики", "Поведение", "Типы" };
        bookmarks = new[] {
            MenuUi.Button(tabs, labels[0], () => OpenPage(Page.Evidence)),
            MenuUi.Button(tabs, labels[1], () => OpenPage(Page.Behaviour)),
            MenuUi.Button(tabs, labels[2], () => OpenPage(Page.Types))
        };
        Button close = introduction ? null : MenuUi.Button(tabs, physicalBook == null ? "Закрыть · J / Esc" : "Закрыть", controller.Close);
        float tabHeight = physicalBook == null ? 58f : 48f;
        foreach (Button tab in bookmarks) MenuUi.Height(tab.gameObject, tabHeight);
        if (close != null) MenuUi.Height(close.gameObject, tabHeight);
        if (physicalBook != null)
        {
            if (close != null) MenuUi.Width(close.gameObject, 90f);
            foreach (Button tab in bookmarks) tab.GetComponentInChildren<Text>().fontSize = 18;
            if (close != null) close.GetComponentInChildren<Text>().fontSize = 18;
            DressBookmarks();
        }
        BuildPage();
        if (physicalBook == null)
        {
            MenuUi.Select(bookmarks[(int)page]);
            Play(pageOpen, SoundCue.MapPageClick, 0.52f);
        }
    }

    private void StopTurn()
    {
        if (turn != null) StopCoroutine(turn);
        turn = null;
        FinishTurn();
    }

    private void FinishTurn()
    {
        leftSheet?.FinishTurn();
        rightSheet?.FinishTurn();
        physicalBook?.SettlePage();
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
        leftSheet = rightSheet = null;
        rightControls = null;
        bookmarkPaper = null;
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

        Canvas.ForceUpdateCanvases();
        bool forward = (int)destination > (int)page;
        leftSheet.StageTurn();
        rightSheet.StageTurn();

        page = destination;
        BuildPage();
        leftSheet.LockForTurn();
        rightSheet.LockForTurn();
        Canvas.ForceUpdateCanvases();

        CanvasGroup front = forward ? leftSheet.Outgoing : leftSheet.Current;
        CanvasGroup back = forward ? rightSheet.Current : rightSheet.Outgoing;
        physicalBook.CaptureInk(front.transform, leftSheet.Viewport, back.transform, rightSheet.Viewport);
        front.alpha = back.alpha = 0f;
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
        candidates.Clear();
        refreshMarks.Clear();
        for (int i = 0; i < bookmarks.Length; i++)
        {
            Button tab = bookmarks[i];
            bool selected = (Page)i == page;
            if (bookmarkPaper != null)
                bookmarkPaper[i].color = Color.Lerp(Color.white, BookmarkColors[i], selected ? 0.26f : 0.5f);
            else
                ((Image)tab.targetGraphic).color = selected ? BookmarkColors[i]
                    : Color.Lerp(BookmarkColors[i], MenuUi.Ink, 0.24f);
            tab.GetComponentInChildren<Text>().fontStyle = selected ? FontStyle.Bold : FontStyle.Normal;
        }

        RectTransform column = leftSheet.Build();
        RectTransform reverse = rightSheet?.Build();
        if (introduction)
        {
            AddIntroSheet(column, (int)page * 2);
            AddIntroSheet(reverse != null ? reverse : column, (int)page * 2 + 1);
            Canvas.ForceUpdateCanvases();
            leftSheet.ResetScroll();
            rightSheet?.ResetScroll();
            return;
        }
        matchCount = InkLabel(column, "", 18);
        matchCount.color = GrayInk;
        conclusion = null;
        switch (page)
        {
            case Page.Evidence: DrawEvidence(column, reverse); break;
            case Page.Behaviour: DrawBehaviour(column, reverse); break;
            case Page.Types:
                DrawCandidates(column);
                DrawTypes(reverse != null ? reverse : column);
                break;
        }

        Refresh();
        Canvas.ForceUpdateCanvases();
        leftSheet.ResetScroll();
        rightSheet?.ResetScroll();
    }

    private void DressBookmarks()
    {
        Texture texture = Resources.Load<Texture>("Journal/BookmarkPaper");
        if (texture == null) return;

        Texture2D icons = Resources.Load<Texture2D>("Journal/BookmarkIcons");
        bookmarkPaper = new RawImage[bookmarks.Length];
        for (int i = 0; i < bookmarks.Length; i++)
        {
            Button tab = bookmarks[i];
            tab.GetComponent<Image>().color = Color.clear;
            var shadow = MenuUi.PutTexture(tab.transform, texture, new Color(0.10f, 0.07f, 0.05f, 0.76f));
            shadow.rectTransform.anchoredPosition = new Vector2(1f, -3f);
            shadow.transform.SetAsFirstSibling();
            RawImage paper = MenuUi.PutTexture(tab.transform, texture, Color.white);
            paper.transform.SetSiblingIndex(1);
            bookmarkPaper[i] = paper;
            Text caption = tab.GetComponentInChildren<Text>();
            caption.font = MenuUi.NotebookFont;
            caption.color = MenuUi.Ink;
            tab.targetGraphic = caption;
            tab.transform.localRotation = Quaternion.Euler(i == 1 ? -5f : 3f, 0f, i == 1 ? 2f : -2f);
            if (icons != null)
            {
                caption.color = Color.clear;
                var art = MenuUi.PutTexture(tab.transform, icons, Color.white);
                art.uvRect = new Rect((i + (introduction ? 0 : 3)) / 6f, 0f, 1f / 6f, 1f);
                art.rectTransform.anchorMin = art.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                art.rectTransform.offsetMin = new Vector2(-18f, -18f);
                art.rectTransform.offsetMax = new Vector2(18f, 18f);
                tab.targetGraphic = art;
            }
        }
    }

    private static void AddIntroSheet(Transform parent, int sheet)
    {
        Texture art = Resources.Load<Texture>("Journal/ShiftNotes" + (sheet + 1));
        if (art == null) return;
        var frame = MenuUi.Rect(parent, "Shift notes page");
        MenuUi.Height(frame.gameObject, 495f);
        MenuUi.PutTexture(frame, art, Color.white);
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

    private void DrawEvidence(Transform column, Transform reverse)
    {
        InkLabel(column, "Улики", 24).fontStyle = FontStyle.Bold;
        Transform guide = reverse != null ? reverse : column;
        if (reverse != null) InkLabel(guide, "Как проверить улики", 24).fontStyle = FontStyle.Bold;
        Text hint = InkLabel(guide, "Отмечайте наблюдения. Если улика ещё не появилась, оставьте её непроверенной.", 17);
        hint.color = GrayInk;

        for (int i = 0; i < JournalState.EvidenceCount; i++)
        {
            EvidenceType type = (EvidenceType)i;
            InkLabel(column, EvidenceNames[i], 19).fontStyle = FontStyle.Bold;
            if (reverse != null) InkLabel(guide, EvidenceNames[i], 19).fontStyle = FontStyle.Bold;
            InkLabel(guide, EvidenceHints[i], 17).color = GrayInk;
            DrawChoices(column, MarkNames, () => (int)journal.GetMark(type),
                value => journal.SetMark(type, (EvidenceMark)value));
        }
    }

    private void DrawBehaviour(Transform column, Transform reverse)
    {
        InkLabel(column, "Наблюдения за поведением", 24).fontStyle = FontStyle.Bold;
        InkLabel(column, "Соль", 19).fontStyle = FontStyle.Bold;
        DrawChoices(column, SaltNames, () => (int)journal.Salt, value => journal.SetSalt((SaltObservation)value), true);
        InkLabel(column, "Исправный крест в зоне защиты", 19).fontStyle = FontStyle.Bold;
        DrawChoices(column, CrossNames, () => (int)journal.Cross, value => journal.SetCross((CrossObservation)value), true);
        if (reverse == null) return;

        InkLabel(reverse, "Полевые наблюдения", 24).fontStyle = FontStyle.Bold;
        InkLabel(reverse, "Соль", 19).fontStyle = FontStyle.Bold;
        InkLabel(reverse, "Запишите, обошёл ли призрак целую соль вне охоты и остались ли следы.", 17);
        InkLabel(reverse, "Крест", 19).fontStyle = FontStyle.Bold;
        InkLabel(reverse, "Записывайте реакцию, когда исправный крест находился в зоне защиты.", 17);
        Text notes = InkLabel(reverse, "", 18);
        refreshMarks.Add(() => notes.text = $"Соль · {SaltNames[(int)journal.Salt]}\nКрест · {CrossNames[(int)journal.Cross]}");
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
        if (introduction) return;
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

    private sealed class Sheet
    {
        private readonly RectTransform content;
        private readonly ScrollRect scroll;
        private Vector3 outgoingPosition;

        public CanvasGroup Current { get; private set; }
        public CanvasGroup Outgoing { get; private set; }
        public RectTransform Viewport => scroll.viewport;

        public Sheet(RectTransform content, bool physical)
        {
            this.content = content;
            scroll = content.GetComponentInParent<ScrollRect>();
            if (physical)
            {
                Scrollbar bar = scroll.verticalScrollbar;
                scroll.verticalScrollbar = null;
                bar.gameObject.SetActive(false);
                Viewport.offsetMax = new Vector2(0f, Viewport.offsetMax.y);
            }
        }

        public RectTransform Build()
        {
            Remove(Current);
            RectTransform column = MenuUi.Column(content, "Страница", 8f);
            Current = column.gameObject.AddComponent<CanvasGroup>();
            return column;
        }

        public void StageTurn()
        {
            scroll.StopMovement();
            Outgoing = Current;
            Current = null;
            outgoingPosition = Outgoing.transform.position;
            Outgoing.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            SetInteractive(Outgoing, false);
        }

        public void ResetScroll()
        {
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1f;
        }

        public void LockForTurn()
        {
            scroll.enabled = false;
            Outgoing.transform.position = outgoingPosition;
            SetInteractive(Current, false);
        }

        public void FinishTurn()
        {
            Remove(Outgoing);
            Outgoing = null;
            Current.alpha = 1f;
            SetInteractive(Current, true);
            scroll.enabled = true;
        }

        private static void SetInteractive(CanvasGroup group, bool enabled)
        {
            group.interactable = group.blocksRaycasts = enabled;
        }

        private static void Remove(CanvasGroup group)
        {
            if (group == null) return;
            group.gameObject.SetActive(false);
            Destroy(group.gameObject);
        }
    }
}

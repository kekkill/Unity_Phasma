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
    private Page page;
    private Text matchCount, conclusion;
    private Button[] bookmarks;
    private readonly List<(Button button, JournalGhostEntry entry)> candidates = new();
    private readonly List<System.Action> refreshMarks = new();
    private bool IsWide => Screen.width >= Screen.height * 1.3f;

    private void Awake()
    {
        controller = GetComponent<PlayerJournalController>();
        journal = GetComponent<JournalState>();
    }

    private void OnEnable() => journal.Changed += OnNotesChanged;

    private void OnDisable()
    {
        journal.Changed -= OnNotesChanged;
        Hide(false);
    }

    private void Update()
    {
        bool open = controller.isActiveAndEnabled && controller.IsOpen && journal.Catalog != null;
        if (open && book == null) Show();
        else if (!open && book != null) Hide(true);
    }

    private void Show()
    {
        book = MenuUi.Create(transform, "Полевой журнал", out content, out _, out tabs, true, true);
        bookmarks = new[] {
            MenuUi.Button(tabs, "Улики", () => OpenPage(Page.Evidence)),
            MenuUi.Button(tabs, "Поведение", () => OpenPage(Page.Behaviour)),
            MenuUi.Button(tabs, "Типы", () => OpenPage(Page.Types))
        };
        Button close = MenuUi.Button(tabs, "Закрыть · J / Esc", controller.Close);
        foreach (Button tab in bookmarks) MenuUi.Height(tab.gameObject, 58);
        MenuUi.Height(close.gameObject, 58);
        BuildSpread();
        MenuUi.Select(bookmarks[(int)page]);
        Play(pageOpen, SoundCue.MapPageClick, 0.52f);
    }

    private void Hide(bool sound)
    {
        if (book == null) return;
        if (turn != null) StopCoroutine(turn);
        turn = null;
        book.SetActive(false);
        Destroy(book);
        book = null;
        if (sound && controller.isActiveAndEnabled) Play(pageOpen, SoundCue.MapPageClick, 0.38f);
    }

    private void OpenPage(Page destination)
    {
        if (destination == page) return;
        page = destination;
        if (turn != null) StopCoroutine(turn);
        Play(pageTurn, SoundCue.MapPageClick, 0.58f);
        BuildSpread();
        turn = StartCoroutine(TurnPage());
    }

    private IEnumerator TurnPage()
    {
        turnGroup.interactable = false;
        const float duration = 0.21f;
        for (float time = 0f; time < duration; time += Time.unscaledDeltaTime)
        {
            float t = Mathf.SmoothStep(0f, 1f, time / duration);
            turnGroup.alpha = Mathf.Lerp(0.35f, 1f, t);
            turnGroup.transform.localScale = new Vector3(Mathf.Lerp(0.91f, 1f, t), 1f, 1f);
            yield return null;
        }
        turnGroup.alpha = 1f;
        turnGroup.transform.localScale = Vector3.one;
        turnGroup.interactable = true;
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
            text.fontSize = 15;
            var fill = (Image)button.targetGraphic;
            refreshMarks.Add(() =>
            {
                bool active = current() == value;
                fill.color = active ? (value == 2 && !stacked ? MenuUi.Rust : GreenInk) : new Color(0.83f, 0.75f, 0.61f);
                text.color = active ? MenuUi.TextColor : MenuUi.Ink;
                text.text = active ? "✓ " + title : title;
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
            fill.color = compatible ? (chosen ? MenuUi.Rust : GreenInk) : new Color(0.65f, 0.58f, 0.47f);
            var name = button.GetComponentInChildren<Text>();
            name.color = compatible ? MenuUi.TextColor : Faded;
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

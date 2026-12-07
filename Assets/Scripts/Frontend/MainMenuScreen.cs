using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public class MainMenuScreen : MonoBehaviour
{
    [SerializeField] private MissionPreparationCatalog catalog;
    [SerializeField] private bool isHub;
    private MissionMapOption map;
    private MissionDifficultyProfile difficulty;
    private readonly HashSet<EquipmentId> equipment = new HashSet<EquipmentId>();
    private GameObject page;
    private CanvasGroup controls;
    private RectTransform content;
    private RectTransform toolbar;
    private Text status;
    private HubPhone phone;
    private int CarriedSlots => map?.CarriedSlots ?? PlayerInventory.SlotCount;
    public bool IsOpen => page != null && page.activeSelf;
    private void Start()
    {
        if (!isHub)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            ShowHome();
            return;
        }

        if (catalog == null) return;

        var previous = MissionFlow.PreparationDraft ?? MissionFlow.CurrentRequest;
        map = catalog.Maps.FirstOrDefault(option => option.SceneName == previous?.SceneName)
            ?? catalog.Maps.FirstOrDefault();
        difficulty = previous?.Difficulty ?? catalog.DefaultDifficulty;
        var options = catalog.Equipment;
        var selected = previous == null
            ? options.Take(CarriedSlots)
            : options.Where(option => previous.Includes(option.Id));
        equipment.UnionWith(selected.Select(option => option.Id));
        LimitCarriedEquipment();
    }

    public void OpenStation(HubPhone source, HubStation.StationKind station)
    {
        phone = source;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (station == HubStation.StationKind.ExitDoor) ShowExit();
        else if (catalog == null)
        {
            BeginPage("Не назначены настройки подготовки");
            MenuUi.Select(MenuUi.Button(content, "Закрыть", CloseToHub));
        }
        else
        {
            switch (station)
            {
                case HubStation.StationKind.MapBoard: ShowMapBoard(); break;
                case HubStation.StationKind.EquipmentRack: ShowEquipmentRack(); break;
                case HubStation.StationKind.LaunchTerminal: ShowLaunchTerminal(); break;
            }
        }

        StartCoroutine(Reveal(controls));
    }

    public void CloseToHub()
    {
        if (!IsOpen || MissionFlow.IsLoading) return;
        page.SetActive(false);
        Destroy(page);
        page = null;
        phone.ResumeExploration();
    }

    private IEnumerator Reveal(CanvasGroup group)
    {
        const float duration = 0.24f;
        group.alpha = 0f;
        group.interactable = false;
        while (group != null && group.gameObject.activeSelf && group.alpha < 1f)
        {
            yield return null;
            if (group == null || !group.gameObject.activeSelf) yield break;
            group.alpha = Mathf.MoveTowards(group.alpha, 1f, Time.unscaledDeltaTime / duration);
        }
        if (group != null) group.interactable = true;
    }

    private void BeginPage(string title, int sectionIcon = -1)
    {
        if (page != null) { page.SetActive(false); Destroy(page); }
        page = MenuUi.Create(transform, title, out content, out controls, out toolbar, isHub, false);
        if (sectionIcon < 0) return;
        Texture2D atlas = Resources.Load<Texture2D>("DispatchUI/SectionIcons");
        if (atlas == null) return;
        RectTransform badge = MenuUi.Rect(toolbar, "Значок раздела");
        badge.SetAsFirstSibling();
        MenuUi.Width(badge.gameObject, 44);
        MenuUi.Height(badge.gameObject, 44);
        const float cellWidth = 1f / 5f;
        MenuUi.PutTexture(badge, atlas, Color.white).uvRect = new Rect(sectionIcon * cellWidth, 0f, cellWidth, 1f);
    }

    private Button AddClose()
    {
        Button close = MenuUi.Button(toolbar, "Закрыть", CloseToHub);
        MenuUi.Width(close.gameObject, 124);
        return close;
    }

    private void ShowHome()
    {
        BeginPage("PHASMA");
        Texture2D photo = catalog?.Maps.FirstOrDefault()?.Preview;
        if (photo != null)
        {
            RectTransform artwork = MenuUi.Rect(content, "Фотография архивного дома");
            MenuUi.Height(artwork.gameObject, 285f);
            RawImage image = MenuUi.PutTexture(artwork, photo, new Color(0.86f, 0.87f, 0.80f));
            image.uvRect = new Rect(0f, 0.13f, 1f, 0.72f);
        }
        status = MenuUi.Label(content, "");
        MenuUi.Select(MenuUi.Button(content, "В штаб", () =>
            ReportLoad(MissionFlow.TryEnterHub(out string reason), reason)));
        MenuUi.Button(content, "Настройки", ShowSettings);
        if (!Application.isMobilePlatform) MenuUi.Button(content, "Выйти", Quit);
    }
    private void ShowMapBoard()
    {
        BeginPage("Объекты расследования", 0);
        AddClose();
        bool wide = Screen.width >= Screen.height * 1.15f;
        Transform mapCards = wide ? MenuUi.Row(content, 10f) : content;
        var locations = new List<(MissionMapOption option, Button button)>();
        var difficulties = new List<(MissionDifficultyProfile option, Button button)>();
        Text legend = null;
        Text briefing = null;
        string SelectedLegend() => map?.Description ?? "Выберите объект.";
        void Refresh()
        {
            foreach (var (option, button) in locations) MenuUi.Mark(button, map == option, option.DisplayName);
            foreach (var (option, button) in difficulties) MenuUi.Mark(button, difficulty == option, option.DisplayName);
            legend.text = SelectedLegend();
            briefing.text = difficulty != null ? difficulty.Description : "";
        }

        Button first = null;
        foreach (var option in catalog.Maps)
        {
            var button = MenuUi.PhotoCard(mapCards, option.DisplayName, option.Preview, wide ? 172f : 140f,
                () => { map = option; LimitCarriedEquipment(); Refresh(); });
            locations.Add((option, button));
            if (first == null || map == option) first = button;
        }
        legend = MenuUi.Label(content, "", 19);
        foreach (var (option, button) in locations)
            button.gameObject.AddComponent<MapLegendPreview>().Bind(legend, option.Description, SelectedLegend);
        MenuUi.Label(content, "Сложность", 23);
        Transform levels = wide ? MenuUi.Row(content) : content;
        foreach (var option in catalog.Difficulties)
        {
            if (option == null) continue;
            var button = MenuUi.Button(levels, option.DisplayName, () => { difficulty = option; Refresh(); });
            difficulties.Add((option, button));
        }
        briefing = MenuUi.Label(content, "", 18);
        Refresh();
        MenuUi.Select(first);
    }

    private void ShowEquipmentRack()
    {
        BeginPage("Шкаф снаряжения", 1);
        var close = AddClose();
        Text count = MenuUi.Label(content, LoadoutMessage(), 19);
        var cards = new List<(MissionEquipmentOption option, Button button)>();
        void RefreshLoadout()
        {
            count.text = LoadoutMessage();
            foreach (var (option, button) in cards)
            {
                bool selected = equipment.Contains(option.Id);
                button.interactable = selected || equipment.Count < CarriedSlots;
                MenuUi.Mark(button, selected, option.DisplayName);
                CanvasGroup group = button.GetComponent<CanvasGroup>();
                group.alpha = button.interactable ? 1f : 0.55f;
            }
        }

        int columns = Screen.width >= Screen.height * 1.3f ? 4 : 2;
        RectTransform row = null;
        foreach (var option in catalog.Equipment)
        {
            if (cards.Count % columns == 0) row = MenuUi.Row(content);
            var button = MenuUi.PhotoCard(row, option.DisplayName, option.Preview, 144f, () =>
            {
                if (!equipment.Remove(option.Id) && equipment.Count < CarriedSlots) equipment.Add(option.Id);
                RefreshLoadout();
            });
            button.gameObject.AddComponent<CanvasGroup>();
            cards.Add((option, button));
        }
        RefreshLoadout();
        MenuUi.Select(close);
    }

    private void ShowLaunchTerminal()
    {
        BeginPage("Терминал выезда", 2);
        AddClose();
        MenuUi.Label(content, $"Карта: {map?.DisplayName ?? "—"}");
        MenuUi.Label(content, $"Сложность: {difficulty?.DisplayName ?? "—"}");
        string carried = string.Join(", ", catalog.Equipment.Where(option => equipment.Contains(option.Id))
            .Select(option => option.DisplayName));
        MenuUi.Label(content, $"С собой ({equipment.Count}/{CarriedSlots}): {(carried.Length > 0 ? carried : "—")}");
        status = MenuUi.Label(content, "");
        var launch = MenuUi.Button(content, "Начать расследование", Launch);
        launch.interactable = map != null && difficulty != null;
        MenuUi.Button(content, "Настройки", ShowSettings);
        MenuUi.Button(content, "В главное меню", () =>
        {
            MissionFlow.PreparationDraft = CreateRequest();
            ReportLoad(MissionFlow.TryReturnToMenu(out string reason), reason);
        });
        MenuUi.Select(launch.interactable ? launch : null);
    }

    private void ShowExit()
    {
        BeginPage("Выход", 3);
        AddClose();
        MenuUi.Label(content, Application.isMobilePlatform ? "Вернуться в главное меню?" : "Завершить игру?");
        MenuUi.Select(MenuUi.Button(content, "Остаться в диспетчерской", CloseToHub));
        if (!Application.isMobilePlatform) MenuUi.Button(content, "Выйти из игры", Quit);
        else
        {
            status = MenuUi.Label(content, "");
            MenuUi.Button(content, "В главное меню", () =>
            {
                MissionFlow.PreparationDraft = CreateRequest();
                ReportLoad(MissionFlow.TryReturnToMenu(out string reason), reason);
            });
        }
    }
    private string LoadoutMessage() =>
        $"С собой: {equipment.Count}/{CarriedSlots}. Отмеченные предметы будут в инвентаре в начале миссии.";

    private void LimitCarriedEquipment()
    {
        if (equipment.Count <= CarriedSlots) return;
        var carried = catalog.Equipment.Select(option => option.Id)
            .Where(equipment.Contains).Take(CarriedSlots).ToArray();
        equipment.Clear();
        equipment.UnionWith(carried);
    }

    private MissionLaunchRequest CreateRequest() => new MissionLaunchRequest(map?.SceneName, difficulty, equipment);

    private void Launch()
    {
        var request = CreateRequest();
        bool started = MissionFlow.TryStart(request, out string reason);
        if (started) MissionFlow.PreparationDraft = request;
        ReportLoad(started, reason);
    }

    private void ReportLoad(bool started, string reason)
    {
        if (started) controls.interactable = false;
        status.text = started ? "Загрузка…" : reason;
    }

    private void ShowSettings()
    {
        BeginPage("Настройки", 4);
        Text volume = MenuUi.Label(content, "Громкость: " + Mathf.RoundToInt(GamePreferences.Volume * 100) + "%");
        var first = MenuUi.Slider(content, GamePreferences.Volume, 0, 1, value =>
        { GamePreferences.SetVolume(value); volume.text = "Громкость: " + Mathf.RoundToInt(value * 100) + "%"; });
        Text sensitivity = MenuUi.Label(content, "Чувствительность обзора: " + GamePreferences.Sensitivity.ToString("0.00") + "×");
        MenuUi.Slider(content, GamePreferences.Sensitivity, 0.25f, 3, value =>
        { GamePreferences.SetSensitivity(value); sensitivity.text = "Чувствительность обзора: " + value.ToString("0.00") + "×"; });
        if (!Application.isMobilePlatform)
        {
            MenuUi.Toggle(content, "Вертикальная синхронизация (VSync)", GamePreferences.VSync, GamePreferences.SetVSync);
            MenuUi.Label(content, "При включённом VSync частоту кадров задаёт монитор.", 20);
        }
        string FrameRateLabel() => GamePreferences.FrameRate > 0
            ? $"Лимит FPS · {GamePreferences.FrameRate}"
            : Application.isMobilePlatform ? "Лимит FPS · по умолчанию" : "Лимит FPS · без ограничения";
        string QualityLabel() => "Качество · " + (QualitySettings.names[GamePreferences.Quality] switch
        {
            "PC" => "Высокое",
            "Mobile" => "Низкое",
            var name => name
        });
        Button frameRate = null;
        frameRate = MenuUi.Button(content, FrameRateLabel(), () =>
        {
            GamePreferences.CycleFrameRate();
            frameRate.GetComponentInChildren<Text>().text = FrameRateLabel();
        });
        Button quality = null;
        quality = MenuUi.Button(content, QualityLabel(), () =>
        {
            GamePreferences.CycleQuality();
            quality.GetComponentInChildren<Text>().text = QualityLabel();
        });
        MenuUi.Label(content, "Настройки сохраняются на этом устройстве.", 20);
        MenuUi.Button(content, "Назад", () =>
        { GamePreferences.Save(); if (isHub) ShowLaunchTerminal(); else ShowHome(); });
        MenuUi.Select(first);
    }
    private void OnDisable() => GamePreferences.Save();
    private void OnApplicationPause(bool paused) { if (paused) GamePreferences.Save(); }
    private void Quit()
    {
        GamePreferences.Save();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}

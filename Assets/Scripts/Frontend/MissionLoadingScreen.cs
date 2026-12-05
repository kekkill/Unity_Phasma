using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

internal sealed class MissionLoadingScreen : MonoBehaviour
{
    internal static void Begin(string scene, Action complete)
    {
        var operation = SceneManager.LoadSceneAsync(scene);
        if (operation == null) throw new InvalidOperationException("Scene loading did not start.");
        operation.allowSceneActivation = false;
        var host = new GameObject("Mission transition");
        DontDestroyOnLoad(host);
        host.AddComponent<MissionLoadingScreen>().StartCoroutine(Load(operation, host, complete));
    }

    private static IEnumerator Load(AsyncOperation operation, GameObject host, Action complete)
    {
        try
        {
            CreateTitleCard(host.transform);
            yield return null;
            operation.allowSceneActivation = true;
            yield return operation;
            yield return new WaitForSecondsRealtime(2f);
        }
        finally
        {
            operation.allowSceneActivation = true;
            complete();
            host.SetActive(false);
            Destroy(host);
        }
    }

    private static void CreateTitleCard(Transform host)
    {
        var card = new GameObject("Phasma title card", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        card.transform.SetParent(host, false);
        var canvas = card.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;
        var scaler = card.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;

        var backdrop = MenuUi.Image(card.transform, "Backdrop", new Color(0.055f, 0.047f, 0.041f));
        MenuUi.Stretch(backdrop.rectTransform);
        MenuUi.PutTexture(backdrop.transform, MenuUi.Cover, new Color(0.23f, 0.19f, 0.16f));

        var title = MenuUi.Label(backdrop.transform, "PHASMA", 88);
        title.font = MenuUi.NotebookFont;
        title.alignment = TextAnchor.MiddleCenter;
        title.color = new Color(0.90f, 0.82f, 0.69f);
        MenuUi.Stretch(title.rectTransform);

        var rule = MenuUi.Image(backdrop.transform, "Rule", MenuUi.Rust);
        rule.rectTransform.anchorMin = rule.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        rule.rectTransform.anchoredPosition = new Vector2(0f, -54f);
        rule.rectTransform.sizeDelta = new Vector2(116f, 2f);
    }
}

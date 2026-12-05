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
            GameObject page = MenuUi.Create(host.transform, "Загрузка", out var content, out _);
            page.GetComponent<Canvas>().sortingOrder = 1000;
            MenuUi.Image(page.transform, "Loading mask", Color.black).transform.SetAsFirstSibling();
            MenuUi.Stretch((RectTransform)page.transform.GetChild(0));
            Text status = MenuUi.Label(content, "Загрузка · 0%");
            yield return null;
            operation.allowSceneActivation = true;
            while (!operation.isDone)
            {
                status.text = $"Загрузка · {Mathf.RoundToInt(operation.progress * 100f)}%";
                yield return null;
            }
            status.text = "Подготовка сцены…";
            yield return null;
            yield return null;
        }
        finally
        {
            operation.allowSceneActivation = true;
            complete();
            host.SetActive(false);
            Destroy(host);
        }
    }
}

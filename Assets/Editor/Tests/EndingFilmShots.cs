#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

// pictures of the ending film every few seconds, with the stage's own buttons hidden, so we can check
// how each shot looks. run it on its own (filter EndingFilmShots, env BUMPER_FILM_SHOTS = the folder)
public class EndingFilmShots
{
    [UnityTest]
    public IEnumerator FilmPictures()
    {
        yield return new EnterPlayMode();
        LogAssert.ignoreFailingMessages = true;
        List<string> errors = new List<string>();
        Application.LogCallback collect = (message, stack, type) =>
        {
            if (type == LogType.Error || type == LogType.Exception)
                errors.Add(message);
        };
        Application.logMessageReceived += collect;
        string shots = System.Environment.GetEnvironmentVariable("BUMPER_FILM_SHOTS");
        if (string.IsNullOrEmpty(shots))
            shots = Path.GetFullPath("Logs/FilmShots");
        Directory.CreateDirectory(shots);

        AsyncOperation loading = EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/stage-20_Fire.unity",
            new LoadSceneParameters(LoadSceneMode.Single));
        while (!loading.isDone)
            yield return null;
        for (int frame = 0; frame < 5; frame++)
            yield return null;
        Camera camera = Camera.main;
        Assert.IsNotNull(camera, "no camera in stage 20");
        // the stage's own buttons and cards stay out of the pictures
        List<Canvas> hidden = new List<Canvas>();
        foreach (Canvas canvas in Object.FindObjectsByType<Canvas>())
        {
            if (canvas.isRootCanvas && canvas.enabled)
            {
                canvas.enabled = false;
                hidden.Add(canvas);
            }
        }
        RenderTexture target = new RenderTexture(540, 1200, 24);
        camera.targetTexture = target;
        EndingCutscene.TestCamera = camera;
        bool ended = false;
        EndingCutscene.Play(() => ended = true, GameDifficulty.Medium, true);
        float start = Time.unscaledTime;
        int index = 0;
        float[] at = { 0.6f, 2.0f, 3.4f, 5.0f, 6.6f, 8.4f, 10.4f, 11.8f, 13.4f, 14.8f, 16.0f, 18.6f, 20.0f, 22.6f, 26.8f, 30.9f, 35.0f,
            38.0f, 39.6f, 41.0f, 43.0f, 47.0f, 52.0f, 57.0f, 61.5f };
        foreach (float second in at)
        {
            while (Time.unscaledTime - start < second && EndingCutscene.IsPlaying)
                yield return null;
            if (!EndingCutscene.IsPlaying)
                break;
            Shoot(camera, target, Path.Combine(shots, "film_" + (index++).ToString("00") + "_" + second.ToString("0.0") + "s.png"));
        }
        // the title card shows by itself at the end; wait for it
        float titleBy = Time.unscaledTime + 12f;
        while (Time.unscaledTime < titleBy && GameObject.Find("TitleCard") == null && EndingCutscene.IsPlaying)
            yield return null;
        float settle = Time.unscaledTime + 2.6f;
        while (Time.unscaledTime < settle)
            yield return null;
        Shoot(camera, target, Path.Combine(shots, "film_" + (index++).ToString("00") + "_title.png"));
        EndingCutscene.SkipNow();
        float endBy = Time.unscaledTime + 5f;
        while (!ended && Time.unscaledTime < endBy)
            yield return null;
        EndingCutscene.TestCamera = null;
        camera.targetTexture = null;
        Object.Destroy(target);
        foreach (Canvas canvas in hidden)
        {
            if (canvas != null)
                canvas.enabled = true;
        }
        Application.logMessageReceived -= collect;
        File.WriteAllText(Path.Combine(shots, "film.txt"), "pictures " + index + ", ended " + ended + ", errors " + errors.Count +
            (errors.Count > 0 ? "\n" + string.Join("\n", errors) : ""));
        yield return new ExitPlayMode();
        Assert.IsTrue(ended && errors.Count == 0, "film ended " + ended + ", errors " + errors.Count);
    }

    static void Shoot(Camera camera, RenderTexture target, string path)
    {
        camera.Render();
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        Texture2D picture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        picture.Apply();
        RenderTexture.active = previous;
        File.WriteAllBytes(path, picture.EncodeToJPG(80));
        Object.Destroy(picture);
    }
}
#endif

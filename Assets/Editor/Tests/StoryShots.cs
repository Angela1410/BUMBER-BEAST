#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

// v1.9 pictures of the new story parts, so we can check how they look: the opening film, the ending's
// group photo and credits, and each rescue cage breaking. run it on its own (filter StoryShots,
// env BUMPER_STORY_SHOTS = the folder). nothing is saved: the films and cages don't mark themselves seen
public class StoryShots
{
    string folder;
    readonly List<string> errors = new List<string>();
    Camera camera;
    RenderTexture target;
    readonly List<Canvas> hidden = new List<Canvas>();

    void Collect(string message, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception)
            errors.Add(message);
    }

    // call right after EnterPlayMode (the test runner only waits for it in the test itself)
    IEnumerator Open(string scene)
    {
        LogAssert.ignoreFailingMessages = true;
        errors.Clear();
        Application.logMessageReceived += Collect;
        folder = System.Environment.GetEnvironmentVariable("BUMPER_STORY_SHOTS");
        if (string.IsNullOrEmpty(folder))
            folder = Path.GetFullPath("Logs/StoryShots");
        Directory.CreateDirectory(folder);
        AsyncOperation loading = EditorSceneManager.LoadSceneAsyncInPlayMode(scene, new LoadSceneParameters(LoadSceneMode.Single));
        while (!loading.isDone)
            yield return null;
        for (int frame = 0; frame < 5; frame++)
            yield return null;
        camera = Camera.main;
        Assert.IsNotNull(camera, "no camera in " + scene);
        // the stage's own buttons and cards stay out of the pictures
        hidden.Clear();
        foreach (Canvas canvas in Object.FindObjectsByType<Canvas>())
        {
            if (canvas.isRootCanvas && canvas.enabled)
            {
                canvas.enabled = false;
                hidden.Add(canvas);
            }
        }
        target = new RenderTexture(540, 1200, 24);
        camera.targetTexture = target;
    }

    void Close(string report)
    {
        camera.targetTexture = null;
        Object.Destroy(target);
        Application.logMessageReceived -= Collect;
        File.AppendAllText(Path.Combine(folder, "story.txt"), report + ", errors " + errors.Count +
            (errors.Count > 0 ? "\n  " + string.Join("\n  ", errors) : "") + "\n");
    }

    void Shoot(string name)
    {
        camera.Render();
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        Texture2D picture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        picture.Apply();
        RenderTexture.active = previous;
        File.WriteAllBytes(Path.Combine(folder, name + ".jpg"), picture.EncodeToJPG(80));
        Object.Destroy(picture);
    }

    [UnityTest, Timeout(600000)]
    public IEnumerator IntroPictures()
    {
        yield return new EnterPlayMode();
        yield return Open("Assets/Scenes/stage-1.unity");
        EndingCutscene.TestCamera = camera;
        bool ended = false;
        EndingCutscene.PlayIntro(() => ended = true, false);
        float start = Time.unscaledTime;
        float[] at = { 1.6f, 4.0f, 5.6f, 7.2f, 8.8f, 10.4f, 12.0f, 14.2f, 16.6f, 19.2f, 21.3f, 23.7f, 26.1f, 28.5f, 30.9f, 34.2f, 37.5f,
            40.6f, 43.2f, 46.0f, 48.8f, 51.4f, 53.4f, 55.0f };
        int index = 0;
        foreach (float second in at)
        {
            while (Time.unscaledTime - start < second && EndingCutscene.IsPlaying)
                yield return null;
            if (!EndingCutscene.IsPlaying)
                break;
            Shoot("intro_" + (index++).ToString("00") + "_" + second.ToString("0.0") + "s");
        }
        float titleBy = Time.unscaledTime + 10f;
        while (Time.unscaledTime < titleBy && GameObject.Find("TitleCard") == null && EndingCutscene.IsPlaying)
            yield return null;
        float settle = Time.unscaledTime + 2.2f;
        while (Time.unscaledTime < settle)
            yield return null;
        Shoot("intro_" + (index++).ToString("00") + "_title");
        float length = Time.unscaledTime - start;
        EndingCutscene.SkipNow();
        float endBy = Time.unscaledTime + 5f;
        while (!ended && Time.unscaledTime < endBy)
            yield return null;
        EndingCutscene.TestCamera = null;
        int errorCount = errors.Count;
        Close("intro: pictures " + index + ", title after " + length.ToString("0.0") + " s, ended " + ended);
        yield return new ExitPlayMode();
        Assert.IsTrue(ended && errorCount == 0, "intro ended " + ended + ", errors " + errorCount);
    }

    [UnityTest, Timeout(600000)]
    public IEnumerator EndingPhotoAndCredits()
    {
        yield return new EnterPlayMode();
        yield return Open("Assets/Scenes/stage-20_Fire.unity");
        EndingCutscene.TestCamera = camera;
        bool ended = false;
        EndingCutscene.Play(() => ended = true, GameDifficulty.Medium, false);
        for (int frame = 0; frame < 10; frame++)
            yield return null;
        EndingCutscene.JumpToHomeForTest();
        float start = Time.unscaledTime;
        float[] at = { 4f, 14f, 22f, 25.0f, 26.4f, 28.5f, 32f, 36f, 40f, 44f, 48f };
        int index = 0;
        foreach (float second in at)
        {
            while (Time.unscaledTime - start < second && EndingCutscene.IsPlaying)
                yield return null;
            if (!EndingCutscene.IsPlaying)
                break;
            Shoot("ending_" + (index++).ToString("00") + "_" + second.ToString("0.0") + "s");
        }
        float titleBy = Time.unscaledTime + 25f;
        while (Time.unscaledTime < titleBy && GameObject.Find("TitleCard") == null && EndingCutscene.IsPlaying)
            yield return null;
        float settle = Time.unscaledTime + 2.6f;
        while (Time.unscaledTime < settle)
            yield return null;
        Shoot("ending_" + (index++).ToString("00") + "_title");
        float length = Time.unscaledTime - start;
        EndingCutscene.SkipNow();
        float endBy = Time.unscaledTime + 5f;
        while (!ended && Time.unscaledTime < endBy)
            yield return null;
        EndingCutscene.TestCamera = null;
        int errorCount = errors.Count;
        Close("ending (home, photo, credits): pictures " + index + ", title after " + length.ToString("0.0") + " s, ended " + ended);
        yield return new ExitPlayMode();
        Assert.IsTrue(ended && errorCount == 0, "ending ended " + ended + ", errors " + errorCount);
    }

    [UnityTest, Timeout(600000)]
    public IEnumerator CagePictures()
    {
        yield return new EnterPlayMode();
        yield return Open("Assets/Scenes/stage-4.unity");
        ThistleRescueSequence.TestCamera = camera;
        BeastId[] beasts = { BeastId.Thistle, BeastId.Mossback, BeastId.Voltis, BeastId.Ripple };
        float[] at = { 0.6f, 1.7f, 2.18f, 2.4f, 2.8f, 4.3f };
        int shots = 0;
        foreach (BeastId beast in beasts)
        {
            Sprite art = PlaceholderArt.BeastPortraitArt(beast);
            ThistleRescueSequence scene = ThistleRescueSequence.PlayFor(beast, art, null, false);
            float start = Time.unscaledTime;
            foreach (float second in at)
            {
                while (Time.unscaledTime - start < second)
                    yield return null;
                Shoot("cage_" + beast + "_" + second.ToString("0.00") + "s");
                shots++;
            }
            if (scene != null)
                Object.Destroy(scene.gameObject);
            yield return null;
            yield return null;
        }
        ThistleRescueSequence.TestCamera = null;
        int errorCount = errors.Count;
        Close("cages: pictures " + shots);
        yield return new ExitPlayMode();
        Assert.IsTrue(errorCount == 0, "cage errors " + errorCount);
    }
}
#endif

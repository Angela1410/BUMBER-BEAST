#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// fills Assets/Resources/LoadingArt.asset with the painted art the loading card shows (the cover,
// each chapter's art and every stage's background), and makes the Boot scene: the first scene of the
// game, which shows the cover with a loading bar while the World Map loads after the app icon is tapped.
// both run by themselves (StageWaveLayouts.ApplyPendingChanges calls Ensure), so there's no menu step
public static class LoadingArtAsset
{
    public const string AssetPath = "Assets/Resources/LoadingArt.asset";
    public const string BootScenePath = "Assets/Scenes/Boot.unity";

    // change this when the pictures below change, so the file gets saved again
    private const int FileVersion = 1;

    private const string Cover = "Assets/Sprites/SplashCover.png";

    private static readonly string[] Chapters =
    {
        "Assets/Sprites/NewBg.jpg",
        "Assets/Sprites/Chapter2/Backgrounds/stage5Bg.png",
        "Assets/Sprites/Chapter3/Backgrounds/stage9Bg.png",
        "Assets/Sprites/Chapter4/Backgrounds/stage13Bg.png",
        "Assets/Sprites/Chapter5/Backgrounds/stage17Bg.png"
    };

    // what each stage scene shows behind the field (stages 1-4 use the chapter 1 pictures)
    private static string StagePath(int stage)
    {
        switch (stage)
        {
            case 1: return "Assets/Sprites/NewBg.jpg";
            case 2: return "Assets/Sprites/Stage2BgNew.jpg";
            case 3: return "Assets/Sprites/Stage3BgNew.jpg";
            case 4: return "Assets/Sprites/Stage4BgNew.jpg";
        }
        int chapter = (stage - 1) / 4 + 1;
        return "Assets/Sprites/Chapter" + chapter + "/Backgrounds/stage" + stage + "Bg.png";
    }

    public static void Ensure(List<string> problems)
    {
        EnsureArt(problems);
        EnsureBootScene(problems);
    }

    static void EnsureArt(List<string> problems)
    {
        LoadingArt art = AssetDatabase.LoadAssetAtPath<LoadingArt>(AssetPath);
        if (art != null && art.fileVersion >= FileVersion)
            return;

        bool created = art == null;
        if (created)
            art = ScriptableObject.CreateInstance<LoadingArt>();

        art.cover = BiggestSprite(Cover, problems);
        art.chapters = new Sprite[Chapters.Length];
        for (int i = 0; i < Chapters.Length; i++)
            art.chapters[i] = BiggestSprite(Chapters[i], problems);
        art.stages = new Sprite[ChapterData.StageCount];
        for (int stage = 1; stage <= ChapterData.StageCount; stage++)
            art.stages[stage - 1] = BiggestSprite(StagePath(stage), problems);
        art.fileVersion = FileVersion;

        if (created)
            AssetDatabase.CreateAsset(art, AssetPath);
        else
            EditorUtility.SetDirty(art);
        AssetDatabase.SaveAssets();
        Debug.Log("Bumper Beast: the loading card now uses the painted art (" + AssetPath + ").");
    }

    // a picture can be one sprite or a sheet cut into several: take the biggest one
    static Sprite BiggestSprite(string path, List<string> problems)
    {
        Sprite best = null;
        foreach (Object item in AssetDatabase.LoadAllAssetRepresentationsAtPath(path))
        {
            Sprite sprite = item as Sprite;
            if (sprite != null && (best == null || sprite.rect.width * sprite.rect.height > best.rect.width * best.rect.height))
                best = sprite;
        }
        if (best == null)
            best = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (best == null)
            problems.Add("Loading art: " + path + " is missing or not a sprite, the loading card draws a plain backdrop there.");
        return best;
    }

    // the Boot scene is the first scene in the build: a camera and the BootLoader, nothing else
    static void EnsureBootScene(List<string> problems)
    {
        if (!System.IO.File.Exists(BootScenePath))
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            // made next to whatever is open (added, saved, closed again), so open work is never touched
            UnityEngine.SceneManagement.Scene previous = EditorSceneManager.GetActiveScene();
            if (previous.IsValid() && string.IsNullOrEmpty(previous.path) && previous.rootCount > 0)
            {
                problems.Add("Boot scene: save the open untitled scene, then it's made after the next script reload.");
                return;
            }

            // an empty untitled scene (batch mode) can simply be replaced, Unity won't add next to it
            bool replace = !previous.IsValid() || string.IsNullOrEmpty(previous.path);
            UnityEngine.SceneManagement.Scene boot = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                replace ? NewSceneMode.Single : NewSceneMode.Additive);
            GameObject cameraObject = new GameObject("Main Camera");
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.orthographic = true;
            cameraObject.tag = "MainCamera";
            GameObject loader = new GameObject("Boot");
            loader.AddComponent<BootLoader>();
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cameraObject, boot);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(loader, boot);
            bool saved = EditorSceneManager.SaveScene(boot, BootScenePath);
            if (!replace)
            {
                EditorSceneManager.CloseScene(boot, true);
                UnityEngine.SceneManagement.SceneManager.SetActiveScene(previous);
            }
            if (!saved)
            {
                problems.Add("Boot scene: could not save " + BootScenePath + ".");
                return;
            }
            Debug.Log("Bumper Beast: made " + BootScenePath + " (the loading screen when the game starts).");
        }

        // it must be the first scene the game opens
        List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        int index = scenes.FindIndex(scene => scene.path == BootScenePath);
        if (index == 0 && scenes[0].enabled)
            return;
        if (index > 0)
            scenes.RemoveAt(index);
        else if (index == 0)
            scenes.RemoveAt(0);
        scenes.Insert(0, new EditorBuildSettingsScene(BootScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
        Debug.Log("Bumper Beast: the Boot scene is now the first scene in the build.");
    }
}
#endif

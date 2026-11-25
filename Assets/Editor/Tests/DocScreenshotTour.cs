#if UNITY_EDITOR
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

// takes the game pictures for the documentation (Documentation/Screenshots/game) from the real
// scenes: the menus, the loading card, a shot, a combo, a Power Bumper, the plan card and a boss.
// it never saves anything (no stage is won, no gift is claimed, no setting is changed).
// run it on its own: -runTests -testPlatform EditMode -testFilter DocScreenshotTour, with
// BUMPER_DOC_SHOTS = the folder for the pictures (default Logs/DocShots)
public class DocScreenshotTour
{
    // the same size as the first set of pictures (492 x 837 at 2x)
    private const int Width = 984;
    private const int Height = 1674;

    private string folder;
    private readonly System.Collections.Generic.List<string> taken = new System.Collections.Generic.List<string>();

    [UnityTest]
    public IEnumerator TakeDocumentationPictures()
    {
        folder = System.Environment.GetEnvironmentVariable("BUMPER_DOC_SHOTS");
        if (string.IsNullOrEmpty(folder))
            folder = Path.Combine("Logs", "DocShots");
        Directory.CreateDirectory(folder);
        yield return new EnterPlayMode();

        // (the World Map lays itself out for the batch-mode screen, not the picture, so its pictures
        // only come out right from a real build: set BUMPER_DOC_HUB=1 to take them anyway)
        if (System.Environment.GetEnvironmentVariable("BUMPER_DOC_HUB") == "1")
            yield return Hub();
        yield return Stage5();
        yield return Stage17();
        yield return Boss();

        string list = string.Join("\n", taken);
        File.WriteAllText(Path.Combine(folder, "pictures.txt"), list);
        Debug.Log("DOC PICTURES\n" + list);
        yield return new ExitPlayMode();
        Assert.IsTrue(true);
    }

    // --- the World Map and its menus ---

    IEnumerator Hub()
    {
        yield return Load("Assets/Scenes/GameHub.unity", 40);
        TitleScreen title = Object.FindAnyObjectByType<TitleScreen>();
        if (title != null)
        {
            yield return Shot("01-title-screen.png", 3);
            typeof(TitleScreen).GetMethod("Dismiss", Hidden).Invoke(title, null);
            yield return Wait(1.2f);
        }
        // a daily gift card can open after the title: take it, then close it without claiming
        if (GameMenus.IsOpen)
        {
            yield return Shot("02-daily-gift.png", 3);
            CloseMenus();
            yield return Frames(5);
        }
        yield return Shot("14-world-map-progress.png", 3);

        GameHubController hub = Object.FindAnyObjectByType<GameHubController>();
        if (hub == null)
            yield break;
        typeof(GameHubController).GetMethod("OpenUpgrades", Hidden).Invoke(hub, null);
        yield return Shot("04-upgrades-tab.png", 10);
        typeof(GameHubController).GetMethod("OpenBeasts", Hidden).Invoke(hub, null);
        yield return Wait(0.5f);
        yield return Shot("05-beasts-tab.png", 3);
        typeof(GameHubController).GetMethod("OpenChapters", Hidden).Invoke(hub, null);
        yield return Frames(5);

        GameMenus.OpenProfile();
        yield return Shot("07-player-profile.png", 10);
        CloseMenus();
        yield return Frames(5);
        GameMenus.OpenSettings(true);
        yield return Shot("06-settings.png", 10);
        CloseMenus();
        yield return Frames(5);
    }

    // --- stage 5: the loading card, a shot, a combo and a Power Bumper ---

    IEnumerator Stage5()
    {
        if (!LoadingScreen.LoadStage(5))
            yield break;
        yield return null;
        yield return Shot("08-loading-screen.png", 1);
        float realUntil = Time.unscaledTime + 60f;
        while (Object.FindAnyObjectByType<StageManager>() == null && Time.unscaledTime < realUntil)
            yield return null;
        yield return Frames(20);
        yield return PressReady();

        // wait for a few enemies to walk in
        float until = Time.time + 6f;
        realUntil = Time.unscaledTime + 60f;
        while (Time.time < until && Time.unscaledTime < realUntil && Enemy.ActiveEnemies.Count < 4)
            yield return null;
        yield return Wait(1.5f);

        // a shot at the nearest enemy
        BeastController beast = BeastController.Active;
        Enemy target = Nearest(beast != null ? beast.transform.position : Vector3.zero);
        if (beast != null && target != null)
        {
            Rigidbody2D body = beast.GetComponent<Rigidbody2D>();
            Vector2 aim = ((Vector2)(target.transform.position - beast.transform.position)).normalized;
            body.linearVelocity = aim * 15f;
            beast.NotifyLaunched();
            yield return Wait(0.22f);
            yield return Shot("11-launch-and-bounce.png", 1);
        }

        // a combo: five hits in one launch (counter, COMBO xN, GREAT COMBO!)
        StageStats.OnLaunch();
        int hits = 0;
        realUntil = Time.unscaledTime + 20f;
        while (hits < 5 && Time.unscaledTime < realUntil)
        {
            Enemy enemy = Nearest(Vector3.zero);
            if (enemy == null)
            {
                yield return null;
                continue;
            }
            enemy.TakeDamage(1);
            hits++;
            yield return Frames(2);
        }
        yield return Wait(0.2f);
        yield return Shot("17-combo.png", 1);

        // Choma's Power Bumper: a volley of fireballs at every enemy
        yield return Wait(1.5f);
        if (beast != null)
        {
            PowerBurst.Trigger(BeastId.Choma, beast.transform.position + Vector3.up * 2f);
            yield return Wait(0.35f);
            yield return Shot("16-power-bumper-fireball-volley.png", 1);
        }
    }

    // --- stage 17: a plan card with every element (and the Steam Wisp) ---

    IEnumerator Stage17()
    {
        yield return Load("Assets/Scenes/stage-17_Fire.unity", 10);
        WaveManager waves = WaveManager.Current;
        float realUntil = Time.unscaledTime + 20f;
        while (waves != null && waves.ReadyButtonRect == null && Time.unscaledTime < realUntil)
            yield return null;
        yield return Wait(0.6f);
        yield return Shot("22-plan-card-mixed-elements.png", 2);
    }

    // --- stage 4: Thornmaw arrives, then puts on its thorn armor ---

    IEnumerator Boss()
    {
        yield return Load("Assets/Scenes/stage-4.unity", 10);
        // no "pull down" help card in the picture
        foreach (LaunchHint hint in Object.FindObjectsByType<LaunchHint>())
            hint.enabled = false;
        yield return PressReady();
        WaveManager waves = WaveManager.Current;
        EnemyWave bossWave = null;
        if (waves != null && waves.waves != null)
        {
            foreach (EnemyWave wave in waves.waves)
            {
                if (wave != null && (wave.isBoss || wave.bossSpawnsLast || wave.bossSpawnIndex >= 0))
                    bossWave = wave;
            }
        }
        if (bossWave == null || bossWave.enemyPrefabs == null || bossWave.enemyPrefabs.Length == 0)
            yield break;

        int prefabIndex = bossWave.bossSpawnIndex >= 0 ? bossWave.bossSpawnIndex
            : bossWave.bossSpawnsLast ? bossWave.enemyCount - 1 : 0;
        Enemy prefab = bossWave.enemyPrefabs[Mathf.Max(0, prefabIndex) % bossWave.enemyPrefabs.Length];
        Enemy boss = Object.Instantiate(prefab, waves.spawnPoint.position, Quaternion.identity);
        boss.ApplyWaveData(bossWave.element, bossWave.extraHealth, bossWave.speedMultiplier);
        boss.SetRoute(waves.routeWaypoints, 0f);
        boss.SetBoss(bossWave.bossName, bossWave.bossHealthBonus, bossWave.speedMultiplier);
        boss.transform.localScale = Vector3.one * 1.5f;
        ChapterBossAbility.AttachIfChapterBoss(boss, waves, bossWave);
        yield return Wait(0.5f);
        yield return Shot("24-boss-thornmaw-appears.png", 1);

        // let it walk in and drop a bramble, then hit it down to its armor (60%)
        yield return Wait(4f);
        float realUntil = Time.unscaledTime + 20f;
        while (boss != null && !boss.IsDead && boss.ShieldHits == 0 && Time.unscaledTime < realUntil &&
            boss.CurrentHealth > boss.MaxHealthTotal * 0.5f)
        {
            boss.TakeDamage(1);
            yield return Frames(2);
        }
        yield return Wait(1.6f);
        yield return Shot("25-boss-fight.png", 1);
    }

    // --- helpers ---

    private const System.Reflection.BindingFlags Hidden =
        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

    IEnumerator Load(string scene, int frames)
    {
        AsyncOperation loading = EditorSceneManager.LoadSceneAsyncInPlayMode(scene, new LoadSceneParameters(LoadSceneMode.Single));
        while (!loading.isDone)
            yield return null;
        yield return Frames(frames);
    }

    IEnumerator PressReady()
    {
        WaveManager waves = WaveManager.Current;
        float realUntil = Time.unscaledTime + 20f;
        while (waves != null && waves.ReadyButtonRect == null && Time.unscaledTime < realUntil)
            yield return null;
        System.Reflection.MethodInfo ready = typeof(WaveManager).GetMethod("ConfirmPlan", Hidden);
        if (waves != null && ready != null)
            ready.Invoke(waves, null);
        yield return Frames(3);
    }

    static Enemy Nearest(Vector3 from)
    {
        Enemy best = null;
        foreach (Enemy enemy in Enemy.ActiveEnemies)
        {
            if (enemy == null || enemy.IsDead || enemy.isBoss)
                continue;
            if (best == null || (enemy.transform.position - from).sqrMagnitude < (best.transform.position - from).sqrMagnitude)
                best = enemy;
        }
        return best;
    }

    static void CloseMenus()
    {
        foreach (GameMenus menu in Object.FindObjectsByType<GameMenus>())
            Object.Destroy(menu.gameObject);
    }

    static IEnumerator Frames(int count)
    {
        for (int i = 0; i < count; i++)
            yield return null;
    }

    // (WaitForSeconds doesn't wait in this kind of test, so we count the time ourselves)
    static IEnumerator Wait(float seconds)
    {
        float until = Time.time + seconds, realUntil = Time.unscaledTime + seconds + 15f;
        while (Time.time < until && Time.unscaledTime < realUntil)
            yield return null;
    }

    IEnumerator Shot(string file, int framesFirst)
    {
        Camera camera = Camera.main != null ? Camera.main : Object.FindAnyObjectByType<Camera>();
        if (camera == null)
            yield break;
        RenderTexture target = new RenderTexture(Width, Height, 24);
        camera.targetTexture = target;
        for (int frame = 0; frame < framesFirst; frame++)
            yield return null;
        if (camera == null)
            yield break;
        Capture(camera, target, Path.Combine(folder, file));
        camera.targetTexture = null;
        Object.Destroy(target);
        taken.Add(file);
    }

    // the overlay menus are drawn by the camera for a moment, so they are in the picture too
    static void Capture(Camera camera, RenderTexture target, string path)
    {
        System.Collections.Generic.List<Canvas> moved = new System.Collections.Generic.List<Canvas>();
        foreach (Canvas canvas in Object.FindObjectsByType<Canvas>())
        {
            if (canvas.isRootCanvas && canvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1f;
                canvas.sortingOrder += 1000;
                moved.Add(canvas);
            }
        }
        Canvas.ForceUpdateCanvases();
        camera.Render();
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        Texture2D picture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        picture.Apply();
        RenderTexture.active = previous;
        File.WriteAllBytes(path, picture.EncodeToPNG());
        Object.Destroy(picture);
        foreach (Canvas canvas in moved)
        {
            canvas.sortingOrder -= 1000;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        }
    }
}
#endif

#if DOC_TOUR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// the documentation picture tour. it's only in its own build (DOC_TOUR), never in the game we share.
// it plays through the game by itself, like a player would (a pretend finger aims and launches), and
// saves a picture at each important moment into the folder after -docShots. a 540 x 960 window gives
// 1080 x 1920 pictures. the party raid gets a second player ("Kai") on its own live line, like a phone
// on the same Wi-Fi, so the pictures show the real thing
public class DocTour : MonoBehaviour
{
    const BindingFlags Hidden = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    const string Friend = "phone-kai";

    private string folder;
    private int shots;
    private readonly List<string> log = new List<string>();

    // the second player
    private LanLive phone;
    private readonly LiveTree phoneView = new LiveTree();
    private bool phoneHeard, phoneJoined, mirror;
    private float padX;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        GameObject root = new GameObject("DocTour");
        DontDestroyOnLoad(root);
        root.AddComponent<DocTour>();
    }

    IEnumerator Start()
    {
        folder = ArgAfter("-docShots");
        if (string.IsNullOrEmpty(folder))
            folder = Path.Combine(Application.dataPath, "..", "DocShots");
        Directory.CreateDirectory(folder);
        LaunchController.TourActive = true;
        Note("tour started, window " + Screen.width + "x" + Screen.height);
        yield return Run("story film", StoryFilm());
        yield return Run("title and map", TitleAndMap());
        yield return Run("menus", Menus());
        yield return Run("stage 1", Stage1());
        yield return Run("progress", Progress());
        yield return Run("stage 5", Stage5());
        yield return Run("stage 17", Stage17());
        yield return Run("losing", Losing());
        yield return Run("boss", Boss());
        yield return Run("online", Online());
        yield return Run("party raid", PartyRaidShots());
        yield return Run("cages", Cages());
        yield return Run("ending", Ending());
        Note("tour done: " + shots + " pictures");
        File.WriteAllLines(Path.Combine(folder, "tour.txt"), log);
        yield return new WaitForSecondsRealtime(0.5f);
        Application.Quit();
    }

    // --- the steps ---

    IEnumerator StoryFilm()
    {
        // a fresh save plays the story by itself the first time the game opens
        yield return WaitFor(() => EndingCutscene.IsPlaying, 25f);
        if (!EndingCutscene.IsPlaying)
        {
            EndingCutscene.PlayIntro(null, false);
            yield return WaitFor(() => EndingCutscene.IsPlaying, 5f);
        }
        float start = Time.unscaledTime;
        (float at, string name)[] frames =
        {
            (2.9f, "story-01-five-wilds"), (9.2f, "story-02-guardian"), (16.8f, "story-03-rift"), (22.5f, "story-04-thornmaw"),
            (27.2f, "story-05-voltrex"), (31.4f, "story-06-pyrax"), (38.4f, "story-07-cages"), (46.3f, "story-08-choma"),
            (51.8f, "story-09-how-to-play")
        };
        foreach (var frame in frames)
        {
            while (Time.unscaledTime - start < frame.at && EndingCutscene.IsPlaying)
                yield return null;
            if (!EndingCutscene.IsPlaying)
                break;
            yield return Shot(frame.name);
        }
        yield return WaitFor(() => GameObject.Find("TitleCard") != null || !EndingCutscene.IsPlaying, 20f);
        yield return Wait(2.2f);
        if (EndingCutscene.IsPlaying)
        {
            yield return Shot("story-10-title");
            EndingCutscene.SkipNow();
        }
        yield return WaitFor(() => !EndingCutscene.IsPlaying, 5f);
        yield return Wait(1f);
    }

    IEnumerator TitleAndMap()
    {
        yield return WaitFor(() => FindAnyObjectByType<TitleScreen>() != null, 10f);
        yield return Wait(0.5f);
        yield return Shot("01-title-screen");
        TitleScreen title = FindAnyObjectByType<TitleScreen>();
        if (title != null)
            typeof(TitleScreen).GetMethod("Dismiss", Hidden).Invoke(title, null);
        yield return Wait(1.5f);
        if (GameMenus.IsOpen)
        {
            yield return Shot("02-daily-gift");
            CloseMenus();
            yield return Wait(0.6f);
        }
        yield return Shot("03-world-map");
    }

    IEnumerator Menus()
    {
        GameMenus.OpenSettings(true);
        yield return Wait(0.8f);
        yield return Shot("06-settings");
        CloseMenus();
        yield return Wait(0.4f);
        GameMenus.OpenProfile();
        yield return Wait(0.8f);
        yield return Shot("07-player-profile");
        CloseMenus();
        yield return Wait(0.4f);
    }

    IEnumerator Stage1()
    {
        yield return OpenStage(1, "08-loading-screen");
        yield return WaitForPlanCard();
        yield return Wait(1f);
        yield return Shot("09-plan-card-tutorial");
        PressReady();
        yield return WaitFor(() => Enemy.ActiveEnemies.Count >= 2, 12f);
        yield return Wait(1.2f);

        // pull Choma down and a little left: the dotted line shows the path
        yield return Aim(new Vector2(0.55f, -2.3f));
        yield return Shot("10-aiming");
        LaunchController.TourRelease = true;
        yield return Wait(0.3f);
        yield return Shot("11-launch-and-bounce");
        yield return Wait(1.5f);

        // a combo: five hits in one launch
        StageStats.OnLaunch();
        int hits = 0;
        float until = Time.unscaledTime + 15f;
        while (hits < 5 && Time.unscaledTime < until)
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
        yield return Wait(0.25f);
        yield return Shot("17-combo");

        AdminCommands.Run("PAUSE", "");
        yield return Wait(0.6f);
        yield return Shot("13-pause-menu");
        AdminCommands.Run("RESUME", "");
        yield return Wait(0.6f);

        AdminCommands.Run("WIN", "");
        yield return Wait(2.6f);
        yield return Shot("12-stage-complete");
    }

    IEnumerator Progress()
    {
        AdminCommands.Run("UNLOCK", "");
        AdminCommands.Run("COINS", "450");
        LoadingScreen.LoadHub();
        yield return WaitFor(() => FindAnyObjectByType<GameHubController>() != null, 40f);
        yield return Wait(2f);
        CloseMenus();
        // unlocking everything brings up the NEW CHAPTER UNLOCKED card, which would cover the shots
        yield return WaitFor(() => GameObject.Find("NewChapterIntro") != null, 2f);
        CloseChapterCard();
        yield return Wait(0.6f);
        yield return Shot("14-world-map-progress");
        GameHubController hub = FindAnyObjectByType<GameHubController>();
        if (hub == null)
            yield break;
        typeof(GameHubController).GetMethod("OpenUpgrades", Hidden).Invoke(hub, null);
        yield return Wait(0.8f);
        yield return Shot("04-upgrades-tab");
        typeof(GameHubController).GetMethod("OpenBeasts", Hidden).Invoke(hub, null);
        yield return Wait(0.8f);
        yield return Shot("05-beasts-tab");
        typeof(GameHubController).GetMethod("OpenChapters", Hidden).Invoke(hub, null);
        yield return Wait(0.5f);
    }

    IEnumerator Stage5()
    {
        yield return OpenStage(5, null);
        yield return WaitForPlanCard();
        PressReady();
        yield return WaitFor(() => Enemy.ActiveEnemies.Count >= 4, 14f);
        yield return Wait(1f);
        AdminCommands.Run("AUTOSHOT", "");
        yield return Wait(1.4f);
        BeastController beast = BeastController.Active;
        if (beast != null)
        {
            PowerBurst.Trigger(BeastId.Choma, beast.transform.position + Vector3.up * 2f);
            yield return Wait(0.35f);
            yield return Shot("16-power-bumper-fireball-volley");
        }
    }

    IEnumerator Stage17()
    {
        yield return OpenStage(17, null);
        yield return WaitForPlanCard();
        yield return Wait(0.8f);
        yield return Shot("22-plan-card-mixed-elements");
    }

    IEnumerator Losing()
    {
        yield return OpenStage(3, null);
        yield return WaitForPlanCard();
        PressReady();
        yield return WaitFor(() => Enemy.ActiveEnemies.Count >= 3, 14f);
        AdminCommands.Run("RUSH", "");
        yield return Wait(3.2f);
        yield return Shot("20-enemies-reach-barrier");
        AdminCommands.Run("LOSE", "");
        yield return Wait(2.6f);
        yield return Shot("21-defeat-barrier-destroyed");
    }

    IEnumerator Boss()
    {
        yield return OpenStage(4, null);
        foreach (LaunchHint hint in FindObjectsByType<LaunchHint>())
            hint.enabled = false;
        yield return WaitForPlanCard();
        PressReady();
        yield return Wait(1f);
        AdminCommands.Run("BOSS", "");
        yield return Wait(0.8f);
        yield return Shot("24-boss-thornmaw-appears");
        yield return Wait(4f);
        Enemy boss = null;
        foreach (Enemy enemy in Enemy.ActiveEnemies)
            if (enemy != null && enemy.isBoss)
                boss = enemy;
        float until = Time.unscaledTime + 20f;
        while (boss != null && !boss.IsDead && boss.ShieldHits == 0 && Time.unscaledTime < until && boss.CurrentHealth > boss.MaxHealthTotal * 0.5f)
        {
            boss.TakeDamage(1);
            yield return Frames(2);
        }
        yield return Wait(1.6f);
        yield return Shot("25-boss-fight");
        // winning the boss stage frees Thistle (her cage gets its own pictures later)
        AdminCommands.Run("WIN", "");
        yield return Wait(5f);
        foreach (ThistleRescueSequence rescue in FindObjectsByType<ThistleRescueSequence>())
            Destroy(rescue.gameObject);
        yield return Wait(0.5f);
    }

    IEnumerator Online()
    {
        yield return BackToMap();
        OnlinePanel.Open(beast => PlaceholderArt.BeastPortraitArt(beast));
        yield return Wait(2.5f);
        yield return Shot("26-online-world-raid");
        Click("RANKS");
        yield return Wait(2f);
        yield return Shot("27-online-ranks");
        Click("TEAM");
        yield return Wait(1.5f);
        yield return Shot("28-online-team");
        Click("WORLD RAID");
        yield return Wait(1f);
    }

    IEnumerator PartyRaidShots()
    {
        if (!Click("PLAY TOGETHER"))
            PartyPanel.Open();
        yield return WaitFor(() => LanLink.State == LanLink.Role.Home || LanLink.State == LanLink.Role.Guest, 20f);
        yield return Wait(1.5f);
        yield return Shot("29-party-card");
        Party.Create();
        yield return WaitFor(() => Party.State == Party.Phase.Lobby, 20f);
        if (Party.State != Party.Phase.Lobby)
        {
            Note("   the party didn't open: " + Party.Problem);
            yield break;
        }

        // Kai joins from a second line, like a phone on the same Wi-Fi
        phone = new LanLive(() => LanLink.LiveEndPoint, "live/" + Party.Code);
        phone.Open((path, data, patch) => { phoneView.Apply(path, data, patch); phoneHeard = true; }, null);
        StartCoroutine(PhoneTicker());
        yield return WaitFor(() => phoneHeard, 10f);
        phone.Put("m/" + Friend, new Dictionary<string, object>
        {
            { "n", "Kai" }, { "b", (int)BeastId.Voltis }, { "a", (int)BeastId.Voltis }, { "pic", 0 },
            { "j", Party.Stamp() }, { "t", Party.Stamp() }, { "r", Party.Round }
        });
        phoneJoined = true;
        yield return WaitFor(() => Party.CanStart(out _), 10f);
        yield return Wait(1.2f);
        yield return Shot("30-party-lobby");

        Party.StartRaid();
        yield return WaitFor(() => FindAnyObjectByType<PartyRaidView>() != null, 60f);
        yield return Wait(1.5f);
        phone.Patch("s/" + Friend, new Dictionary<string, object> { { "k", "wait" }, { "d", 0 } });
        yield return WaitFor(() => PartyRaid.Started, 20f);
        yield return Wait(2.5f);

        // both aim: Kai's dotted line and ours
        BeastController beast = BeastController.Active;
        if (beast != null)
            padX = beast.transform.position.x;
        phone.Patch("s/" + Friend, new Dictionary<string, object> { { "k", "pad" }, { "ax", -0.42 }, { "ay", 0.91 }, { "p", 0.8 } });
        yield return Aim(new Vector2(0.6f, -2.2f));
        yield return Wait(0.5f);
        yield return Shot("31-party-aiming");
        LaunchController.TourRelease = true;
        yield return Wait(0.6f);
        phone.Patch("s/" + Friend, new Dictionary<string, object> { { "k", "lock" } });
        yield return WaitFor(() => PartyRaid.CountdownLeft >= 0f, 12f);
        yield return WaitFor(() => PartyRaid.CountdownLeft < 1.0f, 3f);
        yield return Shot("32-party-countdown");
        mirror = true;
        yield return WaitFor(() => Time.unscaledTime - PartyRaid.GoAt < 2f, 6f);
        yield return Wait(0.9f);
        yield return Shot("33-party-launch-together");
        phone.Patch("s/" + Friend, new Dictionary<string, object> { { "d", 140 } });
        yield return Wait(3f);
        mirror = false;
        Party.CallOver();
        yield return Wait(3.5f);
        yield return Shot("34-party-results");
        Party.Leave();
        phone.Close();
        phone = null;
        RaidDirector.End();
        GameTime.SetBase(1f);
    }

    IEnumerator Cages()
    {
        yield return BackToMap();
        BeastId[] beasts = { BeastId.Thistle, BeastId.Mossback, BeastId.Voltis, BeastId.Ripple };
        foreach (BeastId beast in beasts)
        {
            ThistleRescueSequence scene = ThistleRescueSequence.PlayFor(beast, PlaceholderArt.BeastPortraitArt(beast), null, false);
            float start = Time.unscaledTime;
            (float at, string name)[] frames = { (1.7f, "1-strain"), (2.3f, "2-break"), (4.4f, "3-free") };
            foreach (var frame in frames)
            {
                while (Time.unscaledTime - start < frame.at)
                    yield return null;
                yield return Shot("35-cage-" + beast.ToString().ToLowerInvariant() + "-" + frame.name);
            }
            if (scene != null)
                Destroy(scene.gameObject);
            yield return Wait(0.5f);
        }
    }

    IEnumerator Ending()
    {
        EndingCutscene.Play(null, GameDifficulty.Medium, true);
        float start = Time.unscaledTime;
        (float at, string name)[] frames = { (5.5f, "ending-1-pyrax-falls"), (14.5f, "ending-2-rift-closes"), (22.5f, "ending-3-lands-heal"), (52f, "ending-4-beasts-home") };
        foreach (var frame in frames)
        {
            while (Time.unscaledTime - start < frame.at && EndingCutscene.IsPlaying)
                yield return null;
            if (!EndingCutscene.IsPlaying)
                yield break;
            yield return Shot(frame.name);
        }
        yield return WaitFor(() => GameObject.Find("Photo") != null || !EndingCutscene.IsPlaying, 40f);
        yield return Wait(1.8f);
        yield return Shot("ending-5-group-photo");
        yield return WaitFor(() => GameObject.Find("CreditsRoll") != null || !EndingCutscene.IsPlaying, 20f);
        yield return Wait(6.8f);
        yield return Shot("ending-6-credits");
        yield return WaitFor(() => GameObject.Find("TitleCard") != null || !EndingCutscene.IsPlaying, 40f);
        yield return Wait(2.6f);
        yield return Shot("ending-7-title");
        EndingCutscene.SkipNow();
        yield return Wait(1f);
    }

    // --- the second player's line: heartbeat, and its Beast's flight (our own path, mirrored) ---

    IEnumerator PhoneTicker()
    {
        float nextBeat = 0f, nextSend = 0f, nextSample = 0f, flightStart = -1f;
        long flight = 0;
        List<string> samples = new List<string>();
        while (phone != null)
        {
            phone.Tick();
            if (phoneJoined && Time.unscaledTime >= nextBeat)
            {
                nextBeat = Time.unscaledTime + 3f;
                phone.Patch("m/" + Friend, new Dictionary<string, object> { { "t", Party.Stamp() } });
            }
            BeastController beast = BeastController.Active;
            if (mirror && beast != null && beast.State != BeastState.AtPad)
            {
                if (flightStart < 0f)
                {
                    flightStart = Time.time;
                    flight++;
                    samples.Clear();
                }
                float t = Time.time - flightStart;
                if (t >= nextSample)
                {
                    nextSample = t + 1f / 15f;
                    Vector3 p = beast.transform.position;
                    samples.Add(F(t) + "," + F(2f * padX - p.x) + "," + F(p.y));
                    if (samples.Count > 6)
                        samples.RemoveAt(0);
                }
                if (Time.unscaledTime >= nextSend && samples.Count > 0)
                {
                    nextSend = Time.unscaledTime + 0.18f;
                    phone.Patch("s/" + Friend, new Dictionary<string, object> { { "k", "fly" }, { "fl", flight }, { "f", string.Join("|", samples) } });
                }
            }
            yield return null;
        }
    }

    static string F(float value)
    {
        return value.ToString("0.00", CultureInfo.InvariantCulture);
    }

    // --- helpers ---

    // runs one step; a step that breaks or takes too long is written down and the tour goes on
    IEnumerator Run(string name, IEnumerator body)
    {
        if (!Wanted(name))
        {
            // a skipped story film still has to get out of the way (it plays by itself on a fresh save)
            if (name == "story film")
            {
                yield return WaitFor(() => EndingCutscene.IsPlaying, 15f);
                if (EndingCutscene.IsPlaying)
                    EndingCutscene.SkipNow();
                yield return WaitFor(() => !EndingCutscene.IsPlaying, 5f);
                yield return Wait(1f);
            }
            yield break;
        }
        Note("== " + name);
        GameTime.SetBase(1f);
        Time.timeScale = 1f;
        float giveUp = Time.realtimeSinceStartup + 240f;
        Stack<IEnumerator> stack = new Stack<IEnumerator>();
        stack.Push(body);
        while (stack.Count > 0)
        {
            if (Time.realtimeSinceStartup > giveUp)
            {
                Note("   gave up: took too long");
                yield break;
            }
            IEnumerator top = stack.Peek();
            bool more;
            try
            {
                more = top.MoveNext();
            }
            catch (Exception e)
            {
                Note("   FAILED: " + e.GetType().Name + ": " + e.Message);
                yield break;
            }
            if (!more)
            {
                stack.Pop();
                continue;
            }
            if (top.Current is IEnumerator nested)
            {
                stack.Push(nested);
                continue;
            }
            yield return top.Current;
        }
    }

    IEnumerator Shot(string name)
    {
        yield return new WaitForEndOfFrame();
        Texture2D picture = ScreenCapture.CaptureScreenshotAsTexture(2);
        File.WriteAllBytes(Path.Combine(folder, name + ".png"), picture.EncodeToPNG());
        Destroy(picture);
        shots++;
        Note("   picture " + name);
    }

    // a pretend finger: press on the Beast, then pull (in world units, down = aim up)
    IEnumerator Aim(Vector2 pull)
    {
        BeastController beast = BeastController.Active;
        Camera cam = Camera.main;
        if (beast == null || cam == null)
            yield break;
        Vector2 start = cam.WorldToScreenPoint(beast.transform.position);
        LaunchController.TourPoint = start;
        LaunchController.TourPress = true;
        yield return Frames(3);
        Vector2 end = cam.WorldToScreenPoint(beast.transform.position + (Vector3)pull);
        for (int i = 1; i <= 24; i++)
        {
            LaunchController.TourPoint = Vector2.Lerp(start, end, i / 24f);
            yield return null;
        }
        yield return Wait(0.5f);
    }

    IEnumerator OpenStage(int number, string loadingShot)
    {
        // going stage to stage, the old stage is still there for a moment: wait for the new one
        StageManager old = FindAnyObjectByType<StageManager>();
        WaveManager oldWaves = WaveManager.Current;
        if (!LoadingScreen.LoadStage(number))
        {
            Note("   stage " + number + " didn't open");
            yield break;
        }
        yield return Frames(2);
        if (loadingShot != null)
        {
            // the card fades in over 0.2 s, so wait until it's all there
            yield return Wait(0.45f);
            yield return Shot(loadingShot);
        }
        yield return WaitFor(() =>
        {
            StageManager now = FindAnyObjectByType<StageManager>();
            return now != null && now != old && WaveManager.Current != null && WaveManager.Current != oldWaves;
        }, 60f);
        yield return Frames(20);
    }

    IEnumerator WaitForPlanCard()
    {
        yield return WaitFor(() => WaveManager.Current != null && WaveManager.Current.ReadyButtonRect != null, 20f);
    }

    static void PressReady()
    {
        WaveManager waves = WaveManager.Current;
        if (waves != null)
            waves.PressReady();
    }

    IEnumerator BackToMap()
    {
        if (FindAnyObjectByType<GameHubController>() != null)
            yield break;
        LoadingScreen.LoadHub();
        yield return WaitFor(() => FindAnyObjectByType<GameHubController>() != null, 40f);
        yield return Wait(2f);
        CloseMenus();
    }

    static IEnumerator WaitFor(Func<bool> ready, float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (!ready() && Time.realtimeSinceStartup < until)
            yield return null;
    }

    static IEnumerator Wait(float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until)
            yield return null;
    }

    static IEnumerator Frames(int count)
    {
        for (int i = 0; i < count; i++)
            yield return null;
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
        foreach (GameMenus menu in FindObjectsByType<GameMenus>())
            Destroy(menu.gameObject);
    }

    // the NEW CHAPTER UNLOCKED card on the map (it can come back once per chapter)
    static void CloseChapterCard()
    {
        GameObject card;
        while ((card = GameObject.Find("NewChapterIntro")) != null)
            DestroyImmediate(card);
    }

    // -docSteps "stage 1,progress" runs just those steps (all of them when it's missing)
    static bool Wanted(string step)
    {
        string steps = ArgAfter("-docSteps");
        if (string.IsNullOrEmpty(steps))
            return true;
        foreach (string one in steps.Split(','))
            if (one.Trim().Equals(step, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    // taps a button by the start of its label (like a player would)
    static bool Click(string label)
    {
        foreach (Button button in FindObjectsByType<Button>())
        {
            if (!button.isActiveAndEnabled || !button.interactable)
                continue;
            TMP_Text text = button.GetComponentInChildren<TMP_Text>();
            if (text != null && text.text.Trim().StartsWith(label, StringComparison.OrdinalIgnoreCase))
            {
                button.onClick.Invoke();
                return true;
            }
        }
        return false;
    }

    static string ArgAfter(string flag)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == flag)
                return args[i + 1];
        return null;
    }

    void Note(string line)
    {
        log.Add(DateTime.Now.ToString("HH:mm:ss") + " " + line);
        Debug.Log("DocTour: " + line);
    }
}
#endif

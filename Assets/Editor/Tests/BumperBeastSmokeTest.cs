#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

// a quick check that the stages still work: it plays a few stages for real and looks at the camera,
// the walls and the bumpers on different phone shapes. run it from Window > General > Test Runner
// (EditMode tab, "Run All"). pictures of each screen shape go to Logs/SmokeTest (not saved in git)
public class BumperBeastSmokeTest
{
    // width x height of the screens we try: 9:16, 9:19.5, 9:20, 9:21 and a 3:4 tablet
    private static readonly Vector2Int[] Screens =
    {
        new Vector2Int(540, 960), new Vector2Int(540, 1170), new Vector2Int(540, 1200),
        new Vector2Int(540, 1260), new Vector2Int(720, 960)
    };

    private static readonly string[] Stages =
    {
        "Assets/Scenes/stage-1.unity", "Assets/Scenes/stage-4.unity",
        "Assets/Scenes/stage-5_Earth.unity", "Assets/Scenes/stage-12_Electric.unity",
        "Assets/Scenes/stage-20_Fire.unity"
    };

    private readonly List<string> problems = new List<string>();
    private readonly List<string> errors = new List<string>();
    private readonly StringBuilder report = new StringBuilder();

    // v1.9: the checks take longer than the test runner's normal 3 minutes now
    [UnityTest, Timeout(1200000)]
    public IEnumerator StagesFitEveryScreen()
    {
        yield return new EnterPlayMode();
        Application.logMessageReceived += CollectErrors;
        LogAssert.ignoreFailingMessages = true;
        string shots = Environment("BUMPER_SMOKE_SHOTS", Path.GetFullPath("Logs/SmokeTest"));
        Directory.CreateDirectory(shots);

        foreach (string stage in Stages)
        {
            AsyncOperation loading = EditorSceneManager.LoadSceneAsyncInPlayMode(stage,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loading.isDone)
                yield return null;
            for (int frame = 0; frame < 10; frame++)
                yield return null;

            string name = Path.GetFileNameWithoutExtension(stage);
            Camera camera = Camera.main;
            if (camera == null || camera.GetComponent<CameraFit>() == null)
            {
                problems.Add(name + ": the camera has no CameraFit");
                continue;
            }
            CheckLayout(name);
            // the stage's moving ambience (leaves, dust, rain, bubbles or embers)
            StageAmbience ambience = Object.FindAnyObjectByType<StageAmbience>();
            if (ambience == null || ambience.transform.childCount < 5)
                problems.Add(name + ": the stage ambience is missing");
            else
                report.AppendLine(name + ": ambience with " + ambience.transform.childCount + " moving pieces");

            foreach (Vector2Int screen in Screens)
            {
                RenderTexture target = new RenderTexture(screen.x, screen.y, 24);
                camera.targetTexture = target;
                for (int frame = 0; frame < 3; frame++)
                    yield return null;
                Physics2D.SyncTransforms();
                CheckFit(name, camera, screen);
                Capture(camera, target, Path.Combine(shots, name + "_" + screen.x + "x" + screen.y + ".png"));
                camera.targetTexture = null;
                Object.Destroy(target);
            }
        }

        yield return CheckShot();
        CheckPowerMeter();
        CheckBarrierHeal();
        yield return CheckStagger();
        CheckAim();
        yield return CheckIdleAndArt(shots);
        yield return CheckSkillEffects(shots);
        yield return CheckLaunchHint(shots);
        yield return CheckLoadingCards(shots);
        yield return CheckBeastsTab(shots);
        yield return CheckEnemyLife(shots);
        yield return CheckAdminRemote(shots);
        yield return CheckOnline(shots);
        yield return CheckVersion18(shots);
        yield return CheckVersion19();
        foreach (string[] boss in Bosses)
            yield return CheckBoss(boss[0], boss[1], shots);

        Application.logMessageReceived -= CollectErrors;
        string summary = "SMOKE TEST REPORT\n" + report + "\nerrors logged: " + errors.Count +
            (errors.Count > 0 ? "\n" + string.Join("\n", errors) : string.Empty) +
            "\nproblems: " + problems.Count + (problems.Count > 0 ? "\n" + string.Join("\n", problems) : string.Empty);
        Debug.Log(summary);
        File.WriteAllText(Path.Combine(shots, "report.txt"), summary);
        // leaving play mode can reload the scripts, so the result is kept in the editor session
        UnityEditor.SessionState.SetString(ResultKey, string.Join("\n", problems));
        yield return new ExitPlayMode();

        string found = UnityEditor.SessionState.GetString(ResultKey, string.Empty);
        UnityEditor.SessionState.EraseString(ResultKey);
        Assert.IsTrue(found.Length == 0, found);
    }

    private const string ResultKey = "BumperBeast.SmokeTest.Problems";

    // fix 1: the side walls sit exactly at the screen edges, the whole field fits, and every bumper is
    // on screen with at least one bumper width of space to the walls
    void CheckFit(string stage, Camera camera, Vector2Int screen)
    {
        float aspect = (float)screen.x / screen.y;
        float halfWidth = camera.orthographicSize * camera.aspect;
        float expectedSize = Mathf.Max(9f, CameraFit.DesignHalfWidth / aspect);
        string shape = stage + " " + screen.x + "x" + screen.y;
        if (Mathf.Abs(camera.orthographicSize - expectedSize) > 0.01f)
            problems.Add(shape + ": camera size " + camera.orthographicSize + ", expected " + expectedSize);
        if (halfWidth < CameraFit.DesignHalfWidth - 0.01f)
            problems.Add(shape + ": the field is cut off (view half width " + halfWidth + ")");

        Collider2D left = Wall("wall-left"), right = Wall("wall-right");
        if (left == null || right == null)
            problems.Add(shape + ": side walls not found");
        else
        {
            if (Mathf.Abs(left.bounds.max.x + halfWidth) > 0.02f || Mathf.Abs(right.bounds.min.x - halfWidth) > 0.02f)
                problems.Add(shape + ": walls at " + left.bounds.max.x + " / " + right.bounds.min.x +
                    " but the screen edges are at +-" + halfWidth);
        }

        int bumpers = 0;
        foreach (Bumper bumper in Bumper.All)
        {
            if (bumper == null)
                continue;
            bumpers++;
            float radius = CameraFit.WorldRadius(bumper, 0.55f);
            Vector2 position = bumper.transform.position;
            float wallSpace = CameraFit.DesignHalfWidth - Mathf.Abs(position.x - CameraFit.FieldCenterX) - radius;
            if (wallSpace < radius * 2f - 0.01f)
                problems.Add(shape + ": " + bumper.name + " at " + position + " is only " + wallSpace.ToString("0.00") +
                    " from a wall");
            if (Mathf.Abs(position.y - camera.transform.position.y) + radius > camera.orthographicSize)
                problems.Add(shape + ": " + bumper.name + " at " + position + " is off screen");
        }
        report.AppendLine(shape + ": camera size " + camera.orthographicSize.ToString("0.00") + ", walls at +-" +
            halfWidth.ToString("0.00") + ", " + bumpers + " bumpers OK");
    }

    // fix 2: bounce power stops at its maximum, a SWAP recall locks the next launch for a moment,
    // and a real shot comes back by itself, with a quick flight back to the pad
    IEnumerator CheckShot()
    {
        AsyncOperation loading = EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/stage-5_Earth.unity",
            new LoadSceneParameters(LoadSceneMode.Single));
        while (!loading.isDone)
            yield return null;
        for (int frame = 0; frame < 10; frame++)
            yield return null;

        BeastController beast = BeastController.Active;
        Rigidbody2D body = beast != null ? beast.GetComponent<Rigidbody2D>() : null;
        if (beast == null || body == null)
        {
            problems.Add("shot: no Beast in stage 5");
            yield break;
        }
        GameTuning tuning = GameTuning.Get;

        beast.NotifyLaunched();
        for (int hit = 0; hit < 10; hit++)
            beast.GainBouncePower();
        if (beast.BouncePower != tuning.bouncePowerMax)
            problems.Add("shot: bounce power went to " + beast.BouncePower + ", the most is " + tuning.bouncePowerMax);
        beast.BeginReturn();
        while (beast.State != BeastState.AtPad)
            yield return null;
        if (beast.BouncePower != 0)
            problems.Add("shot: bounce power stayed after the shot (" + beast.BouncePower + ")");

        // SWAP while flying calls the Beast back: then SWAP waits, but launching is never locked
        PadSwapSystem swap = Object.FindAnyObjectByType<PadSwapSystem>();
        body.linearVelocity = new Vector2(0.5f, 6f);
        beast.NotifyLaunched();
        if (swap != null)
            swap.SwapToNextBeast();
        if (swap == null || !swap.IsSwapCoolingDown)
            report.AppendLine("swap: skipped the recall check (no second Beast in the squad)");
        else
        {
            if (beast.IsLaunchLocked)
                problems.Add("swap: a recall locked launching (only SWAP should wait)");
            // (WaitForSeconds doesn't wait in this kind of test, so we count the time ourselves)
            float coolEnds = Time.time + tuning.recallSwapCooldown + 0.1f;
            while (Time.time < coolEnds)
                yield return null;
            if (swap.IsSwapCoolingDown)
                problems.Add("swap: the SWAP wait after a recall did not end");
            else
                report.AppendLine("swap: a recall made SWAP wait " + tuning.recallSwapCooldown + " s, launching stayed free");
        }
        while (beast.State != BeastState.AtPad)
            yield return null;

        // a real launch: straight up, then wait for the Beast to come back by itself
        body.linearVelocity = new Vector2(2f, 8.5f);
        beast.NotifyLaunched();
        float launched = Time.time, returning = -1f, landed = -1f;
        int bounces = 0;
        while (Time.time - launched < tuning.returnAfterSeconds + 2f)
        {
            if (returning < 0f && beast.State == BeastState.Returning)
                returning = Time.time;
            if (beast.State == BeastState.Flying || beast.State == BeastState.UsingSkill)
                bounces = beast.ShotBounces;
            if (returning >= 0f && beast.State == BeastState.AtPad)
            {
                landed = Time.time;
                break;
            }
            yield return null;
        }
        if (returning < 0f || landed < 0f)
            problems.Add("shot: the Beast did not come back to the pad by itself");
        else
        {
            if (returning - launched > tuning.returnAfterSeconds + 0.2f)
                problems.Add("shot: it flew " + (returning - launched).ToString("0.00") + " s before coming back");
            if (landed - returning > 0.4f)
                problems.Add("shot: the flight back took " + (landed - returning).ToString("0.00") + " s");
            report.AppendLine("shot: flew " + (returning - launched).ToString("0.00") + " s with " + bounces +
                " bounces, flight back " + (landed - returning).ToString("0.00") + " s");
        }
    }

    // fix 3: green hits fill the POWER meter, and a full meter turns a green bumper into a red Power Bumper
    void CheckPowerMeter()
    {
        PowerMeter meter = PowerMeter.Current;
        if (meter == null || GameObject.Find("PowerPanel") == null)
        {
            problems.Add("power meter: not in the stage");
            return;
        }
        Bumper green = null;
        foreach (Bumper bumper in Bumper.All)
        {
            if (bumper != null && bumper.type == BumperType.Green && !bumper.isBramble)
                green = bumper;
        }
        if (green == null)
        {
            problems.Add("power meter: no green bumper in stage 5");
            return;
        }
        for (int hit = 0; hit < GameTuning.Get.powerMeterHits; hit++)
            PowerMeter.GreenHit(green);
        Bumper power = null;
        foreach (Bumper bumper in Bumper.All)
        {
            if (bumper != null && bumper.IsPowerBumper)
                power = bumper;
        }
        if (power == null)
            problems.Add("power meter: full, but no Power Bumper appeared");
        else
        {
            SpriteRenderer look = power.GetComponent<SpriteRenderer>();
            if (power.redSprite == null || look == null || look.sprite != power.redSprite)
                problems.Add("power meter: the Power Bumper doesn't use the red picture");
            report.AppendLine("power meter: " + GameTuning.Get.powerMeterHits + " green hits made " + power.name + " the Power Bumper");
        }
    }

    // fix 4: every stage has its own fixed bumpers: the right number, outside the middle lane
    // (so a straight shot always works) and off the enemy path
    void CheckLayout(string stage)
    {
        int expected = stage == "stage-1" || stage == "stage-4" ? 3
            : stage == "stage-5_Earth" ? 4
            : stage == "stage-12_Electric" ? 5 : 6;
        WaveManager waves = WaveManager.Current;
        List<Vector2> route = new List<Vector2>();
        if (waves != null && waves.routeWaypoints != null)
        {
            foreach (Transform point in waves.routeWaypoints)
            {
                if (point != null)
                    route.Add(point.position);
            }
        }

        int count = 0;
        foreach (Bumper bumper in Bumper.All)
        {
            if (bumper == null || bumper.isBramble)
                continue;
            count++;
            Vector2 p = bumper.transform.position;
            if (Mathf.Abs(p.x - CameraFit.FieldCenterX) < 1.19f)
                problems.Add(stage + ": " + bumper.name + " at " + p + " blocks the straight shot up the middle");
            float path = float.MaxValue;
            for (int i = 0; i + 1 < route.Count; i++)
            {
                Vector2 a = route[i], ab = route[i + 1] - a;
                float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                path = Mathf.Min(path, Vector2.Distance(p, a + ab * t));
            }
            if (path < 0.99f)
                problems.Add(stage + ": " + bumper.name + " at " + p + " sits on the enemy path");
        }
        if (count != expected)
            problems.Add(stage + ": " + count + " bumpers, the layout has " + expected);
        report.AppendLine(stage + ": " + count + " bumpers in their layout spots");
    }

    // fix 5: clearing a wave gives 1 barrier health back (not above full, not after the last wave)
    void CheckBarrierHeal()
    {
        StageManager stage = Object.FindAnyObjectByType<StageManager>();
        System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        System.Reflection.FieldInfo health = typeof(StageManager).GetField("barrierHealth", hidden);
        System.Reflection.MethodInfo cleared = typeof(StageManager).GetMethod("OnWaveCleared", hidden);
        if (stage == null || health == null || cleared == null)
        {
            problems.Add("barrier heal: StageManager not found");
            return;
        }
        int full = stage.barrierMaxHealth;
        health.SetValue(stage, full - 2);
        cleared.Invoke(stage, new object[] { 0, false });
        int afterOne = (int)health.GetValue(stage);
        cleared.Invoke(stage, new object[] { 1, true });
        int afterLast = (int)health.GetValue(stage);
        health.SetValue(stage, full);
        cleared.Invoke(stage, new object[] { 0, false });
        int whenFull = (int)health.GetValue(stage);
        if (afterOne != full - 1 || afterLast != full - 1 || whenFull != full)
            problems.Add("barrier heal: " + (full - 2) + " -> " + afterOne + " after a wave, " + afterLast +
                " after the last wave, " + whenFull + " when full (max " + full + ")");
        else
            report.AppendLine("barrier heal: " + (full - 2) + " -> " + afterOne + " after a wave, nothing after the last wave or when full");
    }

    // fix 5: a hit enemy stands still for a moment, then walks on
    IEnumerator CheckStagger()
    {
        WaveManager waves = WaveManager.Current;
        Enemy prefab = null;
        if (waves != null && waves.waves != null)
        {
            foreach (EnemyWave wave in waves.waves)
            {
                if (wave != null && wave.spawnTable != null && wave.spawnTable.Length > 0 && wave.spawnTable[0].prefab != null)
                {
                    prefab = wave.spawnTable[0].prefab;
                    break;
                }
            }
        }
        if (prefab == null)
        {
            problems.Add("stagger: no enemy to test with");
            yield break;
        }

        Enemy enemy = Object.Instantiate(prefab, new Vector3(0f, 4f, 0f), Quaternion.identity);
        enemy.SetRoute(waves.routeWaypoints, 0f, 1);
        for (int frame = 0; frame < 5; frame++)
            yield return null;
        enemy.TakeDamage(1);
        Vector2 hitAt = enemy.transform.position;
        float stopFor = GameTuning.Get.staggerSeconds;
        float until = Time.time + stopFor * 0.7f;
        while (Time.time < until && enemy != null)
            yield return null;
        float stood = enemy != null ? Vector2.Distance(hitAt, enemy.transform.position) : -1f;
        until = Time.time + stopFor + 0.3f;
        while (Time.time < until && enemy != null)
            yield return null;
        float walked = enemy != null ? Vector2.Distance(hitAt, enemy.transform.position) : -1f;
        if (stood < 0f || stood > 0.01f || walked < 0.05f)
            problems.Add("stagger: moved " + stood.ToString("0.000") + " while staggered and " + walked.ToString("0.000") + " after");
        else
            report.AppendLine("stagger: stood still for " + stopFor + " s after a hit, then walked on");
        if (enemy != null)
            Object.Destroy(enemy.gameObject);
    }

    // fix 6: full-power shots, the bumper magnet and the bumper highlight on the aim line.
    // it only reads your settings (they're saved on this computer), it never changes them
    void CheckAim()
    {
        LaunchController launcher = Object.FindAnyObjectByType<LaunchController>();
        Rigidbody2D body = launcher != null ? launcher.GetComponent<Rigidbody2D>() : null;
        System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        System.Reflection.MethodInfo aimToLaunch = typeof(LaunchController).GetMethod("AimToLaunch", hidden);
        System.Reflection.MethodInfo magnet = typeof(LaunchController).GetMethod("ApplyBumperMagnet", hidden);
        System.Reflection.MethodInfo trajectory = typeof(LaunchController).GetMethod("UpdateTrajectory", hidden);
        System.Reflection.MethodInfo hide = typeof(LaunchController).GetMethod("HideTrajectory", hidden);
        System.Reflection.FieldInfo highlight = typeof(LaunchController).GetField("bumperHighlight", hidden);
        if (launcher == null || body == null || aimToLaunch == null || magnet == null || trajectory == null || highlight == null)
        {
            problems.Add("aim: LaunchController parts not found");
            return;
        }

        // a short pull still launches at full power when the setting is on
        Vector2 shortPull = (Vector2)aimToLaunch.Invoke(launcher, new object[] { new Vector2(0f, 0.5f) });
        bool full = Mathf.Abs(shortPull.magnitude - launcher.maxDragDistance) < 0.01f;
        if (Difficulty.FullPowerShots != full)
            problems.Add("aim: full-power shots is " + Difficulty.FullPowerShots + " but a short pull gave " + shortPull.magnitude);

        // the nearest bumper above the pad: aim so the line just misses it
        Bumper target = null;
        foreach (Bumper bumper in Bumper.All)
        {
            if (bumper != null && !bumper.isBramble && bumper.transform.position.y > body.position.y &&
                (target == null || Vector2.Distance(bumper.transform.position, body.position) <
                    Vector2.Distance(target.transform.position, body.position)))
                target = bumper;
        }
        if (target == null)
        {
            problems.Add("aim: no bumper to aim at");
            return;
        }
        Vector2 toBumper = (Vector2)target.transform.position - body.position;
        float touch = CameraFit.WorldRadius(target, 0.55f) + CameraFit.WorldRadius(launcher, 0.5f);
        float distance = toBumper.magnitude;
        float missAngle = Mathf.Asin(Mathf.Clamp01((touch + 0.1f) / distance));
        Vector2 aim = Rotate(toBumper.normalized, missAngle * Mathf.Rad2Deg);
        Vector2 pulled = (Vector2)magnet.Invoke(launcher, new object[] { aim });
        float sideAfter = Mathf.Abs(pulled.x * toBumper.y - pulled.y * toBumper.x);
        float needed = (missAngle - Mathf.Asin(Mathf.Clamp01(touch * 0.7f / distance))) * Mathf.Rad2Deg;
        float allowed = GameTuning.Get.magnetDegrees * Difficulty.AssistStrength * GameSettings.AimAssistScale;
        bool shouldPull = allowed >= needed;
        if (shouldPull && sideAfter >= touch)
            problems.Add("aim: the magnet did not pull the line onto " + target.name);
        if (!shouldPull && Vector2.Angle(aim, pulled) > 0.01f)
            problems.Add("aim: the magnet turned the line with assist " + allowed.ToString("0.0") + " degrees");
        report.AppendLine("aim: full power " + Difficulty.FullPowerShots + ", magnet " +
            (shouldPull ? "pulled a near miss onto " + target.name : "off for this difficulty/setting (needs " +
            needed.ToString("0.0") + ", has " + allowed.ToString("0.0") + " degrees)"));

        // aiming straight at the bumper lights it up
        trajectory.Invoke(launcher, new object[] { toBumper.normalized, 9f });
        SpriteRenderer ring = highlight.GetValue(launcher) as SpriteRenderer;
        if (ring == null || !ring.enabled || Vector2.Distance(ring.transform.position, target.transform.position) > 0.01f)
            problems.Add("aim: aiming at " + target.name + " did not light it up");
        else
            report.AppendLine("aim: the aim line lights up " + target.name + " when it's going to hit it");
        if (hide != null)
            hide.Invoke(launcher, null);
    }

    // fix 7 + 8: the new Mossback and Voltis art on the pad (pictures), and the Beast gently bobs while it waits
    IEnumerator CheckIdleAndArt(string shots)
    {
        BeastController beast = BeastController.Active;
        LaunchController launcher = beast != null ? beast.GetComponent<LaunchController>() : null;
        Camera camera = Camera.main;
        if (beast == null || launcher == null || camera == null)
        {
            problems.Add("idle: no Beast in stage 5");
            yield break;
        }
        while (beast.State != BeastState.AtPad)
            yield return null;

        float lowest = float.MaxValue, highest = float.MinValue;
        float until = Time.time + 2f;
        while (Time.time < until)
        {
            float y = beast.transform.position.y;
            lowest = Mathf.Min(lowest, y);
            highest = Mathf.Max(highest, y);
            yield return null;
        }
        float bob = highest - lowest;
        if (bob < 0.01f || bob > 0.2f)
            problems.Add("idle: the Beast moved " + bob.ToString("0.000") + " up and down on the pad (expected a gentle bob)");
        else
            report.AppendLine("idle: bobs " + bob.ToString("0.000") + " units on the pad");

        foreach (BeastId id in new[] { BeastId.Voltis, BeastId.Mossback, BeastId.Ripple })
        {
            beast.SetActiveBeast(id);
            launcher.PlaySwapPop();
            for (int frame = 0; frame < 20; frame++)
                yield return null;
            SpriteRenderer look = beast.GetComponent<SpriteRenderer>();
            Sprite art = PlaceholderArt.BeastIdle(id);
            Sprite[] frames = PlaceholderArt.BeastIdleFrames(id);
            if (frames == null || frames.Length < 16)
                problems.Add("art: " + id + " has no idle animation frames in Placeholders/Frames");
            // the idle animation plays on the pad: the picture changes within a second
            HashSet<Sprite> seen = new HashSet<Sprite>();
            float watchUntil = Time.time + 1.2f;
            while (Time.time < watchUntil && look != null)
            {
                seen.Add(look.sprite);
                yield return null;
            }
            bool fromFrames = frames != null && look != null && System.Array.IndexOf(frames, look.sprite) >= 0;
            Sprite ball = PlaceholderArt.BeastBall(id);
            if (art == null || look == null || (!fromFrames && look.sprite != art && look.sprite != ball))
                problems.Add("art: " + id + " on the pad doesn't use Beast_" + id + "_Idle or its frames");
            else if (Mathf.Abs(art.bounds.size.x - 1.22f) > 0.02f)
                problems.Add("art: " + id + " is " + art.bounds.size.x.ToString("0.00") + " wide, Choma is 1.22");
            else if (frames != null && Mathf.Abs(frames[0].bounds.size.x - art.bounds.size.x) > 0.02f)
                problems.Add("art: " + id + "'s idle frames are " + frames[0].bounds.size.x.ToString("0.00") +
                    " wide, its picture is " + art.bounds.size.x.ToString("0.00"));
            else if (seen.Count < 3)
                problems.Add("art: " + id + "'s idle animation isn't playing (" + seen.Count + " pictures in 1.2 s)");
            else
                report.AppendLine("art: " + id + " plays " + seen.Count + " idle pictures in 1.2 s on the pad");
            if (ball == null || Mathf.Abs(ball.bounds.size.x - 1.22f) > 0.02f)
                problems.Add("art: " + id + "'s ball picture is missing or not 1.22 wide");
            RenderTexture target = new RenderTexture(540, 1200, 24);
            camera.targetTexture = target;
            for (int frame = 0; frame < 3; frame++)
                yield return null;
            Capture(camera, target, Path.Combine(shots, "pad_" + id + ".png"));
            camera.targetTexture = null;
            Object.Destroy(target);
        }
        report.AppendLine("art: Voltis, Mossback and Ripple use the new pictures on the pad (1.22 wide, like Choma)");
    }

    // every Beast's skill shows its effect pictures (Assets/Resources/Fx), with a picture of each
    IEnumerator CheckSkillEffects(string shots)
    {
        BeastController beast = BeastController.Active;
        LaunchController launcher = beast != null ? beast.GetComponent<LaunchController>() : null;
        Rigidbody2D body = beast != null ? beast.GetComponent<Rigidbody2D>() : null;
        Camera camera = Camera.main;
        if (beast == null || launcher == null || body == null || camera == null)
        {
            problems.Add("skills: no Beast in stage 5");
            yield break;
        }
        // the first picture of each Beast's effect (Thistle uses its own vine frames)
        string[] wanted = { "FlameBurst", "Thistle", "HeavyKnock", "ZapImpact", "SplashWave" };
        // (Thunder Dash sparks where Voltis starts; Bubble Trap sends out a splash ring)
        System.Reflection.PropertyInfo cooldown = typeof(BeastController).GetProperty("CooldownRemaining");
        for (int index = 0; index < BeastRoster.AllBeasts.Length; index++)
        {
            BeastId id = BeastRoster.AllBeasts[index];
            while (beast.State != BeastState.AtPad)
                yield return null;
            beast.SetActiveBeast(id);
            launcher.PlaySwapPop();
            yield return null;
            body.linearVelocity = new Vector2(0.5f, 6f);
            beast.NotifyLaunched();
            float flyUntil = Time.time + 0.25f;
            while (Time.time < flyUntil)
                yield return null;
            if (cooldown != null)
                cooldown.SetValue(beast, 0f);
            // counted right away: frames are slow in batch mode and a short spark can be over by the next one
            beast.ActivateSkill();

            int shown = 0;
            foreach (SpriteFlipbookFx fx in Object.FindObjectsByType<SpriteFlipbookFx>())
            {
                Sprite sprite = fx.Renderer != null ? fx.Renderer.sprite : null;
                if (sprite != null && (sprite.name.StartsWith(wanted[index]) || sprite.texture.name.StartsWith(wanted[index])))
                    shown++;
            }
            if (shown == 0)
                problems.Add("skills: " + id + "'s skill showed no effect picture");
            else
                report.AppendLine("skills: " + id + " (" + BeastRoster.GetAbilityName(id) + ") shows " + shown + " effect picture(s)");
            yield return CaptureNow(shots, "skill_" + id + ".png", 1);
            beast.BeginReturn();
        }
        while (beast.State != BeastState.AtPad)
            yield return null;
        beast.SetActiveBeast(BeastId.Choma);
        launcher.PlaySwapPop();
    }

    // the loading cards use the painted art (the cover when the game starts, the stage's background on
    // the way in), and the Boot scene opens first. pictures of both cards
    IEnumerator CheckLoadingCards(string shots)
    {
        UnityEditor.EditorBuildSettingsScene[] scenes = UnityEditor.EditorBuildSettings.scenes;
        if (scenes.Length == 0 || scenes[0].path != LoadingArtAsset.BootScenePath)
            problems.Add("loading: the Boot scene is not the first scene in the build");
        LoadingArt art = LoadingArt.Get;
        int missing = 0;
        if (art != null)
        {
            for (int stage = 1; stage <= ChapterData.StageCount; stage++)
            {
                if (LoadingArt.ForStage(stage) == null)
                    missing++;
            }
        }
        if (art == null || art.cover == null || missing > 0)
            problems.Add("loading: the painted loading art is missing (" + missing + " stages without a picture)");
        else
            report.AppendLine("loading: cover + all " + ChapterData.StageCount + " stage pictures set, Boot scene first");

        foreach (bool boot in new[] { true, false })
        {
            bool started = boot ? LoadingScreen.LoadFromBoot(LoadingScreen.HubScene) : LoadingScreen.LoadStage(12);
            if (!started)
            {
                problems.Add("loading: the " + (boot ? "start" : "stage") + " loading card didn't open");
                continue;
            }
            // (frames are slow in batch mode, so the picture is taken right away, before the load is done)
            yield return null;
            Camera camera = Object.FindAnyObjectByType<Camera>();
            if (camera != null)
            {
                RenderTexture target = new RenderTexture(540, 1200, 24);
                camera.targetTexture = target;
                yield return null;
                Capture(camera, target, Path.Combine(shots, boot ? "loading_start.png" : "loading_stage12.png"));
                camera.targetTexture = null;
                Object.Destroy(target);
            }
            float realUntil = Time.unscaledTime + 30f;
            while (LoadingScreen.IsLoading && Time.unscaledTime < realUntil)
                yield return null;
            if (LoadingScreen.IsLoading)
                problems.Add("loading: the loading card never finished");
        }
    }

    // stage scene and boss name of every chapter boss
    private static readonly string[][] Bosses =
    {
        new[] { "Assets/Scenes/stage-4.unity", "Thornmaw" },
        new[] { "Assets/Scenes/stage-8_Earth.unity", "Terrathorn" },
        new[] { "Assets/Scenes/stage-12_Electric.unity", "Voltrex" },
        new[] { "Assets/Scenes/stage-16_Water.unity", "Maelith" },
        new[] { "Assets/Scenes/stage-20_Fire.unity", "Pyrax" }
    };

    // each boss: its move happens (with its effect pictures), then at 30% health its own rage mode
    // starts. the boss is made straight away (READY is never pressed, so no other enemies come)
    IEnumerator CheckBoss(string scene, string bossName, string shots)
    {
        AsyncOperation loading = EditorSceneManager.LoadSceneAsyncInPlayMode(scene, new LoadSceneParameters(LoadSceneMode.Single));
        while (!loading.isDone)
            yield return null;
        for (int frame = 0; frame < 10; frame++)
            yield return null;

        WaveManager waves = Object.FindAnyObjectByType<WaveManager>();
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
        {
            problems.Add(bossName + ": no boss wave in " + scene);
            yield break;
        }

        // every Beast stays useful: the stage's waves bring Grass enemies too (Choma's targets)
        HashSet<ElementType> elements = new HashSet<ElementType>();
        foreach (EnemyWave wave in waves.waves)
        {
            if (wave == null || wave.spawnTable == null)
                continue;
            foreach (EnemySpawnEntry entry in wave.spawnTable)
            {
                if (entry != null)
                    elements.Add(entry.element);
            }
        }
        if (!elements.Contains(ElementType.Grass))
            problems.Add(bossName + ": its stage has no Grass enemies, so Choma has nothing to beat");
        else
            report.AppendLine(bossName + "'s stage enemies: " + string.Join(", ", elements));
        int prefabIndex = bossWave.bossSpawnIndex >= 0 ? bossWave.bossSpawnIndex
            : bossWave.bossSpawnsLast ? bossWave.enemyCount - 1 : 0;
        Enemy prefab = bossWave.enemyPrefabs[Mathf.Max(0, prefabIndex) % bossWave.enemyPrefabs.Length];
        Enemy boss = Object.Instantiate(prefab, waves.spawnPoint.position, Quaternion.identity);
        boss.ApplyWaveData(bossWave.element, bossWave.extraHealth, bossWave.speedMultiplier);
        boss.SetRoute(waves.routeWaypoints, 0f);
        boss.SetBoss(bossWave.bossName, bossWave.bossHealthBonus, bossWave.speedMultiplier);
        boss.transform.localScale = Vector3.one * 1.5f;
        ChapterBossAbility.AttachIfChapterBoss(boss, waves, bossWave);
        if (boss.bossName.IndexOf(bossName, System.StringComparison.OrdinalIgnoreCase) < 0)
            problems.Add(bossName + ": the boss wave's boss is called " + boss.bossName);

        // its move: wait until it has done it once (the real-time limit is in case the stage ends)
        float until = Time.time + 14f, realUntil = Time.unscaledTime + 40f;
        string move = null;
        while (Time.time < until && Time.unscaledTime < realUntil && move == null && boss != null)
        {
            move = BossMoveSeen(bossName, boss);
            yield return null;
        }
        if (move == null)
            problems.Add(bossName + ": its move didn't happen in 14 s");
        else
            report.AppendLine(bossName + ": " + move);

        // it walks with its own frames (sprites called <boss art>_walkN)
        bool walked = false;
        float walkUntil = Time.time + 5f, walkReal = Time.unscaledTime + 20f;
        while (!walked && boss != null && Time.time < walkUntil && Time.unscaledTime < walkReal)
        {
            SpriteRenderer bossLook = boss.GetComponent<SpriteRenderer>();
            walked = bossLook != null && bossLook.sprite != null && bossLook.sprite.name.Contains("_walk");
            yield return null;
        }
        if (!walked)
            problems.Add(bossName + ": no walking frames seen");
        else
            report.AppendLine(bossName + ": walks with its own frames");
        // press READY so the plan card is out of the way of the pictures (wave 1 starts too)
        System.Reflection.MethodInfo ready = typeof(WaveManager).GetMethod("ConfirmPlan",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (ready != null && waves.IsAwaitingReady)
            ready.Invoke(waves, null);
        yield return CaptureNow(shots, "boss_" + bossName + "_move.png", 25);

        // rage: hit it down to just under 30% (the armor at 60% takes three of the hits)
        BossPhases phases = boss != null ? boss.GetComponent<BossPhases>() : null;
        int guard = 0;
        string armorFx = ArmorFxName(boss != null ? boss.element : ElementType.Water);
        bool armorSeen = false, wrongBubble = false;
        while (boss != null && !boss.IsDead && guard++ < 200 &&
            boss.CurrentHealth > boss.MaxHealthTotal * (GameTuning.Get.bossRageAt - 0.02f))
        {
            boss.TakeDamage(1);
            yield return null;
            // the armor shows in the boss's own element (no water bubble on a fire boss)
            if (boss != null && boss.ShieldHits > 0)
            {
                bool firstLook = !armorSeen && CountFx(armorFx) > 0;
                armorSeen |= CountFx(armorFx) > 0;
                wrongBubble |= armorFx != "Bubble" && CountFx("Bubble") > 0;
                // a picture of the armor once it has popped in (no hits meanwhile, so it stays up)
                if (firstLook)
                {
                    float settle = Time.time + 0.35f, settleReal = Time.unscaledTime + 10f;
                    while (Time.time < settle && Time.unscaledTime < settleReal)
                        yield return null;
                    yield return CaptureNow(shots, "boss_" + bossName + "_armor.png", 1);
                }
            }
        }
        if (!armorSeen)
            problems.Add(bossName + ": no " + armorFx + " armor showed while it was ARMORED");
        else
            report.AppendLine(bossName + ": ARMORED shows " + armorFx);
        if (wrongBubble)
            problems.Add(bossName + ": a water bubble showed on its armor");
        for (int frame = 0; frame < 5; frame++)
            yield return null;
        if (phases == null || !phases.IsEnraged)
        {
            problems.Add(bossName + ": the rage mode didn't start at 30% health");
            yield break;
        }
        until = Time.time + 12f;
        realUntil = Time.unscaledTime + 40f;
        string rage = null;
        while (Time.time < until && Time.unscaledTime < realUntil && rage == null && boss != null)
        {
            rage = BossRageSeen(bossName, boss);
            yield return null;
        }
        if (rage == null)
            problems.Add(bossName + ": nothing from its rage mode showed in 12 s");
        else
            report.AppendLine(bossName + " rage: " + rage);
        // Maelith's copies come out of a splash: wait for it to clear so the copies show
        if (bossName == "Maelith")
        {
            float settle = Time.time + 1f;
            while (Time.time < settle && Time.unscaledTime < realUntil)
                yield return null;
        }
        yield return CaptureNow(shots, "boss_" + bossName + "_rage.png", 6);

        if (bossName == "Pyrax" && boss != null)
            yield return CheckPhoenix(boss, shots);
    }

    static string BossMoveSeen(string bossName, Enemy boss)
    {
        switch (bossName)
        {
            case "Thornmaw":
                foreach (Bumper bumper in Bumper.All)
                {
                    if (bumper != null && bumper.isBramble)
                        return "dropped a bramble (a thorn sprout grows first)";
                }
                return null;
            case "Terrathorn":
                int rocks = Object.FindObjectsByType<TerrathornBoulder>().Length;
                return rocks >= 3 ? "raised a Stone Wall of " + rocks + " rocks" : null;
            case "Voltrex":
                return boss.IsHasted && CountFx("ElectricAura") > 0 ? "Overcharge (electric aura on)" : null;
            case "Maelith":
                return boss.ShieldHits > 0 && CountFx("Bubble") > 0 ? "Tide Shield bubble up (" + boss.ShieldHits + " hits)" : null;
            default:
                int imps = 0;
                foreach (Enemy enemy in Enemy.ActiveEnemies)
                {
                    if (enemy != null && !enemy.isBoss)
                        imps++;
                }
                return imps > 0 ? "Ember Call brought " + imps + " imp(s)" : null;
        }
    }

    static string BossRageSeen(string bossName, Enemy boss)
    {
        if (CountFx("RageAura") == 0)
            return null;
        switch (bossName)
        {
            case "Thornmaw":
                return GameObject.Find("OvergrowthVine") != null ? "OVERGROWTH vines heal it from the brambles" : null;
            case "Terrathorn":
                return boss.IsHasted && Object.FindObjectsByType<TerrathornBoulder>().Length == 0 ? "AVALANCHE charge, wall gone" : null;
            case "Voltrex":
                int charged = Object.FindObjectsByType<ChargedBumper>().Length;
                return charged > 0 ? "THUNDERSTORM charged " + charged + " bumper(s)" : null;
            case "Maelith":
                int copies = Object.FindObjectsByType<MaelithCopy>().Length;
                return copies > 0 ? "MIRROR MIST made " + copies + " water copies" : null;
            default:
                return "PHOENIX aura on";
        }
    }

    // Pyrax in rage: beat it, it comes back once with 30% health, beat it again and it stays down
    IEnumerator CheckPhoenix(Enemy boss, string shots)
    {
        int guard = 0;
        while (boss != null && !boss.IsDead && guard++ < 200)
        {
            boss.TakeDamage(50);
            yield return null;
        }
        for (int frame = 0; frame < 5; frame++)
            yield return null;
        Enemy phoenix = null;
        foreach (Enemy enemy in Enemy.ActiveEnemies)
        {
            if (enemy != null && enemy.isBoss && !enemy.IsDead)
                phoenix = enemy;
        }
        if (phoenix == null)
        {
            problems.Add("Pyrax: it didn't rise from the ashes");
            yield break;
        }
        float until = Time.time + 1f, realUntil = Time.unscaledTime + 10f;
        while (Time.time < until && Time.unscaledTime < realUntil)
            yield return null;
        // its health bar is back at the top of the screen
        int shownBars = 0;
        foreach (UnityEngine.UI.Image image in Object.FindObjectsByType<UnityEngine.UI.Image>())
        {
            if (image.name == "BossHealthPanel" && image.gameObject.activeInHierarchy)
                shownBars++;
        }
        GameObject label = GameObject.Find("BossHealthText");
        if (shownBars != 1 || label == null || !label.GetComponent<TMPro.TMP_Text>().enabled)
            problems.Add("Pyrax: after rising again " + shownBars + " health bar(s) show (expected 1, with its label)");
        float health = phoenix.CurrentHealth / (float)phoenix.MaxHealthTotal;
        report.AppendLine("Pyrax: rose again with " + Mathf.RoundToInt(health * 100f) + "% health");
        if (Mathf.Abs(health - GameTuning.Get.pyraxRebornHealth) > 0.06f)
            problems.Add("Pyrax: came back with " + Mathf.RoundToInt(health * 100f) + "% health, expected " +
                Mathf.RoundToInt(GameTuning.Get.pyraxRebornHealth * 100f) + "%");
        yield return CaptureNow(shots, "boss_Pyrax_reborn.png", 3);

        guard = 0;
        while (phoenix != null && !phoenix.IsDead && guard++ < 200)
        {
            phoenix.TakeDamage(50);
            yield return null;
        }
        for (int frame = 0; frame < 10; frame++)
            yield return null;
        foreach (Enemy enemy in Enemy.ActiveEnemies)
        {
            if (enemy != null && enemy.isBoss && !enemy.IsDead)
            {
                problems.Add("Pyrax: it came back a second time");
                break;
            }
        }
    }

    static string ArmorFxName(ElementType element)
    {
        switch (element)
        {
            case ElementType.Grass: return "ArmorThorn";
            case ElementType.Earth: return "ArmorStone";
            case ElementType.Electric: return "ArmorVolt";
            case ElementType.Fire: return "ArmorMagma";
            default: return "Bubble";
        }
    }

    static int CountFx(string name)
    {
        int count = 0;
        foreach (SpriteFlipbookFx fx in Object.FindObjectsByType<SpriteFlipbookFx>())
        {
            if (fx.Renderer != null && fx.Renderer.sprite != null && fx.Renderer.sprite.name.StartsWith(name))
                count++;
        }
        return count;
    }

    // the fire chapter's Water enemy is the Steam Wisp (no slimes or crabs in a volcano), every normal
    // enemy plays its walking frames and has its small move, and a weak hit does just 1 with a RESIST
    IEnumerator CheckEnemyLife(string shots)
    {
        AsyncOperation loading = EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/stage-17_Fire.unity",
            new LoadSceneParameters(LoadSceneMode.Single));
        while (!loading.isDone)
            yield return null;
        for (int frame = 0; frame < 3; frame++)
            yield return null;
        WaveManager waves = WaveManager.Current;
        if (waves == null || waves.waves == null)
        {
            problems.Add("enemy life: stage 17 has no WaveManager");
            yield break;
        }
        // press READY so the plan card is out of the way of the pictures
        System.Reflection.MethodInfo ready = typeof(WaveManager).GetMethod("ConfirmPlan",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        // (wait for the card to be up: showing it clears an earlier READY)
        float readyBy = Time.unscaledTime + 10f;
        while (waves.ReadyButtonRect == null && Time.unscaledTime < readyBy)
            yield return null;
        if (ready != null && waves.IsAwaitingReady)
            ready.Invoke(waves, null);

        // one of each kind from the stage's waves
        Dictionary<string, EnemySpawnEntry> kinds = new Dictionary<string, EnemySpawnEntry>();
        bool oldWater = false;
        foreach (EnemyWave wave in waves.waves)
        {
            if (wave == null || wave.spawnTable == null)
                continue;
            foreach (EnemySpawnEntry entry in wave.spawnTable)
            {
                if (entry == null || entry.prefab == null)
                    continue;
                SpriteRenderer prefabArt = entry.prefab.GetComponent<SpriteRenderer>();
                Sprite art = entry.spriteOverride != null ? entry.spriteOverride : prefabArt != null ? prefabArt.sprite : null;
                string name = art != null ? art.name : entry.prefab.name;
                oldWater |= name == "Enemy_DripSlime" || name == "Enemy_ShellCrab";
                if (!kinds.ContainsKey(name))
                    kinds[name] = entry;
            }
        }
        if (oldWater)
            problems.Add("stage 17: Drip Slimes or Shell Crabs still walk in the volcano");
        if (!kinds.ContainsKey("Enemy_SteamWisp"))
            problems.Add("stage 17: no Steam Wisp (the fire chapter's Water enemy)");
        else
            report.AppendLine("stage 17: its Water enemy is the Steam Wisp (" + kinds.Count + " kinds in its waves)");

        List<Enemy> spawned = new List<Enemy>();
        int slot = 0;
        foreach (KeyValuePair<string, EnemySpawnEntry> pair in kinds)
        {
            EnemySpawnEntry entry = pair.Value;
            Vector3 at = new Vector3(-2.4f + (slot % 4) * 1.6f, 4f - (slot / 4) * 1.7f, 0f);
            slot++;
            Enemy enemy = Object.Instantiate(entry.prefab, at, Quaternion.identity);
            if (entry.spriteOverride != null)
            {
                // the same as WaveManager.ApplyVariety
                enemy.GetComponent<SpriteRenderer>().sprite = entry.spriteOverride;
                EnemyDamagedSprite damaged = enemy.GetComponent<EnemyDamagedSprite>();
                if (damaged != null)
                    damaged.damagedSprite = null;
                enemy.elementTintStrength = 0f;
            }
            enemy.ApplyWaveData(entry.element, 0, 1f);
            enemy.SetRoute(waves.routeWaypoints, 0f, 1);
            spawned.Add(enemy);
        }

        // walking: each one shows its walking frames (sprites called <picture>_walkN)
        HashSet<Enemy> stepped = new HashSet<Enemy>();
        float until = Time.time + 1.5f, realUntil = Time.unscaledTime + 30f;
        while (Time.time < until && Time.unscaledTime < realUntil)
        {
            foreach (Enemy enemy in spawned)
            {
                SpriteRenderer art = enemy != null ? enemy.GetComponent<SpriteRenderer>() : null;
                if (art != null && art.sprite != null && art.sprite.name.Contains("_walk"))
                    stepped.Add(enemy);
            }
            yield return null;
        }
        List<string> still = new List<string>();
        foreach (Enemy enemy in spawned)
        {
            if (enemy != null && !stepped.Contains(enemy))
                still.Add(enemy.GetComponent<SpriteRenderer>().sprite.name);
        }
        if (still.Count > 0)
            problems.Add("walking frames: no walk for " + string.Join(", ", still));
        else
            report.AppendLine("walking frames: all " + spawned.Count + " kinds step, hop or float as they walk");
        yield return CaptureNow(shots, "enemies_walk.png", 2);

        // their moves: try each one now
        int before = EnemyAbility.UsedCount, expected = 0;
        List<string> moves = new List<string>();
        foreach (Enemy enemy in spawned)
        {
            EnemyAbility ability = enemy != null ? enemy.GetComponent<EnemyAbility>() : null;
            if (ability == null || ability.CurrentKind == EnemyAbility.Kind.None)
            {
                problems.Add("enemy moves: " + (enemy != null ? enemy.GetComponent<SpriteRenderer>().sprite.name : "?") + " has no move");
                continue;
            }
            if (ability.CurrentKind == EnemyAbility.Kind.DripSlime)
                continue; // its move is when it's beaten
            expected++;
            moves.Add(ability.CurrentKind.ToString());
            ability.UseNow();
        }
        int used = EnemyAbility.UsedCount - before;
        if (used < expected)
            problems.Add("enemy moves: only " + used + " of " + expected + " moves happened");
        else
            report.AppendLine("enemy moves: " + string.Join(", ", moves) + " all worked");
        yield return CaptureNow(shots, "enemies_moves.png", 6);

        // a weak hit: a skill from the Beast on the pad on an enemy that resists it does 1, not 2
        BeastController beast = BeastController.Active;
        BeastElement mine = beast != null ? beast.GetComponent<BeastElement>() : null;
        Enemy target = null;
        foreach (Enemy enemy in spawned)
        {
            if (mine != null && enemy != null && !enemy.IsDead && enemy.ShieldHits == 0 &&
                ElementResist.IsResisted(mine.element, enemy.element))
                target = enemy;
        }
        System.Reflection.MethodInfo apply = typeof(BeastController).GetMethod("ApplyElementalDamage",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (target == null || apply == null)
            problems.Add("resist: no enemy here resists the Beast on the pad (" + (mine != null ? mine.element.ToString() : "none") + ")");
        else
        {
            int health = target.CurrentHealth;
            apply.Invoke(beast, new object[] { target, 2 });
            int lost = health - target.CurrentHealth;
            bool sign = false;
            foreach (TMPro.TMP_Text text in Object.FindObjectsByType<TMPro.TMP_Text>())
                sign |= text.text == "RESIST";
            if (lost != 1 || !sign)
                problems.Add("resist: a weak skill hit did " + lost + " damage" + (sign ? "" : " and showed no RESIST"));
            else
                report.AppendLine("resist: a " + mine.element + " skill on a " + target.element + " enemy did 1 (not 2) and showed RESIST");
        }

        // combos: five hits in one launch bring up the x5 counter and the announcer's "Great combo!"
        StageStats.OnLaunch();
        for (int hit = 0; hit < 5; hit++)
            StageStats.RegisterHit(new Vector3(0f, 2f, 0f), false, false, false);
        for (int frame = 0; frame < 2; frame++)
            yield return null;
        bool voiceOk = !GameTuning.Get.comboVoice || ComboHype.LastVoice == Sfx.VoiceGreat;
        if (ComboHype.ShownCombo != 5 || !voiceOk)
            problems.Add("combo: the counter shows x" + ComboHype.ShownCombo + " and the announcer said " + ComboHype.LastVoice);
        else
            report.AppendLine("combo: 5 hits show the x5 counter with sparks and the announcer says Great combo!");
        yield return CaptureNow(shots, "combo.png", 2);

        foreach (Enemy enemy in spawned)
        {
            if (enemy != null)
                Object.Destroy(enemy.gameObject);
        }
    }

    // the admin remote, both ends on this computer (over 127.0.0.1): the controller finds the "phone",
    // pairs with its code, sees its status, and its commands work (2 enemies spawn, a message shows).
    // the host switch is only turned on for now, so the saved setting never changes
    IEnumerator CheckAdminRemote(string shots)
    {
        AdminLink.SetHost(true, false);
        if (!AdminLink.HostOn)
        {
            problems.Add("admin: the host could not listen on port " + AdminLink.Port);
            yield break;
        }
        AdminLink.StartController();
        float realUntil = Time.unscaledTime + 10f;
        AdminLink.FoundHost host = null;
        while (host == null && Time.unscaledTime < realUntil)
        {
            AdminLink.Search();
            host = AdminLink.Found.Count > 0 ? AdminLink.Found[0] : null;
            yield return null;
        }
        if (host == null)
        {
            problems.Add("admin: the controller didn't find the phone");
            AdminLink.StopController();
            AdminLink.SetHost(false, false);
            yield break;
        }
        AdminLink.Pair(host, AdminLink.HostCode);
        realUntil = Time.unscaledTime + 10f;
        while ((!AdminLink.Paired || !AdminLink.StatusFresh) && Time.unscaledTime < realUntil)
            yield return null;

        string[] kinds = AdminCommands.KindNames();
        int before = Enemy.ActiveEnemies.Count;
        if (kinds.Length > 0)
            AdminLink.Command("SPAWN", kinds[0] + "*2");
        realUntil = Time.unscaledTime + 10f;
        while (!AdminLink.LastResult.Contains("sent in") && Time.unscaledTime < realUntil)
            yield return null;
        int spawned = Enemy.ActiveEnemies.Count - before;
        AdminLink.Command("SAY", "hello class");
        for (int frame = 0; frame < 5; frame++)
            yield return null;

        if (!AdminLink.Paired || !AdminLink.LastStatus.StartsWith("Stage 17") || spawned < 2)
            problems.Add("admin: paired " + AdminLink.Paired + ", status '" + AdminLink.LastStatus + "', spawned " + spawned +
                " (" + AdminLink.LastResult + ")");
        else
            report.AppendLine("admin: found " + host.name + ", paired with its code, status '" + AdminLink.LastStatus +
                "', SPAWN sent " + spawned + " " + kinds[0] + "s and SAY showed a message");

        // a few of the newer controls answer with what they did
        foreach (string[] command in new[] { new[] { "SHIELD", "shielded" }, new[] { "LIGHTNING", "lightning" },
            new[] { "CONFETTI", "confetti" }, new[] { "GIANT", "huge" } })
        {
            AdminLink.Command(command[0]);
            float answerBy = Time.unscaledTime + 8f;
            while (!AdminLink.LastResult.Contains(command[1]) && Time.unscaledTime < answerBy)
                yield return null;
            if (!AdminLink.LastResult.Contains(command[1]))
                problems.Add("admin: " + command[0] + " answered '" + AdminLink.LastResult + "'");
        }
        report.AppendLine("admin: SHIELD, LIGHTNING, CONFETTI and GIANT all answered");

        // the art from this round: clean menu pictures for Choma and Thistle, an icon for every skill
        foreach (BeastId id in BeastRoster.AllBeasts)
        {
            if (BeastSkillButton.SkillIcon(id) == null)
                problems.Add("skill icon missing for " + id);
        }
        if (PlaceholderArt.BeastPortraitArt(BeastId.Choma) == null || PlaceholderArt.BeastPortraitArt(BeastId.Thistle) == null)
            problems.Add("the Choma or Thistle menu picture is missing");
        else
            report.AppendLine("art: clean Choma and Thistle portraits, a skill icon for all 5 Beasts");

        AdminPanel.Open();
        yield return CaptureNow(shots, "admin_panel.png", 6);
        AdminPanel.CloseAll();
        AdminLink.StopController();
        AdminLink.SetHost(false, false);
        for (int frame = 0; frame < 2; frame++)
            yield return null;
    }

    // online, on the local test server (nothing leaves this computer, nothing is saved): a score goes on
    // the leaderboard, raid damage adds up for the player and their team, and a real raid attempt in
    // today's boss arena counts the damage done to the boss and sends it in
    IEnumerator CheckOnline(string shots)
    {
        OnlineService.StartTestMode();
        float realUntil = Time.unscaledTime + 20f;
        bool sent = false, fetched = false;
        List<OnlineService.Entry> board = null;
        OnlineService.SubmitScores(ok => sent = ok);
        while (!sent && Time.unscaledTime < realUntil)
            yield return null;
        OnlineService.FetchLeaderboard(GameSettings.Difficulty, entries => { board = entries; fetched = true; });
        while (!fetched && Time.unscaledTime < realUntil)
            yield return null;
        bool onBoard = board != null && board.Exists(e => e.id == OnlineService.PlayerId);
        if (!sent || !onBoard)
            problems.Add("online: the score didn't reach the leaderboard (sent " + sent + ")");
        else
            report.AppendLine("online: score on the " + Difficulty.Name(GameSettings.Difficulty) + " leaderboard (" + board.Count + " entries)");

        string code = null;
        bool made = false;
        OnlineService.CreateTeam("Testers", result => { code = result; made = true; });
        while (!made && Time.unscaledTime < realUntil)
            yield return null;
        bool added = false;
        OnlineService.SubmitRaidDamage(120, ok => added = ok);
        while (!added && Time.unscaledTime < realUntil)
            yield return null;
        OnlineService.RaidState raid = null;
        OnlineService.FetchRaid(state => raid = state);
        while (raid == null && Time.unscaledTime < realUntil)
            yield return null;
        if (code == null || code.Length != 5 || raid == null || raid.total != 120 || raid.mine != 120 || raid.teamTotal != 120)
            problems.Add("online: team " + code + ", raid total " + (raid != null ? raid.total : -1) + ", mine " +
                (raid != null ? raid.mine : -1) + ", team " + (raid != null ? raid.teamTotal : -1));
        else
            report.AppendLine("online: team " + code + " made, 120 raid damage counted for the world, the player and the team");

        // a real attempt: today's boss arena in raid mode
        long before = raid != null ? raid.total : 0;
        string arena = OnlineService.Today.boss;
        if (!RaidDirector.Begin())
        {
            problems.Add("raid: today's arena didn't open");
            yield break;
        }
        realUntil = Time.unscaledTime + 60f;
        RaidDirector director = null;
        while ((director = Object.FindAnyObjectByType<RaidDirector>()) == null && Time.unscaledTime < realUntil)
            yield return null;
        WaveManager waves = WaveManager.Current;
        while (waves != null && waves.ReadyButtonRect == null && Time.unscaledTime < realUntil)
            yield return null;
        if (waves != null)
            waves.AdminPressReady();
        Enemy boss = null;
        while (boss == null && Time.unscaledTime < realUntil)
        {
            foreach (Enemy enemy in Enemy.ActiveEnemies)
            {
                if (enemy != null && enemy.isBoss && !enemy.IsDead)
                    boss = enemy;
            }
            yield return null;
        }
        if (director == null || boss == null)
        {
            problems.Add("raid: " + (director == null ? "no raid director" : "the boss never came") + " in " + arena + "'s arena");
            RaidDirector.End();
            yield break;
        }
        for (int hit = 0; hit < 6 && boss != null && !boss.IsDead; hit++)
        {
            boss.TakeDamage(5);
            yield return null;
        }
        yield return CaptureNow(shots, "raid_attempt.png", 3);
        // end the attempt now and wait for the result card
        typeof(RaidDirector).GetField("endsAt", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .SetValue(director, Time.time);
        long counted = 0;
        float cardBy = Time.unscaledTime + 20f;
        while (Time.unscaledTime < cardBy && GameObject.Find("RaidResult") == null)
            yield return null;
        counted = (long)typeof(RaidDirector).GetField("damage", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(director);
        OnlineService.RaidState after = null;
        float worldBy = Time.unscaledTime + 10f;
        while (Time.unscaledTime < worldBy)
        {
            OnlineService.FetchRaid(state => after = state);
            float wait = Time.unscaledTime + 0.5f;
            while (Time.unscaledTime < wait)
                yield return null;
            if (after != null && after.total > before)
                break;
        }
        yield return CaptureNow(shots, "raid_result.png", 2);
        if (GameObject.Find("RaidResult") == null || counted <= 0 || after == null || after.total != before + counted)
            problems.Add("raid: card " + (GameObject.Find("RaidResult") != null) + ", counted " + counted + ", world " +
                before + " -> " + (after != null ? after.total : -1));
        else
            report.AppendLine("raid: " + arena + "'s arena, " + counted + " damage counted and added to the world boss (" +
                before + " -> " + after.total + ")");
        RaidDirector.End();
        GameTime.SetBase(1f);
    }

    // v1.8: the painted element badges and boss close-ups, a PC and a phone teaming up over the same Wi-Fi
    // (a real home server on this computer), everyone on the ranks, a photo made round, the aim assist
    // slider, the difficulty locks and star colors, and the ending film (pictures of each part)
    // v1.9: the new roars and cries, the four cages, and a party raid over the same Wi-Fi
    IEnumerator CheckVersion19()
    {
        // every boss has its own roar and its own cry when it falls, and the roars don't sound alike
        string[] bosses = { "Thornmaw", "Terrathorn", "Voltrex", "Maelith", "Pyrax" };
        List<string> heard = new List<string>();
        List<float> brightness = new List<float>();
        int missing = 0;
        foreach (string boss in bosses)
        {
            foreach (string kind in new[] { "Roar", "Defeat" })
            {
                AudioClip clip = Resources.Load<AudioClip>("Audio/Sfx_" + kind + boss);
                if (clip == null || clip.length < 1.5f)
                {
                    missing++;
                    continue;
                }
                if (kind != "Roar")
                    continue;
                float[] data = new float[clip.samples * clip.channels];
                if (!clip.GetData(data, 0))
                    continue;
                int crossings = 0;
                for (int i = 1; i < data.Length; i++)
                    if ((data[i] >= 0f) != (data[i - 1] >= 0f))
                        crossings++;
                float rate = crossings / Mathf.Max(0.1f, clip.length);
                brightness.Add(rate);
                heard.Add(boss + " " + clip.length.ToString("0.0") + " s");
            }
        }
        foreach (string name in new[] { "CageVines", "CageStone", "CageStorm", "CageTide", "PartyTick", "PartyGo", "PartyJoin" })
            if (Resources.Load<AudioClip>("Audio/Sfx_" + name) == null)
                missing++;
        AudioClip storyMusic = Resources.Load<AudioClip>("Audio/Music_Intro");
        float spread = 0f;
        if (brightness.Count == 5)
            spread = Mathf.Max(brightness.ToArray()) / Mathf.Max(1f, Mathf.Min(brightness.ToArray()));
        if (missing > 0 || storyMusic == null || storyMusic.length < 60f || (brightness.Count == 5 && spread < 1.6f))
            problems.Add("v1.9 sounds: " + missing + " missing, story music " + (storyMusic != null ? storyMusic.length.ToString("0") + " s" : "none") +
                ", roar brightness spread " + spread.ToString("0.00") + "x");
        else
            report.AppendLine("v1.9 sounds: 5 roars (" + string.Join(", ", heard) + "; brightest/darkest " + spread.ToString("0.0") +
                "x) + 5 defeat cries, 4 cage breaks, 3 party sounds, the story music (" + storyMusic.length.ToString("0") + " s)");

        // every cage is built from its pieces, strains, breaks and throws its bits
        GameObject canvasObject = new GameObject("CageCheck", typeof(RectTransform), typeof(Canvas));
        canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        RectTransform cageRoot = (RectTransform)canvasObject.transform;
        List<string> cageNotes = new List<string>();
        bool cagesOk = true;
        foreach (RescueCage.Kind kind in (RescueCage.Kind[])System.Enum.GetValues(typeof(RescueCage.Kind)))
        {
            RescueCage cage = RescueCage.Build(kind, cageRoot, cageRoot, Vector2.zero, 1f);
            int pieces = cage.Back.childCount + cage.Front.childCount;
            for (int i = 0; i < 30; i++)
                cage.Tick(0.05f, i / 30f);
            cage.Break();
            for (int i = 0; i < 8; i++)
                cage.Tick(0.05f, 1f);
            int after = cage.Back.childCount + cage.Front.childCount;
            cageNotes.Add(kind + " " + pieces + " pieces, " + after + " after the break");
            if (pieces < 5 || !cage.Broken || after <= pieces - 2)
                cagesOk = false;
        }
        Object.Destroy(canvasObject);
        yield return null;
        if (!cagesOk)
            problems.Add("v1.9 cages: " + string.Join("; ", cageNotes));
        else
            report.AppendLine("v1.9 cages: " + string.Join("; ", cageNotes));

        // a party raid on one Wi-Fi: this game is the leader, a "phone" joins with its own live line
        LocalStore partyData = new LocalStore();
        LanServer partyHome = new LanServer(partyData, () => "Party PC", "party-home", 2);
        if (!partyHome.Start(0))
        {
            problems.Add("party: the home server didn't start");
            yield break;
        }
        System.Net.IPEndPoint home = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, partyHome.Port);
        OnlineService.UseForTest(new LanStore(home), "pc-player");
        Party.LinkMaker = room => new LanLive(() => home, room);
        Party.SkipStageForTest = true;
        float until = Time.unscaledTime + 90f;
        Party.Create();
        while (Party.State != Party.Phase.Lobby && Time.unscaledTime < until)
            yield return null;
        string code = Party.Code;
        LiveTree phoneView = new LiveTree();
        bool phoneHeard = false, phoneJoined = false;
        LanLive phone = new LanLive(() => home, "live/" + code);
        phone.Open((path, data, patch) => { phoneView.Apply(path, data, patch); phoneHeard = true; }, null);
        float nextBeat = 0f;
        // the phone keeps its line going and says it's still here every few seconds
        System.Action phoneTick = () =>
        {
            phone.Tick();
            if (phoneJoined && Time.unscaledTime >= nextBeat)
            {
                nextBeat = Time.unscaledTime + 3f;
                phone.Patch("m/phone-player", new Dictionary<string, object> { { "t", Party.Stamp() } });
            }
        };
        while (!phoneHeard && Time.unscaledTime < until)
        {
            phoneTick();
            yield return null;
        }
        phone.Put("m/phone-player", new Dictionary<string, object>
        {
            { "n", "Phone" }, { "b", 1 }, { "a", -1 }, { "pic", 0 }, { "j", Party.Stamp() }, { "t", Party.Stamp() }, { "r", 0 }
        });
        phoneJoined = true;
        nextBeat = Time.unscaledTime + 3f;
        // wait until the phone is really in and READY (its join can arrive a moment after its first message)
        while (!Party.CanStart(out _) && Time.unscaledTime < until)
        {
            phoneTick();
            yield return null;
        }
        while (LanLink.LiveData.GetNow("lobby/" + code) == null && Time.unscaledTime < until)
        {
            phoneTick();
            yield return null;
        }
        bool listed = LanLink.LiveData.GetNow("lobby/" + code) != null;
        bool canStart = Party.CanStart(out string why);
        Party.StartRaid();
        while (Party.State != Party.Phase.Playing && Time.unscaledTime < until)
        {
            phoneTick();
            yield return null;
        }
        Party.WriteState(new Dictionary<string, object> { { "k", "wait" } });
        phone.Patch("s/phone-player", new Dictionary<string, object> { { "k", "wait" }, { "d", 0 } });
        while (!PartyRaid.Started && Time.unscaledTime < until)
        {
            phoneTick();
            yield return null;
        }
        // both lock in: the leader calls the launch, everyone counts 3-2-1 together
        Party.WriteState(new Dictionary<string, object> { { "k", "lock" } });
        phone.Patch("s/phone-player", new Dictionary<string, object> { { "k", "lock" } });
        while (PartyRaid.Volley < 1 && Time.unscaledTime < until)
        {
            phoneTick();
            yield return null;
        }
        bool counting = PartyRaid.CountdownLeft >= 0f;
        while (Time.unscaledTime - PartyRaid.GoAt > 1f && Time.unscaledTime < until)
        {
            phoneTick();
            yield return null;
        }
        bool launched = Time.unscaledTime - PartyRaid.GoAt < 2f;
        // the boss's health is shared: 120 + 80
        Party.ReportDamage(120);
        phone.Patch("s/phone-player", new Dictionary<string, object> { { "k", "fly" }, { "d", 80 } });
        while (Party.TotalDamage() != 200 && Time.unscaledTime < until)
        {
            phoneTick();
            yield return null;
        }
        long total = Party.TotalDamage();
        // the leader leaves: the phone leads now
        Party.Leave();
        while (MiniJson.Text(phoneView.Node("info"), "lead") != "phone-player" && Time.unscaledTime < until)
        {
            phoneTick();
            yield return null;
        }
        string newLeader = MiniJson.Text(phoneView.Node("info"), "lead");
        phone.Close();
        partyHome.Stop();
        Party.LinkMaker = null;
        Party.SkipStageForTest = false;
        Party.ResetForTest();
        OnlineService.StartTestMode();
        if (string.IsNullOrEmpty(code) || !listed || !canStart || !counting || !launched || total != 200 || newLeader != "phone-player")
            problems.Add("party raid: code " + code + ", listed " + listed + ", can start " + canStart + " (" + why + "), countdown " + counting +
                ", launched " + launched + ", team damage " + total + ", new leader " + newLeader);
        else
            report.AppendLine("party raid (same Wi-Fi): party " + code + " made and listed, the phone joined, READY + START, both locked in and " +
                "launched together after the 3-2-1, team damage 120 + 80 = " + total + ", the leader left and the phone leads");
    }

    IEnumerator CheckVersion18(string shots)
    {
        int painted = 0;
        foreach (ElementType element in (ElementType[])System.Enum.GetValues(typeof(ElementType)))
        {
            Sprite icon = ElementVisuals.GetIcon(element);
            if (icon != null && icon.texture != null && icon.texture.width >= 200)
                painted++;
        }
        int faces = 0;
        foreach (string bossName in new[] { "Thornmaw", "Terrathorn", "Voltrex", "Maelith", "Pyrax" })
        {
            if (PlaceholderArt.BossPortrait(bossName) != null)
                faces++;
        }
        if (painted < 5 || faces < 5)
            problems.Add("v1.8 art: " + painted + "/5 painted element badges, " + faces + "/5 boss close-ups");
        else
            report.AppendLine("v1.8 art: 5 painted element badges and 5 boss close-ups load");

        // two devices on one Wi-Fi: this computer is the home, a "PC" player and a "phone" player use it
        LocalStore homeData = new LocalStore();
        LanServer home = new LanServer(homeData, () => "Test PC", "test-home", 2);
        if (!home.Start(0))
        {
            problems.Add("same Wi-Fi: the home server didn't start");
            yield break;
        }
        System.Net.IPEndPoint address = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, home.Port);
        float until = Time.unscaledTime + 40f;
        string code = null;
        bool made = false;
        OnlineService.UseForTest(new LanStore(address), "pc-player");
        OnlineService.CreateTeam("Wifi Team", result => { code = result; made = true; });
        while (!made && Time.unscaledTime < until)
            yield return null;
        bool pcScore = false, pcRaid = false;
        OnlineService.SubmitScores(ok => pcScore = ok);
        while (!pcScore && Time.unscaledTime < until)
            yield return null;
        OnlineService.SubmitRaidDamage(40, ok => pcRaid = ok);
        while (!pcRaid && Time.unscaledTime < until)
            yield return null;

        OnlineService.UseForTest(new LanStore(address), "phone-player");
        bool joined = false, joinDone = false, phoneScore = false, phoneRaid = false;
        OnlineService.JoinTeam(code ?? "", ok => { joined = ok; joinDone = true; });
        while (!joinDone && Time.unscaledTime < until)
            yield return null;
        OnlineService.SubmitScores(ok => phoneScore = ok);
        while (!phoneScore && Time.unscaledTime < until)
            yield return null;
        OnlineService.SubmitRaidDamage(25, ok => phoneRaid = ok);
        while (!phoneRaid && Time.unscaledTime < until)
            yield return null;

        List<string> members = null;
        OnlineService.FetchTeamMembers(code ?? "", names => members = names);
        while (members == null && Time.unscaledTime < until)
            yield return null;
        List<OnlineService.Entry> board = null;
        OnlineService.FetchLeaderboard(GameSettings.Difficulty, entries => board = entries);
        while (board == null && Time.unscaledTime < until)
            yield return null;
        OnlineService.RaidState raid = null;
        OnlineService.FetchRaid(state => raid = state);
        while (raid == null && Time.unscaledTime < until)
            yield return null;
        // a phone that was its own home hands its data over: its raid damage adds on
        Dictionary<string, object> phoneWorld = new Dictionary<string, object>
        {
            { "raids", new Dictionary<string, object> { { OnlineService.Today.id.ToString(), new Dictionary<string, object> { { "damage", 10.0 } } } } }
        };
        Dictionary<string, object> merged = null;
        yield return LanClient.Ask(address, new Dictionary<string, object> { { "op", "merge" }, { "value", phoneWorld } }, reply => merged = reply);
        object total = homeData.GetNow("raids/" + OnlineService.Today.id + "/damage");
        home.Stop();
        OnlineService.StartTestMode();

        bool bothOnBoard = board != null && board.Exists(e => e.id == "pc-player") && board.Exists(e => e.id == "phone-player");
        bool raidShared = raid != null && raid.total == 65 && raid.teamTotal == 65 && raid.players.Count == 2;
        if (code == null || !joined || members == null || members.Count != 2 || !bothOnBoard || !raidShared ||
            !LanClient.Ok(merged) || !(total is double sum) || sum != 75)
            problems.Add("same Wi-Fi: team " + code + ", joined " + joined + ", members " + (members != null ? members.Count : -1) +
                ", both on the ranks " + bothOnBoard + ", raid " + (raid != null ? raid.total + "/" + raid.teamTotal + "/" + raid.players.Count : "none") +
                ", merged " + total);
        else
            report.AppendLine("same Wi-Fi: the PC made team " + code + ", the phone joined it (" + string.Join(", ", members) + "), both on the " +
                Difficulty.Name(GameSettings.Difficulty) + " ranks (" + board.Count + " players), 40 + 25 raid damage shared by the team, a phone's old data merged (+10 = 75)");

        // a photo (300 x 200) becomes a 256 px round picture and a 96 px copy to share
        Texture2D fake = new Texture2D(300, 200, TextureFormat.RGB24, false);
        Color32[] pixels = new Color32[300 * 200];
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = new Color32((byte)(i % 300 * 255 / 300), 120, (byte)(i / 300 * 255 / 200), 255);
        fake.SetPixels32(pixels);
        fake.Apply();
        bool photoMade = ProfilePhoto.Make(fake.EncodeToPNG(), out byte[] square, out byte[] small);
        Object.Destroy(fake);
        Sprite round = photoMade ? ProfilePhoto.ToSprite(square, true) : null;
        Texture2D smallTexture = new Texture2D(2, 2);
        bool smallOk = small != null && smallTexture.LoadImage(small) && smallTexture.width == ProfilePhoto.SmallSize;
        bool roundOk = round != null && round.texture.width == ProfilePhoto.Size && round.texture.GetPixel(2, 2).a < 0.05f &&
            round.texture.GetPixel(128, 128).a > 0.95f;
        if (!roundOk || !smallOk)
            problems.Add("photo: round " + roundOk + ", small copy " + smallOk);
        else
            report.AppendLine("photo: a 300x200 picture became a 256 px round profile picture and a 96 px copy (" + small.Length + " bytes) to share");

        // the aim assist slider, the difficulty locks and the star colors (read only: no settings change)
        HashSet<string> starColors = new HashSet<string>();
        for (int d = 0; d <= (int)GameDifficulty.Hell; d++)
            starColors.Add(Difficulty.StarHex((GameDifficulty)d));
        bool aimOk = Mathf.Approximately(GameSettings.AimAssistScale, GameSettings.AimAssistLevel * 2f) &&
            GameSettings.AimAssist == GameSettings.AimAssistLevel > 0.01f;
        bool locksOk = Difficulty.IsUnlocked(GameDifficulty.Easy) && Difficulty.IsUnlocked(GameDifficulty.Medium) &&
            Difficulty.UnlockHint(GameDifficulty.Hard).Contains("MEDIUM") && Difficulty.UnlockHint(GameDifficulty.Hell).Contains("HARD");
        if (!aimOk || !locksOk || starColors.Count != 4)
            problems.Add("settings: aim slider " + aimOk + ", locks " + locksOk + ", star colors " + starColors.Count);
        else
            report.AppendLine("settings: aim assist " + Mathf.RoundToInt(GameSettings.AimAssistLevel * 100f) + "% = x" + GameSettings.AimAssistScale.ToString("0.0") +
                " help, EASY/MEDIUM open, HARD open on this save " + Difficulty.IsUnlocked(GameDifficulty.Hard) + ", HELL " + Difficulty.IsUnlocked(GameDifficulty.Hell) +
                ", 4 star colors");

        // the ending film over the last stage, drawn through the camera for pictures
        AsyncOperation loading = EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/stage-20_Fire.unity",
            new LoadSceneParameters(LoadSceneMode.Single));
        while (!loading.isDone)
            yield return null;
        for (int frame = 0; frame < 5; frame++)
            yield return null;
        Camera camera = Camera.main;
        if (camera == null)
        {
            problems.Add("ending: no camera in stage 20");
            yield break;
        }
        RenderTexture target = new RenderTexture(540, 1200, 24);
        camera.targetTexture = target;
        EndingCutscene.TestCamera = camera;
        bool ended = false;
        EndingCutscene.Play(() => ended = true, GameDifficulty.Medium, true);
        float[] at = { 2.5f, 7.6f, 12.6f, 21f, 40.5f, 49f };
        string[] pictures = { "ending_1_fall.png", "ending_2_free.png", "ending_3_rift.png", "ending_4_heal.png", "ending_5_home.png", "ending_6_talk.png" };
        float start = Time.unscaledTime;
        int taken = 0;
        for (int i = 0; i < at.Length && EndingCutscene.IsPlaying; i++)
        {
            while (Time.unscaledTime - start < at[i] && EndingCutscene.IsPlaying)
                yield return null;
            Capture(camera, target, Path.Combine(shots, pictures[i]));
            taken++;
        }
        bool stillPlaying = EndingCutscene.IsPlaying;
        EndingCutscene.JumpToTitleForTest();
        float titleAt = Time.unscaledTime + 3.2f;
        while (Time.unscaledTime < titleAt)
            yield return null;
        Capture(camera, target, Path.Combine(shots, "ending_7_title.png"));
        EndingCutscene.SkipNow();
        float endBy = Time.unscaledTime + 6f;
        while (!ended && Time.unscaledTime < endBy)
            yield return null;
        EndingCutscene.TestCamera = null;
        camera.targetTexture = null;
        Object.Destroy(target);
        if (!stillPlaying || taken < pictures.Length || !ended || EndingCutscene.IsPlaying)
            problems.Add("ending: pictures " + taken + ", still playing at 49 s " + stillPlaying + ", ended " + ended);
        else
            report.AppendLine("ending: the film played 49 s (fall, rift, healing, the Beasts' goodbye), the title card, then SKIP handed back to the result card");
        GameTime.SetBase(1f);
    }

    IEnumerator CaptureNow(string shots, string file, int framesFirst)
    {
        Camera camera = Camera.main;
        if (camera == null)
            yield break;
        RenderTexture target = new RenderTexture(540, 1200, 24);
        camera.targetTexture = target;
        for (int frame = 0; frame < framesFirst; frame++)
            yield return null;
        Capture(camera, target, Path.Combine(shots, file));
        camera.targetTexture = null;
        Object.Destroy(target);
    }

    // help for new players: in chapter 1, standing still on the pad during a wave brings up the
    // "pull down, then let go" hand (picture too)
    IEnumerator CheckLaunchHint(string shots)
    {
        AsyncOperation loading = EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/stage-3.unity",
            new LoadSceneParameters(LoadSceneMode.Single));
        while (!loading.isDone)
            yield return null;

        // wait for the plan card, then press READY like a player would
        WaveManager waves = null;
        float until = Time.unscaledTime + 10f;
        while (Time.unscaledTime < until && (waves == null || !waves.IsAwaitingReady || waves.ReadyButtonRect == null))
        {
            waves = WaveManager.Current;
            yield return null;
        }
        System.Reflection.MethodInfo ready = typeof(WaveManager).GetMethod("ConfirmPlan",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (waves == null || ready == null)
        {
            problems.Add("launch hint: no plan card in stage 3");
            yield break;
        }
        ready.Invoke(waves, null);

        // then do nothing: the hint should show up a few seconds after the first enemy walks in
        LaunchHint hint = null;
        until = Time.unscaledTime + 20f + GameTuning.Get.hintAfterIdleSeconds;
        while (Time.unscaledTime < until && (hint == null || !hint.IsShowing))
        {
            hint = Object.FindAnyObjectByType<LaunchHint>();
            yield return null;
        }
        if (hint == null || !hint.IsShowing)
        {
            problems.Add("launch hint: it didn't show while the player waited in stage 3");
            yield break;
        }
        report.AppendLine("launch hint: shows the pull-down hand after " + GameTuning.Get.hintAfterIdleSeconds +
            " s of waiting in chapter 1");

        Camera camera = Camera.main;
        if (camera != null)
        {
            RenderTexture target = new RenderTexture(540, 1200, 24);
            camera.targetTexture = target;
            for (int frame = 0; frame < 20; frame++)
                yield return null;
            Capture(camera, target, Path.Combine(shots, "launch_hint.png"));
            camera.targetTexture = null;
            Object.Destroy(target);
        }
    }

    // fix 8: the Beasts tab portraits breathe and bob (picture of the tab too)
    IEnumerator CheckBeastsTab(string shots)
    {
        AsyncOperation loading = EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/GameHub.unity",
            new LoadSceneParameters(LoadSceneMode.Single));
        while (!loading.isDone)
            yield return null;
        for (int frame = 0; frame < 30; frame++)
            yield return null;

        GameHubController hub = Object.FindAnyObjectByType<GameHubController>();
        System.Reflection.MethodInfo openBeasts = typeof(GameHubController).GetMethod("OpenBeasts",
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (hub == null || openBeasts == null)
        {
            problems.Add("beasts tab: the hub or its Beasts tab was not found");
            yield break;
        }
        openBeasts.Invoke(hub, null);
        for (int frame = 0; frame < 10; frame++)
            yield return null;

        BeastIdleMotion[] idles = Object.FindObjectsByType<BeastIdleMotion>();
        int moving = 0;
        foreach (BeastIdleMotion idle in idles)
        {
            RectTransform rect = idle.transform as RectTransform;
            if (!idle.enabled || rect == null)
                continue;
            Vector2 before = rect.anchoredPosition;
            Vector3 scaleBefore = rect.localScale;
            float until = Time.unscaledTime + 0.5f;
            while (Time.unscaledTime < until)
                yield return null;
            if (rect != null && ((rect.anchoredPosition - before).sqrMagnitude > 0.0001f || rect.localScale != scaleBefore))
                moving++;
        }
        if (idles.Length < 5 || moving == 0)
            problems.Add("beasts tab: " + idles.Length + " portraits have the idle animation, " + moving + " moving");
        else
            report.AppendLine("beasts tab: " + idles.Length + " portraits with the idle animation, " + moving + " moving");

        Camera camera = Camera.main;
        if (camera != null)
        {
            RenderTexture target = new RenderTexture(540, 1200, 24);
            camera.targetTexture = target;
            for (int frame = 0; frame < 3; frame++)
                yield return null;
            Capture(camera, target, Path.Combine(shots, "beasts_tab.png"));
            camera.targetTexture = null;
            Object.Destroy(target);
        }
    }

    static Vector2 Rotate(Vector2 v, float degrees)
    {
        float r = degrees * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }

    static Collider2D Wall(string prefix)
    {
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (root.name.StartsWith(prefix))
                return root.GetComponent<Collider2D>();
        }
        return null;
    }

    // saves what the camera sees (the HUD is drawn on top by moving its canvases onto the camera)
    static void Capture(Camera camera, RenderTexture target, string path)
    {
        List<Canvas> moved = new List<Canvas>();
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

    void CollectErrors(string message, string stackTrace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            errors.Add(type + ": " + message);
    }

    static string Environment(string name, string fallback)
    {
        string value = System.Environment.GetEnvironmentVariable(name);
        return string.IsNullOrEmpty(value) ? fallback : value;
    }
}
#endif

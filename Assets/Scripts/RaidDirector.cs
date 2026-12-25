using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// the WORLD RAID: today's boss in its own arena (its boss stage), for a short attempt.
// the stage's waves are swapped for one endless wave of its minions, the boss is called in after
// READY, and every point of damage you deal to the boss counts. knock it out and it gets back up
// (bonus damage). when the time is up, or the barrier breaks, your damage comes off the boss's
// shared health online (OnlineService) and a card shows how the world is doing.
// it never touches your campaign: no stage is won, no coins or stars are saved.
// v1.9 PARTY RAID (Party): the same raid with friends. READY is pressed for everyone at once, the
// boss's health is shared (everyone's damage adds up, in "party points" so every difficulty is
// fair), a knockout happens for the whole party, and the leader's clock ends the raid
public class RaidDirector : MonoBehaviour
{
    public static bool Active { get; private set; }
    // how long one attempt lasts
    public static float Seconds => Mathf.Max(20f, GameTuning.Get.raidSeconds);

    private WaveManager waves;
    private StageManager stage;
    private EnemyWave bossWave;
    private Enemy boss;
    private int lastBossHealth;
    private long damage;
    private int knockouts;
    private float endsAt = -1f;
    private float bossDownAt = -1f;
    private bool over;
    private TMP_Text timerText;
    private RectTransform card;
    // party raid
    private bool party;
    private double partyDamage;
    private long bonus;
    private bool overCalled;
    private TMP_Text boardText;
    private Button againButton;

    // the clock: the party uses real time (nobody's pause or slow motion changes it)
    float Now => party ? Time.unscaledTime : Time.time;

    // OnlinePanel's PLAY RAID: open today's boss stage in raid mode
    public static bool Begin()
    {
        return BeginStage(OnlineService.Today.stage);
    }

    // the party raid opens the stage the leader picked
    public static bool BeginStage(int stageNumber)
    {
        Active = true;
        if (LoadingScreen.LoadStage(stageNumber))
            return true;
        Active = false;
        return false;
    }

    public static void End()
    {
        Active = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    // runs before the stage's Start, so the waves can still be swapped
    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!Active)
            return;
        WaveManager found = Object.FindAnyObjectByType<WaveManager>();
        if (found == null)
        {
            // back on the map: the raid is over
            Active = false;
            return;
        }
        GameObject root = new GameObject("RaidDirector");
        RaidDirector director = root.AddComponent<RaidDirector>();
        director.Setup(found);
    }

    void Setup(WaveManager found)
    {
        waves = found;
        stage = Object.FindAnyObjectByType<StageManager>();
        party = PartyRaid.Active;
        EnemySpawnEntry[] minions = null;
        foreach (EnemyWave wave in waves.waves)
        {
            if (wave == null)
                continue;
            if (wave.isBoss || wave.bossSpawnsLast || wave.bossSpawnIndex >= 0)
                bossWave = wave;
            else if (minions == null && wave.IsTimed)
                minions = wave.spawnTable;
        }
        if (bossWave == null || minions == null)
        {
            Debug.LogWarning("World Raid: this stage has no boss wave or no timed wave, so it plays normally.");
            Active = false;
            Destroy(gameObject);
            return;
        }
        // one endless wave of the boss's minions (the attempt ends by time, never by clearing it)
        waves.waves = new[]
        {
            new EnemyWave
            {
                waveName = "World Raid",
                element = bossWave.element,
                spawnDuration = 9999f,
                spawnTable = minions,
                spawnGap = new Vector2(2.4f, 3.4f),
                maxAlive = 4,
                speedMultiplier = 0.9f
            }
        };
        BuildTimer();
        // the party: friends on the launch line, the 3-2-1, the party board
        if (party)
            gameObject.AddComponent<PartyRaidView>();
    }

    void Update()
    {
        if (waves == null)
            return;
        if (over)
        {
            // the leader's clock still ends the raid for everyone (even after the leader's barrier broke)
            if (party && !overCalled && endsAt > 0f && Now >= endsAt)
            {
                overCalled = true;
                Party.CallOver();
            }
            if (party)
                UpdateBoard();
            return;
        }

        // the attempt starts with READY (the party presses it for everyone when the leader says go)
        if (endsAt < 0f)
        {
            if (party)
            {
                if (!PartyRaid.Started)
                    return;
                waves.PressReady();
            }
            if (!waves.IsWaveInProgress)
                return;
            endsAt = Now + Seconds;
            CallBoss();
        }

        CountDamage();
        if (party)
            ShareHealth();
        else
            SoloKnockout();

        float left = Mathf.Max(0f, endsAt - Now);
        timerText.text = party
            ? "PARTY  " + Mathf.CeilToInt(left) + "s   ·   TEAM " + Party.TotalDamage()
            : "RAID  " + Mathf.CeilToInt(left) + "s   ·   DAMAGE " + damage;
        if (left <= 0f || (stage != null && stage.IsFinished) || (party && PartyRaid.OverCalled))
            Finish(left <= 0f || PartyRaid.OverCalled);
    }

    // knocked out: bonus, and it gets back up a moment later
    void SoloKnockout()
    {
        if (boss == null || boss.IsDead)
        {
            if (bossDownAt < 0f)
            {
                bossDownAt = Now;
                knockouts++;
                damage += GameTuning.Get.raidKnockoutBonus;
                StageToast.Show("KNOCKOUT!", "+" + GameTuning.Get.raidKnockoutBonus + " raid damage - it gets back up...",
                    UiTheme.Gold, 1.6f, 0.62f);
            }
            else if (Now - bossDownAt > 2.5f && !AnyBossAlive())
            {
                CallBoss();
            }
        }
    }

    // the party's boss: its health is what's left of everyone's damage, a knockout every "life"
    void ShareHealth()
    {
        Party.ReportDamage((long)partyDamage);
        long total = Party.TotalDamage();
        long life = Party.BossLife;
        int partyKnockouts = (int)(total / life);
        if (partyKnockouts > knockouts)
        {
            int newOnes = partyKnockouts - knockouts;
            knockouts = partyKnockouts;
            bonus += newOnes * (long)GameTuning.Get.raidKnockoutBonus;
            StageToast.Show("PARTY KNOCKOUT!", "+" + GameTuning.Get.raidKnockoutBonus + " for everyone - it gets back up...",
                UiTheme.Gold, 1.6f, 0.62f);
            if (boss != null && !boss.IsDead)
            {
                // our own boss falls too, even if a friend landed the last hit
                lastBossHealth = 0;
                boss.RaidKnockout();
            }
            bossDownAt = Now;
            return;
        }
        if (boss == null || boss.IsDead)
        {
            if (bossDownAt < 0f)
                bossDownAt = Now;
            else if (Now - bossDownAt > 2.5f && !AnyBossAlive())
                CallBoss();
            return;
        }
        // friends' hits take the health down here too
        double remaining = life - (total % life);
        int target = Mathf.Clamp(Mathf.RoundToInt((float)(boss.MaxHealthTotal * remaining / life)), 1, boss.MaxHealthTotal);
        if (target != boss.CurrentHealth)
            boss.SetHealth(target);
        lastBossHealth = boss.CurrentHealth;
    }

    void CallBoss()
    {
        bossDownAt = -1f;
        int index = bossWave.bossSpawnIndex >= 0 ? bossWave.bossSpawnIndex : bossWave.bossSpawnsLast ? bossWave.enemyCount - 1 : 0;
        Enemy prefab = bossWave.enemyPrefabs[Mathf.Max(0, index) % bossWave.enemyPrefabs.Length];
        boss = Object.Instantiate(prefab, waves.spawnPoint.position, Quaternion.identity);
        boss.ApplyWaveData(bossWave.element, bossWave.extraHealth, WaveManager.WalkSpeed(bossWave.speedMultiplier));
        boss.SetRoute(waves.routeWaypoints, 0f);
        boss.SetBoss(bossWave.bossName, bossWave.bossHealthBonus, WaveManager.BossWalkSpeed(bossWave.speedMultiplier) * 0.6f);
        boss.transform.localScale = Vector3.one * 1.5f;
        ChapterBossAbility.AttachIfChapterBoss(boss, waves, bossWave);
        // the raid's own health for this boss, so a knockout is possible in one attempt
        boss.MakeRaidBoss(Mathf.Max(10, GameTuning.Get.raidBossHealth));
        lastBossHealth = boss.CurrentHealth;
    }

    bool AnyBossAlive()
    {
        foreach (Enemy enemy in Enemy.ActiveEnemies)
        {
            if (enemy != null && enemy.isBoss && !enemy.IsDead)
            {
                // Pyrax's rebirth: the new phoenix counts as the boss
                boss = enemy;
                lastBossHealth = enemy.CurrentHealth;
                bossDownAt = -1f;
                return true;
            }
        }
        return false;
    }

    // our own hits: the boss's health that went down since last time
    void CountDamage()
    {
        if (boss == null)
            return;
        int now = boss.IsDead ? 0 : boss.CurrentHealth;
        if (now < lastBossHealth)
        {
            if (party)
                // CHAOS TIME: every hit counts twice
                partyDamage += (lastBossHealth - now) * (double)Party.BossLife / Mathf.Max(1, boss.MaxHealthTotal) *
                    (PartyRaid.ChaosTime ? 2.0 : 1.0);
            else
                damage += lastBossHealth - now;
        }
        lastBossHealth = now;
    }

    void Finish(bool timeUp)
    {
        over = true;
        CountDamage();
        GameAudio.Play(timeUp ? Sfx.Victory : Sfx.Defeat);
        GameTime.SetBase(0f);
        if (party)
        {
            Party.ReportDamage((long)partyDamage);
            damage = (long)partyDamage + bonus;
            Party.WriteState(new Dictionary<string, object> { { "k", "out" }, { "d", (long)partyDamage } });
            Party.FinishedRaid();
        }
        BuildCard(timeUp);
        OnlineService.SubmitRaidDamage(damage, ok => OnlineService.FetchRaid(ShowWorld));
    }

    // --- the screens ---

    Canvas MakeCanvas(string name, int order)
    {
        GameObject root = new GameObject(name, typeof(RectTransform));
        root.transform.SetParent(transform, false);
        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        CanvasScaler scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0.5f;
        root.AddComponent<GraphicRaycaster>();
        return canvas;
    }

    void BuildTimer()
    {
        Canvas canvas = MakeCanvas("RaidTimer", 255);
        Image back = LoadingScreen.Ui.Image(canvas.transform, "Back", new Color(0.2f, 0.08f, 0.3f, 0.85f), HudVisualUtility.RoundedSprite());
        back.type = Image.Type.Sliced;
        back.raycastTarget = false;
        RectTransform rect = back.rectTransform;
        // top left, under the boss's health bar (so its name stays readable)
        // and away from the combo counter on the right
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(36f, -300f);
        rect.sizeDelta = new Vector2(520f, 70f);
        timerText = LoadingScreen.Ui.Text(back.transform, "Text", party ? "PARTY RAID - getting ready..." : "RAID - press READY", 30f, UiTheme.Gold);
        LoadingScreen.Ui.Stretch(timerText.rectTransform);
        timerText.alignment = TextAlignmentOptions.Center;
        timerText.enableAutoSizing = true;
        timerText.fontSizeMin = 18f;
        timerText.fontSizeMax = 30f;
    }

    private TMP_Text worldText;

    void BuildCard(bool timeUp)
    {
        Canvas canvas = MakeCanvas("RaidResult", 970);
        Image dim = LoadingScreen.Ui.Image(canvas.transform, "Dim", new Color(0f, 0f, 0f, 0.7f), null);
        LoadingScreen.Ui.Stretch(dim.rectTransform);
        dim.raycastTarget = true;
        float height = party ? 1180f : 980f;
        card = LoadingScreen.Ui.Rect(canvas.transform, "Card", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, height));
        UiTheme.StylePanel(card.gameObject, UiTheme.Panel, UiTheme.Gold, 5f).raycastTarget = true;
        FitCard(canvas, card, height);

        OnlineService.RaidDay today = OnlineService.Today;
        if (party)
        {
            BuildPartyCard(timeUp, today, height);
            return;
        }
        Text(card, timeUp ? "RAID OVER!" : "THE BARRIER BROKE!", 64f, 380f, UiTheme.Gold);
        Text(card, "you hit " + today.boss.ToUpperInvariant() + " for", 34f, 270f, UiTheme.Cream);
        Text(card, damage + " DAMAGE", 92f, 170f, new Color(1f, 0.55f, 0.2f, 1f));
        Text(card, knockouts > 0 ? knockouts + " knockout" + (knockouts > 1 ? "s" : "") + " (+" + knockouts * GameTuning.Get.raidKnockoutBonus + ")" : "no knockouts this time", 30f, 80f, UiTheme.MutedText);
        worldText = Text(card, "sending your damage...", 32f, -40f, UiTheme.Cream);
        worldText.textWrappingMode = TextWrappingModes.Normal;
        worldText.rectTransform.sizeDelta = new Vector2(820f, 200f);

        Button again = Button(card, "RAID AGAIN", new Vector2(-210f, -360f), UiButtonRole.Primary);
        again.onClick.AddListener(() =>
        {
            GameTime.SetBase(1f);
            Begin();
        });
        Button map = Button(card, "WORLD MAP", new Vector2(210f, -360f), UiButtonRole.Secondary);
        map.onClick.AddListener(() =>
        {
            GameTime.SetBase(1f);
            End();
            LoadingScreen.LoadHub();
        });
    }

    // small phones: the card shrinks to fit
    static void FitCard(Canvas canvas, RectTransform rect, float height)
    {
        Canvas.ForceUpdateCanvases();
        RectTransform space = canvas.transform as RectTransform;
        if (space == null)
            return;
        float scale = Mathf.Min(1f, (space.rect.width - 30f) / 900f, (space.rect.height - 30f) / height);
        if (scale > 0f)
            rect.localScale = new Vector3(scale, scale, 1f);
    }

    void BuildPartyCard(bool timeUp, OnlineService.RaidDay today, float height)
    {
        float top = height * 0.5f;
        Text(card, timeUp ? "PARTY RAID OVER!" : "YOUR BARRIER BROKE!", 60f, top - 80f, UiTheme.Gold);
        Text(card, "your party hit " + Party.Boss.ToUpperInvariant() + " for", 32f, top - 170f, UiTheme.Cream);
        TMP_Text total = Text(card, Party.TotalDamage() + " DAMAGE", 86f, top - 260f, new Color(1f, 0.55f, 0.2f, 1f));
        total.name = "TeamTotal";
        Text(card, knockouts > 0 ? knockouts + " party knockout" + (knockouts > 1 ? "s" : "") + "  (+" + bonus + " for you)" : "no knockouts this time", 28f, top - 345f, UiTheme.MutedText);
        boardText = Text(card, "", 34f, top - 520f, UiTheme.Cream);
        boardText.rectTransform.sizeDelta = new Vector2(760f, 260f);
        boardText.alignment = TextAlignmentOptions.Top;
        boardText.richText = true;
        UpdateBoard();
        worldText = Text(card, "sending your damage...", 28f, top - 760f, UiTheme.Cream);
        worldText.textWrappingMode = TextWrappingModes.Normal;
        worldText.rectTransform.sizeDelta = new Vector2(820f, 150f);

        againButton = Button(card, Party.IsLeader ? "RAID AGAIN TOGETHER" : "NEXT RAID TOGETHER", new Vector2(-210f, -top + 110f), UiButtonRole.Primary);
        againButton.onClick.AddListener(() =>
        {
            if (!Party.CanGoAgain)
            {
                GameAudio.Play(Sfx.Denied);
                return;
            }
            GameTime.SetBase(1f);
            Party.Again();
            End();
            PartyPanel.OpenOnTheMap();
            LoadingScreen.LoadHub();
        });
        Button map = Button(card, "WORLD MAP", new Vector2(210f, -top + 110f), UiButtonRole.Secondary);
        map.onClick.AddListener(() =>
        {
            GameTime.SetBase(1f);
            Party.Leave();
            End();
            LoadingScreen.LoadHub();
        });
    }

    // the party board fills in as friends finish
    void UpdateBoard()
    {
        if (boardText == null)
            return;
        List<KeyValuePair<string, long>> board = Party.Board();
        List<Party.Member> members = Party.Members();
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        for (int i = 0; i < board.Count && i < 6; i++)
        {
            Color32 color = UiTheme.Cream;
            foreach (Party.Member member in members)
                if (member.name == board[i].Key)
                    color = Party.Colors[member.color];
            text.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(color)).Append(">").Append(i + 1).Append(". ")
                .Append(board[i].Key).Append("</color>   ").Append(board[i].Value).Append('\n');
        }
        boardText.text = text.ToString();
        Transform total = card != null ? card.Find("TeamTotal") : null;
        if (total != null)
            total.GetComponent<TMP_Text>().text = Party.TotalDamage() + " DAMAGE";
        if (againButton != null)
        {
            bool can = Party.CanGoAgain;
            againButton.interactable = can;
            UiTheme.SetLabel(againButton, can ? (Party.IsLeader ? "RAID AGAIN TOGETHER" : "NEXT RAID TOGETHER")
                : Party.IsLeader ? "WAITING FOR THE PARTY..." : "WAITING FOR THE LEADER...");
        }
    }

    void ShowWorld(OnlineService.RaidState state)
    {
        if (worldText == null)
            return;
        long max = OnlineService.Today.maxHealth;
        long left = System.Math.Max(0, max - state.total);
        string team = !string.IsNullOrEmpty(OnlineService.TeamCode)
            ? "\nyour team " + OnlineService.TeamName + ": " + state.teamTotal + " damage today" : "";
        worldText.text = (left == 0 ? "THE WORLD BEAT IT TODAY!" : "world boss: " + left + " / " + max + " health left") +
            "\nyou today: " + state.mine + " damage" + team +
            (OnlineService.Together ? "" : "\n(not shared yet: set up Firebase or play on the same Wi-Fi)");
    }

    static TMP_Text Text(RectTransform parent, string text, float size, float y, Color color)
    {
        TMP_Text label = LoadingScreen.Ui.Text(parent, "Text", text, size, color);
        LoadingScreen.Ui.Place(label.rectTransform, new Vector2(0f, y), new Vector2(840f, size * 1.4f));
        label.alignment = TextAlignmentOptions.Center;
        return label;
    }

    static Button Button(RectTransform parent, string label, Vector2 position, UiButtonRole role)
    {
        GameObject buttonObject = new GameObject("Button", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        LoadingScreen.Ui.Place(buttonObject.GetComponent<RectTransform>(), position, new Vector2(380f, 110f));
        Button button = buttonObject.GetComponent<Button>();
        UiTheme.StyleButton(button, role, false, 34f);
        UiTheme.SetLabel(button, label);
        return button;
    }

    void OnDestroy()
    {
        // leaving the stage some other way (pause menu): back to normal speed
        if (over)
            GameTime.SetBase(1f);
        // left a party raid halfway (quit from the pause menu): leave the party too
        if (party && Party.State == Party.Phase.Playing)
            Party.Leave();
    }
}

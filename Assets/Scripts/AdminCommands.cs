using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// what the admin remote can do on the player's phone (AdminLink receives the commands).
// in a stage: spawn any enemy of this stage, call the boss, clear or freeze or rush the enemies,
// heal the barrier, fill the POWER meter, change the game speed, pause, press READY, win or lose.
// anywhere: give coins, unlock every stage, show a message, open the map or a stage.
// each command answers with one short line that the admin sees
public static class AdminCommands
{
    private static readonly Color AdminGold = new Color(1f, 0.84f, 0.3f, 1f);

    public static string Run(string name, string argument)
    {
        StageManager stage = Object.FindAnyObjectByType<StageManager>();
        WaveManager waves = WaveManager.Current;
        switch (name)
        {
            case "SPAWN": return Spawn(waves, argument);
            case "BOSS": return SpawnBoss(waves);
            case "CLEAR": return ForEachEnemy(enemy => enemy.TakeDamage(999), "defeated");
            case "FREEZE": return ForEachEnemy(enemy => enemy.Root(3f), "frozen for 3 s");
            case "RUSH": return ForEachEnemy(enemy => enemy.Haste(2f, 4f), "rushing for 4 s");
            case "HEAL":
                if (stage == null) return "not in a stage";
                stage.AdminHealBarrier();
                return "barrier full";
            case "POWER":
                if (PowerMeter.Current == null) return "no POWER meter here";
                PowerMeter.Current.FillNow();
                return "Power Bumper ready";
            case "READY":
                if (waves == null || !waves.AdminPressReady()) return "no plan card up";
                return "READY pressed";
            case "SPEED":
                float speed;
                if (!float.TryParse(argument, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out speed))
                    speed = 1f;
                speed = Mathf.Clamp(speed, 0.25f, 3f);
                GameTime.SetBase(speed);
                return "speed x" + speed.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            case "PAUSE":
            case "RESUME":
                PauseMenu pause = Object.FindAnyObjectByType<PauseMenu>();
                if (pause == null) return "not in a stage";
                if (name == "PAUSE") pause.Pause(); else pause.Resume();
                return name == "PAUSE" ? "paused" : "playing";
            case "WIN":
                if (stage == null || stage.IsFinished) return "no stage running";
                stage.AdminWin();
                return "stage won";
            case "LOSE":
                if (stage == null || stage.IsFinished) return "no stage running";
                stage.AdminLose();
                return "stage lost";
            case "COINS":
                int coins;
                if (!int.TryParse(argument, out coins)) coins = 100;
                if (GameProgress.Instance == null) return "no save loaded";
                GameProgress.Instance.AddCoins(Mathf.Clamp(coins, 1, 100000));
                return "+" + coins + " coins";
            case "UNLOCK":
                if (GameProgress.Instance == null) return "no save loaded";
                GameProgress.Instance.AdminUnlockAll();
                return "every stage and Beast unlocked";
            case "SAY":
                StageToast.Show(string.IsNullOrEmpty(argument) ? "HELLO!" : argument.ToUpperInvariant(), "from the admin", AdminGold, 2.4f, 0.6f);
                return "message shown";
            case "MAP":
                return LoadingScreen.LoadHub() ? "opening the World Map" : "can't open the map";
            case "STAGE":
                int number;
                if (!int.TryParse(argument, out number)) return "which stage?";
                number = Mathf.Clamp(number, 1, ChapterData.StageCount);
                return LoadingScreen.LoadStage(number) ? "opening stage " + number : "can't open stage " + number;

            // --- more stage controls ---
            case "SKIP":
                if (waves == null || !waves.AdminSkipWave()) return "no wave running";
                ForEachEnemy(enemy => enemy.TakeDamage(999), "defeated");
                return "wave skipped";
            case "RESTART":
                if (stage == null) return "not in a stage";
                stage.RetryStage();
                return "restarting the stage";
            case "SHIELD":
                if (stage == null || stage.IsFinished) return "no stage running";
                AdminLink.Run(ShieldBarrier(stage, 20f));
                StageToast.Show("BARRIER SHIELD", "the barrier can't break for 20 s", new Color(0.55f, 0.9f, 1f, 1f), 1.8f, 0.6f);
                return "barrier shielded for 20 s";
            case "CHAOS":
                if (waves == null || waves.spawnPoint == null) return "not in a stage";
                AdminLink.Run(Chaos(waves, 15f));
                StageToast.Show("CHAOS!", "enemies everywhere for 15 s", new Color(1f, 0.4f, 0.3f, 1f), 1.6f, 0.6f);
                return "chaos for 15 s";

            // --- the player's Beast ---
            case "SWAP":
                PadSwapSystem swap = Object.FindAnyObjectByType<PadSwapSystem>();
                if (swap == null) return "not in a stage";
                swap.SwapToNextBeast();
                return "swapped to " + BeastName();
            case "SKILL":
                BeastController skillBeast = BeastController.Active;
                if (skillBeast == null) return "not in a stage";
                skillBeast.ActivateSkill();
                return BeastName() + " used its skill";
            case "POWERMOVE":
                BeastController powerBeast = BeastController.Active;
                if (powerBeast == null) return "not in a stage";
                PowerBurst.Trigger(powerBeast.ActiveBeast, powerBeast.transform.position + Vector3.up * 2f);
                return PowerBurst.PowerName(powerBeast.ActiveBeast) + "!";
            case "AUTOSHOT":
                return AutoShot();
            case "DIFFICULTY":
                if (stage != null) return "change it on the map";
                GameDifficulty level;
                if (!System.Enum.TryParse(argument, true, out level)) return "which difficulty?";
                GameSettings.Difficulty = level;
                return Difficulty.Name(level) + " campaign";
            // v1.8: HARD and HELL open only after finishing the difficulty before them; this opens or locks them
            case "LOCKS":
                Difficulty.AdminUnlockAll(argument == "open");
                return argument == "open" ? "HARD and HELL are open" : "HARD and HELL locked again (unless already played)";
            // the ending film, from the map
            case "ENDING":
                if (stage != null) return "open the map first (MAP)";
                if (EndingCutscene.IsPlaying) return "the ending is already playing";
                EndingCutscene.Play(() => GameAudio.PlayMusic(MusicTrack.Hub), GameSettings.Difficulty, false);
                return "the ending is playing";

            // --- fun for the audience ---
            case "CONFETTI":
                Canvas canvas = Object.FindAnyObjectByType<Canvas>();
                if (canvas == null) return "nothing to throw it on";
                UiConfetti.Burst(canvas);
                GameAudio.Play(Sfx.Star);
                return "confetti!";
            case "LIGHTNING":
                return Lightning();
            case "QUAKE":
                CameraShake.Shake(true);
                GameAudio.Play(Sfx.Rumble);
                return ForEachEnemy(enemy => enemy.KnockBack(Vector2.up, 0.7f, 0.35f), "shaken back");
            case "GIANT":
            case "TINY":
                float size = name == "GIANT" ? 1.5f : 0.65f;
                return ForEachEnemy(enemy => Resize(enemy, size), name == "GIANT" ? "made huge" : "made tiny");
            default:
                return "unknown command " + name;
        }
    }

    static string BeastName()
    {
        BeastController beast = BeastController.Active;
        return beast != null ? BeastRoster.GetName(beast.ActiveBeast) : "the Beast";
    }

    // keeps the barrier full for a while (every hit is mended right away)
    static System.Collections.IEnumerator ShieldBarrier(StageManager stage, float seconds)
    {
        float until = Time.time + seconds;
        while (stage != null && !stage.IsFinished && Time.time < until)
        {
            if (stage.BarrierHealth < stage.barrierMaxHealth)
                stage.AdminHealBarrier();
            yield return null;
        }
    }

    // CHAOS: a random enemy of this stage every 0.8 s, from all over the top of the field
    static System.Collections.IEnumerator Chaos(WaveManager waves, float seconds)
    {
        List<KeyValuePair<string, EnemySpawnEntry>> kinds = Catalog(waves);
        float until = Time.time + seconds;
        while (waves != null && kinds.Count > 0 && Time.time < until)
        {
            EnemySpawnEntry entry = kinds[Random.Range(0, kinds.Count)].Value;
            Vector3 at = waves.spawnPoint.position + new Vector3(Random.Range(-2.6f, 2.6f), Random.Range(-0.3f, 0.5f), 0f);
            waves.SpawnReinforcement(entry.prefab, entry.element, entry.spriteOverride, entry.scale > 0.01f ? entry.scale : 1f, at, 0);
            float next = Time.time + 0.8f;
            while (Time.time < next)
                yield return null;
        }
    }

    // launches the Beast from the pad at the nearest enemy
    static string AutoShot()
    {
        BeastController beast = BeastController.Active;
        if (beast == null) return "not in a stage";
        if (beast.State != BeastState.AtPad) return BeastName() + " is already flying";
        Enemy target = null;
        foreach (Enemy enemy in Enemy.ActiveEnemies)
        {
            if (enemy == null || enemy.IsDead)
                continue;
            if (target == null || (enemy.transform.position - beast.transform.position).sqrMagnitude <
                (target.transform.position - beast.transform.position).sqrMagnitude)
                target = enemy;
        }
        Rigidbody2D body = beast.GetComponent<Rigidbody2D>();
        if (body == null) return "no Beast body";
        Vector2 aim = target != null ? ((Vector2)(target.transform.position - beast.transform.position)).normalized : Vector2.up;
        body.linearVelocity = aim * 15f;
        beast.NotifyLaunched();
        return BeastName() + " launched" + (target != null ? " at the nearest enemy" : "");
    }

    // lightning from the sky on up to three enemies (2 damage each)
    static string Lightning()
    {
        List<Enemy> enemies = new List<Enemy>();
        foreach (Enemy enemy in Enemy.ActiveEnemies)
        {
            if (enemy != null && !enemy.IsDead)
                enemies.Add(enemy);
        }
        int strikes = 0;
        while (enemies.Count > 0 && strikes < 3)
        {
            Enemy target = enemies[Random.Range(0, enemies.Count)];
            enemies.Remove(target);
            FxArt.Strike(target.transform.position, 1.2f);
            target.TakeDamage(2);
            strikes++;
        }
        ScreenFlash.Show(new Color(1f, 0.95f, 0.5f, 1f), 0.25f, 0.3f);
        GameAudio.Play(Sfx.Thunder);
        return strikes == 0 ? "the sky flashed (no enemies)" : "lightning hit " + strikes + " enemies";
    }

    static void Resize(Enemy enemy, float factor)
    {
        enemy.transform.localScale *= factor;
        EnemyHitFeedback feedback = enemy.GetComponent<EnemyHitFeedback>();
        if (feedback != null)
            feedback.SetBasePose(enemy.transform.localScale, enemy.transform.localRotation);
    }

    // one line for the admin: where the player is and how it's going
    public static string Status()
    {
        StageManager stage = Object.FindAnyObjectByType<StageManager>();
        WaveManager waves = WaveManager.Current;
        int coins = GameProgress.Instance != null ? GameProgress.Instance.Coins : 0;
        if (stage == null)
            return "World Map · " + coins + " coins";
        string wave = waves != null && waves.waves != null
            ? "wave " + Mathf.Max(1, waves.CurrentWave) + "/" + waves.waves.Length + (waves.IsAwaitingReady ? " (plan card)" : "")
            : "";
        return "Stage " + stage.stageNumber + " · " + wave + " · barrier " + stage.BarrierHealth + "/" + stage.barrierMaxHealth +
            " · " + Enemy.ActiveEnemies.Count + " enemies · combo " + StageStats.Combo + " · " + BeastName() + " · " +
            Difficulty.Name(GameSettings.Difficulty) + " · " + coins + " coins" + (stage.IsFinished ? " · stage over" : "");
    }

    // the enemy kinds this stage uses (the admin's spawn buttons)
    public static string[] KindNames()
    {
        List<string> names = new List<string>();
        foreach (KeyValuePair<string, EnemySpawnEntry> pair in Catalog(WaveManager.Current))
            names.Add(pair.Key);
        return names.ToArray();
    }

    static List<KeyValuePair<string, EnemySpawnEntry>> Catalog(WaveManager waves)
    {
        List<KeyValuePair<string, EnemySpawnEntry>> list = new List<KeyValuePair<string, EnemySpawnEntry>>();
        if (waves == null || waves.waves == null)
            return list;
        HashSet<string> seen = new HashSet<string>();
        foreach (EnemyWave wave in waves.waves)
        {
            if (wave == null || wave.spawnTable == null)
                continue;
            foreach (EnemySpawnEntry entry in wave.spawnTable)
            {
                if (entry == null || entry.prefab == null)
                    continue;
                string label = Label(entry);
                if (seen.Add(label))
                    list.Add(new KeyValuePair<string, EnemySpawnEntry>(label, entry));
            }
        }
        return list;
    }

    static string Label(EnemySpawnEntry entry)
    {
        if (!string.IsNullOrEmpty(entry.displayName))
            return entry.displayName.Replace(',', ' ');
        SpriteRenderer art = entry.prefab.GetComponent<SpriteRenderer>();
        EnemyAbility.Kind kind = EnemyAbility.KindOf(entry.spriteOverride != null ? entry.spriteOverride : art != null ? art.sprite : null);
        return kind != EnemyAbility.Kind.None ? kind.ToString() : entry.prefab.name;
    }

    // SPAWN <name> or <name>*<count>: walks in from the spawn point and joins the wave
    static string Spawn(WaveManager waves, string argument)
    {
        if (waves == null || waves.spawnPoint == null)
            return "not in a stage";
        string label = argument ?? "";
        int count = 1;
        int star = label.LastIndexOf('*');
        if (star > 0)
        {
            int.TryParse(label.Substring(star + 1), out count);
            label = label.Substring(0, star);
        }
        count = Mathf.Clamp(count, 1, 10);
        foreach (KeyValuePair<string, EnemySpawnEntry> pair in Catalog(waves))
        {
            if (pair.Key != label)
                continue;
            EnemySpawnEntry entry = pair.Value;
            for (int i = 0; i < count; i++)
            {
                Vector3 at = waves.spawnPoint.position + new Vector3(Random.Range(-1.4f, 1.4f), Random.Range(-0.2f, 0.4f), 0f);
                waves.SpawnReinforcement(entry.prefab, entry.element, entry.spriteOverride, entry.scale > 0.01f ? entry.scale : 1f, at, 0);
            }
            return count + " " + label + (count > 1 ? "s" : "") + " sent in";
        }
        return "no " + label + " in this stage";
    }

    // the boss of this stage's boss wave walks in now (only on boss stages)
    static string SpawnBoss(WaveManager waves)
    {
        if (waves == null || waves.waves == null || waves.spawnPoint == null)
            return "not in a stage";
        foreach (EnemyWave wave in waves.waves)
        {
            if (wave == null || !(wave.isBoss || wave.bossSpawnsLast || wave.bossSpawnIndex >= 0) ||
                wave.enemyPrefabs == null || wave.enemyPrefabs.Length == 0)
                continue;
            foreach (Enemy enemy in Enemy.ActiveEnemies)
            {
                if (enemy != null && enemy.isBoss && !enemy.IsDead)
                    return wave.bossName + " is already here";
            }
            int index = wave.bossSpawnIndex >= 0 ? wave.bossSpawnIndex : wave.bossSpawnsLast ? wave.enemyCount - 1 : 0;
            Enemy prefab = wave.enemyPrefabs[Mathf.Max(0, index) % wave.enemyPrefabs.Length];
            Enemy boss = Object.Instantiate(prefab, waves.spawnPoint.position, Quaternion.identity);
            boss.ApplyWaveData(wave.element, wave.extraHealth, WaveManager.WalkSpeed(wave.speedMultiplier));
            boss.SetRoute(waves.routeWaypoints, 0f);
            boss.SetBoss(wave.bossName, wave.bossHealthBonus, WaveManager.BossWalkSpeed(wave.speedMultiplier));
            boss.transform.localScale = Vector3.one * 1.5f;
            ChapterBossAbility.AttachIfChapterBoss(boss, waves, wave);
            return wave.bossName + " called in";
        }
        return "this stage has no boss";
    }

    static string ForEachEnemy(System.Action<Enemy> action, string done)
    {
        List<Enemy> enemies = new List<Enemy>(Enemy.ActiveEnemies);
        int count = 0;
        foreach (Enemy enemy in enemies)
        {
            if (enemy == null || enemy.IsDead)
                continue;
            action(enemy);
            count++;
        }
        return count == 0 ? "no enemies" : count + " enemies " + done;
    }
}

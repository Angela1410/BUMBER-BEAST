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
            default:
                return "unknown command " + name;
        }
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
            " · " + Enemy.ActiveEnemies.Count + " enemies · combo " + StageStats.Combo + " · " + coins + " coins" +
            (stage.IsFinished ? " · stage over" : "");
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

using UnityEngine;

public enum GameDifficulty
{
    Easy,
    Medium,
    Hard,
    Hell
}

// what each difficulty changes (Settings > DIFFICULTY, MEDIUM is the normal game).
// the numbers live in GameTuning (Assets/Resources/GameTuning.asset), one value per difficulty:
// enemy speed, enemy health, extra barrier, aim assist, aim slow-mo and coins.
// enemy speed and health are set when enemies spawn, the barrier and coins once per stage
public static class Difficulty
{
    private static readonly string[] Names = { "EASY", "MEDIUM", "HARD", "HELL" };
    private static readonly Color32[] Colors =
    {
        new Color32(104, 173, 63, 255), new Color32(47, 145, 145, 255),
        new Color32(237, 125, 45, 255), new Color32(196, 52, 52, 255)
    };

    public static GameDifficulty Current => GameSettings.Difficulty;
    static int Index => Mathf.Clamp((int)Current, 0, Names.Length - 1);

    // other scripts read these to get the value for the difficulty we picked
    public static float EnemySpeed => GameTuning.Pick(GameTuning.Get.enemySpeed, Index, 1f);
    public static float EnemyHealth => GameTuning.Pick(GameTuning.Get.enemyHealth, Index, 1f);
    public static int BarrierBonus => GameTuning.Pick(GameTuning.Get.barrierBonus, Index, 0);
    public static float AssistStrength => GameTuning.Pick(GameTuning.Get.aimAssist, Index, 1f);
    public static float AimSlowMotion => GameTuning.Pick(GameTuning.Get.aimSlowMotion, Index, 1f);
    public static float RewardMultiplier => GameTuning.Pick(GameTuning.Get.coinMultiplier, Index, 1f);
    // Settings > FULL-POWER SHOTS (on by default), and EASY always
    public static bool FullPowerShots => GameSettings.FullPowerShots || Current == GameDifficulty.Easy;

    public static string Name(GameDifficulty difficulty)
    {
        return Names[Mathf.Clamp((int)difficulty, 0, Names.Length - 1)];
    }

    public static Color ColorOf(GameDifficulty difficulty)
    {
        return Colors[Mathf.Clamp((int)difficulty, 0, Colors.Length - 1)];
    }

    public static string Hex(GameDifficulty difficulty)
    {
        return ColorUtility.ToHtmlStringRGB(ColorOf(difficulty));
    }

    // multiplies the coins we earn (x1.5 on HARD, x2 on HELL)
    public static int ScaleReward(int coins)
    {
        return Mathf.RoundToInt(coins * RewardMultiplier);
    }

    // --- star colors: every difficulty's stars look different (EASY green, MEDIUM gold, HARD orange, HELL red) ---

    private static readonly Color32[] StarColors =
    {
        new Color32(122, 216, 84, 255), new Color32(255, 204, 66, 255),
        new Color32(255, 132, 40, 255), new Color32(232, 44, 70, 255)
    };

    public static Color StarColor(GameDifficulty difficulty)
    {
        return StarColors[Mathf.Clamp((int)difficulty, 0, StarColors.Length - 1)];
    }

    public static string StarHex(GameDifficulty difficulty)
    {
        return ColorUtility.ToHtmlStringRGB(StarColor(difficulty));
    }

    // --- unlocking: EASY and MEDIUM are open. finish MEDIUM (beat Pyrax) to open HARD, finish HARD for HELL ---

    private const string UnlockKey = "BumperBeast.Unlocked.";

    public static bool IsUnlocked(GameDifficulty difficulty)
    {
        if (difficulty <= GameDifficulty.Medium)
            return true;
        if (PlayerPrefs.GetInt(UnlockKey + difficulty, 0) == 1)
            return true;
        GameProgress progress = GameProgress.Instance;
        if (progress == null)
            return false;
        // the one before it is finished, or this one was already played (a save from before the lock)
        return progress.ClearedFor(difficulty - 1) >= ChapterData.StageCount || progress.ClearedFor(difficulty) > 0;
    }

    // what to do to open it ("Finish MEDIUM to unlock")
    public static string UnlockHint(GameDifficulty difficulty)
    {
        return "Finish the " + Name(difficulty - 1) + " campaign (beat Pyrax in stage " + ChapterData.StageCount + ") to unlock " + Name(difficulty);
    }

    // the last stage was beaten on this difficulty: opens the next one. true if it was locked before
    public static bool MarkFinished(GameDifficulty difficulty)
    {
        if (difficulty >= GameDifficulty.Hell)
            return false;
        GameDifficulty next = difficulty + 1;
        bool wasOpen = PlayerPrefs.GetInt(UnlockKey + next, 0) == 1;
        PlayerPrefs.SetInt(UnlockKey + next, 1);
        PlayerPrefs.Save();
        return !wasOpen;
    }

    // the admin remote: open (or lock again) HARD and HELL
    public static void AdminUnlockAll(bool open)
    {
        PlayerPrefs.SetInt(UnlockKey + GameDifficulty.Hard, open ? 1 : 0);
        PlayerPrefs.SetInt(UnlockKey + GameDifficulty.Hell, open ? 1 : 0);
        PlayerPrefs.Save();
    }

    // RESET PROGRESS locks them again
    public static void ResetUnlocks()
    {
        PlayerPrefs.DeleteKey(UnlockKey + GameDifficulty.Hard);
        PlayerPrefs.DeleteKey(UnlockKey + GameDifficulty.Hell);
    }

    // the saved choice is a locked difficulty (picked before the lock): back to MEDIUM
    public static void FixLockedChoice()
    {
        if (GameProgress.Instance != null && !IsUnlocked(GameSettings.Difficulty))
            GameSettings.Difficulty = GameDifficulty.Medium;
    }
}

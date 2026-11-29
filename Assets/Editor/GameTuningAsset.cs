#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

// makes Assets/Resources/GameTuning.asset (all the gameplay tuning numbers) if it's missing, and
// saves it once more when GameTuning gets new settings, so they show up in the file too.
// it runs by itself after every script reload (StageWaveLayouts.ApplyPendingChanges calls it)
// and before every build, so there's no menu step
public static class GameTuningAsset
{
    public const string AssetPath = "Assets/Resources/GameTuning.asset";

    // change this when GameTuning gets new settings, so the file gets saved once with them.
    // values already in the file are kept, new settings start at the numbers written in GameTuning
    // 2: v1.4 settings (screen fit, bounce power, recall, return, power meter, waves, aiming, idle)
    // 3: return when nothing is hit, help for new players
    // 4: the bosses' moves and rage modes
    // 5: the recall wait moved from launching to the SWAP button (recallSwapCooldown)
    // 6: faster pace (enemy and boss walk speed, spawn gaps, wave length, shorter group break)
    // 7: enemy abilities and combo settings (announcer voice, counter time)
    // 8: the World Raid (shared boss health, attempt length, raid boss health, knockout bonus)
    private const int FileVersion = 8;

    public static void Ensure()
    {
        GameTuning tuning = AssetDatabase.LoadAssetAtPath<GameTuning>(AssetPath);
        if (tuning == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources"))
                AssetDatabase.CreateFolder("Assets", "Resources");
            tuning = ScriptableObject.CreateInstance<GameTuning>();
            tuning.fileVersion = FileVersion;
            AssetDatabase.CreateAsset(tuning, AssetPath);
            AssetDatabase.SaveAssets();
            Debug.Log("Bumper Beast: made " + AssetPath + ". Click it to change the gameplay numbers.");
            return;
        }

        if (tuning.fileVersion < FileVersion)
        {
            // the old 2 second group break felt slow, so it gets the new number once
            // (only if nobody changed it from the old one)
            if (tuning.fileVersion < 6 && Mathf.Approximately(tuning.breakBetweenGroups, 2f))
                tuning.breakBetweenGroups = 1.2f;
            tuning.fileVersion = FileVersion;
            EditorUtility.SetDirty(tuning);
            AssetDatabase.SaveAssetIfDirty(tuning);
        }
    }
}
#endif

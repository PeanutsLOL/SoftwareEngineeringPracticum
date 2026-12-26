using UnityEngine;

/// <summary>
/// Small persistent record for the difficulty tiers. Easy is always open;
/// clearing Easy unlocks Normal, clearing Normal unlocks Hard and clearing Hard
/// unlocks Endless. Only a real twelve-wave victory calls RecordVictory.
/// </summary>
public static class CampaignProgress
{
    private const string SelectedKey = "Tower6.Progress.SelectedDifficulty";
    private const string ClearedLevelsKey = "Tower6.Progress.ClearedLevels";
    private const string BestEndlessWaveKey = "Tower6.Progress.BestEndlessWave";

    public struct Snapshot
    {
        public int selected;
        public int clearedLevels;
        public int bestEndlessWave;
    }

    private static DifficultyTier ClampTier(int value)
    {
        return (DifficultyTier)Mathf.Clamp(value, (int)DifficultyTier.Easy, (int)DifficultyTier.Endless);
    }

    /// <summary>0 = none cleared, 1 = Easy, 2 = Normal, 3 = Hard (the three form a chain).</summary>
    public static int ClearedLevels
    {
        get { return Mathf.Clamp(PlayerPrefs.GetInt(ClearedLevelsKey, 0), 0, 3); }
    }

    /// <summary>Highest Endless wave ever reached; zero until the first Endless run.</summary>
    public static int BestEndlessWave
    {
        get { return Mathf.Max(0, PlayerPrefs.GetInt(BestEndlessWaveKey, 0)); }
    }

    /// <summary>Stores the best reached wave. Lower values never overwrite a record.</summary>
    public static void RecordEndlessWave(int wave)
    {
        if (wave <= BestEndlessWave) return;
        PlayerPrefs.SetInt(BestEndlessWaveKey, Mathf.Max(0, wave));
        PlayerPrefs.Save();
    }

    public static DifficultyTier SelectedDifficulty
    {
        get { return ClampTier(PlayerPrefs.GetInt(SelectedKey, 0)); }
        set
        {
            DifficultyTier tier = ClampTier((int)value);
            if (!IsUnlocked(tier)) return;
            PlayerPrefs.SetInt(SelectedKey, (int)tier);
            PlayerPrefs.Save();
        }
    }

    public static bool IsUnlocked(DifficultyTier tier)
    {
        if (tier == DifficultyTier.Easy) return true;
        // Normal needs one clear (Easy), Hard two, Endless three (all regular tiers).
        return ClearedLevels >= (int)tier;
    }

    /// <summary>Call only after all twelve waves are cleared and the victory overlay is reached.</summary>
    public static bool RecordVictory(DifficultyTier tier)
    {
        if (tier == DifficultyTier.Endless) return false;
        tier = ClampTier((int)tier);
        if (!IsUnlocked(tier)) return false;
        bool changed = false;
        int requiredClears = (int)tier + 1;
        if (requiredClears > ClearedLevels)
        {
            PlayerPrefs.SetInt(ClearedLevelsKey, requiredClears);
            changed = true;
        }
        PlayerPrefs.SetInt(SelectedKey, (int)tier);
        PlayerPrefs.Save();
        return changed;
    }

    public static Snapshot Capture()
    {
        return new Snapshot
        {
            selected = PlayerPrefs.GetInt(SelectedKey, (int)DifficultyTier.Easy),
            clearedLevels = PlayerPrefs.GetInt(ClearedLevelsKey, 0),
            bestEndlessWave = PlayerPrefs.GetInt(BestEndlessWaveKey, 0)
        };
    }

    public static void Restore(Snapshot snapshot, bool save = true)
    {
        PlayerPrefs.SetInt(SelectedKey, snapshot.selected);
        PlayerPrefs.SetInt(ClearedLevelsKey, snapshot.clearedLevels);
        PlayerPrefs.SetInt(BestEndlessWaveKey, snapshot.bestEndlessWave);
        if (save) PlayerPrefs.Save();
    }

    public static void ClearSaved()
    {
        PlayerPrefs.DeleteKey(SelectedKey);
        PlayerPrefs.DeleteKey(ClearedLevelsKey);
        PlayerPrefs.DeleteKey(BestEndlessWaveKey);
        PlayerPrefs.Save();
    }
}

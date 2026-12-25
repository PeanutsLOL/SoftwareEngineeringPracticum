using UnityEngine;

/// <summary>
/// Small persistent record for the three difficulty tiers. Easy is always open;
/// clearing Easy unlocks Normal, clearing Normal unlocks Hard. Only a real
/// twelve-wave victory calls RecordVictory. The old shop wallet and perk bonuses
/// are intentionally not part of this record.
/// </summary>
public static class CampaignProgress
{
    private const string SelectedKey = "Tower6.Progress.SelectedDifficulty";
    private const string ClearedLevelsKey = "Tower6.Progress.ClearedLevels";

    public struct Snapshot
    {
        public int selected;
        public int clearedLevels;
    }

    private static DifficultyTier ClampTier(int value)
    {
        return (DifficultyTier)Mathf.Clamp(value, (int)DifficultyTier.Easy, (int)DifficultyTier.Hard);
    }

    /// <summary>0 = none cleared, 1 = Easy, 2 = Normal, 3 = Hard (the three form a chain).</summary>
    public static int ClearedLevels
    {
        get { return Mathf.Clamp(PlayerPrefs.GetInt(ClearedLevelsKey, 0), 0, 3); }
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
        // Normal needs one clear (Easy); Hard needs two (Easy then Normal).
        return ClearedLevels >= (int)tier;
    }

    /// <summary>Call only after all twelve waves are cleared and the victory overlay is reached.</summary>
    public static bool RecordVictory(DifficultyTier tier)
    {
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
            clearedLevels = PlayerPrefs.GetInt(ClearedLevelsKey, 0)
        };
    }

    public static void Restore(Snapshot snapshot, bool save = true)
    {
        PlayerPrefs.SetInt(SelectedKey, snapshot.selected);
        PlayerPrefs.SetInt(ClearedLevelsKey, snapshot.clearedLevels);
        if (save) PlayerPrefs.Save();
    }

    public static void ClearSaved()
    {
        PlayerPrefs.DeleteKey(SelectedKey);
        PlayerPrefs.DeleteKey(ClearedLevelsKey);
        PlayerPrefs.Save();
    }
}

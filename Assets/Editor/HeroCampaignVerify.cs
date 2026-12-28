using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Step 5 integration test. It starts from a clean campaign, walks all twelve waves
/// of Easy, Normal and Hard through the real battle loop, and checks:
///   * 12 authored waves, 213 enemies, all six enemy kinds represented;
///   * 25s opening prep, 15s post-wave prep, 2%/s prep healing, 20 coins / 20s salary;
///   * bounty income and victory bookkeeping;
///   * Easy -> Normal -> Hard unlock chain, with a locked tier refusing selection;
///   * each tier's leak limit permits exactly that many leaks, and the next leak loses;
///   * defeat does not advance the campaign; result overlays show the real summary.
/// The test snapshots and restores the existing player's progress before it exits.
/// </summary>
public static class HeroCampaignVerify
{
    public const string Key = "HeroCampaignVerify.Pending";

    public static string Dir
    {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "_work", "hero_campaign")); }
    }

    public static string StatusPath { get { return Path.Combine(Dir, "status.txt"); } }

    [MenuItem("Tools/Hero Defense/Verify Full Campaign")]
    public static void Run()
    {
        Directory.CreateDirectory(Dir);
        try { if (File.Exists(StatusPath)) File.Delete(StatusPath); } catch { }
        SessionState.SetBool(Key, true);
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void OnScriptsLoaded()
    {
        if (!SessionState.GetBool(Key, false)) return;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    private static void Tick()
    {
        if (!SessionState.GetBool(Key, false))
        {
            EditorApplication.update -= Tick;
            return;
        }
        if (!EditorApplication.isPlaying) return;
        if (GameObject.Find("HeroCampaignVerifyRunner") != null) return;
        GameObject go = new GameObject("HeroCampaignVerifyRunner");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<HeroCampaignVerifyRunner>();
        EditorApplication.update -= Tick;
    }
}

public class HeroCampaignVerifyRunner : MonoBehaviour
{
    private readonly StringBuilder report = new StringBuilder();
    private int passes;
    private int failures;
    private bool finished;
    private bool restored;
    private float startedAt;
    private CampaignProgress.Snapshot originalProgress;

    private const int TotalBounty = 1294;
    private const int TotalEnemies = 213;

    private void Awake()
    {
        startedAt = Time.realtimeSinceStartup;
    }

    private void Update()
    {
        if (!finished && Time.realtimeSinceStartup - startedAt > 185f)
        {
            Debug.LogError("[HeroCampaignVerify] TIMEOUT");
            RestoreProgress();
            Finish(2);
        }
    }

    private IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(0.7f);
        originalProgress = CampaignProgress.Capture();
        CampaignProgress.ClearSaved();
        yield return ReloadBattle();

        VerifyContentAndDifficultyDefinitions();
        yield return VerifyFreshEasyStart();
        yield return VerifyNormalFlow();
        yield return VerifyHardFlow();
        yield return RunLeakLimit(DifficultyTier.Easy, 5, true);
        yield return RunLeakLimit(DifficultyTier.Normal, 3, false);
        yield return RunLeakLimit(DifficultyTier.Hard, 1, false);

        RestoreProgress();
        Check(restored, "the player's existing campaign snapshot is restored");
        Finish(failures == 0 ? 0 : 1);
    }

    // -----------------------------------------------------------------
    // Content and difficulty contract
    // -----------------------------------------------------------------

    private void VerifyContentAndDifficultyDefinitions()
    {
        HeroBattleManager battle = HeroBattleManager.Instance;
        DefenseContent content = battle != null ? battle.Content : null;
        Check(battle != null && content != null, "fresh SampleScene has a battle manager and content asset");
        if (content == null) return;

        Check(content.WaveCount == 12 && content.WaveList != null && content.WaveList.Length == 12,
            "the campaign authors exactly 12 waves");
        Check(Mathf.Approximately(content.firstWaveDelay, 25f),
            "the opening preparation lasts 25 seconds");
        Check(Mathf.Approximately(content.prepDuration, 15f),
            "the preparation after a cleared wave lasts 15 seconds");
        Check(Mathf.Approximately(content.prepHealPerSecond, 0.02f),
            "live heroes regenerate 2% of max HP per preparation second");
        Check(Mathf.Approximately(content.salaryInterval, 20f) && content.salaryAmount == 20,
            "salary pays 20 coins every 20 seconds");
        Check(content.startingMoney == 280, "the run starts with 280 coins");

        HashSet<EnemyKind> kinds = new HashSet<EnemyKind>();
        int total = 0;
        for (int w = 0; w < content.WaveList.Length; w++)
        {
            WaveDefinition wave = content.WaveList[w];
            int waveTotal = 0;
            if (wave != null && wave.groups != null)
            {
                for (int g = 0; g < wave.groups.Length; g++)
                {
                    WaveGroupDefinition group = wave.groups[g];
                    if (group == null || group.count <= 0) continue;
                    kinds.Add(group.enemy);
                    waveTotal += group.count;
                }
            }
            total += waveTotal;
            Check(waveTotal > 0, "wave " + (w + 1) + " has at least one enemy");
        }
        Check(kinds.Count == 6, "all six enemy kinds appear across the 12 waves, got " + kinds.Count);
        Check(total == TotalEnemies && content.TotalEnemyCount == TotalEnemies,
            "the 12 waves sum to 213 enemies, got " + total + " / " + content.TotalEnemyCount);

        DifficultyDefinition easy = content.GetDifficulty(DifficultyTier.Easy);
        DifficultyDefinition normal = content.GetDifficulty(DifficultyTier.Normal);
        DifficultyDefinition hard = content.GetDifficulty(DifficultyTier.Hard);
        DifficultyDefinition endless = content.GetDifficulty(DifficultyTier.Endless);
        Check(easy != null && normal != null && hard != null && endless != null,
            "all four difficulty definitions exist, including Endless");
        if (easy == null || normal == null || hard == null || endless == null) return;
        Check(Mathf.Approximately(easy.enemyHealthMultiplier, 0.8f) &&
              Mathf.Approximately(easy.enemyAttackMultiplier, 0.8f) && easy.leakLimit == 5,
            "Easy: HP x0.80, attack x0.80, leak limit 5");
        Check(Mathf.Approximately(normal.enemyHealthMultiplier, 1f) &&
              Mathf.Approximately(normal.enemyAttackMultiplier, 1.7f) && normal.leakLimit == 3,
            "Normal: HP x1.00, attack x1.70, leak limit 3");
        Check(Mathf.Approximately(hard.enemyHealthMultiplier, 1.55f) &&
              Mathf.Approximately(hard.enemyAttackMultiplier, 1.7f) && hard.leakLimit == 1,
            "Hard: HP x1.55, attack x1.70, leak limit 1");
        Check(endless.endless && endless.leakLimit == 0 &&
              Mathf.Approximately(endless.enemyHealthMultiplier, 1.55f) &&
              Mathf.Approximately(endless.enemyAttackMultiplier, 1.7f),
            "Endless: one leak ends the run, starting from Hard scaling");
        Check(easy.enemyHealthMultiplier < normal.enemyHealthMultiplier &&
              normal.enemyHealthMultiplier < hard.enemyHealthMultiplier &&
              easy.enemyAttackMultiplier < normal.enemyAttackMultiplier &&
              normal.enemyAttackMultiplier <= hard.enemyAttackMultiplier &&
              easy.leakLimit > normal.leakLimit && normal.leakLimit > hard.leakLimit,
            "enemy scaling and leak allowance become stricter from Easy to Hard (attack is non-decreasing)");

        CampaignProgress.Snapshot fresh = CampaignProgress.Capture();
        Check(fresh.clearedLevels == 0, "the test starts from a fresh campaign record");
        Check(CampaignProgress.IsUnlocked(DifficultyTier.Easy) &&
              !CampaignProgress.IsUnlocked(DifficultyTier.Normal) &&
              !CampaignProgress.IsUnlocked(DifficultyTier.Hard) &&
              !CampaignProgress.IsUnlocked(DifficultyTier.Endless),
            "a fresh save unlocks Easy only");
        Check(CampaignProgress.SelectedDifficulty == DifficultyTier.Easy,
            "a fresh save defaults to Easy");
    }

    // -----------------------------------------------------------------
    // Easy: opening preparation, healing, salary, then the real 12 waves.
    // -----------------------------------------------------------------

    private IEnumerator VerifyFreshEasyStart()
    {
        HeroBattleManager battle = HeroBattleManager.Instance;
        GameManager game = GameManager.Instance;
        Check(battle != null && game != null, "Easy run starts with battle manager and GameManager");
        if (battle == null || game == null) yield break;
        Check(battle.Difficulty != null && battle.Difficulty.tier == DifficultyTier.Easy,
            "a fresh scene starts on Easy");
        Check(game.IsPlaying && battle.Money == 280 && battle.Leaked == 0 && battle.Kills == 0 &&
              battle.WavesCleared == 0 && battle.CurrentWave == 1,
            "the run opens at 280 coins, zero leaks/kills, wave 1 not yet cleared");
        Check(battle.Phase == BattlePhase.Preparing &&
              battle.PhaseTimeRemaining > 20f && battle.PhaseTimeRemaining <= 25.01f,
            "the opening phase is the authored 25-second preparation, remaining=" +
            battle.PhaseTimeRemaining.ToString("0.00"));
        Check(battle.LeakLimit == 5 && battle.TotalWaves == 12, "Easy run exposes 5 leaks allowed and 12 total waves");

        MapCube grass = FirstCube(MapCubeSlot.Grass);
        Check(grass != null && grass.heroUnit == null, "found an empty grass slot for the opening mechanics test");
        if (grass == null) yield break;

        battle.OnHeroCardClicked(HeroKind.ShieldGuard);
        Check(battle.ArmedKind == HeroKind.ShieldGuard, "tapping the Shield card arms the hero for placement");
        bool deployed = battle.TryDeploy(HeroKind.ShieldGuard, grass);
        Check(deployed && grass.heroUnit != null && battle.Money == 160,
            "placing Shield on grass costs 120 and leaves 160 coins");
        HeroUnit shield = grass.heroUnit;
        if (shield == null) yield break;

        float full = shield.MaxHp;
        shield.TakeDamage(100f);
        Check(Approx(shield.MaxHp, full, 0.01f) &&
              Approx(shield.CurrentHp, full - 80f, 0.05f),
            "the opening test has a damaged ShieldGuard before preparation healing");
        float beforeHeal = shield.CurrentHp;
        Time.timeScale = 10f;
        yield return new WaitForSeconds(2f);
        float expectedHeal = shield.MaxHp * battle.Content.prepHealPerSecond * 2f;
        Check(Approx(shield.CurrentHp - beforeHeal, expectedHeal, 1.8f),
            "during preparation the ShieldGuard heals 2% of max HP per second (expected +" +
            expectedHeal.ToString("0.0") + ", got +" + (shield.CurrentHp - beforeHeal).ToString("0.0") + ")");
        Check(battle.Phase == BattlePhase.Preparing && battle.PhaseTimeRemaining > 0f,
            "the run is still preparing while the heal check runs");

        // Advance (at 10x) to the first salary payment. One payment at t=20s is
        // +20 coins on top of the 160 left after buying Shield.
        yield return new WaitForSeconds(18.5f);
        Time.timeScale = 1f;
        Check(battle.Money == 180 && battle.TotalIncome == 20,
            "the first 20-second salary adds 20 coins (Money=" + battle.Money +
            ", TotalIncome=" + battle.TotalIncome + ")");
        Check(battle.Phase == BattlePhase.Preparing,
            "salary arrives while the opening preparation is still running");

        yield return AutoClearBattle(DifficultyTier.Easy, 5, 120);
        Check(CampaignProgress.ClearedLevels == 1 && CampaignProgress.SelectedDifficulty == DifficultyTier.Easy,
            "clearing Easy records one cleared tier and keeps Easy selected");
        Check(CampaignProgress.IsUnlocked(DifficultyTier.Normal) && !CampaignProgress.IsUnlocked(DifficultyTier.Hard),
            "Easy victory unlocks Normal but not Hard");

        // A locked tier must refuse selection.
        CampaignProgress.SelectedDifficulty = DifficultyTier.Hard;
        Check(CampaignProgress.SelectedDifficulty == DifficultyTier.Easy,
            "attempting to select locked Hard is ignored");
        CampaignProgress.SelectedDifficulty = DifficultyTier.Normal;
        Check(CampaignProgress.SelectedDifficulty == DifficultyTier.Normal,
            "Normal can be selected after clearing Easy");
    }

    // -----------------------------------------------------------------
    // Normal and Hard full clears through real scene reloads.
    // -----------------------------------------------------------------

    private IEnumerator VerifyNormalFlow()
    {
        yield return ReloadBattle();
        HeroBattleManager battle = HeroBattleManager.Instance;
        Check(battle != null && battle.Difficulty != null && battle.Difficulty.tier == DifficultyTier.Normal,
            "retry/reload starts a fresh run on the selected Normal difficulty");
        Check(battle != null && battle.Money == 280 && battle.WavesCleared == 0 && battle.Leaked == 0 &&
              battle.Phase == BattlePhase.Preparing && battle.PhaseTimeRemaining > 20f,
            "the Normal run resets money, wave and leak counters back to the opening state");
        if (battle == null) yield break;

        yield return AutoClearBattle(DifficultyTier.Normal, 3, 0);
        Check(CampaignProgress.ClearedLevels == 2, "clearing Normal records two cleared tiers");
        Check(CampaignProgress.IsUnlocked(DifficultyTier.Hard), "Normal victory unlocks Hard");
        CampaignProgress.SelectedDifficulty = DifficultyTier.Hard;
        Check(CampaignProgress.SelectedDifficulty == DifficultyTier.Hard,
            "Hard can be selected after clearing Normal");
    }

    private IEnumerator VerifyHardFlow()
    {
        yield return ReloadBattle();
        HeroBattleManager battle = HeroBattleManager.Instance;
        Check(battle != null && battle.Difficulty != null && battle.Difficulty.tier == DifficultyTier.Hard,
            "retry/reload starts a fresh run on Hard");
        if (battle == null) yield break;
        Check(battle.LeakLimit == 1 && battle.Difficulty.enemyAttackMultiplier > 1.5f &&
              battle.Difficulty.enemyHealthMultiplier > 1.4f,
            "the Hard run uses the stricter scaled enemies and only one allowed leak");

        yield return AutoClearBattle(DifficultyTier.Hard, 1, 0);
        Check(CampaignProgress.ClearedLevels == 3, "clearing Hard completes the three-tier campaign record");
        Check(CampaignProgress.IsUnlocked(DifficultyTier.Endless),
            "clearing Hard unlocks Endless");
        Check(CampaignProgress.SelectedDifficulty == DifficultyTier.Hard,
            "Hard remains selected after its victory");
    }

    private IEnumerator AutoClearBattle(DifficultyTier tier, int leakLimit, int spent)
    {
        HeroBattleManager battle = HeroBattleManager.Instance;
        GameManager game = GameManager.Instance;
        if (battle == null || game == null)
        {
            Check(false, tier + " run has live battle systems before the automated clear");
            yield break;
        }

        string label = tier.ToString();
        bool[] seenWave = new bool[13];
        int lastCleared = battle.WavesCleared;
        float firstPrepRemaining = -1f;
        int safety = 0;
        Time.timeScale = 40f;

        while (safety < 60000)
        {
            KillAllLivingEnemies();
            int cleared = battle.WavesCleared;
            if (cleared != lastCleared)
            {
                if (cleared >= 1 && cleared <= 12) seenWave[cleared] = true;
                if (cleared == 1) firstPrepRemaining = battle.PhaseTimeRemaining;
                if (cleared < 12)
                    Check(battle.Phase == BattlePhase.Preparing,
                        label + ": clearing wave " + cleared + " enters the next preparation phase");
                lastCleared = cleared;
            }
            if (battle.ResultResolved) break;
            safety++;
            yield return null;
        }

        bool sawAll = true;
        for (int w = 1; w <= 12; w++) if (!seenWave[w]) sawAll = false;
        Check(sawAll, label + ": observed wave clear progress 1 through 12 in order");
        Check(firstPrepRemaining > 13f && firstPrepRemaining <= 15.01f,
            label + ": the first clear settles into a fresh 15-second preparation, remaining=" +
            firstPrepRemaining.ToString("0.00"));
        Check(battle.ResultResolved && battle.Victory && !battle.Defeat,
            label + ": the 12th cleared wave resolves as victory");
        Check(battle.WavesCleared == 12 && battle.CurrentWave == 12 && battle.TotalWaves == 12,
            label + ": victory bookkeeping reports 12/12 waves");
        Check(battle.Kills == TotalEnemies && battle.Leaked == 0,
            label + ": every one of the 213 enemies was defeated with zero leaks (kills=" +
            battle.Kills + ", leaks=" + battle.Leaked + ")");
        Check(battle.LeakLimit == leakLimit, label + ": leak limit remains " + leakLimit + " for the run");
        Check(game.State == GameOutcome.Victory && Mathf.Approximately(Time.timeScale, 0f),
            label + ": GameManager is in Victory and the battlefield is frozen");
        Check(battle.TotalIncome >= TotalBounty &&
              (battle.TotalIncome - TotalBounty) % 20 == 0,
            label + ": income is 1294 kill bounty plus whole 20-coin salary payments, got " +
            battle.TotalIncome);
        Check(battle.Money == 280 - spent + battle.TotalIncome,
            label + ": final coins equal starting coins minus purchases plus all income (money=" +
            battle.Money + ", income=" + battle.TotalIncome + ", spent=" + spent + ")");

        Time.timeScale = 1f;
        yield return new WaitForSecondsRealtime(0.7f);
        VerifyVictoryOverlay(tier, leakLimit, label);
    }

    // -----------------------------------------------------------------
    // Leak limits and defeat flow.
    // -----------------------------------------------------------------

    private IEnumerator RunLeakLimit(DifficultyTier tier, int expectedLimit, bool viaRealEnemy)
    {
        CampaignProgress.SelectedDifficulty = tier;
        yield return ReloadBattle();
        HeroBattleManager battle = HeroBattleManager.Instance;
        string label = tier.ToString();
        Check(CampaignProgress.SelectedDifficulty == tier &&
              battle != null && battle.Difficulty != null && battle.Difficulty.tier == tier,
            label + ": a fresh leak-limit run opens on the selected tier");
        if (battle == null) yield break;
        Check(battle.LeakLimit == expectedLimit && battle.Leaked == 0 && !battle.ResultResolved,
            label + ": leak-limit run starts unresolved with a zero leak count");

        if (viaRealEnemy)
        {
            // The first leak uses a real enemy walking its final waypoint, proving
            // reaching the end actually calls into the new campaign counter.
            EnemyDefinition def = battle.Content.GetEnemy(EnemyKind.GoblinInfantry);
            Transform[] positions = Waypoints.positions;
            Vector3 end = positions[positions.Length - 1].position;
            GameObject go = Instantiate(def.prefab, end, Quaternion.identity);
            Enemy enemy = go.GetComponent<Enemy>() ?? go.AddComponent<Enemy>();
            enemy.Configure(def, battle.Difficulty);
            SetPrivate(enemy, "index", positions.Length - 1);
            yield return null;
            yield return null;
            Check(battle.Leaked == 1 && !battle.ResultResolved,
                label + ": a real enemy reaching the final waypoint adds exactly one leak");
        }

        while (battle.Leaked < expectedLimit) battle.NotifyEnemyLeaked(null);
        yield return null;
        Check(battle.Leaked == expectedLimit && !battle.ResultResolved && GameManager.Instance.IsPlaying,
            label + ": " + expectedLimit + " leaks are still allowed and the run is unresolved");
        int clearedBefore = CampaignProgress.ClearedLevels;
        battle.NotifyEnemyLeaked(null);
        yield return null;
        Check(battle.Leaked == expectedLimit + 1 && battle.ResultResolved && battle.Defeat &&
              !battle.Victory && GameManager.Instance.State == GameOutcome.Defeat,
            label + ": the leak beyond " + expectedLimit + " immediately resolves as defeat");
        Check(Mathf.Approximately(Time.timeScale, 0f),
            label + ": defeat freezes the battlefield behind the result overlay");
        Check(CampaignProgress.ClearedLevels == clearedBefore,
            label + ": a defeat does not advance the cleared campaign tiers");

        yield return new WaitForSecondsRealtime(0.7f);
        VerifyDefeatOverlay(tier, expectedLimit, label);
    }

    // -----------------------------------------------------------------
    // Result-overlay checks (the actual HUD must explain the outcome).
    // -----------------------------------------------------------------

    private void VerifyVictoryOverlay(DifficultyTier tier, int leakLimit, string label)
    {
        HeroBattleHud hud = FindFirstObjectByType<HeroBattleHud>();
        Transform overlay = hud != null ? FindDeep(hud.transform, "ResultOverlay") : null;
        Check(overlay != null && overlay.gameObject.activeInHierarchy,
            label + ": the victory HUD overlay is active after the real 12th-wave clear");
        if (overlay == null) return;
        Text title = FindText(overlay, "Title");
        Text reward = FindText(overlay, "RewardText");
        Text meta = FindText(overlay, "Meta");
        Check(title != null && title.text == "防线守住了",
            label + ": result title reads 防线守住了");
        Check(reward != null && reward.text.Contains("击退 213") &&
              reward.text.Contains("漏怪 0 / " + leakLimit) &&
              reward.text.Contains("坚守 12 / 12"),
            label + ": result summary reports 213 kills, 0/" + leakLimit + " leaks and 12/12 waves, got " +
            (reward != null ? reward.text : "<missing>"));
        Check(meta != null && meta.text.Contains("难度 · " + DisplayNameOf(tier)),
            label + ": result metadata shows the completed difficulty");
    }

    private void VerifyDefeatOverlay(DifficultyTier tier, int limit, string label)
    {
        HeroBattleHud hud = FindFirstObjectByType<HeroBattleHud>();
        Transform overlay = hud != null ? FindDeep(hud.transform, "ResultOverlay") : null;
        Check(overlay != null && overlay.gameObject.activeInHierarchy,
            label + ": the defeat HUD overlay is active after the over-limit leak");
        if (overlay == null) return;
        Text title = FindText(overlay, "Title");
        Text subtitle = FindText(overlay, "Subtitle");
        Text reward = FindText(overlay, "RewardText");
        Text meta = FindText(overlay, "Meta");
        Check(title != null && title.text == "防线失守",
            label + ": defeat title reads 防线失守");
        Check(subtitle != null && subtitle.text.Contains("漏怪超过上限"),
            label + ": defeat subtitle explains that the leak limit was exceeded");
        Check(reward != null && reward.text.Contains("漏怪 " + (limit + 1) + " / " + limit) &&
              reward.text.Contains("坚守 0 / 12"),
            label + ": defeat summary reports the real over-limit leak count, got " +
            (reward != null ? reward.text : "<missing>"));
        Check(meta != null && meta.text.Contains("难度 · " + DisplayNameOf(tier)),
            label + ": defeat metadata shows its difficulty");
    }

    // -----------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------

    private IEnumerator ReloadBattle()
    {
        Time.timeScale = 1f;
        int oldId = HeroBattleManager.Instance != null ? HeroBattleManager.Instance.GetInstanceID() : 0;
        AsyncOperation op = SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Single);
        if (op != null)
            while (!op.isDone) yield return null;
        for (int i = 0; i < 600; i++)
        {
            HeroBattleManager current = HeroBattleManager.Instance;
            if (current != null && current.GetInstanceID() != oldId) break;
            yield return null;
        }
        yield return null;
        yield return null;
        yield return new WaitForSecondsRealtime(0.08f);
        HeroBattleManager battle = HeroBattleManager.Instance;
        if (battle != null && battle.Content != null)
        {
            // This suite isolates difficulty and campaign flow. Army orders have their
            // own dedicated coverage, so leave the draft out of these deterministic clears.
            battle.Content.armyOrderEveryWaves = 0;
        }
    }

    private static void KillAllLivingEnemies()
    {
        IReadOnlyList<Enemy> all = Enemy.All;
        for (int i = all.Count - 1; i >= 0; i--)
        {
            Enemy enemy = all[i];
            if (enemy != null && enemy.IsAlive) enemy.TakeDamage(1000000000f);
        }
    }

    private MapCube FirstCube(MapCubeSlot slot)
    {
        MapCube[] cubes = FindObjectsByType<MapCube>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < cubes.Length; i++)
            if (cubes[i] != null && cubes[i].slot == slot) return cubes[i];
        return null;
    }

    private static string DisplayNameOf(DifficultyTier tier)
    {
        switch (tier)
        {
            case DifficultyTier.Easy: return "简单";
            case DifficultyTier.Normal: return "正常";
            case DifficultyTier.Hard: return "困难";
        }
        return tier.ToString();
    }

    private static Text FindText(Transform root, string name)
    {
        Transform item = FindDeep(root, name);
        if (item == null) return null;
        return item.GetComponent<Text>();
    }

    private static Transform FindDeep(Transform parent, string name)
    {
        if (parent == null) return null;
        if (parent.name == name) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform result = FindDeep(parent.GetChild(i), name);
            if (result != null) return result;
        }
        return null;
    }

    private static bool Approx(float a, float b, float tolerance)
    {
        return Mathf.Abs(a - b) <= tolerance;
    }

    private static void SetPrivate(object target, string fieldName, object value)
    {
        if (target == null) return;
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        if (field != null) field.SetValue(target, value);
        else Debug.LogError("[HeroCampaignVerify] Missing private field " + fieldName + " on " + target.GetType().Name);
    }

    private void RestoreProgress()
    {
        if (restored) return;
        CampaignProgress.Restore(originalProgress, true);
        restored = true;
    }

    private void Check(bool condition, string description)
    {
        if (condition) passes++;
        else failures++;
        report.AppendLine((condition ? "PASS | " : "FAIL | ") + description);
    }

    private void Finish(int code)
    {
        if (finished) return;
        finished = true;
        Time.timeScale = 1f;
        RestoreProgress();
        report.AppendLine("PASS_COUNT=" + passes);
        report.AppendLine("FAIL_COUNT=" + failures);
        report.AppendLine("DONE");
        try
        {
            File.WriteAllText(HeroCampaignVerify.StatusPath, report.ToString(), Encoding.UTF8);
            Debug.Log("[HeroCampaignVerify] DONE pass=" + passes + " fail=" + failures);
        }
        catch (Exception e)
        {
            Debug.LogError("[HeroCampaignVerify] Could not write status: " + e);
            code = 1;
        }
        SessionState.SetBool(HeroCampaignVerify.Key, false);
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }
}

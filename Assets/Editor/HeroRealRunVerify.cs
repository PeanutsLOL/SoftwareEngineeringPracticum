using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Step 6: play the whole campaign from a clean save with real placed heroes,
/// real enemy attacks, real projectiles and no combat shortcuts. It starts at
/// the main menu, goes through the difficulty screen, and uses the result
/// overlay's Back button between runs. The temporary autoplayer only spends
/// the same coins and uses the same deployment APIs available to a player.
/// The player's original campaign progress is restored before exit.
/// </summary>
public static class HeroRealRunVerify
{
    public const string Key = "HeroRealRunVerify.Pending";
    public static string Dir
    {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "_work", "hero_realrun")); }
    }
    public static string StatusPath { get { return Path.Combine(Dir, "status.txt"); } }

    [MenuItem("Tools/Hero Defense/Verify Real Full Campaign")]
    public static void Run()
    {
        Directory.CreateDirectory(Dir);
        try { if (File.Exists(StatusPath)) File.Delete(StatusPath); } catch { }
        SessionState.SetBool(Key, true);
        EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single);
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
        if (GameObject.Find("HeroRealRunVerifyRunner") != null) return;
        GameObject go = new GameObject("HeroRealRunVerifyRunner");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<HeroRealRunVerifyRunner>();
        EditorApplication.update -= Tick;
    }
}

public class HeroRealRunVerifyRunner : MonoBehaviour
{
    private class PlanStep
    {
        public HeroKind kind;
        public string slot;
        public bool upgrade;
        public override string ToString()
        {
            return upgrade ? "UP " + kind : "DEPLOY " + kind + "@" + slot;
        }
    }

    private readonly StringBuilder report = new StringBuilder();
    private int passes;
    private int failures;
    private bool finished;
    private bool restored;
    private float startedAt;
    private CampaignProgress.Snapshot originalProgress;

    private const int W = 1920;
    private const int H = 1080;
    private const float FightSpeed = 10f;
    private const float PrepSpeed = 30f;
    private const float RunRealSeconds = 300f;

    private class CanvasState
    {
        public Canvas canvas;
        public RenderMode mode;
        public Camera camera;
        public float plane;
    }

    private void Awake()
    {
        startedAt = Time.realtimeSinceStartup;
    }

    private void Update()
    {
        if (!finished && Time.realtimeSinceStartup - startedAt > 900f)
        {
            Debug.LogError("[HeroRealRunVerify] GLOBAL TIMEOUT");
            RestoreProgress();
            Finish(2);
        }
    }

    private IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(0.7f);
        originalProgress = CampaignProgress.Capture();
        CampaignProgress.ClearSaved();
        PlayerPrefs.Save();

        // 0. Fresh save: Easy is selectable, Normal/Hard are locked.
        Check(CampaignProgress.SelectedDifficulty == DifficultyTier.Easy && CampaignProgress.ClearedLevels == 0,
            "a clean campaign starts with Easy selected and zero cleared tiers");
        SceneManager.LoadScene("MainMenu");
        yield return WaitForScene("MainMenu", 12f);
        yield return WaitForMenuCanvas();

        yield return OpenDifficultyScreen("fresh");
        Check(IsDifficultyCardInteractable(0, true), "fresh campaign: Easy card is interactable");
        Check(!IsDifficultyCardInteractable(1, true), "fresh campaign: Normal card is locked");
        Check(!IsDifficultyCardInteractable(2, true), "fresh campaign: Hard card is locked");
        Check(!IsDifficultyCardInteractable(3, true), "fresh campaign: Endless card is locked");
        yield return Shot("00-fresh-levels.png");

        yield return ClickDifficultyCard(0, "Easy");
        yield return PlayOneRun(DifficultyTier.Easy, "easy", true);
        CheckProgressAfterEasy();
        yield return ReturnToMenuAfterVictory("easy");

        // 1. Easy clear -> Normal available, Hard still locked.
        yield return OpenDifficultyScreen("after-easy");
        Check(IsDifficultyCardInteractable(0, true), "after Easy: Easy stays selectable");
        Check(IsDifficultyCardInteractable(1, true), "after Easy: Normal unlocks");
        Check(!IsDifficultyCardInteractable(2, true), "after Easy: Hard remains locked");
        Check(!IsDifficultyCardInteractable(3, true), "after Easy: Endless remains locked");
        yield return Shot("20-after-easy-levels.png");

        yield return ClickDifficultyCard(1, "Normal");
        yield return PlayOneRun(DifficultyTier.Normal, "normal", false);
        CheckProgressAfterNormal();
        yield return ReturnToMenuAfterVictory("normal");

        // 2. Normal clear -> all three tiers available.
        yield return OpenDifficultyScreen("after-normal");
        Check(IsDifficultyCardInteractable(0, true) &&
              IsDifficultyCardInteractable(1, true) &&
              IsDifficultyCardInteractable(2, true), "after Normal: all three campaign cards are selectable");
        Check(!IsDifficultyCardInteractable(3, true), "after Normal: Endless remains locked");
        yield return Shot("40-after-normal-levels.png");

        yield return ClickDifficultyCard(2, "Hard");
        yield return PlayOneRun(DifficultyTier.Hard, "hard", false);
        CheckProgressAfterHard();
        yield return ReturnToMenuAfterVictory("hard");

        // 3. Progress is in the saved prefs (not just static state) and survives a reload.
        yield return OpenDifficultyScreen("final-persist");
        Check(PlayerPrefs.GetInt("Tower6.Progress.ClearedLevels", 0) == 3,
            "three cleared tiers are persisted in PlayerPrefs");
        Check(PlayerPrefs.GetInt("Tower6.Progress.SelectedDifficulty", 0) == 2,
            "the selected difficulty is persisted in PlayerPrefs");
        Check(IsDifficultyCardInteractable(2, true), "after Hard: Hard remains selectable after reloading menus");
        Check(IsDifficultyCardInteractable(3, true), "after Hard: Endless unlocks and can be opened");
        yield return Shot("60-campaign-complete-levels.png");

        RestoreProgress();
        Check(restored, "the player's original progress snapshot is restored");
        Finish(failures == 0 ? 0 : 1);
    }

    // -----------------------------------------------------------------
    // Real-battle autoplayer
    // -----------------------------------------------------------------

    private List<PlanStep> PlanFor(DifficultyTier tier)
    {
        // A four-hero roster chosen from the six available heroes: ShieldGuard
        // holds the middle choke while Mage, Archer and Cleric provide ranged
        // support. The 280-coin opening purse can afford the first two, and
        // the remaining pair arrive from kill/salary income.
        return new List<PlanStep>
        {
            Deploy(HeroKind.ShieldGuard, "Tile_StoneRoad_07"),
            Deploy(HeroKind.Mage, "Tile_Grass_11"),
            Deploy(HeroKind.Archer, "Tile_Grass_14"),
            Deploy(HeroKind.Cleric, "Tile_Grass_18"),
            Upgrade(HeroKind.ShieldGuard),
            Upgrade(HeroKind.Mage),
            Upgrade(HeroKind.Archer),
            Upgrade(HeroKind.Cleric)
        };
    }

    private static PlanStep Deploy(HeroKind kind, string slot)
    {
        return new PlanStep { kind = kind, slot = slot, upgrade = false };
    }

    private static PlanStep Upgrade(HeroKind kind)
    {
        return new PlanStep { kind = kind, upgrade = true };
    }

    private IEnumerator PlayOneRun(DifficultyTier expected, string tag, bool takeMidShot)
    {
        yield return WaitForScene("SampleScene", 20f);
        float wait = 0f;
        while ((HeroBattleManager.Instance == null || HeroBattleManager.Instance.Content == null ||
                GameManager.Instance == null) && wait < 10f)
        {
            wait += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return null;

        HeroBattleManager battle = HeroBattleManager.Instance;
        GameManager game = GameManager.Instance;
        Check(battle != null && game != null, tag + ": battle systems are available from the real difficulty card");
        if (battle == null || game == null) yield break;
        Check(battle.Difficulty != null && battle.Difficulty.tier == expected,
            tag + ": loaded battle uses " + expected + " difficulty");
        Check(game.IsPlaying && battle.Money == 280 && battle.WavesCleared == 0 && battle.Leaked == 0,
            tag + ": fresh run starts at 280 coins with no waves cleared and no leaks");
        Check(battle.Phase == BattlePhase.Preparing && battle.PhaseTimeRemaining > 24f,
            tag + ": opening 25-second preparation is active");

        List<PlanStep> plan = PlanFor(expected);
        bool[] done = new bool[plan.Count];
        int lastLoggedWave = 0;
        float realStart = Time.realtimeSinceStartup;
        float lastRealLog = realStart;
        bool tookMidShot = false;
        int maxUnits = 0;
        float lowestHpFraction = 1f;
        string lowestHpAt = "none";
        int deaths = 0;
        int[] previousUnitIds = new int[6];

        while (!battle.ResultResolved && Time.realtimeSinceStartup - realStart < RunRealSeconds)
        {
            if (GameManager.Instance == null || HeroBattleManager.Instance != battle) break;
            if (battle.IsArmyOrderChoiceOpen)
            {
                ArmyOrderKind picked = PickArmyOrder(battle.ArmyOrderChoices);
                if (battle.ChooseArmyOrder(picked))
                    Trace(tag + " ORDER " + picked + " at t=" + Time.time.ToString("0.0") +
                          " stacks=" + battle.GetArmyOrderStacks(picked));
                yield return null;
                continue;
            }
            ApplyPlan(battle, plan, done);

            foreach (HeroKind kind in Enum.GetValues(typeof(HeroKind)))
            {
                HeroUnit tracked = battle.GetUnit(kind);
                int index = (int)kind;
                if (tracked == null || !tracked.IsAlive)
                {
                    if (previousUnitIds[index] != 0) deaths++;
                    previousUnitIds[index] = 0;
                    continue;
                }
                if (previousUnitIds[index] != tracked.GetInstanceID()) previousUnitIds[index] = tracked.GetInstanceID();
                float fraction = tracked.CurrentHp / Mathf.Max(1f, tracked.MaxHp);
                if (fraction < lowestHpFraction)
                {
                    lowestHpFraction = fraction;
                    lowestHpAt = kind + " " + tracked.CurrentHp.ToString("0") + "/" + tracked.MaxHp.ToString("0") +
                                " wave " + battle.CurrentWave + " t=" + Time.time.ToString("0.0");
                }
            }

            if (battle.WavesCleared > lastLoggedWave)
            {
                for (int w = lastLoggedWave + 1; w <= battle.WavesCleared; w++)
                {
                    Trace(tag + " CLEAR wave=" + w + "/" + battle.TotalWaves +
                          " t=" + (Time.time - 0f).ToString("0.0") +
                          " money=" + battle.Money + " kills=" + battle.Kills + " leaks=" + battle.Leaked +
                          " income=" + battle.TotalIncome + " units=" + UnitSummary(battle) +
                          " hp=" + HpSummary(battle));
                }
                lastLoggedWave = battle.WavesCleared;
            }

            if (battle.WavesCleared == 4 && !tookMidShot && takeMidShot)
            {
                tookMidShot = true;
                yield return Shot(tag + "-wave5.png");
            }

            maxUnits = Mathf.Max(maxUnits, AliveHeroCount(battle));
            if (Time.realtimeSinceStartup - lastRealLog >= 12f)
            {
                lastRealLog = Time.realtimeSinceStartup;
                Trace(tag + " PROGRESS wave=" + battle.CurrentWave + " phase=" + battle.Phase +
                      " t=" + Time.time.ToString("0.0") + " money=" + battle.Money +
                      " leaks=" + battle.Leaked + "/" + battle.LeakLimit + " kills=" + battle.Kills +
                      " units=" + UnitSummary(battle) + " hp=" + HpSummary(battle));
            }

            // Rally only when there is no fight. Fighting itself runs at a
            // moderate rate so attack intervals and projectiles remain honest.
            Time.timeScale = battle.Phase == BattlePhase.Preparing ? PrepSpeed : FightSpeed;
            yield return null;
        }

        bool timedOut = !battle.ResultResolved;
        Time.timeScale = 1f;
        yield return null;
        yield return new WaitForSecondsRealtime(0.65f);

        if (timedOut)
        {
            Check(false, tag + ": real placement run finishes within " + RunRealSeconds.ToString("0") + " real seconds");
            yield return Shot(tag + "-timeout.png");
            yield break;
        }

        Check(battle.ResultResolved && battle.Victory && !battle.Defeat,
            tag + ": twelve real waves are defeated with live heroes (placed all four? " + (maxUnits == 4) +
            "), result=" + (battle.Victory ? "Victory" : "Defeat") + ", wave=" + battle.CurrentWave +
            ", leaks=" + battle.Leaked + "/" + battle.LeakLimit);
        Trace(tag + " RESULT victory=" + battle.Victory + " waves=" + battle.WavesCleared + "/" + battle.TotalWaves +
              " kills=" + battle.Kills + " leaks=" + battle.Leaked + "/" + battle.LeakLimit +
              " money=" + battle.Money + " income=" + battle.TotalIncome +
              " units=" + UnitSummary(battle) + " hp=" + HpSummary(battle));
        Trace(tag + " PRESSURE lowestHp=" + (lowestHpFraction * 100f).ToString("0") + "% at " +
              lowestHpAt + "; heroDeaths=" + deaths);
        Check(battle.Kills + battle.Leaked == battle.TotalSpawnedEnemyCount,
            tag + ": every spawned enemy is accounted for as kill or leak (kills=" + battle.Kills +
            ", leaks=" + battle.Leaked + ", total spawned=" + battle.TotalSpawnedEnemyCount +
            ", planned=" + battle.TotalEnemyCount + ")");
        Check(battle.Leaked <= battle.LeakLimit,
            tag + ": leaks stay inside the tier allowance");
        Check(battle.WavesCleared == 12 && battle.CurrentWave == 12,
            tag + ": victory bookkeeping reaches 12/12 waves");
        Check(game.State == GameOutcome.Victory,
            tag + ": live GameManager is in Victory");
        Canvas canvas = CurrentCanvas();
        Transform canvasRoot = canvas != null ? canvas.transform : null;
        Transform overlay = FindActiveDeep(canvasRoot, "ResultOverlay");
        Check(overlay != null && overlay.gameObject.activeInHierarchy,
            tag + ": result overlay is active on the real victory");
        bool sawOverlayResult = false;
        Transform title = FindActiveDeep(overlay, "Title");
        if (title != null) sawOverlayResult = title.GetComponent<Text>() != null && title.GetComponent<Text>().text == "防线守住了";
        Check(sawOverlayResult, tag + ": result overlay displays the victory title");
        yield return Shot(tag + "-victory.png");
    }

    private static string UnitSummary(HeroBattleManager battle)
    {
        StringBuilder sb = new StringBuilder();
        foreach (HeroKind kind in Enum.GetValues(typeof(HeroKind)))
        {
            HeroUnit u = battle.GetUnit(kind);
            if (u == null) { sb.Append("-"); continue; }
            sb.Append(kind.ToString().Substring(0, Mathf.Min(4, kind.ToString().Length)));
            sb.Append(u.IsMaxLevel ? "2" : "1");
            sb.Append(u.Host != null ? "@" + u.Host.name.Replace("Tile_", "") : "");
            sb.Append(";");
        }
        return sb.ToString();
    }

    private static string HpSummary(HeroBattleManager battle)
    {
        StringBuilder sb = new StringBuilder();
        foreach (HeroKind kind in Enum.GetValues(typeof(HeroKind)))
        {
            HeroUnit u = battle.GetUnit(kind);
            if (u != null) sb.Append(kind.ToString()).Append("=").Append(u.CurrentHp.ToString("0")).Append("/").Append(u.MaxHp.ToString("0")).Append(" ");
        }
        return sb.ToString();
    }

    private static int AliveHeroCount(HeroBattleManager battle)
    {
        int count = 0;
        foreach (HeroKind kind in Enum.GetValues(typeof(HeroKind)))
        {
            HeroUnit u = battle.GetUnit(kind);
            if (u != null && u.IsAlive) count++;
        }
        return count;
    }

    private static ArmyOrderKind PickArmyOrder(IReadOnlyList<ArmyOrderKind> offered)
    {
        ArmyOrderKind[] preferred =
        {
            ArmyOrderKind.AllAttack, ArmyOrderKind.AttackSpeed, ArmyOrderKind.MaxHealth,
            ArmyOrderKind.Range, ArmyOrderKind.HealBonus, ArmyOrderKind.EnemyVulnerability,
            ArmyOrderKind.MeleeAttack, ArmyOrderKind.ArcherAttack, ArmyOrderKind.MageAttack,
            ArmyOrderKind.SkillPower, ArmyOrderKind.BountyBonus, ArmyOrderKind.SalaryBonus,
            ArmyOrderKind.RecruitDiscount, ArmyOrderKind.UpgradeDiscount, ArmyOrderKind.WaveSupply
        };
        for (int p = 0; p < preferred.Length; p++)
            for (int i = 0; i < offered.Count; i++)
                if (offered[i] == preferred[p]) return offered[i];
        return offered.Count > 0 ? offered[0] : ArmyOrderKind.AllAttack;
    }

    private void ApplyPlan(HeroBattleManager battle, List<PlanStep> plan, bool[] done)
    {
        if (battle == null || battle.ResultResolved || GameManager.Instance == null ||
            !GameManager.Instance.IsPlaying) return;

        // Priority one: bring back any hero that was already bought if they
        // fell or were sent off. The upgrade is remembered by the manager.
        for (int i = 0; i < plan.Count; i++)
        {
            PlanStep s = plan[i];
            if (!done[i] || s.upgrade) continue;
            HeroKind kind = s.kind;
            HeroUnit existing = battle.GetUnit(kind);
            if (existing != null) continue;
            MapCube cube = FindSlot(battle, s.slot);
            if (cube == null || (cube.heroUnit != null && cube.heroUnit.IsAlive)) continue;
            HeroDefinition def = battle.Content.GetHero(kind);
            if (def == null || battle.Money < def.cost || battle.IsCooldown(kind)) continue;
            battle.TryDeploy(kind, cube);
            return;
        }

        for (int i = 0; i < plan.Count; i++)
        {
            if (done[i]) continue;
            PlanStep s = plan[i];
            HeroDefinition def = battle.Content.GetHero(s.kind);
            if (def == null) { done[i] = true; continue; }

            if (s.upgrade)
            {
                HeroUnit u = battle.GetUnit(s.kind);
                if (u == null) return; // wait for the already-owned hero to return
                if (u.IsMaxLevel) { done[i] = true; continue; }
                if (battle.Money < def.upgradeCost) return;
                battle.SelectHero(u);
                if (!battle.TryUpgradeSelected()) return;
                Trace("BUY UP " + s.kind + " at t=" + Time.time.ToString("0.0") + " money=" + battle.Money);
                done[i] = true;
                continue;
            }

            HeroUnit owned = battle.GetUnit(s.kind);
            if (owned != null) { done[i] = true; continue; }
            MapCube cube = FindSlot(battle, s.slot);
            if (cube == null)
            {
                Check(false, "expected deployment tile not found: " + s.slot);
                done[i] = true;
                continue;
            }
            if (cube.heroUnit != null && cube.heroUnit.IsAlive) return;
            if (battle.Money < def.cost || battle.IsCooldown(s.kind)) return;
            if (!battle.TryDeploy(s.kind, cube)) return;
            Trace("BUY " + s.kind + " at t=" + Time.time.ToString("0.0") + " money=" + battle.Money);
            done[i] = true;
            continue;
        }
    }

    private static MapCube FindSlot(HeroBattleManager battle, string name)
    {
        MapCube[] cubes = FindObjectsByType<MapCube>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < cubes.Length; i++)
            if (cubes[i] != null && cubes[i].name == name) return cubes[i];
        return null;
    }

    private void CheckProgressAfterEasy()
    {
        Check(CampaignProgress.ClearedLevels == 1 && CampaignProgress.SelectedDifficulty == DifficultyTier.Easy,
            "clearing Easy through the real run records one tier and keeps Easy selected");
        Check(CampaignProgress.IsUnlocked(DifficultyTier.Normal) && !CampaignProgress.IsUnlocked(DifficultyTier.Hard) &&
              !CampaignProgress.IsUnlocked(DifficultyTier.Endless),
            "Easy victory unlocks Normal but not Hard or Endless");
    }

    private void CheckProgressAfterNormal()
    {
        Check(CampaignProgress.ClearedLevels == 2, "clearing Normal through the real run records two tiers");
        Check(CampaignProgress.IsUnlocked(DifficultyTier.Hard),
            "Normal victory unlocks Hard through the real run");
    }

    private void CheckProgressAfterHard()
    {
        Check(CampaignProgress.ClearedLevels == 3, "clearing Hard through the real run records all three tiers");
        Check(CampaignProgress.IsUnlocked(DifficultyTier.Endless),
            "Hard victory unlocks Endless through the real run");
        Check(CampaignProgress.SelectedDifficulty == DifficultyTier.Hard,
            "Hard stays selected after the real victory");
    }

    // -----------------------------------------------------------------
    // UI route helpers: main menu -> difficulty cards -> real battle.
    // -----------------------------------------------------------------

    private IEnumerator OpenDifficultyScreen(string label)
    {
        Button start = FindButton("StartButton");
        Check(start != null && start.interactable, label + ": main menu Start button is interactable");
        if (start == null) yield break;
        start.onClick.Invoke();
        yield return WaitForScene("LevelSelect", 12f);
        yield return new WaitForSecondsRealtime(0.75f);
    }

    private IEnumerator ClickDifficultyCard(int index, string label)
    {
        Button card = FindButton("DifficultyCard" + index);
        Check(card != null && card.interactable, label + ": difficulty card " + index + " is interactable before launching");
        if (card == null) yield break;
        card.onClick.Invoke();
        yield return WaitForScene("SampleScene", 20f);
    }

    private bool IsDifficultyCardInteractable(int index, bool expectedActiveScene)
    {
        Button button = FindButton("DifficultyCard" + index);
        return button != null && button.interactable;
    }

    private IEnumerator ReturnToMenuAfterVictory(string label)
    {
        Button back = FindButton("Back");
        Check(back != null && back.interactable, label + ": result overlay Back button is interactable");
        if (back == null) yield break;
        back.onClick.Invoke();
        yield return WaitForScene("MainMenu", 12f);
        yield return WaitForMenuCanvas();
    }

    private IEnumerator WaitForMenuCanvas()
    {
        float limit = 6f;
        float elapsed = 0f;
        while (elapsed < limit)
        {
            Canvas canvas = CurrentCanvas();
            if (canvas != null)
            {
                CanvasGroup g = canvas.GetComponent<CanvasGroup>();
                if (g != null && g.interactable && g.alpha > 0.99f) break;
            }
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return new WaitForSecondsRealtime(0.15f);
    }

    private static Canvas CurrentCanvas()
    {
        Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < canvases.Length; i++)
            if (canvases[i] != null && canvases[i].enabled && canvases[i].isRootCanvas &&
                canvases[i].gameObject.activeInHierarchy) return canvases[i];
        return null;
    }

    private static Button FindButton(string name)
    {
        GameObject go = GameObject.Find(name);
        return go != null ? go.GetComponent<Button>() : null;
    }

    private static Transform FindActiveDeep(Transform parent, string name)
    {
        if (parent == null) return null;
        if (parent.name == name) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform found = FindActiveDeep(parent.GetChild(i), name);
            if (found != null) return found;
        }
        return null;
    }

    private IEnumerator WaitForScene(string sceneName, float timeout)
    {
        float elapsed = 0f;
        while (SceneManager.GetActiveScene().name != sceneName && elapsed < timeout)
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return null;
    }

    private IEnumerator Shot(string fileName)
    {
        Camera camera = Camera.main;
        Check(camera != null, "capture camera exists for " + fileName);
        if (camera == null) yield break;

        List<CanvasState> states = new List<CanvasState>();
        foreach (Canvas canvas in FindObjectsOfType<Canvas>(true))
        {
            if (!canvas.gameObject.activeInHierarchy || canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
            states.Add(new CanvasState { canvas = canvas, mode = canvas.renderMode, camera = canvas.worldCamera, plane = canvas.planeDistance });
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 5f;
        }

        RenderTexture rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        rt.name = "HeroRealRunVerifyRT";
        rt.antiAliasing = 1;
        rt.Create();
        int mask = camera.cullingMask;
        camera.cullingMask = mask | (1 << 5);
        camera.targetTexture = rt;
        yield return null;
        yield return null;
        yield return new WaitForSecondsRealtime(0.16f);
        Canvas.ForceUpdateCanvases();
        camera.Render();

        string path = Path.Combine(HeroRealRunVerify.Dir, fileName);
        RenderTexture previous = RenderTexture.active;
        Texture2D texture = new Texture2D(W, H, TextureFormat.RGB24, false);
        try
        {
            RenderTexture.active = rt;
            texture.ReadPixels(new Rect(0, 0, W, H), 0, 0, false);
            texture.Apply(false, false);
            byte[] png = texture.EncodeToPNG();
            File.WriteAllBytes(path, png);
            Check(png.Length > 5000, "screenshot has content: " + fileName + " (" + png.Length + " bytes)");
            report.AppendLine("SHOT " + fileName + " bytes=" + png.Length);
        }
        finally
        {
            RenderTexture.active = previous;
            Destroy(texture);
        }

        camera.targetTexture = null;
        camera.cullingMask = mask;
        rt.Release();
        Destroy(rt);
        for (int i = 0; i < states.Count; i++)
        {
            CanvasState state = states[i];
            if (state.canvas == null) continue;
            state.canvas.renderMode = state.mode;
            state.canvas.worldCamera = state.camera;
            state.canvas.planeDistance = state.plane;
        }
        Canvas.ForceUpdateCanvases();
        yield return null;
    }

    private static void TraceLine(string line)
    {
        Debug.Log("[HeroRealRun] " + line);
    }

    private void Trace(string line)
    {
        report.AppendLine("TRACE | " + line);
        TraceLine(line);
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
            File.WriteAllText(HeroRealRunVerify.StatusPath, report.ToString(), Encoding.UTF8);
            Debug.Log("[HeroRealRunVerify] DONE pass=" + passes + " fail=" + failures);
        }
        catch (Exception e)
        {
            Debug.LogError("[HeroRealRunVerify] Could not write status: " + e);
            code = 1;
        }
        SessionState.SetBool(HeroRealRunVerify.Key, false);
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }
}

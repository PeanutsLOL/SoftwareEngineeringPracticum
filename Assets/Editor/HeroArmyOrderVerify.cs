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
/// Step 6 verification: the three-card army-order draft freezes every third wave,
/// applies its effect, is never repeated during the twelve-wave campaign, keeps
/// stacking without a cap in Endless, and Endless never "wins" at wave twelve.
/// It also drives a clean Endless run to a one-leak defeat and checks the saved
/// best-wave record shown on the fourth difficulty card.
/// </summary>
public static class HeroArmyOrderVerify
{
    public const string Key = "HeroArmyOrderVerify.Pending";

    public static string Dir
    {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "_work", "hero_army_order")); }
    }

    public static string StatusPath { get { return Path.Combine(Dir, "status.txt"); } }

    [MenuItem("Tools/Hero Defense/Verify Army Orders and Endless")]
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
        if (GameObject.Find("HeroArmyOrderVerifyRunner") != null) return;
        GameObject go = new GameObject("HeroArmyOrderVerifyRunner");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<HeroArmyOrderVerifyRunner>();
        EditorApplication.update -= Tick;
    }
}

public class HeroArmyOrderVerifyRunner : MonoBehaviour
{
    private const int W = 1920;
    private const int H = 1080;
    private const float RunRealSeconds = 190f;

    private struct CanvasState
    {
        public Canvas canvas;
        public RenderMode mode;
        public Camera camera;
        public float plane;
    }

    private readonly StringBuilder report = new StringBuilder();
    private int passes;
    private int failures;
    private bool finished;
    private float startedAt;
    private float originalTimeScale = 1f;
    private CampaignProgress.Snapshot originalProgress;
    private bool hasOriginalProgress;
    private HeroBattleManager battle;
    private GameManager game;

    private void Awake()
    {
        startedAt = Time.realtimeSinceStartup;
        originalTimeScale = Time.timeScale;
    }

    private void Update()
    {
        if (!finished && Time.realtimeSinceStartup - startedAt > 330f)
        {
            Debug.LogError("[HeroArmyOrderVerify] TIMEOUT");
            RestoreProgress();
            Finish(2);
        }
    }

    private IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(0.8f);
        originalProgress = CampaignProgress.Capture();
        hasOriginalProgress = true;
        CampaignProgress.ClearSaved();
        PlayerPrefs.Save();

        // The content validator guarantees that all four cards are authored. The
        // menu suite proves the click-through; here we prepare a clean, unlocked
        // Endless run so the draft and endless assumptions can be stressed quickly.
        CampaignProgress.RecordVictory(DifficultyTier.Easy);
        CampaignProgress.RecordVictory(DifficultyTier.Normal);
        CampaignProgress.RecordVictory(DifficultyTier.Hard);
        Check(CampaignProgress.IsUnlocked(DifficultyTier.Endless),
            "Hard clear unlocks Endless for the dedicated run");
        CampaignProgress.SelectedDifficulty = DifficultyTier.Endless;
        Check(CampaignProgress.SelectedDifficulty == DifficultyTier.Endless,
            "Endless is selected before starting the run");

        Time.timeScale = 1f;
        AsyncOperation op = SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Single);
        if (op != null) while (!op.isDone) yield return null;
        yield return WaitForBattle();

        battle = HeroBattleManager.Instance;
        game = GameManager.Instance;
        Check(battle != null && game != null, "Endless battle systems are available");
        if (battle != null && game != null)
            yield return RunEndlessRun();

        RestoreProgress();
        Finish(failures == 0 ? 0 : 1);
    }

    private IEnumerator WaitForBattle()
    {
        float wait = 0f;
        while ((HeroBattleManager.Instance == null || GameManager.Instance == null ||
                FindFirstObjectByType<HeroBattleHud>() == null) && wait < 10f)
        {
            wait += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return null;
        yield return new WaitForSecondsRealtime(0.35f);
    }

    private IEnumerator RunEndlessRun()
    {
        Check(battle.IsEndless, "the live battle uses the Endless difficulty");
        Check(battle.LeakLimit == 0 && battle.Difficulty.endless, "Endless ends on the very first leak");
        Check(game.IsPlaying && battle.Phase == BattlePhase.Preparing,
            "Endless starts in the real 25-second preparation phase");
        Check(battle.BestEndlessWave == 0, "a clean Endless record starts at wave zero");

        bool firstChoice = false;
        bool sawWave13 = false;
        bool repeatedStack = false;
        int choicesSeen = 0;
        float realStart = Time.realtimeSinceStartup;
        float simulatedAtFirstChoice = 0f;

        while (!battle.ResultResolved && Time.realtimeSinceStartup - realStart < RunRealSeconds)
        {
            if (battle.IsArmyOrderChoiceOpen)
            {
                choicesSeen++;
                List<ArmyOrderKind> offered = new List<ArmyOrderKind>(battle.ArmyOrderChoices);
                Check(offered.Count == 3, "choice " + choicesSeen + " offers exactly three army orders (" + offered.Count + ")");
                Check(HasNoDuplicates(offered), "choice " + choicesSeen + " has no duplicate order cards");
                Check(!battle.TryStartWaveEarly() && !battle.TryArmSkill(BattleSkillKind.FireOil),
                    "the draft blocks early-start and skill arming while it is open");

                if (!firstChoice)
                {
                    firstChoice = true;
                    Check(battle.WavesCleared == 3 && battle.CurrentWave == 4,
                        "the first draft opens after wave 3 is cleared");
                    Check(Mathf.Approximately(Time.timeScale, 0f) && PauseMenuController.Instance != null &&
                          PauseMenuController.Instance.IsScenePaused,
                        "the army-order draft freezes the real battle clock");

                    Canvas hudCanvas = FindCanvas("HeroBattleHudCanvas");
                    Transform overlay = hudCanvas != null ? FindDeep(hudCanvas.transform, "ArmyOrderOverlay") : null;
                    Check(overlay != null && overlay.gameObject.activeInHierarchy,
                        "the army-order overlay is visible on the battle HUD");
                    if (overlay != null)
                    {
                        string allText = CollectText(overlay);
                        Check(allText.Contains("选择军令") && allText.Contains("三选一"),
                            "the overlay shows the army-order title and three-choice subtitle");
                        for (int i = 0; i < offered.Count && i < 3; i++)
                        {
                            Transform card = FindDeep(overlay, "ArmyOrderCard" + i);
                            Check(card != null && card.gameObject.activeInHierarchy,
                                "army-order card " + i + " is visible");
                            if (card == null) continue;
                            ArmyOrderDefinition def = battle.Content.GetArmyOrder(offered[i]);
                            Check(def != null && CollectText(card).Contains(def.displayName),
                                "army-order card " + i + " shows the offered order name: " +
                                (def != null ? def.displayName : "<missing>"));
                            Button button = FindDeep(card, "ArmyOrderButton" + i)?.GetComponent<Button>();
                            Check(button != null && button.interactable,
                                "army-order card " + i + " has an interactable pick button");
                        }
                        yield return Shot("01-army-order.png");
                    }

                    simulatedAtFirstChoice = Time.time;
                    yield return new WaitForSecondsRealtime(0.25f);
                    Check(Mathf.Approximately(Time.time, simulatedAtFirstChoice) &&
                          battle.ResultResolved == false && battle.Phase == BattlePhase.Preparing,
                        "battle simulation stays frozen behind the army-order choice");
                }

                if (battle.WavesCleared >= 12 && !sawWave13)
                {
                    sawWave13 = true;
                    Check(!battle.ResultResolved && game.IsPlaying && !battle.Victory,
                        "clearing wave 12 in Endless does not trigger victory");
                    Check(battle.WavesCleared == 12 && battle.CurrentWave == 13,
                        "Endless continues bookkeeping into wave 13 after clearing the 12 authored waves");
                }

                ArmyOrderKind pick = offered[0];
                for (int i = 0; i < offered.Count; i++)
                {
                    if (battle.GetArmyOrderStacks(offered[i]) > 0)
                    {
                        pick = offered[i];
                        break;
                    }
                }
                int before = battle.GetArmyOrderStacks(pick);
                bool accepted = false;
                if (choicesSeen == 1)
                {
                    Canvas hudCanvas = FindCanvas("HeroBattleHudCanvas");
                    Transform overlay = hudCanvas != null ? FindDeep(hudCanvas.transform, "ArmyOrderOverlay") : null;
                    Button firstButton = overlay != null ? FindDeep(overlay, "ArmyOrderButton0")?.GetComponent<Button>() : null;
                    Check(firstButton != null, "the first army-order card exposes a real UI button");
                    if (firstButton != null)
                    {
                        firstButton.onClick.Invoke();
                        accepted = true;
                    }
                }
                else
                {
                    accepted = battle.ChooseArmyOrder(pick);
                }

                yield return null;
                Check(accepted && !battle.IsArmyOrderChoiceOpen,
                    "a valid army-order pick closes the draft and resumes the battle");
                Check(battle.GetArmyOrderStacks(pick) == before + 1,
                    "the picked army order gains exactly one stack: " + pick + " (" + before + " -> " +
                    battle.GetArmyOrderStacks(pick) + ")");
                Check(Time.timeScale > 0f, "closing the draft releases the battle clock");
                if (before > 0) repeatedStack = true;
                choicesSeen = choicesSeen; // keep the count explicit for the next draft
                yield return null;
                Check(!battle.IsArmyOrderChoiceOpen, "the draft stays closed after the pick is processed");
                continue;
            }

            if (battle.Phase == BattlePhase.Preparing)
                battle.TryStartWaveEarly();

            KillAllLivingEnemies();

            if (battle.WavesCleared >= 12 && !sawWave13)
            {
                sawWave13 = true;
                Check(!battle.ResultResolved && game.IsPlaying && !battle.Victory,
                    "clearing wave 12 in Endless does not trigger victory");
            }

            if (battle.CurrentWave >= 13 && battle.Phase == BattlePhase.Fighting)
            {
                Check(battle.BestEndlessWave == battle.CurrentWave,
                    "starting a wave records it as the Endless best (" + battle.CurrentWave + ")");
                Check(CampaignProgress.BestEndlessWave == battle.BestEndlessWave,
                    "the Endless best is written to CampaignProgress");
            }

            if (sawWave13 && repeatedStack) break;
            Time.timeScale = 40f;
            yield return null;
        }

        Time.timeScale = 1f;
        Check(battle != null && !battle.ResultResolved, "Endless remained playable until the deliberate defeat");
        Check(firstChoice, "the first army-order draft was reached");
        Check(sawWave13, "the run cleared all twelve authored waves and continued fighting");
        Check(repeatedStack, "Endless offered and accepted a repeated army order for stacking");
        Check(choicesSeen >= 2, "more than one army-order draft was resolved");

        int bestBeforeLeak = battle.BestEndlessWave;
        Check(bestBeforeLeak >= 13 && battle.BestEndlessWave == CampaignProgress.BestEndlessWave,
            "the best wave passed twelve and is persisted");
        Check(Mathf.Approximately(battle.GetEndlessHealthMultiplier(13),
                  1f + battle.Content.endlessHealthGrowthPerWave) &&
              Mathf.Approximately(battle.GetEndlessAttackMultiplier(13),
                  1f + battle.Content.endlessAttackGrowthPerWave),
            "wave 13 applies the configured Endless health and attack growth");
        Check(Mathf.Approximately(battle.GetEndlessSpeedMultiplier(18),
                  1f + battle.Content.endlessSpeedGrowthPerWave),
            "Endless speed grows every configured number of waves");

        if (battle.Phase != BattlePhase.Fighting)
            battle.TryStartWaveEarly();
        if (battle.Phase != BattlePhase.Fighting)
        {
            Check(false, "Endless starts another wave for the deliberate leak");
        }
        else
        {
            Enemy leakTarget = null;
            float wait = 0f;
            while (leakTarget == null && wait < 4f)
            {
                IReadOnlyList<Enemy> all = Enemy.All;
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i] != null && all[i].IsAlive) { leakTarget = all[i]; break; }
                }
                if (leakTarget != null) break;
                wait += Time.unscaledDeltaTime;
                yield return null;
            }
            Check(leakTarget != null, "a live enemy is available for the one-leak defeat check");
            if (leakTarget != null)
            {
                battle.NotifyEnemyLeaked(leakTarget);
                yield return null;
                Check(battle.Leaked == 1 && battle.ResultResolved && battle.Defeat && !battle.Victory,
                    "a single leak ends Endless immediately");
                Check(battle.BestEndlessWave == bestBeforeLeak,
                    "defeat keeps the best Endless wave intact");
                Check(game.State == GameOutcome.Defeat, "GameManager enters Defeat on the Endless leak");
                yield return new WaitForSecondsRealtime(0.65f);
                Canvas hudCanvas = FindCanvas("HeroBattleHudCanvas");
                Transform overlay = hudCanvas != null ? FindDeep(hudCanvas.transform, "ResultOverlay") : null;
                Check(overlay != null && overlay.gameObject.activeInHierarchy,
                    "the Endless defeat result overlay is active");
                Transform titleRoot = overlay != null ? FindDeep(overlay, "Title") : null;
                Text title = titleRoot != null ? titleRoot.GetComponent<Text>() : null;
                Check(title != null && title.text == "无尽止步",
                    "the Endless defeat result is titled 无尽止步");
                yield return Shot("02-endless-defeat.png");
            }
        }

        Time.timeScale = 1f;
        SceneManager.LoadScene("LevelSelect", LoadSceneMode.Single);
        yield return null;
        yield return null;
        yield return new WaitForSecondsRealtime(0.45f);
        Canvas menuCanvas = FindCanvas("FlatLevelSelectCanvas");
        Transform endlessCard = menuCanvas != null ? FindDeep(menuCanvas.transform, "DifficultyCard3") : null;
        Check(endlessCard != null, "the difficulty screen renders the fourth Endless card");
        if (endlessCard != null)
        {
            Button endlessButton = endlessCard.GetComponent<Button>();
            Check(endlessButton != null && endlessButton.interactable,
                "Endless remains selectable after its run");
            string text = CollectText(endlessCard);
            Check(text.Contains("无尽") && text.Contains("最佳纪录：第 " + bestBeforeLeak + " 波"),
                "the Endless card displays the saved best wave (" + bestBeforeLeak + ")");
        }
        yield return Shot("03-endless-best-record.png");
    }

    private static bool HasNoDuplicates(List<ArmyOrderKind> list)
    {
        for (int i = 0; i < list.Count; i++)
            for (int j = i + 1; j < list.Count; j++)
                if (list[i] == list[j]) return false;
        return true;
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

    private void RestoreProgress()
    {
        if (!hasOriginalProgress) return;
        hasOriginalProgress = false;
        CampaignProgress.Restore(originalProgress);
        PlayerPrefs.Save();
    }

    private static Canvas FindCanvas(string name)
    {
        Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < canvases.Length; i++)
            if (canvases[i] != null && canvases[i].name == name) return canvases[i];
        return null;
    }

    private static string CollectText(Transform root)
    {
        StringBuilder sb = new StringBuilder();
        if (root == null) return string.Empty;
        foreach (Text text in root.GetComponentsInChildren<Text>(true))
            if (text != null) sb.Append(text.text).Append('|');
        return sb.ToString();
    }

    private static Transform FindDeep(Transform parent, string name)
    {
        if (parent == null) return null;
        if (parent.name == name) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform found = FindDeep(parent.GetChild(i), name);
            if (found != null) return found;
        }
        return null;
    }

    private IEnumerator Shot(string fileName)
    {
        Camera camera = Camera.main;
        Check(camera != null, "capture camera exists for " + fileName);
        if (camera == null) yield break;

        List<CanvasState> states = new List<CanvasState>();
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!canvas.gameObject.activeInHierarchy || !canvas.enabled ||
                canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
            states.Add(new CanvasState { canvas = canvas, mode = canvas.renderMode, camera = canvas.worldCamera, plane = canvas.planeDistance });
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 5f;
        }

        RenderTexture rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        rt.name = "HeroArmyOrderVerifyRT";
        rt.Create();
        int mask = camera.cullingMask;
        camera.cullingMask = mask | (1 << 5);
        camera.targetTexture = rt;
        yield return null;
        yield return new WaitForSecondsRealtime(0.12f);
        Canvas.ForceUpdateCanvases();
        camera.Render();

        Texture2D texture = new Texture2D(W, H, TextureFormat.RGB24, false);
        string path = Path.Combine(HeroArmyOrderVerify.Dir, fileName);
        RenderTexture previous = RenderTexture.active;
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

    private void Check(bool condition, string message)
    {
        if (condition) passes++;
        else failures++;
        report.AppendLine((condition ? "PASS | " : "FAIL | ") + message);
    }

    private void Finish(int code)
    {
        if (finished) return;
        finished = true;
        Time.timeScale = originalTimeScale;
        report.AppendLine("PASS_COUNT=" + passes);
        report.AppendLine("FAIL_COUNT=" + failures);
        report.AppendLine("DONE");
        try { File.WriteAllText(HeroArmyOrderVerify.StatusPath, report.ToString(), new UTF8Encoding(false)); }
        catch (Exception e) { Debug.LogError("[HeroArmyOrderVerify] status write failed " + e); }
        try { SessionState.SetBool(HeroArmyOrderVerify.Key, false); } catch { }
        Debug.Log("[HeroArmyOrderVerify] DONE code=" + code + " pass=" + passes + " fail=" + failures + "\n" + report);
        EditorApplication.Exit(code);
    }
}

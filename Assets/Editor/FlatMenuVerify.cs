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
/// Play-mode check for the step-2 menu flow. Runs in batch mode and captures the new
/// main menu, settings, hero codex and difficulty cards for visual review.
/// </summary>
public static class FlatMenuVerify
{
    public const string Key = "FlatMenuVerify.Pending";

    public static string Dir
    {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "_work", "hero_ui")); }
    }

    public static string StatusPath { get { return Path.Combine(Dir, "status.txt"); } }

    [MenuItem("Tools/Hero Defense/Verify Menus")]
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
        if (!SessionState.GetBool(Key, false)) { EditorApplication.update -= Tick; return; }
        if (!EditorApplication.isPlaying) return;
        if (GameObject.Find("FlatMenuVerifyRunner") != null) return;
        GameObject go = new GameObject("FlatMenuVerifyRunner");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<FlatMenuVerifyRunner>();
        EditorApplication.update -= Tick;
    }
}

public class FlatMenuVerifyRunner : MonoBehaviour
{
    private const int W = 1920;
    private const int H = 1080;
    private readonly StringBuilder report = new StringBuilder();
    private int failures;
    private bool finished;
    private float startedAt;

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
        if (!finished && Time.realtimeSinceStartup - startedAt > 150f)
        {
            report.AppendLine("FAIL watchdog | menu verification timed out");
            Finish(2);
        }
    }

    private IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(1.2f);
        CampaignProgress.Snapshot original = CampaignProgress.Capture();
        CampaignProgress.ClearSaved();
        yield return VerifyMenus();
        CampaignProgress.Restore(original);
        PlayerPrefs.Save();
        Finish(failures == 0 ? 0 : 1);
    }

    private IEnumerator VerifyMenus()
    {
        Check(SceneManager.GetActiveScene().name == "MainMenu", "main menu is the active scene");
        Canvas menuCanvas = FindCanvas("FlatMainMenuCanvas");
        Check(menuCanvas != null, "main menu runtime canvas exists");
        if (menuCanvas == null) yield break;
        CanvasGroup group = menuCanvas.GetComponent<CanvasGroup>();
        yield return new WaitForSecondsRealtime(0.5f);
        Check(group == null || group.alpha > 0.99f, "menu fade reaches full alpha");

        Transform start = FindDeep(menuCanvas.transform, "StartButton");
        Transform settings = FindDeep(menuCanvas.transform, "SettingsButton");
        Transform codex = FindDeep(menuCanvas.transform, "CodexButton");
        Check(start != null && HasInteractableButton(start), "StartButton is present and interactable");
        Check(settings != null && HasInteractableButton(settings), "SettingsButton is present and interactable");
        Check(codex != null && HasInteractableButton(codex), "CodexButton is present and interactable");
        Check(start != null && CollectText(start).Contains("开始游戏"), "primary button says 开始游戏");
        Check(FindDeep(menuCanvas.transform, "ShopButton") == null, "no ShopButton exists");
        Check(FindDeep(menuCanvas.transform, "Subtitle") == null, "main menu tagline is removed");
        yield return Shot("01-main-menu.png");

        if (settings != null)
        {
            settings.GetComponent<Button>().onClick.Invoke();
            yield return null;
            Check(FindDeep(menuCanvas.transform, "VolumeSlider") != null, "settings modal opens with volume slider");
            Check(FindDeep(menuCanvas.transform, "SensitivitySlider") != null, "settings modal has sensitivity slider");
            yield return Shot("02-settings.png");
            Transform close = FindDeep(menuCanvas.transform, "CloseButton");
            if (close != null) close.GetComponent<Button>().onClick.Invoke();
            yield return null;
            Transform closed = FindDeep(menuCanvas.transform, "CloseButton");
            Check(closed == null || !closed.gameObject.activeInHierarchy, "settings modal closes");
        }

        if (codex != null)
        {
            codex.GetComponent<Button>().onClick.Invoke();
            yield return null;
            int cards = 0;
            for (int i = 0; i < 6; i++)
                if (FindDeep(menuCanvas.transform, "HeroCard" + i) != null) cards++;
            Check(cards == 6, "codex renders six hero cards, got " + cards);
            Check(FindDeep(menuCanvas.transform, "ModalSubtitle") == null, "codex intro line is removed");
            Check(FindDeep(menuCanvas.transform, "HeroesTab") != null &&
                  FindDeep(menuCanvas.transform, "EnemiesTab") != null &&
                  FindDeep(menuCanvas.transform, "OrdersTab") != null &&
                  FindDeep(menuCanvas.transform, "SkillsTab") != null &&
                  FindDeep(menuCanvas.transform, "RulesTab") != null,
                "codex has five tabs: heroes, enemies, orders, skills, rules");
            string shieldCard = CollectText(FindDeep(menuCanvas.transform, "HeroCard0"));
            Check(shieldCard.Contains("生命 560→840") && shieldCard.Contains("攻击 26→40") &&
                  shieldCard.Contains("物理输出") && shieldCard.Contains("冷却 8s") &&
                  shieldCard.Contains("承受伤害减少 20% → 30%"),
                "hero card shows costs, damage school, base-to-upgraded stats and special text");
            yield return Shot("03-codex-heroes.png");

            Transform enemies = FindDeep(menuCanvas.transform, "EnemiesTab");
            Check(enemies != null, "enemies tab exists");
            if (enemies != null) enemies.GetComponent<Button>().onClick.Invoke();
            yield return null;
            int enemyCards = 0;
            for (int i = 0; i < 6; i++)
                if (FindDeep(menuCanvas.transform, "EnemyCard" + i) != null) enemyCards++;
            Check(enemyCards == 6, "enemy codex renders six enemy cards, got " + enemyCards);
            Check(CollectText(FindDeep(menuCanvas.transform, "EnemyCard0")).Contains("哥布林步兵") &&
                  CollectText(FindDeep(menuCanvas.transform, "EnemyCard2")).Contains("堕落骑士侍从") &&
                  CollectText(FindDeep(menuCanvas.transform, "EnemyCard2")).Contains("物抗 45%") &&
                  CollectText(FindDeep(menuCanvas.transform, "EnemyCard3")).Contains("远程") &&
                  CollectText(FindDeep(menuCanvas.transform, "EnemyCard4")).Contains("每 2.6 秒治疗") &&
                  CollectText(FindDeep(menuCanvas.transform, "EnemyCard5")).Contains("4 只哥布林步兵"),
                "enemy codex names all six units and includes their special rules and numbers");
            yield return Shot("03b-codex-enemies.png");

            Transform orders = FindDeep(menuCanvas.transform, "OrdersTab");
            Check(orders != null, "orders tab exists");
            if (orders != null) orders.GetComponent<Button>().onClick.Invoke();
            yield return null;
            int orderCards = 0;
            for (int i = 0; i < 15; i++)
                if (FindDeep(menuCanvas.transform, "OrderCard" + i) != null) orderCards++;
            Check(orderCards == 15, "army-order codex renders all fifteen orders, got " + orderCards);
            Check(CollectText(FindDeep(menuCanvas.transform, "OrderCard14")).Contains("补给令") &&
                  CollectText(FindDeep(menuCanvas.transform, "OrderCard14")).Contains("+25"),
                "army-order codex includes the final order and its stacking value");
            yield return Shot("03c-codex-orders.png");

            Transform skills = FindDeep(menuCanvas.transform, "SkillsTab");
            Check(skills != null, "skills tab exists");
            if (skills != null) skills.GetComponent<Button>().onClick.Invoke();
            yield return null;
            Check(FindDeep(menuCanvas.transform, "FireOilCard") != null &&
                  FindDeep(menuCanvas.transform, "RockfallCard") != null,
                "skills codex renders both manual skills");
            string allSkills = CollectText(menuCanvas.transform);
            Check(allSkills.Contains("火油") && allSkills.Contains("落石") &&
                  allSkills.Contains("3.5 秒") && allSkills.Contains("130 点物理伤害") &&
                  allSkills.Contains("眩晕 1.8 秒") && allSkills.Contains("右键 / Esc"),
                "skills codex includes damage, duration, stun, cost, limits and cancel controls");
            yield return Shot("03d-codex-skills.png");

            Transform rules = FindDeep(menuCanvas.transform, "RulesTab");
            Check(rules != null, "rules tab exists");
            if (rules != null) rules.GetComponent<Button>().onClick.Invoke();
            yield return null;
            Check(FindDeep(menuCanvas.transform, "RulesCard") != null, "rules tab renders its card");
            int ruleCards = 0;
            for (int i = 0; i < 12; i++)
                if (FindDeep(menuCanvas.transform, "RuleCard" + i) != null) ruleCards++;
            Check(ruleCards == 12, "rules tab renders all twelve rule cards, got " + ruleCards);
            string allRules = CollectText(FindDeep(menuCanvas.transform, "RulesCard"));
            Check(allRules.Contains("无尽") && allRules.Contains("每 3 波") &&
                  allRules.Contains("常规三档不重复") &&
                  allRules.Contains("最多同时上阵 4 位英雄") &&
                  allRules.Contains("开局 ¥280") && allRules.Contains("每秒回复 2% 最大生命") &&
                  allRules.Contains("自动解除，并恢复自动索敌") &&
                  allRules.Contains("法师造成法术伤害") && allRules.Contains("右键拖动旋转"),
                "rules codex covers economy, difficulty, endless, army orders, counter rules, targeting and camera");
            yield return Shot("04-codex-rules.png");
            Transform close = FindDeep(menuCanvas.transform, "CloseButton");
            if (close != null) close.GetComponent<Button>().onClick.Invoke();
            yield return null;
        }

        // Start enters the difficulty scene. Fresh progress: only Easy is available.
        start = FindDeep(menuCanvas.transform, "StartButton");
        start.GetComponent<Button>().onClick.Invoke();
        yield return WaitForScene("LevelSelect", 5f);
        yield return new WaitForSecondsRealtime(0.5f);
        Check(SceneManager.GetActiveScene().name == "LevelSelect", "StartButton opens LevelSelect");
        Canvas levelCanvas = FindCanvas("FlatLevelSelectCanvas");
        Check(levelCanvas != null, "difficulty runtime canvas exists");
        if (levelCanvas == null) yield break;
        Check(FindDeep(levelCanvas.transform, "StartButton") == null, "old separate StartBattle button is gone");
        Check(FindDeep(levelCanvas.transform, "Subtitle") == null, "difficulty intro line is removed");
        Check(FindDeep(levelCanvas.transform, "Hint") == null, "difficulty footer hint is removed");
        string[] expectedNames = { "简单", "正常", "困难", "无尽" };
        for (int i = 0; i < 4; i++)
        {
            Transform card = FindDeep(levelCanvas.transform, "DifficultyCard" + i);
            Check(card != null, "difficulty card " + i + " exists");
            if (card != null)
            {
                Check(CollectText(card).Contains(expectedNames[i]), "difficulty card " + i + " is named " + expectedNames[i]);
                Check(FindDeep(card, "Subtitle") == null && FindDeep(card, "Description") == null &&
                      FindDeep(card, "Stats") == null, "difficulty card " + i + " has only compact info");
            }
        }
        Button easy = CardButton(levelCanvas, 0);
        Button normal = CardButton(levelCanvas, 1);
        Button hard = CardButton(levelCanvas, 2);
        Check(easy != null && easy.interactable, "fresh save: Easy is unlocked and clickable");
        Button endless = CardButton(levelCanvas, 3);
        Check(normal != null && !normal.interactable, "fresh save: Normal is locked");
        Check(hard != null && !hard.interactable, "fresh save: Hard is locked");
        Check(endless != null && !endless.interactable, "fresh save: Endless is locked");
        Check(levelCanvas != null && CollectText(levelCanvas.transform).Contains("通关简单后解锁") &&
              CollectText(levelCanvas.transform).Contains("通关正常后解锁") &&
              CollectText(levelCanvas.transform).Contains("通关困难后解锁"),
            "locked cards explain the unlock requirement");
        yield return Shot("05-level-select-fresh.png");

        if (easy != null) easy.onClick.Invoke();
        yield return WaitForScene("SampleScene", 5f);
        Check(SceneManager.GetActiveScene().name == "SampleScene", "clicking Easy enters SampleScene directly");
        Check(CampaignProgress.SelectedDifficulty == DifficultyTier.Easy, "Easy selection is saved for the battle");

        // Simulate one real Easy clear, then confirm Normal unlocks and can start directly.
        SceneManager.LoadScene("LevelSelect");
        yield return WaitForScene("LevelSelect", 5f);
        yield return new WaitForSecondsRealtime(0.4f);
        CampaignProgress.RecordVictory(DifficultyTier.Easy);
        Check(CampaignProgress.IsUnlocked(DifficultyTier.Normal) && !CampaignProgress.IsUnlocked(DifficultyTier.Hard),
            "an Easy clear unlocks Normal but not Hard");
        SceneManager.LoadScene("LevelSelect");
        yield return WaitForScene("LevelSelect", 5f);
        yield return new WaitForSecondsRealtime(0.5f);
        levelCanvas = FindCanvas("FlatLevelSelectCanvas");
        normal = CardButton(levelCanvas, 1);
        hard = CardButton(levelCanvas, 2);
        Check(normal != null && normal.interactable, "after an Easy clear, Normal is clickable");
        Check(hard != null && !hard.interactable, "after an Easy clear, Hard stays locked");
        Check(CardButton(levelCanvas, 3) != null && !CardButton(levelCanvas, 3).interactable,
            "after an Easy clear, Endless stays locked");
        yield return Shot("06-level-select-normal-unlocked.png");

        if (normal != null) normal.onClick.Invoke();
        yield return WaitForScene("SampleScene", 5f);
        Check(SceneManager.GetActiveScene().name == "SampleScene", "clicking Normal enters SampleScene directly");
        Check(CampaignProgress.SelectedDifficulty == DifficultyTier.Normal, "Normal selection is saved for the battle");

        SceneManager.LoadScene("LevelSelect");
        yield return WaitForScene("LevelSelect", 5f);
        yield return new WaitForSecondsRealtime(0.4f);
        CampaignProgress.RecordVictory(DifficultyTier.Normal);
        Check(CampaignProgress.IsUnlocked(DifficultyTier.Hard), "a Normal clear unlocks Hard");
        SceneManager.LoadScene("LevelSelect");
        yield return WaitForScene("LevelSelect", 5f);
        yield return new WaitForSecondsRealtime(0.5f);
        levelCanvas = FindCanvas("FlatLevelSelectCanvas");
        hard = CardButton(levelCanvas, 2);
        Check(hard != null && hard.interactable, "after a Normal clear, Hard is clickable");
        Check(CardButton(levelCanvas, 3) != null && !CardButton(levelCanvas, 3).interactable,
            "after a Normal clear, Endless stays locked");
        yield return Shot("07-level-select-hard-unlocked.png");

        if (hard != null) hard.onClick.Invoke();
        yield return WaitForScene("SampleScene", 5f);
        Check(SceneManager.GetActiveScene().name == "SampleScene", "clicking Hard enters SampleScene directly");
        Check(CampaignProgress.SelectedDifficulty == DifficultyTier.Hard, "Hard selection is saved for the battle");

        // Hard is the gateway to the endless tier. Record its clear, return to the
        // difficulty screen, and start the unlocked fourth card by clicking it.
        CampaignProgress.RecordVictory(DifficultyTier.Hard);
        Check(CampaignProgress.IsUnlocked(DifficultyTier.Endless), "a Hard clear unlocks Endless");
        SceneManager.LoadScene("LevelSelect");
        yield return WaitForScene("LevelSelect", 5f);
        yield return new WaitForSecondsRealtime(0.5f);
        levelCanvas = FindCanvas("FlatLevelSelectCanvas");
        endless = CardButton(levelCanvas, 3);
        Check(endless != null && endless.interactable, "after a Hard clear, Endless is clickable");
        Check(CollectText(levelCanvas.transform).Contains("尚未留下纪录"),
            "an untouched Endless card shows the empty best-wave record");
        yield return Shot("08-level-select-endless-unlocked.png");

        if (endless != null) endless.onClick.Invoke();
        yield return WaitForScene("SampleScene", 5f);
        Check(SceneManager.GetActiveScene().name == "SampleScene", "clicking Endless enters SampleScene directly");
        Check(CampaignProgress.SelectedDifficulty == DifficultyTier.Endless, "Endless selection is saved for the battle");
    }

    private Button CardButton(Canvas canvas, int index)
    {
        if (canvas == null) return null;
        Transform card = FindDeep(canvas.transform, "DifficultyCard" + index);
        return card != null ? card.GetComponent<Button>() : null;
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
        rt.name = "FlatMenuVerifyRT";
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

        string path = Path.Combine(FlatMenuVerify.Dir, fileName);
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

    private Canvas FindCanvas(string name)
    {
        Canvas[] canvases = FindObjectsOfType<Canvas>(true);
        for (int i = 0; i < canvases.Length; i++)
            if (canvases[i] != null && canvases[i].name == name) return canvases[i];
        return null;
    }

    private static Transform FindDeep(Transform parent, string name)
    {
        if (parent.name == name) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform found = FindDeep(parent.GetChild(i), name);
            if (found != null) return found;
        }
        return null;
    }

    private static bool HasInteractableButton(Transform target)
    {
        Button button = target != null ? target.GetComponent<Button>() : null;
        return button != null && button.interactable;
    }

    private static string CollectText(Transform root)
    {
        StringBuilder sb = new StringBuilder();
        Text[] texts = root.GetComponentsInChildren<Text>(true);
        for (int i = 0; i < texts.Length; i++)
        {
            if (texts[i] != null && !string.IsNullOrEmpty(texts[i].text))
                sb.Append(texts[i].text).Append(' ');
        }
        return sb.ToString();
    }

    private void Check(bool condition, string message)
    {
        if (condition)
        {
            report.AppendLine("PASS | " + message);
        }
        else
        {
            failures++;
            report.AppendLine("FAIL | " + message);
        }
    }

    private void Finish(int code)
    {
        if (finished) return;
        finished = true;
        try { File.WriteAllText(FlatMenuVerify.StatusPath, report.ToString(), new UTF8Encoding(false)); }
        catch (Exception e) { Debug.LogError("[FlatMenuVerify] status write failed " + e); }
        try { SessionState.SetBool(FlatMenuVerify.Key, false); } catch { }
        Debug.Log("[FlatMenuVerify] DONE code=" + code + "\n" + report);
        EditorApplication.Exit(code);
    }
}

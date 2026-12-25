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
/// Play-mode checks for the hand-feel pass: tile hover, two-step placement confirmation,
/// the compact pause state and full camera control while the battlefield is frozen.
/// </summary>
public static class HeroInteractionVerify
{
    public const string Key = "HeroInteractionVerify.Pending";
    private const string SelKey = "HeroInteractionVerify.Original.Selected";
    private const string ClearKey = "HeroInteractionVerify.Original.Cleared";

    public static string Dir
    {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "_work", "ui_fix")); }
    }

    public static string StatusPath { get { return Path.Combine(Dir, "status.txt"); } }

    [MenuItem("Tools/Hero Defense/Verify UI Interactions")]
    public static void Run()
    {
        Directory.CreateDirectory(Dir);
        try { if (File.Exists(StatusPath)) File.Delete(StatusPath); } catch { }

        CampaignProgress.Snapshot snapshot = CampaignProgress.Capture();
        SessionState.SetInt(SelKey, snapshot.selected);
        SessionState.SetInt(ClearKey, snapshot.clearedLevels);
        CampaignProgress.ClearSaved();
        CampaignProgress.SelectedDifficulty = DifficultyTier.Easy;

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
        if (GameObject.Find("HeroInteractionVerifyRunner") != null) return;
        GameObject go = new GameObject("HeroInteractionVerifyRunner");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<HeroInteractionVerifyRunner>();
        EditorApplication.update -= Tick;
    }
}

public class HeroInteractionVerifyRunner : MonoBehaviour
{
    private const int W = 1920;
    private const int H = 1080;
    private readonly StringBuilder report = new StringBuilder();
    private CampaignProgress.Snapshot originalSnapshot;
    private int failures;
    private bool finished;
    private bool restored;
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
        originalSnapshot = new CampaignProgress.Snapshot
        {
            selected = SessionState.GetInt("HeroInteractionVerify.Original.Selected", 0),
            clearedLevels = SessionState.GetInt("HeroInteractionVerify.Original.Cleared", 0)
        };
    }

    private void Update()
    {
        if (!finished && Time.realtimeSinceStartup - startedAt > 150f)
        {
            report.AppendLine("FAIL watchdog | interaction verification timed out");
            Finish(2);
        }
    }

    private IEnumerator Start()
    {
        yield return WaitForBattle(25f);
        HeroBattleManager battle = HeroBattleManager.Instance;
        GameManager gameManager = GameManager.Instance;
        HeroBattleHud hud = FindFirstObjectByType<HeroBattleHud>();
        PauseMenuController pauseMenu = PauseMenuController.Instance;
        ViewController view = FindFirstObjectByType<ViewController>();
        Camera camera = Camera.main;
        Check(battle != null && gameManager != null && hud != null && pauseMenu != null &&
              view != null && camera != null, "battle runtime context is available");
        if (battle == null || gameManager == null || hud == null || pauseMenu == null ||
            view == null || camera == null)
        {
            Finish(2);
            yield break;
        }
        yield return new WaitForSecondsRealtime(0.45f);

        // -----------------------------------------------------------------
        // Top toolbar and the absence of the old pause/settings controls.
        // -----------------------------------------------------------------
        Transform root = hud.transform;
        Button pauseButton = ButtonIn(root, "PauseButton");
        Button settingsButton = ButtonIn(root, "SettingsButton");
        Button restartButton = ButtonIn(root, "RestartButton");
        Button menuButton = ButtonIn(root, "MenuButton");
        Check(pauseButton != null && pauseButton.interactable, "top toolbar has PauseButton");
        Check(settingsButton != null && settingsButton.interactable, "top toolbar has SettingsButton");
        Check(restartButton != null && restartButton.interactable, "top toolbar has RestartButton");
        Check(menuButton != null && menuButton.interactable, "top toolbar has MenuButton");
        Check(TextIn(pauseButton.transform).Contains("暂停"), "PauseButton starts with the pause label");
        Check(((RectTransform)pauseButton.transform).anchorMin.x > 0.99f &&
              ((RectTransform)restartButton.transform).anchorMin.x > 0.99f &&
              ((RectTransform)menuButton.transform).anchorMin.x > 0.99f,
            "pause, restart and menu controls are docked at the top-right");
        Check(((RectTransform)FindDeep(root, "MoneyPill")).anchorMin.x < 0.01f,
            "army funds move to the top-left to make room for the right-side controls");
        Check(FindDeep(root, "PauseOverlay") == null, "the old full-screen pause overlay is gone");
        yield return Shot("01-top-toolbar.png");

        // -----------------------------------------------------------------
        // Hover feedback. The manager's own Update samples the real mouse,
        // so pause its component for the assertions to keep the sampled tile.
        // -----------------------------------------------------------------
        battle.ClearSelection();
        yield return null;
        battle.enabled = false;
        Vector2 point;
        MapCube grass = FindHoverableCube(battle, camera, MapCubeSlot.Grass, out point);
        Check(grass != null, "a free grass tile can be raycast for hover feedback");
            if (grass != null)
            {
                Check(battle.HoveredCube == grass && battle.HoveredState == MapCubeHighlightState.Browse,
                "hovering a tile without an armed hero uses the browse highlight");
            Check(grass.HoverState == MapCubeHighlightState.Browse && grass.IsHighlighted,
                "the hover state is also exposed on the MapCube for rendering");
            yield return Shot("02-hover-browse.png");

            battle.RefreshHoverForScreenPoint(point, true);
            Check(battle.HoveredCube == null && !grass.IsHighlighted,
                "hovering the interface clears the tile highlight");
        }

        battle.ClearSelection();
        battle.OnHeroCardClicked(HeroKind.ShieldGuard);
        MapCube stone = FindHoverableCube(battle, camera, MapCubeSlot.StoneRoad, out point);
        Check(stone != null, "a free stone-road tile can be raycast while ShieldGuard is armed");
            if (stone != null)
            {
                Check(battle.HoveredState == MapCubeHighlightState.Valid && stone.HoverState == MapCubeHighlightState.Valid,
                "an allowed tile is marked as a valid placement");
            yield return Shot("03-hover-valid.png");
        }

        battle.OnHeroCardClicked(HeroKind.Archer);
        MapCube archerStone = FindHoverableCube(battle, camera, MapCubeSlot.StoneRoad, out point);
        Check(archerStone != null && battle.HoveredCube == archerStone,
            "a stone-road tile can be sampled with Archer armed");
        if (archerStone != null)
        {
            Check(battle.HoveredState == MapCubeHighlightState.Invalid &&
                  archerStone.HoverState == MapCubeHighlightState.Invalid,
                "an unlawful tile is marked as invalid while Archer is armed");
            yield return Shot("04-hover-invalid.png");
        }
        battle.ClearSelection();
        battle.enabled = true;
        yield return null;

        // -----------------------------------------------------------------
        // Two-step placement: click a tile, then confirm or cancel.
        // -----------------------------------------------------------------
        int moneyBefore = battle.Money;
        battle.ClearSelection();
        yield return null;
        battle.OnHeroCardClicked(HeroKind.ShieldGuard);
        yield return null;
        MapCube stoneA = FindClosestFreeCube(camera, MapCubeSlot.StoneRoad, new Vector2(960f, 500f));
        MapCube stoneB = FindSecondClosestFreeCube(camera, MapCubeSlot.StoneRoad, stoneA, new Vector2(960f, 500f));
        Check(stoneA != null && stoneB != null, "two free stone-road tiles are available for the confirmation flow");
        if (stoneA == null || stoneB == null)
        {
            Finish(2);
            yield break;
        }

        Check(battle.BeginPlacement(stoneA), "clicking a valid tile opens the pending-placement state");
        Check(battle.PendingCube == stoneA && stoneA.IsPendingPlacement, "the pending tile is highlighted and recorded");
        Check(battle.Money == moneyBefore && battle.GetUnit(HeroKind.ShieldGuard) == null,
            "selecting a tile does not charge money or spawn the hero yet");
        yield return null;
        Button confirm = ButtonIn(root, "ConfirmPlacementButton");
        Button cancel = ButtonIn(root, "CancelPlacementButton");
        Check(confirm != null && confirm.gameObject.activeInHierarchy && confirm.interactable,
            "the tick confirmation button appears");
        Check(cancel != null && cancel.gameObject.activeInHierarchy && cancel.interactable,
            "the cross cancel button appears");
        yield return Shot("05-confirm-placement.png");

        cancel.onClick.Invoke();
        yield return null;
        Check(!battle.HasPendingPlacement && battle.PendingCube == null && !stoneA.IsPendingPlacement,
            "the cross button cancels the candidate tile");
        Check(!battle.ArmedKind.HasValue ? false : battle.ArmedKind.Value == HeroKind.ShieldGuard,
            "cancelling keeps the hero armed for another tile");
        Check(battle.Money == moneyBefore && battle.GetUnit(HeroKind.ShieldGuard) == null,
            "cancelling charges nothing and does not deploy");
        Check(confirm != null && !confirm.gameObject.activeInHierarchy,
            "the confirmation buttons hide after cancelling");

        Check(battle.BeginPlacement(stoneA), "the same hero can select a tile again after cancelling");
        Check(stoneA.IsPendingPlacement, "the first candidate is highlighted again");
        Check(battle.BeginPlacement(stoneB), "clicking another valid tile changes the candidate");
        Check(!stoneA.IsPendingPlacement && stoneB.IsPendingPlacement && battle.PendingCube == stoneB,
            "the previous candidate is cleared when a new tile is chosen");
        Check(battle.Money == moneyBefore, "changing the candidate still charges nothing");
        yield return null;
        Check(confirm != null && confirm.gameObject.activeInHierarchy, "the confirm button follows the new tile");
        confirm.onClick.Invoke();
        yield return null;
        HeroUnit deployed = battle.GetUnit(HeroKind.ShieldGuard);
        Check(deployed != null && deployed.Host == stoneB,
            "the tick button deploys the hero on the pending tile");
        Check(battle.Money == moneyBefore - 120, "confirming charges the hero cost once");
        Check(!battle.ArmedKind.HasValue && !stoneB.IsPendingPlacement && battle.PendingCube == null,
            "confirming clears the pending state and returns to normal selection");
        Check(confirm != null && !confirm.gameObject.activeInHierarchy,
            "the confirmation buttons hide after confirming");

        // -----------------------------------------------------------------
        // Pause keeps the battlefield as-is and frees the camera completely.
        // -----------------------------------------------------------------
        Vector3 savedPosition = camera.transform.position;
        Quaternion savedRotation = camera.transform.rotation;
        pauseButton.onClick.Invoke();
        yield return null;
        Check(pauseMenu.IsScenePaused && Mathf.Approximately(Time.timeScale, 0f), "PauseButton freezes time");
        Check(FindDeep(root, "PauseOverlay") == null, "pausing does not bring back a full-screen menu");
        Check(TextIn(pauseButton.transform).Contains("继续"), "the pause button itself turns into Continue");
        Check(TextIn(FindDeep(root, "WaveText")).Contains("已暂停"), "the slim top bar shows the paused state");
        float frozenRemaining = battle.PhaseTimeRemaining;
        float waitStart = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - waitStart < 0.25f) yield return null;
        Check(Mathf.Abs(battle.PhaseTimeRemaining - frozenRemaining) < 0.03f,
            "the wave timer stays frozen while paused");
        yield return Shot("06-paused-toolbar.png");

        Vector3 origin = new Vector3(0f, 25f, 0f);
        Quaternion baseRotation = Quaternion.Euler(10f, 0f, 0f);
        ResetCamera(camera, view, origin, baseRotation);
        view.ApplyInput(Vector2.up, 0f, 0f, false, Vector2.zero, false, 0.1f);
        Vector3 normalMove = camera.transform.position - origin;
        Check(normalMove.magnitude > 0.5f, "WASD moves the camera while paused");

        ResetCamera(camera, view, origin, baseRotation);
        view.ApplyInput(Vector2.up, 0f, 0f, false, Vector2.zero, true, 0.1f);
        Vector3 fastMove = camera.transform.position - origin;
        Check(fastMove.magnitude > normalMove.magnitude * 1.6f, "Shift speeds up movement while paused");

        ResetCamera(camera, view, origin, baseRotation);
        view.ApplyInput(Vector2.zero, 1f, 0f, false, Vector2.zero, false, 0.1f);
        Check(camera.transform.position.y > origin.y + 0.5f, "Space raises the view while paused");

        ResetCamera(camera, view, origin, baseRotation);
        view.ApplyInput(Vector2.zero, -1f, 0f, false, Vector2.zero, false, 0.1f);
        Check(camera.transform.position.y < origin.y - 0.5f, "Ctrl lowers the view while paused");

        ResetCamera(camera, view, origin, baseRotation);
        view.ApplyInput(Vector2.zero, 0f, 1f, false, Vector2.zero, false, 0f);
        float zoomDelta = (camera.transform.position - origin).magnitude;
        Check(zoomDelta > 1f, "the mouse wheel zooms while paused");
        Check(zoomDelta < view.zoomStep * 1.3f, "the mouse-wheel zoom uses the configured step");

        ResetCamera(camera, view, origin, baseRotation);
        float beforeYaw = camera.transform.eulerAngles.y;
        view.ApplyInput(new Vector2(1f, 1f), 1f, 1f, true, new Vector2(40f, -15f), true, 0.1f);
        Vector3 combinedMove = camera.transform.position - origin;
        float yawAfter = camera.transform.eulerAngles.y;
        Check(Mathf.Abs(Mathf.DeltaAngle(beforeYaw, yawAfter)) > 0.5f,
            "holding right mouse and dragging rotates the view while paused");
        Check(new Vector3(combinedMove.x, 0f, combinedMove.z).magnitude > 0.5f,
            "WASD still moves the camera during a right-mouse rotation");
        // The simultaneous wheel zoom can cancel some of the rise, so this checks
        // that the rise still contributes net upward motion rather than a fixed amount.
        Check(combinedMove.y > 0.05f, "Space still raises the camera during a right-mouse rotation");
        Check(Mathf.Abs(Time.timeScale) < 0.0001f, "the game remains frozen during every camera test");

        camera.transform.SetPositionAndRotation(savedPosition, savedRotation);
        view.SnapAnglesToTransform();
        pauseButton.onClick.Invoke();
        yield return null;
        Check(!pauseMenu.IsScenePaused && Mathf.Approximately(Time.timeScale, 1f), "clicking Continue resumes time");
        Check(TextIn(pauseButton.transform).Contains("暂停"), "the toolbar label returns to Pause");
        float beforeResumeRemaining = battle.PhaseTimeRemaining;
        yield return new WaitForSecondsRealtime(0.3f);
        Check(battle.PhaseTimeRemaining < beforeResumeRemaining - 0.1f, "the wave timer advances again after resuming");

        // -----------------------------------------------------------------
        // Top-toolbar Restart resets the run; Menu leaves from a paused run
        // and must clear both the frozen clock and the pause state.
        // -----------------------------------------------------------------
        int oldBattleId = battle.GetInstanceID();
        restartButton.onClick.Invoke();
        yield return WaitForFreshBattle(oldBattleId, 15f);
        battle = HeroBattleManager.Instance;
        gameManager = GameManager.Instance;
        Check(battle != null && gameManager != null && battle.GetInstanceID() != oldBattleId,
            "RestartButton loads a fresh battle");
        if (battle == null || gameManager == null)
        {
            Finish(2);
            yield break;
        }
        yield return new WaitForSecondsRealtime(0.45f);
        Check(battle.Money == 350 && battle.Leaked == 0 && battle.WavesCleared == 0,
            "the restarted battle starts with clean resources and wave state (money=" + battle.Money +
            ", leaked=" + battle.Leaked + ", wave=" + battle.CurrentWave +
            ", cleared=" + battle.WavesCleared + ")");
        Check(Mathf.Approximately(Time.timeScale, 1f) && !pauseMenu.IsScenePaused,
            "restarting never inherits a frozen clock or pause state");

        Transform freshRoot = FindFirstObjectByType<HeroBattleHud>().transform;
        Button freshPause = ButtonIn(freshRoot, "PauseButton");
        Button freshMenu = ButtonIn(freshRoot, "MenuButton");
        freshPause.onClick.Invoke();
        yield return null;
        Check(Mathf.Approximately(Time.timeScale, 0f), "the fresh run can be paused again");
        freshMenu.onClick.Invoke();
        yield return WaitForScene("MainMenu", 15f);
        yield return WaitForMenuCanvas(10f);
        Check(SceneManager.GetActiveScene().name == "MainMenu", "the MenuButton returns to the main menu");
        Check(Mathf.Approximately(Time.timeScale, 1f), "leaving from a paused battle restores the clock");
        Check(!PauseMenuController.IsPaused, "leaving from a paused battle clears the pause state");

        // The main-menu settings page uses the same controls without the windowed switch.
        Transform menuCanvas = GameObject.Find("FlatMainMenuCanvas") != null
            ? GameObject.Find("FlatMainMenuCanvas").transform : null;
        Check(menuCanvas != null, "the main menu rebuilt its flat canvas");
        if (menuCanvas != null)
        {
            Button menuSettings = ButtonIn(menuCanvas, "SettingsButton");
            Check(menuSettings != null, "the main menu exposes SettingsButton");
            menuSettings.onClick.Invoke();
            yield return null;
            Check(FindDeep(menuCanvas, "SettingsCard") != null, "the main-menu settings card opens");
            Check(FindDeep(menuCanvas, "FullscreenButton") == null &&
                  FindDeep(menuCanvas, "FullscreenTitle") == null &&
                  !TextIn(FindDeep(menuCanvas, "Panel")).Contains("窗口化"),
                "main-menu settings no longer expose a windowed/fullscreen switch");
            yield return Shot("07-menu-settings.png");
        }
        Finish(failures > 0 ? 1 : 0);
    }

    private IEnumerator WaitForBattle(float timeout)
    {
        float elapsed = 0f;
        while (elapsed < timeout)
        {
            HeroBattleManager battle = HeroBattleManager.Instance;
            if (battle != null && GameManager.Instance != null && battle.Content != null) break;
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return null;
        yield return null;
    }

    private IEnumerator WaitForFreshBattle(int oldId, float timeout)
    {
        float elapsed = 0f;
        while (elapsed < timeout)
        {
            HeroBattleManager battle = HeroBattleManager.Instance;
            if (battle != null && battle.GetInstanceID() != oldId && battle.Content != null) break;
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return null;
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
        yield return null;
    }

    private IEnumerator WaitForMenuCanvas(float timeout)
    {
        float elapsed = 0f;
        while (elapsed < timeout)
        {
            if (GameObject.Find("FlatMainMenuCanvas") != null) break;
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return null;
    }

    private static void ResetCamera(Camera camera, ViewController view, Vector3 position, Quaternion rotation)
    {
        camera.transform.SetPositionAndRotation(position, rotation);
        view.SnapAnglesToTransform();
        view.ClampToBounds();
    }

    private MapCube FindHoverableCube(HeroBattleManager battle, Camera camera, MapCubeSlot slot, out Vector2 point)
    {
        MapCube[] cubes = FindObjectsByType<MapCube>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        List<MapCube> candidates = new List<MapCube>();
        for (int i = 0; i < cubes.Length; i++)
        {
            MapCube cube = cubes[i];
            if (cube == null || cube.heroUnit != null || cube.slot != slot || cube.IsPendingPlacement) continue;
            candidates.Add(cube);
        }
        candidates.Sort((a, b) => DistanceToViewportCenter(a, camera).CompareTo(DistanceToViewportCenter(b, camera)));
        for (int i = 0; i < candidates.Count; i++)
        {
            MapCube cube = candidates[i];
            // Use viewport space for framing: the batch-mode Screen can be
            // smaller than the 1920x1080 render texture used by Shot, which
            // would otherwise put a "center" tile behind the top toolbar.
            Vector3 viewport = camera.WorldToViewportPoint(cube.transform.position + Vector3.up * 0.08f);
            if (viewport.z <= 0f || viewport.x < 0.12f || viewport.x > 0.88f ||
                viewport.y < 0.30f || viewport.y > 0.72f) continue;
            Vector2 screen = new Vector2(viewport.x * Screen.width, viewport.y * Screen.height);
            // A physics ray limited to the MapCube layer can reach a tile hidden
            // behind a watchtower. Require the point to be visibly unobstructed
            // so that the hover feedback is actually shown in the screenshot.
            if (!IsPointUnobstructed(camera, screen, cube)) continue;
            battle.RefreshHoverForScreenPoint(screen, false);
            if (battle.HoveredCube == cube)
            {
                point = screen;
                return cube;
            }
        }
        point = Vector2.zero;
        return null;
    }

    private bool IsPointUnobstructed(Camera camera, Vector3 screen, MapCube expected)
    {
        RaycastHit[] hits = Physics.RaycastAll(camera.ScreenPointToRay(screen), 1000f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return false;
        RaycastHit nearest = hits[0];
        for (int i = 1; i < hits.Length; i++)
            if (hits[i].distance < nearest.distance) nearest = hits[i];
        return nearest.collider != null && nearest.collider.GetComponentInParent<MapCube>() == expected;
    }

    private MapCube FindClosestFreeCube(Camera camera, MapCubeSlot slot, Vector2 center)
    {
        MapCube[] cubes = FindObjectsByType<MapCube>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        MapCube best = null;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < cubes.Length; i++)
        {
            MapCube cube = cubes[i];
            if (cube == null || cube.heroUnit != null || cube.slot != slot) continue;
            Vector3 screen = camera.WorldToScreenPoint(cube.transform.position);
            if (screen.z <= 0f) continue;
            float distance = (new Vector2(screen.x, screen.y) - center).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = cube;
            }
        }
        return best;
    }

    private MapCube FindSecondClosestFreeCube(Camera camera, MapCubeSlot slot, MapCube exclude, Vector2 center)
    {
        MapCube[] cubes = FindObjectsByType<MapCube>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        MapCube best = null;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < cubes.Length; i++)
        {
            MapCube cube = cubes[i];
            if (cube == null || cube == exclude || cube.heroUnit != null || cube.slot != slot) continue;
            Vector3 screen = camera.WorldToScreenPoint(cube.transform.position);
            if (screen.z <= 0f) continue;
            float distance = (new Vector2(screen.x, screen.y) - center).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = cube;
            }
        }
        return best;
    }

    private static float DistanceToViewportCenter(MapCube cube, Camera camera)
    {
        Vector3 viewport = camera.WorldToViewportPoint(cube.transform.position);
        return (new Vector2(viewport.x, viewport.y) - new Vector2(0.5f, 0.5f)).sqrMagnitude;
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

    private static Button ButtonIn(Transform root, string name)
    {
        Transform target = FindDeep(root, name);
        return target != null ? target.GetComponent<Button>() : null;
    }

    private static string TextIn(Transform root)
    {
        if (root == null) return string.Empty;
        StringBuilder text = new StringBuilder();
        Text[] labels = root.GetComponentsInChildren<Text>(true);
        for (int i = 0; i < labels.Length; i++)
            if (labels[i] != null && !string.IsNullOrEmpty(labels[i].text))
                text.Append(labels[i].text).Append(' ');
        return text.ToString();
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
        rt.name = "HeroInteractionVerifyRT";
        rt.antiAliasing = 1;
        rt.Create();
        int mask = camera.cullingMask;
        camera.cullingMask = mask | (1 << 5);
        camera.targetTexture = rt;
        yield return null;
        yield return null;
        yield return new WaitForSecondsRealtime(0.14f);
        Canvas.ForceUpdateCanvases();
        camera.Render();

        string path = Path.Combine(HeroInteractionVerify.Dir, fileName);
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

    private void Check(bool condition, string message)
    {
        if (condition)
            report.AppendLine("PASS | " + message);
        else
        {
            failures++;
            report.AppendLine("FAIL | " + message);
        }
    }

    private void RestoreOriginalState()
    {
        if (restored) return;
        restored = true;
        Time.timeScale = 1f;
        try { CampaignProgress.Restore(originalSnapshot); }
        catch (Exception e) { Debug.LogWarning("[HeroInteractionVerify] campaign restore failed " + e); }
    }

    private void Finish(int code)
    {
        if (finished) return;
        finished = true;
        RestoreOriginalState();
        try { File.WriteAllText(HeroInteractionVerify.StatusPath, report.ToString(), new UTF8Encoding(false)); }
        catch (Exception e) { Debug.LogError("[HeroInteractionVerify] status write failed " + e); }
        try { SessionState.SetBool(HeroInteractionVerify.Key, false); } catch { }
        Debug.Log("[HeroInteractionVerify] DONE code=" + code + "\n" + report);
        EditorApplication.Exit(code);
    }
}

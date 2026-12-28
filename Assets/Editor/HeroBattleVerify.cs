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
/// Play-mode verification for step 3: deployment rules, unique heroes, upgrade once,
/// retreat refund and cooldown, re-deploying an upgraded hero, plus the HUD overlays.
/// It also captures screenshots for a visual pass through the new battle interface.
/// </summary>
public static class HeroBattleVerify
{
    public const string Key = "HeroBattleVerify.Pending";
    private const string SelKey = "HeroBattleVerify.Original.Selected";
    private const string ClearKey = "HeroBattleVerify.Original.Cleared";

    public static string Dir
    {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "_work", "hero_battle")); }
    }

    public static string StatusPath { get { return Path.Combine(Dir, "status.txt"); } }

    [MenuItem("Tools/Hero Defense/Verify Battle Deploy")]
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
        if (GameObject.Find("HeroBattleVerifyRunner") != null) return;
        GameObject go = new GameObject("HeroBattleVerifyRunner");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<HeroBattleVerifyRunner>();
        EditorApplication.update -= Tick;
    }
}

public class HeroBattleVerifyRunner : MonoBehaviour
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
        if (!finished && Time.realtimeSinceStartup - startedAt > 110f)
        {
            report.AppendLine("FAIL watchdog | battle verification timed out");
            Finish(2);
        }
    }

    private IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(1.0f);
        yield return VerifyBattle();
        // Restore the exact values captured by the editor-side Run method.
        PlayerPrefs.SetInt("Tower6.Progress.SelectedDifficulty", SessionState.GetInt("HeroBattleVerify.Original.Selected", 0));
        PlayerPrefs.SetInt("Tower6.Progress.ClearedLevels", SessionState.GetInt("HeroBattleVerify.Original.Cleared", 0));
        PlayerPrefs.Save();
        Finish(failures == 0 ? 0 : 1);
    }

    private IEnumerator VerifyBattle()
    {
        Check(SceneManager.GetActiveScene().name == "SampleScene", "battle scene loaded");
        HeroBattleManager battle = HeroBattleManager.Instance;
        GameManager gameManager = GameManager.Instance;
        PauseMenuController pauseMenu = FindFirstObjectByType<PauseMenuController>();
        Check(battle != null, "HeroBattleManager is present");
        Check(gameManager != null, "GameManager is present");
        Check(pauseMenu != null, "PauseMenuController is present");
        if (battle == null || gameManager == null || pauseMenu == null) yield break;

        Check(battle.Content != null, "DefenseContent resource loaded");
        Check(battle.TotalWaves == 12, "battle has 12 waves, got " + battle.TotalWaves);
        Check(battle.Difficulty != null && battle.Difficulty.tier == DifficultyTier.Easy, "battle uses selected Easy difficulty");
        Check(battle.Money == 280, "starting money is 280, got " + battle.Money);
        Check(battle.Phase == BattlePhase.Preparing, "battle starts in preparation phase");
        Check(battle.PhaseTimeRemaining > 20f && battle.PhaseTimeRemaining <= 25f,
            "first wave countdown is 25 seconds, remaining " + battle.PhaseTimeRemaining.ToString("0.0"));
        Check(gameManager.IsPlaying, "GameManager is in Playing state");
        Check(Time.timeScale == 1f, "timeScale starts at 1");

        Canvas hud = FindCanvas("HeroBattleHudCanvas");
        Check(hud != null, "runtime hero battle HUD canvas exists");
        if (hud == null) yield break;
        CanvasGroup hudGroup = hud.GetComponent<CanvasGroup>();
        yield return new WaitForSecondsRealtime(0.45f);
        Check(hudGroup == null || hudGroup.alpha > 0.99f, "HUD fade reaches full alpha");

        int enabledCanvases = 0;
        foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (c != null && c.enabled) enabledCanvases++;
        Check(enabledCanvases == 1, "only the new HUD canvas is enabled, got " + enabledCanvases);
        Check(FindDeep(hud.transform, "HeroCard_0") != null, "hero card 0 exists");

        for (int i = 0; i < 6; i++)
        {
            Transform card = FindDeep(hud.transform, "HeroCard_" + i);
            Check(card != null && card.GetComponent<Button>() != null, "hero card " + i + " exists and is clickable");
        }
        string[] heroNames = { "盾卫", "战士", "骑兵", "射手", "奶妈", "法师" };
        for (int i = 0; i < 6; i++)
        {
            Transform card = FindDeep(hud.transform, "HeroCard_" + i);
            Check(card != null && CollectText(card).Contains(heroNames[i]), "hero card " + i + " is " + heroNames[i]);
        }
        Check(TextOf(hud, "MoneyText").Contains("280"), "HUD shows 280 starting money");
        Check(TextOf(hud, "LeakText").Contains("0") && TextOf(hud, "LeakText").Contains("5"), "Easy leak counter starts at 0 / 5");
        Check(TextOf(hud, "WaveText").Contains("首波将在"), "HUD shows first-wave countdown");
        Check(TextOf(hud, "Difficulty").Contains("简单"), "HUD shows Easy difficulty");
        Transform earlyInFreshHud = FindDeep(hud.transform, "EarlyStartButton");
        Check(earlyInFreshHud != null && earlyInFreshHud.gameObject.activeInHierarchy &&
              earlyInFreshHud.GetComponent<Button>() != null &&
              earlyInFreshHud.GetComponent<Button>().interactable,
            "the early-start button is visible and clickable during first-wave preparation");
        Check(earlyInFreshHud != null && CollectText(earlyInFreshHud).Contains("提前开战") &&
              CollectText(earlyInFreshHud).Contains("+" + battle.GetEarlyStartBonus()),
            "the early-start button advertises the live countdown reward");
        string startTip = TextOf(hud, "InfoTip");
        Check(!startTip.Contains("石路只近战") && !startTip.Contains("塔墙只远程") &&
              startTip.Contains("最多上阵 4") && startTip.Contains("60%"),
            "default hint is reduced to the 4-hero roster and 60% retreat rules");
        Check(FindDeep(hud.transform, "UpgradeCard") != null && !FindDeep(hud.transform, "UpgradeCard").gameObject.activeInHierarchy,
            "upgrade card starts hidden");

        RectTransform waveRect = (RectTransform)FindDeep(hud.transform, "WavePill");
        RectTransform leakRect = (RectTransform)FindDeep(hud.transform, "LeakPill");
        RectTransform moneyRect = (RectTransform)FindDeep(hud.transform, "MoneyPill");
        RectTransform menuRect = (RectTransform)FindDeep(hud.transform, "MenuButton");
        Check(waveRect != null && leakRect != null && moneyRect != null && menuRect != null,
            "top-bar layout rectangles exist");
        if (waveRect != null && leakRect != null && moneyRect != null && menuRect != null)
        {
            Rect waveBox = ScreenBox(waveRect);
            Rect leakBox = ScreenBox(leakRect);
            Rect moneyBox = ScreenBox(moneyRect);
            Rect menuBox = ScreenBox(menuRect);
            string layout = "screen=" + Screen.width + "x" + Screen.height +
                            " canvasWidth=" + ((RectTransform)waveRect.parent).rect.width.ToString("0.0") +
                            " money.xMax=" + moneyBox.xMax.ToString("0.0") +
                            " wave.x=" + waveBox.xMin.ToString("0.0") + ".." + waveBox.xMax.ToString("0.0") +
                            " menu.xMin=" + menuBox.xMin.ToString("0.0");
            Check(waveBox.xMin >= leakBox.xMax + 1f && leakBox.xMin >= moneyBox.xMax + 1f,
                "top bar keeps clean gaps between money, leak and wave panels [" + layout + "]");
            Check(waveBox.xMax <= menuBox.xMin - 1f,
                "the wave panel never overlaps the right-side action buttons [" + layout + "]");
        }
        RectTransform dockRect = (RectTransform)FindDeep(hud.transform, "HeroDock");
        Check(dockRect != null, "bottom hero dock layout rectangle exists");
        if (dockRect != null)
        {
            Rect dockBox = ScreenBox(dockRect);
            Check(dockBox.xMin >= -1f && dockBox.xMax <= Screen.width + 1f,
                "the bottom hero dock stays inside the game view at this resolution");
        }

        // Spawn and goal markers use the same ground-plane ring style as hero range.
        LineRenderer spawnRing = battle.SpawnMarkerRing;
        LineRenderer goalRing = battle.GoalMarkerRing;
        Check(spawnRing != null && goalRing != null, "spawn and goal world rings exist");
        if (spawnRing != null && goalRing != null)
        {
            Vector3 spawnCenter = RingCenter(spawnRing);
            Vector3 goalCenter = RingCenter(goalRing);
            Vector3 spawnEdge = spawnRing.GetPosition(0);
            Vector3 goalEdge = goalRing.GetPosition(18);
            Check(spawnRing.enabled && goalRing.enabled, "spawn and goal rings are visible at battle start");
            Check(FlatDistance(spawnCenter, battle.SpawnPoint) < 0.05f,
                "spawn ring is centered on the first waypoint, delta " +
                FlatDistance(spawnCenter, battle.SpawnPoint).ToString("0.000"));
            Check(FlatDistance(goalCenter, battle.EndPoint) < 0.05f,
                "goal ring is centered on the last waypoint, delta " +
                FlatDistance(goalCenter, battle.EndPoint).ToString("0.000"));
            Check(Mathf.Abs(FlatDistance(spawnCenter, spawnEdge) - HeroBattleManager.LocationRingRadius) < 0.05f &&
                  Mathf.Abs(FlatDistance(goalCenter, goalEdge) - HeroBattleManager.LocationRingRadius) < 0.05f,
                "spawn and goal rings have the shared ground radius");
            Check(Mathf.Abs(spawnRing.widthMultiplier - 0.15f) < 0.001f &&
                  Mathf.Abs(goalRing.widthMultiplier - 0.15f) < 0.001f,
                "spawn and goal rings use the same line width as the hero range ring");
            Check(Mathf.Abs(spawnRing.startColor.a - 0.95f) < 0.01f &&
                  Mathf.Abs(spawnRing.endColor.a - 0.35f) < 0.01f &&
                  Mathf.Abs(goalRing.startColor.a - 0.95f) < 0.01f &&
                  Mathf.Abs(goalRing.endColor.a - 0.35f) < 0.01f,
                "spawn and goal rings share the range ring's alpha fade");
            Check(spawnRing.startColor != goalRing.startColor &&
                  Mathf.Abs(spawnRing.startColor.r - goalRing.startColor.r) > 0.2f,
                "spawn and goal rings use distinct colors");
            Check(spawnRing.GetComponent<Collider>() == null && goalRing.GetComponent<Collider>() == null,
                "world rings have no colliders and cannot block tile clicks");
            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector3 spawnScreen = cam.WorldToScreenPoint(spawnCenter);
                Vector3 goalScreen = cam.WorldToScreenPoint(goalCenter);
                report.AppendLine("INFO | ring screen positions: spawn=(" + spawnScreen.x.ToString("0") + "," +
                                  spawnScreen.y.ToString("0") + ") goal=(" + goalScreen.x.ToString("0") + "," +
                                  goalScreen.y.ToString("0") + ") screen=" + Screen.width + "x" + Screen.height);
            }
        }
        yield return Shot("01-battle-hud-start.png");

        MapCube[] cubes = FindObjectsByType<MapCube>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        MapCube stoneA = null;
        MapCube stoneB = null;
        MapCube grass = null;
        MapCube wall = null;
        foreach (MapCube cube in cubes)
        {
            if (cube == null) continue;
            if (cube.slot == MapCubeSlot.StoneRoad)
            {
                if (stoneA == null) stoneA = cube;
                else if (stoneB == null) stoneB = cube;
            }
            else if (cube.slot == MapCubeSlot.Grass && grass == null) grass = cube;
            else if (cube.slot == MapCubeSlot.TowerWall && wall == null) wall = cube;
        }
        Check(cubes.Length > 0 && stoneA != null && stoneB != null && grass != null && wall != null,
            "map has road, grass and wall slots");
        if (stoneA == null || stoneB == null || grass == null || wall == null) yield break;

        // Data-level placement restrictions for all six heroes.
        foreach (HeroKind kind in (HeroKind[])Enum.GetValues(typeof(HeroKind)))
        {
            HeroDefinition def = battle.Content.GetHero(kind);
            bool melee = def.role == HeroRole.Melee;
            Check(def.CanStandOn(MapCubeSlot.StoneRoad) == melee && def.CanStandOn(MapCubeSlot.Grass) &&
                  def.CanStandOn(MapCubeSlot.TowerWall) == !melee,
                def.displayName + " follows road / grass-allowed / wall placement rules");
        }

        // UI click: arm, toggle off, arm again.
        Button shieldCard = FindDeep(hud.transform, "HeroCard_0").GetComponent<Button>();
        shieldCard.onClick.Invoke();
        yield return null;
        Check(battle.ArmedKind.HasValue && battle.ArmedKind.Value == HeroKind.ShieldGuard, "clicking card 0 arms ShieldGuard");
        Check(CollectText(FindDeep(hud.transform, "HeroCard_0")).Contains("点击布防格部署"),
            "armed card shows the placement prompt");
        shieldCard.onClick.Invoke();
        yield return null;
        Check(!battle.ArmedKind.HasValue, "clicking the armed card again clears it");
        shieldCard.onClick.Invoke();
        yield return null;

        bool placedMeleeOnWall = battle.TryDeploy(HeroKind.ShieldGuard, wall);
        Check(!placedMeleeOnWall, "a melee hero cannot deploy on a tower wall");
        Check(battle.Money == 280, "failed placement charges nothing");
        bool placedShield = battle.TryDeploy(HeroKind.ShieldGuard, stoneA);
        Check(placedShield, "ShieldGuard deploys on a stone-road slot");
        Check(battle.Money == 160, "ShieldGuard costs 120, money now " + battle.Money);
        HeroUnit shield = battle.GetUnit(HeroKind.ShieldGuard);
        Check(shield != null && shield.IsAlive && shield.Host == stoneA && stoneA.heroUnit == shield,
            "ShieldGuard is alive, selected and bound to its slot");
        Check(battle.SelectedHero == shield && !battle.ArmedKind.HasValue, "new hero becomes the selected hero");
        Check(battle.GetRefund(shield) == 72, "retreat quote is 60% of 120 = 72");
        yield return null;
        Check(battle.SpawnMarkerRing != null && battle.SpawnMarkerRing.enabled &&
              battle.GoalMarkerRing != null && battle.GoalMarkerRing.enabled,
            "spawn and goal rings stay visible while a hero range is shown");
        Check(TextOf(hud, "MoneyText").Contains("160"), "HUD money updates after deployment");
        Check(CollectText(FindDeep(hud.transform, "HeroCard_0")).Contains("已选中"), "card 0 shows the selected state");
        Check(FindDeep(hud.transform, "UpgradeCard").gameObject.activeInHierarchy, "selecting a hero opens the upgrade card");
        Check(UpgradeText(hud, "Name").Contains("盾卫"), "upgrade card shows ShieldGuard's name");
        yield return Shot("02-shield-deployed.png");

        // Unique hero rule: cannot place a second copy.
        int unitCountBefore = HeroUnit.All.Count;
        bool duplicate = battle.TryDeploy(HeroKind.ShieldGuard, stoneB);
        Check(!duplicate && HeroUnit.All.Count == unitCountBefore && battle.Money == 160,
            "the same hero cannot be deployed twice");
        Check(battle.LastNotice.Contains("已经在场"), "duplicate deployment explains the unique-hero rule");

        // Ranged hero: road rejected, tower wall accepted.
        Button archerCard = FindDeep(hud.transform, "HeroCard_3").GetComponent<Button>();
        archerCard.onClick.Invoke();
        yield return null;
        Check(battle.ArmedKind.HasValue && battle.ArmedKind.Value == HeroKind.Archer, "clicking card 3 arms Archer");
        bool archerOnRoad = battle.TryDeploy(HeroKind.Archer, stoneB);
        Check(!archerOnRoad && battle.Money == 160, "a ranged hero cannot deploy on stone road");
        bool placedArcher = battle.TryDeploy(HeroKind.Archer, wall);
        Check(placedArcher, "Archer deploys on a tower-wall slot");
        Check(battle.Money == 70, "Archer costs 90, money now " + battle.Money);
        HeroUnit archer = battle.GetUnit(HeroKind.Archer);
        Check(archer != null && archer.IsAlive && archer.Host == wall, "Archer is bound to the chosen tower wall");
        yield return null;
        Check(CollectText(FindDeep(hud.transform, "HeroCard_3")).Contains("已选中"), "Archer card shows the selected state");
        Check(TextOf(hud, "Meta") == "未升级", "the compact upgrade card starts in the 未升级 state");
        Check(FindDeep(hud.transform, "Stats") == null && FindDeep(hud.transform, "Note") == null &&
              FindDeep(hud.transform, "Refund") == null,
            "the upgrade card no longer lists stats, skill text or invested-cost details");
        yield return Shot("03-archer-on-tower.png");

        // Select ShieldGuard again, then upgrade through the actual HUD button.
        // The new 280 opening purse leaves 70 after Shield + Archer; top up the
        // test purse so the independent upgrade/refund checks can still run.
        SetMoney(battle, 300);
        battle.SelectHero(shield);
        yield return null;
        Button upgradeButton = FindDeep(hud.transform, "Upgrade").GetComponent<Button>();
        Button retreatButton = FindDeep(hud.transform, "Retreat").GetComponent<Button>();
        Check(upgradeButton != null && upgradeButton.interactable, "Upgrade button is interactable at 140 money");
        Check(CollectText(FindDeep(hud.transform, "Upgrade")).Contains("140"), "Upgrade button shows the 140 cost");
        yield return Shot("04-shield-upgrade-card.png");

        int hpBefore = Mathf.RoundToInt(shield.MaxHp);
        upgradeButton.onClick.Invoke();
        yield return null;
        Check(shield.IsMaxLevel && shield.Level == 1, "ShieldGuard is upgraded to level 2");
        Check(Mathf.RoundToInt(shield.MaxHp) == 840 && hpBefore == 560, "upgrade uses the 560 -> 840 health values");
        Check(battle.Money == 160, "upgrade charges 140, money now " + battle.Money);
        Check(!upgradeButton.interactable, "Upgrade button is disabled at max level");
        Check(battle.GetRefund(shield) == 156, "refund now includes the upgrade: 60% of 260 = 156");
        Check(UpgradeText(hud, "Name") == "盾卫", "upgrade card Name stays plain without an elite suffix");
        Check(UpgradeText(hud, "Meta") == "已升级", "upgrade card shows the 已升级 state");
        Check(CollectText(FindDeep(hud.transform, "Upgrade")).Contains("已升级"), "the upgrade button becomes 已升级");
        yield return Shot("05-shield-upgraded.png");

        int unitsBeforeRetreat = HeroUnit.All.Count;
        retreatButton.onClick.Invoke();
        yield return null;
        Check(battle.GetUnit(HeroKind.ShieldGuard) == null && HeroUnit.All.Count == unitsBeforeRetreat - 1,
            "Retreat removes ShieldGuard from the field");
        Check(stoneA.heroUnit == null, "retreat clears the map slot");
        Check(battle.Money == 316, "retreat refunds 156, money now " + battle.Money);
        float cooldown = battle.GetCooldownRemaining(HeroKind.ShieldGuard);
        Check(cooldown > 7f && cooldown <= 8f, "retreat starts an 8-second cooldown, got " + cooldown.ToString("0.00"));
        Check(battle.SelectedHero == null && !FindDeep(hud.transform, "UpgradeCard").gameObject.activeInHierarchy,
            "retreat closes the upgrade card");
        Check(CollectText(FindDeep(hud.transform, "HeroCard_0")).Contains("冷却"), "card 0 shows the cooldown timer");
        yield return Shot("06-shield-retreat-cooldown.png");

        // Clicking the cooling card must not arm it.
        shieldCard.onClick.Invoke();
        yield return null;
        Check(!battle.ArmedKind.HasValue, "a cooling hero cannot be armed");
        Check(battle.LastNotice.Contains("冷却"), "cooling notice explains why deployment is blocked");

        // Wait for the cooldown to finish, then re-deploy: the upgrade must be permanent.
        float wait = 0f;
        while (battle.GetCooldownRemaining(HeroKind.ShieldGuard) > 0.01f && wait < 12f)
        {
            wait += Time.unscaledDeltaTime;
            yield return null;
        }
        Check(battle.GetCooldownRemaining(HeroKind.ShieldGuard) <= 0.01f, "cooldown reaches zero");
        shieldCard.onClick.Invoke();
        yield return null;
        Check(battle.ArmedKind.HasValue && battle.ArmedKind.Value == HeroKind.ShieldGuard,
            "after cooldown ShieldGuard can be armed again");
        bool redeployed = battle.TryDeploy(HeroKind.ShieldGuard, stoneB);
        Check(redeployed, "after cooldown ShieldGuard can be deployed again");
        HeroUnit shieldAgain = battle.GetUnit(HeroKind.ShieldGuard);
        Check(shieldAgain != null && shieldAgain.IsMaxLevel && Mathf.RoundToInt(shieldAgain.MaxHp) == 840,
            "the upgrade is permanent across redeployment in this run");
        Check(battle.Money == 196, "redeployment charges 120, money now " + battle.Money);
        Check(UpgradeText(hud, "Meta") == "已升级", "HUD reflects the upgraded redeployed hero");
        yield return Shot("07-shield-redeployed-upgraded.png");

        // Four-hero roster cap: fill the last two slots, then ensure a fifth
        // hero cannot be armed, deployed, or shown as available on its card.
        SetMoney(battle, 1000);
        yield return null;
        bool placedWarrior = battle.TryDeploy(HeroKind.Warrior, stoneA);
        bool placedCleric = battle.TryDeploy(HeroKind.Cleric, grass);
        Check(placedWarrior && placedCleric && battle.DeployedHeroCount == 4,
            "four heroes can be deployed together, got " + battle.DeployedHeroCount);
        int moneyAtCap = Mathf.RoundToInt(battle.Money);
        bool fifth = battle.TryDeploy(HeroKind.Mage, stoneA);
        Check(!fifth && battle.DeployedHeroCount == 4 && Mathf.RoundToInt(battle.Money) == moneyAtCap,
            "a fifth hero is rejected and charges nothing");
        Check(battle.LastNotice.Contains("最多上阵"), "roster-full notice explains the four-hero cap");
        Button mageCard = FindDeep(hud.transform, "HeroCard_5").GetComponent<Button>();
        yield return null;
        Check(mageCard != null && !mageCard.interactable &&
              CollectText(FindDeep(hud.transform, "HeroCard_5")).Contains("阵容已满"),
            "an undeployed hero card is greyed out and marked 阵容已满");
        battle.OnHeroCardClicked(HeroKind.Mage);
        yield return null;
        Check(!battle.ArmedKind.HasValue, "a fifth hero cannot be armed while the roster is full");

        HeroUnit cleric = battle.GetUnit(HeroKind.Cleric);
        battle.SelectHero(cleric);
        bool swappedOut = battle.TryRetreatSelected();
        yield return null;
        Check(swappedOut && battle.DeployedHeroCount == 3,
            "retreating one deployed hero opens a roster slot for a substitution");
        Check(mageCard.interactable, "the waiting hero card becomes usable after a retreat");
        mageCard.onClick.Invoke();
        yield return null;
        Check(battle.ArmedKind.HasValue && battle.ArmedKind.Value == HeroKind.Mage,
            "the substitute hero can be armed after a retreat");
        mageCard.onClick.Invoke();
        yield return null;

        // Pause is now shown by the top button itself, leaving the battlefield visible.
        Button pauseButton = FindDeep(hud.transform, "PauseButton").GetComponent<Button>();
        Button settingsButton = FindDeep(hud.transform, "SettingsButton").GetComponent<Button>();
        Button restartButton = FindDeep(hud.transform, "RestartButton").GetComponent<Button>();
        Button menuButton = FindDeep(hud.transform, "MenuButton").GetComponent<Button>();
        Check(pauseButton != null && pauseButton.interactable, "top-bar PauseButton exists");
        Check(settingsButton != null && settingsButton.interactable, "top-bar SettingsButton exists");
        Check(restartButton != null && restartButton.interactable, "top-bar RestartButton exists");
        Check(menuButton != null && menuButton.interactable, "top-bar MenuButton exists");
        pauseButton.onClick.Invoke();
        yield return null;
        Check(pauseMenu.IsScenePaused && Time.timeScale == 0f, "PauseButton freezes the battlefield");
        Check(FindDeep(hud.transform, "PauseOverlay") == null, "the full-screen pause overlay is removed");
        Check(CollectText(pauseButton.transform).Contains("继续"), "PauseButton changes to Continue while paused");
        yield return Shot("08-pause.png");
        pauseButton.onClick.Invoke();
        yield return null;
        Check(!pauseMenu.IsScenePaused && Time.timeScale == 1f, "clicking PauseButton again resumes the game");
        Check(CollectText(pauseButton.transform).Contains("暂停"), "PauseButton returns to its paused-state label");

        // Speed button: 1x -> 2x -> 3x -> 1x, and the selected speed survives a pause.
        Button speedButton = FindDeep(hud.transform, "SpeedButton").GetComponent<Button>();
        Check(speedButton != null && speedButton.interactable, "top-bar SpeedButton exists");
        Check(CollectText(speedButton.transform).Contains("加速 ×1"), "SpeedButton starts at 1x");
        speedButton.onClick.Invoke();
        yield return null;
        Check(Time.timeScale == 2f && CollectText(speedButton.transform).Contains("加速 ×2"),
            "SpeedButton advances battle speed to 2x");
        yield return Shot("08b-speed-2x.png");
        speedButton.onClick.Invoke();
        yield return null;
        Check(Time.timeScale == 3f && CollectText(speedButton.transform).Contains("加速 ×3"),
            "SpeedButton advances battle speed to 3x");
        pauseButton.onClick.Invoke();
        yield return null;
        Check(Time.timeScale == 0f && pauseMenu.IsManualPaused, "pausing at 3x still freezes the battlefield");
        pauseButton.onClick.Invoke();
        yield return null;
        Check(Time.timeScale == 3f && !pauseMenu.IsScenePaused, "resuming keeps the selected 3x speed");
        speedButton.onClick.Invoke();
        yield return null;
        Check(Time.timeScale == 1f && CollectText(speedButton.transform).Contains("加速 ×1"),
            "SpeedButton cycles from 3x back to normal speed");

        // Settings overlay from the top bar.
        settingsButton.onClick.Invoke();
        yield return null;
        Check(pauseMenu.IsSettingsOpen && Time.timeScale == 0f, "SettingsButton pauses and opens settings");
        Check(FindDeep(hud.transform, "SettingsOverlay").gameObject.activeInHierarchy, "settings overlay becomes visible");
        Check(FindDeep(hud.transform, "VolumeSlider") != null && FindDeep(hud.transform, "SensitivitySlider") != null,
            "settings still include volume and sensitivity sliders");
        Check(FindDeep(hud.transform, "Fullscreen") == null && FindDeep(hud.transform, "FullscreenTitle") == null &&
              !CollectText(FindDeep(hud.transform, "SettingsOverlay")).Contains("窗口化"),
            "battle settings no longer expose a windowed/fullscreen switch");
        yield return Shot("09-settings.png");
        FindDeep(hud.transform, "Done").GetComponent<Button>().onClick.Invoke();
        yield return null;
        Check(!pauseMenu.IsSettingsOpen && Time.timeScale == 1f, "Done closes settings and resumes play");

        speedButton.onClick.Invoke();
        yield return null;
        Check(Time.timeScale == 2f, "battle speed can be raised before a defeat");

        // Defeat overlay and retry routing.
        gameManager.Fail();
        yield return null;
        Check(!gameManager.IsPlaying && gameManager.State == GameOutcome.Defeat, "Fail ends the run as a defeat");
        Transform result = FindDeep(hud.transform, "ResultOverlay");
        Check(result != null && result.gameObject.activeInHierarchy, "defeat overlay becomes visible");
        Check(CollectText(result).Contains("防线失守"), "defeat overlay uses the new defeat title");
        Check(CollectText(result).Contains("再来一局") && CollectText(result).Contains("回主菜单"),
            "defeat overlay exposes retry and back-to-menu buttons");
        yield return Shot("10-defeat-result.png");
        FindDeep(hud.transform, "Retry").GetComponent<Button>().onClick.Invoke();
        yield return WaitForScene("SampleScene", 5f);
        yield return new WaitForSecondsRealtime(0.35f);
        HeroBattleManager fresh = HeroBattleManager.Instance;
        Check(fresh != null && fresh.Money == 280 && fresh.Phase == BattlePhase.Preparing && fresh.PhaseTimeRemaining > 20f,
            "Retry reloads a clean battle");
        Canvas freshSpeedHud = FindCanvas("HeroBattleHudCanvas");
        Transform freshSpeed = freshSpeedHud == null ? null : FindDeep(freshSpeedHud.transform, "SpeedButton");
        Check(Time.timeScale == 1f && freshSpeed != null && CollectText(freshSpeed).Contains("加速 ×1"),
            "Retry resets battle speed to 1x");

        // Early start: click the real button during preparation. The reward is
        // one coin per complete 2 seconds still on the countdown, capped at 12;
        // clicking after the wave has started must be a safe no-op.
        Canvas earlyHud = FindCanvas("HeroBattleHudCanvas");
        Transform earlyButton = earlyHud == null ? null : FindDeep(earlyHud.transform, "EarlyStartButton");
        Check(earlyButton != null && earlyButton.gameObject.activeInHierarchy,
            "EarlyStartButton is present in the fresh preparation HUD");
        if (fresh != null && earlyButton != null && GameManager.Instance != null)
        {
            Check(HeroBattleManager.MaxEarlyStartBonus == 12 &&
                  Mathf.Approximately(HeroBattleManager.EarlyStartBonusSeconds, 2f),
                "early-start reward constants are one coin per two seconds, capped at 12");
            FieldInfo phaseTimerField = typeof(HeroBattleManager).GetField("phaseTimer", BindingFlags.Instance | BindingFlags.NonPublic);
            Check(phaseTimerField != null, "early-start verification can reach the private phase timer");
            if (phaseTimerField != null)
            {
                phaseTimerField.SetValue(fresh, 23.99f);
                Check(fresh.GetEarlyStartBonus() == 11,
                    "23.99 seconds left gives 11 coins (only complete two-second blocks count)");
                phaseTimerField.SetValue(fresh, 7.9f);
                yield return null;
                Check(fresh.GetEarlyStartBonus() == 3, "7.9 seconds left gives 3 coins");
                Check(CollectText(earlyButton).Contains("提前开战") && CollectText(earlyButton).Contains("+3"),
                    "EarlyStartButton shows its live +3 reward");
                phaseTimerField.SetValue(fresh, 50f);
                Check(fresh.GetEarlyStartBonus() == 12, "a long preparation still caps one click at 12 coins");

                PauseMenuController freshPause = FindFirstObjectByType<PauseMenuController>();
                if (freshPause != null)
                {
                    freshPause.TogglePause();
                    yield return null;
                    Check(!fresh.TryStartWaveEarly() && fresh.Phase == BattlePhase.Preparing,
                        "early start is rejected while the battlefield is paused");
                    freshPause.TogglePause();
                    yield return null;
                }

                phaseTimerField.SetValue(fresh, 24.95f);
                yield return null;
                Check(earlyButton.gameObject.activeInHierarchy, "EarlyStartButton returns after resuming preparation");
                yield return Shot("12-early-start-button.png");

                int beforeEarly = fresh.Money;
                Button earlyClick = earlyButton.GetComponent<Button>();
                Check(earlyClick != null && earlyClick.interactable, "EarlyStartButton is interactable when clicked");
                if (earlyClick != null)
                {
                    earlyClick.onClick.Invoke();
                    yield return null;
                    Check(fresh.Phase == BattlePhase.Fighting && fresh.PhaseTimeRemaining <= 0f,
                        "clicking EarlyStartButton starts the current wave immediately");
                    Check(fresh.Money == beforeEarly + 12,
                        "early start pays 12 coins on the 25-second first wave (before=" + beforeEarly +
                        ", after=" + fresh.Money + ")");
                    Check(fresh.TotalIncome == 12,
                        "early-start coins are recorded as income, got " + fresh.TotalIncome);
                    Check(!earlyButton.gameObject.activeInHierarchy,
                        "EarlyStartButton hides once fighting begins");
                    int afterEarly = fresh.Money;
                    Check(!fresh.TryStartWaveEarly() && fresh.Money == afterEarly && fresh.GetEarlyStartBonus() == 0,
                        "early start cannot be claimed again during the fight");
                    yield return new WaitForSecondsRealtime(0.1f);
                    Check(fresh.AliveEnemies > 0,
                        "the first wave begins spawning immediately after early start");
                }
            }
        }

        // Victory presentation (the full twelve-wave simulation is verified in step 5).
        GameManager freshManager = GameManager.Instance;
        Canvas freshHud = FindCanvas("HeroBattleHudCanvas");
        Check(freshManager != null && freshHud != null, "Retry rebuilds the HUD");
        if (freshManager != null && freshHud != null)
        {
            freshManager.Win();
            yield return null;
            Transform winResult = FindDeep(freshHud.transform, "ResultOverlay");
            Check(winResult != null && winResult.gameObject.activeInHierarchy, "victory overlay becomes visible");
            Check(CollectText(winResult).Contains("防线守住了"), "victory overlay uses the new victory title");
            yield return Shot("11-victory-result.png");
            Transform back = FindDeep(freshHud.transform, "Back");
            if (back != null)
            {
                back.GetComponent<Button>().onClick.Invoke();
                yield return WaitForScene("MainMenu", 5f);
                Check(SceneManager.GetActiveScene().name == "MainMenu", "Back returns to the main menu");
            }
        }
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
        rt.name = "HeroBattleVerifyRT";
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

        string path = Path.Combine(HeroBattleVerify.Dir, fileName);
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
        Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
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

    private static string TextOf(Canvas canvas, string name)
    {
        Transform target = FindDeep(canvas.transform, name);
        if (target == null) return string.Empty;
        Text text = target.GetComponent<Text>();
        return text != null ? text.text : CollectText(target);
    }

    private static Rect ScreenBox(RectTransform rect)
    {
        Vector3[] corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
    }

    private static Vector3 RingCenter(LineRenderer ring)
    {
        if (ring == null || ring.positionCount == 0) return Vector3.zero;
        Vector3 sum = Vector3.zero;
        for (int i = 0; i < ring.positionCount; i++) sum += ring.GetPosition(i);
        return sum / ring.positionCount;
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        return Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
    }

    private static string UpgradeText(Canvas canvas, string name)
    {
        Transform card = FindDeep(canvas.transform, "UpgradeCard");
        if (card == null) return string.Empty;
        Transform target = FindDeep(card, name);
        if (target == null) return string.Empty;
        Text text = target.GetComponent<Text>();
        return text != null ? text.text : CollectText(target);
    }

    private static string CollectText(Transform root)
    {
        if (root == null) return string.Empty;
        StringBuilder sb = new StringBuilder();
        Text[] texts = root.GetComponentsInChildren<Text>(true);
        for (int i = 0; i < texts.Length; i++)
            if (texts[i] != null && !string.IsNullOrEmpty(texts[i].text))
                sb.Append(texts[i].text).Append(' ');
        return sb.ToString();
    }

    private static void SetMoney(HeroBattleManager battle, int amount)
    {
        PropertyInfo property = typeof(HeroBattleManager).GetProperty("Money", BindingFlags.Instance | BindingFlags.Public);
        if (property != null) property.SetValue(battle, amount);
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

    private void Finish(int code)
    {
        if (finished) return;
        finished = true;
        try { File.WriteAllText(HeroBattleVerify.StatusPath, report.ToString(), new UTF8Encoding(false)); }
        catch (Exception e) { Debug.LogError("[HeroBattleVerify] status write failed " + e); }
        try { SessionState.SetBool(HeroBattleVerify.Key, false); } catch { }
        Debug.Log("[HeroBattleVerify] DONE code=" + code + "\n" + report);
        EditorApplication.Exit(code);
    }
}

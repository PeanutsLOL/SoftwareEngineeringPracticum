using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Runtime-built battle HUD for the hero-defense rules. The visual language is the same
/// issue #5 flat medieval garrison style as the main menu: forest panels, parchment ink,
/// copper trim and heraldic emblems (pouch = funds, skull banner = leaks, horn = waves,
/// battle flag = early start). Every element is driven by HeroBattleManager.
/// Keep this component as the single presentation layer for the new battle flow.
/// </summary>
public class HeroBattleHud : MonoBehaviour
{
    private HeroBattleManager battle;
    private PauseMenuController pauseMenu;
    private GameManager gameManager;
    private Camera worldCamera;

    private Canvas canvas;
    private CanvasGroup canvasGroup;
    private float fade;
    private RectTransform worldLayer;

    private Text waveText;
    private Text moneyText;
    private Text leakText;
    private Text difficultyText;
    private Text noticeText;
    private GameObject noticePill;
    private FlatButtonView topPauseButton;
    private FlatButtonView topSettingsButton;
    private FlatButtonView topRestartButton;
    private FlatButtonView topMenuButton;
    private FlatButtonView topSpeedButton;
    private FlatButtonView earlyStartButton;
    private FlatButtonView fireOilButton;
    private FlatButtonView rockfallButton;
    private RectTransform wavePillRect;
    private RectTransform noticeRect;
    private RectTransform dockRect;
    private int lastMoney = -1;
    private float moneyPulse;

    private class HeroCardView
    {
        public HeroDefinition definition;
        public Image background;
        public Image badge;
        public Text glyph;
        public Text nameText;
        public Text roleText;
        public Text priceText;
        public Text statusText;
        public Button button;
    }

    private readonly List<HeroCardView> cards = new List<HeroCardView>();
    private Text infoTitle;
    private Text infoHint;
    private Text infoTip;

    private RectTransform upgradeRoot;
    private Text upgradeName;
    private Text upgradeMeta;
    private FlatButtonView upgradeButton;
    private FlatButtonView retreatButton;
    private string upgradeSignature = string.Empty;

    private class WorldBarView
    {
        public RectTransform root;
        public Image fill;
        public Text label;
        public float fillWidth;
    }

    private readonly Dictionary<HeroUnit, WorldBarView> heroBars = new Dictionary<HeroUnit, WorldBarView>();
    private readonly Dictionary<Enemy, WorldBarView> enemyBars = new Dictionary<Enemy, WorldBarView>();
    private readonly List<HeroUnit> staleHeroBars = new List<HeroUnit>();
    private readonly List<Enemy> staleEnemyBars = new List<Enemy>();

    private RectTransform placementRoot;
    private Button cancelPlacementButton;
    private Button confirmPlacementButton;
    private GameObject settingsOverlay;
    private Slider settingsVolumeSlider;
    private Slider settingsSensitivitySlider;
    private Text settingsVolumeValue;
    private Text settingsSensitivityValue;
    private bool settingsShown;

    private GameObject armyOrderOverlay;
    private readonly List<ArmyOrderCardView> armyOrderCards = new List<ArmyOrderCardView>();
    private string armyOrderSignature = string.Empty;

    private class ArmyOrderCardView
    {
        public GameObject root;
        public Image background;
        public Image badge;
        public Image accent;
        public Text glyph;
        public Text nameText;
        public Text description;
        public FlatButtonView button;
        public Text buttonLabel;
    }

    private GameObject resultOverlay;
    private Text resultTitle;
    private Text resultSubtitle;
    private Text resultReward;
    private Text resultMeta;
    private Image resultAccent;
    private Image resultIcon;
    private FlatButtonView resultRetryButton;
    private FlatButtonView resultBackButton;
    private bool resultConfigured;
    private GameOutcome configuredOutcome;

    private void Awake()
    {
        GameSettings.Load();
        battle = FindFirstObjectByType<HeroBattleManager>();
        pauseMenu = FindFirstObjectByType<PauseMenuController>();
        gameManager = FindFirstObjectByType<GameManager>();
        worldCamera = Camera.main;

        FlatUi.EnsureEventSystem();

        canvas = FlatUi.CreateCanvas("HeroBattleHudCanvas", 500);
        canvas.transform.SetParent(transform, false);
        canvasGroup = canvas.gameObject.AddComponent<CanvasGroup>();
        canvasGroup.alpha = 0f;

        RectTransform root = FlatUi.Stretch("Root", canvas.transform);
        worldLayer = FlatUi.Stretch("WorldLayer", root);

        BuildTopBar(root);
        BuildDock(root);
        BuildSkillBar(root);
        BuildPlacementConfirm(root);
        BuildUpgradeCard(root);
        BuildSettingsOverlay(root);
        BuildArmyOrderOverlay(root);
        BuildResultOverlay(root);

        RefreshAll();
    }

    private void Update()
    {
        if (canvasGroup != null && fade < 1f)
        {
            fade = Mathf.MoveTowards(fade, 1f, Time.unscaledDeltaTime * 5f);
            canvasGroup.alpha = fade;
            canvasGroup.interactable = fade >= 0.99f;
        }

        if (battle == null || gameManager == null)
            return;

        if (worldCamera == null) worldCamera = Camera.main;
        HandleSkillHotkeys();
        RefreshResponsiveLayout();
        RefreshTopBar();
        RefreshSkillBar();
        RefreshCards();
        RefreshInfo();
        RefreshUpgradeCard();
        RefreshPlacementConfirm();
        RefreshWorldBars();
        RefreshOverlays();
    }

    private void OnDestroy()
    {
        if (canvas != null)
            Destroy(canvas.gameObject);
    }

    private void RefreshAll()
    {
        if (battle == null || gameManager == null) return;
        RefreshResponsiveLayout();
        RefreshTopBar();
        RefreshSkillBar();
        RefreshCards();
        RefreshInfo();
        RefreshUpgradeCard();
        RefreshPlacementConfirm();
        RefreshWorldBars();
        RefreshOverlays();
    }

    private bool IsBattlePaused()
    {
        return pauseMenu != null && pauseMenu.IsScenePaused;
    }

    private bool IsBattlePlayingAndActive()
    {
        return gameManager != null && gameManager.IsPlaying && !IsBattlePaused();
    }

    private void RefreshResponsiveLayout()
    {
        if (wavePillRect == null || waveText == null) return;
        RectTransform top = wavePillRect.parent as RectTransform;
        if (top == null) return;

        float canvasWidth = top.rect.width;
        if (canvasWidth <= 1f) return;

        // Keep the centred wave panel between the left resource group (ending at 488)
        // and the right action group (occupying the rightmost 564 units). Its midpoint
        // sits 40 units left of the screen centre to leave an even gap on both sides.
        float width = Mathf.Clamp(canvasWidth - 1080f, 360f, 840f);
        Vector2 size = wavePillRect.sizeDelta;
        if (Mathf.Abs(size.x - width) > 0.5f)
            wavePillRect.sizeDelta = new Vector2(width, size.y);

        waveText.rectTransform.sizeDelta = new Vector2(Mathf.Max(220f, width - 88f), 60f);
        waveText.rectTransform.anchoredPosition = new Vector2(28f, 0f);
        int fontSize = width >= 760f ? 30 : width >= 680f ? 29 : width >= 600f ? 28 : width >= 520f ? 26 : 24;
        if (waveText.fontSize != fontSize)
            waveText.fontSize = fontSize;

        if (dockRect != null)
        {
            // The dock is authored at 1920 reference width. On narrower game views,
            // scale the whole strip down instead of letting its outer cards clip off-screen.
            float dockScale = Mathf.Min(1f, (canvasWidth - 24f) / 1828f);
            dockRect.localScale = new Vector3(dockScale, dockScale, 1f);
        }
    }

    // ---------------------------------------------------------------------
    // Top bar and notices
    // ---------------------------------------------------------------------

    private void BuildTopBar(RectTransform root)
    {
        RectTransform top = FlatUi.Stretch("TopBar", root);

        topSpeedButton = FlatUi.CreateButton(top, "SpeedButton", "加速 ×1", Vector2.zero, new Vector2(104f, 56f), 24,
            FlatButtonStyle.Secondary, OnSpeedTopClicked);
        FlatUi.PlaceTopRight((RectTransform)topSpeedButton.transform, 28f, 24f, new Vector2(104f, 56f));

        topPauseButton = FlatUi.CreateButton(top, "PauseButton", "暂停", Vector2.zero, new Vector2(96f, 56f), 26,
            FlatButtonStyle.Secondary, OnPauseTopClicked);
        FlatUi.PlaceTopRight((RectTransform)topPauseButton.transform, 140f, 24f, new Vector2(96f, 56f));

        topSettingsButton = FlatUi.CreateButton(top, "SettingsButton", "设置", Vector2.zero, new Vector2(96f, 56f), 26,
            FlatButtonStyle.Secondary, OnSettingsTopClicked);
        FlatUi.PlaceTopRight((RectTransform)topSettingsButton.transform, 244f, 24f, new Vector2(96f, 56f));

        topRestartButton = FlatUi.CreateButton(top, "RestartButton", "重新挑战", Vector2.zero, new Vector2(112f, 56f), 23,
            FlatButtonStyle.Secondary, OnRestartTopClicked);
        FlatUi.PlaceTopRight((RectTransform)topRestartButton.transform, 348f, 24f, new Vector2(112f, 56f));

        topMenuButton = FlatUi.CreateButton(top, "MenuButton", "主菜单", Vector2.zero, new Vector2(96f, 56f), 25,
            FlatButtonStyle.Secondary, OnMenuTopClicked);
        FlatUi.PlaceTopRight((RectTransform)topMenuButton.transform, 468f, 24f, new Vector2(96f, 56f));

        RectTransform wavePill = FlatUi.CreateRect("WavePill", top);
        wavePill.anchorMin = new Vector2(0.5f, 1f);
        wavePill.anchorMax = new Vector2(0.5f, 1f);
        wavePill.pivot = new Vector2(0.5f, 1f);
        wavePill.anchoredPosition = new Vector2(-40f, -24f);
        wavePill.sizeDelta = new Vector2(840f, 68f);
        wavePillRect = wavePill;
        Image waveBackground = FlatUi.CreateImage(wavePill, "Background", new Color(0.075f, 0.155f, 0.112f, 0.97f), true, true);
        FlatUi.StretchFull(waveBackground.rectTransform);
        FlatUi.AddFrame(wavePill, new Color(FlatUi.BronzeLine.r, FlatUi.BronzeLine.g, FlatUi.BronzeLine.b, 0.95f), false);
        Image waveIcon = FlatUi.CreateIcon(wavePill, "WaveIcon", "war_horn", Vector2.zero, new Vector2(48f, 48f));
        waveIcon.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        waveIcon.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        waveIcon.rectTransform.pivot = new Vector2(0f, 0.5f);
        waveIcon.rectTransform.anchoredPosition = new Vector2(14f, 0f);
        waveIcon.rectTransform.sizeDelta = new Vector2(48f, 48f);
        waveText = FlatUi.CreateText(wavePill, "WaveText", "准备迎战", 30, FlatUi.Ink,
            TextAnchor.MiddleCenter, new Vector2(28f, 0f), new Vector2(752f, 60f));

        earlyStartButton = FlatUi.CreateButton(top, "EarlyStartButton", "提前开战", Vector2.zero,
            new Vector2(224f, 48f), 24, FlatButtonStyle.Primary, OnEarlyStartClicked);
        RectTransform earlyRect = (RectTransform)earlyStartButton.transform;
        earlyRect.anchorMin = new Vector2(0.5f, 1f);
        earlyRect.anchorMax = new Vector2(0.5f, 1f);
        earlyRect.pivot = new Vector2(0.5f, 1f);
        earlyRect.anchoredPosition = new Vector2(-40f, -104f);
        earlyRect.sizeDelta = new Vector2(224f, 48f);

        Image moneyPill = FlatUi.CreateFramedSurface(top, "MoneyPill", Vector2.zero, new Vector2(248f, 68f),
            new Color(0.070f, 0.148f, 0.106f, 0.97f), new Color(FlatUi.BronzeLine.r, FlatUi.BronzeLine.g, FlatUi.BronzeLine.b, 0.95f), false, true);
        FlatUi.PlaceTopLeft(moneyPill.rectTransform, 28f, 24f, new Vector2(248f, 68f));
        Image moneyIcon = FlatUi.CreateIcon(moneyPill.transform, "MoneyIcon", "money_pouch", Vector2.zero, new Vector2(48f, 48f));
        moneyIcon.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        moneyIcon.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        moneyIcon.rectTransform.pivot = new Vector2(0f, 0.5f);
        moneyIcon.rectTransform.anchoredPosition = new Vector2(12f, 0f);
        moneyIcon.rectTransform.sizeDelta = new Vector2(48f, 48f);
        moneyText = FlatUi.CreateText(moneyPill.transform, "MoneyText", "军饷  ¥0", 29, FlatUi.GoldBright,
            TextAnchor.MiddleLeft, new Vector2(32f, 0f), new Vector2(172f, 56f));

        Image leakPill = FlatUi.CreateFramedSurface(top, "LeakPill", Vector2.zero, new Vector2(202f, 68f),
            new Color(0.070f, 0.148f, 0.106f, 0.97f), new Color(FlatUi.BronzeLine.r, FlatUi.BronzeLine.g, FlatUi.BronzeLine.b, 0.95f), false, true);
        FlatUi.PlaceTopLeft(leakPill.rectTransform, 286f, 24f, new Vector2(202f, 68f));
        Image leakIcon = FlatUi.CreateIcon(leakPill.transform, "LeakIcon", "skull_banner", Vector2.zero, new Vector2(46f, 46f));
        leakIcon.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        leakIcon.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        leakIcon.rectTransform.pivot = new Vector2(0f, 0.5f);
        leakIcon.rectTransform.anchoredPosition = new Vector2(9f, 0f);
        leakIcon.rectTransform.sizeDelta = new Vector2(46f, 46f);
        leakText = FlatUi.CreateText(leakPill.transform, "LeakText", "漏怪  0 / 3", 21, FlatUi.InkSoft,
            TextAnchor.MiddleLeft, new Vector2(29f, 0f), new Vector2(140f, 56f));

        Image difficultyPill = FlatUi.CreateFramedSurface(top, "DifficultyPill", Vector2.zero, new Vector2(168f, 36f),
            new Color(0.060f, 0.130f, 0.094f, 0.90f), new Color(FlatUi.BronzeLine.r, FlatUi.BronzeLine.g, FlatUi.BronzeLine.b, 0.82f), false, false);
        FlatUi.PlaceTopRight(difficultyPill.rectTransform, 32f, 97f, new Vector2(168f, 36f));
        RectTransform difficultyRect = FlatUi.CreateRect("Difficulty", difficultyPill.transform);
        FlatUi.StretchFull(difficultyRect);
        difficultyText = FlatUi.ConfigureText(difficultyRect, "难度 · 简单", 21, FlatUi.InkSoft, TextAnchor.MiddleCenter);
        difficultyText.color = FlatUi.InkSoft;
        Shadow difficultyShadow = difficultyText.gameObject.AddComponent<Shadow>();
        difficultyShadow.effectColor = new Color(0.02f, 0.04f, 0.03f, 0.9f);
        difficultyShadow.effectDistance = new Vector2(1f, -1f);

        noticeRect = FlatUi.CreateRect("NoticePill", top);
        noticeRect.anchorMin = new Vector2(0.5f, 1f);
        noticeRect.anchorMax = new Vector2(0.5f, 1f);
        noticeRect.pivot = new Vector2(0.5f, 1f);
        noticeRect.anchoredPosition = new Vector2(0f, -102f);
        noticeRect.sizeDelta = new Vector2(700f, 46f);
        Image noticeBackground = FlatUi.CreateImage(noticeRect, "Background", new Color(0.035f, 0.08f, 0.056f, 0.96f), true, false);
        FlatUi.StretchFull(noticeBackground.rectTransform);
        FlatUi.AddFrame(noticeRect, new Color(FlatUi.Gold.r, FlatUi.Gold.g, FlatUi.Gold.b, 0.9f), false);
        noticeText = FlatUi.CreateText(noticeRect, "NoticeText", string.Empty, 23, FlatUi.GoldBright,
            TextAnchor.MiddleCenter, Vector2.zero, new Vector2(664f, 40f));
        noticePill = noticeRect.gameObject;
        noticePill.SetActive(false);
    }

    private void OnPauseTopClicked()
    {
        if (pauseMenu == null || gameManager == null || !gameManager.IsPlaying) return;
        pauseMenu.TogglePause();
    }

    private void OnSpeedTopClicked()
    {
        if (pauseMenu == null || gameManager == null || !gameManager.IsPlaying) return;
        pauseMenu.CycleBattleSpeed();
    }

    private void OnSettingsTopClicked()
    {
        if (pauseMenu == null || gameManager == null || !gameManager.IsPlaying) return;
        pauseMenu.ToggleSettings();
    }

    private void OnEarlyStartClicked()
    {
        if (battle == null || !IsBattlePlayingAndActive()) return;
        battle.TryStartWaveEarly();
    }

    // ---------------------------------------------------------------------
    // Global battle skill buttons
    // ---------------------------------------------------------------------

    private void BuildSkillBar(RectTransform root)
    {
        RectTransform bar = FlatUi.Stretch("SkillBar", root);
        fireOilButton = FlatUi.CreateButton(bar, "FireOilButton", "火油", Vector2.zero,
            new Vector2(240f, 50f), 22, FlatButtonStyle.Secondary, OnFireOilClicked);
        FlatUi.PlaceBottomLeft((RectTransform)fireOilButton.transform, 46f, 216f, new Vector2(240f, 50f));
        rockfallButton = FlatUi.CreateButton(bar, "RockfallButton", "落石", Vector2.zero,
            new Vector2(240f, 50f), 22, FlatButtonStyle.Secondary, OnRockfallClicked);
        FlatUi.PlaceBottomLeft((RectTransform)rockfallButton.transform, 296f, 216f, new Vector2(240f, 50f));
    }

    private void HandleSkillHotkeys()
    {
        if (!IsBattlePlayingAndActive()) return;
        if (settingsOverlay != null && settingsOverlay.activeSelf) return;
        if (Input.GetKeyDown(KeyCode.Q)) OnFireOilClicked();
        if (Input.GetKeyDown(KeyCode.E)) OnRockfallClicked();
        if (Input.GetKeyDown(KeyCode.T)) OnEarlyStartClicked();
    }

    private void OnFireOilClicked()
    {
        if (battle == null || !IsBattlePlayingAndActive()) return;
        if (battle.ArmedSkill == BattleSkillKind.FireOil) battle.CancelSkillTargeting(true);
        else battle.TryArmSkill(BattleSkillKind.FireOil);
    }

    private void OnRockfallClicked()
    {
        if (battle == null || !IsBattlePlayingAndActive()) return;
        if (battle.ArmedSkill == BattleSkillKind.Rockfall) battle.CancelSkillTargeting(true);
        else battle.TryArmSkill(BattleSkillKind.Rockfall);
    }

    private void RefreshSkillBar()
    {
        if (battle == null || battle.Content == null) return;
        bool active = IsBattlePlayingAndActive();
        bool fighting = battle.Phase == BattlePhase.Fighting && !battle.ResultResolved;
        bool paused = IsBattlePaused();

        RefreshSkillButton(fireOilButton, BattleSkillKind.FireOil, active, fighting, paused);
        RefreshSkillButton(rockfallButton, BattleSkillKind.Rockfall, active, fighting, paused);
    }

    private void RefreshSkillButton(FlatButtonView view, BattleSkillKind kind, bool active, bool fighting, bool paused)
    {
        if (view == null) return;
        string name = HeroBattleManager.GetSkillDisplayName(kind);
        int cost = battle.GetSkillCost(kind);
        int remaining = kind == BattleSkillKind.FireOil ? battle.FireOilUsesRemaining : battle.RockfallUsesRemaining;
        bool armed = battle.ArmedSkill == kind;
        bool affordable = battle.Money >= cost;
        bool usable = active && fighting && remaining > 0 && affordable;
        bool canPress = active && (armed || usable);
        string label;

        if (armed) label = name + " · 点击地面";
        else if (remaining <= 0) label = name + (kind == BattleSkillKind.FireOil ? " · 本波已用" : " · 本场已用");
        else if (!affordable) label = name + " ¥" + cost + " · 军饷不足";
        else if (paused) label = name + " ¥" + cost + " · 暂停中";
        else if (!fighting) label = name + " ¥" + cost + " · 开战可用";
        else label = name + " ¥" + cost + " · 剩 " + remaining + " 次";

        view.SetLabel(label);
        view.SetStyle(armed ? FlatButtonStyle.Primary : FlatButtonStyle.Secondary);
        view.SetInteractable(canPress);
        if (!canPress)
            view.label.color = FlatUi.InkMuted;
        else if (armed)
            view.label.color = FlatUi.DarkInk;
        else
            view.label.color = FlatUi.Ink;
    }

    private void OnRestartTopClicked()
    {
        ClearPausedStateForSceneChange();
        if (gameManager != null) gameManager.OnButtonRetry();
        else SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    private void OnMenuTopClicked()
    {
        ClearPausedStateForSceneChange();
        SceneManager.LoadScene("MainMenu");
    }

    private void ClearPausedStateForSceneChange()
    {
        if (pauseMenu != null && pauseMenu.IsScenePaused) pauseMenu.TogglePause();
        Time.timeScale = 1f;
    }

    private void RefreshTopBar()
    {
        bool manualPause = gameManager.IsPlaying && pauseMenu != null && pauseMenu.IsManualPaused;
        if (topSpeedButton != null)
        {
            int speed = pauseMenu != null ? pauseMenu.SpeedMultiplier : 1;
            topSpeedButton.SetLabel("加速 ×" + speed);
            topSpeedButton.SetStyle(speed > 1 ? FlatButtonStyle.Primary : FlatButtonStyle.Secondary);
        }

        if (topPauseButton != null)
        {
            topPauseButton.SetLabel(pauseMenu != null && pauseMenu.IsManualPaused ? "继续" : "暂停");
            topPauseButton.SetStyle(manualPause ? FlatButtonStyle.Primary : FlatButtonStyle.Secondary);
        }

        bool canStartEarly = gameManager.IsPlaying && !IsBattlePaused() &&
                             battle.Phase == BattlePhase.Preparing;
        if (earlyStartButton != null)
        {
            if (earlyStartButton.gameObject.activeSelf != canStartEarly)
                earlyStartButton.gameObject.SetActive(canStartEarly);
            if (canStartEarly)
                earlyStartButton.SetLabel("提前开战  +" + battle.GetEarlyStartBonus());
        }
        if (noticeRect != null)
            noticeRect.anchoredPosition = new Vector2(0f, canStartEarly ? -160f : -102f);

        string notice = battle.LastNotice ?? string.Empty;
        bool showNotice = gameManager.IsPlaying && notice.Length > 0 &&
                          Time.unscaledTime - battle.LastNoticeUnscaledTime <= 2.2f;
        if (noticePill.activeSelf != showNotice)
            noticePill.SetActive(showNotice);
        if (showNotice)
            noticeText.text = notice;

        int currentMoney = battle.Money;
        if (lastMoney >= 0 && currentMoney < lastMoney)
            moneyPulse = 0.32f;
        lastMoney = currentMoney;
        moneyText.text = "军饷  ¥" + currentMoney;
        moneyPulse = Mathf.Max(0f, moneyPulse - Time.unscaledDeltaTime);
        moneyText.color = Color.Lerp(FlatUi.GoldBright, FlatUi.Ink, Mathf.Clamp01(moneyPulse / 0.32f));

        bool oneLeakDefeat = battle.LeakLimit <= 0;
        leakText.text = oneLeakDefeat
            ? "漏怪  " + battle.Leaked + " · 一漏即败"
            : "漏怪  " + battle.Leaked + " / " + battle.LeakLimit;
        int leakFontSize = oneLeakDefeat ? 16 : 21;
        if (leakText.fontSize != leakFontSize)
            leakText.fontSize = leakFontSize;
        bool leakDanger = oneLeakDefeat
            ? battle.Leaked > 0
            : battle.Leaked >= battle.LeakLimit;
        leakText.color = leakDanger
            ? FlatUi.DangerSoft
            : FlatUi.InkSoft;
        if (battle.Difficulty != null)
            difficultyText.text = "难度 · " + battle.Difficulty.displayName;

        waveText.color = manualPause ? FlatUi.GoldBright : FlatUi.Ink;
        if (manualPause)
        {
            waveText.text = "已暂停 · 视角可自由移动";
        }
        else if (!gameManager.IsPlaying)
        {
            if (battle.IsEndless)
                waveText.text = "无尽止步 · 最高 " + battle.BestEndlessWave + " 波";
            else
                waveText.text = gameManager.State == GameOutcome.Victory ? "全部敌潮已击退" : "防线失守";
        }
        else if (battle.IsArmyOrderChoiceOpen)
        {
            waveText.text = "军令待选 · 选择后继续";
            waveText.color = FlatUi.GoldBright;
        }
        else if (battle.Phase == BattlePhase.Preparing)
        {
            int seconds = Mathf.CeilToInt(battle.PhaseTimeRemaining);
            waveText.text = battle.WavesCleared == 0
                ? "准备迎战 · 首波将在 " + seconds + " 秒后抵达"
                : "第 " + battle.CurrentWave + " 波准备中 · " + seconds + " 秒后抵达";
        }
        else
        {
            waveText.text = battle.IsEndless
                ? "第 " + battle.CurrentWave + " 波 · 场上敌人 " + battle.AliveEnemies +
                  " · 最高 " + battle.BestEndlessWave
                : "第 " + battle.CurrentWave + " / " + battle.TotalWaves +
                  " 波 · 场上敌人 " + battle.AliveEnemies;
        }
    }

    // ---------------------------------------------------------------------
    // Bottom dock, hero cards and info area
    // ---------------------------------------------------------------------

    private void BuildDock(RectTransform root)
    {
        RectTransform dock = FlatUi.CreateRect("HeroDock", root);
        dock.anchorMin = new Vector2(0.5f, 0f);
        dock.anchorMax = new Vector2(0.5f, 0f);
        dock.pivot = new Vector2(0.5f, 0f);
        dock.anchoredPosition = new Vector2(0f, 16f);
        dock.sizeDelta = new Vector2(1828f, 186f);
        dockRect = dock;
        Image dockBackground = FlatUi.CreateImage(dock, "Background", new Color(0.063f, 0.137f, 0.098f, 0.975f), true, true);
        FlatUi.StretchFull(dockBackground.rectTransform);
        FlatUi.AddFrame(dock, new Color(FlatUi.Gold.r, FlatUi.Gold.g, FlatUi.Gold.b, 0.78f), true);

        if (battle.Content != null)
        {
            for (int i = 0; i < 6; i++)
            {
                HeroDefinition def = battle.Content.GetHero((HeroKind)i);
                if (def != null)
                    AddCard(dock, i, new Vector2(-790f + i * 232f, 0f), def);
            }
        }

        Image separator = FlatUi.CreateImage(dock, "Separator", new Color(FlatUi.Gold.r, FlatUi.Gold.g, FlatUi.Gold.b, 0.28f), false, false);
        FlatUi.PlaceCenter(separator.rectTransform, new Vector2(504f, 0f), new Vector2(2f, 146f));

        infoTitle = FlatUi.CreateText(dock, "InfoTitle", "选择英雄", 28, FlatUi.Ink,
            TextAnchor.MiddleLeft, new Vector2(704f, 52f), new Vector2(388f, 36f));
        infoHint = FlatUi.CreateText(dock, "InfoHint", "点击下方英雄卡，再点布防格。", 20, FlatUi.InkSoft,
            TextAnchor.MiddleLeft, new Vector2(704f, 12f), new Vector2(388f, 40f), true, 1.05f);
        infoTip = FlatUi.CreateText(dock, "InfoTip", string.Empty, 18, FlatUi.InkMuted,
            TextAnchor.MiddleLeft, new Vector2(704f, -44f), new Vector2(388f, 48f), true, 1.05f);
    }

    private void BuildPlacementConfirm(RectTransform root)
    {
        placementRoot = FlatUi.CreateRect("PlacementConfirm", root);
        placementRoot.anchorMin = new Vector2(0.5f, 0.5f);
        placementRoot.anchorMax = new Vector2(0.5f, 0.5f);
        placementRoot.pivot = new Vector2(0.5f, 0.5f);
        placementRoot.anchoredPosition = Vector2.zero;
        placementRoot.sizeDelta = new Vector2(148f, 64f);
        Image background = FlatUi.CreateImage(placementRoot, "Background", FlatUi.GreenDock, true, true);
        FlatUi.StretchFull(background.rectTransform);
        background.color = new Color(0.063f, 0.137f, 0.098f, 0.97f);
        FlatUi.AddFrame(placementRoot, new Color(FlatUi.Gold.r, FlatUi.Gold.g, FlatUi.Gold.b, 0.85f), false);

        cancelPlacementButton = CreateConfirmButton(placementRoot, "CancelPlacementButton", "×",
            FlatUi.Hex("8F493D"), new Vector2(-34f, 0f), OnCancelPlacement);
        confirmPlacementButton = CreateConfirmButton(placementRoot, "ConfirmPlacementButton", "✓",
            FlatUi.Hex("3F7454"), new Vector2(34f, 0f), OnConfirmPlacement);
        placementRoot.gameObject.SetActive(false);
    }

    private Button CreateConfirmButton(Transform parent, string name, string symbol, Color background,
        Vector2 position, System.Action action)
    {
        Image image = FlatUi.CreateImage(parent, name, background, true, true);
        FlatUi.PlaceCenter(image.rectTransform, position, new Vector2(56f, 48f));
        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(0.92f, 0.92f, 0.92f, 1f);
        colors.pressedColor = new Color(0.78f, 0.78f, 0.78f, 1f);
        colors.selectedColor = Color.white;
        colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => action());
        image.gameObject.AddComponent<UiSoundTrigger>();

        Text label = FlatUi.CreateText(image.transform, "Symbol", symbol, 36, FlatUi.Ink,
            TextAnchor.MiddleCenter, Vector2.zero, new Vector2(52f, 44f));
        label.raycastTarget = false;
        return button;
    }

    private void OnCancelPlacement()
    {
        if (battle != null) battle.CancelPendingPlacement();
    }

    private void OnConfirmPlacement()
    {
        if (battle != null) battle.ConfirmPendingPlacement();
    }

    private void RefreshPlacementConfirm()
    {
        bool show = IsBattlePlayingAndActive() && battle != null && worldCamera != null &&
                    battle.PendingCube != null && battle.ArmedKind.HasValue;
        if (show)
        {
            Vector3 world = battle.PendingCube.transform.position + Vector3.up * 0.25f;
            Vector3 screen = worldCamera.WorldToScreenPoint(world);
            show = screen.z > 0f;
            if (show)
            {
                Camera eventCamera = null;
                if (canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                    eventCamera = canvas.worldCamera != null ? canvas.worldCamera : worldCamera;
                Vector2 local;
                show = RectTransformUtility.ScreenPointToLocalPointInRectangle(worldLayer, screen, eventCamera, out local);
                if (show)
                {
                    // 按钮落在候选地块的下方，避开顶栏与底部英雄栏；屏幕边缘则向内夹取。
                    local.x = Mathf.Clamp(local.x, -820f, 820f);
                    local.y = Mathf.Clamp(local.y - 54f, -268f, 390f);
                    placementRoot.anchoredPosition = local;
                }
            }
        }
        if (placementRoot.gameObject.activeSelf != show)
            placementRoot.gameObject.SetActive(show);
    }

    private void AddCard(Transform dock, int index, Vector2 position, HeroDefinition def)
    {
        Image background = FlatUi.CreateImage(dock, "HeroCard_" + index, Color.white, true, true);
        if (FlatUi.StoneSecondarySprite != null)
        {
            background.sprite = FlatUi.StoneSecondarySprite;
            background.type = Image.Type.Sliced;
            background.fillCenter = true;
            background.pixelsPerUnitMultiplier = 1f;
        }
        FlatUi.PlaceCenter(background.rectTransform, position, new Vector2(220f, 150f));

        Button button = background.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        button.transition = Selectable.Transition.ColorTint;
        button.colors = FlatUi.ColorsForStyle(FlatButtonStyle.Secondary);
        button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
        HeroKind kind = def.kind;
        button.onClick.AddListener(() => OnCardClicked(kind));
        background.gameObject.AddComponent<UiSoundTrigger>();

        Image badge = FlatUi.CreateImage(background.transform, "Badge", new Color(0.03f, 0.075f, 0.05f, 0.9f), true, false);
        FlatUi.PlaceCenter(badge.rectTransform, new Vector2(-72f, 22f), new Vector2(44f, 44f));
        Text glyph = FlatUi.CreateText(badge.transform, "Glyph", def.glyph, 28, Color.Lerp(def.accent, FlatUi.Ink, 0.12f),
            TextAnchor.MiddleCenter, Vector2.zero, new Vector2(42f, 42f));

        Text nameText = FlatUi.CreateText(background.transform, "Name", def.displayName, 26, FlatUi.Ink,
            TextAnchor.MiddleLeft, new Vector2(-8f, 34f), new Vector2(72f, 34f));
        Text priceText = FlatUi.CreateText(background.transform, "Price", "¥" + def.cost, 24, FlatUi.GoldBright,
            TextAnchor.MiddleRight, new Vector2(61f, 34f), new Vector2(64f, 32f));
        Text roleText = FlatUi.CreateText(background.transform, "Role", def.tagline, 17, FlatUi.InkSoft,
            TextAnchor.MiddleLeft, new Vector2(0f, 9f), new Vector2(88f, 24f));
        Text statusText = FlatUi.CreateText(background.transform, "Status", "可部署", 17, FlatUi.InkSoft,
            TextAnchor.MiddleCenter, new Vector2(0f, -51f), new Vector2(200f, 26f));

        cards.Add(new HeroCardView
        {
            definition = def,
            background = background,
            badge = badge,
            glyph = glyph,
            nameText = nameText,
            roleText = roleText,
            priceText = priceText,
            statusText = statusText,
            button = button
        });
    }

    private void OnCardClicked(HeroKind kind)
    {
        if (battle != null) battle.OnHeroCardClicked(kind);
    }

    private void RefreshCards()
    {
        bool active = IsBattlePlayingAndActive();
        int deployedCount = battle.DeployedHeroCount;
        int maxDeployed = HeroBattleManager.MaxDeployedHeroes;
        bool rosterFull = deployedCount >= maxDeployed;
        for (int i = 0; i < cards.Count; i++)
        {
            HeroCardView card = cards[i];
            HeroKind kind = card.definition.kind;
            bool armed = battle.ArmedKind.HasValue && battle.ArmedKind.Value == kind;
            HeroUnit selected = battle.SelectedHero;
            bool isSelected = selected != null && selected.IsAlive && selected.Definition.kind == kind;
            bool isActive = armed || isSelected;
            bool deployed = battle.GetUnit(kind) != null;
            float cooldown = battle.GetCooldownRemaining(kind);
            bool affordable = battle.Money >= card.definition.cost;
            bool rosterBlocked = rosterFull && !deployed;

            card.button.interactable = active && !rosterBlocked;
            card.button.colors = FlatUi.ColorsForStyle(isActive ? FlatButtonStyle.Primary : FlatButtonStyle.Secondary);
            Sprite cardSprite = isActive
                ? (FlatUi.ParchmentSprite ?? FlatUi.StonePrimarySprite ?? FlatUi.RoundedSprite)
                : (FlatUi.StoneSecondarySprite ?? FlatUi.RoundedSprite);
            card.background.sprite = cardSprite;
            card.background.type = Image.Type.Sliced;
            card.background.fillCenter = true;
            card.background.pixelsPerUnitMultiplier = 1f;
            card.background.color = Color.white;

            Color main = isActive ? FlatUi.DarkInk : (rosterBlocked ? FlatUi.InkMuted : FlatUi.Ink);
            Color soft = isActive ? FlatUi.DarkSoft : (rosterBlocked ? FlatUi.InkMuted : FlatUi.InkSoft);
            card.nameText.color = main;
            card.roleText.color = soft;
            card.glyph.color = isActive
                ? Color.Lerp(card.definition.accent, FlatUi.Ink, 0.55f)
                : (rosterBlocked ? new Color(card.definition.accent.r, card.definition.accent.g, card.definition.accent.b, 0.42f) : card.definition.accent);
            card.badge.color = isActive
                ? new Color(0.035f, 0.085f, 0.060f, 0.95f)
                : new Color(0.030f, 0.075f, 0.050f, rosterBlocked ? 0.65f : 0.90f);

            if (deployed)
            {
                card.statusText.text = isSelected ? "已选中 · 再点取消" : "已部署 · 点击选择";
                card.statusText.color = isActive ? FlatUi.DarkInk : FlatUi.Ink;
                card.priceText.color = isActive ? FlatUi.DarkInk : FlatUi.GoldBright;
            }
            else if (cooldown > 0.01f)
            {
                card.statusText.text = "冷却 " + cooldown.ToString("0.0") + " 秒";
                card.statusText.color = isActive ? FlatUi.DarkInk : FlatUi.GoldBright;
                card.priceText.color = isActive ? FlatUi.DarkInk : FlatUi.GoldBright;
            }
            else if (rosterBlocked)
            {
                card.statusText.text = "阵容已满 · 先退下一人";
                card.statusText.color = FlatUi.InkMuted;
                card.priceText.color = FlatUi.InkMuted;
            }
            else if (!affordable)
            {
                card.statusText.text = "军饷不足 · 差 ¥" + (card.definition.cost - battle.Money);
                card.statusText.color = isActive ? FlatUi.DangerDark : FlatUi.DangerSoft;
                card.priceText.color = isActive ? FlatUi.DarkInk : FlatUi.DangerSoft;
            }
            else
            {
                card.statusText.text = armed ? "点击布防格部署" : "可部署 · 点击选择";
                card.statusText.color = soft;
                card.priceText.color = isActive ? FlatUi.DarkInk : FlatUi.GoldBright;
            }
        }
    }

    private void RefreshInfo()
    {
        if (battle.ArmedSkill != BattleSkillKind.None && battle.Content != null)
        {
            if (battle.ArmedSkill == BattleSkillKind.FireOil)
            {
                infoTitle.text = "火油 · 选择落点";
                infoHint.text = "左键点击任意地面释放，右键或 Esc 取消。";
                infoTip.text = "每波限 1 次 · 当前波剩 " + battle.FireOilUsesRemaining +
                               " 次 · 2.6 格持续灼烧";
            }
            else
            {
                infoTitle.text = "落石 · 选择落点";
                infoHint.text = "左键点击任意地面释放，右键或 Esc 取消。";
                infoTip.text = "每场限 1 次 · 本场剩 " + battle.RockfallUsesRemaining +
                               " 次 · 3 格伤害与 1.8 秒眩晕";
            }
            infoHint.color = FlatUi.GoldBright;
            return;
        }

        HeroUnit selected = battle.SelectedHero;
        if (selected != null && selected.IsAlive)
        {
            HeroDefinition def = selected.Definition;
            infoTitle.text = def.displayName + (selected.IsMaxLevel ? " · 精锐" : " · 基础");
            if (selected.IsStunned)
            {
                infoHint.text = "眩晕中 · 还剩 " + selected.StunRemaining.ToString("0.0") + " 秒";
                infoHint.color = FlatUi.GoldBright;
                infoTip.text = def.specialText;
                return;
            }
            infoHint.text = battle.IsTowerWallRanged(def.kind, selected.Host)
                ? "高台视野生效 · 有效射程已覆盖道路。"
                : "点击右侧面板可升级或退下。";
            infoHint.color = FlatUi.InkSoft;
            infoTip.text = def.specialText;
            return;
        }

        if (battle.PendingCube != null && battle.ArmedKind.HasValue && battle.Content != null)
        {
            HeroDefinition pendingDef = battle.Content.GetHero(battle.ArmedKind.Value);
            if (pendingDef != null)
            {
                infoTitle.text = "确认部署 · " + pendingDef.displayName;
                infoHint.text = "位置已选好：点 ✓ 确认部署，点 × 取消。";
                infoHint.color = FlatUi.GoldBright;
                infoTip.text = battle.IsTowerWallRanged(pendingDef.kind, battle.PendingCube)
                    ? "高台视野生效 · 确认前不扣军饷"
                    : "确认前不扣军饷 · 再次点击其他地块可改选位置";
                return;
            }
        }

        if (battle.ArmedKind.HasValue && battle.Content != null)
        {
            HeroDefinition def = battle.Content.GetHero(battle.ArmedKind.Value);
            if (def != null)
            {
                infoTitle.text = "部署 · " + def.displayName;
                infoHint.text = def.role == HeroRole.Melee
                    ? "点击石路或草地上的空位部署。"
                    : "点击塔墙或草地上的空位部署。";
                infoHint.color = FlatUi.InkSoft;
                infoTip.text = "最多上阵 " + HeroBattleManager.MaxDeployedHeroes + " 人 · 当前已上阵 " +
                                battle.DeployedHeroCount + " 人";
                return;
            }
        }

        infoTitle.text = "选择英雄";
        infoHint.text = "已上阵 " + battle.DeployedHeroCount + " / " + HeroBattleManager.MaxDeployedHeroes +
                        " · 点击下方英雄卡，再点布防格。";
        infoHint.color = FlatUi.InkSoft;
        infoTip.text = rosterFullAtHud()
            ? "最多上阵 " + HeroBattleManager.MaxDeployedHeroes + " 人；先选中场上英雄并点“退下”，才能换人。"
            : "最多上阵 " + HeroBattleManager.MaxDeployedHeroes + " 人 · 主动退下返还 " +
              (battle.Content != null ? battle.Content.retreatRefundPercent : 0) + "% 投资";
    }

    private bool rosterFullAtHud()
    {
        return battle != null && battle.IsRosterFull;
    }

    // ---------------------------------------------------------------------
    // Selected hero upgrade / retreat card
    // ---------------------------------------------------------------------

    private void BuildUpgradeCard(RectTransform root)
    {
        upgradeRoot = FlatUi.CreateRect("UpgradeCard", root);
        upgradeRoot.anchorMin = new Vector2(1f, 0f);
        upgradeRoot.anchorMax = new Vector2(1f, 0f);
        upgradeRoot.pivot = new Vector2(1f, 0f);
        upgradeRoot.anchoredPosition = new Vector2(-28f, 214f);
        upgradeRoot.sizeDelta = new Vector2(436f, 300f);
        Image background = FlatUi.CreateImage(upgradeRoot, "Background", new Color(0.063f, 0.14f, 0.10f, 0.975f), true, true);
        FlatUi.StretchFull(background.rectTransform);
        FlatUi.AddFrame(upgradeRoot, new Color(FlatUi.Gold.r, FlatUi.Gold.g, FlatUi.Gold.b, 0.84f), true);

        FlatUi.CreateText(upgradeRoot, "Eyebrow", "英 雄 管 理", 20, FlatUi.Gold,
            TextAnchor.MiddleLeft, new Vector2(-125f, 118f), new Vector2(180f, 28f));
        FlatButtonView close = FlatUi.CreateButton(upgradeRoot, "Close", "关闭", Vector2.zero, new Vector2(88f, 42f), 21,
            FlatButtonStyle.Ghost, () =>
            {
                if (battle != null) battle.ClearSelection();
            });
        FlatUi.PlaceTopRight((RectTransform)close.transform, 10f, 10f, new Vector2(88f, 42f));

        upgradeName = FlatUi.CreateText(upgradeRoot, "Name", "英雄", 38, FlatUi.Ink,
            TextAnchor.MiddleLeft, new Vector2(-18f, 78f), new Vector2(360f, 50f));
        upgradeMeta = FlatUi.CreateText(upgradeRoot, "Meta", string.Empty, 24, FlatUi.InkMuted,
            TextAnchor.MiddleLeft, new Vector2(0f, 30f), new Vector2(392f, 32f));

        upgradeButton = FlatUi.CreateButton(upgradeRoot, "Upgrade", "升级", new Vector2(0f, -28f), new Vector2(392f, 56f), 29,
            FlatButtonStyle.Primary, OnUpgradeClicked);
        retreatButton = FlatUi.CreateButton(upgradeRoot, "Retreat", "退下", new Vector2(0f, -90f), new Vector2(392f, 52f), 24,
            FlatButtonStyle.Secondary, OnRetreatClicked);

        upgradeRoot.gameObject.SetActive(false);
    }

    private void RefreshUpgradeCard()
    {
        HeroUnit unit = battle.SelectedHero;
        bool show = IsBattlePlayingAndActive() && battle.ArmedSkill == BattleSkillKind.None &&
                    unit != null && unit.IsAlive;
        if (upgradeRoot.gameObject.activeSelf != show)
        {
            upgradeRoot.gameObject.SetActive(show);
            upgradeSignature = string.Empty;
        }
        if (!show) return;

        string signature = unit.GetInstanceID() + "|" + unit.Level + "|" + battle.Money + "|" +
                           Mathf.RoundToInt(unit.CurrentHp) + "|" + Mathf.RoundToInt(unit.MaxHp);
        if (signature == upgradeSignature) return;
        upgradeSignature = signature;

        HeroDefinition def = unit.Definition;
        bool maxed = unit.IsMaxLevel;

        upgradeName.text = def.displayName;
        upgradeMeta.text = maxed ? "已升级" : "未升级";
        upgradeMeta.color = maxed ? FlatUi.GoldBright : FlatUi.InkSoft;
        int refund = battle.GetRefund(unit);

        if (maxed)
        {
            upgradeButton.SetLabel("已升级");
            upgradeButton.SetStyle(FlatButtonStyle.Secondary);
            upgradeButton.SetInteractable(false);
        }
        else
        {
            bool affordable = battle.Money >= def.upgradeCost;
            upgradeButton.SetLabel(affordable ? "升级  ¥" + def.upgradeCost : "军饷不足 · ¥" + def.upgradeCost);
            upgradeButton.SetStyle(affordable ? FlatButtonStyle.Primary : FlatButtonStyle.Secondary);
            upgradeButton.SetInteractable(affordable);
        }

        retreatButton.SetLabel("退下返 ¥" + refund + " · 冷却 8秒");
        retreatButton.SetStyle(FlatButtonStyle.Secondary);
        retreatButton.SetInteractable(IsBattlePlayingAndActive());
    }

    private void OnUpgradeClicked()
    {
        if (battle != null) battle.TryUpgradeSelected();
        upgradeSignature = string.Empty;
    }

    private void OnRetreatClicked()
    {
        if (battle != null) battle.TryRetreatSelected();
        upgradeSignature = string.Empty;
    }

    // ---------------------------------------------------------------------
    // World-space health bars (projected into the screen-space HUD)
    // ---------------------------------------------------------------------

    private void RefreshWorldBars()
    {
        bool playing = gameManager.IsPlaying && worldCamera != null;
        RefreshHeroBars(playing);
        RefreshEnemyBars(playing);
    }

    private void RefreshHeroBars(bool playing)
    {
        IReadOnlyList<HeroUnit> all = HeroUnit.All;
        for (int i = 0; i < all.Count; i++)
        {
            HeroUnit unit = all[i];
            if (unit == null || !unit.IsAlive) continue;
            WorldBarView view;
            if (!heroBars.TryGetValue(unit, out view))
            {
                view = CreateHeroBar(unit);
                heroBars.Add(unit, view);
            }
            if (!PlaceWorldBar(view, unit.HealthBarAnchor, playing)) continue;
            float frac = Mathf.Clamp01(unit.CurrentHp / Mathf.Max(1f, unit.MaxHp));
            view.fill.rectTransform.sizeDelta = new Vector2(Mathf.Max(0f, view.fillWidth * frac), 6f);
            view.fill.color = unit.Definition.accent;
            view.label.text = unit.Definition.displayName + (unit.IsMaxLevel ? " · 精锐" : string.Empty);
            view.label.color = unit.IsMaxLevel ? FlatUi.GoldBright : FlatUi.Ink;
        }

        staleHeroBars.Clear();
        foreach (KeyValuePair<HeroUnit, WorldBarView> pair in heroBars)
        {
            if (pair.Key == null || !pair.Key.IsAlive) staleHeroBars.Add(pair.Key);
        }
        for (int i = 0; i < staleHeroBars.Count; i++)
        {
            HeroUnit key = staleHeroBars[i];
            if (heroBars.TryGetValue(key, out WorldBarView stale))
            {
                if (stale.root != null) Destroy(stale.root.gameObject);
                heroBars.Remove(key);
            }
        }
    }

    private WorldBarView CreateHeroBar(HeroUnit unit)
    {
        RectTransform root = FlatUi.CreateRect("HeroWorldBar_" + unit.Definition.kind, worldLayer);
        FlatUi.PlaceCenter(root, Vector2.zero, new Vector2(112f, 38f));
        Text label = FlatUi.CreateText(root, "Label", unit.Definition.displayName, 18, FlatUi.Ink,
            TextAnchor.MiddleCenter, new Vector2(0f, 10f), new Vector2(110f, 24f));
        Image bar = FlatUi.CreateImage(root, "Bar", new Color(0.028f, 0.062f, 0.043f, 0.95f), true, false);
        FlatUi.PlaceCenter(bar.rectTransform, new Vector2(0f, -10f), new Vector2(84f, 10f));
        Image fill = FlatUi.CreateImage(bar.transform, "Fill", unit.Definition.accent, false, false);
        fill.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        fill.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        fill.rectTransform.pivot = new Vector2(0f, 0.5f);
        fill.rectTransform.anchoredPosition = new Vector2(2f, 0f);
        fill.rectTransform.sizeDelta = new Vector2(80f, 6f);
        return new WorldBarView { root = root, fill = fill, label = label, fillWidth = 80f };
    }

    private void RefreshEnemyBars(bool playing)
    {
        IReadOnlyList<Enemy> all = Enemy.All;
        for (int i = 0; i < all.Count; i++)
        {
            Enemy enemy = all[i];
            if (enemy == null || !enemy.IsAlive) continue;
            WorldBarView view;
            if (!enemyBars.TryGetValue(enemy, out view))
            {
                view = CreateEnemyBar(enemy);
                enemyBars.Add(enemy, view);
            }
            if (!PlaceWorldBar(view, enemy.HealthBarAnchor, playing)) continue;
            float frac = Mathf.Clamp01(enemy.CurrentHp / Mathf.Max(1f, enemy.MaxHp));
            view.fill.rectTransform.sizeDelta = new Vector2(Mathf.Max(0f, view.fillWidth * frac), 6f);
            if (enemy.IsStunned)
            {
                view.label.text = enemy.DisplayName + " · 眩晕";
                view.label.color = FlatUi.Hex("BFDDF7");
            }
            else if (enemy.IsBurning)
            {
                view.label.text = enemy.DisplayName + " · 灼烧";
                view.label.color = FlatUi.Hex("FFB069");
            }
            else
            {
                view.label.text = enemy.DisplayName;
                view.label.color = FlatUi.Ink;
            }
        }

        staleEnemyBars.Clear();
        foreach (KeyValuePair<Enemy, WorldBarView> pair in enemyBars)
        {
            if (pair.Key == null || !pair.Key.IsAlive) staleEnemyBars.Add(pair.Key);
        }
        for (int i = 0; i < staleEnemyBars.Count; i++)
        {
            Enemy key = staleEnemyBars[i];
            if (enemyBars.TryGetValue(key, out WorldBarView stale))
            {
                if (stale.root != null) Destroy(stale.root.gameObject);
                enemyBars.Remove(key);
            }
        }
    }

    private WorldBarView CreateEnemyBar(Enemy enemy)
    {
        RectTransform root = FlatUi.CreateRect("EnemyWorldBar", worldLayer);
        FlatUi.PlaceCenter(root, Vector2.zero, new Vector2(120f, 38f));
        Text label = FlatUi.CreateText(root, "Label", enemy.DisplayName, 18, FlatUi.Ink,
            TextAnchor.MiddleCenter, new Vector2(0f, 10f), new Vector2(232f, 24f));
        Image bar = FlatUi.CreateImage(root, "Bar", new Color(0.028f, 0.062f, 0.043f, 0.95f), true, false);
        FlatUi.PlaceCenter(bar.rectTransform, new Vector2(0f, -10f), new Vector2(84f, 10f));
        Image fill = FlatUi.CreateImage(bar.transform, "Fill", FlatUi.Danger, false, false);
        fill.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        fill.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        fill.rectTransform.pivot = new Vector2(0f, 0.5f);
        fill.rectTransform.anchoredPosition = new Vector2(2f, 0f);
        fill.rectTransform.sizeDelta = new Vector2(80f, 6f);
        return new WorldBarView { root = root, fill = fill, label = label, fillWidth = 80f };
    }

    private bool PlaceWorldBar(WorldBarView view, Vector3 worldPosition, bool playing)
    {
        if (view == null || view.root == null) return false;
        bool visible = playing;
        Vector2 local = Vector2.zero;
        if (visible)
        {
            Vector3 screen = worldCamera.WorldToScreenPoint(worldPosition);
            if (screen.z <= 0f || screen.x < -40f || screen.x > Screen.width + 40f ||
                screen.y < -40f || screen.y > Screen.height + 40f)
            {
                visible = false;
            }
            else
            {
                Camera eventCamera = null;
                if (canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                    eventCamera = canvas.worldCamera != null ? canvas.worldCamera : worldCamera;
                visible = RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    worldLayer, screen, eventCamera, out local);
            }
        }
        if (view.root.gameObject.activeSelf != visible)
            view.root.gameObject.SetActive(visible);
        if (visible) view.root.anchoredPosition = local;
        return visible;
    }

    // ---------------------------------------------------------------------
    // Pause / settings / result overlays
    // ---------------------------------------------------------------------

    private RectTransform BuildOverlayRoot(RectTransform root, string name, Color dimColor)
    {
        RectTransform overlay = FlatUi.Stretch(name, root);
        Image dim = overlay.gameObject.AddComponent<Image>();
        dim.color = dimColor;
        dim.raycastTarget = true;
        overlay.gameObject.SetActive(false);
        return overlay;
    }

    private void BuildSettingsOverlay(RectTransform root)
    {
        RectTransform overlay = BuildOverlayRoot(root, "SettingsOverlay", new Color(0.018f, 0.036f, 0.026f, 0.88f));
        Image panel = FlatUi.CreateFramedSurface(overlay, "Panel", Vector2.zero, new Vector2(1160f, 620f),
            FlatUi.ForestPanel, FlatUi.Gold, true, true);

        FlatUi.CreateIcon(panel.transform, "SettingsIcon", "watchtower", new Vector2(0f, 250f), new Vector2(64f, 64f));
        FlatUi.CreateText(panel.transform, "Title", "设置", 58, FlatUi.Ink,
            TextAnchor.MiddleCenter, new Vector2(0f, 178f), new Vector2(700f, 68f));
        FlatUi.CreateText(panel.transform, "Subtitle", "更改会立即生效并保存。", 24, FlatUi.InkSoft,
            TextAnchor.MiddleCenter, new Vector2(0f, 128f), new Vector2(700f, 38f));

        FlatUi.CreateText(panel.transform, "VolumeTitle", "主音量", 36, FlatUi.Ink,
            TextAnchor.MiddleLeft, new Vector2(-360f, 68f), new Vector2(360f, 50f));
        settingsVolumeValue = FlatUi.CreateText(panel.transform, "VolumeValue", string.Empty, 30, FlatUi.GoldBright,
            TextAnchor.MiddleRight, new Vector2(390f, 68f), new Vector2(180f, 48f));
        settingsVolumeSlider = FlatUi.CreateSlider(panel.transform, "VolumeSlider", new Vector2(0f, 18f), new Vector2(880f, 56f),
            0f, 1f, GameSettings.MasterVolume, OnSettingsVolumeChanged);

        FlatUi.CreateText(panel.transform, "SensitivityTitle", "视角灵敏度", 36, FlatUi.Ink,
            TextAnchor.MiddleLeft, new Vector2(-360f, -48f), new Vector2(360f, 50f));
        settingsSensitivityValue = FlatUi.CreateText(panel.transform, "SensitivityValue", string.Empty, 30, FlatUi.GoldBright,
            TextAnchor.MiddleRight, new Vector2(390f, -48f), new Vector2(180f, 48f));
        settingsSensitivitySlider = FlatUi.CreateSlider(panel.transform, "SensitivitySlider", new Vector2(0f, -98f), new Vector2(880f, 56f),
            0.35f, 2f, GameSettings.CameraSensitivity, OnSettingsSensitivityChanged);

        FlatUi.CreateButton(panel.transform, "Defaults", "恢复默认", new Vector2(-190f, -170f), new Vector2(260f, 64f), 29,
            FlatButtonStyle.Secondary, OnSettingsDefaults);
        FlatUi.CreateButton(panel.transform, "Done", "完成", new Vector2(220f, -170f), new Vector2(340f, 72f), 34,
            FlatButtonStyle.Primary, OnSettingsDone);
        FlatUi.CreateText(panel.transform, "Hint", "Esc 关闭设置 · 修改会自动保存", 20, FlatUi.InkMuted,
            TextAnchor.MiddleCenter, new Vector2(0f, -236f), new Vector2(800f, 32f));

        settingsOverlay = overlay.gameObject;
        RefreshSettingsControls();
    }

    private void OnSettingsVolumeChanged(float value)
    {
        GameSettings.MasterVolume = value;
        if (settingsVolumeValue != null)
            settingsVolumeValue.text = Mathf.RoundToInt(value * 100f) + "%";
    }

    private void OnSettingsSensitivityChanged(float value)
    {
        GameSettings.CameraSensitivity = value;
        if (settingsSensitivityValue != null)
            settingsSensitivityValue.text = value.ToString("0.00") + "×";
    }

    private void OnSettingsDefaults()
    {
        GameSettings.MasterVolume = 0.8f;
        GameSettings.CameraSensitivity = 1f;
        RefreshSettingsControls();
    }

    private void OnSettingsDone()
    {
        if (pauseMenu != null) pauseMenu.CloseSettings();
        PlayerPrefs.Save();
    }

    private void RefreshSettingsControls()
    {
        if (settingsVolumeSlider != null)
            settingsVolumeSlider.SetValueWithoutNotify(GameSettings.MasterVolume);
        if (settingsSensitivitySlider != null)
            settingsSensitivitySlider.SetValueWithoutNotify(GameSettings.CameraSensitivity);
        if (settingsVolumeValue != null)
            settingsVolumeValue.text = Mathf.RoundToInt(GameSettings.MasterVolume * 100f) + "%";
        if (settingsSensitivityValue != null)
            settingsSensitivityValue.text = GameSettings.CameraSensitivity.ToString("0.00") + "×";
    }

    private void BuildArmyOrderOverlay(RectTransform root)
    {
        RectTransform overlay = BuildOverlayRoot(root, "ArmyOrderOverlay", new Color(0.014f, 0.031f, 0.022f, 0.90f));
        Image panel = FlatUi.CreateFramedSurface(overlay, "Panel", Vector2.zero, new Vector2(1500f, 700f),
            FlatUi.ForestPanel, FlatUi.Gold, true, true);

        Image accent = FlatUi.CreateOrnament(panel.transform, "Accent", new Vector2(0f, 314f), 360f, 28f, FlatUi.Gold);
        FlatUi.CreateText(panel.transform, "Title", "选择军令", 64, FlatUi.GoldBright,
            TextAnchor.MiddleCenter, new Vector2(0f, 252f), new Vector2(1000f, 80f));
        FlatUi.CreateText(panel.transform, "Subtitle", "三选一 · 选择后立即生效，本局有效。", 26, FlatUi.InkSoft,
            TextAnchor.MiddleCenter, new Vector2(0f, 190f), new Vector2(1000f, 38f));
        FlatUi.CreateText(panel.transform, "Hint", "军令会越叠越强 · 选择后下一波继续", 22, FlatUi.InkMuted,
            TextAnchor.MiddleCenter, new Vector2(0f, -312f), new Vector2(1000f, 34f));

        for (int i = 0; i < 3; i++)
        {
            int slot = i;
            float x = -460f + i * 460f;
            Image card = FlatUi.CreateFramedSurface(panel.transform, "ArmyOrderCard" + i,
                new Vector2(x, -34f), new Vector2(440f, 360f), FlatUi.ForestRaised, FlatUi.BronzeLine, false, false);
            ArmyOrderCardView view = new ArmyOrderCardView();
            view.root = card.gameObject;
            view.background = card;
            view.accent = FlatUi.CreateOrnament(card.transform, "Accent", new Vector2(0f, 168f), 200f, 22f, FlatUi.Gold);
            view.badge = FlatUi.CreateFramedSurface(card.transform, "Badge", new Vector2(0f, 106f),
                new Vector2(84f, 84f), FlatUi.ForestSlot, FlatUi.BronzeLine, false, false);
            view.glyph = FlatUi.CreateText(view.badge.transform, "Glyph", "令", 38, FlatUi.Ink,
                TextAnchor.MiddleCenter, Vector2.zero, new Vector2(76f, 72f));
            view.nameText = FlatUi.CreateText(card.transform, "Name", "军令", 38, FlatUi.Ink,
                TextAnchor.MiddleCenter, new Vector2(0f, 30f), new Vector2(400f, 46f));
            view.description = FlatUi.CreateText(card.transform, "Description", string.Empty, 23, FlatUi.InkSoft,
                TextAnchor.MiddleCenter, new Vector2(0f, -52f), new Vector2(376f, 108f), true);
            view.button = FlatUi.CreateButton(card.transform, "ArmyOrderButton" + i, "选择此令",
                new Vector2(0f, -132f), new Vector2(300f, 64f), 29, FlatButtonStyle.Primary,
                () => OnArmyOrderSlotClicked(slot));
            armyOrderCards.Add(view);
        }

        armyOrderOverlay = overlay.gameObject;
    }

    private void OnArmyOrderSlotClicked(int index)
    {
        if (battle == null || gameManager == null || !gameManager.IsPlaying || !battle.IsArmyOrderChoiceOpen)
            return;
        if (index < 0 || index >= battle.ArmyOrderChoices.Count)
            return;
        battle.ChooseArmyOrder(battle.ArmyOrderChoices[index]);
    }

    private void RefreshArmyOrderOverlay()
    {
        if (battle == null || gameManager == null) return;
        bool show = gameManager.IsPlaying && battle.IsArmyOrderChoiceOpen;
        if (armyOrderOverlay != null && armyOrderOverlay.activeSelf != show)
            armyOrderOverlay.SetActive(show);
        if (!show) return;

        IReadOnlyList<ArmyOrderKind> choices = battle.ArmyOrderChoices;
        var signature = new System.Text.StringBuilder();
        for (int i = 0; i < choices.Count; i++)
            signature.Append((int)choices[i]).Append(',');
        string wantedSignature = signature.ToString();
        bool changed = wantedSignature != armyOrderSignature;
        armyOrderSignature = wantedSignature;

        for (int i = 0; i < armyOrderCards.Count; i++)
        {
            ArmyOrderCardView view = armyOrderCards[i];
            bool active = i < choices.Count;
            if (view.root.activeSelf != active) view.root.SetActive(active);
            if (!active) continue;
            if (!changed) { view.button.SetInteractable(true); continue; }

            ArmyOrderDefinition definition = battle.Content.GetArmyOrder(choices[i]);
            if (definition == null) continue;
            Color tone = definition.accent;
            view.accent.color = tone;
            view.badge.color = Color.Lerp(FlatUi.ForestSlot, tone, 0.20f);
            view.glyph.color = Color.Lerp(tone, FlatUi.Ink, 0.55f);
            view.glyph.text = definition.glyph;
            view.nameText.text = definition.displayName;
            view.description.text = definition.description;
            view.button.SetLabel("选择此令");
            view.button.SetInteractable(true);
        }
    }

    private void BuildResultOverlay(RectTransform root)
    {
        RectTransform overlay = BuildOverlayRoot(root, "ResultOverlay", new Color(0.014f, 0.031f, 0.022f, 0.88f));
        Image panel = FlatUi.CreateFramedSurface(overlay, "Panel", Vector2.zero, new Vector2(1020f, 640f),
            FlatUi.ForestPanel, FlatUi.Gold, true, true);

        resultAccent = FlatUi.CreateOrnament(panel.transform, "Accent", new Vector2(0f, 298f), 320f, 26f, FlatUi.Gold);
        resultIcon = FlatUi.CreateIcon(panel.transform, "ResultIcon", "watchtower", new Vector2(0f, 236f), new Vector2(82f, 82f));

        resultTitle = FlatUi.CreateText(panel.transform, "Title", "防线守住了", 78, FlatUi.GoldBright,
            TextAnchor.MiddleCenter, new Vector2(0f, 148f), new Vector2(900f, 86f));
        resultSubtitle = FlatUi.CreateText(panel.transform, "Subtitle", string.Empty, 28, FlatUi.InkSoft,
            TextAnchor.MiddleCenter, new Vector2(0f, 68f), new Vector2(840f, 64f), true);

        Image rewardChip = FlatUi.CreateFramedSurface(panel.transform, "RewardChip", new Vector2(0f, 0f), new Vector2(760f, 66f),
            FlatUi.ForestSlot, FlatUi.BronzeLine, false, false);
        resultReward = FlatUi.CreateText(rewardChip.transform, "RewardText", string.Empty, 28, FlatUi.GoldBright,
            TextAnchor.MiddleCenter, Vector2.zero, new Vector2(740f, 62f));

        resultRetryButton = FlatUi.CreateButton(panel.transform, "Retry", "再来一局", new Vector2(-178f, -110f), new Vector2(336f, 84f), 36,
            FlatButtonStyle.Primary, OnResultRetry);
        resultBackButton = FlatUi.CreateButton(panel.transform, "Back", "回主菜单", new Vector2(178f, -110f), new Vector2(336f, 84f), 36,
            FlatButtonStyle.Secondary, OnResultBack);

        resultMeta = FlatUi.CreateText(panel.transform, "Meta", string.Empty, 24, FlatUi.InkMuted,
            TextAnchor.MiddleCenter, new Vector2(0f, -214f), new Vector2(860f, 38f));

        resultOverlay = overlay.gameObject;
    }

    private void RefreshResultContent()
    {
        bool victory = gameManager.State == GameOutcome.Victory;
        if (battle.IsEndless)
        {
            Color endlessAccent = FlatUi.Danger;
            resultAccent.color = endlessAccent;
            ApplyResultIcon("skull_banner");
            resultTitle.text = "无尽止步";
            resultTitle.color = endlessAccent;
            resultSubtitle.text = "第 " + battle.CurrentWave + " 波防线告破 · 最高纪录 第 " +
                                  battle.BestEndlessWave + " 波";
            resultReward.text = "击退 " + battle.Kills + "  ·  漏怪 " + battle.Leaked +
                                "  ·  击破 " + battle.WavesCleared + " 波";
            resultReward.color = FlatUi.InkSoft;
            resultRetryButton.SetLabel("再来一局");
            resultBackButton.SetLabel("回主菜单");
            resultMeta.text = "难度 · 无尽";
            return;
        }
        Color accent = victory ? FlatUi.GoldBright : FlatUi.Danger;
        resultAccent.color = accent;
        ApplyResultIcon(victory ? "watchtower" : "skull_banner");
        resultTitle.text = victory ? "防线守住了" : "防线失守";
        resultTitle.color = accent;
        resultSubtitle.text = victory
            ? "第 " + battle.TotalWaves + " 波已击退，王城安然无恙。"
            : "漏怪超过上限，王城陷落。";
        resultReward.text = "击退 " + battle.Kills + "  ·  漏怪 " + battle.Leaked + " / " + battle.LeakLimit +
                            "  ·  坚守 " + battle.WavesCleared + " / " + battle.TotalWaves + " 波";
        resultReward.color = victory ? FlatUi.GoldBright : FlatUi.InkSoft;
        resultRetryButton.SetLabel("再来一局");
        resultBackButton.SetLabel("回主菜单");
        resultMeta.text = "难度 · " + (battle.Difficulty != null ? battle.Difficulty.displayName : "未知");
    }

    private void ApplyResultIcon(string iconName)
    {
        if (resultIcon == null) return;
        resultIcon.sprite = FlatUi.Icon(iconName);
        resultIcon.enabled = resultIcon.sprite != null;
    }

    private void OnResultRetry()
    {
        Time.timeScale = 1f;
        if (gameManager != null) gameManager.OnButtonRetry();
        else SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    private void OnResultBack()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene("MainMenu");
    }

    private void RefreshOverlays()
    {
        bool playing = gameManager.IsPlaying;
        bool settingsOpen = pauseMenu != null && pauseMenu.IsSettingsOpen;

        bool showSettings = playing && settingsOpen;
        if (settingsOverlay != null && settingsOverlay.activeSelf != showSettings)
            settingsOverlay.SetActive(showSettings);
        if (showSettings && !settingsShown)
        {
            RefreshSettingsControls();
            settingsShown = true;
        }
        if (!showSettings && settingsShown)
        {
            settingsShown = false;
            PlayerPrefs.Save();
        }

        RefreshArmyOrderOverlay();

        bool showResult = !playing;
        if (resultOverlay != null && resultOverlay.activeSelf != showResult)
            resultOverlay.SetActive(showResult);
        if (showResult)
        {
            if (!resultConfigured || configuredOutcome != gameManager.State)
            {
                configuredOutcome = gameManager.State;
                resultConfigured = true;
                RefreshResultContent();
            }
        }
        else if (resultConfigured)
        {
            resultConfigured = false;
        }
    }
}

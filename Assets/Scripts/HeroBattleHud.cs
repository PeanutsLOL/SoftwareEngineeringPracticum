using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Runtime-built battle HUD for the hero-defense rules. The visual language is the same
/// flat green/grey style as the main menu, but every element is driven by HeroBattleManager.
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
    private FlatButtonView oilSkillButton;
    private FlatButtonView rockSkillButton;
    private RectTransform wavePillRect;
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

    private GameObject resultOverlay;
    private Text resultTitle;
    private Text resultSubtitle;
    private Text resultReward;
    private Text resultMeta;
    private Image resultAccent;
    private FlatButtonView resultRetryButton;
    private FlatButtonView resultBackButton;
    private bool resultConfigured;
    private GameOutcome configuredOutcome;

    private GameObject orderOverlay;
    private Text orderTitle;
    private readonly Text[] orderChoiceNames = new Text[3];
    private readonly Text[] orderChoiceEffects = new Text[3];
    private readonly Text[] orderChoiceStacks = new Text[3];
    private readonly Button[] orderChoiceButtons = new Button[3];
    private string orderSignature = string.Empty;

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
        BuildResultOverlay(root);
        BuildOrderChoiceOverlay(root);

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
        RefreshResponsiveLayout();
        RefreshTopBar();
        RefreshCards();
        RefreshInfo();
        RefreshUpgradeCard();
        RefreshPlacementConfirm();
        RefreshSkillBar();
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
        RefreshCards();
        RefreshInfo();
        RefreshUpgradeCard();
        RefreshPlacementConfirm();
        RefreshSkillBar();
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

        // Keep the centred wave panel between the left resource group (ending at 476)
        // and the right action group (occupying the rightmost 564 units). Its midpoint
        // sits 44 units left of the screen centre to leave an even gap on both sides.
        float width = Mathf.Clamp(canvasWidth - 1072f, 360f, 840f);
        Vector2 size = wavePillRect.sizeDelta;
        if (Mathf.Abs(size.x - width) > 0.5f)
            wavePillRect.sizeDelta = new Vector2(width, size.y);

        waveText.rectTransform.sizeDelta = new Vector2(Mathf.Max(240f, width - 24f), 60f);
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
        wavePill.anchoredPosition = new Vector2(-44f, -24f);
        wavePill.sizeDelta = new Vector2(840f, 68f);
        wavePillRect = wavePill;
        Image waveBackground = FlatUi.CreateImage(wavePill, "Background", FlatUi.GreenDock, true, true);
        FlatUi.StretchFull(waveBackground.rectTransform);
        waveText = FlatUi.CreateText(wavePill, "WaveText", "准备迎战", 30, FlatUi.Ink,
            TextAnchor.MiddleCenter, Vector2.zero, new Vector2(816f, 60f));

        earlyStartButton = FlatUi.CreateButton(top, "EarlyStartButton", "提前开战 T", Vector2.zero,
            new Vector2(286f, 42f), 22, FlatButtonStyle.Secondary, OnEarlyStartClicked);
        RectTransform earlyRect = (RectTransform)earlyStartButton.transform;
        earlyRect.anchorMin = new Vector2(0.5f, 1f);
        earlyRect.anchorMax = new Vector2(0.5f, 1f);
        earlyRect.pivot = new Vector2(0.5f, 1f);
        earlyRect.anchoredPosition = new Vector2(-44f, -96f);
        earlyRect.sizeDelta = new Vector2(286f, 42f);

        Image moneyPill = FlatUi.CreateSurface(top, "MoneyPill", Vector2.zero, new Vector2(248f, 68f), FlatUi.GreenDock, true);
        FlatUi.PlaceTopLeft(moneyPill.rectTransform, 28f, 24f, new Vector2(248f, 68f));
        moneyText = FlatUi.CreateText(moneyPill.transform, "MoneyText", "军饷  ¥0", 32, FlatUi.Gold,
            TextAnchor.MiddleCenter, Vector2.zero, new Vector2(236f, 62f));

        Image leakPill = FlatUi.CreateSurface(top, "LeakPill", Vector2.zero, new Vector2(190f, 68f), FlatUi.GreenDock, true);
        FlatUi.PlaceTopLeft(leakPill.rectTransform, 286f, 24f, new Vector2(190f, 68f));
        leakText = FlatUi.CreateText(leakPill.transform, "LeakText", "漏怪  0 / 3", 27, FlatUi.InkSoft,
            TextAnchor.MiddleCenter, Vector2.zero, new Vector2(180f, 62f));

        RectTransform difficultyRect = FlatUi.CreateRect("Difficulty", top);
        FlatUi.PlaceTopRight(difficultyRect, 32f, 101f, new Vector2(300f, 34f));
        difficultyText = FlatUi.ConfigureText(difficultyRect, "难度 · 简单", 22, FlatUi.InkMuted, TextAnchor.MiddleRight);

        RectTransform noticeRect = FlatUi.CreateRect("NoticePill", top);
        noticeRect.anchorMin = new Vector2(0.5f, 1f);
        noticeRect.anchorMax = new Vector2(0.5f, 1f);
        noticeRect.pivot = new Vector2(0.5f, 1f);
        noticeRect.anchoredPosition = new Vector2(0f, -146f);
        noticeRect.sizeDelta = new Vector2(700f, 46f);
        Image noticeBackground = FlatUi.CreateImage(noticeRect, "Background", new Color(0.035f, 0.075f, 0.052f, 0.94f), true, false);
        FlatUi.StretchFull(noticeBackground.rectTransform);
        noticeText = FlatUi.CreateText(noticeRect, "NoticeText", string.Empty, 23, FlatUi.Hex("F3D28A"),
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

    private void OnEarlyStartClicked()
    {
        if (battle != null) battle.TryEarlyStart();
    }

    private void OnOilClicked()
    {
        if (battle != null) battle.ToggleSkillAim(TacticalSkillKind.Oil);
    }

    private void OnRockClicked()
    {
        if (battle != null) battle.ToggleSkillAim(TacticalSkillKind.Rock);
    }

    private void OnSettingsTopClicked()
    {
        if (pauseMenu == null || gameManager == null || !gameManager.IsPlaying) return;
        pauseMenu.ToggleSettings();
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
        if (topSpeedButton != null)
        {
            int speed = pauseMenu != null ? pauseMenu.SpeedMultiplier : 1;
            topSpeedButton.SetLabel("加速 ×" + speed);
            topSpeedButton.SetStyle(speed > 1 ? FlatButtonStyle.Primary : FlatButtonStyle.Secondary);
        }

        if (topPauseButton != null)
            topPauseButton.SetLabel(pauseMenu != null && pauseMenu.IsManualPaused ? "继续" : "暂停");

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
        moneyText.color = Color.Lerp(FlatUi.Gold, FlatUi.Ink, Mathf.Clamp01(moneyPulse / 0.32f));

        leakText.text = battle.LeakLimit <= 0
            ? "漏怪  " + battle.Leaked + " · 不可漏"
            : "漏怪  " + battle.Leaked + " / " + battle.LeakLimit;
        bool leakDanger = battle.LeakLimit > 0 ? battle.Leaked >= battle.LeakLimit : battle.Leaked > 0;
        leakText.color = leakDanger
            ? FlatUi.Hex("F0A59B")
            : FlatUi.InkSoft;
        if (battle.Difficulty != null)
            difficultyText.text = battle.IsEndless
                ? "无尽 · 最佳第 " + CampaignProgress.BestEndlessWave + " 波"
                : "难度 · " + battle.Difficulty.displayName;

        bool manualPause = gameManager.IsPlaying && pauseMenu != null && pauseMenu.IsManualPaused;
        waveText.color = manualPause ? FlatUi.Gold : FlatUi.Ink;
        if (manualPause)
        {
            waveText.text = "已暂停 · 视角可自由移动";
        }
        else if (!gameManager.IsPlaying)
        {
            waveText.text = gameManager.State == GameOutcome.Victory ? "全部敌潮已击退" : "防线失守";
        }
        else if (battle.Phase == BattlePhase.Preparing)
        {
            int seconds = Mathf.CeilToInt(battle.PhaseTimeRemaining);
            waveText.text = battle.IsEndless
                ? "无尽第 " + battle.CurrentWave + " 波准备中 · " + seconds + " 秒后抵达"
                : battle.WavesCleared == 0
                ? "准备迎战 · 首波将在 " + seconds + " 秒后抵达"
                : "第 " + battle.CurrentWave + " 波准备中 · " + seconds + " 秒后抵达";
        }
        else
        {
            waveText.text = battle.IsEndless
                ? "第 " + battle.CurrentWave + " 波 · 无尽 · 场上敌人 " + battle.AliveEnemies
                : "第 " + battle.CurrentWave + " / " + battle.TotalWaves +
                  " 波 · 场上敌人 " + battle.AliveEnemies;
        }

        if (earlyStartButton != null)
        {
            bool showEarly = gameManager.IsPlaying && !manualPause && !battle.IsOrderChoiceOpen &&
                             battle.Phase == BattlePhase.Preparing;
            if (earlyStartButton.gameObject.activeSelf != showEarly)
                earlyStartButton.gameObject.SetActive(showEarly);
            if (showEarly)
            {
                earlyStartButton.SetLabel("提前开战 T · 奖励 ¥" + battle.GetEarlyStartBonus());
                earlyStartButton.SetInteractable(IsBattlePlayingAndActive());
            }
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
        Image dockBackground = FlatUi.CreateImage(dock, "Background", FlatUi.GreenDock, true, true);
        FlatUi.StretchFull(dockBackground.rectTransform);

        if (battle.Content != null)
        {
            for (int i = 0; i < 6; i++)
            {
                HeroDefinition def = battle.Content.GetHero((HeroKind)i);
                if (def != null)
                    AddCard(dock, i, new Vector2(-790f + i * 232f, 0f), def);
            }
        }

        Image separator = FlatUi.CreateImage(dock, "Separator", new Color(1f, 1f, 1f, 0.09f), false, false);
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

        cancelPlacementButton = CreateConfirmButton(placementRoot, "CancelPlacementButton", "×",
            FlatUi.Hex("8E4E45"), new Vector2(-34f, 0f), OnCancelPlacement);
        confirmPlacementButton = CreateConfirmButton(placementRoot, "ConfirmPlacementButton", "✓",
            FlatUi.Hex("4F7C5B"), new Vector2(34f, 0f), OnConfirmPlacement);
        placementRoot.gameObject.SetActive(false);
    }

    // ---------------------------------------------------------------------
    // Shared tactical skill buttons (Q / E). They only aim; the cast is
    // confirmed by an actual ground click in HeroBattleManager.
    // ---------------------------------------------------------------------

    private void BuildSkillBar(RectTransform root)
    {
        RectTransform bar = FlatUi.CreateRect("SkillBar", root);
        bar.anchorMin = new Vector2(0f, 0f);
        bar.anchorMax = new Vector2(0f, 0f);
        bar.pivot = new Vector2(0f, 0f);
        bar.anchoredPosition = new Vector2(28f, 212f);
        bar.sizeDelta = new Vector2(570f, 58f);
        oilSkillButton = FlatUi.CreateButton(bar, "OilButton", "Q 火油", new Vector2(-139f, 0f),
            new Vector2(272f, 54f), 23, FlatButtonStyle.Secondary, OnOilClicked);
        rockSkillButton = FlatUi.CreateButton(bar, "RockButton", "E 落石", new Vector2(139f, 0f),
            new Vector2(272f, 54f), 23, FlatButtonStyle.Secondary, OnRockClicked);
    }

    private void RefreshSkillBar()
    {
        if (oilSkillButton == null || rockSkillButton == null) return;
        bool active = IsBattlePlayingAndActive() && !battle.IsOrderChoiceOpen;
        string reason;
        bool oilUsable = active && (battle.AimedSkill == TacticalSkillKind.Oil ||
                                    battle.CanUseSkill(TacticalSkillKind.Oil, out reason));
        bool rockUsable = active && (battle.AimedSkill == TacticalSkillKind.Rock ||
                                     battle.CanUseSkill(TacticalSkillKind.Rock, out reason));
        oilSkillButton.SetLabel(battle.AimedSkill == TacticalSkillKind.Oil
            ? "Q 火油 · 瞄准中（取消）"
            : "Q 火油 ¥" + battle.GetSkillCost(TacticalSkillKind.Oil) + " · 本波余 " + battle.OilUsesRemaining);
        rockSkillButton.SetLabel(battle.AimedSkill == TacticalSkillKind.Rock
            ? "E 落石 · 瞄准中（取消）"
            : "E 落石 ¥" + battle.GetSkillCost(TacticalSkillKind.Rock) + " · 本局余 " + battle.RockUsesRemaining);
        oilSkillButton.SetStyle(battle.AimedSkill == TacticalSkillKind.Oil ? FlatButtonStyle.Primary : FlatButtonStyle.Secondary);
        rockSkillButton.SetStyle(battle.AimedSkill == TacticalSkillKind.Rock ? FlatButtonStyle.Primary : FlatButtonStyle.Secondary);
        oilSkillButton.SetInteractable(oilUsable);
        rockSkillButton.SetInteractable(rockUsable);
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
        FlatUi.PlaceCenter(background.rectTransform, position, new Vector2(220f, 150f));

        Button button = background.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        button.transition = Selectable.Transition.ColorTint;
        button.colors = FlatUi.ColorsForStyle(FlatButtonStyle.Secondary);
        button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
        HeroKind kind = def.kind;
        button.onClick.AddListener(() => OnCardClicked(kind));
        background.gameObject.AddComponent<UiSoundTrigger>();

        Image badge = FlatUi.CreateImage(background.transform, "Badge", new Color(1f, 1f, 1f, 0.08f), true, false);
        FlatUi.PlaceCenter(badge.rectTransform, new Vector2(-75f, 20f), new Vector2(48f, 48f));
        Text glyph = FlatUi.CreateText(badge.transform, "Glyph", def.glyph, 30, def.accent,
            TextAnchor.MiddleCenter, Vector2.zero, new Vector2(46f, 46f));

        Text nameText = FlatUi.CreateText(background.transform, "Name", def.displayName, 27, FlatUi.Ink,
            TextAnchor.MiddleLeft, new Vector2(18f, 34f), new Vector2(138f, 34f));
        Text priceText = FlatUi.CreateText(background.transform, "Price", "¥" + def.cost, 25, FlatUi.Gold,
            TextAnchor.MiddleRight, new Vector2(69f, 34f), new Vector2(62f, 32f));
        Text roleText = FlatUi.CreateText(background.transform, "Role", def.tagline, 18, FlatUi.InkSoft,
            TextAnchor.MiddleLeft, new Vector2(18f, 8f), new Vector2(138f, 24f));
        Text statusText = FlatUi.CreateText(background.transform, "Status", "可部署", 19, FlatUi.InkSoft,
            TextAnchor.MiddleCenter, new Vector2(0f, -50f), new Vector2(196f, 26f));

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
            int deployCost = battle.GetDeployCost(kind);
            bool full = battle.DeployedHeroCount >= battle.MaxDeployedHeroes;
            bool affordable = battle.Money >= deployCost;
            card.priceText.text = "¥" + deployCost;

            card.button.interactable = active;
            card.button.colors = FlatUi.ColorsForStyle(isActive ? FlatButtonStyle.Primary : FlatButtonStyle.Secondary);
            card.background.color = Color.white;

            Color main = isActive ? FlatUi.DarkInk : FlatUi.Ink;
            Color soft = isActive ? FlatUi.DarkSoft : FlatUi.InkSoft;
            card.nameText.color = main;
            card.roleText.color = soft;
            card.glyph.color = isActive ? FlatUi.DarkInk : card.definition.accent;
            card.badge.color = isActive ? new Color(0f, 0f, 0f, 0.1f) : new Color(1f, 1f, 1f, 0.08f);

            if (deployed)
            {
                card.statusText.text = isSelected ? "已选中 · 再点取消" : "已部署 · 点击选择";
                card.statusText.color = isActive ? FlatUi.DarkInk : FlatUi.Ink;
                card.priceText.color = isActive ? FlatUi.DarkInk : FlatUi.Gold;
            }
            else if (cooldown > 0.01f)
            {
                card.statusText.text = "冷却 " + cooldown.ToString("0.0") + " 秒";
                card.statusText.color = isActive ? FlatUi.DarkInk : FlatUi.Hex("F3D28A");
                card.priceText.color = isActive ? FlatUi.DarkInk : FlatUi.Gold;
            }
            else if (!affordable)
            {
                card.statusText.text = "军饷不足 · 差 ¥" + (deployCost - battle.Money);
                card.statusText.color = isActive ? FlatUi.Hex("7B433B") : FlatUi.Hex("F0A59B");
                card.priceText.color = isActive ? FlatUi.DarkInk : FlatUi.Hex("F0A59B");
            }
            else if (full && !active)
            {
                card.statusText.text = "上阵已满 " + battle.MaxDeployedHeroes + " 人 · 先退下一人";
                card.statusText.color = soft;
                card.priceText.color = isActive ? FlatUi.DarkInk : FlatUi.Gold;
            }
            else if (full)
            {
                card.statusText.text = "上阵已满 · 先退下一人";
                card.statusText.color = isActive ? FlatUi.DarkInk : FlatUi.Hex("F3D28A");
                card.priceText.color = isActive ? FlatUi.DarkInk : FlatUi.Gold;
            }
            else
            {
                card.statusText.text = armed ? "点击布防格部署" : "可部署 · 点击选择";
                card.statusText.color = soft;
                card.priceText.color = isActive ? FlatUi.DarkInk : FlatUi.Gold;
            }
        }
    }

    private void RefreshInfo()
    {
        HeroUnit selected = battle.SelectedHero;
        if (selected != null && selected.IsAlive)
        {
            HeroDefinition def = selected.Definition;
            infoTitle.text = def.displayName + (selected.IsMaxLevel ? " · 精锐" : " · 基础");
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
                infoHint.color = FlatUi.Gold;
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
                infoTip.text = "每位英雄同时只能在场一个 · 全队最多上阵 " + battle.MaxDeployedHeroes + " 人";
                return;
            }
        }

        infoTitle.text = "选择英雄";
        infoHint.text = "点击下方英雄卡，再点布防格。";
        infoHint.color = FlatUi.InkSoft;
        infoTip.text = string.Empty;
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
        Image background = FlatUi.CreateImage(upgradeRoot, "Background", FlatUi.GreenDock, true, true);
        FlatUi.StretchFull(background.rectTransform);

        FlatUi.CreateText(upgradeRoot, "Eyebrow", "英雄管理", 21, FlatUi.InkMuted,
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
        bool show = IsBattlePlayingAndActive() && unit != null && unit.IsAlive;
        if (upgradeRoot.gameObject.activeSelf != show)
        {
            upgradeRoot.gameObject.SetActive(show);
            upgradeSignature = string.Empty;
        }
        if (!show) return;

        string signature = unit.GetInstanceID() + "|" + unit.Level + "|" + battle.Money + "|" +
                           Mathf.RoundToInt(unit.CurrentHp) + "|" + Mathf.RoundToInt(unit.MaxHp) + "|" +
                           battle.GetUpgradeCost(unit.Definition.kind);
        if (signature == upgradeSignature) return;
        upgradeSignature = signature;

        HeroDefinition def = unit.Definition;
        bool maxed = unit.IsMaxLevel;

        upgradeName.text = def.displayName;
        upgradeMeta.text = maxed ? "已升级" : "未升级";
        upgradeMeta.color = maxed ? FlatUi.Gold : FlatUi.InkSoft;
        int refund = battle.GetRefund(unit);

        if (maxed)
        {
            upgradeButton.SetLabel("已升级");
            upgradeButton.SetStyle(FlatButtonStyle.Secondary);
            upgradeButton.SetInteractable(false);
        }
        else
        {
            int upgradeCost = battle.GetUpgradeCost(def.kind);
            bool affordable = battle.Money >= upgradeCost;
            upgradeButton.SetLabel(affordable ? "升级  ¥" + upgradeCost : "军饷不足 · ¥" + upgradeCost);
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
            view.label.color = unit.IsMaxLevel ? FlatUi.Gold : FlatUi.Ink;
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
        Image bar = FlatUi.CreateImage(root, "Bar", new Color(0.035f, 0.075f, 0.052f, 0.92f), true, false);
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
            view.label.text = enemy.DisplayName;
            view.label.color = FlatUi.Ink;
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
            TextAnchor.MiddleCenter, new Vector2(0f, 10f), new Vector2(118f, 24f));
        Image bar = FlatUi.CreateImage(root, "Bar", new Color(0.035f, 0.075f, 0.052f, 0.92f), true, false);
        FlatUi.PlaceCenter(bar.rectTransform, new Vector2(0f, -10f), new Vector2(84f, 10f));
        Image fill = FlatUi.CreateImage(bar.transform, "Fill", FlatUi.Hex("D97B6C"), false, false);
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
        RectTransform overlay = BuildOverlayRoot(root, "SettingsOverlay", new Color(0.035f, 0.065f, 0.05f, 0.82f));
        Image panel = FlatUi.CreateSurface(overlay, "Panel", Vector2.zero, new Vector2(1160f, 620f), FlatUi.GreenDeep);

        FlatUi.CreateText(panel.transform, "Title", "设置", 64, FlatUi.Ink,
            TextAnchor.MiddleCenter, new Vector2(0f, 235f), new Vector2(700f, 80f));
        FlatUi.CreateText(panel.transform, "Subtitle", "更改会立即生效并保存。", 25, FlatUi.InkSoft,
            TextAnchor.MiddleCenter, new Vector2(0f, 185f), new Vector2(700f, 40f));

        FlatUi.CreateText(panel.transform, "VolumeTitle", "主音量", 38, FlatUi.Ink,
            TextAnchor.MiddleLeft, new Vector2(-360f, 110f), new Vector2(360f, 56f));
        settingsVolumeValue = FlatUi.CreateText(panel.transform, "VolumeValue", string.Empty, 32, FlatUi.InkSoft,
            TextAnchor.MiddleRight, new Vector2(390f, 110f), new Vector2(180f, 52f));
        settingsVolumeSlider = FlatUi.CreateSlider(panel.transform, "VolumeSlider", new Vector2(0f, 60f), new Vector2(880f, 56f),
            0f, 1f, GameSettings.MasterVolume, OnSettingsVolumeChanged);

        FlatUi.CreateText(panel.transform, "SensitivityTitle", "视角灵敏度", 38, FlatUi.Ink,
            TextAnchor.MiddleLeft, new Vector2(-360f, -8f), new Vector2(360f, 56f));
        settingsSensitivityValue = FlatUi.CreateText(panel.transform, "SensitivityValue", string.Empty, 32, FlatUi.InkSoft,
            TextAnchor.MiddleRight, new Vector2(390f, -8f), new Vector2(180f, 52f));
        settingsSensitivitySlider = FlatUi.CreateSlider(panel.transform, "SensitivitySlider", new Vector2(0f, -58f), new Vector2(880f, 56f),
            0.35f, 2f, GameSettings.CameraSensitivity, OnSettingsSensitivityChanged);

        FlatUi.CreateButton(panel.transform, "Defaults", "恢复默认", new Vector2(-190f, -146f), new Vector2(260f, 64f), 29,
            FlatButtonStyle.Secondary, OnSettingsDefaults);
        FlatUi.CreateButton(panel.transform, "Done", "完成", new Vector2(220f, -146f), new Vector2(340f, 72f), 34,
            FlatButtonStyle.Primary, OnSettingsDone);
        FlatUi.CreateText(panel.transform, "Hint", "Esc 关闭设置 · 修改会自动保存", 21, FlatUi.InkMuted,
            TextAnchor.MiddleCenter, new Vector2(0f, -231f), new Vector2(800f, 34f));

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

    // ---------------------------------------------------------------------
    // Army order tri-choice. Battle time is frozen by HeroBattleManager
    // while OrderChoices contains the current three candidates.
    // ---------------------------------------------------------------------

    private void BuildOrderChoiceOverlay(RectTransform root)
    {
        RectTransform overlay = BuildOverlayRoot(root, "ArmyOrderOverlay", new Color(0.02f, 0.045f, 0.032f, 0.88f));
        orderOverlay = overlay.gameObject;
        Image panel = FlatUi.CreateSurface(overlay, "Panel", Vector2.zero, new Vector2(1480f, 650f), FlatUi.GreenDeep);
        orderTitle = FlatUi.CreateText(panel.transform, "OrderTitle", "选择军令", 62, FlatUi.Gold,
            TextAnchor.MiddleCenter, new Vector2(0f, 247f), new Vector2(1200f, 78f));
        FlatUi.CreateText(panel.transform, "OrderSubtitle", "战场已暂停 · 三选一，立即生效并整局保留 · 无尽可叠层", 24, FlatUi.InkSoft,
            TextAnchor.MiddleCenter, new Vector2(0f, 187f), new Vector2(1200f, 40f));
        for (int i = 0; i < 3; i++)
        {
            Image card = FlatUi.CreateSurface(panel.transform, "OrderChoice" + i,
                new Vector2(-445f + i * 445f, -35f), new Vector2(410f, 320f), FlatUi.GreenPanel);
            Button button = card.gameObject.AddComponent<Button>();
            button.targetGraphic = card;
            button.transition = Selectable.Transition.ColorTint;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.6f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            int index = i;
            button.onClick.AddListener(() => OnOrderChoiceClicked(index));
            card.gameObject.AddComponent<UiSoundTrigger>();
            orderChoiceButtons[i] = button;
            orderChoiceNames[i] = FlatUi.CreateText(card.transform, "Name", "军令", 46, FlatUi.Ink,
                TextAnchor.MiddleCenter, new Vector2(0f, 86f), new Vector2(370f, 62f));
            orderChoiceEffects[i] = FlatUi.CreateText(card.transform, "Effect", "效果", 26, FlatUi.InkSoft,
                TextAnchor.MiddleCenter, new Vector2(0f, 6f), new Vector2(350f, 92f), true, 1.05f);
            orderChoiceStacks[i] = FlatUi.CreateText(card.transform, "Stacks", "选择后立即生效", 21, FlatUi.Gold,
                TextAnchor.MiddleCenter, new Vector2(0f, -112f), new Vector2(360f, 34f));
        }
    }

    private void OnOrderChoiceClicked(int index)
    {
        if (battle != null) battle.ChooseArmyOrder(index);
        orderSignature = string.Empty;
        upgradeSignature = string.Empty;
    }

    private void RefreshOrderOverlay()
    {
        bool show = gameManager.IsPlaying && battle.IsOrderChoiceOpen;
        if (orderOverlay != null && orderOverlay.activeSelf != show)
            orderOverlay.SetActive(show);
        if (!show)
        {
            orderSignature = string.Empty;
            return;
        }
        string signature = battle.WavesCleared + "|" + battle.OrderChoices.Count;
        for (int i = 0; i < battle.OrderChoices.Count; i++)
        {
            ArmyOrderKind kind = battle.OrderChoices[i];
            signature += "|" + kind + ":" + battle.GetArmyOrderStacks(kind);
        }
        if (signature == orderSignature) return;
        orderSignature = signature;
        orderTitle.text = "第 " + battle.WavesCleared + " 波已清 · 选择军令";
        for (int i = 0; i < orderChoiceButtons.Length; i++)
        {
            bool has = i < battle.OrderChoices.Count;
            if (orderChoiceButtons[i] != null)
                orderChoiceButtons[i].gameObject.SetActive(has);
            if (!has) continue;
            ArmyOrderKind kind = battle.OrderChoices[i];
            ArmyOrderDefinition definition = battle.Content.GetArmyOrder(kind);
            int stacks = battle.GetArmyOrderStacks(kind);
            orderChoiceNames[i].text = definition != null ? definition.displayName : kind.ToString();
            orderChoiceEffects[i].text = definition != null ? definition.effectText : string.Empty;
            orderChoiceStacks[i].text = stacks > 0
                ? "已拥有 " + stacks + " 层 → 选择后 " + (stacks + 1) + " 层"
                : "选择后立即生效 · 整局保留";
        }
    }

    private void BuildResultOverlay(RectTransform root)
    {
        RectTransform overlay = BuildOverlayRoot(root, "ResultOverlay", new Color(0.035f, 0.075f, 0.052f, 0.86f));
        Image panel = FlatUi.CreateSurface(overlay, "Panel", Vector2.zero, new Vector2(1000f, 620f), FlatUi.GreenDeep);

        resultAccent = FlatUi.CreateImage(panel.transform, "Accent", FlatUi.Gold, true, false);
        FlatUi.PlaceCenter(resultAccent.rectTransform, new Vector2(0f, 292f), new Vector2(120f, 8f));

        resultTitle = FlatUi.CreateText(panel.transform, "Title", "防线守住了", 84, FlatUi.Gold,
            TextAnchor.MiddleCenter, new Vector2(0f, 190f), new Vector2(900f, 100f));
        resultSubtitle = FlatUi.CreateText(panel.transform, "Subtitle", string.Empty, 29, FlatUi.InkSoft,
            TextAnchor.MiddleCenter, new Vector2(0f, 108f), new Vector2(840f, 70f), true);

        Image rewardChip = FlatUi.CreateSurface(panel.transform, "RewardChip", new Vector2(0f, 32f), new Vector2(720f, 66f), FlatUi.GreenDock, false);
        resultReward = FlatUi.CreateText(rewardChip.transform, "RewardText", string.Empty, 28, FlatUi.Gold,
            TextAnchor.MiddleCenter, Vector2.zero, new Vector2(700f, 62f));

        resultRetryButton = FlatUi.CreateButton(panel.transform, "Retry", "再来一局", new Vector2(-178f, -104f), new Vector2(336f, 84f), 36,
            FlatButtonStyle.Primary, OnResultRetry);
        resultBackButton = FlatUi.CreateButton(panel.transform, "Back", "回主菜单", new Vector2(178f, -104f), new Vector2(336f, 84f), 36,
            FlatButtonStyle.Secondary, OnResultBack);

        resultMeta = FlatUi.CreateText(panel.transform, "Meta", string.Empty, 24, FlatUi.InkMuted,
            TextAnchor.MiddleCenter, new Vector2(0f, -212f), new Vector2(860f, 40f));

        resultOverlay = overlay.gameObject;
    }

    private void RefreshResultContent()
    {
        bool victory = gameManager.State == GameOutcome.Victory;
        Color accent = victory ? FlatUi.Gold : FlatUi.Hex("F0A59B");
        resultAccent.color = accent;
        resultTitle.text = victory ? "防线守住了" : "防线失守";
        resultTitle.color = accent;
        resultSubtitle.text = battle.IsEndless
            ? "无尽止步于第 " + battle.WavesCleared + " 波 · 最佳纪录第 " + CampaignProgress.BestEndlessWave + " 波"
            : victory
            ? "第 " + battle.TotalWaves + " 波已击退，王城安然无恙。"
            : "漏怪超过上限，王城陷落。";
        string leakSummary = battle.LeakLimit > 0
            ? battle.Leaked + " / " + battle.LeakLimit
            : battle.Leaked + "（禁止漏怪）";
        resultReward.text = "击退 " + battle.Kills + "  ·  漏怪 " + leakSummary +
                            "  ·  坚守 " + (battle.IsEndless
                                ? battle.WavesCleared + " 波（无尽）"
                                : battle.WavesCleared + " / " + battle.TotalWaves + " 波");
        resultReward.color = victory ? FlatUi.Gold : FlatUi.InkSoft;
        resultRetryButton.SetLabel("再来一局");
        resultBackButton.SetLabel("回主菜单");
        resultMeta.text = battle.IsEndless
            ? "无尽最佳纪录 · 第 " + CampaignProgress.BestEndlessWave + " 波"
            : "难度 · " + (battle.Difficulty != null ? battle.Difficulty.displayName : "未知");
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
        RefreshOrderOverlay();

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

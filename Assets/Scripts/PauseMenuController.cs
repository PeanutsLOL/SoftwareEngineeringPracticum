using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 左上角的暂停 / 设置入口与设置弹窗。
/// 暂停与设置都冻结玩法，但相机仍可用 WASD 移动；结算界面拥有最高优先级。
/// </summary>
[DisallowMultipleComponent]
public class PauseMenuController : MonoBehaviour
{
    public static PauseMenuController Instance { get; private set; }

    /// <summary>暂停或设置弹窗打开时为 true；建造逻辑据此停止接收地图点击。</summary>
    public static bool IsPaused { get; private set; }

    [Header("左上角工具条")]
    [SerializeField] private GameObject toolbarRoot;
    [SerializeField] private Button settingsButton;
    [SerializeField] private Button pauseButton;
    [SerializeField] private Image pauseIcon;
    [SerializeField] private Sprite pauseSprite;
    [SerializeField] private Sprite playSprite;
    [SerializeField] private GameObject pausedLabel;

    [Header("设置弹窗")]
    [SerializeField] private GameObject settingsOverlay;
    [SerializeField] private CanvasGroup backdropGroup;
    [SerializeField] private CanvasGroup panelGroup;
    [SerializeField] private RectTransform panelRect;
    [SerializeField] private Button retryButton;
    [SerializeField] private Button menuButton;

    [Header("弹窗入场（不受 timeScale 影响）")]
    [SerializeField] private float introDuration = 0.18f;
    [SerializeField] private float introSlide = 16f;

    private GameManager gameManager;
    private Coroutine overlayRoutine;
    private Vector2 panelHomePosition;
    private bool manualPaused;
    private bool settingsOpen;
    private int speedMultiplier = 1;

    public bool IsManualPaused { get { return manualPaused; } }
    public bool IsSettingsOpen { get { return settingsOpen; } }
    public bool IsArmyOrderChoiceOpen
    {
        get
        {
            return HeroBattleManager.Instance != null &&
                   HeroBattleManager.Instance.IsArmyOrderChoiceOpen;
        }
    }
    public bool IsScenePaused { get { return manualPaused || settingsOpen || IsArmyOrderChoiceOpen; } }
    public int SpeedMultiplier { get { return speedMultiplier; } }

    private void Awake()
    {
        Instance = this;
        gameManager = GetComponent<GameManager>();
        if (gameManager == null)
            gameManager = FindObjectOfType<GameManager>();

        manualPaused = false;
        settingsOpen = false;
        speedMultiplier = 1;
        IsPaused = false;
        overlayRoutine = null;

        if (panelRect != null)
            panelHomePosition = panelRect.anchoredPosition;

        if (toolbarRoot != null)
            toolbarRoot.SetActive(true);

        HideOverlayImmediate();
        RefreshVisuals();
    }

    private void Start()
    {
        if (gameManager == null)
            gameManager = GameManager.Instance;
        RefreshVisuals();
    }

    private void Update()
    {
        if (gameManager == null)
            gameManager = GameManager.Instance;

        // 胜利 / 失败弹窗出现后，暂停工具条与设置弹窗让位，且绝不能把 timeScale 改回 1。
        if (gameManager != null && !gameManager.IsPlaying)
        {
            if (manualPaused || settingsOpen || IsPaused || HasActiveOverlay())
                CloseForEndScreen();
            return;
        }

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (settingsOpen)
                CloseSettings();
            else if (manualPaused)
                TogglePause();
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        // 场景切换前兜底恢复时间；新的 GameManager 也会在 Awake 中重置为 1。
        if (manualPaused || settingsOpen || IsPaused || speedMultiplier != 1)
            Time.timeScale = 1f;
        IsPaused = false;
    }

    /// <summary>
    /// 暂停键：场景处于任意暂停状态（手动暂停或设置弹窗）时，点击会恢复玩法；
    /// 否则进入手动暂停。两种暂停都允许用 WASD 移动视角。
    /// </summary>
    public void TogglePause()
    {
        if (!CanControl())
            return;

        if (manualPaused || settingsOpen)
        {
            manualPaused = false;
            settingsOpen = false;
            HideOverlayImmediate();
        }
        else
        {
            manualPaused = true;
        }

        ApplyPauseState();
    }

    public void ToggleSettings()
    {
        if (settingsOpen)
            CloseSettings();
        else
            OpenSettings();
    }

    public void OpenSettings()
    {
        if (!CanControl() || settingsOpen)
            return;

        settingsOpen = true;
        ShowOverlay();
        ApplyPauseState();
    }

    public void CloseSettings()
    {
        if (!settingsOpen)
            return;

        settingsOpen = false;
        HideOverlayImmediate();
        ApplyPauseState();
        PlayerPrefs.Save();
    }

    private bool CanControl()
    {
        return (gameManager == null || gameManager.IsPlaying) && !IsArmyOrderChoiceOpen;
    }

    /// <summary>Cycles battle speed through 1x, 2x and 3x. Pausing keeps the chosen speed.</summary>
    public void CycleBattleSpeed()
    {
        if (!CanControl())
            return;

        speedMultiplier = speedMultiplier >= 3 ? 1 : speedMultiplier + 1;
        ApplyPauseState();
    }

    private void ApplyPauseState()
    {
        if (gameManager != null && !gameManager.IsPlaying)
        {
            IsPaused = false;
            RefreshVisuals();
            return;
        }

        IsPaused = manualPaused || settingsOpen || IsArmyOrderChoiceOpen;
        Time.timeScale = IsPaused ? 0f : speedMultiplier;
        RefreshVisuals();
    }

    /// <summary>Called by battle systems that add their own managed pause-overlay.</summary>
    public void ReapplyPauseState()
    {
        ApplyPauseState();
    }

    private void RefreshVisuals()
    {
        bool paused = manualPaused || settingsOpen || IsArmyOrderChoiceOpen;

        if (pauseIcon != null)
        {
            Sprite wanted = paused ? playSprite : pauseSprite;
            if (wanted != null)
                pauseIcon.sprite = wanted;
        }

        if (pausedLabel != null)
            pausedLabel.SetActive(manualPaused && !settingsOpen && !IsArmyOrderChoiceOpen);
    }

    private void ShowOverlay()
    {
        StopOverlayRoutine();

        if (settingsOverlay != null)
            settingsOverlay.SetActive(true);
        if (backdropGroup != null)
            backdropGroup.alpha = 0f;
        if (panelGroup != null)
            panelGroup.alpha = 0f;
        if (panelRect != null)
        {
            panelRect.anchoredPosition = panelHomePosition + Vector2.down * introSlide;
            panelRect.localScale = Vector3.one * 0.97f;
        }

        overlayRoutine = StartCoroutine(AnimateOverlayIn());
    }

    private IEnumerator AnimateOverlayIn()
    {
        float duration = Mathf.Max(0.05f, introDuration);
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 1.7f));
            float slide = 1f - Mathf.Pow(1f - t, 3f);

            if (backdropGroup != null)
                backdropGroup.alpha = fade;
            if (panelGroup != null)
                panelGroup.alpha = fade;
            if (panelRect != null)
            {
                panelRect.anchoredPosition = panelHomePosition + Vector2.down * (introSlide * (1f - slide));
                panelRect.localScale = Vector3.one * Mathf.Lerp(0.97f, 1f, slide);
            }
            yield return null;
        }

        if (backdropGroup != null)
            backdropGroup.alpha = 1f;
        if (panelGroup != null)
            panelGroup.alpha = 1f;
        if (panelRect != null)
        {
            panelRect.anchoredPosition = panelHomePosition;
            panelRect.localScale = Vector3.one;
        }

        overlayRoutine = null;
        if (EventSystem.current != null && retryButton != null)
            EventSystem.current.SetSelectedGameObject(retryButton.gameObject);
    }

    private void StopOverlayRoutine()
    {
        if (overlayRoutine != null)
        {
            StopCoroutine(overlayRoutine);
            overlayRoutine = null;
        }
    }

    private void HideOverlayImmediate()
    {
        StopOverlayRoutine();

        if (EventSystem.current != null && settingsOverlay != null &&
            EventSystem.current.currentSelectedGameObject != null &&
            EventSystem.current.currentSelectedGameObject.transform.IsChildOf(settingsOverlay.transform))
        {
            EventSystem.current.SetSelectedGameObject(null);
        }

        if (settingsOverlay != null)
            settingsOverlay.SetActive(false);
        if (backdropGroup != null)
            backdropGroup.alpha = 0f;
        if (panelGroup != null)
            panelGroup.alpha = 0f;
        if (panelRect != null)
        {
            panelRect.anchoredPosition = panelHomePosition;
            panelRect.localScale = Vector3.one;
        }
    }

    private bool HasActiveOverlay()
    {
        return settingsOverlay != null && settingsOverlay.activeSelf;
    }

    private void CloseForEndScreen()
    {
        manualPaused = false;
        settingsOpen = false;
        IsPaused = false;
        HideOverlayImmediate();
        if (toolbarRoot != null)
            toolbarRoot.SetActive(false);
        if (pausedLabel != null)
            pausedLabel.SetActive(false);
    }
}

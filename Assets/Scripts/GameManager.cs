using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public enum GameOutcome
{
    Playing,
    Victory,
    Defeat
}

/// <summary>
/// Owns the run state and the modal victory / defeat screen.
/// The scene is paused behind the dialog and the dialog animation runs on unscaled time.
/// </summary>
[DisallowMultipleComponent]
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("结算面板引用")]
    [SerializeField] private GameObject endUI;
    [SerializeField] private Text titleText;
    [SerializeField] private Text subtitleText;
    [SerializeField] private Text eyebrowText;
    [SerializeField] private Image accentLine;
    [SerializeField] private Image glowImage;
    [SerializeField] private CanvasGroup backdropGroup;
    [SerializeField] private CanvasGroup panelGroup;
    [SerializeField] private RectTransform panelRect;
    [SerializeField] private Button retryButton;
    [SerializeField] private Button menuButton;

    [Header("结算配色")]
    [SerializeField] private Color victoryTitleColor = new Color(1f, 0.84f, 0.49f, 1f);
    [SerializeField] private Color defeatTitleColor = new Color(1f, 0.42f, 0.38f, 1f);
    [SerializeField] private Color victoryGlowColor = new Color(1f, 0.74f, 0.34f, 1f);
    [SerializeField] private Color defeatGlowColor = new Color(1f, 0.27f, 0.21f, 1f);

    [Header("结算文案")]
    [SerializeField] private string victoryTitle = "游戏胜利";
    [SerializeField] private string defeatTitle = "游戏失败";
    [SerializeField] private string victoryEyebrow = "M I S S I O N   C O M P L E T E";
    [SerializeField] private string defeatEyebrow = "M I S S I O N   F A I L E D";
    [SerializeField] private string victorySubtitle = "全部波次已击退，终点防线守住了。";
    [SerializeField] private string defeatSubtitle = "一只敌人突破了终点，防线失守。";
    [SerializeField] private string menuSceneName = "MainMenu";

    [Header("入场动画")]
    [SerializeField, Range(0.1f, 1f)] private float introDuration = 0.42f;

    public GameOutcome State { get; private set; } = GameOutcome.Playing;

    public bool IsPlaying
    {
        get { return State == GameOutcome.Playing; }
    }

    private Coroutine introRoutine;
    private Vector2 panelHomePosition;
    private bool leaving;

    private void Awake()
    {
        Instance = this;
        State = GameOutcome.Playing;
        leaving = false;
        Time.timeScale = 1f;

        if (panelRect != null)
            panelHomePosition = panelRect.anchoredPosition;

        if (endUI != null)
            endUI.SetActive(false);

        if (backdropGroup != null)
            backdropGroup.alpha = 0f;
        if (panelGroup != null)
            panelGroup.alpha = 0f;

        if (retryButton != null)
            retryButton.interactable = true;
        if (menuButton != null)
            menuButton.interactable = true;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
        if (State != GameOutcome.Playing)
            Time.timeScale = 1f;
    }

    /// <summary>Called by the wave spawner once every wave has been cleared.</summary>
    public void Win()
    {
        if (State == GameOutcome.Playing)
            Finish(true);
    }

    /// <summary>Explicit defeat entry point, useful for testing or future fail conditions.</summary>
    public void Fail()
    {
        if (State == GameOutcome.Playing)
            Finish(false);
    }

    /// <summary>Called by an enemy at the moment it reaches the End waypoint.</summary>
    public void NotifyEnemyReachedEnd(Enemy enemy)
    {
        if (State == GameOutcome.Playing)
            Finish(false);
    }

    private void Finish(bool victory)
    {
        State = victory ? GameOutcome.Victory : GameOutcome.Defeat;
        // Freeze the battlefield behind the modal. All dialog motion uses unscaled time.
        Time.timeScale = 0f;

        if (endUI != null)
            endUI.SetActive(true);

        Color titleColor = victory ? victoryTitleColor : defeatTitleColor;
        Color glowColor = victory ? victoryGlowColor : defeatGlowColor;

        if (titleText != null)
        {
            titleText.text = victory ? victoryTitle : defeatTitle;
            titleText.color = titleColor;
        }

        if (eyebrowText != null)
        {
            eyebrowText.text = victory ? victoryEyebrow : defeatEyebrow;
            eyebrowText.color = new Color(titleColor.r, titleColor.g, titleColor.b, 0.88f);
        }

        if (subtitleText != null)
            subtitleText.text = victory ? victorySubtitle : defeatSubtitle;

        if (accentLine != null)
            accentLine.color = new Color(titleColor.r, titleColor.g, titleColor.b, 0.95f);

        if (glowImage != null)
            glowImage.color = new Color(glowColor.r, glowColor.g, glowColor.b, 0.2f);

        if (retryButton != null)
            retryButton.interactable = true;
        if (menuButton != null)
            menuButton.interactable = true;

        if (introRoutine != null)
            StopCoroutine(introRoutine);
        introRoutine = StartCoroutine(PlayIntro());

        Debug.Log("[GameManager] " + (victory ? "Victory" : "Defeat") +
                  " screen shown. Waves stopped; timeScale=0.", this);
    }

    private IEnumerator PlayIntro()
    {
        float duration = Mathf.Max(0.05f, introDuration);
        float elapsed = 0f;

        if (panelRect != null)
        {
            panelRect.anchoredPosition = panelHomePosition + new Vector2(0f, -26f);
            panelRect.localScale = Vector3.one * 0.93f;
        }
        if (panelGroup != null)
            panelGroup.alpha = 0f;
        if (backdropGroup != null)
            backdropGroup.alpha = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 1.65f));
            float slide = 1f - Mathf.Pow(1f - t, 3f);

            if (backdropGroup != null)
                backdropGroup.alpha = fade;
            if (panelGroup != null)
                panelGroup.alpha = fade;
            if (panelRect != null)
            {
                panelRect.anchoredPosition = panelHomePosition + Vector2.down * (26f * (1f - slide));
                panelRect.localScale = Vector3.one * Mathf.Lerp(0.93f, 1f, slide);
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

        introRoutine = null;
        if (EventSystem.current != null && retryButton != null)
            EventSystem.current.SetSelectedGameObject(retryButton.gameObject);
    }

    /// <summary>Reload the current level and reset the pause before the scene changes.</summary>
    public void OnButtonRetry()
    {
        if (leaving)
            return;
        leaving = true;

        if (introRoutine != null)
        {
            StopCoroutine(introRoutine);
            introRoutine = null;
        }

        Time.timeScale = 1f;
        if (endUI != null)
            endUI.SetActive(false);
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    /// <summary>Leave the battle and open the main menu.</summary>
    public void OnButtonMenu()
    {
        if (leaving)
            return;

        // The main menu is intentionally not built yet. Once a MainMenu scene is added to
        // Build Settings this existing entry point will open it without any extra wiring.
        if (!Application.CanStreamedLevelBeLoaded(menuSceneName))
        {
            Debug.Log("[GameManager] 主菜单场景尚未制作；菜单按钮的跳转入口已保留。", this);
            return;
        }

        leaving = true;

        if (introRoutine != null)
        {
            StopCoroutine(introRoutine);
            introRoutine = null;
        }

        Time.timeScale = 1f;
        if (endUI != null)
            endUI.SetActive(false);
        SceneManager.LoadScene(menuSceneName);
    }
}

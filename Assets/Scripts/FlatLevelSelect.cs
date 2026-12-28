using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Four-entry difficulty picker in the same flat style as the main menu.
/// Easy is always open, Normal opens after an Easy clear, Hard after Normal,
/// and Endless opens after a Hard clear.
/// Choosing an unlocked card writes CampaignProgress and starts SampleScene immediately.
/// </summary>
public class FlatLevelSelect : MonoBehaviour
{
    private Canvas canvas;
    private RectTransform cardsRoot;
    private DefenseContent content;

    private void Awake()
    {
        GameSettings.Load();
        FlatUi.EnsureEventSystem();
        content = Resources.Load<DefenseContent>("HeroDefenseContent");

        canvas = FlatUi.CreateCanvas("FlatLevelSelectCanvas", 10);
        canvas.transform.SetParent(transform, false);

        RectTransform root = FlatUi.Stretch("Root", canvas.transform);
        Image background = FlatUi.CreateImage(root, "GreenBackground", FlatUi.Green, false, true);
        FlatUi.StretchFull(background.rectTransform);

        Image frame = FlatUi.CreateImage(root, "Frame", new Color(1f, 1f, 1f, 0.07f), true, false);
        FlatUi.PlaceCenter(frame.rectTransform, new Vector2(0f, -20f), new Vector2(1720f, 930f));

        FlatUi.CreateText(root, "Title", "选择难度", 86, FlatUi.Ink,
            TextAnchor.MiddleCenter, new Vector2(0f, 360f), new Vector2(1000f, 100f));

        cardsRoot = FlatUi.CreateRect("Cards", root);
        FlatUi.StretchFull(cardsRoot);
        RebuildCards();

        FlatUi.CreateButton(root, "BackButton", "返回", new Vector2(-700f, -425f), new Vector2(260f, 78f), 34,
            FlatButtonStyle.Secondary, () => SceneManager.LoadScene("MainMenu"));
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
            SceneManager.LoadScene("MainMenu");
    }

    private void RebuildCards()
    {
        for (int i = cardsRoot.childCount - 1; i >= 0; i--)
            Destroy(cardsRoot.GetChild(i).gameObject);

        for (int i = 0; i < 4; i++)
            BuildCard((DifficultyTier)i, -600f + i * 400f, -10f);
    }

    private void BuildCard(DifficultyTier tier, float x, float y)
    {
        bool unlocked = CampaignProgress.IsUnlocked(tier);
        bool selected = unlocked && CampaignProgress.SelectedDifficulty == tier;
        DifficultyDefinition difficulty = content != null ? content.GetDifficulty(tier) : null;

        string name = difficulty != null ? difficulty.displayName : DefaultName(tier);
        int leakLimit = difficulty != null ? difficulty.leakLimit : DefaultLeakLimit(tier);

        Color cardColor = !unlocked
            ? FlatUi.Hex("324C3E")
            : selected ? FlatUi.LightButton : FlatUi.DarkButton;
        Color mainInk = !unlocked ? FlatUi.InkMuted : selected ? FlatUi.DarkInk : FlatUi.Ink;
        Color mutedInk = !unlocked ? FlatUi.Hex("82968A") : selected ? FlatUi.Hex("59665D") : FlatUi.InkMuted;

        Image card = FlatUi.CreateSurface(cardsRoot, "DifficultyCard" + (int)tier, new Vector2(x, y), new Vector2(380f, 440f), cardColor);
        Button button = card.gameObject.AddComponent<Button>();
        button.targetGraphic = card;
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = Color.white;
        colors.highlightedColor = selected ? new Color(1.04f, 1.04f, 1.04f, 1f) : new Color(1.12f, 1.12f, 1.12f, 1f);
        colors.pressedColor = new Color(0.88f, 0.88f, 0.88f, 1f);
        colors.selectedColor = Color.white;
        colors.disabledColor = Color.white; // Locked cards carry their own quieter palette.
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        button.interactable = unlocked;
        button.onClick.AddListener(() => ChooseDifficulty(tier));
        if (unlocked)
            card.gameObject.AddComponent<UiSoundTrigger>();

        FlatUi.CreateText(card.transform, "TierLabel", "难度 · " + TierRoman(tier), 26, mutedInk,
            TextAnchor.MiddleCenter, new Vector2(0f, 155f), new Vector2(320f, 36f));
        FlatUi.CreateText(card.transform, "DifficultyName", name, 60, mainInk,
            TextAnchor.MiddleCenter, new Vector2(0f, 96f), new Vector2(340f, 76f));

        Image rule = FlatUi.CreateImage(card.transform, "Rule", new Color(selected ? 0.12f : 1f, selected ? 0.16f : 1f, selected ? 0.13f : 1f, 0.18f), false, false);
        FlatUi.PlaceCenter(rule.rectTransform, new Vector2(0f, 42f), new Vector2(300f, 2f));

        FlatUi.CreateText(card.transform, "LeakLimit", "漏怪上限：" + leakLimit + " 只", 25, unlocked ? FlatUi.Gold : mutedInk,
            TextAnchor.MiddleCenter, new Vector2(0f, -8f), new Vector2(340f, 38f));

        string note = !unlocked
            ? (tier == DifficultyTier.Normal ? "通关简单后解锁"
                : tier == DifficultyTier.Hard ? "通关正常后解锁" : "通关困难后解锁")
            : "点击此卡立即开战";
        FlatUi.CreateText(card.transform, "Note", note, 22, mutedInk,
            TextAnchor.MiddleCenter, new Vector2(0f, -56f), new Vector2(340f, 34f));
        if (tier == DifficultyTier.Endless)
        {
            int best = CampaignProgress.BestEndlessWave;
            FlatUi.CreateText(card.transform, "BestWave",
                best > 0 ? "最佳纪录：第 " + best + " 波" : "尚未留下纪录", 20, mutedInk,
                TextAnchor.MiddleCenter, new Vector2(0f, -88f), new Vector2(340f, 30f));
        }

        Image status = FlatUi.CreateSurface(card.transform, "Status", new Vector2(0f, -132f), new Vector2(250f, 46f),
            !unlocked ? FlatUi.Hex("23372C") : selected ? FlatUi.DarkInk : FlatUi.GreenDock, false);
        string statusLabel = !unlocked ? "未解锁" : selected ? "当前选择" : "可挑战";
        FlatUi.CreateText(status.transform, "StatusText", statusLabel, 24, !unlocked ? FlatUi.InkMuted : FlatUi.Ink,
            TextAnchor.MiddleCenter, Vector2.zero, new Vector2(240f, 42f));
    }

    private void ChooseDifficulty(DifficultyTier tier)
    {
        if (!CampaignProgress.IsUnlocked(tier))
            return;
        CampaignProgress.SelectedDifficulty = tier;
        SceneManager.LoadScene("SampleScene");
    }

    private static string TierRoman(DifficultyTier tier)
    {
        if (tier == DifficultyTier.Normal) return "II";
        if (tier == DifficultyTier.Hard) return "III";
        if (tier == DifficultyTier.Endless) return "∞";
        return "I";
    }

    private static string DefaultName(DifficultyTier tier)
    {
        return tier == DifficultyTier.Normal ? "正常" : tier == DifficultyTier.Hard ? "困难" : "简单";
    }

    private static int DefaultLeakLimit(DifficultyTier tier)
    {
        return tier == DifficultyTier.Hard ? 1 : tier == DifficultyTier.Normal ? 3 : 5;
    }

    private void OnDestroy()
    {
        if (canvas != null)
            Destroy(canvas.gameObject);
    }
}

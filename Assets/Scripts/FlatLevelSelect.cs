using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Three-entry difficulty picker in the same flat style as the main menu.
/// Easy is always open, Normal opens after an Easy clear, Hard after Normal.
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
            TextAnchor.MiddleCenter, new Vector2(0f, 390f), new Vector2(1000f, 100f));
        FlatUi.CreateText(root, "Subtitle", "点击已解锁的难度，立即进入战场。", 28, FlatUi.InkSoft,
            TextAnchor.MiddleCenter, new Vector2(0f, 310f), new Vector2(1200f, 44f));

        cardsRoot = FlatUi.CreateRect("Cards", root);
        FlatUi.StretchFull(cardsRoot);
        RebuildCards();

        FlatUi.CreateButton(root, "BackButton", "返回", new Vector2(-700f, -425f), new Vector2(260f, 78f), 34,
            FlatButtonStyle.Secondary, () => SceneManager.LoadScene("MainMenu"));
        FlatUi.CreateText(root, "Hint", "简单始终开放 · 通关当前难度后解锁下一档", 24, FlatUi.InkMuted,
            TextAnchor.MiddleCenter, new Vector2(75f, -425f), new Vector2(900f, 44f));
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

        for (int i = 0; i < 3; i++)
            BuildCard((DifficultyTier)i, -465f + i * 465f, 30f);
    }

    private void BuildCard(DifficultyTier tier, float x, float y)
    {
        bool unlocked = CampaignProgress.IsUnlocked(tier);
        bool selected = unlocked && CampaignProgress.SelectedDifficulty == tier;
        DifficultyDefinition difficulty = content != null ? content.GetDifficulty(tier) : null;

        string name = difficulty != null ? difficulty.displayName : DefaultName(tier);
        string subtitle = difficulty != null ? difficulty.subtitle : DefaultSubtitle(tier);
        string description = difficulty != null ? difficulty.description : DefaultDescription(tier);
        float health = difficulty != null ? difficulty.enemyHealthMultiplier : DefaultHealth(tier);
        float attack = difficulty != null ? difficulty.enemyAttackMultiplier : DefaultAttack(tier);
        int leakLimit = difficulty != null ? difficulty.leakLimit : DefaultLeakLimit(tier);

        Color cardColor = !unlocked
            ? FlatUi.Hex("324C3E")
            : selected ? FlatUi.LightButton : FlatUi.DarkButton;
        Color mainInk = !unlocked ? FlatUi.InkMuted : selected ? FlatUi.DarkInk : FlatUi.Ink;
        Color softInk = !unlocked ? new Color(0.66f, 0.72f, 0.68f, 1f) : selected ? FlatUi.DarkSoft : FlatUi.InkSoft;
        Color mutedInk = !unlocked ? FlatUi.Hex("82968A") : selected ? FlatUi.Hex("59665D") : FlatUi.InkMuted;

        Image card = FlatUi.CreateSurface(cardsRoot, "DifficultyCard" + (int)tier, new Vector2(x, y), new Vector2(430f, 480f), cardColor);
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
            TextAnchor.MiddleCenter, new Vector2(0f, 202f), new Vector2(340f, 36f));
        FlatUi.CreateText(card.transform, "DifficultyName", name, 64, mainInk,
            TextAnchor.MiddleCenter, new Vector2(0f, 138f), new Vector2(390f, 76f));
        FlatUi.CreateText(card.transform, "Subtitle", subtitle, 26, softInk,
            TextAnchor.MiddleCenter, new Vector2(0f, 82f), new Vector2(380f, 38f));
        FlatUi.CreateText(card.transform, "Description", description, 24, softInk,
            TextAnchor.MiddleCenter, new Vector2(0f, 22f), new Vector2(370f, 74f), true, 1.05f);

        Image rule = FlatUi.CreateImage(card.transform, "Rule", new Color(selected ? 0.12f : 1f, selected ? 0.16f : 1f, selected ? 0.13f : 1f, 0.18f), false, false);
        FlatUi.PlaceCenter(rule.rectTransform, new Vector2(0f, -30f), new Vector2(330f, 2f));

        FlatUi.CreateText(card.transform, "Stats", "敌军生命 ×" + health.ToString("0.00") + "  ·  攻击 ×" + attack.ToString("0.00"),
            25, softInk, TextAnchor.MiddleCenter, new Vector2(0f, -70f), new Vector2(380f, 40f));
        FlatUi.CreateText(card.transform, "LeakLimit", "漏怪上限：" + leakLimit + " 只", 26, unlocked ? FlatUi.Gold : mutedInk,
            TextAnchor.MiddleCenter, new Vector2(0f, -112f), new Vector2(360f, 38f));

        string note = !unlocked
            ? (tier == DifficultyTier.Normal ? "通关简单后解锁" : "通关正常后解锁")
            : "点击此卡立即开战";
        FlatUi.CreateText(card.transform, "Note", note, 22, mutedInk,
            TextAnchor.MiddleCenter, new Vector2(0f, -150f), new Vector2(360f, 34f));

        Image status = FlatUi.CreateSurface(card.transform, "Status", new Vector2(0f, -197f), new Vector2(250f, 46f),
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
        return "I";
    }

    private static string DefaultName(DifficultyTier tier)
    {
        return tier == DifficultyTier.Normal ? "正常" : tier == DifficultyTier.Hard ? "困难" : "简单";
    }

    private static string DefaultSubtitle(DifficultyTier tier)
    {
        return tier == DifficultyTier.Normal ? "标准防线，正面迎战" : tier == DifficultyTier.Hard ? "多漏一只，防线即破" : "先熟悉英雄与站位";
    }

    private static string DefaultDescription(DifficultyTier tier)
    {
        return tier == DifficultyTier.Normal ? "标准数值，可漏 3 只。通关简单后解锁。" : tier == DifficultyTier.Hard ? "敌人更厚、更痛，可漏 1 只。通关正常后解锁。" : "敌人更弱，可漏 5 只。始终开放。";
    }

    private static float DefaultHealth(DifficultyTier tier)
    {
        return tier == DifficultyTier.Hard ? 1.35f : tier == DifficultyTier.Normal ? 1f : 0.8f;
    }

    private static float DefaultAttack(DifficultyTier tier)
    {
        return tier == DifficultyTier.Hard ? 1.2f : tier == DifficultyTier.Normal ? 1f : 0.8f;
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
